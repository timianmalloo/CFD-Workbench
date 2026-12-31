using System.Globalization;
using System.Security.Cryptography;
using CfdWorkbench.Core.CfdRun;

// MS r6, experiment 1: is a mesh the same in two checkouts, and are two wings alike? Meshes only, no solve.
//   dotnet run --project <this> -c Release -p:Root=<checkout> -- <first cell centre, um> <refinement> <foil> ...
// Prints per wing: cells, a hash of all points and faces, and the angle between each inner face's normal and the line of its two
// cell centres (the non-orthogonality of OpenFOAM), for all faces and for those that lie more than one chord (the length of the wing's box) from the wing.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
double centre = double.Parse(args[0]) * 1e-6, refinement = double.Parse(args[1]);
foreach (string path in args[2..])
{
    byte[] source = File.ReadAllBytes(path);
    StructuredWingMeshData m = StructuredWingMesh.Build(source, centre, new DomainExtents(), refinement == 1 ? new StructuredWingMesh.Options() : new StructuredWingMesh.Options().Refined(refinement));
    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    foreach (double[] axis in new[] { m.X, m.Y, m.Z }) hash.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(axis.AsSpan()));
    foreach (int[] list in new[] { m.FaceStart, m.FaceNodes, m.Owner, m.Neighbour }) hash.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(list.AsSpan()));
    int faces = m.Owner.Length, inner = m.Neighbour.Length;
    var centres = new (double X, double Y, double Z)[faces];
    var normals = new (double X, double Y, double Z)[faces];
    var guess = new (double X, double Y, double Z, int N)[m.Cells];
    // The centres as OpenFOAM's primitiveMesh takes them: a face from its triangles about the mean of its corners, by area; a cell
    // from the pyramids over its faces about the mean of the face centres, by volume.
    for (int f = 0; f < faces; f++)
    {
        int a = m.FaceStart[f], b = f + 1 < m.FaceStart.Length ? m.FaceStart[f + 1] : m.FaceNodes.Length, count = b - a;
        double mx = 0, my = 0, mz = 0, nx = 0, ny = 0, nz = 0, cx = 0, cy = 0, cz = 0, area = 0;
        for (int i = a; i < b; i++) { int p = m.FaceNodes[i]; mx += m.X[p] / count; my += m.Y[p] / count; mz += m.Z[p] / count; }
        for (int i = a; i < b; i++)
        {
            int p = m.FaceNodes[i], r = m.FaceNodes[i + 1 < b ? i + 1 : a];
            double ux = m.X[r] - m.X[p], uy = m.Y[r] - m.Y[p], uz = m.Z[r] - m.Z[p], vx = mx - m.X[p], vy = my - m.Y[p], vz = mz - m.Z[p];
            double tx = uy * vz - uz * vy, ty = uz * vx - ux * vz, tz = ux * vy - uy * vx, size = Math.Sqrt(tx * tx + ty * ty + tz * tz);
            nx += tx; ny += ty; nz += tz; area += size;
            cx += size * (m.X[p] + m.X[r] + mx) / 3; cy += size * (m.Y[p] + m.Y[r] + my) / 3; cz += size * (m.Z[p] + m.Z[r] + mz) / 3;
        }
        centres[f] = area > 0 ? (cx / area, cy / area, cz / area) : (mx, my, mz);
        normals[f] = (nx, ny, nz);
        Guess(m.Owner[f], f);
        if (f < inner) Guess(m.Neighbour[f], f);
    }
    void Guess(int cell, int f) { var (s, c) = (guess[cell], centres[f]); guess[cell] = (s.X + c.X, s.Y + c.Y, s.Z + c.Z, s.N + 1); }
    var cells = new (double X, double Y, double Z, double V)[m.Cells];
    for (int f = 0; f < faces; f++) { Pyramid(m.Owner[f], f); if (f < inner) Pyramid(m.Neighbour[f], f); }
    void Pyramid(int cell, int f)
    {
        var (g, c, s, k) = (guess[cell], centres[f], normals[f], cells[cell]);
        double gx = g.X / g.N, gy = g.Y / g.N, gz = g.Z / g.N, v = Math.Abs((c.X - gx) * s.X + (c.Y - gy) * s.Y + (c.Z - gz) * s.Z);
        cells[cell] = (k.X + v * (0.75 * c.X + 0.25 * gx), k.Y + v * (0.75 * c.Y + 0.25 * gy), k.Z + v * (0.75 * c.Z + 0.25 * gz), k.V + v);
    }
    var wall = m.Patches.First(p => p.Name.StartsWith("wing", StringComparison.Ordinal));
    double x0 = 1e9, x1 = -1e9, y1 = -1e9, z0 = 1e9, z1 = -1e9;
    for (int f = wall.Start; f < wall.Start + wall.Count; f++) { var c = centres[f]; x0 = Math.Min(x0, c.X); x1 = Math.Max(x1, c.X); y1 = Math.Max(y1, c.Y); z0 = Math.Min(z0, c.Z); z1 = Math.Max(z1, c.Z); }
    double chord = x1 - x0;
    var outer = new List<double>();
    double largest = 0;
    for (int f = 0; f < inner; f++)
    {
        var (p, n) = (cells[m.Owner[f]], cells[m.Neighbour[f]]);
        double dx = n.X / n.V - p.X / p.V, dy = n.Y / n.V - p.Y / p.V, dz = n.Z / n.V - p.Z / p.V;
        var s = normals[f];
        double angle = Math.Acos(Math.Clamp((dx * s.X + dy * s.Y + dz * s.Z) / Math.Sqrt((dx * dx + dy * dy + dz * dz) * (s.X * s.X + s.Y * s.Y + s.Z * s.Z)), -1, 1)) * 180 / Math.PI;
        largest = Math.Max(largest, angle);
        var c = centres[f];
        if (c.Y < y1 && (c.X < x0 - chord || c.Z < z0 - chord || c.Z > z1 + chord)) outer.Add(angle);
    }
    outer.Sort();
    Console.WriteLine($"mesh\t{Path.GetFileNameWithoutExtension(path)}\t{args[0]}\t{refinement}\t{m.Cells}\t{m.WingStations}\t{m.WallNodesPerSection}\t{m.RadialCells}\t{m.CoreCells}\t{largest:0.0}\t{outer[outer.Count / 2]:0.0}\t{outer[(int)(0.95 * outer.Count)]:0.0}\t{outer[^1]:0.0}\t{Convert.ToHexString(hash.GetHashAndReset())[..16]}");
}

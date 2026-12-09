using System.Globalization;
using System.Text;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// The Gmsh mesh route (Ruling 315 route b): prism boundary layers extruded along the wing's normals on a tetrahedral
/// core. The pipeline stages the product's half wing as three named solids (upper, lower, tip) without the root cap, so
/// the sharp trailing edge, the leading edge and the tip edges are model curves that the surface remesh keeps. The .geo
/// extrudes the layers from those surfaces, cuts the stack's root outline out of the symmetry plane y = 0 and fills the
/// rest of the far-field box with tetrahedra. Gmsh writes MSH 2.2 in metres (the STL is in millimetres); gmshToFoam reads
/// it. Pure; no I/O.
/// </summary>
public static class GmshCase
{
    /// <summary>Where the .geo goes: beside the surface it merges, so its Merge path holds no directory.</summary>
    public const string GeoPath = "constant/triSurface/wing.geo";
    public const string SurfacePath = "constant/triSurface/wing-gmsh.stl";
    public const string SurfaceFileName = "wing-gmsh.stl";
    public const string MeshPath = "constant/wing.msh";

    /// <summary>The far-field cell size as a multiple of MeshSettings.BaseCellSizeMeters.</summary>
    public const double FarFieldCellFactor = 4.0;

    /// <summary>
    /// The cell size along the wing's model curves (TE, LE, tip edges, root) as a fraction of the wing cell size. Configuration 3:
    /// 1, no curve refinement. At a sharp edge a prism touching the edge is sheared by about atan(H / s) (stack height H,
    /// base size s); configuration 1 used 1/3 (s / H = 0.71) and its skew faces sat at the TE (13,226 of 13,262, hand5).
    /// </summary>
    public const double EdgeCellFraction = 1.0;

    private const double MmPerM = 1000.0;

    /// <summary>
    /// The wing surface Gmsh meshes: every triangle of the product's binary half-wing STL except the root cap on y = 0,
    /// as an ASCII STL in millimetres with three solids: upper (facet normal z &gt; 0), lower, and tip (every vertex on the
    /// largest y). Refuses (CFD-SURFACE-ROOT) a wing with no root cap or no tip cap.
    /// </summary>
    public static string BuildSurface(byte[] stlMm)
    {
        var tris = CfMeshSurface.ReadBinary(stlMm);
        double yMax = tris.Max(t => Math.Max(t.A.Y, Math.Max(t.B.Y, t.C.Y)));
        bool OnY(CfMeshSurface.Tri t, double y) => t.A.Y == (float)y && t.B.Y == (float)y && t.C.Y == (float)y;
        if (!tris.Any(t => OnY(t, 0.0)) || !tris.Any(t => OnY(t, yMax)))
            throw new ContractError("CFD-SURFACE-ROOT", "The half wing needs a root cap on y = 0 and a flat tip cap for the Gmsh surface.");
        var skin = tris.Where(t => !OnY(t, 0.0) && !OnY(t, yMax)).ToList();
        var sb = new StringBuilder();
        Solid(sb, "upper", skin.Where(t => NormalZ(t) > 0));
        Solid(sb, "lower", skin.Where(t => NormalZ(t) <= 0));
        Solid(sb, "tip", tris.Where(t => OnY(t, yMax)));
        return sb.ToString();
    }

    /// <summary>The .geo for <paramref name="model"/>: layers from MeshSettings, sizes from the base cell and refinement level.</summary>
    public static string BuildGeo(TypedCaseModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var mesh = model.EffectiveMesh;
        var (xMin, xMax, yMax, zMin, zMax) = OpenFoamCaseEmitter.DomainBox(model);
        double wing = mesh.BaseCellSizeMeters / Math.Pow(2, Math.Max(1, mesh.RefinementLevel)) * MmPerM;
        double edge = wing * EdgeCellFraction;
        double far = mesh.BaseCellSizeMeters * FarFieldCellFactor * MmPerM;
        // The first layer is twice the first-cell-centre height; the heights are cumulative, in millimetres.
        var heights = new List<string>();
        double t = 0, d = 2.0 * mesh.FirstLayerHeightMeters * MmPerM;
        for (int i = 0; i < mesh.SurfaceLayers; i++) { t += d; heights.Add(F(t)); d *= mesh.ExpansionRatio; }
        string ones = string.Join(", ", Enumerable.Repeat("1", mesh.SurfaceLayers));

        var g = new StringBuilder();
        g.Append("// CFD Workbench Gmsh case (Ruling 315 route b): prism layers on the wing, a tetrahedral core. Millimetres in, metres out.\n");
        g.Append($"Merge \"{SurfaceFileName}\";\n");
        g.Append("CreateTopology;\nCreateGeometry;\n");
        g.Append("wing[] = Surface{:};\nedges[] = Curve{:};\n");
        // The wing's free edges are the root curves (the root cap is not in the surface).
        g.Append("rootc[] = CombinedBoundary{ Surface{wing[]}; };\n");
        g.Append("Geometry.ExtrudeReturnLateralEntities = 0;\n");
        g.Append($"ext[] = Extrude{{Surface{{wing[]}}; Layers{{{{{ones}}}, {{{string.Join(", ", heights)}}}}}; Recombine;}};\n");
        g.Append("tops[] = {}; bl[] = {};\n");
        g.Append("For i In {0:#ext[]-1:2}\n  tops[] += ext[i]; bl[] += ext[i+1];\nEndFor\n");
        // The stack's side faces at the root: every non-wing surface bounded by a root curve. Chosen by topology, because
        // an extruded entity has no bounding box before it is meshed (a box query returns every lateral face).
        g.Append("side[] = {};\nallS[] = Surface{:};\n");
        g.Append("For k In {0:#allS[]-1}\n  sk = allS[k]; isWing = 0;\n");
        g.Append("  For m In {0:#wing[]-1}\n    If (sk == wing[m])\n      isWing = 1;\n    EndIf\n  EndFor\n");
        g.Append("  If (isWing == 0)\n    bk[] = Boundary{ Surface{sk}; };\n");
        g.Append("    For m In {0:#bk[]-1}\n      For q In {0:#rootc[]-1}\n        If (Abs(bk[m]) == Abs(rootc[q]))\n          side[] += sk;\n        EndIf\n      EndFor\n    EndFor\n");
        g.Append("  EndIf\nEndFor\n");
        // The stack top's free edge is the hole in the symmetry plane.
        g.Append("hole[] = CombinedBoundary{ Surface{tops[]}; };\n");
        g.Append($"x0 = {F(xMin * MmPerM)}; x1 = {F(xMax * MmPerM)}; y1 = {F(yMax * MmPerM)}; z0 = {F(zMin * MmPerM)}; z1 = {F(zMax * MmPerM)}; lc = {F(far)};\n");
        g.Append("p1 = newp; Point(p1) = {x0, 0, z0, lc}; Point(p1+1) = {x1, 0, z0, lc}; Point(p1+2) = {x1, 0, z1, lc}; Point(p1+3) = {x0, 0, z1, lc};\n");
        g.Append("Point(p1+4) = {x0, y1, z0, lc}; Point(p1+5) = {x1, y1, z0, lc}; Point(p1+6) = {x1, y1, z1, lc}; Point(p1+7) = {x0, y1, z1, lc};\n");
        g.Append("l1 = newl;\n");
        g.Append("Line(l1) = {p1, p1+1}; Line(l1+1) = {p1+1, p1+2}; Line(l1+2) = {p1+2, p1+3}; Line(l1+3) = {p1+3, p1};\n");
        g.Append("Line(l1+4) = {p1+4, p1+5}; Line(l1+5) = {p1+5, p1+6}; Line(l1+6) = {p1+6, p1+7}; Line(l1+7) = {p1+7, p1+4};\n");
        g.Append("Line(l1+8) = {p1, p1+4}; Line(l1+9) = {p1+1, p1+5}; Line(l1+10) = {p1+2, p1+6}; Line(l1+11) = {p1+3, p1+7};\n");
        g.Append("cl = newll;\n");
        g.Append("Curve Loop(cl) = {l1, l1+1, l1+2, l1+3};\n");
        g.Append("Curve Loop(cl+1) = {Abs(hole[0]), -Abs(hole[1])};\n");
        g.Append("sym = news; Plane Surface(sym) = {cl, cl+1};\n");
        g.Append("Curve Loop(cl+2) = {l1+4, l1+5, l1+6, l1+7}; f1 = news; Plane Surface(f1) = {cl+2};\n");
        g.Append("Curve Loop(cl+3) = {l1, l1+9, -(l1+4), -(l1+8)}; f2 = news; Plane Surface(f2) = {cl+3};\n");
        g.Append("Curve Loop(cl+4) = {l1+1, l1+10, -(l1+5), -(l1+9)}; f3 = news; Plane Surface(f3) = {cl+4};\n");
        g.Append("Curve Loop(cl+5) = {l1+2, l1+11, -(l1+6), -(l1+10)}; f4 = news; Plane Surface(f4) = {cl+5};\n");
        g.Append("Curve Loop(cl+6) = {l1+3, l1+8, -(l1+7), -(l1+11)}; f5 = news; Plane Surface(f5) = {cl+6};\n");
        g.Append("sl = newsl; Surface Loop(sl) = {tops[], sym, f1, f2, f3, f4, f5};\n");
        g.Append("core = newv; Volume(core) = {sl};\n");
        g.Append("Field[1] = Distance; Field[1].CurvesList = {edges[]}; Field[1].Sampling = 400;\n");
        g.Append($"Field[2] = Threshold; Field[2].InField = 1; Field[2].SizeMin = {F(edge)}; Field[2].SizeMax = {F(wing)}; Field[2].DistMin = {F(2 * edge)}; Field[2].DistMax = {F(8 * wing)}; Field[2].StopAtDistMax = 1;\n");
        g.Append("Field[3] = Distance; Field[3].SurfacesList = {wing[]}; Field[3].Sampling = 60;\n");
        g.Append($"Field[4] = Threshold; Field[4].InField = 3; Field[4].SizeMin = {F(wing)}; Field[4].SizeMax = lc; Field[4].DistMin = {F(2 * t)}; Field[4].DistMax = {F(10 * far)};\n");
        g.Append("Field[5] = Min; Field[5].FieldsList = {2, 4};\nBackground Field = 5;\n");
        g.Append("Mesh.MeshSizeExtendFromBoundary = 0; Mesh.MeshSizeFromPoints = 0; Mesh.MeshSizeFromCurvature = 0;\n");
        // Configuration 2: HXT recovers the stack top without Steiner points; Delaunay (configuration 1) left non-conforming
        // faces at the prism/tet interface (open cells, negative volumes).
        g.Append("Mesh.Algorithm = 6; Mesh.Algorithm3D = 10; Mesh.Optimize = 1;\n");
        g.Append("Physical Surface(\"wing\") = {wing[]};\n");
        g.Append("Physical Surface(\"symmetry\") = {sym, side[]};\n");
        g.Append("Physical Surface(\"farfield\") = {f1, f2, f3, f4, f5};\n");
        g.Append("Physical Volume(\"fluid\") = {bl[], core};\n");
        g.Append("Mesh.MshFileVersion = 2.2;\nMesh.ScalingFactor = 0.001;\n");
        string geo = g.ToString();
        ValidateGeo(geo);
        return geo;
    }

    /// <summary>The only quoted strings a case .geo may hold: the merged surface and the physical-group names.</summary>
    private static readonly HashSet<string> GeoStringsAllowed =
        new(StringComparer.Ordinal) { SurfaceFileName, "wing", "symmetry", "farfield", "fluid" };

    /// <summary>Gmsh commands that run programs, read or write other files, or stop the parser: refused in a case .geo.</summary>
    private static readonly string[] GeoWordsRefused =
        ["SystemCall", "NonBlockingSystemCall", "OnelabRun", "Include", "Save", "Print", "Delete", "CreateDir", "Exit", "Abort",
         "Shell", "Plugin", "Sleep", "SetName", "Mesh.SaveAll", "General.", "Solver.", "Print."];

    /// <summary>
    /// The Gmsh lint (ADR-0014 security note): Gmsh's .geo language can run programs (SystemCall, OnelabRun) and read or
    /// write files (Include, Merge, Save). The emitter writes the .geo only from typed numbers; this refuses
    /// (CFD-LINT-REFUSED) any quoted string outside the allow-list and every refused word, as defence in depth. '#' is
    /// Gmsh's list-size operator here, not a directive.
    /// </summary>
    public static void ValidateGeo(string geo)
    {
        ArgumentNullException.ThrowIfNull(geo);
        foreach (string raw in geo.Split('\n'))
        {
            string line = raw.StartsWith("//", StringComparison.Ordinal) ? "" : raw;
            int q = 0;
            while ((q = line.IndexOf('"', q)) >= 0)
            {
                int end = line.IndexOf('"', q + 1);
                string s = end < 0 ? line[q..] : line[(q + 1)..end];
                if (end < 0 || !GeoStringsAllowed.Contains(s))
                    throw new ContractError("CFD-LINT-REFUSED", $"{GeoPath}: quoted string \"{s}\" is outside the allow-list.");
                q = end + 1;
            }
            foreach (string w in GeoWordsRefused)
                if (line.Contains(w, StringComparison.Ordinal))
                    throw new ContractError("CFD-LINT-REFUSED", $"{GeoPath}: refused Gmsh command '{w}'.");
        }
    }

    /// <summary>
    /// gmshToFoam types every patch "patch". The wing is a wall and the root plane is the generic symmetry constraint (the
    /// stack's side faces follow the wing's normals, so the plane is not flat to symmetryPlane's tolerance). Refuses
    /// (CFD-MESH-PATCHES) a boundary file without exactly the wing, symmetry and farfield patches.
    /// </summary>
    public static string SetPatchTypes(string boundary)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        var types = new Dictionary<string, string>(StringComparer.Ordinal) { ["wing"] = "wall", ["symmetry"] = "symmetry", ["farfield"] = "patch" };
        var lines = boundary.Split('\n');
        string? current = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < lines.Length; i++)
        {
            string s = lines[i].Trim();
            if (i + 1 < lines.Length && lines[i + 1].Trim() == "{" && types.ContainsKey(s)) { current = s; seen.Add(s); continue; }
            if (s == "}") { current = null; continue; }
            if (current is null) continue;
            string indent = lines[i][..(lines[i].Length - lines[i].TrimStart().Length)];
            if (s.StartsWith("type ", StringComparison.Ordinal)) lines[i] = indent + "type            " + types[current] + ";";
            else if (s.StartsWith("physicalType ", StringComparison.Ordinal)) lines[i] = indent + "physicalType    " + types[current] + ";";
        }
        if (seen.Count != types.Count)
            throw new ContractError("CFD-MESH-PATCHES", "gmshToFoam's boundary must hold the wing, symmetry and farfield patches; found " + string.Join(",", seen) + ".");
        return string.Join('\n', lines);
    }

    private static double NormalZ(CfMeshSurface.Tri t) =>
        (t.B.X - t.A.X) * (t.C.Y - t.A.Y) - (t.B.Y - t.A.Y) * (t.C.X - t.A.X);

    private static void Solid(StringBuilder sb, string name, IEnumerable<CfMeshSurface.Tri> tris)
    {
        sb.Append("solid ").Append(name).Append('\n');
        foreach (var t in tris)
        {
            sb.Append("facet normal 0 0 0\nouter loop\n");
            foreach (var v in new[] { t.A, t.B, t.C })
                sb.Append("vertex ").Append(F(v.X)).Append(' ').Append(F(v.Y)).Append(' ').Append(F(v.Z)).Append('\n');
            sb.Append("endloop\nendfacet\n");
        }
        sb.Append("endsolid ").Append(name).Append('\n');
    }

    private static string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);
}

namespace CfdWorkbench.Core.CfdRun;

/// <summary>A point or a direction of the closing-tip mesher, in millimetres: x aft, y outboard, z up.</summary>
internal readonly record struct MeshVector(double X, double Y, double Z)
{
    public static MeshVector operator +(MeshVector a, MeshVector b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static MeshVector operator -(MeshVector a, MeshVector b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static MeshVector operator *(double s, MeshVector a) => new(s * a.X, s * a.Y, s * a.Z);

    public double Length => Math.Sqrt(Dot(this));

    public double Dot(MeshVector b) => X * b.X + Y * b.Y + Z * b.Z;

    public MeshVector Cross(MeshVector b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);

    /// <summary>The direction; a vector without a length stays as it is, and every check for a positive corner then fails on it.</summary>
    public MeshVector Unit()
    {
        double length = Length;
        return length > 0 ? 1 / length * this : this;
    }
}

/// <summary>
/// The drawn wing as a function of a plan chart (x, y): x runs along the drawn chord between the rails, so the rails are the chart's outline and
/// twist does not fold the nose. Interpolated (cubic) from <see cref="Placement.PlacedSections"/> in variables in which the surface is smooth:
/// the square root of the distance to the tip plane, and of the chord fraction.
/// <para>The trailing edge is rounded here: the half thickness h becomes sqrt(h^2 + a^2), with a the half circle of
/// <see cref="ClosingTipMesh.EdgeRadiusMm"/> at the outline, fading to nothing over <see cref="Fade"/>. Thickness is added; the chord is not cut.
/// Beside the aft end of the flat tip face the half circle starts at the face's own edge: added in full there, it made a corner sharper than the
/// drawn one. The edges of the tip face are rounded by <see cref="ClosingTipSurface"/>.</para>
/// </summary>
internal sealed class ClosingTipWing
{
    private const int Spanwise = 3001, Chordwise = 501;
    private const double Fade = 4.0, Radius = ClosingTipMesh.EdgeRadiusMm;

    private readonly double[] upperX = new double[Spanwise * Chordwise], upperZ = new double[Spanwise * Chordwise];
    private readonly double[] lowerX = new double[Spanwise * Chordwise], lowerZ = new double[Spanwise * Chordwise];

    public ClosingTipWing(byte[] source, CancellationToken cancellation)
    {
        var (mode, half) = Placement.TipOf(source);
        if (mode != "open") throw ClosingTipMesh.Refused($"it takes an open tip, and the tip of this wing is '{mode}'");
        Half = half * 1e3;
        double[] etas = [.. Enumerable.Range(0, Spanwise).Select(StationAt)];
        double[] xs = [.. Enumerable.Range(0, Chordwise).Select(ChordAt)];
        var sections = Placement.PlacedSections(source, etas, xs, cancellation);
        for (int i = 0; i < Spanwise; i++)
            for (int j = 0; j < Chordwise; j++)
            {
                int at = i * Chordwise + j;
                upperX[at] = sections[i].Upper[j].X * 1e3;
                upperZ[at] = sections[i].Upper[j].Z * 1e3;
                lowerX[at] = sections[i].Lower[j].X * 1e3;
                lowerZ[at] = sections[i].Lower[j].Z * 1e3;
            }
    }

    /// <summary>The share of the half span at which a station of the table stands, and of the chord at which a column of it does.</summary>
    internal static double StationAt(int i) => 1 - ClosingTipSurface.Square(i / (Spanwise - 1.0));

    internal static double ChordAt(int j) => ClosingTipSurface.Square(j / (Chordwise - 1.0));

    /// <summary>What the table holds of the drawing (mm), for the check that it is the placement's own.</summary>
    internal (double UpperX, double UpperZ, double LowerX, double LowerZ) Sample(int station, int column) =>
        station * Chordwise + column is var at ? (upperX[at], upperZ[at], lowerX[at], lowerZ[at]) : default;

    /// <summary>The half span.</summary>
    public double Half { get; }

    public double Leading(double y) => Read(upperX, FromTip(y), 0);

    public double Trailing(double y) => Read(upperX, FromTip(y), 1);

    public double Chord(double y) => Trailing(y) - Leading(y);

    /// <summary>The meshed surface over a chart point.</summary>
    public (MeshVector Upper, MeshVector Lower) At(double x, double y)
    {
        y = Math.Clamp(y, 0, Half);
        double t = FromTip(y), leading = Read(upperX, t, 0), trailing = Read(upperX, t, 1);
        double u = Math.Sqrt(Math.Clamp((x - leading) / (trailing - leading), 0, 1));
        var upper = new MeshVector(Read(upperX, t, u), y, Read(upperZ, t, u));
        var lower = new MeshVector(Read(lowerX, t, u), y, Read(lowerZ, t, u));
        double off = ToTrailingEdge(x, y), rim = Math.Min(off, Half - y), v = Math.Clamp((off - Radius) / Fade, 0, 1);
        double add = (rim < Radius ? Math.Sqrt(Math.Max(0, 2 * Radius * rim - rim * rim)) : Radius) * (1 - v * v * (3 - 2 * v));
        if (add <= 0) return (upper, lower);
        MeshVector half = 0.5 * (upper - lower), middle = 0.5 * (upper + lower);
        double h = half.Length, grown = Math.Sqrt(h * h + add * add);
        MeshVector direction = h > 1e-9 ? 1 / h * half : new MeshVector(0, 0, 1);
        return (middle + grown * direction, middle - grown * direction);
    }

    private double FromTip(double y) => Math.Sqrt(Math.Max(0, 1 - y / Half));

    private static (int First, double A, double B, double C, double D) Stencil(double v, int count)
    {
        double g = Math.Clamp(v, 0, 1) * (count - 1);
        int i = Math.Clamp((int)g - 1, 0, count - 4);
        double p = g - i;
        return (i, -(p - 1) * (p - 2) * (p - 3) / 6, p * (p - 2) * (p - 3) / 2, -p * (p - 1) * (p - 3) / 2, p * (p - 1) * (p - 2) / 6);
    }

    private static double Read(double[] table, double t, double u)
    {
        var a = Stencil(t, Spanwise);
        var b = Stencil(u, Chordwise);
        double Row(int i)
        {
            int o = i * Chordwise + b.First;
            return b.A * table[o] + b.B * table[o + 1] + b.C * table[o + 2] + b.D * table[o + 3];
        }
        return a.A * Row(a.First) + a.B * Row(a.First + 1) + a.C * Row(a.First + 2) + a.D * Row(a.First + 3);
    }

    /// <summary>The distance in the chart to the trailing edge; a large number where it is over the fade away.</summary>
    private double ToTrailingEdge(double x, double y)
    {
        const double Reach = Fade + Radius + 0.1;
        if (Trailing(Math.Min(Half, y)) - x > 3 * Reach) return 1e9;
        int first = (int)(FromTip(Math.Min(Half, y + Reach)) * (Spanwise - 1)), last = Math.Min(Spanwise - 2, (int)(FromTip(y - Reach) * (Spanwise - 1)) + 1);
        double best = 1e18;
        int near = first;
        for (int i = first; i <= last; i++)
        {
            double t0 = i / (Spanwise - 1.0), t1 = (i + 1) / (Spanwise - 1.0);
            double ax = upperX[i * Chordwise + Chordwise - 1], ay = Half * (1 - t0 * t0), bx = upperX[(i + 1) * Chordwise + Chordwise - 1], by = Half * (1 - t1 * t1);
            double dx = bx - ax, dy = by - ay, f = Math.Clamp(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy), 0, 1);
            double ex = ax + f * dx - x, ey = ay + f * dy - y;
            if (ex * ex + ey * ey < best)
            {
                best = ex * ex + ey * ey;
                near = i;
            }
        }
        // The rail is curved: its chords lie up to 2e-5 mm off it at the tip corner, which the half circle turns into a false flat of 0.002 mm.
        double Off(double t)
        {
            double ex = Read(upperX, t, 1) - x, ey = Half * (1 - t * t) - y;
            return ex * ex + ey * ey;
        }
        double low = Math.Max(0, (near - 1) / (Spanwise - 1.0)), high = Math.Min(1, (near + 2) / (Spanwise - 1.0));
        for (int k = 0; k < 60; k++)
        {
            double a = low + (high - low) / 3, b = high - (high - low) / 3;
            if (Off(a) < Off(b)) high = b;
            else low = a;
        }
        double distance = Math.Sqrt(Off(0.5 * (low + high)));
        return distance < 1e-7 ? 0 : distance;
    }
}

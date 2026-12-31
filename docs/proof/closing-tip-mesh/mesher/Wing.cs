using CfdWorkbench.Core;

/// <summary>A point or a vector in millimetres.</summary>
readonly record struct V(double X, double Y, double Z)
{
    public static V operator +(V a, V b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static V operator -(V a, V b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static V operator *(double s, V a) => new(s * a.X, s * a.Y, s * a.Z);
    public double Dot(V b) => X * b.X + Y * b.Y + Z * b.Z;
    public V Cross(V b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
    public double Length => Math.Sqrt(Dot(this));
    public V Unit() { double l = Length; return l > 0 ? 1 / l * this : this; }
}

/// <summary>
/// The drawn wing as a function of a plan chart (x0, y): x0 runs along the drawn chord between the rails, so the rails are the chart's
/// outline and twist does not fold the nose. Interpolated (cubic) from <see cref="Placement.PlacedSections"/> in variables in which the
/// surface is smooth: the square root of the distance to the tip plane, and of the chord fraction.
/// The rule "trailing edge rounded in the mesh": the half thickness h becomes sqrt(h^2 + a^2), with a the half circle of the radius at the
/// outline, fading to nothing over <see cref="Fade"/> from the trailing edge. Thickness is added; the chord is not cut. Beside the aft end of
/// the flat tip face the half circle starts at the face's own edge: added in full there, it made a corner sharper than the drawn one.
/// </summary>
sealed class Wing
{
    const int Nt = 3001, Nu = 501;
    public const double Fade = 4.0;
    readonly double[] ux = new double[Nt * Nu], uz = new double[Nt * Nu], lx = new double[Nt * Nu], lz = new double[Nt * Nu];
    public readonly double Half, TeRadius;

    public Wing(byte[] source, double teRadius)
    {
        var (mode, half) = Placement.TipOf(source);
        if (mode != "open") throw new InvalidOperationException("The spike meshes the flat tip that the file holds.");
        Half = half * 1e3;
        TeRadius = teRadius;
        double[] etas = [.. Enumerable.Range(0, Nt).Select(i => { double t = i / (Nt - 1.0); return 1 - t * t; })];
        double[] xs = [.. Enumerable.Range(0, Nu).Select(i => { double u = i / (Nu - 1.0); return u * u; })];
        var s = Placement.PlacedSections(source, etas, xs);
        for (int i = 0; i < Nt; i++)
            for (int j = 0; j < Nu; j++)
            {
                int at = i * Nu + j;
                ux[at] = s[i].Upper[j].X * 1e3; uz[at] = s[i].Upper[j].Z * 1e3;
                lx[at] = s[i].Lower[j].X * 1e3; lz[at] = s[i].Lower[j].Z * 1e3;
            }
    }

    static (int I, double A, double B, double C, double D) Stencil(double v, int n)
    {
        double g = Math.Clamp(v, 0, 1) * (n - 1);
        int i = Math.Clamp((int)g - 1, 0, n - 4);
        double p = g - i;
        return (i, -(p - 1) * (p - 2) * (p - 3) / 6, p * (p - 2) * (p - 3) / 2, -p * (p - 1) * (p - 3) / 2, p * (p - 1) * (p - 2) / 6);
    }

    double Read(double[] table, double t, double u)
    {
        var a = Stencil(t, Nt);
        var b = Stencil(u, Nu);
        double Row(int i) { int o = i * Nu + b.I; return b.A * table[o] + b.B * table[o + 1] + b.C * table[o + 2] + b.D * table[o + 3]; }
        return a.A * Row(a.I) + a.B * Row(a.I + 1) + a.C * Row(a.I + 2) + a.D * Row(a.I + 3);
    }

    double T(double y) => Math.Sqrt(Math.Max(0, 1 - y / Half));
    public double Le(double y) => Read(ux, T(y), 0);
    public double Te(double y) => Read(ux, T(y), 1);

    /// <summary>Distance in the chart from a point to the trailing edge rail (large when it is over the fade away).</summary>
    double ToTe(double x, double y)
    {
        double reach = Fade + TeRadius + 0.1;
        if (Te(Math.Min(Half, y)) - x > 3 * reach) return 1e9;
        int first = (int)(T(Math.Min(Half, y + reach)) * (Nt - 1)), last = Math.Min(Nt - 2, (int)(T(y - reach) * (Nt - 1)) + 1);
        double best = 1e18; int near = first;
        for (int i = first; i <= last; i++)
        {
            double t0 = i / (Nt - 1.0), t1 = (i + 1) / (Nt - 1.0);
            double ax = ux[i * Nu + Nu - 1], ay = Half * (1 - t0 * t0), bx = ux[(i + 1) * Nu + Nu - 1], by = Half * (1 - t1 * t1);
            double dx = bx - ax, dy = by - ay, f = Math.Clamp(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy), 0, 1);
            double ex = ax + f * dx - x, ey = ay + f * dy - y;
            if (ex * ex + ey * ey < best) { best = ex * ex + ey * ey; near = i; }
        }
        // The rail is curved: its chords lie up to 2e-5 mm off it at the tip corner, which the half circle turns into a false flat of 0.002 mm.
        double Off(double t) { double ex = Read(ux, t, 1) - x, ey = Half * (1 - t * t) - y; return ex * ex + ey * ey; }
        double lo = Math.Max(0, (near - 1) / (Nt - 1.0)), hi = Math.Min(1, (near + 2) / (Nt - 1.0));
        for (int k = 0; k < 60; k++)
        {
            double a = lo + (hi - lo) / 3, b = hi - (hi - lo) / 3;
            if (Off(a) < Off(b)) hi = b; else lo = a;
        }
        double s = Math.Sqrt(Off(0.5 * (lo + hi)));
        return s < 1e-7 ? 0 : s;
    }

    /// <summary>The meshed surface over a chart point: upper and lower.</summary>
    public (V Upper, V Lower) At(double x0, double y)
    {
        y = Math.Clamp(y, 0, Half);
        double t = T(y), le = Read(ux, t, 0), te = Read(ux, t, 1);
        double u = Math.Sqrt(Math.Clamp((x0 - le) / (te - le), 0, 1));
        var up = new V(Read(ux, t, u), y, Read(uz, t, u));
        var lo = new V(Read(lx, t, u), y, Read(lz, t, u));
        if (TeRadius <= 0) return (up, lo);
        double s = ToTe(x0, y), r = TeRadius;
        double rim = Math.Min(s, Half - y), v = Math.Clamp((s - r) / Fade, 0, 1);
        double add = (rim < r ? Math.Sqrt(Math.Max(0, 2 * r * rim - rim * rim)) : r) * (1 - v * v * (3 - 2 * v));
        if (add <= 0) return (up, lo);
        V half = 0.5 * (up - lo), mid = 0.5 * (up + lo);
        double h = half.Length, grown = Math.Sqrt(h * h + add * add);
        V dir = h > 1e-9 ? 1 / h * half : new V(0, 0, 1);
        return (mid + grown * dir, mid - grown * dir);
    }
}

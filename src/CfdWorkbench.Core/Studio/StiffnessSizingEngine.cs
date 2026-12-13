using System.Globalization;

namespace CfdWorkbench.Core.Studio;

/// <summary>
/// Tier-0 exact closed-polygon section properties and the Tier-1 20-element coupled bend–twist Euler–Bernoulli beam (ADR-0017). Pure and
/// zero-I/O: the loft comes from <see cref="Placement"/>, the same single geometric authority the surface uses. The model is a sizing
/// estimate, never a structural sign-off (<see cref="StiffnessScope"/>).
/// </summary>
public static class StiffnessSizingEngine
{
    public const int ElementCount = 20;

    private const int ChordSamples = 41;

    // Dimensionless bend–twist coupling at 45° fibre bias; KB 12 §4 puts tailored foils at |K / sqrt(EI·GJ)| of 0.2–0.4. Inferred shortcut.
    private const double MaxCouplingRatio = 0.4;

    private const double MaxFiberBiasDeg = 45;

    /// <summary>Evaluates the loft at 21 stations and returns the 1g and 2g sizing, 21-station deflected spine included.</summary>
    public static StiffnessSizingResult Evaluate(byte[] foilDslBytes, StiffnessSpecInput spec)
    {
        ArgumentNullException.ThrowIfNull(foilDslBytes);
        ArgumentNullException.ThrowIfNull(spec);
        var laminate = StiffnessLaminates.GetLaminate(spec.LaminateId);
        RequireConstruction(spec.Construction);
        RequireInRange(spec.TotalLoadNewtons > 0 && double.IsFinite(spec.TotalLoadNewtons), nameof(spec.TotalLoadNewtons));
        RequireInRange(Math.Abs(spec.FiberBiasDeg) <= MaxFiberBiasDeg && double.IsFinite(spec.FiberBiasDeg), nameof(spec.FiberBiasDeg));
        RequireInRange(spec.SkinThicknessMeters > 0 && double.IsFinite(spec.SkinThicknessMeters), nameof(spec.SkinThicknessMeters));
        RequireInRange(double.IsFinite(spec.AerodynamicCenterFraction) && double.IsFinite(spec.ElasticAxisFraction), nameof(spec.ElasticAxisFraction));
        if (spec.LoadShape is not (StiffnessLoadShapes.Elliptic or StiffnessLoadShapes.Uniform))
            throw new ArgumentException("STIFFNESS-LOADSHAPE: unknown load shape '" + spec.LoadShape + "'.", nameof(spec));

        // One section per spine station; an element takes the mean of its two end stations (the loft is the cost, so it is read once per station).
        var etas = new double[ElementCount + 1];
        for (int index = 0; index < etas.Length; index++) etas[index] = index / (double)ElementCount;
        var samples = Placement.Sections(foilDslBytes, etas, Placement.ChordGrid(ChordSamples), CancellationToken.None);

        var inertia = new SectionInertia[samples.Count];
        for (int index = 0; index < samples.Count; index++)
            inertia[index] = ComputeSectionInertia(Outline(samples[index]), spec.Construction, spec.SkinThicknessMeters);

        double bias = spec.FiberBiasDeg * PlacementRule.RadiansPerDegree;
        double ratio = laminate.SupportsFiberBias ? MaxCouplingRatio * Math.Sin(2 * bias) : 0;
        var ei = new double[ElementCount];
        var gj = new double[ElementCount];
        var k = new double[ElementCount];
        var arm = new double[ElementCount];
        double minimumCompliance = double.PositiveInfinity;
        for (int element = 0; element < ElementCount; element++)
        {
            ei[element] = laminate.YoungModulusPa * (inertia[element].Ixx + inertia[element + 1].Ixx) / 2;
            gj[element] = laminate.ShearModulusPa * (inertia[element].J + inertia[element + 1].J) / 2;
            k[element] = ratio * Math.Sqrt(ei[element] * gj[element]);
            arm[element] = (spec.ElasticAxisFraction - spec.AerodynamicCenterFraction) * (samples[element].Frame.ChordMeters + samples[element + 1].Frame.ChordMeters) / 2;
            minimumCompliance = Math.Min(minimumCompliance, ei[element] * gj[element] - k[element] * k[element]);
        }

        var nodeY = new double[ElementCount + 1];
        for (int node = 0; node <= ElementCount; node++) nodeY[node] = samples[node].Frame.SpanMeters;
        double halfSpan = nodeY[ElementCount];
        var root = inertia[0];
        return new StiffnessSizingResult(StiffnessScope.SizingOnly, StiffnessScope.Disclosure, spec.Construction, laminate.Id, halfSpan,
            samples[0].Frame.ThicknessRatio, root, laminate.YoungModulusPa * root.Ixx, laminate.ShearModulusPa * root.J,
            ratio * Math.Sqrt(laminate.YoungModulusPa * root.Ixx * laminate.ShearModulusPa * root.J), minimumCompliance,
            LoadCase(1, nodeY, ei, gj, k, arm, spec), LoadCase(2, nodeY, ei, gj, k, arm, spec));
    }

    /// <summary>
    /// Exact Green's-theorem properties of a closed polygon (either winding). Monolithic: the whole polygon is material, <c>J</c> is the
    /// Saint-Venant constant from the Pólya–Szegő form <c>A⁴ / (40·Ip)</c> (within about 1.5 % of the exact ellipse value).
    /// Skin-over-core: a uniform skin of the given thickness along the outline, <c>J = 4·Am² / ∮(ds / t)</c> (Bredt–Batho).
    /// </summary>
    public static SectionInertia ComputeSectionInertia(IReadOnlyList<SectionPoint> polygon, string construction, double skinThicknessMeters)
    {
        ArgumentNullException.ThrowIfNull(polygon);
        RequireConstruction(construction);
        if (polygon.Count < 3) throw new ArgumentException("STIFFNESS-POLYGON: a section outline needs at least 3 points.", nameof(polygon));

        double cross = 0, cx = 0, cz = 0, ixOrigin = 0, izOrigin = 0;
        double perimeter = 0, edgeZ = 0, edgeX = 0, edgeZZ = 0, edgeXX = 0;
        for (int index = 0; index < polygon.Count; index++)
        {
            var a = polygon[index];
            var b = polygon[(index + 1) % polygon.Count];
            double c = a.X * b.Z - b.X * a.Z;
            cross += c;
            cx += (a.X + b.X) * c;
            cz += (a.Z + b.Z) * c;
            ixOrigin += (a.Z * a.Z + a.Z * b.Z + b.Z * b.Z) * c;
            izOrigin += (a.X * a.X + a.X * b.X + b.X * b.X) * c;
            double length = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
            perimeter += length;
            edgeX += length * (a.X + b.X) / 2;
            edgeZ += length * (a.Z + b.Z) / 2;
            edgeXX += length * (a.X * a.X + a.X * b.X + b.X * b.X) / 3;
            edgeZZ += length * (a.Z * a.Z + a.Z * b.Z + b.Z * b.Z) / 3;
        }

        double sign = cross < 0 ? -1 : 1;
        double enclosed = sign * cross / 2;
        if (!(enclosed > 0) || !(perimeter > 0)) throw new ArgumentException("STIFFNESS-POLYGON: the section outline encloses no area.", nameof(polygon));
        double centroidX = cx / (3 * cross);
        double centroidZ = cz / (3 * cross);
        if (construction == StiffnessConstructions.MonolithicSpar)
        {
            double ixx = sign * ixOrigin / 12 - enclosed * centroidZ * centroidZ;
            double izz = sign * izOrigin / 12 - enclosed * centroidX * centroidX;
            double j = Math.Pow(enclosed, 4) / (40 * (ixx + izz));
            return new SectionInertia(enclosed, enclosed, centroidX, centroidZ, ixx, izz, j);
        }

        RequireInRange(skinThicknessMeters > 0 && double.IsFinite(skinThicknessMeters), nameof(skinThicknessMeters));
        double skinArea = skinThicknessMeters * perimeter;
        double neutralX = edgeX / perimeter;
        double neutralZ = edgeZ / perimeter;
        double skinIxx = skinThicknessMeters * (edgeZZ - perimeter * neutralZ * neutralZ);
        double skinIzz = skinThicknessMeters * (edgeXX - perimeter * neutralX * neutralX);
        double bredtBatho = 4 * enclosed * enclosed * skinThicknessMeters / perimeter;
        return new SectionInertia(skinArea, enclosed, neutralX, neutralZ, skinIxx, skinIzz, bredtBatho);
    }

    /// <summary>
    /// Solves the clamped-root cantilever with Hermite-cubic bending and linear twist elements on the coupled law, Gauss-integrated exactly
    /// for the element-constant stiffness: a uniform load on a constant section is exact at the nodes.
    /// </summary>
    public static CoupledBeamSolution SolveCoupledBeam(CoupledBeamInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        int elements = input.ElementEi.Count;
        if (elements < 1 || input.NodeY.Count != elements + 1 || input.ElementGj.Count != elements || input.ElementK.Count != elements
            || input.ElementLiftPerLength.Count != elements || input.ElementTorquePerLength.Count != elements)
            throw new ArgumentException("STIFFNESS-BEAM: node and element arrays disagree.", nameof(input));

        int total = 3 * (elements + 1);
        var stiffness = new double[total, total];
        var force = new double[total];
        double gauss = 0.5 / Math.Sqrt(3);
        var bendRow = new double[6];
        var twistRow = new double[6];
        for (int element = 0; element < elements; element++)
        {
            double h = input.NodeY[element + 1] - input.NodeY[element];
            double ei = input.ElementEi[element], gj = input.ElementGj[element], k = input.ElementK[element];
            if (!(h > 0) || !(ei > 0) || !(gj > 0) || !(ei * gj - k * k > 0))
                throw new ArgumentException("STIFFNESS-BEAM: element " + element.ToString(CultureInfo.InvariantCulture)
                    + " needs a positive length, EI, GJ and EI·GJ − K².", nameof(input));
            twistRow[2] = -1 / h;
            twistRow[5] = 1 / h;
            for (int point = 0; point < 2; point++)
            {
                double xi = 0.5 + (point == 0 ? -gauss : gauss);
                bendRow[0] = (-6 + 12 * xi) / (h * h);
                bendRow[1] = (-4 + 6 * xi) / h;
                bendRow[3] = (6 - 12 * xi) / (h * h);
                bendRow[4] = (-2 + 6 * xi) / h;
                double weight = h / 2;
                for (int row = 0; row < 6; row++)
                    for (int column = 0; column < 6; column++)
                        stiffness[3 * element + row, 3 * element + column] += weight
                            * (ei * bendRow[row] * bendRow[column] - k * (bendRow[row] * twistRow[column] + twistRow[row] * bendRow[column])
                               + gj * twistRow[row] * twistRow[column]);
            }

            double q = input.ElementLiftPerLength[element], t = input.ElementTorquePerLength[element];
            int at = 3 * element;
            force[at] += q * h / 2;
            force[at + 1] += q * h * h / 12;
            force[at + 2] += t * h / 2;
            force[at + 3] += q * h / 2;
            force[at + 4] -= q * h * h / 12;
            force[at + 5] += t * h / 2;
        }

        var free = SolveClamped(stiffness, force);
        int nodes = elements + 1;
        var deflection = new double[nodes];
        var slope = new double[nodes];
        var washout = new double[nodes];
        for (int node = 1; node < nodes; node++)
        {
            deflection[node] = free[3 * node - 3];
            slope[node] = free[3 * node - 2];
            washout[node] = free[3 * node - 1];
        }

        return new CoupledBeamSolution(input.NodeY.ToArray(), deflection, slope, washout);
    }

    private static StiffnessLoadCase LoadCase(double factor, double[] nodeY, double[] ei, double[] gj, double[] k, double[] arm, StiffnessSpecInput spec)
    {
        double halfSpan = nodeY[ElementCount];
        double semispanLoad = factor * spec.TotalLoadNewtons / 2;
        var lift = new double[ElementCount];
        var torque = new double[ElementCount];
        for (int element = 0; element < ElementCount; element++)
        {
            double share = spec.LoadShape == StiffnessLoadShapes.Uniform
                ? (nodeY[element + 1] - nodeY[element]) / halfSpan
                : (EllipticIntegral(nodeY[element + 1] / halfSpan) - EllipticIntegral(nodeY[element] / halfSpan)) / (Math.PI / 4);
            lift[element] = semispanLoad * share / (nodeY[element + 1] - nodeY[element]);
            torque[element] = -lift[element] * arm[element];
        }

        var solved = SolveCoupledBeam(new CoupledBeamInput(nodeY, ei, gj, k, lift, torque));
        var spine = new DeflectedStation[ElementCount + 1];
        for (int node = 0; node <= ElementCount; node++)
            spine[node] = new DeflectedStation(node / (double)ElementCount, nodeY[node], solved.Deflection[node],
                -solved.WashoutRadians[node] / PlacementRule.RadiansPerDegree);
        var tip = spine[ElementCount];
        return new StiffnessLoadCase(factor, tip.DeflectionZ, 100 * tip.DeflectionZ / halfSpan, tip.TwistDeg, spine);
    }

    // ∫ sqrt(1 − u²) du from 0 to u: the elliptic lift area, so the element loads sum to the semispan load exactly.
    private static double EllipticIntegral(double u) => 0.5 * (u * Math.Sqrt(Math.Max(0, 1 - u * u)) + Math.Asin(Math.Min(1, u)));

    private static SectionPoint[] Outline(SectionSample sample)
    {
        double chord = sample.Frame.ChordMeters;
        int count = sample.X.Count;
        var outline = new SectionPoint[2 * count];
        for (int index = 0; index < count; index++)
        {
            double x = sample.X[index] * chord;
            outline[index] = new SectionPoint(x, (sample.Camber[index] + sample.Thickness[index] / 2) * chord);
            outline[2 * count - 1 - index] = new SectionPoint(x, (sample.Camber[index] - sample.Thickness[index] / 2) * chord);
        }

        return outline;
    }

    // Gaussian elimination with partial pivoting on the clamped system (the root node's three DOFs removed).
    private static double[] SolveClamped(double[,] stiffness, double[] force)
    {
        int size = force.Length - 3;
        var a = new double[size, size + 1];
        for (int row = 0; row < size; row++)
        {
            for (int column = 0; column < size; column++) a[row, column] = stiffness[row + 3, column + 3];
            a[row, size] = force[row + 3];
        }

        for (int pivot = 0; pivot < size; pivot++)
        {
            int best = pivot;
            for (int row = pivot + 1; row < size; row++)
                if (Math.Abs(a[row, pivot]) > Math.Abs(a[best, pivot])) best = row;
            if (!(Math.Abs(a[best, pivot]) > 0)) throw new InvalidOperationException("STIFFNESS-BEAM: the clamped beam system is singular.");
            if (best != pivot)
                for (int column = pivot; column <= size; column++) (a[pivot, column], a[best, column]) = (a[best, column], a[pivot, column]);
            for (int row = pivot + 1; row < size; row++)
            {
                double factor = a[row, pivot] / a[pivot, pivot];
                if (factor == 0) continue;
                for (int column = pivot; column <= size; column++) a[row, column] -= factor * a[pivot, column];
            }
        }

        var solution = new double[size];
        for (int row = size - 1; row >= 0; row--)
        {
            double sum = a[row, size];
            for (int column = row + 1; column < size; column++) sum -= a[row, column] * solution[column];
            solution[row] = sum / a[row, row];
        }

        return solution;
    }

    private static void RequireConstruction(string construction)
    {
        if (construction is not (StiffnessConstructions.MonolithicSpar or StiffnessConstructions.SkinOverCore))
            throw new ArgumentException("STIFFNESS-CONSTRUCTION: unknown construction '" + construction + "'.", nameof(construction));
    }

    private static void RequireInRange(bool condition, string name)
    {
        if (!condition) throw new ArgumentOutOfRangeException(name, "STIFFNESS-RANGE: " + name + " is outside its admitted range.");
    }
}

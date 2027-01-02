using System.Globalization;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// A mesh around a half wing, as OpenFOAM polyMesh arrays (FR-057; Ruling 327 D2). Faces are polygons in
/// <see cref="FaceNodes"/> from <see cref="FaceStart"/>; internal faces come first in upper-triangular order, then each patch.
/// </summary>
public sealed record StructuredWingMeshData
{
    public required double[] X { get; init; }
    public required double[] Y { get; init; }
    public required double[] Z { get; init; }
    public required int[] FaceStart { get; init; }
    public required int[] FaceNodes { get; init; }
    public required int[] Owner { get; init; }
    public required int[] Neighbour { get; init; }
    public required IReadOnlyList<(string Name, string Type, int Start, int Count)> Patches { get; init; }
    public required int Cells { get; init; }
    public required int WingStations { get; init; }
    public required int Stations { get; init; }
    public required int WallNodesPerSection { get; init; }
    public required double TipChordMeters { get; init; }
    /// <summary>Each cell's column: below <see cref="CoreColumnStart"/> a C-grid column (tangential index x <see cref="RadialCells"/> + radial index), from it a core column.</summary>
    public required int[] CellColumn { get; init; }
    public required int RadialCells { get; init; }
    public required int CoreColumnStart { get; init; }
    public required int CoreCells { get; init; }
    /// <summary>The teardrop's pole fan, read by the mesh survey (FR-082): the fan's arc (m), the pole's angle (degrees), the lines into
    /// the pole, the first seam gap beside it (m), and the LE arc it was built with (degrees). Not written to the mesh.</summary>
    internal (double FanArc, double PoleAngleDegrees, int LinesIntoPole, double FirstSeamGap, double LeArcDegrees) PoleFan { get; init; }
    public int Points => X.Length;
    public int Faces => FaceStart.Length - 1;
}

/// <summary>
/// The structured mesh route for the 3D wing (FR-057). The unstructured routes (cfMesh, Gmsh, snappyHexMesh) failed R1-R5 at
/// the sharp trailing edge and the tip edges (forensic review rev2 §4.2); the 2D C-grid passed. This route extends that
/// C-grid along the span.
/// <list type="bullet">
/// <item><b>Stations.</b> Every spanwise station is a plane y = const. A wing station carries the product's own section
/// (<see cref="Placement.PlacedSections"/>, one placement authority), sampled at one set of chord fractions on both surfaces,
/// so an upper and a lower wall node pair up by index.</item>
/// <item><b>C-grid.</b> In each plane: the wall loop plus a wake cut from the sharp trailing edge; lines leave each node along
/// the wall normal (first cell <c>2 x FirstLayerHeightMeters</c>) and bend to a C far field.</item>
/// <item><b>Core.</b> Beyond the flat tip cap the region inside the outline is fluid: each wall node is joined to a seam
/// point on the mean line (the trailing-edge line and both seam ends merge, so the cells there are prisms). Away from the cap
/// the outline and the core fatten toward a circle as the station spacing grows, so no cell is thinner than the spacing
/// over the aspect target (checkMesh fails an aspect ratio above 1000).</item>
/// <item><b>Coarsening.</b> A column of cells whose in-plane size is large for the local station spacing skips stations
/// (nested station sets, one level per column); the faces between levels carry the finer side's nodes (hanging nodes, as
/// snappyHexMesh writes them). Without it the tip clustering would put 0.3 m far-field cells on micrometre steps.</item>
/// </list>
/// Pure; no I/O. The gate (R1-R5) measures the written mesh as for every other route.
/// </summary>
public static class StructuredWingMesh
{
    /// <summary>
    /// Part of the mesh hash: runs with one mesh hash are compared sample by sample. Bump it on any change that moves a node of any height.
    /// The node pins in the Core harness hold each fixture's content hash at its revision. 1 (no revision in the hash): e0922959. 2: the first
    /// cell thins at the tip edge (FR-068). 3: the seams beside the LE pole are graded, the far points are the root's at every station, and the
    /// tip's coarse station group is a whole step (FR-074: the mesh refines uniformly and passes the gate at every level). 4: the first cell thins
    /// further at the tip's leading-edge corner (FR-077, for 6 to 25 knots on one mesh; above that see FirstLayerHeightFor), and the lengths follow
    /// the wing's chords (Options.ForWing: a tapered wing failed the gate). 5 (FR-201) moves no node. Under 4, c996191d first adapted a tip chord under 48 mm or a steep tip corner, 7af2334a
    /// changed very small ones (a chord under 4.8 mm, or relaxed to 0.1 mm) and b821a87d all of them, so one revision-4 hash names three meshes or more there; from 5 it names one. No other tip moved.
    /// Not revisions: FR-082's thinner first cell (its height is in the hash) and FR-160's 1.00 um cell (keyed under 1.15 um, DerivedFor.HeldH1);
    /// their commits changed the generator under revision 4 for first cells under 1.25 um.
    /// </summary>
    public const int Revision = 5;

    /// <summary>
    /// The first-cell centre of the product's wing mesh (metres) for a speed and a water: one mesh up to 25 knots in salt water at 15 C, and
    /// a thinner one above that. The gate's y+ p95 (limit 1) sets both: on 1.4 um it was 0.903 at 25 knots (run e79d04ea), and growing as
    /// speed over viscosity to the power 0.93 (runs at 7 and 12.86 m/s) it is 1.07 at 30 knots; on 1.25 um that is 0.96. The thinner
    /// mesh is not used throughout: fewer random wings pass the mesh limits on it (FR-083; the counts: SurveyPasses in
    /// StructuredWingMeshTests). 1.2 um left two faces of
    /// the example without ten prism layers.
    /// Above the thin cell's own checked point (<see cref="ThinLayerMaxUnitReynolds"/>) the cell is thinner again (FR-082): run def899b6, 25
    /// knots in salt water at 25 C, read p95 1.005 on 1.25 um. Each height keeps the cases below its switch on their mesh, so no checked
    /// run's mesh moves (Ruling 347 item 9; docs/proof/fr082-warm-water/design-thinner-cell.md).
    /// </summary>
    public static double FirstLayerHeightFor(double speed, double nu) => FirstLayerHeightFor(speed, nu, CheckedAngleDegrees);

    /// <summary>
    /// Ruling 363 §2.4 &amp; #92: whether the 3D structured wing case selects <see cref="WallTreatmentKind.SpaldingAllYPlus"/>
    /// (<c>nutUSpaldingWallFunction</c>, <c>EffectiveRevision = 4</c>) rather than default <see cref="WallTreatmentKind.WallResolved"/>
    /// (<c>EffectiveRevision = 3</c>). Preserves <c>WallResolved</c> across all proven points — <c>h &gt;= 1.40 um</c>,
    /// <c>30 kn &lt;= 3 deg 15 C</c>, and <c>R1</c>-<c>R4</c> (<c>|alpha| &lt;= 6 deg &amp;&amp; X &lt;= ThinnerLayerMaxUnitReynolds</c>,
    /// excluding the <c>1.25 um</c> <c>ee4eb867</c> zone <c>3 deg &lt; |alpha| &lt;= 6 deg</c> above <c>ThinLayerMaxUnitReynolds / 1.06</c>).
    /// </summary>
    public static bool RequiresSpaldingWallLaw(double speed, double nu, double alphaDeg)
    {
        double x = speed / nu, size = Math.Abs(alphaDeg);
        if (x > ThinnerLayerMaxUnitReynolds) return true;
        if (size > CheckedMaxAngleDegrees)
            return FirstLayerHeightFor(speed, nu, alphaDeg) < Options.ReferenceFirstLayerHeightMeters;
        if (size > CheckedAngleDegrees && x > ThinLayerMaxUnitReynolds / ThinLayerAngleFactor && x <= ThinLayerMaxUnitReynolds)
            return true;
        return false;
    }

    internal const double ThinLayerAngleFactor = 1.06;

    /// <summary>
    /// The first-cell centre for a speed, a water and an angle of attack (FR-160, Ruling 358 §3): the largest of 1.40, 1.25, 1.15 and
    /// 1.00 um whose modelled y+ p95 is at most <see cref="FirstCellP95Target"/>, from <see cref="ModelledP95"/>. Inside the checked
    /// range (|angle| up to 6 degrees, speed over viscosity up to R1's point and 0.1 %) it is the switches above instead, so no checked
    /// run's mesh moves (Ruling 347 item 9): the model puts 30 knots at 15 C on 1.15 um (p95 0.959 on 1.25 um, against 0.954
    /// measured and passed) and R3's 6 degrees on 1.00 um. Where no height meets the target it is the thinnest, and the gate decides.
    /// The angle enters as its size, so -4 degrees thins as +4 does (FR-136).
    /// </summary>
    public static double FirstLayerHeightFor(double speed, double nu, double alphaDeg)
    {
        double x = speed / nu, size = Math.Abs(alphaDeg);
        if (size <= CheckedMaxAngleDegrees && x <= ThinnerLayerMaxUnitReynolds)
            return x <= StandardLayerMaxUnitReynolds ? Options.ReferenceFirstLayerHeightMeters
                : x <= ThinLayerMaxUnitReynolds ? ThinFirstLayerHeightMeters
                : ThinnerFirstLayerHeightMeters;
        foreach (double h in Heights)
            if (ModelledP95(h, x, size) <= FirstCellP95Target) return h;
        return Heights[^1];
    }

    /// <summary>The first-cell heights operating-point sizing selects from, largest first (Ruling 363 §2.3 caps sizing at 1.15 um for its survey coverage: SurveyPasses in StructuredWingMeshTests).</summary>
    internal static readonly double[] Heights = [Options.ReferenceFirstLayerHeightMeters, ThinFirstLayerHeightMeters, ThinnerFirstLayerHeightMeters];

    internal const double FinestFirstLayerHeightMeters = 1.00e-6;

    /// <summary>The y+ p95 a first cell is sized for: the gate's limit is 1, and 0.95 leaves the model's error room (Ruling 358 §3).</summary>
    internal const double FirstCellP95Target = 0.95;

    /// <summary>The angle the two-argument rule sizes for: every checked run before FR-160 that used it was at 3 degrees or sized as one.</summary>
    internal const double CheckedAngleDegrees = 3.0;

    /// <summary>The largest angle size the switches were checked at with their speeds: R3 and R4 and run e272b6f4 at 6 degrees.</summary>
    internal const double CheckedMaxAngleDegrees = 6.0;

    /// <summary>Speed over viscosity (1/m) up to which the thinner cell's switch holds: R1's point (25 knots, 25 C salt) times 1.001.</summary>
    internal const double ThinnerLayerMaxUnitReynolds = R1UnitReynolds * 1.001;

    private const double R1UnitReynolds = 1.37239e7;

    /// <summary>
    /// The modelled y+ p95 on a first cell <paramref name="h"/> at speed over viscosity <paramref name="x"/> and angle size
    /// <paramref name="angleSize"/> (degrees). Anchored on R1 (run 8444f0fa: 1.15 um, 1.37239e7 per metre, 3 degrees, p95 0.929), linear in
    /// h, as X to the power 0.93 (FR-077's runs at 7 and 12.86 m/s), and 1.0516 per 3 degrees above 3 (Ruling 358 §3). Inferred: a model,
    /// not a measurement; the gate measures every run's y+.
    /// </summary>
    internal static double ModelledP95(double h, double x, double angleSize) =>
        0.929 * (h / ThinnerFirstLayerHeightMeters) * Math.Pow(x / R1UnitReynolds, 0.93) * Math.Pow(1.0516, Math.Max(0, angleSize - 3) / 3);

    /// <summary>
    /// Speed over viscosity (1/m) up to which the thin layer is used: the fastest point it was checked at, 30 knots in salt water at 15 C
    /// (runs 8c31ebd5 and 5da10f9f), times 1.001, as Ruling 342 computed its limit then (1.29909e7). It stays here when that limit moves:
    /// it is where the thin cell's cases are, not where the evidence ends. The 15 C salt viscosity is the water table's (a check ties it).
    /// </summary>
    internal const double ThinLayerMaxUnitReynolds = 30 * DisciplinePresets.KnotsToMps / 1.1892e-6 * 1.001;

    internal const double ThinFirstLayerHeightMeters = 1.25e-6;

    // assume: 1.15 um meshes within the gate's limits on the wings the product meshes. Measured on two wings: the example and the tapered
    // wing pass at 1.15 um with option B and the pole fix (probe of 2026-12-16 09:51; both node-pinned). Not measured on random wings:
    // the 96-mesh survey would confirm it. 1.15 um is the decision rule's answer (docs/proof/fr082-warm-water/design-thinner-cell.md):
    // at 1.10 um the LE-corner cap step read 70.15 and 70.03 degrees, over 70.0. The pole's skewness followed the chordwise node count:
    // with M, the step and the pole cell unchanged it rose 3.894 to 4.044; holding the fan's arc (PoleFanLeArc) gave 3.904. If the
    // survey fails a wing, a run there (only
    // `--beyond-checked-limit` reaches it) stops at the mesh gate on that wing, and the pass rule takes its fallback target.
    internal const double ThinnerFirstLayerHeightMeters = 1.15e-6;

    /// <summary>Speed over viscosity (1/m) up to which the standard layer is used: 25 knots in salt water at 15 C, 12.861 / 1.1892e-6, and 2 % so a rounded 25 stays on it.</summary>
    private const double StandardLayerMaxUnitReynolds = 1.103e7;

    /// <summary>
    /// The knobs, in chords unless named otherwise, for a wing of 0.12 m chords; <see cref="ForWing"/> fits them to another. Flagged:
    /// engineering choices measured by the gate, not derived.
    /// </summary>
    public sealed record Options
    {
        public double NoseSpacingChords { get; init; } = 0.002;
        public double TrailingEdgeSpacingChords { get; init; } = 0.003;
        /// <summary>
        /// The first wall spacing at the TE, in chords (0.12 mm on a 0.12 m chord), and its growth. The gate counts a prism layer
        /// only while the cell is under half its face's width tall: at 8 um, the tip cap's faces by the sharp TE were a few
        /// microns wide, and the wing's faces there (8 um by the 20 um tip stations) held 1 to 9 layers.
        /// </summary>
        public double TrailingEdgeFirstSpacingChords { get; init; } = 1e-3;
        public double TrailingEdgeClusterGrowth { get; init; } = 1.2;
        public double MaxSpacingChords { get; init; } = 0.015;
        public double ChordwiseGrowth { get; init; } = 1.12;
        public double LayerGrowth { get; init; } = 1.18;
        /// <summary>The wall-normal cell size where the layer growth hands over to the far-field growth (metres).</summary>
        public double LayerHandoverMeters { get; init; } = 0.002;
        public int FarFieldCells { get; init; } = 18;
        public double WakeGrowth { get; init; } = 1.18;
        public double WakeEndFirstCellChords { get; init; } = 0.02;
        /// <summary>Beyond the tip, the smallest in-plane cell is the station spacing over this (and the core fattens to keep it).</summary>
        public double AspectTarget { get; init; } = 300;
        /// <summary>
        /// Beyond the tip, the first cell off the outline is the station spacing over this. The stations there grow by
        /// <see cref="BeyondTipCoarseGrowth"/>, and a cell this many times longer than thick whose thickness changes by that
        /// ratio along its length is a wedge whose centre slides off its neighbour's (at 300 and 1.25, 80 degrees).
        /// </summary>
        public double BeyondTipLayerAspect { get; init; } = 40;
        /// <summary>Beyond the tip, the station step above which the first layer height stops growing (metres).</summary>
        public double BeyondTipLayerStepCapMeters { get; init; } = 0.02;
        /// <summary>
        /// A column is coarsened where its largest in-plane edge passes this many station spacings (checkMesh fails an aspect ratio
        /// above 1000). A coarsened column's side faces split at its finer neighbours' stations, so a column that starts on the
        /// cap has no prism layers by the gate's measure: the cap's seam cells, 2.64 mm over 2.8 um (943), stay below this.
        /// </summary>
        public double CoarsenAbove { get; init; } = 960;
        /// <summary>A coarsened column's station spacing is at least its largest in-plane edge over this.</summary>
        public double CoarseAspect { get; init; } = 600;
        public double TipStationSpacingMeters { get; init; } = 2.0e-5;
        public double SpanwiseGrowth { get; init; } = 1.18;
        /// <summary>
        /// The wall cell at the tip edge, as a fraction of the first layer height, and the distance either side of the tip over
        /// which it eases back to 1 (metres). The flow turning round the edge raises the wall shear on the wing's last strips:
        /// run 4a45403d measured y+ 2.064 there (gate limit 2), 1.50 on the cap and 0.89 inboard (FR-068). Thinning the layer
        /// everywhere instead broke the aspect limit on the cap. This meets the gate; it does not resolve the edge: the shear at a
        /// sharp edge is singular (measured about s^-0.2 with distance from it), so a finer tip spacing raises y+ again (FR-064).
        /// Chordwise cells of 1.8 mm cap this near 0.65 (aspect 1000).
        /// </summary>
        public double TipEdgeLayerFraction { get; init; } = 0.7;
        public double TipEdgeLayerSpanMeters { get; init; } = 0.008;
        /// <summary>
        /// The wall cell at the tip's leading-edge corner, as a fraction of the one its surface has without this (the wing's last strips
        /// and the cap), easing back to 1 within <see cref="TipCornerExtentChords"/> of the corner in the section's plane and
        /// <see cref="TipCornerSpanMeters"/> either side of the tip. At 7 m/s the wall shear peaks there (y+ 1.48, against 0.95 on the rest of
        /// the cap and 0.89 inboard), so scaled to 25 knots these 28 faces alone were over the gate's 2 (FR-077). The corner's cells are
        /// 0.2 to 0.6 mm long, so they take a thinner layer; over the whole cap it broke the aspect limit. Not a resolved corner: see above.
        /// At 0.5, or eased over 1 mm of span (where the step past the tip sets the first cell), a 1.15 refinement passed 70 degrees.
        /// </summary>
        public double TipCornerLayerFraction { get; init; } = 0.6;
        public double TipCornerExtentChords { get; init; } = 0.06;
        public double TipCornerSpanMeters { get; init; } = 5.0e-4;
        /// <summary>
        /// The part of the wall layers, from the wall, over which the corner's thinning fades to none. Carried to the layers' end
        /// (1.18 raised to 1.21 all the way) it slid nodes 5 mm off the wall by 0.35 mm over the 0.5 mm ease: cells tilted 47 degrees.
        /// </summary>
        public double TipCornerLayerDepth { get; init; } = 0.75;
        public int CapFineLayers { get; init; } = 14;
        public double CapFineGrowth { get; init; } = 1.05;
        public double BeyondTipCoarseSizeMeters { get; init; } = 4.0e-4;
        public double BeyondTipCoarseGrowth { get; init; } = 1.15;
        public double BeyondTipMaxSpacingMeters { get; init; } = 0.15;
        /// <summary>
        /// Cells on each core line, wall node to seam. A line starts at the first layer height and spans up to the tip's
        /// half-thickness (7 mm): at 8 its last cell was 4.6 mm, coarsened at the cap (see <see cref="CoarsenAbove"/>).
        /// </summary>
        public int CoreCells { get; init; } = 16;
        /// <summary>Beyond the tip, the distance past the tip by which the outline has become the teardrop (metres).</summary>
        public double MorphSpanMeters { get; init; } = 0.5;
        /// <summary>Beyond the tip, the distance over which the morph eases in from rest (metres): see MorphRamp.</summary>
        public double MorphEaseInMeters { get; init; } = 0.015;
        public double TipThickeningExponent { get; init; } = 0.7;
        public double TipThickeningReferenceMeters { get; init; } = 0.002;
        /// <summary>The whole-mesh refinement factor <see cref="Refined"/> applied (1: none); it also divides the first layer.</summary>
        public double Refinement { get; init; } = 1.0;

        /// <summary>
        /// The mesh refined as a whole by <paramref name="r"/> for a grid convergence study (FR-074): every spacing and the first
        /// layer divided by r, every cell count times r (the core's from the first layer, see CoreCellsFor), every growth ratio
        /// to the power 1 / r, so each direction's cells shrink by about r. Shape settings stay: aspect targets (they tie in-plane cells to the station step, which scales), the layer
        /// handover distance, the morph and tip thickening (the outline), and the tip-edge layer fraction and span. r below 1
        /// coarsens, and the layer growth then passes the gate's 1.2 expansion limit (1.18^1.15 = 1.21).
        /// </summary>
        public Options Refined(double r)
        {
            if (!(double.IsFinite(r) && r > 0)) throw new ContractError("CFD-CASE-STUDY", "The refinement factor must be positive.");
            double L(double v) => v / r;
            double G(double g) => Math.Pow(g, 1.0 / r);
            int N(int n) => Math.Max(1, (int)Math.Round(n * r));
            return this with
            {
                NoseSpacingChords = L(NoseSpacingChords), TrailingEdgeSpacingChords = L(TrailingEdgeSpacingChords),
                TrailingEdgeFirstSpacingChords = L(TrailingEdgeFirstSpacingChords), MaxSpacingChords = L(MaxSpacingChords),
                WakeEndFirstCellChords = L(WakeEndFirstCellChords), BeyondTipLayerStepCapMeters = L(BeyondTipLayerStepCapMeters),
                TipStationSpacingMeters = L(TipStationSpacingMeters), BeyondTipCoarseSizeMeters = L(BeyondTipCoarseSizeMeters),
                BeyondTipMaxSpacingMeters = L(BeyondTipMaxSpacingMeters),
                TrailingEdgeClusterGrowth = G(TrailingEdgeClusterGrowth), ChordwiseGrowth = G(ChordwiseGrowth), LayerGrowth = G(LayerGrowth),
                WakeGrowth = G(WakeGrowth), SpanwiseGrowth = G(SpanwiseGrowth), CapFineGrowth = G(CapFineGrowth),
                BeyondTipCoarseGrowth = G(BeyondTipCoarseGrowth),
                FarFieldCells = N(FarFieldCells), CapFineLayers = N(CapFineLayers),
                Refinement = Refinement * r
            };
        }

        /// <summary>
        /// The settings for a wing of these chords and this tip thickness (a fraction of the chord). The values above are the example
        /// wing's, whose root and tip chords are both <see cref="ReferenceChordMeters"/>; used unchanged on another wing they broke the
        /// gate. Past the tip the first layer's cap and the largest step follow the tip chord: the teardrop's lines shrink with the
        /// tip, and 16 core cells of 0.5 mm squeezed into 2.8 mm gave an aspect ratio of 2426 on an 80 mm tip. The TE spacings keep
        /// their length on a narrower tip (the cap's faces there are measured against a layer that does not shrink), less on a tip
        /// thinner than 12 %, whose flatter TE fan sits further along its faces. The chordwise spacing stays under 1000 first layers:
        /// 1.8 mm at the tip, where the layer is thinned, and 2.6 mm at the root. Not every wing passes: the survey counts random ones, with
        /// roots of 100 to 200 mm, tips of 50 to 120 mm and 9 to 15 % thickness (FR-083; SurveyPasses in StructuredWingMeshTests).
        /// </summary>
        internal Options ForWing(double rootChord, double tipChord, double tipThickness)
        {
            double tip = tipChord / ReferenceChordMeters;
            double maxScale = Math.Min(1, Math.Min(ReferenceChordMeters / tipChord, 1.44 * ReferenceChordMeters / rootChord));
            double maxSpacing = MaxSpacingChords * maxScale;
            double te = Math.Max(1, 1 / tip) * Math.Sqrt(Math.Min(1, tipThickness / 0.12));
            if (tipChord >= NarrowTipChordMeters)
            {
                return this with
                {
                    BeyondTipLayerStepCapMeters = BeyondTipLayerStepCapMeters * tip, BeyondTipMaxSpacingMeters = BeyondTipMaxSpacingMeters * tip,
                    TrailingEdgeSpacingChords = TrailingEdgeSpacingChords * te, TrailingEdgeFirstSpacingChords = TrailingEdgeFirstSpacingChords * te,
                    MaxSpacingChords = maxSpacing
                };
            }

            // Narrow/high-taper tips (< 48 mm): bound TE amplification to 2.6x (the 50 mm survey tip ratio) so ChordFractions always
            // splits the last interval into a multi-step TE cluster below MaxSpacingChords, widen nose chord fraction modestly so tip LE
            // faces hold 20+ prism layers, adapt core cell count to physical tip half-thickness, hold gentle cap-normal growth through
            // 30 prism layers, and scale morph span with tip chord while keeping MorphEaseInMeters intact.
            double teBounded = Math.Min(te, 2.6);
            double noseScale = Math.Clamp(0.036 / tipChord, 1.0, 1.32);
            double halfTip = 0.5 * tipChord * tipThickness;
            int narrowCore = halfTip < 0.0032
                ? Math.Clamp((int)Math.Round(CoreCells * Math.Sqrt(halfTip / 0.0040)), 6, CoreCells)
                : CoreCells;
            double morphScale = Math.Clamp(tip / 0.3, 0.6, 1.0);
            double beyondScale = Math.Max(tip, 0.04);
            return this with
            {
                NoseSpacingChords = NoseSpacingChords * noseScale,
                BeyondTipLayerStepCapMeters = BeyondTipLayerStepCapMeters * beyondScale,
                BeyondTipMaxSpacingMeters = BeyondTipMaxSpacingMeters * beyondScale,
                TrailingEdgeSpacingChords = TrailingEdgeSpacingChords * teBounded,
                TrailingEdgeFirstSpacingChords = TrailingEdgeFirstSpacingChords * teBounded,
                MaxSpacingChords = maxSpacing,
                TipStationSpacingMeters = TipStationSpacingMeters * NarrowTipStationScale,
                CoreCells = narrowCore,
                CapFineLayers = Math.Max(CapFineLayers, (int)Math.Round(30 * Refinement)),
                CapFineGrowth = Math.Min(CapFineGrowth, Math.Pow(1.005, 1.0 / Refinement)),
                MorphSpanMeters = MorphSpanMeters * morphScale
            };
        }

        internal const double ReferenceChordMeters = 0.12;
        internal const double NarrowTipChordMeters = 0.048;
        internal const double SteepTipSlopeThreshold = 0.55;
        internal const double NarrowTipStationScale = 1.36;
        /// <summary>The first-cell centre the lengths above were fitted at (metres), and the product's standard one.</summary>
        internal const double ReferenceFirstLayerHeightMeters = 1.4e-6;
    }

    private enum Patch : byte { Internal, Wing, Symmetry, FarField }

    private static readonly string[] PatchNames = ["", "wing", "symmetry", "farfield"];
    private static readonly string[] PatchTypes = ["", "wall", "symmetryPlane", "patch"];

    /// <summary>
    /// Returns <paramref name="source"/> with <c>tip rounded</c> normalized to <c>tip open</c> so structured-mesh R5 reference
    /// checks compare against the flat loft cap at <c>y = halfSpan</c> closed by <see cref="Build"/>. Leaves <c>tip open</c> bytes untouched.
    /// </summary>
    public static byte[] FlatTipLoftSource(byte[] source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var (tipMode, _) = Placement.TipOf(source);
        return string.Equals(tipMode, "rounded", StringComparison.Ordinal)
            ? FoilSource.PatchTipCap(source, "open")
            : source;
    }

    /// <summary>
    /// The X length (m) of the wing's largest section: the chord the mesh gate measures the domain in (G-09, Ruling 383). It is the root's
    /// for a wing that is widest there, digit for digit. The mesher sizes the domain by the root's.
    /// </summary>
    public static double LargestChordMeters(byte[] source) =>
        Placement.PlacedSections(source, [.. Enumerable.Range(0, 1001).Select(i => i / 1000.0)], [0.0, 1.0]).Max(RootChordMeters);

    /// <summary>The root section's X length (m): the chord the domain is sized by (Ruling 379).</summary>
    public static double RootChordMeters(byte[] source) =>
        RootChordMeters(Placement.PlacedSections(source, [0.0], Placement.ChordGrid(2001))[0]);

    private static double RootChordMeters(PlacedSection root) => root.Upper[^1].X - root.Upper[0].X;

    private sealed record WallPlan(Options Options, Derived Derived, double HalfSpan, double RootChord, double TipChord, bool AdaptTip,
        double[] ChordFractions, double[]? ThinChordFractions, List<double> Y, IReadOnlyList<PlacedSection> Sections);

    /// <summary>
    /// The wall the mesher makes: its sections and their stations, the last of them the flat cap's plane, and whether the tip's sections were
    /// changed for it. <see cref="Build"/> meshes these same sections, less the points that its coarse columns skip.
    /// </summary>
    internal static (IReadOnlyList<double> Y, IReadOnlyList<PlacedSection> Sections, bool TipAdapted) Wall(byte[] source, double firstLayerHeightMeters,
        Options? options = null, CancellationToken cancellation = default)
    {
        var plan = PlanWall(source, firstLayerHeightMeters, options, cancellation);
        return (plan.Y, plan.Sections, plan.AdaptTip);
    }

    /// <summary>
    /// Whether today's <see cref="Wall"/> is that of an earlier <see cref="Revision"/>, so that a run of it can still be measured (FR-200). Three
    /// commits moved an adapted tip under revision 4, so there it is not known. A revision that moves the wall takes the older rows away.
    /// </summary>
    public static bool WallStandsFor(int revision, bool tipAdapted) => revision == 5 || revision == 4 && !tipAdapted;

    /// <summary>Whether the mesher changes this wing's tip sections: a narrow tip, or edges that run steeply across the span near it.</summary>
    internal static bool AdaptsTip(byte[] source)
    {
        var tip = Placement.PlacedSections(source, [1.0], [0.0, 1.0])[0];
        return tip.Upper[^1].X - tip.Upper[0].X < Options.NarrowTipChordMeters || MaxOuterPlanformSlope(source, Placement.TipOf(source).HalfSpanMeters, default) > Options.SteepTipSlopeThreshold;
    }

    private static WallPlan PlanWall(byte[] source, double firstLayerHeightMeters, Options? options, CancellationToken cancellation)
    {
        var o = options ?? new Options();
        Guard.Require(double.IsFinite(firstLayerHeightMeters) && firstLayerHeightMeters > 0, "CFD-CASE-NONFINITE");
        var (tipMode, halfSpan) = Placement.TipOf(source);
        if (tipMode is not ("open" or "rounded"))
            throw new ContractError("CFD-MESH-TIP", $"The structured wing mesh requires a finite-chord ('open' or 'rounded') tip; this wing's tip is '{tipMode}'.");
        var derived = DerivedFor(firstLayerHeightMeters, o);
        double h1 = derived.H1;
        var oIn = o;

        // 1. Chord fractions from the root section's upper-surface arc length (one set for every station and both surfaces).
        var ends = Placement.PlacedSections(source, [0.0, 1.0], Placement.ChordGrid(2001), cancellation);
        var fine = ends[0];
        double rootChord = RootChordMeters(fine), rawTipChord = ends[1].Upper[^1].X - ends[1].Upper[0].X;
        Guard.Require(rootChord > 0, "CFD-CASE-NONFINITE");
        if (!(rawTipChord >= 1e-3)) throw new ContractError("CFD-MESH-TIP", "The structured wing mesh needs a tip chord of at least 1 mm.");
        double rawTipHalfZ = 0.5 * Enumerable.Range(0, Math.Min(ends[1].Upper.Count, ends[1].Lower.Count)).Max(i => ends[1].Upper[i].Z - ends[1].Lower[i].Z);
        double tipChord = rawTipChord;
        double tipThickness = 2.0 * rawTipHalfZ / rawTipChord;

        // Spanwise wing stations depend only on halfSpan, TipStationSpacingMeters, h1, and wing spanwise growth.
        // On narrow/steep tips, keep TipStationSpacingMeters within 1.36x at kTip (preserving MinWeight >= 0.05 across y = halfSpan) while
        // growing tip strips faster below 260 um (1.38 vs 1.18, returning to 1.18 inboard and keeping BeyondStations <= 1.18 <= 1.20)
        // so narrow-chord tip strips carry >= 20 prism layers without non-planar wall quads on curving inboard stations.
        double thin = Math.Min(1, firstLayerHeightMeters / Options.ReferenceFirstLayerHeightMeters);
        bool steepTip = MaxOuterPlanformSlope(source, halfSpan, cancellation) > Options.SteepTipSlopeThreshold;
        bool adaptTip = rawTipChord < Options.NarrowTipChordMeters || steepTip;
        var wingY = adaptTip
            ? WingStationsAdaptedTip(halfSpan, o.TipStationSpacingMeters * Options.NarrowTipStationScale * thin, 2.6e-4 / o.Refinement, 0.85 * 1000.0 * h1,
                Math.Max(o.SpanwiseGrowth, Math.Pow(1.38, 1.0 / o.Refinement)), o.SpanwiseGrowth)
            : WingStations(halfSpan, o.TipStationSpacingMeters, 0.85 * 1000.0 * h1, o.SpanwiseGrowth);
        (double[] SmoothLe, double[] SmoothTe)? planformRelax = null;
        double zAllowance = 0.00021;
        if (steepTip)
        {
            planformRelax = ComputeRelaxedTipPlanform(source, wingY, halfSpan, cancellation);
            tipChord = planformRelax.Value.SmoothTe[^1] - planformRelax.Value.SmoothLe[^1];
            if (!(tipChord >= 1e-4)) throw new ContractError("CFD-MESH-TIP", "The structured wing mesh needs a positive relaxed tip chord.");
        }
        if (adaptTip && rawTipHalfZ > 1e-9)
        {
            double floorHalfZ = rawTipHalfZ + Math.Min(zAllowance, 0.65 * rawTipHalfZ);
            double diff = rawTipHalfZ - floorHalfZ;
            double effTipHalfZ = Math.Min(rawTipHalfZ * Math.Max(1.0, tipChord / rawTipChord), 0.5 * (rawTipHalfZ + floorHalfZ + Math.Sqrt(diff * diff + 2.25e-8)));
            tipThickness = 2.0 * effTipHalfZ / tipChord;
        }

        // The wall cells and the far steps beyond the tip sit at the aspect limit, so they shorten with a thinner first layer: kept as they
        // were, 1.25 um gave an aspect ratio of 1064 in the far TE fan, and more than 1000 where the layer is thinned at the tip.
        o = o with { MaxSpacingChords = o.MaxSpacingChords * thin, BeyondTipMaxSpacingMeters = o.BeyondTipMaxSpacingMeters * thin * derived.FarStepFactor };
        o = o.ForWing(rootChord, tipChord, tipThickness);
        double[] xs = ChordFractions(fine, rootChord, o);
        // Below the thin cell, the chord fractions the thin cell uses (its maximum spacing, the same wing): the pole fan keeps their arc
        // (step 5). Null at 1.25 um and above, where nothing changes.
        double[]? xsThin = firstLayerHeightMeters < ThinFirstLayerHeightMeters
            ? ChordFractions(fine, rootChord, (oIn with { MaxSpacingChords = oIn.MaxSpacingChords * Math.Min(1, ThinFirstLayerHeightMeters / Options.ReferenceFirstLayerHeightMeters) })
                .ForWing(rootChord, tipChord, tipThickness))
            : null;

        // 2. Spanwise stations. On the wing: checkMesh's aspect ratio of a wall cell is about max(dx, dy) / h1, so the
        // spacing is 0.85 x 1000 x h1, clustered to the tip. Beyond the tip: from hB off the cap out to the lateral far field
        // (DerivedFor: the thin cell's h1 below 1.25 um, so the cap keeps the thin series; h1 otherwise).
        var wingSections = Placement.PlacedSections(source, [.. wingY.Select(v => Math.Clamp(v / halfSpan, 0, 1))], xs, cancellation);
        if (adaptTip)
            wingSections = ApplyAdaptedTipSections(wingSections, wingY, halfSpan, Math.Max(h1, 2.0 * Options.ReferenceFirstLayerHeightMeters / o.Refinement), rawTipHalfZ, zAllowance, planformRelax);
        return new WallPlan(o, derived, halfSpan, rootChord, tipChord, adaptTip, xs, xsThin, wingY, wingSections);
    }

    public static StructuredWingMeshData Build(byte[] source, double firstLayerHeightMeters, DomainExtents domain, Options? options = null,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(domain);
        var (o, derived, halfSpan, rootChord, tipChord, adaptTip, xs, xsThin, wingY, wingSections) = PlanWall(source, firstLayerHeightMeters, options, cancellation);
        double h1 = derived.H1, hB = derived.BeyondTipQuantum;
        int ns = xs.Length, le = ns - 1, tw = 2 * le + 1;
        var tip = wingSections[^1];
        CheckSection(tip, "tip");
        CheckSection(wingSections[0], "root");
        int kTip = wingY.Count - 1;
        // The core count follows hB, not h1 (FR-082's thin-M arm, kept by the CFD lens): the thin cell's count below 1.25 um.
        int M = CoreCellsFor(tip, hB, o);
        // Refined, the far beyond-tip step shrinks by the core count, not by R: the TE fan's last core cell is about the line
        // over M thick, so its aspect ratio goes as M times the step, and with M from the first layer (CoreCellsFor) a step
        // shrunk by R left it at 1014 at R = 1.32 (FR-074). The factor is R x CoreCells / M: 1 only where M = CoreCells R, and
        // below it wherever a thin first layer raised M (unrefined, 16 / M: 16 / 17 to 16 / 22 on the thin and thinner cells).
        o = o with { BeyondTipMaxSpacingMeters = o.BeyondTipMaxSpacingMeters * o.Refinement * o.CoreCells / M };
        double[] y = [.. wingY, .. BeyondStations(wingY[^1], wingY[^1] + domain.LateralHalfSpans * halfSpan, hB, o)];
        int S = y.Length;
        var dyAround = new double[S];
        for (int k = 0; k < S; k++)
            dyAround[k] = Math.Max(k > 0 ? y[k] - y[k - 1] : 0, k + 1 < S ? y[k + 1] - y[k] : 0);

        // 3. The far field (x-z), the same in every plane.
        double minX = double.PositiveInfinity, maxX = double.NegativeInfinity, minZ = double.PositiveInfinity, maxZ = double.NegativeInfinity;
        foreach (var s in wingSections)
            foreach (var p in s.Upper.Concat(s.Lower))
            { minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X); minZ = Math.Min(minZ, p.Z); maxZ = Math.Max(maxZ, p.Z); }
        double radius = Math.Max(domain.UpstreamChords * rootChord + 0.25 * rootChord, domain.VerticalChords * rootChord);
        double xOut = maxX + domain.DownstreamChords * rootChord;
        var far = new FarField(minX + 0.25 * rootChord, 0.5 * (minZ + maxZ), radius);

        // 4. Sizes and line ids. A line is the run of one in-plane grid point through the stations.
        int nw = SectionCase.NormalCells(xOut - tip.Upper[^1].X, o.TrailingEdgeFirstSpacingChords * tipChord, o.WakeGrowth);
        int teCol = nw, tCount = 2 * nw + tw;
        int j1 = (int)Math.Ceiling(derived.LayerCountExact);
        int J = j1 + o.FarFieldCells;
        int j1Of(double h) => Math.Clamp((int)Math.Ceiling(Math.Log(o.LayerHandoverMeters / h) / Math.Log(o.LayerGrowth)), 0, J - 1);
        int nCL = tCount * (J + 1), nL = nCL + tw * (M + 1);
        int CL(int tau, int j) => tau * (J + 1) + j;
        int KL(int t, int m) => nCL + t * (M + 1) + m;
        var parent = new int[nL];
        for (int i = 0; i < nL; i++) parent[i] = i;
        int Find(int v) { while (parent[v] != v) { parent[v] = parent[parent[v]]; v = parent[v]; } return v; }
        void Union(int p, int q) { p = Find(p); q = Find(q); if (p != q) parent[Math.Max(p, q)] = Math.Min(p, q); }
        for (int tau = teCol + tw - 1; tau < tCount; tau++) Union(CL(tau, 0), CL(tCount - 1 - tau, 0));   // wake cut and TE
        for (int t = 0; t < tw; t++) Union(KL(t, 0), CL(teCol + t, 0));                                // core wall = C-grid wall
        for (int m = 0; m <= M; m++) Union(KL(tw - 1, m), KL(0, m));                                    // the TE line
        for (int t = le + 1; t < tw; t++) Union(KL(t, M), KL(tw - 1 - t, M));                           // the seam
        // The TE line is the TE point (its columns fan around it and are written as one prism, see InFan: a TE line run to a
        // seam point over the next node made each cell's centre slide 85 degrees off its faces), and the nose's lines end at
        // one pole.
        var (tx, tz) = Outline(tip, ns);
        var (stx, stz, pole, poleReach) = TipSeams(tx, tz, xs, tipChord, adaptTip);
        for (int m = 1; m <= M; m++) Union(KL(0, m), KL(0, 0));
        for (int t = pole; t < le; t++) Union(KL(t, M), KL(le, M));
        var canon = new int[nL];
        for (int i = 0; i < nL; i++) canon[i] = Find(i);

        // 5. The core's fixed shapes: the tip seams, and the teardrop the core fattens toward.
        double r = Math.Max(0.6 * tipChord, 2.5 * M * o.BeyondTipMaxSpacingMeters / o.AspectTarget);
        double cRef = 0.5 * r / M;
        var (tnx, tnz) = InwardNormals(tx, tz);
        // The teardrop: a circle of radius r whose two tangents meet at the tip's TE at a 30 degree half-angle, so the TE stays
        // sharp where the wake cut leaves it (a circle met the cut at 90 degrees, and the C-grid lines on either side of that
        // corner converged into each other). Its nodes run by arc length, the first 0.1 r from the TE (the TE column is a fan of
        // triangles: 0.6 r with 30 core cells kept their aspect ratio under 1000 at 0.3 m steps, but beside the first C cell
        // its centre sat 7 mm along the face, 80 degrees off) and the last 16 degrees of arc from the LE (see arcPos; with
        // 16 core cells the last cells beside the pole met at 69.9 degrees at 20, and across it skewed 4.3 at 12). The
        // core lines leave along the inward normals to seam points on the axis: on the tail where the normal meets the axis,
        // moved toward cx + r / 4 at the tangent point (a seam 56 mm past where the line arrives left the line beside the TE
        // line running along it); on the circle from cx + r / 4 down to the centre, where the nose's lines, all radial, fan
        // straight into the pole (a pole halfway out made them turn back to it and cross). Toward the pole the seam points close
        // in as a power (SeamGrading) of the angle left, so the gap beside the pole grows from nothing (see TipSeams).
        const double HalfAngle = 30.0 * PlacementRule.RadiansPerDegree;
        double cz = tz[0];
        double cx = tx[0] - r / Math.Sin(HalfAngle);
        double tangentAngle = 0.5 * Math.PI - HalfAngle;
        double tailX = cx + r * Math.Cos(tangentAngle), tailZ = r * Math.Sin(tangentAngle);
        double tailLength = Math.Sqrt((tx[0] - tailX) * (tx[0] - tailX) + tailZ * tailZ);
        double halfPerimeter = tailLength + r * (Math.PI - tangentAngle);
        double teArc = 0.1 * r, leArc = r * 16.0 * PlacementRule.RadiansPerDegree;
        int leThinCount = xsThin is not null ? xsThin.Length - 1 : le;
        int poleThinIdx = xsThin is not null ? PoleIndex(xsThin, poleReach) : pole;
        if (adaptTip && leThinCount - poleThinIdx < 8)
            leArc *= Math.Min(1.18, 8.0 / Math.Max(1, leThinCount - poleThinIdx));
        // Below the thin cell the pole fan keeps the thin cell's arc (FR-082, PoleFanLeArc): the finer chord spacing put more pairs on the
        // teardrop, the even spacing fell, the pole moved toward the nose and the fan narrowed (tapered wing, same M and station step:
        // skewness 3.89 at 1.25 um, 4.04 at 1.15 um). 16 degrees exactly at 1.25 um and above.
        if (xsThin is not null)
            leArc = PoleFanLeArc(firstLayerHeightMeters, leArc, halfPerimeter, teArc, le, pole, leThinCount, poleThinIdx);
        var ccx = new double[tw];
        var ccz = new double[tw];
        var scx = new double[le + 1];
        // From the TE the spacing falls from teArc by 1.5 a pair to an even spacing that fills the arc up to the LE's last
        // leArc: an even run after the first segment put a 14 mm TE segment beside a 0.5 mm one (weights under 0.05).
        var arcPos = ArcPositions(le, halfPerimeter, teArc, leArc);
        double ArcAt(int pair) => arcPos[pair];
        double poleAngle = tangentAngle + Math.Max(0, ArcAt(pole) - tailLength) / r;
        for (int t = 0; t < tw; t++)
        {
            bool upper = t > le;
            int pair = upper ? tw - 1 - t : t;
            double s = ArcAt(pair);
            double px0, pz0, phi = tangentAngle;
            if (s <= tailLength) { double f = s / tailLength; px0 = tx[0] + f * (tailX - tx[0]); pz0 = f * tailZ; }
            else { phi = tangentAngle + (s - tailLength) / r; px0 = cx + r * Math.Cos(phi); pz0 = r * Math.Sin(phi); }
            ccx[t] = px0;
            ccz[t] = cz + (upper ? 1 : -1) * pz0;
            if (!upper)
                scx[pair] = s <= tailLength
                    ? tx[0] - s / Math.Cos(HalfAngle) + 0.25 * r * (s / tailLength)
                    : pair >= pole ? cx
                    : cx + 0.25 * r * Math.Pow((Math.Cos(phi) - Math.Cos(poleAngle)) / (Math.Cos(tangentAngle) - Math.Cos(poleAngle)), SeamGrading);
        }
        var poleFan = (halfPerimeter - ArcAt(pole), poleAngle / PlacementRule.RadiansPerDegree, le - pole, pole > 0 ? scx[pole - 1] - cx : 0.0,
            leArc / r / PlacementRule.RadiansPerDegree);
        var (cnx, cnz) = InwardNormals(ccx, ccz);
        var lineA = (X: new double[M + 1], Z: new double[M + 1]);
        var lineB = (X: new double[M + 1], Z: new double[M + 1]);

        // 6. Positions, station by station, stored per canonical line.
        var px = new double[(long)nL * S];
        var pz = new double[(long)nL * S];
        var tmpX = new double[nL];
        var tmpZ = new double[nL];
        var wx = new double[tw];
        var wz = new double[tw];
        var ix = new double[tCount];
        var iz = new double[tCount];
        var hFirst = new double[tCount];
        var hLayer = new double[tCount];
        var nx = new double[tCount];
        var nz = new double[tCount];
        var fX = new double[tCount];
        var fZ = new double[tCount];
        var bendOf = new double[tCount];
        var arcQ = new double[601];
        var arcS = new double[601];
        double tipTeGap = Math.Sqrt((tx[1] - tx[0]) * (tx[1] - tx[0]) + (tz[1] - tz[0]) * (tz[1] - tz[0]));
        // The wake starts at the wall's last spacing (the TE cluster), so the junction cell matches the TE cell.
        var tipWake = WakeStations(tx[0], xOut, nw, tipTeGap);
        // How far a point of the tip plane is inside the leading-edge corner's thinned region: 1 at the corner, 0 at its extent.
        double Corner(double x, double z) => 1 - SmoothStep(Math.Sqrt((x - tx[le]) * (x - tx[le]) + (z - tz[le]) * (z - tz[le])) / (o.TipCornerExtentChords * tipChord));
        // The thinning at a distance from the tip plane for a point that far inside the corner.
        double CornerThinning(double corner, double fromTip) => 1 - (1 - o.TipCornerLayerFraction) * corner * (1 - SmoothStep(fromTip / o.TipCornerSpanMeters));
        // The same for the stations past the tip, whose first step is the beyond-tip quantum: the corner's first cap cell stays
        // TipCornerLayerFraction x h1 (DerivedFor). Equal to CornerThinning at 1.25 um and above.
        double CapThinning(double corner, double fromTip) => 1 - (1 - derived.CapCornerFraction) * corner * (1 - SmoothStep(fromTip / o.TipCornerSpanMeters));
        double layerStack = h1 * (Math.Pow(o.LayerGrowth, j1) - 1) / (o.LayerGrowth - 1);
        // The wall height a station starts from: h1, except that below 1.15 um the tip's own region, both sides of the tip plane, holds
        // the thinner cell's h1 (DerivedFor.HeldH1) and eases back to h1 over TipEdgeLayerSpanMeters (FR-160). With the wing's 1.00 um
        // there the first cap step at the LE corner read 70.62 degrees and the TE cap step's weight 0.0474; eased over the 0.5 mm corner
        // span instead, the outer cells tilted 28.4 degrees. The product with the tip-edge ease never exceeds h1. At 1.15 um and above
        // HeldH1 is h1 and h1 + 0 x s is h1 exactly.
        double WallBase(int k) =>
            h1 + (derived.HeldH1 - h1) * (1 - SmoothStep(Math.Abs(y[k] - y[kTip]) / o.TipEdgeLayerSpanMeters));
        for (int k = 0; k < S; k++)
        {
            cancellation.ThrowIfCancellationRequested();
            bool beyond = k > kTip;
            // The first height follows the step up to BeyondTipLayerStepCapMeters and then holds: a first height growing with
            // the step moves every line's distribution against its bend, and wake columns 0.8 mm wide under a 70 mm step tilted
            // 70-81 degrees where it last grew (the tilt scales with the step at the station where growth stops).
            double stepHeight = beyond ? Math.Min(dyAround[k], o.BeyondTipLayerStepCapMeters) / o.BeyondTipLayerAspect : 0;
            // The station's wall layer: the first height eases down to the tip edge, and the growth rises (1.18 to 1.19) so the
            // layers still reach the same handover distance. Only nodes inside the stack move: letting the outer cells
            // follow the last layer slid them 7.5 mm over the 8 mm ease, and the pressure residual stalled there (run 47d0be24).
            double hWall = WallBase(k) * (1 - (1 - o.TipEdgeLayerFraction) * (1 - SmoothStep(Math.Abs(y[k] - y[kTip]) / o.TipEdgeLayerSpanMeters)));
            double wallGrowth = hWall < h1 ? RatioFor(hWall, layerStack, j1Of(h1)) : o.LayerGrowth;
            // The morph runs with the distance past the tip, done MorphSpanMeters out, and the shape then holds: cells thin against
            // the step (aspect 300-500 out there) tilt by any difference in how their neighbours change between stations (a morph
            // still running at the last station tilted the core 75-89 degrees), and every step moves a node by its distance to
            // the teardrop over that span times the step (by the step over 50 mm, the first steps tilted 63 degrees).
            double w = beyond ? Math.Clamp(Math.Max(dyAround[k] / (o.AspectTarget * cRef), MorphRamp((y[k] - y[kTip]) / o.MorphSpanMeters, o.MorphEaseInMeters / o.MorphSpanMeters)), 0, 1) : 0;
            var (ox0, oz0) = Outline(k <= kTip ? wingSections[k] : tip, ns);
            // Past the cap the tip section's aft part thickens to half H = M dy / aspect target: its core lines span the
            // half-thickness in M cells, and near the sharp TE that was microns (cells 4 um thick under 7.5 mm steps, AR 1900).
            var (kz, knx, knz) = (tz, tnx, tnz);
            var grownPair = new double[le + 1];
            if (beyond)
            {
                double thick = M * Math.Pow(dyAround[k], o.TipThickeningExponent) * Math.Pow(o.TipThickeningReferenceMeters, 1 - o.TipThickeningExponent) / o.AspectTarget;
                kz = (double[])tz.Clone();
                for (int pair = 1; pair < le; pair++)
                {
                    int lo = pair, up = tw - 1 - pair;
                    double frac = (tx[pair] - tx[le]) / (tx[0] - tx[le]);
                    double h = thick * SmoothStep((frac - 0.3) / 0.4);
                    double mid = 0.5 * (tz[up] + tz[lo]), half = 0.5 * (tz[up] - tz[lo]);
                    double grown = Math.Sign(half) * Math.Sqrt(half * half + h * h);
                    kz[lo] = mid - grown; kz[up] = mid + grown;
                    grownPair[pair] = SmoothStep(h / Math.Max(Math.Abs(half), 1e-30) - 0.5);
                }
                oz0 = kz;
                (knx, knz) = InwardNormals(tx, kz);
            }
            for (int t = 0; t < tw; t++) { wx[t] = (1 - w) * ox0[t] + w * ccx[t]; wz[t] = (1 - w) * oz0[t] + w * ccz[t]; }
            double chord = wx[0] - wx[le];

            // C-grid inner boundary: lower wake (outlet -> TE), wall loop, upper wake (TE -> outlet).
            double xTe = wx[0], zTe = wz[0];
            double teGap = Math.Sqrt((wx[1] - wx[0]) * (wx[1] - wx[0]) + (wz[1] - wz[0]) * (wz[1] - wz[0]));
            // Past the tip (and on high-taper / corner-rounded tips) the wake keeps the tip's stations, mapped from this station's TE
            // to the outlet: rebuilt per station from a rapidly tapering teGap, mid-wake nodes slid tens of millimetres over sub-mm steps.
            bool mappedWake = beyond || adaptTip;
            var wake = mappedWake ? new double[nw + 1] : WakeStations(xTe, xOut, nw, teGap);
            if (mappedWake)
            {
                // Each tip-wake spacing gains the station's TE segment growth, shrinking by the wake growth per cell, and the run
                // is scaled back to the outlet: the first cell follows the TE segment and neighbouring cells change by nearly the
                // same factor between stations. A wake thin against the station step tilts its faces by the difference of those
                // factors: blending toward a whole far wake moved nodes 12 um over a 3 um step, and a max() of the two (a sharp
                // switch mid-wake) tilted 0.4 mm cells 80 degrees.
                double sum = 0, grow = Math.Max(0, teGap - (tipWake[1] - tipWake[0]));
                for (int i = 0; i < nw; i++)
                {
                    double step = tipWake[i + 1] - tipWake[i] + grow * Math.Pow(o.WakeGrowth, -i);
                    wake[i + 1] = wake[i] + step;
                    sum += step;
                }
                for (int i = 0; i <= nw; i++) wake[i] = xTe + wake[i] * (xOut - xTe) / sum;
            }
            if (beyond) chord = tipChord;
            for (int i = 0; i < nw; i++)
            {
                double x = wake[nw - i];
                // By station index, not by x: the wake stations are geometric, so an x fraction doubled the first height
                // between the last two lines and sheared the outlet cells.
                double sigma = (double)(nw - i) / nw;
                double hw = Math.Exp((1 - sigma) * Math.Log(hWall) + sigma * Math.Log(o.WakeEndFirstCellChords * chord));
                // The wake cell's length over the aspect target bounds its first height (a 5 mm wake cell on 3 um is AR 1800).
                double cellLength = 0.5 * (wake[Math.Min(nw, nw - i + 1)] - wake[nw - i - 1]);
                // A soft maximum (4-norm), the same rule on every station: a hard one switched neighbouring wake lines to the
                // station term one station apart, and the j distribution carries the first height about 11 times over by j 17: one
                // line moved 0.5 mm while the next held, and its 0.3 mm cells twisted inside out (face tets). A hard maximum on
                // the wing against the soft one past the tip jumped the outlet lines at the first step (non-orthogonal 78 degrees).
                hw = Math.Pow(Math.Pow(hw, 4) + Math.Pow(Math.Max(hWall, stepHeight), 4) + Math.Pow(cellLength / o.AspectTarget, 4), 0.25);
                ix[i] = x; iz[i] = zTe; hFirst[i] = hw; hLayer[i] = hWall;
                ix[tCount - 1 - i] = x; iz[tCount - 1 - i] = zTe; hFirst[tCount - 1 - i] = hw; hLayer[tCount - 1 - i] = hWall;
            }
            for (int t = 0; t < tw; t++)
            {
                ix[teCol + t] = wx[t]; iz[teCol + t] = wz[t];
                hLayer[teCol + t] = hWall * CornerThinning(Corner(tx[t], tz[t]), Math.Abs(y[k] - y[kTip]));
                hFirst[teCol + t] = Math.Max(hLayer[teCol + t], stepHeight);
            }
            // Outward normals: the loop runs clockwise, so the outward normal is the tangent turned +90 degrees.
            for (int tau = 0; tau < tCount; tau++)
            {
                int p = Math.Max(0, tau - 1), q = Math.Min(tCount - 1, tau + 1);
                double dx = ix[q] - ix[p], dz = iz[q] - iz[p];
                double len = Math.Sqrt(dx * dx + dz * dz);
                nx[tau] = -dz / len; nz[tau] = dx / len;
            }
            // The wake lines and the TE line run straight across the cut (a TE line along the corner normal crosses the first wake line).
            for (int i = 0; i <= nw; i++) { nx[i] = 0; nz[i] = -1; nx[tCount - 1 - i] = 0; nz[tCount - 1 - i] = 1; }
            // The far points are the root's at every station: from the morphing outline past the tip they slid 3 cm between stations
            // 13 mm apart, and on the wing a wall node crossing Xc between stations moved every far point ahead of it by up to 3 cm
            // between stations 2.4 mm apart (non-orthogonality 88 once the chordwise spacing was refined, FR-074).
            if (k == 0)
            {
                for (int tau = 0; tau < tCount; tau++) (fX[tau], fZ[tau]) = far.Target(tau, teCol, tw, ns, ix[tau], wx, wz);
                // Spread the straight bottom and top runs of the far field: their x copies the inner nodes, which are 0.36 mm
                // apart at the TE under a 0.3 m outer cell (AR above 1000).
                SmoothRun(fX, fZ, 0, far.Z0 - far.Radius);
                SmoothRun(fX, fZ, tCount - 1, far.Z0 + far.Radius);
            }
            for (int tau = 0; tau < tCount; tau++)
            {
                // The smaller gap to a neighbour sets how soon a line turns to its far target: a line beside a 0.4 mm gap that
                // kept its normal for its other 13 mm gap's bend (130 mm) ran into the first wake line at the morphed tip.
                double sLocal = double.MaxValue;
                if (tau > 0) sLocal = Math.Sqrt((ix[tau] - ix[tau - 1]) * (ix[tau] - ix[tau - 1]) + (iz[tau] - iz[tau - 1]) * (iz[tau] - iz[tau - 1]));
                if (tau < tCount - 1) sLocal = Math.Min(sLocal, Math.Sqrt((ix[tau + 1] - ix[tau]) * (ix[tau + 1] - ix[tau]) + (iz[tau + 1] - iz[tau]) * (iz[tau + 1] - iz[tau])));
                double length = Math.Sqrt((fX[tau] - ix[tau]) * (fX[tau] - ix[tau]) + (fZ[tau] - iz[tau]) * (fZ[tau] - iz[tau]));
                bendOf[tau] = Math.Clamp(20.0 * sLocal, 2.0e-3, 0.5 * length);
            }
            FanNormals(ix, iz, nx, nz, bendOf);
            for (int tau = 0; tau < tCount; tau++)
            {
                double fx = fX[tau], fz = fZ[tau];
                double lx = fx - ix[tau], lz = fz - iz[tau];
                double length = Math.Sqrt(lx * lx + lz * lz);
                double ux = lx / length, uz = lz / length;
                double bend = bendOf[tau];
                // Every line of a station keeps the wing wall's distribution (from hWall), so node j sits at the same radius on
                // neighbouring lines and stations far out, where cells are millimetres tall over lines 0.4 mm apart (near the TE)
                // or stations 4 mm apart (past the tip). A larger first height h (a wake line, a station past the tip) adds a
                // smooth offset (h - hWall) S (1 - e^(-j/S)), continuous in h: neighbouring lines' spacings keep one ratio through the
                // thin cells. A band max(d, j h) changed that ratio in one step (cell centres tilted past 70 degrees); an integer
                // layer count per h jumped the outer levels by 13 mm between stations.
                var d = Distribution(h1, length, j1Of(h1), o.LayerGrowth, J);
                double hLine = hLayer[tau], thinned = hLine / hWall;
                if (hWall < h1)
                    for (int j = 1; j < j1 && layerStack < length; j++) d[j] = hWall * (Math.Pow(wallGrowth, j) - 1) / (wallGrowth - 1);
                if (thinned < 1)
                    for (int j = 1; j < j1 && layerStack < length; j++) d[j] *= 1 - (1 - thinned) * (1 - SmoothStep(j / (o.TipCornerLayerDepth * j1)));
                if (hFirst[tau] > hLine)
                {
                    const double Saturate = 20.0;
                    for (int j = 1; j < J; j++) d[j] += (hFirst[tau] - hLine) * Saturate * (1 - Math.Exp(-j / Saturate)) * (1 - d[j] / length);
                }
                // The line is the curve C(q) = I + q e(q), e turning from the normal to the far target over the bend; the nodes sit
                // at arc lengths d (scaled to the curve's length), not at q = d: at q = d the term q e'(q) stretched the steps through
                // the bend, and the layer heights there grew by 1.27 per layer where the layers grow by 1.18. (Integrating along the
                // direction instead moved each line off its curve by its own offset, and lines 8 um apart at the TE crossed.)
                double noseMono = 0.0;
                if (adaptTip && tau > teCol && tau < teCol + tw - 1)
                {
                    double wallFrac = (double)(tau - teCol) / (tw - 1);
                    noseMono = SmoothStep(1.35 - 3.1 * Math.Abs(wallFrac - 0.5));
                }
                var curve = noseMono > 0
                    ? ArcLengthsBlended(ix[tau], iz[tau], nx[tau], nz[tau], ux, uz, fx, fz, bend, length, noseMono, arcQ, arcS)
                    : ArcLengths(ix[tau], iz[tau], nx[tau], nz[tau], ux, uz, bend, length, arcQ, arcS);
                for (int j = 0; j <= J; j++)
                {
                    int line = CL(tau, j);
                    if (j == J) { tmpX[line] = fx; tmpZ[line] = fz; continue; }
                    double q = AtArcLength(arcQ, arcS, d[j] * curve / length);
                    if (noseMono > 0)
                    {
                        (tmpX[line], tmpZ[line]) = BlendedCLinePoint(ix[tau], iz[tau], nx[tau], nz[tau], ux, uz, fx, fz, bend, length, noseMono, q);
                        continue;
                    }
                    double beta = SmoothStep(q / bend);
                    double ex = (1 - beta) * nx[tau] + beta * ux, ez = (1 - beta) * nz[tau] + beta * uz;
                    tmpX[line] = ix[tau] + q * ex;
                    tmpZ[line] = iz[tau] + q * ez;
                }
            }

            // The core (from the cap out): the tip section's core and the circle's core are each meshed on their own, wall node
            // to seam point by a curve that leaves along the inward normal, and blended by w. Blending the finished lines keeps
            // every cell's orientation; rebuilding lines on a blended outline crossed the TE line.
            if (k >= kTip)
            {
                for (int t = 0; t < tw - 1; t++)
                {
                    int pair = t <= le ? t : tw - 1 - t;
                    // A line into the nose pole runs straight at it: the nose's nodes are microns apart in angle there, and
                    // curves leaving along their wall normals (which aim at the nose's centre of curvature) crossed.
                    // So does a line from a node the thickening moved more than the section's own half-thickness: by the TE its
                    // normal lies along the chord, and its curve bulged across the next line. That turn is blended in as the
                    // thickening passes the half-thickness: a switch turned one line and not its neighbour (cap cells 71 degrees).
                    // The core thins with the wing at the corner: a first cell that changed along the wall on one side of it only put
                    // the two centres along the face from each other (75 degrees at a 1.15 refinement).
                    double coreFirst = Math.Max(WallBase(k) * CornerThinning(Corner(tx[t], tz[t]), y[k] - y[kTip]), stepHeight);
                    double fan = pair >= pole ? 1 : grownPair[pair];
                    var (anx, anz) = Turn((knx[t], knz[t]), Toward(tx[t], kz[t], stx[pair], stz[pair]), fan);
                    CoreLine(tx[t], kz[t], anx, anz, stx[pair], stz[pair], coreFirst, M, o.LayerGrowth, lineA);
                    if (w > 0)
                    {
                        var (bnx, bnz) = Turn((cnx[t], cnz[t]), Toward(ccx[t], ccz[t], scx[pair], cz), fan);
                        CoreLine(ccx[t], ccz[t], bnx, bnz, scx[pair], cz, coreFirst, M, o.LayerGrowth, lineB);
                    }
                    for (int m = 0; m <= M; m++)
                    {
                        tmpX[KL(t, m)] = w > 0 ? (1 - w) * lineA.X[m] + w * lineB.X[m] : lineA.X[m];
                        tmpZ[KL(t, m)] = w > 0 ? (1 - w) * lineA.Z[m] + w * lineB.Z[m] : lineA.Z[m];
                    }
                }
            }
            int limit = k >= kTip ? nL : nCL;
            for (int line = 0; line < limit; line++)
            {
                // A merged line is written once, by its canonical member (the one computed above; the others match it).
                if (canon[line] != line) continue;
                long at = (long)canon[line] * S + k;
                px[at] = tmpX[line];
                pz[at] = tmpZ[line];
            }
        }

        // 7. Columns and their coarsening levels.
        int nCC = (tCount - 1) * J, nKC = (tw - 1) * M, nCols = nCC + nKC;
        var corner = new int[nCols * 4];
        var start = new int[nCols];
        for (int tau = 0; tau < tCount - 1; tau++)
            for (int j = 0; j < J; j++)
            {
                int c = tau * J + j;
                corner[4 * c] = canon[CL(tau, j)]; corner[4 * c + 1] = canon[CL(tau + 1, j)];
                corner[4 * c + 2] = canon[CL(tau + 1, j + 1)]; corner[4 * c + 3] = canon[CL(tau, j + 1)];
            }
        for (int t = 0; t < tw - 1; t++)
            for (int m = 0; m < M; m++)
            {
                int c = nCC + t * M + m;
                corner[4 * c] = canon[KL(t, m)]; corner[4 * c + 1] = canon[KL(t + 1, m)];
                corner[4 * c + 2] = canon[KL(t + 1, m + 1)]; corner[4 * c + 3] = canon[KL(t, m + 1)];
                start[c] = kTip;
            }
        var need = new double[nCols];
        for (int k = 1; k < S; k++)
        {
            double dy = y[k] - y[k - 1];
            int ks = k - 1;
            for (int c = 0; c < nCols; c++)
            {
                if (start[c] > ks) continue;
                double amax = 0, amin = double.PositiveInfinity;
                for (int e = 0; e < 4; e++)
                {
                    int p = corner[4 * c + e], q = corner[4 * c + (e + 1) % 4];
                    if (p == q) continue;
                    long ap = (long)p * S + ks, aq = (long)q * S + ks;
                    double len = Math.Sqrt((px[ap] - px[aq]) * (px[ap] - px[aq]) + (pz[ap] - pz[aq]) * (pz[ap] - pz[aq]));
                    amax = Math.Max(amax, len);
                    if (len > 0) amin = Math.Min(amin, len);
                }
                if (dy < amin && amax > o.CoarsenAbove * dy) need[c] = Math.Max(need[c], amax / o.CoarseAspect);
            }
        }
        var level = new int[nCols];
        int maxLevelUsed = 0;
        for (int c = 0; c < nCols; c++)
        {
            level[c] = need[c] > 0 ? Math.Max(1, (int)Math.Ceiling(Math.Log2(need[c] / hB))) : 0;
            maxLevelUsed = Math.Max(maxLevelUsed, level[c]);
        }
        // The TE fan (the 2 M triangles around the TE point, upper t = 0 and lower t = tw - 2) is one polygonal prism per
        // station step. As M triangles each was a sliver a few microns wide: its first cell off the cap was taller than half its
        // width (no prism layer by the gate's measure), and widening the TE's first spacing put the outermost triangle's centre
        // a sixth of that spacing along its face beside the C cell (85 degrees). The merged cell's centre is on the mean line.
        int fanLead = nCC;
        bool InFan(int c) => c >= nCC && ((c - nCC) / M == 0 || (c - nCC) / M == tw - 2);
        int fanLevel = 0;
        for (int c = nCC; c < nCols; c++) if (InFan(c)) fanLevel = Math.Max(fanLevel, level[c]);
        for (int c = nCC; c < nCols; c++) if (InFan(c)) level[c] = fanLevel;

        // 8. Nested station sets: S_L keeps a station when it is at least hB x 2^L past the last one kept (hB, the beyond-tip quantum,
        // in which the levels above are counted; h1 at 1.25 um and above). The root, the tip and the far end are always kept; a kept
        // station less than hB x 2^L before the tip or the far end is dropped: a group
        // closed at half a step put the outlet cells beside the tip at aspect 1052 at a 1.26 refinement, FR-074).
        // stationLevel[s] is the largest L whose set holds s.
        var stationLevel = new int[S];
        Array.Fill(stationLevel, maxLevelUsed);
        var current = Enumerable.Range(0, S).ToList();
        for (int L = 1; L <= maxLevelUsed; L++)
        {
            double dmin = hB * Math.Pow(2, L);
            var kept = new List<int> { current[0] };
            for (int i = 1; i < current.Count; i++)
            {
                int s = current[i];
                bool forced = s == kTip || s == S - 1;
                double gap = y[s] - y[kept[^1]];
                if (forced)
                {
                    int last = kept[^1];
                    if (gap < dmin && kept.Count > 1 && last != kTip) kept.RemoveAt(kept.Count - 1);
                    kept.Add(s);
                }
                else if (gap >= dmin) kept.Add(s);
            }
            var keep = new HashSet<int>(kept);
            foreach (int s in current) if (!keep.Contains(s)) stationLevel[s] = L - 1;
            current = kept;
        }
        var nextAt = new int[maxLevelUsed + 1][];
        for (int L = 0; L <= maxLevelUsed; L++)
        {
            var nextL = new int[S];
            int following = -1;
            for (int s = S - 1; s >= 0; s--)
            {
                nextL[s] = following;
                if (stationLevel[s] >= L) following = s;
            }
            nextAt[L] = nextL;
        }

        // 9. Nodes: a line holds a station when a column next to it (over that column's stations) holds it.
        var minAll = new int[nL];
        var minCore = new int[nL];
        Array.Fill(minAll, int.MaxValue);
        Array.Fill(minCore, int.MaxValue);
        for (int c = 0; c < nCols; c++)
            for (int e = 0; e < 4; e++)
            {
                int line = corner[4 * c + e];
                if (c < nCC) minAll[line] = Math.Min(minAll[line], level[c]);
                else minCore[line] = Math.Min(minCore[line], level[c]);
            }
        var node = new int[(long)nL * S];
        Array.Fill(node, -1);
        // Off the cap the stations themselves close in on the tip plane at the corner: the cap's first cell is the first step.
        var cornerOf = new double[nL];
        for (int line = 0; line < nL; line++)
            if (canon[line] == line) cornerOf[line] = Corner(px[(long)line * S + kTip], pz[(long)line * S + kTip]);
        var outX = new List<double>(1 << 22);
        var outY = new List<double>(1 << 22);
        var outZ = new List<double>(1 << 22);
        for (int s = 0; s < S; s++)
            for (int line = 0; line < nL; line++)
            {
                if (canon[line] != line) continue;
                bool has = minAll[line] <= stationLevel[s] || (s >= kTip && minCore[line] <= stationLevel[s]);
                if (!has) continue;
                long at = (long)line * S + s;
                node[at] = outX.Count;
                outX.Add(px[at]); outY.Add(s > kTip ? y[kTip] + (y[s] - y[kTip]) * CapThinning(cornerOf[line], y[s] - y[kTip]) : y[s]); outZ.Add(pz[at]);
            }
        var ptX = outX.ToArray();
        var ptY = outY.ToArray();
        var ptZ = outZ.ToArray();

        // 10. Cells, station by station, and their faces.
        int Neighbour(int c, int side, int a)
        {
            if (c < nCC)
            {
                int tau = c / J, j = c % J;
                return side switch
                {
                    0 => j > 0 ? c - 1
                        : tau < teCol || tau >= teCol + tw - 1 ? (tCount - 2 - tau) * J
                        : a >= kTip ? nCC + (tau - teCol) * M : -1,
                    1 => tau + 1 < tCount - 1 ? c + J : -1,
                    2 => j + 1 < J ? c + 1 : -1,
                    _ => tau > 0 ? c - J : -1,
                };
            }
            int t = (c - nCC) / M, m = (c - nCC) % M;
            return side switch
            {
                0 => m > 0 ? c - 1 : (teCol + t) * J,
                1 => t + 1 < tw - 1 ? c + M : nCC + m,
                2 => m + 1 < M ? c + 1 : nCC + (tw - 2 - t) * M + (M - 1),
                _ => t > 0 ? c - M : nCC + (tw - 2) * M + m,
            };
        }
        var builder = new FaceBuilder(ptX, ptY, ptZ);
        var pendingTop = new int[nCols];
        Array.Fill(pendingTop, -1);
        var poly = new List<int>(64);
        for (int a = 0; a < S - 1; a++)
        {
            cancellation.ThrowIfCancellationRequested();
            for (int c = 0; c < nCols; c++)
            {
                bool fan = InFan(c);
                if (fan && c != fanLead) continue;
                int L = level[c];
                if (a < start[c] || stationLevel[a] < L) continue;
                int b = nextAt[L][a];
                int cell = builder.NewCell(c);

                // Orientation from the topology: C-grid corners run counter-clockwise in (x, z) and core corners clockwise,
                // so a side polygon (up line a, down line b) and the bottom polygon point out of a C-grid cell, the top one into it.
                bool ccw = c < nCC;
                List<int> Cap(int s) => fan ? FanPolygon(canon, node, S, s, KL, M, tw, poly) : Polygon(corner, c, node, S, s, poly);
                if (a == start[c]) builder.Boundary(Cap(a), cell, ccw ? Patch.Symmetry : Patch.Wing, ccw);
                else builder.Match(pendingTop[c], cell);
                if (b == S - 1) builder.Boundary(Cap(b), cell, Patch.FarField, !ccw);
                else pendingTop[c] = builder.Open(Cap(b), cell, !ccw);

                // Side faces, split at the finer neighbour's stations (the fan's: its members' sides that face out of it).
                for (int member = 0; member < (fan ? 2 * M : 1); member++)
                {
                    int mc = !fan ? c : member < M ? nCC + member : nCC + (tw - 2) * M + (member - M);
                    for (int side = 0; side < 4; side++)
                    {
                        int la = corner[4 * mc + side], lb = corner[4 * mc + (side + 1) % 4];
                        if (la == lb) continue;
                        int nb = Neighbour(mc, side, a);
                        if (fan && nb >= 0 && InFan(nb)) continue;
                        if (nb < 0)
                        {
                            builder.Boundary(Side(node, S, la, lb, a, b, poly), cell, side == 0 ? Patch.Wing : Patch.FarField, ccw);
                            continue;
                        }
                        int split = Math.Min(L, level[nb]);
                        for (int a2 = a; a2 < b;)
                        {
                            int b2 = nextAt[split][a2];
                            builder.Shared(Side(node, S, la, lb, a2, b2, poly), Math.Min(la, lb), Math.Max(la, lb), a2, b2, cell, ccw);
                            a2 = b2;
                        }
                    }
                }
            }
        }
        return builder.Finish(wingY.Count, S, tw, tipChord) with { RadialCells = J, CoreColumnStart = nCC, CoreCells = M, PoleFan = poleFan };
    }

    private static List<int> Polygon(int[] corner, int c, int[] node, int S, int s, List<int> poly)
    {
        poly.Clear();
        for (int e = 0; e < 4; e++) poly.Add(node[(long)corner[4 * c + e] * S + s]);
        return Dedupe(poly);
    }

    /// <summary>
    /// The TE fan's polygon at station <paramref name="s"/>, in the core cells' corner order: the TE point, down the upper
    /// fan's outer line (t = 1) to the seam, and back up the lower one's (t = tw - 2).
    /// </summary>
    private static List<int> FanPolygon(int[] canon, int[] node, int S, int s, Func<int, int, int> kl, int M, int tw, List<int> poly)
    {
        poly.Clear();
        poly.Add(node[(long)canon[kl(0, 0)] * S + s]);
        for (int m = 0; m <= M; m++) poly.Add(node[(long)canon[kl(1, m)] * S + s]);
        for (int m = M - 1; m >= 0; m--) poly.Add(node[(long)canon[kl(tw - 2, m)] * S + s]);
        return Dedupe(poly);
    }

    private static List<int> Side(int[] node, int S, int la, int lb, int a, int b, List<int> poly)
    {
        poly.Clear();
        for (int s = a; s <= b; s++) { int id = node[(long)la * S + s]; if (id >= 0) poly.Add(id); }
        for (int s = b; s >= a; s--) { int id = node[(long)lb * S + s]; if (id >= 0) poly.Add(id); }
        return Dedupe(poly);
    }

    private static List<int> Dedupe(List<int> poly)
    {
        for (int i = poly.Count - 1; i > 0; i--) if (poly[i] == poly[i - 1]) poly.RemoveAt(i);
        while (poly.Count > 1 && poly[^1] == poly[0]) poly.RemoveAt(poly.Count - 1);
        if (poly.Count < 3 || poly.Contains(-1))
            throw new ContractError("CFD-MESH-OPEN", "A structured wing mesh face has a missing node or fewer than three (mesh bug).");
        return poly;
    }

    /// <summary>Rows of a mesh file written between two looks at the cancellation token.</summary>
    private const int CancelRows = 65_536;

    /// <summary>The polyMesh files as text (ASCII, OpenFOAM v2512), written to <paramref name="open"/>(name) one file at a time.</summary>
    public static void Write(StructuredWingMeshData mesh, Func<string, TextWriter> open, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(open);
        var inv = CultureInfo.InvariantCulture;
        int nInternal = mesh.Neighbour.Length;
        using (var w = open("points"))
        {
            Header(w, "vectorField", "points", null);
            w.Write(mesh.Points.ToString(inv)); w.Write("\n(\n");
            for (int i = 0; i < mesh.Points; i++)
            {
                if (i % CancelRows == 0) cancellation.ThrowIfCancellationRequested();
                w.Write('('); w.Write(mesh.X[i].ToString("R", inv)); w.Write(' ');
                w.Write(mesh.Y[i].ToString("R", inv)); w.Write(' ');
                w.Write(mesh.Z[i].ToString("R", inv)); w.Write(")\n");
            }
            w.Write(")\n");
        }
        string note = $"nPoints:{mesh.Points}  nCells:{mesh.Cells}  nFaces:{mesh.Faces}  nInternalFaces:{nInternal}";
        using (var w = open("faces"))
        {
            Header(w, "faceList", "faces", null);
            w.Write(mesh.Faces.ToString(inv)); w.Write("\n(\n");
            for (int f = 0; f < mesh.Faces; f++)
            {
                if (f % CancelRows == 0) cancellation.ThrowIfCancellationRequested();
                int s = mesh.FaceStart[f], e = mesh.FaceStart[f + 1];
                w.Write((e - s).ToString(inv)); w.Write('(');
                for (int i = s; i < e; i++) { if (i > s) w.Write(' '); w.Write(mesh.FaceNodes[i].ToString(inv)); }
                w.Write(")\n");
            }
            w.Write(")\n");
        }
        cancellation.ThrowIfCancellationRequested();
        using (var w = open("owner"))
        {
            Header(w, "labelList", "owner", note);
            w.Write(mesh.Owner.Length.ToString(inv)); w.Write("\n(\n");
            foreach (int c in mesh.Owner) { w.Write(c.ToString(inv)); w.Write('\n'); }
            w.Write(")\n");
        }
        cancellation.ThrowIfCancellationRequested();
        using (var w = open("neighbour"))
        {
            Header(w, "labelList", "neighbour", note);
            w.Write(mesh.Neighbour.Length.ToString(inv)); w.Write("\n(\n");
            foreach (int c in mesh.Neighbour) { w.Write(c.ToString(inv)); w.Write('\n'); }
            w.Write(")\n");
        }
        using (var w = open("boundary"))
        {
            Header(w, "polyBoundaryMesh", "boundary", null);
            w.Write(mesh.Patches.Count.ToString(inv)); w.Write("\n(\n");
            foreach (var (name, type, start, count) in mesh.Patches)
            {
                w.Write($"    {name}\n    {{\n        type            {type};\n");
                if (type is "wall" or "symmetryPlane") w.Write($"        inGroups        1({type});\n");
                w.Write($"        nFaces          {count.ToString(inv)};\n        startFace       {start.ToString(inv)};\n    }}\n");
            }
            w.Write(")\n");
        }
    }

    private static void Header(TextWriter w, string cls, string obj, string? note)
    {
        w.Write("FoamFile\n{\n    version     2.0;\n    format      ascii;\n    arch        \"LSB;label=32;scalar=64\";\n");
        w.Write($"    class       {cls};\n");
        if (note is not null) w.Write($"    note        \"{note}\";\n");
        w.Write($"    location    \"constant/polyMesh\";\n    object      {obj};\n}}\n\n");
    }

    /// <summary>Cells in, polyMesh faces out: a face shared by two cells is created by the first and matched by the second.</summary>
    private sealed class FaceBuilder(double[] x, double[] y, double[] z)
    {
        private readonly List<int> faceNodes = new(1 << 24);
        private readonly List<int> faceStart = new(1 << 22) { 0 };
        private readonly List<int> owner = new(1 << 22);
        private readonly List<int> neighbour = new(1 << 22);
        private readonly List<byte> tag = new(1 << 22);
        private readonly Dictionary<(int, int, int, int), int> open = new(1 << 16);
        private readonly List<int> column = new(1 << 22);

        public int NewCell(int c)
        {
            column.Add(c);
            return column.Count - 1;
        }

        private int Add(List<int> poly, int cell, Patch patch, bool outward)
        {
            if (outward) faceNodes.AddRange(poly);
            else for (int i = poly.Count - 1; i >= 0; i--) faceNodes.Add(poly[i]);
            faceStart.Add(faceNodes.Count);
            owner.Add(cell);
            neighbour.Add(-1);
            tag.Add((byte)patch);
            return owner.Count - 1;
        }

        /// <summary>A face on a patch; <paramref name="outward"/> says the polygon as given points out of the cell.</summary>
        public void Boundary(List<int> poly, int cell, Patch patch, bool outward) => Add(poly, cell, patch, outward);

        public int Open(List<int> poly, int cell, bool outward) => Add(poly, cell, Patch.Internal, outward);

        public void Match(int face, int cell)
        {
            if (face < 0 || neighbour[face] >= 0)
                throw new ContractError("CFD-MESH-OPEN", "A structured wing mesh cell has no open face below it (mesh bug).");
            neighbour[face] = cell;
        }

        public void Shared(List<int> poly, int la, int lb, int a, int b, int cell, bool outward)
        {
            if (open.Remove((la, lb, a, b), out int face)) { neighbour[face] = cell; return; }
            open[(la, lb, a, b)] = Add(poly, cell, Patch.Internal, outward);
        }

        public StructuredWingMeshData Finish(int wingStations, int stations, int wallNodes, double tipChord)
        {
            if (open.Count > 0)
                throw new ContractError("CFD-MESH-OPEN",
                    string.Create(CultureInfo.InvariantCulture, $"{open.Count} shared faces of the structured wing mesh found no second cell (mesh bug)."));
            int nFaces = owner.Count;
            var internalFaces = new List<int>(nFaces);
            var byPatch = new List<int>[4] { [], [], [], [] };
            for (int f = 0; f < nFaces; f++)
            {
                if (neighbour[f] >= 0) internalFaces.Add(f);
                else if (tag[f] == (byte)Patch.Internal)
                    throw new ContractError("CFD-MESH-OPEN",
                        string.Create(CultureInfo.InvariantCulture, $"Face {f} of cell {owner[f]} has no neighbour but is not on a boundary (mesh bug)."));
                else byPatch[tag[f]].Add(f);
            }
            var order = new long[internalFaces.Count];
            for (int i = 0; i < internalFaces.Count; i++)
            {
                int f = internalFaces[i];
                order[i] = ((long)Math.Min(owner[f], neighbour[f]) << 32) | (uint)Math.Max(owner[f], neighbour[f]);
            }
            var idx = internalFaces.ToArray();
            Array.Sort(order, idx);

            var outStart = new int[nFaces + 1];
            var outNodes = new int[faceNodes.Count];
            var outOwner = new int[nFaces];
            var outNeighbour = new int[idx.Length];
            int w = 0, at = 0;
            void Emit(int f, int own, int nb)
            {
                // Every face was stored pointing out of the cell that created it, which is the lower-numbered (the owner).
                if (own != owner[f]) throw new ContractError("CFD-MESH-OPEN", "A structured wing mesh face's creator is not its owner (mesh bug).");
                for (int i = faceStart[f]; i < faceStart[f + 1]; i++) outNodes[at++] = faceNodes[i];
                outStart[w + 1] = at;
                outOwner[w] = own;
                if (nb >= 0) outNeighbour[w] = nb;
                w++;
            }
            foreach (int f in idx) Emit(f, Math.Min(owner[f], neighbour[f]), Math.Max(owner[f], neighbour[f]));
            var patches = new List<(string, string, int, int)>();
            for (int p = 1; p <= 3; p++)
            {
                int first = w;
                foreach (int f in byPatch[p]) Emit(f, owner[f], -1);
                patches.Add((PatchNames[p], PatchTypes[p], first, w - first));
            }
            return new StructuredWingMeshData
            {
                X = x, Y = y, Z = z,
                FaceStart = outStart, FaceNodes = outNodes, Owner = outOwner, Neighbour = outNeighbour,
                Patches = patches, Cells = column.Count, WingStations = wingStations, Stations = stations, WallNodesPerSection = wallNodes,
                TipChordMeters = tipChord, CellColumn = [.. column], RadialCells = 0, CoreColumnStart = 0, CoreCells = 0
            };
        }
    }

    /// <summary>
    /// One core line, wall node A to seam point B: a quadratic curve leaving A along the inward normal, nodes at
    /// <see cref="Distribution"/> from <paramref name="first"/> (by curve parameter), ending exactly at B.
    /// </summary>
    private static void CoreLine(double ax, double az, double inX, double inZ, double bx, double bz, double first, int cells, double growth,
        (double[] X, double[] Z) line)
    {
        double length = Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
        double ctlX = ax + inX * 0.5 * length, ctlZ = az + inZ * 0.5 * length;
        var d = Distribution(first, length, cells, growth, cells);
        if (cells * first >= length && cells > 1)
        {
            // Too short for the first height (by the TE at the cap): up to 0.2 of it in the first cell, the cells after it
            // shrinking geometrically. Even cells put the TE fan's centre 0.05 um off its face beside a C cell 1.4 um off it
            // (interpolation weight 0.03); a lead followed by even cells halved the second cell against its neighbouring line's
            // (one first-height-long line beside a shorter one), and that cell's centre slid 27 um across 6 um (71 degrees).
            double lead = Math.Min(first, 0.2 * length);
            double r = RatioFor(lead, length, cells), cell = lead, s = 0;
            for (int m = 1; m <= cells; m++) { s += cell; d[m] = s; cell *= r; }
            d[cells] = length;
        }
        for (int m = 0; m <= cells; m++)
        {
            double u = m == cells ? 1.0 : d[m] / length;
            double a0 = (1 - u) * (1 - u), a1 = 2 * u * (1 - u), a2 = u * u;
            line.X[m] = a0 * ax + a1 * ctlX + a2 * bx;
            line.Z[m] = a0 * az + a1 * ctlZ + a2 * bz;
        }
    }

    /// <summary>Inward unit normals of an outline loop (TE lower .. LE .. TE upper); at the TE, the inward bisector.</summary>
    /// <summary>The unit direction a fraction <paramref name="s"/> of the way from <paramref name="a"/> to <paramref name="b"/>.</summary>
    private static (double X, double Z) Turn((double X, double Z) a, (double X, double Z) b, double s)
    {
        if (s <= 0) return a;
        if (s >= 1) return b;
        double x = (1 - s) * a.X + s * b.X, z = (1 - s) * a.Z + s * b.Z, len = Math.Sqrt(x * x + z * z);
        return (x / len, z / len);
    }

    private static (double X, double Z) Toward(double fromX, double fromZ, double toX, double toZ)
    {
        double dx = toX - fromX, dz = toZ - fromZ, len = Math.Sqrt(dx * dx + dz * dz);
        return (dx / len, dz / len);
    }

    private static (double[] X, double[] Z) InwardNormals(double[] wx, double[] wz)
    {
        int tw = wx.Length;
        var nx = new double[tw];
        var nz = new double[tw];
        for (int t = 1; t < tw - 1; t++)
        {
            double dx = wx[t + 1] - wx[t - 1], dz = wz[t + 1] - wz[t - 1];
            double len = Math.Sqrt(dx * dx + dz * dz);
            nx[t] = dz / len; nz[t] = -dx / len;   // the outward normal is the tangent turned +90 degrees; inward is its negative
        }
        double lx = wx[1] - wx[0], lz = wz[1] - wz[0], ux = wx[tw - 2] - wx[0], uz = wz[tw - 2] - wz[0];
        double ll = Math.Sqrt(lx * lx + lz * lz), lu = Math.Sqrt(ux * ux + uz * uz);
        double bx = lx / ll + ux / lu, bz = lz / ll + uz / lu, lb = Math.Sqrt(bx * bx + bz * bz);
        nx[0] = nx[tw - 1] = bx / lb;
        nz[0] = nz[tw - 1] = bz / lb;
        return (nx, nz);
    }

    /// <summary>
    /// Spreads the x of the far-field points on one straight run (z = <paramref name="lineZ"/>) that starts at the outlet end
    /// <paramref name="from"/> and runs inward to the first point off the line; both ends stay. Each spacing is raised to a
    /// floor (a quarter of the run's mean spacing), the log spacings are smoothed so the ratio changes gently, and the run is
    /// rescaled to its length. Spacings that were already coarse keep their size, so the lines there stay near vertical; a
    /// uniform spread (Jacobi to convergence) tilted the outlet lines by 70 degrees.
    /// </summary>
    private static void SmoothRun(double[] fx, double[] fz, int from, double lineZ)
    {
        int step = from == 0 ? 1 : -1, end = from;
        while (end + step >= 0 && end + step < fx.Length && Math.Abs(fz[end + step] - lineZ) < 1e-12) end += step;
        int lo = Math.Min(from, end), hi = Math.Max(from, end);
        int n = hi - lo;
        if (n < 2) return;
        double length = fx[hi] - fx[lo];
        double floor = 0.25 * Math.Abs(length) / n;
        var logS = new double[n];
        for (int i = 0; i < n; i++) logS[i] = Math.Log(Math.Max(Math.Abs(fx[lo + i + 1] - fx[lo + i]), floor));
        // The run meets the quarter arc at its far end: its spacing there is held to the arc's first segment, or the run's
        // 5 mm cells met an 80 mm arc cell (interpolation weight under 0.05 down the whole span).
        int arcNode = end + step;
        bool arcAtHi = end == hi;
        double arc = arcNode >= 0 && arcNode < fx.Length
            ? Math.Log(Math.Sqrt((fx[arcNode] - fx[end]) * (fx[arcNode] - fx[end]) + (fz[arcNode] - fz[end]) * (fz[arcNode] - fz[end])))
            : double.NaN;
        var next = new double[n];
        for (int pass = 0; pass < 20; pass++)
        {
            for (int i = 0; i < n; i++)
            {
                double before = i > 0 ? logS[i - 1] : !arcAtHi && !double.IsNaN(arc) ? arc : logS[i];
                double after = i < n - 1 ? logS[i + 1] : arcAtHi && !double.IsNaN(arc) ? arc : logS[i];
                next[i] = 0.25 * before + 0.5 * logS[i] + 0.25 * after;
            }
            (logS, next) = (next, logS);
            double total = 0;
            for (int i = 0; i < n; i++) total += Math.Exp(logS[i]);
            double shift = Math.Log(Math.Abs(length) / total);
            for (int i = 0; i < n; i++) logS[i] += shift;
        }
        for (int i = 1; i < n; i++) fx[lo + i] = fx[lo + i - 1] + Math.Sign(length) * Math.Exp(logS[i - 1]);
    }

    /// <summary>
    /// Spreads the starting directions of neighbouring C-grid lines that converge: two lines a gap g apart whose directions
    /// close at rate c meet within their bend b (where they turn to their far targets) when c b / 2 reaches g, so each pair
    /// is held to c &lt;= g / b by turning both apart, repeated until no pair closes too fast. A corner then fans over many
    /// lines; lines that already diverge (every convex wall) keep their normals. The two outlet lines stay fixed.
    /// </summary>
    private static void FanNormals(double[] ix, double[] iz, double[] nx, double[] nz, double[] bend)
    {
        int n = ix.Length;
        for (int pass = 0; pass < 2000; pass++)
        {
            bool moved = false;
            for (int a = 0; a < n - 1; a++)
            {
                int b = a + 1;
                double gx = ix[b] - ix[a], gz = iz[b] - iz[a];
                double gap = Math.Sqrt(gx * gx + gz * gz);
                if (gap <= 0) continue;
                gx /= gap; gz /= gap;
                double closing = -((nx[b] - nx[a]) * gx + (nz[b] - nz[a]) * gz);
                double excess = closing - gap / Math.Max(bend[a], bend[b]);
                if (excess <= 1e-9) continue;
                moved = true;
                double shareA = a == 0 ? 0 : b == n - 1 ? 1 : 0.5;
                if (a > 0) { nx[a] -= shareA * excess * gx; nz[a] -= shareA * excess * gz; Normalize(ref nx[a], ref nz[a]); }
                if (b < n - 1) { nx[b] += (1 - shareA) * excess * gx; nz[b] += (1 - shareA) * excess * gz; Normalize(ref nx[b], ref nz[b]); }
            }
            if (!moved) return;
        }

        static void Normalize(ref double x, ref double z)
        {
            double len = Math.Sqrt(x * x + z * z);
            x /= len; z /= len;
        }
    }

    private sealed record FarField(double Xc, double Z0, double Radius)
    {
        /// <summary>
        /// The far point of C-grid line <paramref name="tau"/>: the wake and the aft wall go straight across to the top or bottom
        /// line; wall nodes ahead of the arc centre map by their arc fraction onto the quarter arcs, so the front stays spread.
        /// </summary>
        public (double X, double Z) Target(int tau, int teCol, int tw, int ns, double x, double[] wx, double[] wz)
        {
            if (tau < teCol) return (x, Z0 - Radius);
            if (tau > teCol + tw - 1) return (x, Z0 + Radius);
            int t = tau - teCol;
            bool upper = t >= ns - 1;
            if (x >= Xc) return (x, upper ? Z0 + Radius : Z0 - Radius);
            int le = ns - 1, step = upper ? 1 : -1, cross = le;
            while (cross + step >= 0 && cross + step < tw && wx[cross + step] < Xc) cross += step;
            double total = 0, part = 0;
            for (int i = le; i != cross; i += step)
            {
                double seg = Math.Sqrt((wx[i + step] - wx[i]) * (wx[i + step] - wx[i]) + (wz[i + step] - wz[i]) * (wz[i + step] - wz[i]));
                total += seg;
                if ((upper && i < t) || (!upper && i > t)) part += seg;   // the arc from the LE to node t
            }
            double f = total > 0 ? part / total : 0;         // 0 at the LE, 1 at the crossing
            double angle = Math.PI * (1 - 0.5 * f);          // pi at the LE, pi/2 at the crossing
            return (Xc + Radius * Math.Cos(angle), Z0 + (upper ? 1 : -1) * Radius * Math.Sin(angle));
        }
    }

    /// <summary>
    /// Seam points of the tip section's core, one per upper/lower pair (0 the TE pair .. le the LE), on the mean line. A pair
    /// aft of chord fraction a (the nose's half-thickness at 2 % chord) sits right over its nodes, so its lines run straight
    /// across the thickness: a core column is a strip far wider than it is thick, its cell centres follow the line from its
    /// base's middle to its top's, and a top shifted along the chord tilts that line toward the faces (a + (1 - a) x shifted
    /// every column by a c). The pairs forward of a all end at one pole, at fraction a: the nose's lines fan into it. Returns
    /// the first pair of that fan. Between a and 3a the seam points close in on the pole as the square of their distance from
    /// it: an aft pair's seam over its own nodes left the gap beside the pole anywhere from 0.04 to 0.49 mm of a 0.6 mm
    /// spacing as the chordwise spacing was refined, and past the tip the fan's last cell (a triangle, its centre a third out)
    /// met the column beside it (a quad as wide at the pole as at the ring, its centre half way) 75 degrees off (FR-074).
    /// </summary>
    private static (double[] X, double[] Z, int Pole, double PoleReach) TipSeams(double[] wx, double[] wz, double[] xs, double chord, bool adaptTip = false)
    {
        int le = xs.Length - 1, tw = 2 * le + 1;
        var midX = new double[le + 1];
        var midZ = new double[le + 1];
        var frac = new double[le + 1];
        int nose = 0;
        for (int t = 0; t <= le; t++)
        {
            midX[t] = 0.5 * (wx[t] + wx[tw - 1 - t]);
            midZ[t] = 0.5 * (wz[t] + wz[tw - 1 - t]);
            frac[t] = xs[le - t];
            if (Math.Abs(frac[t] - 0.02) < Math.Abs(frac[nose] - 0.02)) nose = t;
        }
        double half = 0.5 * Math.Sqrt((wx[nose] - wx[tw - 1 - nose]) * (wx[nose] - wx[tw - 1 - nose])
            + (wz[nose] - wz[tw - 1 - nose]) * (wz[nose] - wz[tw - 1 - nose])) / chord;
        // At least 0.024 on standard sections (0.014 on narrow/corner-relaxed thin tips so the pole tracks the nose's true centre of
        // curvature rather than tilting the first core fan cell > 70 degrees against the C-grid wall cell).
        double a = Math.Clamp(half, adaptTip ? 0.0150 : 0.024, 0.03);
        var sx = new double[le + 1];
        var sz = new double[le + 1];
        int pole = PoleIndex(xs, a);
        for (int t = 1; t <= le; t++)
        {
            double xi = Math.Max(a, frac[t]);
            if (xi < PoleGradedSpan * a) xi = a + (PoleGradedSpan - 1) * a * Math.Pow((xi - a) / ((PoleGradedSpan - 1) * a), 2);
            int i = 0;
            while (i < le - 1 && frac[i + 1] > xi) i++;
            double f = frac[i] > frac[i + 1] ? (frac[i] - xi) / (frac[i] - frac[i + 1]) : 0;
            sx[t] = midX[i] + f * (midX[i + 1] - midX[i]);
            sz[t] = midZ[i] + f * (midZ[i + 1] - midZ[i]);
        }
        for (int t = pole; t <= le; t++) { sx[t] = sx[pole]; sz[t] = sz[pole]; }
        sx[0] = wx[0]; sz[0] = wz[0];
        return (sx, sz, pole, a);
    }

    /// <summary>The loop TE (lower) -> LE -> TE (upper) of a section in its plane; the two TE ends are the same point.</summary>
    private static (double[] X, double[] Z) Outline(PlacedSection s, int ns)
    {
        int tw = 2 * (ns - 1) + 1;
        var x = new double[tw];
        var z = new double[tw];
        for (int i = 0; i < ns; i++)
        {
            x[ns - 1 - i] = s.Lower[i].X; z[ns - 1 - i] = s.Lower[i].Z;
            x[ns - 1 + i] = s.Upper[i].X; z[ns - 1 + i] = s.Upper[i].Z;
        }
        x[tw - 1] = x[0];
        z[tw - 1] = z[0];
        return (x, z);
    }

    private static void CheckSection(PlacedSection s, string where)
    {
        var (u, l) = (s.Upper[^1], s.Lower[^1]);
        double gap = Math.Sqrt((u.X - l.X) * (u.X - l.X) + (u.Z - l.Z) * (u.Z - l.Z));
        if (gap > 1e-9)
            throw new ContractError("CFD-SECTION-TE",
                string.Create(CultureInfo.InvariantCulture, $"The structured wing mesh needs a sharp trailing edge (one point); the {where} section's is {gap * 1000:0.###} mm open."));
        var (a, b) = (s.Upper[0], s.Lower[0]);
        Guard.Require(Math.Abs(a.X - b.X) < 1e-12 && Math.Abs(a.Z - b.Z) < 1e-12, "CFD-CASE-SECTION");
    }

    /// <summary>Chord fractions whose upper-surface arc spacing grows from the nose and the TE spacings to the maximum.</summary>
    internal static double[] ChordFractions(PlacedSection fine, double chord, Options o)
    {
        int n = fine.Upper.Count;
        var xsFine = new double[n];
        var arc = new double[n];
        for (int i = 0; i < n; i++)
        {
            xsFine[i] = (fine.Upper[i].X - fine.Upper[0].X) / chord;
            if (i > 0)
            {
                double dx = fine.Upper[i].X - fine.Upper[i - 1].X, dz = fine.Upper[i].Z - fine.Upper[i - 1].Z;
                arc[i] = arc[i - 1] + Math.Sqrt(dx * dx + dz * dz) / chord;
            }
        }
        double total = arc[^1];
        double g = o.ChordwiseGrowth - 1;
        double Spacing(double s) => Math.Min(o.MaxSpacingChords,
            Math.Min(o.NoseSpacingChords + g * s, o.TrailingEdgeSpacingChords + g * (total - s)));
        const int Fine = 20000;
        var u = new double[Fine + 1];
        for (int i = 1; i <= Fine; i++)
        {
            double s0 = total * (i - 1) / Fine, s1 = total * i / Fine;
            u[i] = u[i - 1] + (s1 - s0) / Spacing(0.5 * (s0 + s1));
        }
        int count = Math.Max(8, (int)Math.Round(u[^1]));
        var result = new double[count + 1];
        int cursor = 0;
        for (int node = 0; node <= count; node++)
        {
            double target = u[^1] * node / count;
            // Fine - 1: the last target is u[Fine] times count over count, which rounds one ulp above u[Fine] for some counts, and
            // the walk then read u[Fine + 1] (an IndexOutOfRangeException at a 1.1 refinement, FR-074).
            while (cursor < Fine - 1 && u[cursor + 1] < target) cursor++;
            double f = u[cursor + 1] > u[cursor] ? (target - u[cursor]) / (u[cursor + 1] - u[cursor]) : 0;
            double s = total * (cursor + Math.Clamp(f, 0, 1)) / Fine;
            int lo = Array.BinarySearch(arc, s);
            if (lo < 0) lo = Math.Max(0, ~lo - 1);
            int hi = Math.Min(n - 1, lo + 1);
            double w = arc[hi] > arc[lo] ? (s - arc[lo]) / (arc[hi] - arc[lo]) : 0;
            result[node] = xsFine[lo] + w * (xsFine[hi] - xsFine[lo]);
        }
        result[0] = 0;
        result[^1] = 1;
        // The last interval is split from the TE out, by the TE cluster's growth from its first spacing. At the cap the core's
        // TE cell is the triangle TE, node 1, the seam over node 1: its centre sits a sixth of its base off the C-grid cell's
        // beside it, which is a first cell thick, so the base is held to a few first cells (a 0.36 mm base put the two
        // centres 84 degrees off the face between them).
        double last = 1 - result[^2], first = o.TrailingEdgeFirstSpacingChords;
        if (first <= 0 || first >= last) return result;
        var steps = new List<double>();
        for (double s = first, sum = 0; sum + s < last; sum += s, s *= o.TrailingEdgeClusterGrowth) steps.Add(s);
        double scale = last / steps.Sum();
        var cluster = new double[steps.Count - 1];
        double at = 1;
        for (int i = 0; i < cluster.Length; i++) { at -= scale * steps[i]; cluster[^(i + 1)] = at; }
        return [.. result[..^1], .. cluster, 1];
    }

    /// <summary>
    /// Cells on each core line: the fewest, from <see cref="Options.CoreCells"/>, whose last cell on the longest line (the tip's
    /// half-thickness) is at most as many first layers long as it is unrefined on the example's 14.4 mm tip. The cap's
    /// seam cells set when a column is coarsened (<see cref="Options.CoarsenAbove"/> first layers), and a count scaled by R
    /// (18 at R = 1.15) left 26 wing faces on the cap under 10 prism layers, against none with the count from here (19).
    /// </summary>
    private static int CoreCellsFor(PlacedSection tip, double h1, Options o)
    {
        double half = 0;
        for (int i = 0; i < tip.Upper.Count && i < tip.Lower.Count; i++) half = Math.Max(half, 0.5 * (tip.Upper[i].Z - tip.Lower[i].Z));
        static double Last(double first, int n, double length) => first * Math.Pow(RatioFor(first, length, n), n - 1);
        double h1Base = 2 * Options.ReferenceFirstLayerHeightMeters, limit = Last(h1Base, o.CoreCells, 0.06 * Options.ReferenceChordMeters) / h1Base;
        int m = o.CoreCells;
        while (Last(h1, m, half) / h1 > limit && m < 200) m++;
        return m;
    }

    internal static List<double> WingStations(double halfSpan, double tipSpacing, double uniform, double growth)
    {
        var fromTip = new List<double> { halfSpan };
        double y = halfSpan, dy = tipSpacing;
        while (dy < uniform && y - dy > uniform)
        {
            y -= dy;
            fromTip.Add(y);
            dy *= growth;
        }
        int n = Math.Max(1, (int)Math.Ceiling(y / uniform));
        for (int i = n - 1; i >= 0; i--) fromTip.Add(y * i / n);
        fromTip.Reverse();
        return fromTip;
    }

    private static List<double> WingStationsAdaptedTip(
        double halfSpan, double tipSpacing, double handoverSpacing, double uniform, double tipGrowth, double inboardGrowth)
    {
        var fromTip = new List<double> { halfSpan };
        double y = halfSpan, dy = tipSpacing;
        double cornerZoneSpan = Math.Min(0.013 * halfSpan, 0.0058);
        double cornerStepCap = Math.Min(handoverSpacing, 1.75e-4 * (handoverSpacing / 2.6e-4));
        int strip = 0;
        while (dy < uniform && y - dy > uniform)
        {
            y -= dy;
            fromTip.Add(y);
            strip++;
            // Grow rapidly from 27 um up to ~175 um (so narrow tip strips carry >= 20 prism layers), then hold <= 175 um across
            // the outer 5.8 mm corner-blend / sculpted-tip zone so bilinear wall quads stay planar within sub-micron first cells.
            if (halfSpan - y < cornerZoneSpan)
            {
                double g = strip >= 1 && dy < cornerStepCap ? tipGrowth : 1.03;
                dy = Math.Min(dy * g, cornerStepCap);
            }
            else
            {
                dy *= strip >= 1 && dy < handoverSpacing ? tipGrowth : inboardGrowth;
            }
        }
        int n = Math.Max(1, (int)Math.Ceiling(y / uniform));
        for (int i = n - 1; i >= 0; i--) fromTip.Add(y * i / n);
        fromTip.Reverse();
        return fromTip;
    }

    /// <summary>Seam points beside the LE pole: graded out to this many times the pole's chord fraction (see TipSeams).</summary>
    private const double PoleGradedSpan = 3.0;

    /// <summary>The power of the angle left to the pole by which the teardrop's seam points close in on it (see the teardrop).</summary>
    private const double SeamGrading = 1.3;

    /// <summary>The settings derived from the requested first cell. Below the thin cell (1.25 um, FR-082 option B) the stations past the
    /// tip keep the thin cell's series: their first step and the coarsening quantum are the thin cell's h1
    /// (<see cref="Derived.BeyondTipQuantum"/>); the cap's corner compression is the fraction <see cref="Derived.CapCornerFraction"/> =
    /// TipCornerLayerFraction x (h1 / quantum) of that step, so the corner's first cap cell is TipCornerLayerFraction x h1, the same as with
    /// no change; and the far beyond-tip step shortens by h / 1.25 um (<see cref="Derived.FarStepFactor"/>). The core's and the C-grid's
    /// first cells stay h1. At 1.25 um and above every value is the one the mesher used before, exactly: h1 / h1 is 1, and the rest are
    /// products, quotients, minimums and maximums of the same doubles. <see cref="Derived.LayerCountExact"/> (j1 before its ceiling) comes
    /// from logarithms, so a pin compares it with a tolerance.
    /// Below the thinner cell (1.15 um, FR-160) <see cref="Derived.HeldH1"/> is the thinner cell's h1, and two things take it: the cap's
    /// corner compression (<see cref="Derived.CapCornerFraction"/>), and the wall height within TipEdgeLayerSpanMeters of the tip plane,
    /// both sides (Build's WallBase), so the tip region is the 1.15 um mesh's. At 1.00 um without them the first cap step at the LE corner
    /// read 70.65 degrees and the trailing-edge cap step's weight 0.0474. At 1.15 um and above HeldH1 is h1 itself and the fraction is
    /// the one above, so nothing there moves.</summary>
    internal readonly record struct Derived(double H1, double BeyondTipQuantum, double CapCornerFraction, double FarStepFactor, double LayerCountExact,
        double HeldH1);

    internal static Derived DerivedFor(double firstLayerHeightMeters, Options o)
    {
        double h1 = 2.0 * firstLayerHeightMeters / o.Refinement;
        double quantum = Math.Max(h1, 2.0 * ThinFirstLayerHeightMeters / o.Refinement);
        double hHeld = firstLayerHeightMeters < ThinnerFirstLayerHeightMeters ? 2.0 * ThinnerFirstLayerHeightMeters / o.Refinement : h1;
        return new Derived(h1, quantum, o.TipCornerLayerFraction * (hHeld / quantum), Math.Min(1, firstLayerHeightMeters / ThinFirstLayerHeightMeters),
            Math.Log(o.LayerHandoverMeters / h1) / Math.Log(o.LayerGrowth), hHeld);
    }

    /// <summary>The first pair of the teardrop's pole: the pairs nearer the LE than the chord fraction <paramref name="reach"/> all run into it.</summary>
    private static int PoleIndex(double[] xs, double reach)
    {
        int le = xs.Length - 1, pole = le - 1;
        while (pole > 1 && xs[le - pole + 1] < reach) pole--;
        return pole;
    }

    /// <summary>The teardrop's node positions by arc length from the TE: the spacing falls from <paramref name="teArc"/> by 1.5 a pair to an
    /// even spacing that fills the half-perimeter up to the LE's last <paramref name="leArc"/> (see step 5 of Build).</summary>
    internal static double[] ArcPositions(int le, double halfPerimeter, double teArc, double leArc)
    {
        double Fill(double even)
        {
            double sum = leArc;
            for (int p = 0; p < le - 1; p++) sum += Math.Max(even, teArc * Math.Pow(1.5, -p));
            return sum;
        }
        double lo = 0, hi = halfPerimeter;
        for (int it = 0; it < 100; it++) { double mid = 0.5 * (lo + hi); if (Fill(mid) > halfPerimeter) hi = mid; else lo = mid; }
        var arcPos = new double[le + 1];
        for (int p = 0; p < le - 1; p++) arcPos[p + 1] = arcPos[p] + Math.Max(lo, teArc * Math.Pow(1.5, -p));
        arcPos[le] = halfPerimeter;
        return arcPos;
    }

    /// <summary>The LE arc that keeps the pole fan's arc (half-perimeter less the pole's arc position) at the thin cell's value, for a
    /// requested cell under 1.25 um (FR-082): the thin cell's layout (<paramref name="leThin"/>, <paramref name="poleThin"/>) with
    /// <paramref name="leArc"/> gives the target, and the requested layout's LE arc is solved to meet it (bisection; the fan grows with
    /// the LE arc). At 1.25 um and above it returns <paramref name="leArc"/> itself, so no mesh there moves.</summary>
    internal static double PoleFanLeArc(double firstLayerHeightMeters, double leArc, double halfPerimeter, double teArc, int le, int pole, int leThin, int poleThin)
    {
        if (firstLayerHeightMeters >= ThinFirstLayerHeightMeters) return leArc;
        double target = halfPerimeter - ArcPositions(leThin, halfPerimeter, teArc, leArc)[poleThin];
        double lo = 0, hi = halfPerimeter;
        for (int it = 0; it < 100; it++) { double mid = 0.5 * (lo + hi); if (halfPerimeter - ArcPositions(le, halfPerimeter, teArc, mid)[pole] > target) hi = mid; else lo = mid; }
        return hi;
    }

    internal static List<double> BeyondStations(double tipY, double yMax, double h1, Options o)
    {
        var list = new List<double>();
        double y = tipY, dy = h1;
        for (int i = 1; ; i++)
        {
            double next = y + dy;
            if (next >= yMax || yMax - next < 0.5 * dy)
            {
                // The rest in equal steps, none longer than this one: folded into one last step it was up to 1.5 times the
                // largest spacing (0.146 m against 0.114 m at a 1.32 refinement, the TE fan's core cells at aspect 1299, FR-074).
                int steps = (int)Math.Ceiling((yMax - y) / dy - 1e-9);
                for (int s = 1; s < steps; s++) list.Add(y + (yMax - y) * s / steps);
                list.Add(yMax);
                break;
            }
            list.Add(next);
            y = next;
            double growth = i < o.CapFineLayers ? o.CapFineGrowth : dy < o.BeyondTipCoarseSizeMeters ? o.SpanwiseGrowth : o.BeyondTipCoarseGrowth;
            dy = Math.Min(dy * growth, o.BeyondTipMaxSpacingMeters);
        }
        return list;
    }

    /// <summary>Wake node x from the TE (index 0) to the outlet (index n): geometric from <paramref name="first"/>.</summary>
    private static double[] WakeStations(double xTe, double xOut, int n, double first)
    {
        double length = xOut - xTe;
        double r = Math.Pow(SectionCase.GradingRatio(length, first, n), 1.0 / Math.Max(1, n - 1));
        var x = new double[n + 1];
        double cell = first, sum = 0;
        for (int i = 1; i <= n; i++) { sum += cell; x[i] = sum; cell *= r; }
        for (int i = 0; i <= n; i++) x[i] = xTe + length * x[i] / sum;
        return x;
    }

    /// <summary>
    /// Distances from the wall at nodes 0..<paramref name="total"/>: <paramref name="layers"/> cells growing by
    /// <paramref name="growth"/> from <paramref name="first"/>, then the rest growing by the ratio that ends at
    /// <paramref name="length"/>. A line shorter than the layers is one geometric run; a line too short for the first cell is even.
    /// </summary>
    internal static double[] Distribution(double first, double length, int layers, double growth, int total)
    {
        var d = new double[total + 1];
        layers = Math.Min(layers, total);
        if (total * first >= length)
        {
            for (int i = 0; i <= total; i++) d[i] = length * i / total;
            return d;
        }
        double sumLayers = first * (Math.Pow(growth, layers) - 1) / (growth - 1);
        if (layers == total || sumLayers >= length)
        {
            double r = RatioFor(first, length, total), cell = first, s = 0;
            for (int i = 1; i <= total; i++) { s += cell; d[i] = s; cell *= r; }
            d[total] = length;
            return d;
        }
        double c = first, acc = 0;
        for (int i = 1; i <= layers; i++) { acc += c; d[i] = acc; c *= growth; }
        int rest = total - layers;
        double r2 = Math.Max(1.0, RatioFor(c, length - acc, rest)), cell2 = c, s2 = 0;
        var part = new double[rest];
        for (int i = 0; i < rest; i++) { s2 += cell2; part[i] = s2; cell2 *= r2; }
        for (int i = 0; i < rest; i++) d[layers + 1 + i] = acc + (length - acc) * part[i] / s2;
        d[total] = length;
        return d;
    }

    /// <summary>The ratio r with first (r^n - 1) / (r - 1) = length (1 when first x n = length; below 1 when the line is short).</summary>
    private static double RatioFor(double first, double length, int n)
    {
        if (n <= 1) return 1;
        double target = length / first;
        if (Math.Abs(target - n) < 1e-12) return 1;
        double lo = target > n ? 1 + 1e-12 : 1e-6, hi = target > n ? 4.0 : 1 - 1e-12;
        while (target > n && Sum(hi, n) < target) hi *= 2;
        for (int i = 0; i < 200; i++)
        {
            double mid = 0.5 * (lo + hi);
            if (Sum(mid, n) < target) lo = mid; else hi = mid;
        }
        return 0.5 * (lo + hi);

        static double Sum(double r, int n) => Math.Abs(r - 1) < 1e-14 ? n : (Math.Pow(r, n) - 1) / (r - 1);
    }

    /// <summary>Linear from 0, then easing to 1 with zero slope at v = 1 (from v = 0.5), so the morph neither starts slowly nor
    /// stops with a kink: a smooth step's slow start let the TE thicken ahead of the morph (C cells 87 degrees off at the cap),
    /// and a linear ramp's corner tilted the wake's bend front at the station where it stopped. It eases in over the first
    /// <paramref name="ease"/> (a fraction of the span) with slope growing from 0: at full slope from the cap, each micron step
    /// moved the TE fan's core nodes 0.2 um toward the teardrop, as much as the fan's cells are thick (face tets).</summary>
    private static double MorphRamp(double v, double ease)
    {
        v = Math.Clamp(v, 0, 1);
        double f = v < ease ? v * v / (2 * ease) : v <= 0.5 ? v - ease / 2 : 0.5 - ease / 2 + (v - 0.5) - (v - 0.5) * (v - 0.5);
        return f / (0.75 - ease / 2);
    }

    /// <summary>
    /// Samples the C line's curve I + q e(q) (e the normalised-free blend of the normal n and the target direction u by
    /// SmoothStep(q / bend)) at q = length (k / N)^3, fine through the bend, into <paramref name="q"/> and its cumulative chord
    /// length into <paramref name="s"/>; returns the curve's length.
    /// </summary>
    private static double ArcLengths(double ix, double iz, double nx, double nz, double ux, double uz, double bend, double length, double[] q, double[] s)
    {
        int n = q.Length - 1;
        double px = ix, pz = iz;
        q[0] = 0; s[0] = 0;
        for (int k = 1; k <= n; k++)
        {
            double t = (double)k / n;
            q[k] = length * t * t * t;
            double beta = SmoothStep(q[k] / bend);
            double x = ix + q[k] * ((1 - beta) * nx + beta * ux), z = iz + q[k] * ((1 - beta) * nz + beta * uz);
            s[k] = s[k - 1] + Math.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz));
            px = x; pz = z;
        }
        return s[n];
    }

    /// <summary>The curve parameter at arc length <paramref name="target"/> (linear between <see cref="ArcLengths"/>' samples).</summary>
    private static double AtArcLength(double[] q, double[] s, double target)
    {
        if (target <= 0) return 0;
        int n = s.Length - 1;
        if (target >= s[n]) return q[n];
        int lo = 0, hi = n;
        while (hi - lo > 1) { int mid = (lo + hi) / 2; if (s[mid] <= target) lo = mid; else hi = mid; }
        return q[lo] + (q[hi] - q[lo]) * (target - s[lo]) / (s[hi] - s[lo]);
    }

    private static double SmoothStep(double v)
    {
        v = Math.Clamp(v, 0, 1);
        return v * v * (3 - 2 * v);
    }

    /// <summary>
    /// Blends the monotonic-tangent C-line curve around the convex leading-edge nose (<paramref name="mono"/> = 1) into the standard
    /// SmoothStep bend on the aft airfoil and wake (<paramref name="mono"/> = 0), preventing upward Z-reversal overshoot on swept/anhedral
    /// narrow tips while keeping aft/wake lines strictly aligned with <see cref="FanNormals"/>.
    /// </summary>
    private static (double X, double Z) BlendedCLinePoint(
        double ix, double iz, double nx, double nz, double ux, double uz, double fx, double fz,
        double bend, double length, double mono, double q)
    {
        double b3 = bend / 3.0;
        double omv = 1.0 - Math.Min(1.0, q / bend);
        double w = b3 * (1.0 - omv * omv * omv);
        double s = (q - w) / Math.Max(length - b3, 1e-12);
        double mx = ix + w * nx + s * (fx - ix - b3 * nx);
        double mz = iz + w * nz + s * (fz - iz - b3 * nz);
        if (mono >= 1.0) return (mx, mz);
        double beta = SmoothStep(q / bend);
        double sx = ix + q * ((1.0 - beta) * nx + beta * ux);
        double sz = iz + q * ((1.0 - beta) * nz + beta * uz);
        return ((1.0 - mono) * sx + mono * mx, (1.0 - mono) * sz + mono * mz);
    }

    private static double ArcLengthsBlended(
        double ix, double iz, double nx, double nz, double ux, double uz, double fx, double fz,
        double bend, double length, double mono, double[] q, double[] s)
    {
        int n = q.Length - 1;
        double px = ix, pz = iz;
        q[0] = 0; s[0] = 0;
        for (int k = 1; k <= n; k++)
        {
            double t = (double)k / n;
            q[k] = length * t * t * t;
            var (x, z) = BlendedCLinePoint(ix, iz, nx, nz, ux, uz, fx, fz, bend, length, mono, q[k]);
            s[k] = s[k - 1] + Math.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz));
            px = x; pz = z;
        }
        return s[n];
    }

    /// <summary>
    /// Samples the outer 10 % of the half-span on a 2-point chord grid to detect CAD-sculpted tip corners whose leading or trailing
    /// planform rail exceeds <see cref="Options.SteepTipSlopeThreshold"/> (|dX/dY| &gt; 0.55). Linear-taper wings have |dX/dY| &lt; 0.37.
    /// </summary>
    internal static double MaxOuterPlanformSlope(byte[] source, double halfSpan, CancellationToken cancellation)
    {
        if (!(halfSpan > 0)) return 0;
        double[] etas = [0.90, 0.93, 0.955, 0.975, 0.985, 0.992, 0.996, 0.9985, 1.0];
        var probe = Placement.PlacedSections(source, etas, [0.0, 1.0], cancellation);
        double maxSlope = 0;
        for (int i = 1; i < etas.Length; i++)
        {
            double dy = (etas[i] - etas[i - 1]) * halfSpan;
            if (!(dy > 0)) continue;
            double dLe = Math.Abs(probe[i].Upper[0].X - probe[i - 1].Upper[0].X) / dy;
            double dTe = Math.Abs(probe[i].Upper[^1].X - probe[i - 1].Upper[^1].X) / dy;
            maxSlope = Math.Max(maxSlope, Math.Max(dLe, dTe));
        }
        return maxSlope;
    }

    /// <summary>
    /// Smoothly bounds outer-corner planform rail slopes |dX/dY| over the outermost min(7.2 % half-span, 32 mm) so y = const station
    /// planes do not shear C-grid and core cells past the non-orthogonality and corner-tilt limits, while clamping rails inside the
    /// authored [minX, maxX] envelope for R5 bounding-box and area compliance.
    /// </summary>
    private static (double[] SmoothLe, double[] SmoothTe) ComputeRelaxedTipPlanform(
        byte[] source, IReadOnlyList<double> wingY, double halfSpan, CancellationToken cancellation)
    {
        int n = wingY.Count;
        var ends = Placement.PlacedSections(source, [.. wingY.Select(v => Math.Clamp(v / halfSpan, 0, 1))], [0.0, 1.0], cancellation);
        var rawLe = new double[n];
        var rawTe = new double[n];
        double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
        for (int k = 0; k < n; k++)
        {
            rawLe[k] = ends[k].Upper[0].X;
            rawTe[k] = ends[k].Upper[^1].X;
            minX = Math.Min(minX, rawLe[k]);
            maxX = Math.Max(maxX, rawTe[k]);
        }
        var smoothLe = (double[])rawLe.Clone();
        var smoothTe = (double[])rawTe.Clone();
        double relaxSpan = Math.Min(0.072 * halfSpan, 0.032);
        double fullSpan = Math.Min(0.016 * halfSpan, 0.007);
        double yStart = halfSpan - relaxSpan;
        double yFull = halfSpan - fullSpan;
        static double ClampSlope(double s, double cap)
        {
            double a = Math.Abs(s), knee = 0.75 * cap;
            if (a <= knee) return s;
            double room = cap - knee;
            return Math.Sign(s) * (knee + room * Math.Tanh((a - knee) / room));
        }
        for (int k = 1; k < n; k++)
        {
            if (wingY[k] <= yStart) continue;
            double dy = wingY[k] - wingY[k - 1];
            if (!(dy > 0)) continue;
            double blend = SmoothStep((wingY[k] - yStart) / Math.Max(yFull - yStart, 1e-9));
            double cap = (1.0 - blend) * 1.25 + blend * 0.14;
            double dLe = (rawLe[k] - rawLe[k - 1]) / dy;
            double dTe = (rawTe[k] - rawTe[k - 1]) / dy;
            double maxLe = Math.Max(minX, maxX - 1e-4);
            smoothLe[k] = Math.Clamp(smoothLe[k - 1] + ClampSlope(dLe, cap) * dy, minX, maxLe);
            double minTe = smoothLe[k] + 1e-4;
            smoothTe[k] = Math.Clamp(smoothTe[k - 1] + ClampSlope(dTe, cap) * dy, minTe, Math.Max(minTe, maxX));
        }
        return (smoothLe, smoothTe);
    }

    private static IReadOnlyList<PlacedSection> ApplyAdaptedTipSections(
        IReadOnlyList<PlacedSection> sections, IReadOnlyList<double> wingY, double halfSpan, double h1,
        double rawTipHalfZ, double zAllowance, (double[] SmoothLe, double[] SmoothTe)? planformRelax)
    {
        int nSec = sections.Count;
        var result = new PlacedSection[nSec];
        double teFloorSpan = Math.Min(0.025 * halfSpan, 0.010);
        double yTeFloorStart = halfSpan - teFloorSpan;
        double floorHalfZ = rawTipHalfZ + Math.Min(zAllowance, 0.65 * rawTipHalfZ);

        // Smoothly bound outer-corner dihedral slope |d(midZ)/dY| over the final 6.5 mm within <= 0.21 mm (< 0.30 mm R5 box limit)
        // so steep gull/anhedral tips combined with corner blends stay well under 30 deg corner tilt across y = const planes.
        var midShiftZ = new double[nSec];
        double dihedralEaseSpan = Math.Min(0.015 * halfSpan, 0.0065);
        double yDihedralStart = halfSpan - dihedralEaseSpan;
        double rawMeanZPrev = 0.5 * (sections[0].Upper[0].Z + sections[0].Lower[0].Z);
        double smoothMeanZ = rawMeanZPrev;
        for (int k = 1; k < nSec; k++)
        {
            double rawMeanZ = 0.5 * (sections[k].Upper[0].Z + sections[k].Lower[0].Z);
            if (wingY[k] <= yDihedralStart)
            {
                smoothMeanZ = rawMeanZ;
            }
            else
            {
                double dy = wingY[k] - wingY[k - 1];
                double blend = SmoothStep((wingY[k] - yDihedralStart) / Math.Max(dihedralEaseSpan, 1e-9));
                double zSlopeCap = (1.0 - blend) * 0.42 + blend * 0.08;
                double rawSlope = dy > 0 ? (rawMeanZ - rawMeanZPrev) / dy : 0;
                double clampedSlope = Math.Abs(rawSlope) <= zSlopeCap ? rawSlope : Math.Sign(rawSlope) * zSlopeCap;
                smoothMeanZ = Math.Clamp(smoothMeanZ + clampedSlope * dy, rawMeanZ - 0.00021, rawMeanZ + 0.00021);
                midShiftZ[k] = smoothMeanZ - rawMeanZ;
            }
            rawMeanZPrev = rawMeanZ;
        }

        for (int k = 0; k < nSec; k++)
        {
            var s = sections[k];
            double rawLe = s.Upper[0].X, rawTe = s.Upper[^1].X;
            double targetLe = planformRelax is { } rLe ? rLe.SmoothLe[k] : rawLe;
            double targetTe = planformRelax is { } rTe ? rTe.SmoothTe[k] : rawTe;
            bool movedPlanform = Math.Abs(targetLe - rawLe) > 1e-14 || Math.Abs(targetTe - rawTe) > 1e-14 || Math.Abs(midShiftZ[k]) > 1e-14;
            double teBlend = wingY[k] > yTeFloorStart ? SmoothStep((wingY[k] - yTeFloorStart) / Math.Max(teFloorSpan, 1e-9)) : 0;
            if (!movedPlanform && teBlend <= 0)
            {
                result[k] = s;
                continue;
            }
            double rawChord = rawTe - rawLe, newChord = targetTe - targetLe;
            if (!(rawChord > 1e-9 && newChord > 1e-9))
                throw new ContractError("CFD-MESH-TIP", "The structured wing mesh encountered a degenerate interior section chord.");
            double scaleX = newChord / rawChord;
            int count = Math.Min(s.Upper.Count, s.Lower.Count);
            double maxHalfZ = 0;
            for (int i = 0; i < count; i++) maxHalfZ = Math.Max(maxHalfZ, 0.5 * Math.Abs(s.Upper[i].Z - s.Lower[i].Z));
            // Smoothly level outer-millimetre thickness pinch toward floorHalfZ (within R5's 0.3 mm box tolerance) so d(halfZ)/dY
            // eases gently across the last 2 mm instead of rotating upper-surface C-grid normals > 30 degrees at j = 30..40.
            double diff = maxHalfZ - floorHalfZ;
            double softFloor = 0.5 * (maxHalfZ + floorHalfZ + Math.Sqrt(diff * diff + 2.25e-8));
            double targetHalfZ = Math.Min(maxHalfZ * Math.Max(1.0, scaleX), softFloor);
            double scaleZ = maxHalfZ > 1e-9 ? targetHalfZ / maxHalfZ : 1.0;
            double zLe = 0.5 * (s.Upper[0].Z + s.Lower[0].Z);
            var upper = new Point3[s.Upper.Count];
            var lower = new Point3[s.Lower.Count];
            for (int i = 0; i < count; i++)
            {
                double uUp = (s.Upper[i].X - rawLe) / rawChord;
                double uLo = (s.Lower[i].X - rawLe) / rawChord;
                double midZ = zLe + midShiftZ[k] + scaleZ * (0.5 * (s.Upper[i].Z + s.Lower[i].Z) - zLe);
                double halfZ = scaleZ * 0.5 * (s.Upper[i].Z - s.Lower[i].Z);
                // Keep LE (i == 0) and sharp TE (i == count - 1) exact; provide a ~10 um interior aft half-thickness floor near
                // the cap so the TE fan's centroid does not sit > 70 degrees off the first C-grid wall cell on razor-thin tips.
                if (teBlend > 0 && i > 0 && i < count - 1)
                {
                    double hTe = 3.6 * h1 * teBlend * SmoothStep((0.5 * (uUp + uLo) - 0.3) / 0.4);
                    int sign = halfZ >= 0 ? 1 : -1;
                    halfZ = sign * Math.Sqrt(halfZ * halfZ + hTe * hTe);
                }
                upper[i] = new Point3(targetLe + uUp * newChord, s.Upper[i].Y, midZ + halfZ);
                lower[i] = new Point3(targetLe + uLo * newChord, s.Lower[i].Y, midZ - halfZ);
            }
            result[k] = s with { Upper = upper, Lower = lower };
        }
        return result;
    }
}

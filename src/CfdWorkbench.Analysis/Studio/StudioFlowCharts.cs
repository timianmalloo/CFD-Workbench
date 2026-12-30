using System.Globalization;
using CfdWorkbench.Analysis.LiveGpu;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>
/// The Studio side pane's two flow charts as <see cref="ChartModel"/>s, the record the existing chart view draws: the live run
/// curves (residuals, Cl and Cd by iteration, US-6) and the section pressure at the slice, CFD against the product's own section
/// method (-Cp(x/c), US-7). Pure: the Desktop controls only host them.
/// </summary>
public static class StudioFlowCharts
{
    /// <summary>What every live curve says until the mesh gate and the convergence check have both passed.</summary>
    public const string LiveLabel = "Live, in progress"; // COPY-1183

    public const string EndedLabel = "The run ended without meeting its convergence check, so these curves are its last values, not a result."; // COPY-1184

    /// <summary>
    /// The live curves' status: <see cref="LiveLabel"/> while the run goes on, the run's own converged label once the mesh gate and
    /// the convergence check have passed (it is null until both have), and <see cref="EndedLabel"/> for a run that ended without it.
    /// </summary>
    public static string LiveStatus(bool ended, string? convergedLabel) =>
        !string.IsNullOrWhiteSpace(convergedLabel) ? convergedLabel : ended ? EndedLabel : LiveLabel;

    /// <summary>Three charts, top to bottom: the residuals on a log scale, then Cl, then Cd, each by iteration and each carrying the status.</summary>
    public static IReadOnlyList<ChartModel> LiveCurves(FlowRunSeries series, string status)
    {
        ArgumentNullException.ThrowIfNull(series);
        var residuals = series.Residuals.Select((line, i) => new ChartSeries(line.Name,
            line.Iterations.Zip(line.Values).Where(p => p.Second > 0).Select(p => new ChartPoint(p.First, Math.Log10(p.Second))).ToList(),
            i % 2 == 1, i < 2 ? "none" : "dot", i % 4)).ToList();
        ChartSeries Line(FlowSeriesLine? line, string name) =>
            new(name, line is null ? [] : line.Iterations.Zip(line.Values).Select(p => new ChartPoint(p.First, p.Second)).ToList(), false, "none", 0);
        return
        [
            new ChartModel("live-residuals", "Residuals", [new ChartPlot("Residuals", "iteration", "log10 initial residual", false, residuals, [])],
                "", status, residuals.Count == 0 ? WaitingForSolver : null),
            new ChartModel("live-cl", "Lift coefficient", [new ChartPlot("Cl", "iteration", "Cl", false, [Line(series.Cl, "Cl")], [])],
                "", status, series.Cl is null ? WaitingForSolver : null),
            new ChartModel("live-cd", "Drag coefficient", [new ChartPlot("Cd", "iteration", "Cd", false, [Line(series.Cd, "Cd")], [])],
                "", status, series.Cd is null ? WaitingForSolver : null),
        ];
    }

    /// <summary>The Live GPU tier's one chart: the change of density between two frames on a log scale, or "not recorded". It says how settled the picture is, not how right.</summary>
    public static IReadOnlyList<ChartModel> LiveGpuCurve(FlowRunSeries series, string status)
    {
        ArgumentNullException.ThrowIfNull(series);
        const string name = LiveGpuEstimate.DensityChange;
        var lines = series.Residuals.Select(line => new ChartSeries(name,
            line.Iterations.Zip(line.Values).Where(p => p.Second > 0).Select(p => new ChartPoint(p.First, Math.Log10(p.Second))).ToList(), false, "none", 0)).ToList();
        return [new ChartModel("live-density", name, [new ChartPlot(name, "step", "log10 " + name, false, lines, [])], "", status, lines.Count == 0 ? LiveGpuEstimate.NotRecorded : null)];
    }

    private const string WaitingForSolver = "Waiting for the solver's first iteration."; // COPY-1185

    /// <summary>
    /// One plot of -Cp against x/c at the slice (Cp drawn suction up, as every Cp chart of the product is): the solved wall pressure (CFD) and the product's own section method at the same
    /// station (local: the panel method, inviscid, at the angle the lattice gives that station), each side its own line. When the
    /// local curve cannot be computed, <paramref name="localUnavailable"/> says why and only the CFD lines are drawn.
    /// </summary>
    public static ChartModel SectionCp(FlowSectionSlice slice, PanelResult? local, string? localUnavailable = null, bool isLiveGpuPreview = false)
    {
        ArgumentNullException.ThrowIfNull(slice);
        static List<ChartPoint> Cfd(IEnumerable<FlowSurfaceSample> side) => side.OrderBy(s => s.XOverC).Select(s => new ChartPoint(s.XOverC, s.Cp)).ToList();
        static List<ChartPoint> Panel(IEnumerable<PanelCp> side) => side.OrderBy(p => p.X).Select(p => new ChartPoint(p.X, p.Cp)).ToList();
        string upperLabel = isLiveGpuPreview ? LiveGpuUpper : CfdUpper;
        string lowerLabel = isLiveGpuPreview ? LiveGpuLower : CfdLower;
        var series = new List<ChartSeries>
        {
            new(upperLabel, Cfd(slice.UpperSamples), false, "dot", 0),
            new(lowerLabel, Cfd(slice.LowerSamples), true, "dot", 0),
        };
        if (local is not null)
        {
            series.Add(new(LocalUpper, Panel(local.Upper), false, "none", 1));
            series.Add(new(LocalLower, Panel(local.Lower), true, "none", 1));
        }
        string title = string.Create(CultureInfo.InvariantCulture, $"Pressure at span {slice.Eta:0.00}"); // COPY-1192
        string baseLegend = isLiveGpuPreview ? LiveGpuSectionCpLegend : SectionCpLegend;
        string legend = local is not null ? baseLegend : baseLegend + " " + (localUnavailable ?? LocalNotComputed);
        return new ChartModel("section-cp", title, [new ChartPlot(title, "x/c", "Cp (suction up)", true, series, [])], legend, slice.ProfileId);
    }

    public const string CfdUpper = "CFD, suction side"; // COPY-1186
    public const string CfdLower = "CFD, pressure side"; // COPY-1187
    public const string LiveGpuUpper = "Live GPU preview, suction side";
    public const string LiveGpuLower = "Live GPU preview, pressure side";
    public const string LocalUpper = "Local, suction side"; // COPY-1188
    public const string LocalLower = "Local, pressure side"; // COPY-1189

    private const string SectionCpLegend =
        "CFD is the solved wall pressure at the slice. Local is the panel method at the same station: no boundary layer, at the angle the lattice gives that station."; // COPY-1190

    private const string LiveGpuSectionCpLegend =
        "Live GPU preview is this tier's steady panel pressure at the slice: a screen only, not a prediction, and not 3D OpenFOAM RANS. Local is the panel method at the same station: no boundary layer, at the angle the lattice gives that station.";

    private const string LocalNotComputed = "The local curve could not be computed for this wing."; // COPY-1191

    /// <summary>
    /// The local section pressure for the operating point a flow result was solved at. The lattice and its coupling run once (seconds);
    /// each slice then evaluates its section from those strip loads (effective angle) with the panel method,
    /// exactly as the local estimate does for a single station (<see cref="SectionTier.Evaluate"/>: the governing station is re-solved at
    /// <see cref="PanelMethod.GoverningPanelCount"/> panels). Build one per flow result and call <see cref="At"/> as the slice moves.
    /// </summary>
    public sealed class LocalSectionSolver
    {
        private readonly byte[] foilDsl;
        private readonly IReadOnlyList<StripLoad> strips;
        private readonly OperatingPoint op;
        private readonly WaterRecord water;

        public LocalSectionSolver(byte[] foilDsl, FlowArtifactProvenance at, CancellationToken cancellation = default)
        {
            ArgumentNullException.ThrowIfNull(foilDsl);
            ArgumentNullException.ThrowIfNull(at);
            this.foilDsl = foilDsl;
            var wingMethod = new ProductWingMethod();
            var settings = wingMethod.Settings;
            var etas = settings.SectionEtas ?? throw new ContractError("STU-LOCAL-INPUT", "Wing station grid is unavailable.");
            var xs = settings.SectionXs ?? throw new ContractError("STU-LOCAL-INPUT", "Section chord grid is unavailable.");
            var sections = Placement.Sections(foilDsl, etas, xs, cancellation);
            water = WaterOf(at);
            op = new OperatingPoint(at.SpeedMps, DisciplinePresets.StandardAtmospherePa, at.DepthRefMeters, DisciplinePresets.RootLeadingEdgeDatum, at.AlphaDeg, null);
            var solution = wingMethod.Solve(sections, op, water, cancellation);
            strips = wingMethod.Couple(foilDsl, sections, solution, op, water, cancellation);
        }

        /// <summary>The section at |<paramref name="eta"/>|: its η, effective angle and panel solve.</summary>
        public SectionStationResult At(double eta, CancellationToken cancellation = default)
        {
            if (!double.IsFinite(eta) || Math.Abs(eta) > FlowArtifactExtractor.MaxSliceEta)
                throw new ContractError("STU-SLICE-RANGE", "Slice span position must lie within -0.96 to +0.96.");
            return SectionTier.Evaluate(foilDsl, [Math.Abs(eta)], strips, op, water, cancellation).Stations[0];
        }
    }

    /// <summary>The result's own water: its density and vapour pressure, at the temperature whose vapour pressure that is.</summary>
    // simplify: the temperature is found from the vapour pressure by bisection, as StudioOrchestrator.EvaluateAt does (two copies of
    // one inversion); ceiling: the provenance keeps density and vapour pressure but not temperature; upgrade trigger: a WaterTable
    // inverse, or the temperature in FlowArtifactProvenance, replaces both copies.
    private static WaterRecord WaterOf(FlowArtifactProvenance at)
    {
        double salinity = at.WaterRhoKgPerM3 < 1010.0 ? 0.0 : OperatingPoints.SaltSalinityGPerKg, cold = 0, warm = 50;
        for (int i = 0; i < 40; i++)
        {
            double middle = (cold + warm) / 2;
            if (WaterTable.At(middle, salinity).Pv < at.WaterPvPa) cold = middle; else warm = middle;
        }
        return WaterTable.At(cold, salinity) with { Rho = at.WaterRhoKgPerM3 };
    }
}

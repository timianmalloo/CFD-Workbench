using System.Globalization;
using CfdWorkbench.Core.Results;

namespace CfdWorkbench.Analysis.Results;

/// <summary>One scalar sample placed on the wing surface from <c>Placement.Surface</c> (ADR-0010).</summary>
public sealed record SurfaceScalarNode(
    double Eta,
    double X,
    double Y,
    double Z,
    double? Value);

/// <summary>Surface Cp/Cf scalar projection over <c>Placement.Surface</c> with 9-field provenance and linked table twin.</summary>
public sealed record SurfaceFieldProjection(
    string RunId,
    string Variable,
    string Unit,
    string SurfaceHash,
    double? MinValue,
    double? MaxValue,
    IReadOnlyList<SurfaceScalarNode> Nodes,
    ProvenanceStrip Provenance,
    TableTwin TableTwin)
{
    /// <summary>Why the points of the wing have no value.</summary>
    public string? NoValuesReason { get; init; }
}

/// <summary>
/// One unified Area 6 result sample (local VLM/Sweep or Area 5 CFD). Tiers stay strictly separate and are NEVER averaged.
/// </summary>
public sealed record UnifiedResultSample(
    string SampleId,
    string RunId,
    string Tier,
    string SourceKind,
    string MethodTierAndVersion,
    double AlphaDeg,
    double SpeedMs,
    double? Cl,
    double? Cd,
    double? Cm,
    string? MeshHash,
    string SurfaceHash,
    bool Admitted,
    string StatusLabel,
    string EvidenceLabel,
    FieldEvidenceManifest Manifest,
    ProvenanceStrip Provenance,
    TableTwin TableTwin,
    SampleFieldData? SurfaceCpData,
    SampleFieldData? SurfaceCfData)
{
    /// <summary>Why <see cref="Cd"/> is empty though the run completed: a strip has no section drag. The induced part alone is never shown as a drag.</summary>
    public string? DragNotAssessed { get; init; }

    /// <summary>What the run's figures are to be read with (<see cref="CfdWorkbench.Core.CfdRun.MeshCardCopy.Clause"/>); empty where there is nothing to say. The evidence label holds it too.</summary>
    public string Qualification { get; init; } = "";

    /// <summary>The depth of the run's reference point; null when the run states none.</summary>
    public double? HRefMeters { get; init; }

    /// <summary>Keep solver identity separate from the translated method label when building curves.</summary>
    public bool IsSu2 { get; init; }
}

/// <summary>One sweep small-multiple summary tile for Area 6 ResultsWorkspaceView.</summary>
public sealed record SmallMultipleTile(
    string RunId,
    string Tier,
    double AlphaDeg,
    double SpeedMs,
    string Label,
    bool Admitted,
    string? FailureReason,
    double? Cl,
    double? Cd,
    ProvenanceStrip Provenance);

/// <summary>Complete Area 6 Results workspace projection consumed by Wave 10D ResultsWorkspaceView and CLI.</summary>
public sealed record ResultsWorkspaceModel(
    string CurrentAcceptedId,
    string CurrentSurfaceHash,
    IReadOnlyList<UnifiedResultSample> Samples,
    IReadOnlyList<SmallMultipleTile> SmallMultiples,
    CandidateLadderView CandidateLadder,
    ParaViewAvailability ParaView,
    string NoCrossTierAveragingNote);

/// <summary>
/// Read-only projection helpers for Area 6 ResultsWorkspaceView and CLI (docs/design/results-and-candidates.md §1–§5).
/// Enforces no cross-tier averaging, 9-field ProvenanceStrip completeness, and exact linked TableTwin parity.
/// </summary>
public static class ResultsProjection
{
    public const string LayerNotDrawnNote = "Not drawn here: the run records no position for the separation line or the vortex cores"; // COPY-2388
    public const string RangeOnlyNote = "Range only: the position of each value on the wing is not known, so the wing has no colours"; // COPY-2381

    public static IReadOnlyList<SmallMultipleTile> BuildSmallMultiples(
        IReadOnlyList<UnifiedResultSample> samples,
        UnitPreferences? unitPreferences = null)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var prefs = unitPreferences ?? UnitPreferences.ScientificLegacy(Units.Metric);
        string speedUnit = Labels.SpeedUnit(prefs);
        var tiles = new List<SmallMultipleTile>(samples.Count);

        foreach (var sample in samples.OrderBy(s => s.Tier, StringComparer.Ordinal).ThenBy(s => s.SpeedMs).ThenBy(s => s.AlphaDeg))
        {
            double shownSpeed = Labels.Speed(sample.SpeedMs, prefs);
            string label = string.Create(
                CultureInfo.InvariantCulture,
                $"{sample.Tier} · α {sample.AlphaDeg:0.#}° · V {shownSpeed:0.##} {speedUnit}");
            tiles.Add(new SmallMultipleTile(
                RunId: sample.RunId,
                Tier: sample.Tier,
                AlphaDeg: sample.AlphaDeg,
                SpeedMs: sample.SpeedMs,
                Label: label,
                Admitted: sample.Admitted,
                FailureReason: sample.Admitted ? null : sample.StatusLabel,
                Cl: sample.Admitted ? sample.Cl : null,
                Cd: sample.Admitted ? sample.Cd : null,
                Provenance: sample.Provenance));
        }

        return tiles;
    }

    public static string FormatDepthBasis(double? hRefMeters, string? datum, UnitPreferences? unitPreferences = null)
    {
        if (hRefMeters is not { } h || !double.IsFinite(h))
            return "depth not set · free surface not modelled";
        var prefs = unitPreferences ?? UnitPreferences.ScientificLegacy(Units.Metric);
        string cleanDatum = string.IsNullOrWhiteSpace(datum) ? "root LE" : datum.Trim();
        return string.Create(
            CultureInfo.InvariantCulture,
            $"h_ref = {Labels.Depth(h, prefs):0.00} {Labels.DepthUnit(prefs)} ({cleanDatum})");
    }

    public static string FormatRunSampleLabel(string runId, double alphaDeg, double speedMs, UnitPreferences? unitPreferences = null)
    {
        var prefs = unitPreferences ?? UnitPreferences.ScientificLegacy(Units.Metric);
        string shortId = runId.Length >= 12 ? runId[..12] : runId;
        double shownSpeed = Labels.Speed(speedMs, prefs);
        string speedUnit = Labels.SpeedUnit(prefs);
        return string.Create(CultureInfo.InvariantCulture, $"run {shortId} · α {alphaDeg:0.0}° · V {shownSpeed:0.00} {speedUnit}");
    }
}

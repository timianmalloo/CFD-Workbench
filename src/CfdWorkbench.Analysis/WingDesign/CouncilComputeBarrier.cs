using System.Globalization;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>
/// The local measurement behind every council barrier. The production measurer is <see cref="MultiFidelityGoalSeeker"/>;
/// the seam exists so a harness can pin measured values while every other step (compile, DATA-E, receipts, vetoes)
/// stays the product code. A model never calls it.
/// </summary>
public interface ICouncilMeasurer
{
    WingGoalSeekReport Measure(WingGoalSeekRequest request, CancellationToken cancellation);
}

/// <summary>The production measurer: Tier-1 station screens, Tier-2 polars and proxies and the guard (<c>FR-150</c>).</summary>
public sealed class GoalSeekCouncilMeasurer(MultiFidelityGoalSeeker? seeker = null) : ICouncilMeasurer
{
    private readonly MultiFidelityGoalSeeker seeker = seeker ?? new MultiFidelityGoalSeeker();

    public WingGoalSeekReport Measure(WingGoalSeekRequest request, CancellationToken cancellation) =>
        seeker.Run(request, cancellation);
}

/// <summary>
/// One measured row (<c>Candidate Compute Receipt</c>, spec §A5). <paramref name="Crossed"/> is null when the row has no
/// threshold or its value was not measured; missing evidence never proves either side. <paramref name="Station"/> is the
/// governing station of a per-speed cavitation row; it is not part of the point, so a repair whose governing station moves
/// is still compared at the same speed. <paramref name="Reason"/> says why a per-speed row has no value,
/// or what a screen row is.
/// </summary>
public sealed record CouncilComputeReceipt(string ReceiptId, string CandidateId, int Generation, string Dimension,
    string Metric, string Point, double? Value, string Unit, double? Threshold, string Comparator, bool? Crossed,
    string? Station = null, string? Reason = null);

/// <summary>The orchestrator's own check of one finding (<c>Veto Evidence</c>, spec §A5 and §A7.1).</summary>
public sealed record CouncilVetoEvidence(string FindingId, BlindCandidateId CandidateId, string Dimension,
    CouncilSeverity ClaimedSeverity, CouncilSeverity EffectiveSeverity, string Status, string? ReceiptId,
    bool? ReceiptSupportsVeto, string Reason)
{
    public bool Standing => EffectiveSeverity == CouncilSeverity.HardVeto;
}

/// <summary>
/// Deterministic Verifier (LOA-T0) for the council barriers: receipts from measured rows, the §A7.1 veto thresholds,
/// the typed repair union and FR-150 guarded dominance. No model output is trusted here.
/// </summary>
public static class CouncilComputeBarrier
{
    public const double DominanceTolerance = 1e-12;
    private const string FlownMetric = "cavitation-margin";
    private const string EnvelopeMetric = "cavitation-envelope-0to6deg";
    private const string EnvelopeReason = "a screen with no limit, section angles 0 to 6 degrees at top speed, not a flown state, " +
        "at the brief depth, twist and induced angle not applied";
    public const string StatusSupported = "Supported";
    public const string StatusUncited = "Uncited";
    public const string StatusNoThreshold = "NoThreshold";
    public const string StatusUnverified = "UnverifiedClaim";
    public const string StatusCited = "Cited";

    /// <summary>The ASCII form of a blind id, used in receipt ids, fence ids and slugs.</summary>
    public static string Ascii(BlindCandidateId id) => id switch
    {
        BlindCandidateId.Alpha => "alpha", BlindCandidateId.Beta => "beta", BlindCandidateId.Gamma => "gamma",
        BlindCandidateId.Delta => "delta",
        BlindCandidateId.AlphaRepair => "alpha-r1", BlindCandidateId.BetaRepair => "beta-r1",
        BlindCandidateId.GammaRepair => "gamma-r1", BlindCandidateId.DeltaRepair => "delta-r1",
        _ => throw new ContractError("WING-COUNCIL-REVIEW-INVALID")
    };

    /// <summary>The wire form a model sees (α, β, γ, δ, β-r1).</summary>
    public static string Display(BlindCandidateId id) => id switch
    {
        BlindCandidateId.Alpha => "α", BlindCandidateId.Beta => "β", BlindCandidateId.Gamma => "γ",
        BlindCandidateId.Delta => "δ",
        BlindCandidateId.AlphaRepair => "α-r1", BlindCandidateId.BetaRepair => "β-r1",
        BlindCandidateId.GammaRepair => "γ-r1", BlindCandidateId.DeltaRepair => "δ-r1",
        _ => throw new ContractError("WING-COUNCIL-REVIEW-INVALID")
    };

    public static BlindCandidateId RepairOf(BlindCandidateId id) => id switch
    {
        BlindCandidateId.Alpha => BlindCandidateId.AlphaRepair, BlindCandidateId.Beta => BlindCandidateId.BetaRepair,
        BlindCandidateId.Gamma => BlindCandidateId.GammaRepair, BlindCandidateId.Delta => BlindCandidateId.DeltaRepair,
        _ => throw new ContractError("WING-COUNCIL-REPAIR-ITERATED")
    };

    /// <summary>Seeded shuffle of stable input order: the same seed, generation and count give the same ids (MRC-09).</summary>
    public static IReadOnlyList<BlindCandidateId> BlindIds(int count, int seed, int generation)
    {
        if (count is < 0 or > 4) throw new ContractError("WING-COUNCIL-ROSTER-INVALID");
        var order = Enumerable.Range(0, count).ToArray();
        var rng = new Random(unchecked(seed * 31 + generation));
        for (int k = count - 1; k > 0; k--)
        {
            int swap = rng.Next(k + 1);
            (order[k], order[swap]) = (order[swap], order[k]);
        }
        // order[i] is the shuffled position of input i, so input i is named by the i-th id after the shuffle.
        BlindCandidateId[] ids = [BlindCandidateId.Alpha, BlindCandidateId.Beta, BlindCandidateId.Gamma, BlindCandidateId.Delta];
        return order.Select(position => ids[position]).ToArray();
    }

    /// <summary>
    /// Every measured row of one candidate revision. A refused evaluation (zero drag) yields only its refusal row, never
    /// plausible zeros (IO: degrade to "not recorded").
    /// </summary>
    public static IReadOnlyList<CouncilComputeReceipt> Receipts(BlindCandidateId blind, int generation,
        WingGoalSeekCandidateResult measured, WingStrategyCandidateRecord record, WingDesignBrief brief)
    {
        string prefix = $"{Ascii(blind)}.g{generation.ToString(CultureInfo.InvariantCulture)}";
        string display = Display(blind);
        var rows = new List<CouncilComputeReceipt>();
        void Add(string dimension, string metric, string point, double? value, string unit, double? threshold,
            string comparator, string? station = null, string? reason = null)
        {
            double? v = value is { } x && double.IsFinite(x) ? x : null;
            bool? crossed = comparator switch
            {
                "<" when v is { } a && threshold is { } t => a < t,
                ">" when v is { } a && threshold is { } t => a > t,
                "outside" when v is { } a => a < WingBriefCompiler.AdmittedReMin || a > WingBriefCompiler.AdmittedReMax,
                _ => null
            };
            rows.Add(new($"{prefix}.{metric}.{point}", display, generation, dimension, metric, point, v, unit, threshold,
                comparator, crossed, station, reason));
        }

        var te = record.ManufacturingCheck;
        rows.Add(new($"{prefix}.te-floor.trailing-edge", display, generation, "manufacturing", "te-floor", "trailing-edge",
            double.IsFinite(te.MinTeThicknessMm) ? te.MinTeThicknessMm : null, "mm", te.RequiredTeFloorMm, "none",
            null, Reason: "declared, not measured"));

        bool hasMetrics = double.IsFinite(measured.WeightedDragN) && measured.WeightedDragN > 0;
        if (!hasMetrics)
        {
            bool reFloor = measured.RefusalCode == Optimization.OptimizationEngine.SectionDragMissingCode;
            rows.Add(new($"{prefix}.feasibility.multipoint", display, generation, reFloor ? "tip-re-lsb" : "feasibility",
                "feasibility", "multipoint", null, measured.RefusalCode ?? "refused", null, "refused", reFloor ? true : null));
            return rows;
        }

        Add("drag", "weighted-drag", "multipoint", measured.WeightedDragN, "N", null, "none");
        Add("drag", "weighted-drag-ncrit2", "multipoint", measured.WeightedDragNcrit2N, "N", null, "none");
        Add("drag", "weighted-drag-ncrit4", "multipoint", measured.WeightedDragNcrit4N, "N", null, "none");
        Add("drag", "effective-drag", "multipoint", measured.EffectiveDragWithTrimN, "N", null, "none");
        // One limit row for each speed the wing flies: sigma less suction at the trimmed effective angle and local depth.
        foreach (var target in brief.OperatingTargets)
        {
            var flown = measured.SpeedCavitation?.FirstOrDefault(s => s.SpeedKn == target.SpeedKn);
            Add("cavitation", FlownMetric, SpeedPoint(target.SpeedKn), flown?.Margin, "1", 0.0, "<", flown?.Station,
                flown?.Margin is null ? flown?.Reason ?? "not recorded" : null);
        }
        // The lowest critical speed orders the wings. It has no limit: a flown crossing is already a per-speed row.
        Add("cavitation", "critical-speed", "multipoint", measured.CriticalCavitationSpeedKn, "kn", null, "none");
        var guard = measured.GuardVerdict;
        // Screens, not flown states: the suction peak over section angles 0 to 6 degrees against sigma at top speed.
        Add("cavitation", EnvelopeMetric, "vmax", guard.MinSigmaAtVMax - guard.MaxSuctionNegCp, "1", null, "none", reason: EnvelopeReason);
        double sigma = brief.OperatingTargets[^1].CavitationNumberSigma;
        foreach (var screen in measured.Tier1Screens)
        {
            string station = StationToken(screen.StationLabel);
            Add("cavitation", EnvelopeMetric, station + "@vmax",
                double.IsFinite(sigma) ? sigma - screen.MaxSuctionNegCp : null, "1", null, "none", reason: EnvelopeReason);
            Add("tip-re-lsb", "local-re", station + "@cruise", screen.LocalReynolds, "1", null, "outside");
            Add("tip-re-lsb", "analysis-confidence", station + "@cruise", screen.MinAnalysisConfidence, "1",
                ExploitationGuard.ConfidenceFailThreshold, "<");
        }
        Add("exploitation", "analysis-confidence", "multipoint", guard.MinAnalysisConfidence, "1",
            ExploitationGuard.ConfidenceFailThreshold, "<");
        Add("exploitation", "ncrit-spread", "multipoint", guard.NcritSpreadPct, "%", ExploitationGuard.MaxNcritSpreadPct, ">");
        Add("exploitation", "guard", "multipoint", guard.Passed ? 1 : 0, "pass", 1, "<");
        Add("tip-lift", "outer-panel-cl", "vmax", measured.Proxies.OuterPanelClAtVMax, "1", 0.0, "<");
        Add("roll-yaw", "roll-damping-clp", "cruise", measured.Proxies.RollDampingClp, "1", null, "none");
        Add("roll-yaw", "roll-sideslip-clbeta", "cruise", measured.Proxies.RollSideslipClBeta, "1", null, "none");
        Add("roll-yaw", "tip-submergence-25deg", "cruise", measured.Proxies.TipSubmergence25DegOverChord, "1", null, "none");
        // D-W2: the council never unfreezes thickness, so no stiffness limit is active and root bending has no threshold.
        if (measured.MaxDeflectionPercentSpan is { } deflection)
            Add("root-bending", "tip-deflection", "1g", deflection, "%", null, "none");
        return rows;
    }

    /// <summary>The point of a per-speed row. A receipt id is split on dots, so 9.5 kn is written 9p5kn.</summary>
    internal static string SpeedPoint(double speedKn) =>
        speedKn.ToString("0.######", CultureInfo.InvariantCulture).Replace('.', 'p') + "kn";

    private static string StationToken(string label)
    {
        string token = new((label ?? "").ToLowerInvariant().Replace("%", "pct", StringComparison.Ordinal)
            .Where(c => char.IsAsciiLetterOrDigit(c) || c == '-').ToArray());
        return token.Length > 0 ? token : "station";
    }

    /// <summary>
    /// The one rule for a crossed receipt that rules a wing out (§A7.1): it crossed, a deterministic comparator says so, and
    /// its dimension has a sourced limit. roll-yaw proxies have no pass/fail threshold; stall margin has no sourced c_l,max
    /// table (OPT-STALL-UNSOURCED); root bending has no active stiffness limit in a council run (D-W2).
    /// </summary>
    public static bool Blocks(string dimension, string comparator, bool? crossed) => crossed == true && HasThreshold(dimension, comparator);

    /// <summary>
    /// A flown speed with no cavitation value. It is not a crossing, but the wing is not shown to be clear at that speed, so
    /// it rules the wing out too (Ruling 397 D1).
    /// </summary>
    public static bool LacksCavitationValue(string metric, double? value) => metric == FlownMetric && value is null;

    private static bool HasThreshold(string dimension, string comparator) =>
        dimension is not ("roll-yaw" or "stall-margin" or "root-bending") && comparator is not "none";

    /// <summary>
    /// §A7.1 applied exactly. An unresolved citation is uncited Advisory; a HardVeto with no deterministic threshold is
    /// Major; a cited HardVeto stands only when its receipt shows the threshold crossed.
    /// </summary>
    public static CouncilVetoEvidence Verify(CouncilAdversaryFinding finding, IReadOnlyList<CouncilComputeReceipt> targetReceipts)
    {
        ArgumentNullException.ThrowIfNull(finding);
        string display = Display(finding.CandidateId);
        var receipt = targetReceipts.FirstOrDefault(r => r.ReceiptId == finding.ComputeReceiptCitation &&
            r.CandidateId == display);
        if (receipt == null || receipt.Dimension != finding.Dimension)
            return new(finding.FindingId, finding.CandidateId, finding.Dimension, finding.Severity, CouncilSeverity.Advisory,
                StatusUncited, null, null, "The cited receipt does not resolve to this candidate and dimension.");
        if (finding.Severity != CouncilSeverity.HardVeto)
            return new(finding.FindingId, finding.CandidateId, finding.Dimension, finding.Severity, finding.Severity,
                StatusCited, receipt.ReceiptId, receipt.Crossed, "Cited finding below HardVeto; it cannot block a pick.");
        if (!HasThreshold(finding.Dimension, receipt.Comparator))
            return new(finding.FindingId, finding.CandidateId, finding.Dimension, finding.Severity, CouncilSeverity.Major,
                StatusNoThreshold, receipt.ReceiptId, null, "The cited row has no deterministic threshold (§A7.1).");
        if (Blocks(finding.Dimension, receipt.Comparator, receipt.Crossed))
            return new(finding.FindingId, finding.CandidateId, finding.Dimension, finding.Severity, CouncilSeverity.HardVeto,
                StatusSupported, receipt.ReceiptId, true, "The cited receipt crosses its threshold.");
        return new(finding.FindingId, finding.CandidateId, finding.Dimension, finding.Severity, CouncilSeverity.Major,
            StatusUnverified, receipt.ReceiptId, receipt.Crossed == false ? false : null,
            "The cited receipt does not show the threshold crossed.");
    }

    /// <summary>FR-150 pairwise dominance on (effective drag ↓, critical speed ↑) within 1e-12.</summary>
    public static bool Dominates(WingGoalSeekCandidateResult a, WingGoalSeekCandidateResult b)
    {
        double vcA = a.CriticalCavitationSpeedKn ?? 0.0, vcB = b.CriticalCavitationSpeedKn ?? 0.0;
        bool noWorse = a.EffectiveDragWithTrimN <= b.EffectiveDragWithTrimN + DominanceTolerance && vcA >= vcB - DominanceTolerance;
        bool better = a.EffectiveDragWithTrimN < b.EffectiveDragWithTrimN - DominanceTolerance || vcA > vcB + DominanceTolerance;
        return noWorse && better;
    }

    /// <summary>
    /// The lean-path leader: at least two comparable rows, every row complete and feasible, and one row that dominates
    /// every peer and passes the guard with no warning. Ties and missing evidence return null.
    /// </summary>
    public static int? LeanLeader(IReadOnlyList<WingGoalSeekCandidateResult> rows)
    {
        if (rows.Count < 2 || rows.Any(r => !r.Feasible || r.CriticalCavitationSpeedKn is null ||
            !(r.EffectiveDragWithTrimN > 0) || !double.IsFinite(r.EffectiveDragWithTrimN)))
            return null;
        for (int i = 0; i < rows.Count; i++)
        {
            if (!rows[i].GuardVerdict.Passed || rows[i].GuardVerdict.Warnings.Count != 0) continue;
            bool all = true;
            for (int j = 0; j < rows.Count && all; j++)
                if (j != i && !Dominates(rows[i], rows[j])) all = false;
            if (all) return i;
        }
        return null;
    }

    /// <summary>Pareto order with the architecture's tie-break: drag ascending, critical speed descending, surface hash, slug.</summary>
    public static IReadOnlyList<int> ParetoOrder(IReadOnlyList<(WingGoalSeekCandidateResult Row, string Slug)> items)
    {
        var nonDominated = Enumerable.Range(0, items.Count)
            .Where(i => !Enumerable.Range(0, items.Count).Any(j => j != i && Dominates(items[j].Row, items[i].Row)))
            .ToHashSet();
        IOrderedEnumerable<int> Sort(IEnumerable<int> ids) => ids
            .OrderBy(i => items[i].Row.EffectiveDragWithTrimN)
            .ThenByDescending(i => items[i].Row.CriticalCavitationSpeedKn ?? 0.0)
            .ThenBy(i => items[i].Row.SurfaceHash, StringComparer.Ordinal)
            .ThenBy(i => items[i].Slug, StringComparer.Ordinal);
        return [.. Sort(nonDominated), .. Sort(Enumerable.Range(0, items.Count).Where(i => !nonDominated.Contains(i)))];
    }

    /// <summary>
    /// Apply one typed repair (<c>ChannelDelta</c> / <c>AssignProfile</c> / <c>SetArchAngle</c> / <c>SetWashout</c>) through
    /// the single geometry authority. Throws <see cref="ContractError"/> when the edit cannot be compiled or certified.
    /// </summary>
    internal static WingStrategyCandidateRecord ApplyRepair(OfflineWingStrategist compiler, WingDesignBrief brief,
        WingStrategyProposal parameters, WingStrategyCandidateRecord parent, CouncilRepairAction repair, int stationCount,
        CancellationToken cancellation)
    {
        WingStrategyCandidateRecord Recompile(WingStrategyProposal p) => Compile(compiler, brief, p, stationCount, cancellation);
        switch (repair.Op)
        {
            case CouncilRepairKind.SetArchAngle:
                return Recompile(parameters with { ArchAngleDeg = repair.Value ?? throw new ContractError("WING-COUNCIL-REPAIR-INVALID") });
            case CouncilRepairKind.SetWashout:
                return Recompile(parameters with { WashoutDeg = repair.Value ?? throw new ContractError("WING-COUNCIL-REPAIR-INVALID") });
            case CouncilRepairKind.AssignProfile:
            {
                string id = repair.ProfileId ?? throw new ContractError("WING-COUNCIL-REPAIR-INVALID");
                double eta = repair.Eta ?? throw new ContractError("WING-COUNCIL-REPAIR-INVALID");
                return Recompile(eta <= 0.275 ? parameters with { RootProfileId = id }
                    : eta <= 0.775 ? parameters with { MidProfileId = id } : parameters with { TipProfileId = id });
            }
            case CouncilRepairKind.ChannelDelta:
            {
                var patched = PatchChannel(parent, repair);
                // Stated heights are a stated limit: no repair may move the wing off them (FR-369).
                if (repair.Channel is "elevation" or "dihedral" && WingHeightCheck.Misses(brief.RawUserPrompt, WingReportModels.DecodeChunks(patched.FoilDslBase64Chunks)) is { Count: > 0 } missed)
                    throw new ContractError(WingHeightRequest.RefusalCode, $"The repair moves a height that the person stated: {string.Join("; ", missed)}"); // COPY-3067
                return patched;
            }
            default:
                throw new ContractError("WING-COUNCIL-REPAIR-INVALID");
        }
    }

    internal static WingStrategyCandidateRecord Compile(OfflineWingStrategist compiler, WingDesignBrief brief,
        WingStrategyProposal p, int stationCount, CancellationToken cancellation)
    {
        if (!Enum.TryParse<PlanformOutline>(p.PlanformOutline, ignoreCase: false, out var outline) ||
            !Enum.TryParse<ArchFamily>(p.ArchFamily, ignoreCase: false, out var arch))
            throw new ContractError("WING-STRATEGY-INVALID", "Unknown planform or arch family.");
        return compiler.CompileArchetype(brief, p.ArchetypeTitle, p.Summary, "T3", p.RootProfileId, p.MidProfileId,
            p.TipProfileId, 0.0, 0.0, 0.0, outline, arch, p.ArchAngleDeg, p.SweepQuarterChordDeg, p.WashoutDeg, 1.0,
            stationCount, p.CitedRuleIds, cancellation);
    }

    private static WingStrategyCandidateRecord PatchChannel(WingStrategyCandidateRecord parent, CouncilRepairAction repair)
    {
        double delta = repair.Value ?? throw new ContractError("WING-COUNCIL-REPAIR-INVALID");
        double eta = repair.Eta ?? throw new ContractError("WING-COUNCIL-REPAIR-INVALID");
        // assume: the contract's "elevation" channel is the FoilDSL "dihedral" master curve (Channels.Names has no
        // "elevation"). Confirm against the guided-edit vocabulary; if false the repair fails closed and the veto stands.
        string channel = repair.Channel == "elevation" ? "dihedral" : repair.Channel ?? "";
        byte[] bytes = WingReportModels.DecodeChunks(parent.FoilDslBase64Chunks);
        var editable = FoilSource.MasterCurveControls(bytes)
            .Where(c => c.Channel == channel && !c.IsLocked && c.Index >= 2) // keep the root_mirror pair, as the goal seeker does
            .ToDictionary(c => c.VertexId, StringComparer.Ordinal);
        var target = Channels.View(bytes, channel, "Accepted", 0).Points
            .Where(p => editable.ContainsKey(p.Id))
            .OrderBy(p => Math.Abs(p.Eta - eta)).ThenBy(p => p.Index)
            .FirstOrDefault() ?? throw new ContractError("WING-COUNCIL-REPAIR-INVALID", "No editable control near the station.");
        byte[] patched = FoilSource.PatchControlValues(bytes, [(channel, target.Id, editable[target.Id].Value + delta)]);
        var parsed = FoilSource.Parse(patched);
        if (!parsed.IsParsed || parsed.SurfaceHash is null)
            throw new ContractError(parsed.Diagnostics.FirstOrDefault()?.Code ?? "DSL-INVALID");
        var assessment = Geometry.Assess(parsed);
        if (assessment.Status != GeometryStatus.Certified)
            throw new ContractError(assessment.Code ?? "DSL-NOT-ASSESSED", assessment.Reason ?? "Geometry is not certified.");
        return parent with
        {
            SourceBlake3 = Identity.Blake3(patched),
            SurfaceHash = parsed.SurfaceHash,
            FoilDslBase64Chunks = WingReportModels.ChunkBytes(patched)
        };
    }
}

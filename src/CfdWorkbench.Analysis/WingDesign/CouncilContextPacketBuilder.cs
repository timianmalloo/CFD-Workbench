using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>The fixed, versioned prompt frame of each council stage (spec §A5 <c>Stage Template</c>).</summary>
public static class CouncilStageTemplates
{
    public const string Open = "open";
    public const string Collaborate = "collaborate";
    public const string Disconfirm = "disconfirm";
    public const string Converge = "converge";
    public static readonly IReadOnlyList<string> Stages = [Open, Collaborate, Disconfirm, Converge];

    public static IReadOnlyDictionary<string, string> Versions { get; } = new SortedDictionary<string, string>(StringComparer.Ordinal)
    {
        [Open] = "council-open/2",
        [Collaborate] = "council-collaborate/1",
        [Disconfirm] = "council-disconfirm/1",
        [Converge] = "council-converge/1"
    };

    public static string SystemPrompt(string stage) => stage switch
    {
        Open => $"CFD-Workbench council stage OPEN, template {Versions[Open]}. Propose one multi-section hydrofoil wing " +
            "hypothesis as wing-strategy JSON. Echo packetBlake3 exactly. Give a thesis, assumptions and a failureEdge. " +
            "Select only admitted active Gen catalog profile ids. Multiply numeric section cells by sectionScale. " +
            "Honor brief targets first. Use wingfoilBenchmarks.sizingPrior " +
            "for compact HM/UHM sizing and wingfoilBenchmarks.outlineInventory for planform and arch choices with restrained " +
            "washout (-0.3 to -0.8 deg). Rows: [id, outline, arch, arMin, arMax, areaCm2At90Kg, taper, sweepDeg, washoutDeg, [root, mid, tip]].",
        Collaborate => $"CFD-Workbench council stage COLLABORATE, template {Versions[Collaborate]}. Combine traits from the " +
            "blind Round-1 ledger into one hybrid wing-strategy. Echo packetBlake3 exactly. Cite every inherited trait with " +
            "its blind candidateId and a ledgerMetricCited receipt id from that candidate. Omit thesis, assumptions and failureEdge.",
        Disconfirm => $"CFD-Workbench council stage DISCONFIRM, template {Versions[Disconfirm]}. Challenge only the listed " +
            "target candidates. Return wing-council-review with stage disconfirm and findings. Cite computeReceiptCitation " +
            "by an exact receipt id of the targeted candidate. Use HardVeto only where that receipt crosses its threshold.",
        Converge => $"CFD-Workbench council stage CONVERGE, template {Versions[Converge]}. Return wing-council-review with " +
            "stage converge, one adjudication per finding and a proposedOrder over the listed candidates. Local code checks " +
            "every ruling against the Veto Evidence.",
        _ => throw new ContractError("WING-COUNCIL-STAGE")
    };
}

/// <summary>
/// Builds the one redacted canonical <see cref="CouncilContextPacket"/> of a run (ADR-0020, architecture §2 Packet):
/// fixed property order (JCS), stable row order, invariant finite numbers, UTF-8 without BOM. It carries brief
/// identity and targets, admitted Gen section envelopes, rulebook ids, the T1 baseline rows and the stage template
/// versions. It never carries rider identity, paths, hosts, secrets or provider identity.
/// </summary>
public sealed class CouncilContextPacketBuilder(CatalogEnvelopeEvaluator envelopes)
{
    public const string PacketFormat = "cfdw-council-packet/2";
    private const double SectionScale = 0.0001;

    private readonly CatalogEnvelopeEvaluator envelopes = envelopes ?? throw new ArgumentNullException(nameof(envelopes));

    private static readonly Regex ProviderRedactionRegex = new(
        @"(?i)\b(?:anthropic|claude|openai|chatgpt|gpt|google|gemini|xai|grok|fable|opus|sonnet|haiku)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex SecretRedactionRegex = new(
        @"(?i)(?:bearer\s+[A-Za-z0-9._\-]{12,}|sk-ant-[A-Za-z0-9_\-]{12,}|sk-[A-Za-z0-9_\-]{16,}|AIza[0-9A-Za-z_\-]{20,}|xai-[A-Za-z0-9_\-]{16,})",
        RegexOptions.CultureInvariant);

    // The outcomes that Studio records for a step. Any other word stays here, also one that looks like an outcome.
    private static readonly HashSet<string> OutcomeWords = new(["completed", "infeasible", "refused", "cancelled", "applied", "started",
        "promoted", "converged", "all-vetoed", "fallback-t1", "fallback-t2", "stopped-oversize", "stopped-stale", "stopped-refusal",
        "consent-mismatch", "source-failed", "source-partial", "source-complete"], StringComparer.Ordinal);

    private static readonly Regex DefaultWindowsHostRegex = new(
        @"(?i)\b(?:(?:DESKTOP|LAPTOP)-[A-Z0-9]{7}|WIN-[A-Z0-9]{11})\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex FenceTagRegex = new(
        @"(?i)<<<END_CFDW_QUOTED_DATA>>>|<<<END_CFDW_QUOTED_DATA|<<<CFDW_QUOTED_DATA",
        RegexOptions.CultureInvariant);

    private static readonly Regex NonLineControlByteRegex = new(
        @"[\x00-\x08\x0B\x0C\x0E-\x1F]",
        RegexOptions.CultureInvariant);

    /// <summary>
    /// Preserves the designer's verbatim raw prompt text (multi-line layout, riding goals, foil brand inspirations,
    /// section preferences such as Eppler, outline/taper/inflection specs, tip rounding, and arch/moustache dihedral)
    /// while leaving out quotations (<see cref="WingRequestReader.ForCouncil"/>) and scrubbing only actual secrets, local OS filesystem paths/hostnames, blind council model tokens, and fence breakouts.
    /// </summary>
    public static string SanitizeUserPrompt(string? rawUserPrompt, RedactionContext? context = null)
    {
        if (string.IsNullOrWhiteSpace(rawUserPrompt))
            return "";

        // The pass of the wire comes first and last: a key or a name is taken whole before a model word inside it is, and the
        // text that the person reads is the text that each request carries.
        string Wire(string text) => PromptRedactor.RedactCouncilPayload("", text, [], context ?? RedactionContext.Empty).UserPrompt;
        string s = SecretRedactionRegex.Replace(Wire(WingRequestReader.ForCouncil(rawUserPrompt)), "[REDACTED_SECRET]");
        s = DefaultWindowsHostRegex.Replace(s, "[REDACTED_HOST]");
        s = ProviderRedactionRegex.Replace(s, "[MODEL]");
        s = FenceTagRegex.Replace(s, "[NEUTRALIZED_DELIMITER]");
        s = NonLineControlByteRegex.Replace(s, " ");
        return Wire(s);
    }

    public CouncilContextPacket Build(WingDesignBrief brief, WingStrategyReport baseline,
        WingGoalSeekReport baselineMeasurement, int seed, CouncilMode mode, IReadOnlyDictionary<string, string> templateVersions,
        CancellationToken cancellation, StudioCouncilPriorContext? priorSession = null, RedactionContext? redaction = null)
    {
        ArgumentNullException.ThrowIfNull(brief);
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(baselineMeasurement);
        // Fixed-point section ratios leave room for the full three-seat ledger and veto evidence at convergence.
        // Only the prompt projection is rounded. The solver and receipts use the original envelopes.
        static object? Cell(double value) => Num(Math.Round(value / SectionScale));
        var sections = envelopes.EvaluateAll(cancellation)
            .Where(e => e.Computable)
            .Select(e => (object?)new List<object?>
            {
                e.ProfileId, Cell(e.ThicknessRatio), Cell(e.XMaxThickness), Cell(e.MaxCamber), Cell(e.Cm0AtRe5e5Alpha0Ncrit4),
                Cell(e.ClAtRe2e5Alpha2Ncrit4), Cell(e.NcritSpreadAtRe2e5Alpha2), Cell(e.MinAnalysisConfidenceAtRe2e5Alpha2)
            })
            .ToList();
        var measuredBySlug = baselineMeasurement.Candidates.ToDictionary(c => c.CandidateSlug, StringComparer.Ordinal);
        var baselineRows = baseline.Candidates.Select(c =>
        {
            measuredBySlug.TryGetValue(c.CandidateSlug, out var m);
            bool hasMetrics = m is { WeightedDragN: > 0 };
            return (object?)Map(("slug", c.CandidateSlug),
                ("profiles", c.Stations.Select(s => (object?)s.ProfileId).ToList()),
                ("planformOutline", c.PlanformOutline.ToString()), ("archFamily", c.ArchFamily.ToString()),
                ("sourceBlake3", c.SourceBlake3), ("feasible", m?.Feasible ?? false),
                ("effectiveDragN", hasMetrics ? Sig(m!.EffectiveDragWithTrimN) : null),
                ("criticalSpeedKn", hasMetrics ? Sig(m!.CriticalCavitationSpeedKn) : null),
                ("refusalCode", m?.RefusalCode));
        }).ToList();

        var prior = WingfoilOutlineCatalog.ComputeBenchmarkSizingPrior(brief.Discipline,
            Math.Max(45.0, brief.LoadN / 9.80665 - 8.0), 8.0, brief.OperatingTargets[0].SpeedKn, brief.AspectRatio, water: brief.Water);
        var outlines = WingfoilOutlineCatalog.All.Select(p => (object?)new List<object?>
        {
            p.Id, p.Outline.ToString(), p.Arch.ToString(), p.AspectRatioMin, p.AspectRatioMax,
            p.ReferenceAreaCm2At90Kg, p.TaperRatio, p.SweepQuarterChordDeg, p.WashoutDeg,
            new List<object?> { p.RootProfileId, p.MidProfileId, p.TipProfileId }
        }).ToList();
        var briefFields = new List<(string Key, object? Value)>
        {
            ("briefBlake3", brief.BriefBlake3),
            ("discipline", brief.Discipline),
            ("loadN", Sig(brief.LoadN)),
            ("depthM", Sig(brief.DepthM)),
            ("maxSpanM", Sig(brief.MaxSpanM)),
            ("targetAreaM2", Sig(brief.TargetAreaM2)),
            ("aspectRatio", Sig(brief.AspectRatio)),
            ("rootChordM", Sig(brief.EstimatedRootChordM)),
            ("tipChordM", Sig(brief.EstimatedTipChordM)),
            ("teFloorMm", Sig(brief.TeFloorMm)),
            ("fuselageLengthMm", Sig(brief.FuselageLengthMm)),
            ("operatingTargets", brief.OperatingTargets.Select(t => (object?)Map(("speedKn", Sig(t.SpeedKn)),
                ("cavitationSigma", Sig(t.CavitationNumberSigma)), ("requiredCl", Sig(t.RequiredCl)))).ToList())
        };
        if (brief.TargetWashoutDeg is { } targetWashout)
            briefFields.Add(("targetWashoutDeg", Sig(targetWashout)));
        if (brief.TargetRootThicknessPercent is { } targetRootTc)
            briefFields.Add(("targetRootThicknessPct", Sig(targetRootTc)));

        var packetFields = new List<(string Key, object? Value)>
        {
            ("format", PacketFormat),
            ("mode", mode.Wire()),
            ("seed", seed),
            ("brief", Map(briefFields.ToArray())),
            ("rulebook", Map(("version", DesignPrincipleRulebook.RulebookVersion),
                ("ruleIds", DesignPrincipleRulebook.GetAll().Select(r => (object?)r.RuleId).OrderBy(id => (string)id!, StringComparer.Ordinal).ToList()))),
            ("sectionScale", SectionScale),
            ("sectionColumns", SectionColumns.Select(c => (object?)c).ToList()),
            ("sections", sections),
            ("wingfoilBenchmarks", Map(
                ("sizingPrior", Map(("areaMinCm2", prior.RecommendedAreaMinCm2),
                    ("areaTargetCm2", prior.RecommendedAreaTargetCm2), ("areaMaxCm2", prior.RecommendedAreaMaxCm2),
                    ("spanMm", prior.RecommendedSpanMm), ("pumpReleaseKn", prior.EstimatedPumpReleaseWaterSpeedKn),
                    ("apparentWindCruiseKn", prior.EstimatedApparentWindCruiseKn), ("matchedPresetId", prior.MatchedPresetId))),
                ("outlineInventory", outlines))),
            ("baseline", Map(("tier", "T1"), ("strategyBlake3", baseline.StrategyBlake3), ("candidates", baselineRows))),
            ("templates", templateVersions.OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .ToDictionary(kv => kv.Key, kv => (object?)kv.Value))
        };

        if (mode == CouncilMode.NativeSource)
            packetFields.Add(("userPrompt", SanitizeUserPrompt(brief.RawUserPrompt, redaction)));

        // Counts and one closed word only. An applied repair can hold the person's own "Other" text, a blocking issue holds a
        // model's prose that can quote it, and an earlier prompt is that text, so none of the three is sent.
        if (priorSession is not null &&
            (priorSession.PriorTurnCount > 0 || priorSession.PriorStandingVetoes.Count > 0 || priorSession.PriorAppliedRepairs.Count > 0))
            packetFields.Add(("sessionContext", Map(
                ("priorTurnCount", priorSession.PriorTurnCount),
                ("lastOutcome", priorSession.LastOutcome is { } last && OutcomeWords.Contains(last) ? last : null),
                ("priorStandingVetoes", priorSession.PriorStandingVetoes.Count),
                ("priorAppliedRepairs", priorSession.PriorAppliedRepairs.Count))));

        var packet = Map(packetFields.ToArray());
        string canonical = Jcs.Write(packet);
        string digest = Identity.Blake3(Encoding.UTF8.GetBytes(canonical));
        return new CouncilContextPacket(canonical, digest, brief.BriefBlake3, seed);
    }

    /// <summary>The deterministic consent reference over the packet and the complete approved terms (architecture §3).</summary>
    public static string ConsentIdFor(CouncilContextPacket packet, IReadOnlyList<CouncilSeatSpec> seats,
        AssistantProviderKind coordinator, IReadOnlyDictionary<string, string> templates)
    {
        int calls = CouncilBatchConsent.CallBound(CouncilModes.Of(templates), seats.Count);
        var terms = Map(("packetBlake3", packet.PacketBlake3), ("coordinator", coordinator.ToString()),
            ("seats", seats.Select(s => (object?)Map(("provider", s.ProviderKind.ToString()), ("origin", s.EndpointOrigin),
                ("model", s.ModelId.Value), ("receipt", s.ReceiptId), ("cap", s.DailyRequestCap), ("used", s.DailyUsedUtc),
                ("maxTokens", s.PerRequestMaxTokens), ("timeout", s.TimeoutSeconds))).ToList()),
            ("templates", templates.ToDictionary(kv => kv.Key, kv => (object?)kv.Value)),
            ("maxLogicalCalls", calls), ("maxPhysicalRequests", 2 * calls));
        return "cc-" + Identity.Blake3(Encoding.UTF8.GetBytes(Jcs.Write(terms)))[..32];
    }

    internal static Dictionary<string, object?> Map(params (string Key, object? Value)[] fields) =>
        fields.ToDictionary(f => f.Key, f => f.Value, StringComparer.Ordinal);

    /// <summary>A finite number or null. Never a plausible stand-in for a value that was not measured.</summary>
    internal static object? Num(double? value) => value is { } v && double.IsFinite(v) ? v : null;

    /// <summary><see cref="Num"/> at four significant figures, for prompt text only; facts and receipts keep full precision.</summary>
    internal static object? Sig(double? value) => value is { } v && double.IsFinite(v)
        ? double.Parse(v.ToString("G4", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture)
        : null;

    private static readonly string[] SectionColumns =
        ["id", "thicknessRatio", "xMaxThickness", "maxCamber", "cm0Re5e5", "clRe2e5Alpha2", "ncritSpreadRe2e5", "confidenceRe2e5"];
}

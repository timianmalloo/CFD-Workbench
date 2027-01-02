using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Notebook;

namespace CfdWorkbench.Core.Studio;

/// <summary>
/// Deterministic pure-Core proof-gate evaluator (<c>P1..P5</c>, spec §A5, ADR-0015).
/// Derives staleness (<see cref="StudioProofStatus.OutOfDate"/>) purely from comparing each gate's recorded
/// <c>SurfaceHash</c> against the active <see cref="AuthoringSession"/> surface hash (DM7 derive-don't-store).
/// </summary>
public static class StudioProofLedger
{
    /// <summary>P2 while the geometry passed its shape checks and sizing has not run for this revision (item 29).</summary>
    public const string P2SizingNotRun = "Geometry passed its shape checks; sizing has not run for this revision yet."; // COPY-1340

    private static readonly IReadOnlyDictionary<string, string> GateLabels = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [StudioProofGateIds.P1] = "Design requirements",
        [StudioProofGateIds.P2] = "Geometry and sizing",
        [StudioProofGateIds.P3] = "Simulation setup",
        [StudioProofGateIds.P4] = "Numerical solve",
        [StudioProofGateIds.P5] = "Flow and verdict"
    };

    private static readonly IReadOnlySet<string> SurfaceBoundGates = new HashSet<string>(StringComparer.Ordinal)
    {
        StudioProofGateIds.P2, StudioProofGateIds.P3, StudioProofGateIds.P4, StudioProofGateIds.P5
    };

    public static StudioProofState EvaluateGates(
        StudioSessionRecord? studio,
        string? currentSurfaceHash,
        bool hasCertifiedGeometry)
    {
        string activeHash = currentSurfaceHash ?? "";
        var facts = studio?.ProofFacts ?? [];
        var gateStates = new List<StudioProofGateState>(StudioProofGateIds.Ordered.Count);

        foreach (string gateId in StudioProofGateIds.Ordered)
        {
            string label = GateLabels[gateId];
            StudioProofGateFact? latest = null;
            for (int i = facts.Count - 1; i >= 0; i--)
            {
                if (string.Equals(facts[i].GateId, gateId, StringComparison.Ordinal))
                {
                    latest = facts[i];
                    break;
                }
            }

            if (latest is null)
            {
                // Item 29: certified geometry alone is not P2; the gate is met only by a fact written after sizing ran.
                if (gateId == StudioProofGateIds.P2 && hasCertifiedGeometry && !string.IsNullOrEmpty(activeHash))
                {
                    gateStates.Add(new StudioProofGateState(
                        gateId, label, StudioProofStatus.Clarifying,
                        P2SizingNotRun,
                        IsStale: false, BoundSurfaceHash: activeHash, BoundRunId: null));
                }
                else
                {
                    gateStates.Add(new StudioProofGateState(
                        gateId, label, StudioProofStatus.Unstarted,
                        $"{label} not started.",
                        IsStale: false, BoundSurfaceHash: null, BoundRunId: null));
                }
                continue;
            }

            bool surfaceBound = SurfaceBoundGates.Contains(gateId);
            bool stale = surfaceBound &&
                         latest.Status == StudioProofStatus.Met &&
                         !string.IsNullOrEmpty(activeHash) &&
                         !string.Equals(latest.SurfaceHash, activeHash, StringComparison.Ordinal);

            if (stale)
            {
                gateStates.Add(new StudioProofGateState(
                    gateId, label, StudioProofStatus.OutOfDate,
                    $"{label} is out of date after a geometry change.",
                    IsStale: true, BoundSurfaceHash: latest.SurfaceHash, BoundRunId: latest.RunId));
            }
            else
            {
                gateStates.Add(new StudioProofGateState(
                    gateId, label, latest.Status,
                    latest.Summary,
                    IsStale: false, BoundSurfaceHash: latest.SurfaceHash, BoundRunId: latest.RunId));
            }
        }

        return Of(activeHash, gateStates);
    }

    /// <summary>The state of <paramref name="gates"/> with its flags and headline: one definition for every surface that derives gates.</summary>
    public static StudioProofState Of(string surfaceHash, IReadOnlyList<StudioProofGateState> gates)
    {
        ArgumentNullException.ThrowIfNull(gates);
        bool allMet = gates.All(g => g.Status == StudioProofStatus.Met);
        bool anyOutOfDate = gates.Any(g => g.Status == StudioProofStatus.OutOfDate);
        int metCount = gates.Count(g => g.Status == StudioProofStatus.Met);

        string headline = allMet
            ? "All 5 proof gates settled"
            : anyOutOfDate
                ? $"Simulation out of date ({metCount} of 5 gates settled)"
                : $"{metCount} of 5 proof gates settled";

        return new StudioProofState(surfaceHash, gates, allMet, anyOutOfDate, headline);
    }
}

/// <summary>Structured grounded inputs for deterministic 3-part narrative generation (STU-08).</summary>
public sealed record StudioNarrativeInput(
    FoilReq2Document? FoilReq,
    string RevisionLabel,
    double SpanMeters,
    double AreaSquareMeters,
    double AspectRatio,
    double? LocalGlideLd = null,
    double? CfdGlideLd = null,
    double? LocalVCritKnots = null,
    double? CfdVCritKnots = null,
    double? LocalTakeoffKnots = null,
    double? TipDeflectionPercentSemispan1g = null,
    double? TipTwistWashoutDeg1g = null,
    bool HasShearReversal = false,
    double? ShearReversalEtaStart = null,
    double? ShearReversalEtaEnd = null,
    IReadOnlyList<FlowHotspotPin>? HotspotPins = null,
    double? CfdSpeedKnots = null,
    double? CfdAlphaDeg = null,
    string? LocalPoint = null,
    string? LocalDragNotAssessed = null,
    StudioLocalWords? LocalWords = null);

/// <summary>
/// Deterministic Tier-0 3-part assessment narrative builder (<c>Design Intent → Qualitative &amp; Quantitative Fit/Gap →
/// Proposed Next Actions</c>), 100% offline-capable and <c>LAB-01</c> / <c>FR-020</c> clean (STU-08, ADR-0017).
/// </summary>
public static class StudioNarrativeBuilder
{
    public const string SizingOnlyDisclosureText =
        "Stiffness deflection and twist figures are 1D beam sizing estimates only — not a structural sign-off.";

    private static readonly Regex Lab01BannedRegex = new(
        @"(?i)(?<![A-Za-z0-9-])(?:optimized|best|recommended|validated|certified|cavitation-free|ventilation-safe)(?![A-Za-z0-9-])",
        RegexOptions.CultureInvariant);

    private static readonly Regex Fr020InternalIdRegex = new(
        @"\b[A-Z]{2,}-\d[A-Za-z0-9-]*",
        RegexOptions.CultureInvariant);

    public static StudioAssessmentNarrative BuildNarrative(StudioNarrativeInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        // Part 1: Design Intent Recap
        string intentRecap = BuildIntentRecap(input);

        // Part 2: Qualitative & Quantitative Fit/Gap (explicit CFD vs local discrepancy, never averaged)
        var rows = new List<StudioGoalEvaluationRow>();

        // The order in which a rider reads it: the drag at the speed of the verdict, the take-off, and then the pressure screen.
        bool hasGlide = input.LocalGlideLd is not null || input.CfdGlideLd is not null;
        if (hasGlide || input.LocalDragNotAssessed is not null)
        {
            // Beside a 3D result the local side is taken at the point of that run, and names it.
            bool alone = input.CfdGlideLd is null && input.LocalWords is not null;
            string? localDisp = alone ? input.LocalWords!.Glide : (input.LocalGlideLd is { } lg ? string.Create(CultureInfo.InvariantCulture, $"{lg:0.0}") : input.LocalDragNotAssessed) is { } said
                ? said + (input.LocalPoint is { } point ? $" ({point})" : "") : null;
            string? cfdDisp = input.CfdGlideLd is { } cg ? string.Create(CultureInfo.InvariantCulture, $"{cg:0.0}") : null;
            string? deltaDisp = (input.CfdGlideLd is { } cg2 && input.LocalGlideLd is { } lg2)
                ? string.Create(CultureInfo.InvariantCulture, $"{cg2 - lg2:+0.0;-0.0;0.0}")
                : null;
            string qual = alone ? input.LocalWords!.GlideNote
                : hasGlide ? "Lift-to-drag ratio of the wing at this speed and angle. The brief sets no target for it." // COPY-2314
                : "Awaiting a drag for the whole wing."; // COPY-1957
            rows.Add(new StudioGoalEvaluationRow("Glide efficiency (L/D)", "none stated", localDisp, cfdDisp, deltaDisp, qual, hasGlide ? "Computed" : "Pending")
            {
                Notes = new[] { input.LocalWords?.PassedOver, input.LocalWords?.Flagged }.OfType<string>().ToArray()
            });
        }

        double? targetTakeoffKn = StatedKnots(input.FoilReq, "takeoff_speed") ?? StatedKnots(input.FoilReq, "low_takeoff_speed");
        if (input.LocalTakeoffKnots is not null || targetTakeoffKn is not null)
        {
            string targetDisp = targetTakeoffKn is { } tt ? string.Create(CultureInfo.InvariantCulture, $"<= {tt:0.0} kn") : "none stated";
            string localDisp = input.LocalTakeoffKnots is { } lt ? string.Create(CultureInfo.InvariantCulture, $"{lt:0.0} kn") : "not computed";
            string status = (input.LocalTakeoffKnots is { } lt2 && targetTakeoffKn is { } tt2)
                ? (lt2 <= tt2 - 0.5 ? "Met" : lt2 <= tt2 ? "Tight margin" : "Gap")
                : (input.LocalTakeoffKnots is not null ? "Computed" : "Pending");
            string qual = input.LocalWords?.LowestSpeed ?? (input.LocalTakeoffKnots is null ? "Not computed: the brief gives no load." // COPY-2449
                : "The lowest speed inside the lift method. Stall is not modelled; the real lowest speed may be higher.");
            rows.Add(new StudioGoalEvaluationRow("Lowest speed", targetDisp, localDisp, null, null, qual, status));
        }

        double? targetCavKn = CavitationTargetKnots(input.FoilReq);
        if (input.CfdVCritKnots is null && input.LocalWords is { } screened)
            rows.Add(new StudioGoalEvaluationRow("Cavitation screen", screened.PressureTarget ?? "none stated", screened.Pressure, null, null, screened.PressureNote, screened.PressureStatus));
        else if (input.LocalVCritKnots is not null || input.CfdVCritKnots is not null || targetCavKn is not null)
        {
            string targetDisp = targetCavKn is { } tc ? string.Create(CultureInfo.InvariantCulture, $">= {tc:0.0} kn") : "none stated";
            string? localDisp = input.LocalVCritKnots is { } lv ? string.Create(CultureInfo.InvariantCulture, $"{lv:0.0} kn") : null;
            string? cfdDisp = input.CfdVCritKnots is { } cv ? string.Create(CultureInfo.InvariantCulture, $"{cv:0.0} kn") : null;
            string? deltaDisp = (input.CfdVCritKnots is { } cv2 && input.LocalVCritKnots is { } lv2)
                ? string.Create(CultureInfo.InvariantCulture, $"{cv2 - lv2:+0.0;-0.0;0.0} kn")
                : null;
            double? governing = input.CfdVCritKnots ?? input.LocalVCritKnots;
            string status = (governing is { } gv && targetCavKn is { } tck)
                ? (gv >= tck + 1.5 ? "Met" : gv >= tck ? "Tight margin" : "Gap")
                : (governing is not null ? "Computed" : "Pending");
            string qual = (status switch // COPY-2448
            {
                "Met" => "The critical speed of the pressure screen lies above the target speed.",
                "Tight margin" => "The critical speed of the pressure screen lies less than 1.5 kn above the target speed.",
                "Gap" => "The critical speed of the pressure screen lies below the target speed; cavitation can start before it.",
                "Computed" => "The critical speed of the pressure screen at this angle.",
                _ => "No pressure screen yet."
            }) + (governing is null ? "" : " A screen, not a prediction.");
            rows.Add(new StudioGoalEvaluationRow("Cavitation screen", targetDisp, localDisp, cfdDisp, deltaDisp, qual, status));
        }

        string? sizingDisclosure = null;
        if (input.TipDeflectionPercentSemispan1g is { } def1g || input.FoilReq?.Stiffness is not null)
        {
            sizingDisclosure = SizingOnlyDisclosureText;
            var goal = input.FoilReq?.Stiffness?.MaxTipDeflection;
            double? maxDefPct = goal?.Quantity is { Unit: "%" } dq ? dq.Value : null;
            bool statedGoal = maxDefPct is not null && goal!.Tag.Kind == "@stated";
            string targetDisp = maxDefPct is null ? "none stated" : statedGoal ? string.Create(CultureInfo.InvariantCulture, $"<= {maxDefPct:0.0}% semispan (1g)") // COPY-2448
                : string.Create(CultureInfo.InvariantCulture, $"{maxDefPct:0.0} % of the half span, ") + (goal!.Tag.Kind == "@inferred" ? StudioBriefExtractor.OwnValueForWish : "a default");
            string? localDisp = input.TipDeflectionPercentSemispan1g is { } d
                ? (input.TipTwistWashoutDeg1g is { } tw
                    ? string.Create(CultureInfo.InvariantCulture, $"{d:0.00}% flex · {tw:+0.00;-0.00;0.00} deg twist")
                    : string.Create(CultureInfo.InvariantCulture, $"{d:0.00}% flex"))
                : null;
            string status = input.TipDeflectionPercentSemispan1g is { } dv
                ? (!statedGoal ? "Computed" : dv <= maxDefPct ? "Met" : "Gap")
                : "Pending";
            string qual = status == "Computed" ? "Bending and twist under the load (sizing estimate only). The brief states no limit for it." // COPY-2448
                : status == "Met"
                ? "Bending and torsional sizing stays inside the deflection target with washout stability (sizing estimate only)."
                : status == "Gap"
                    ? "Tip deflection exceeds the stiffness target; root thickness or higher-modulus carbon reduces flex (sizing estimate only)."
                    : "Run stiffness sizing to estimate tip deflection and washout.";
            rows.Add(new StudioGoalEvaluationRow("Bending and twist stiffness", targetDisp, localDisp, null, null, qual, status));
        }

        if (rows.Count == 0)
        {
            rows.Add(new StudioGoalEvaluationRow(
                "Planform geometry",
                string.Create(CultureInfo.InvariantCulture, $"{input.SpanMeters * 1000.0:0} mm · {input.AreaSquareMeters * 1e4:0} cm2"),
                string.Create(CultureInfo.InvariantCulture, $"AR {input.AspectRatio:0.00}"),
                null,
                null,
                "Geometry passed shape checks and is ready for hydrodynamic evaluation.",
                "Computed"));
        }

        var summarySb = new StringBuilder();
        var counts = StudioTargetCounts.Of(rows);
        summarySb.Append(string.Create(CultureInfo.InvariantCulture,
            $"Revision {input.RevisionLabel} ({input.SpanMeters * 1000.0:0} mm span, {input.AreaSquareMeters * 1e4:0} cm2, AR {input.AspectRatio:0.00}) {counts.MetWords}"));
        if (input.HasShearReversal)
        {
            string spanWindow = (input.ShearReversalEtaStart is { } e0 && input.ShearReversalEtaEnd is { } e1)
                ? string.Create(CultureInfo.InvariantCulture, $" between span {e0:0.00} and {e1:0.00}")
                : " near the outer tip";
            summarySb.Append($", with a localized trailing-edge wall-shear reversal pocket{spanWindow}");
        }
        else if (counts.Gap > 0)
        {
            summarySb.Append(", ").Append(counts.GapWords);
        }
        summarySb.Append('.');
        if (input.CfdGlideLd is not null && input.LocalGlideLd is not null)
        {
            string at = input is { CfdSpeedKnots: { } kn, CfdAlphaDeg: { } angle } ? string.Create(CultureInfo.InvariantCulture, $" at {kn:0.0} kn and {angle:0.0#} deg") : "";
            summarySb.Append(string.Create(CultureInfo.InvariantCulture,
                $" Three-dimensional RANS and local panel estimates{at} are reported side by side (L/D discrepancy {input.CfdGlideLd.Value - input.LocalGlideLd.Value:+0.0;-0.0;0.0}) without averaging."));
        }
        string qualQuantSummary = summarySb.ToString();

        // Part 3: Priority Next Steps (2-3 concrete ranked actions, zero LAB-01 banned superlatives)
        var actions = BuildProposedActions(input);

        var fullSb = new StringBuilder();
        fullSb.AppendLine("Design intent");
        fullSb.AppendLine(intentRecap);
        fullSb.AppendLine();
        fullSb.AppendLine("Qualitative and quantitative fit");
        if (input.LocalWords is { } words) fullSb.AppendLine(words.Point);
        fullSb.AppendLine(qualQuantSummary);
        foreach (var row in rows)
        {
            fullSb.Append("- ").Append(row.GoalName).Append(" (").Append(row.Status).Append("): target ").Append(row.TargetDisplay);
            if (row.LocalValueDisplay is not null) fullSb.Append(", local ").Append(row.LocalValueDisplay);
            if (row.CfdValueDisplay is not null) fullSb.Append(", 3D CFD ").Append(row.CfdValueDisplay);
            if (row.DiscrepancyDisplay is not null) fullSb.Append(", delta ").Append(row.DiscrepancyDisplay);
            fullSb.Append(". ").AppendLine(row.QualitativeAssessment);
            foreach (string note in row.Notes) fullSb.Append("  ").AppendLine(note);
        }
        if (sizingDisclosure is not null)
        {
            fullSb.AppendLine(sizingDisclosure);
        }
        fullSb.AppendLine();
        fullSb.AppendLine("Priority next steps");
        foreach (var act in actions)
        {
            fullSb.Append(act.Rank.ToString(CultureInfo.InvariantCulture)).Append(". ")
                  .Append(act.Title).Append(" [").Append(act.Command).Append("] — ")
                  .Append(act.ExpectedGain).Append(" Trade-off: ").AppendLine(act.TradeOff);
        }

        string fullText = fullSb.ToString().TrimEnd();
        AssertCleanCopy(fullText);

        return new StudioAssessmentNarrative(
            DesignIntentRecap: intentRecap,
            GoalEvaluations: rows,
            QualitativeAndQuantitativeSummary: qualQuantSummary,
            ProposedNextActions: actions,
            SizingOnlyDisclosure: sizingDisclosure,
            FullPlainText: fullText,
            Counts: counts) { Local = input.LocalWords };
    }

    /// <summary>The words that a drag above the checked range never stands without (Ruling 425).</summary>
    public const string FlaggedWords = "computed, not validated";

    /// <summary>Verifies user-facing copy carries zero <c>LAB-01</c> superlatives and zero <c>FR-020</c> internal IDs.</summary>
    public static bool IsCopyClean(string? text, out string? violation)
    {
        violation = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        text = text.Replace(FlaggedWords, "computed", StringComparison.Ordinal);   // it denies the claim that the lint looks for (Ruling 425)

        var lab = Lab01CopyLint.CheckText(text);
        if (!lab.Passed)
        {
            violation = lab.Violations[0].Snippet;
            return false;
        }
        var banned = Lab01BannedRegex.Match(text);
        if (banned.Success)
        {
            violation = banned.Value;
            return false;
        }
        string cleaned = text.Replace("UTF-8", "", StringComparison.Ordinal).Replace("SHA-256", "", StringComparison.Ordinal);
        var idMatch = Fr020InternalIdRegex.Match(cleaned);
        if (idMatch.Success)
        {
            violation = idMatch.Value;
            return false;
        }
        if (text.Contains("Grill-Me", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Accepted source bytes", StringComparison.OrdinalIgnoreCase))
        {
            violation = "internal jargon";
            return false;
        }
        return true;
    }

    private static void AssertCleanCopy(string text)
    {
        if (!IsCopyClean(text, out string? violation))
            throw new ContractError("STU-COPY-VIOLATION", $"Narrative copy failed hygiene check on '{violation}'.");
    }

    private static string BuildIntentRecap(StudioNarrativeInput input)
    {
        // The document of a wing without a brief holds the defaults of the program: they are no target of the person.
        if (input.FoilReq is not { } doc || !doc.Rider.Fields.Select(f => f.Tag).Concat(doc.Envelope.Select(c => c.Tag)).Concat(doc.Objectives.Select(o => o.Tag))
            .Concat(doc.Stiffness is { } stiff ? [stiff.LaminateTag, stiff.MaxTipDeflection?.Tag] : Array.Empty<FoilReqTag?>()).Any(IsStated))
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"Active hydrofoil revision {input.RevisionLabel} spans {input.SpanMeters * 1000.0:0} mm with {input.AreaSquareMeters * 1e4:0} cm2 projected area (AR {input.AspectRatio:0.00}).");
        }

        var parts = new List<string>
        {
            $"{input.FoilReq.Brief.Discipline} hydrofoil ({input.FoilReq.Brief.Skill} rider)"
        };
        if (input.FoilReq.Rider.Find("mass") is { } mass && IsStated(mass.Tag))
            parts.Add($"rider mass {mass.Quantity.Format()}");
        if (input.FoilReq.FindConstraint("max_span") is { Quantity: { } sp } span && IsStated(span.Tag))
            parts.Add($"span <= {sp.Format()}");
        if (StatedKnots(input.FoilReq, "cavitation_ceiling") is { } cav)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"cavitation target >= {cav:0.#} kn"));
        if (input.FoilReq.Stiffness is { } st && IsStated(st.LaminateTag))
            parts.Add($"{st.Laminate} {st.Construction.Replace('_', ' ')}");
        if (input.FoilReq.Stiffness?.MaxTipDeflection is { Quantity: { } bend } limit && IsStated(limit.Tag))
            parts.Add($"bending <= {bend.Format()}");

        return "Design target: " + string.Join(", ", parts) + ".";
    }

    private static IReadOnlyList<StudioProposedAction> BuildProposedActions(StudioNarrativeInput input)
    {
        var list = new List<StudioProposedAction>(3);
        int rank = 1;

        var reversalPin = input.HotspotPins?.FirstOrDefault(p => string.Equals(p.Kind, "shear-reversal", StringComparison.Ordinal));
        if (input.HasShearReversal || reversalPin is not null)
        {
            string cmd = reversalPin?.SuggestedCommand ?? "/edit washout -0.6deg";
            list.Add(new StudioProposedAction(
                rank++,
                "Unload outer tip with slight nose-down washout",
                cmd,
                "Reduces outer-tip local lift coefficient and shrinks the trailing-edge shear reversal pocket.",
                "Slightly lowers peak low-end lift at very low takeoff speeds.",
                reversalPin is not null
                    ? string.Create(CultureInfo.InvariantCulture, $"Tip shear reversal observed at span {reversalPin.Eta:0.00}.")
                    : "Outer-tip trailing-edge wall-shear reversal detected."));
        }

        if (input.TipDeflectionPercentSemispan1g is { } def1g && def1g > 1.8)
        {
            list.Add(new StudioProposedAction(
                rank++,
                "Increase root thickness ratio for bending stiffness",
                "/edit tc +0.5%",
                "Increases section bending inertia cubically with thickness to reduce tip deflection.",
                "Raises suction peak slightly at high speed; recheck cavitation margin.",
                string.Create(CultureInfo.InvariantCulture, $"Estimated 1g tip deflection is {def1g:0.00}% semispan.")));
        }

        if (list.Count < 3)
        {
            bool hasCfd = input.CfdGlideLd is not null || input.CfdVCritKnots is not null;
            list.Add(new StudioProposedAction(
                rank++,
                hasCfd ? "Re-run OpenFOAM after geometry adjustment" : "Run OpenFOAM 3D verification solve",
                "/solve",
                "Produces 3D wall pressure, skin-friction lines, and wake diagnostics on the active revision.",
                $"Takes {SolveTimeEstimate.Words} a point on this computer's solver, after you confirm the setup.", // COPY-1105
                hasCfd ? "Tracks 3D CFD response to the next geometric edit." : "Confirms 3D suction peak and boundary-layer behavior beyond local panel estimates."));
        }

        return list;
    }

    /// <summary>The speed the brief asks the wing to reach without cavitation, in knots.</summary>
    public static double? CavitationTargetKnots(FoilReq2Document? foilReq) =>
        StatedKnots(foilReq, "cavitation_ceiling") ?? StatedKnots(foilReq, "top_speed") ?? StatedKnots(foilReq, "max_speed");

    /// <summary>A goal that a person stated: a default, and a speed that Workbench inferred, is no target. The end of a stated range is one.</summary>
    private static double? StatedKnots(FoilReq2Document? doc, string key) =>
        IsStated(doc?.FindObjective(key)?.Tag) ? ResolveObjectiveKnots(doc, key) : null;

    private static bool IsStated(FoilReqTag? tag) =>
        tag is not null && (tag.Kind == "@stated" || tag.Rationale?.StartsWith(StudioBriefExtractor.RangeEnd, StringComparison.Ordinal) == true);

    private static double? ResolveObjectiveKnots(FoilReq2Document? doc, string key)
    {
        if (doc?.FindObjective(key)?.Quantity is { } q && q.TryToKnots(out double kn))
            return kn;
        return null;
    }
}

/// <summary>
/// Pure zero-I/O persistence helpers for <see cref="StudioSessionRecord"/> inside <c>Envelope.Studio</c> (ADR-0015):
/// <c>&lt;= 1,024 B</c> UTF-8 chunking (keeping every <c>.cfdw.json</c> line strictly <c>&lt;= 4,096 B</c>),
/// <c>BLAKE3(JCS)</c> content hashing, and <c>NativeProject.Check</c> store validation.
/// </summary>
public static class StudioRecords
{
    public const int MaxRawChunkUtf8Bytes = 1_024;
    private const int MaxJsonEncodedChunkBytes = 3_400;
    public const int MaxTurns = 250;

    /// <summary>The stored turn that holds the words of the brief as they stood after it. It is state, not a line of the transcript.</summary>
    public const string BriefWordsKind = "brief-words";

    /// <summary>The turns of the person and the Studio, without the stored state.</summary>
    public static IEnumerable<StudioTurnRecord> Transcript(StudioSessionRecord session) => session.Turns.Where(t => t.Kind != BriefWordsKind);

    /// <summary>Adds a turn inside the bound. The last words of the brief outlive older turns.</summary>
    public static StudioTurnRecord[] AddTurn(IReadOnlyList<StudioTurnRecord>? turns, StudioTurnRecord turn)
    {
        var all = (turns ?? []).Append(turn).ToList();
        if (all.Count <= MaxTurns) return [.. all];
        var words = all.FindLast(t => t.Kind == BriefWordsKind);
        var kept = all[^MaxTurns..];
        if (words != null && !kept.Contains(words)) kept[0] = words;
        return [.. kept];
    }
    public const int MaxSpecs = 50;
    public const int MaxProofFacts = 500;
    public const int MaxDecisions = 100;
    public const int MaxAuditEntries = 250;
    public const int MaxCouncilRuns = 25;

    private static readonly JsonSerializerOptions HashJsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly Regex Hex64 = new(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant);

    public static string[] ChunkText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return [];
        var chunks = new List<string>();
        var current = new StringBuilder();
        int rawBytes = 0;
        int escapedBytes = 0;

        foreach (Rune rune in text.EnumerateRunes())
        {
            int rBytes = rune.Utf8SequenceLength;
            int eBytes = EstimateJsonEscapedBytes(rune);

            if (current.Length > 0 && (rawBytes + rBytes > MaxRawChunkUtf8Bytes || escapedBytes + eBytes > MaxJsonEncodedChunkBytes))
            {
                chunks.Add(current.ToString());
                current.Clear();
                rawBytes = 0;
                escapedBytes = 0;
            }

            current.Append(rune);
            rawBytes += rBytes;
            escapedBytes += eBytes;
        }

        if (current.Length > 0) chunks.Add(current.ToString());
        return chunks.ToArray();
    }

    public static string JoinChunks(IReadOnlyList<string>? chunks) =>
        chunks is null || chunks.Count == 0 ? "" : string.Concat(chunks);

    public static FoilReq2VersionRecord CreateFoilReqVersion(
        FoilReq2Document doc,
        string ordinalLabel,
        string? parentReqVersionId = null,
        string? reqVersionId = null,
        DateTimeOffset? createdUtc = null)
    {
        ArgumentNullException.ThrowIfNull(doc);
        string id = string.IsNullOrWhiteSpace(reqVersionId) ? Guid.NewGuid().ToString("D") : reqVersionId.Trim();
        string dsl = FoilReq2Serializer.Format(doc);
        string hash = FoilReq2Serializer.ComputeContentHash(doc);
        return new FoilReq2VersionRecord(
            ReqVersionId: id,
            OrdinalLabel: ordinalLabel,
            ParentReqVersionId: parentReqVersionId,
            CreatedUtc: (createdUtc ?? DateTimeOffset.UtcNow).ToUniversalTime(),
            DslLines: ChunkText(dsl),
            ContentHash: hash);
    }

    public static SimReqVersionRecord CreateSimReqVersion(
        SimReqDocument doc,
        string ordinalLabel,
        bool confirmedByUser = false,
        string? simReqId = null,
        DateTimeOffset? createdUtc = null,
        DateTimeOffset? confirmedUtc = null)
    {
        ArgumentNullException.ThrowIfNull(doc);
        string id = string.IsNullOrWhiteSpace(simReqId) ? Guid.NewGuid().ToString("D") : simReqId.Trim();
        string dsl = SimReqSerializer.Format(doc);
        string hash = SimReqSerializer.ComputeContentHash(doc);
        var now = (createdUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
        return new SimReqVersionRecord(
            SimReqId: id,
            OrdinalLabel: ordinalLabel,
            TargetRevision: doc.Target.Revision,
            TargetSurfaceHash: doc.Target.SurfaceHash,
            CreatedUtc: now,
            DslLines: ChunkText(dsl),
            ContentHash: hash,
            ConfirmedByUser: confirmedByUser,
            ConfirmedUtc: confirmedByUser ? (confirmedUtc ?? now).ToUniversalTime() : null);
    }

    public static StudioTurnRecord CreateTurn(
        string kind,
        string body,
        string? reqVersionId = null,
        string? simReqId = null,
        string? acceptedId = null,
        string? surfaceHash = null,
        string? runId = null,
        string? receiptSummary = null,
        double? wallTimeMs = null,
        string? errorCode = null,
        string? turnId = null,
        DateTimeOffset? utcTimestamp = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        return new StudioTurnRecord(
            TurnId: string.IsNullOrWhiteSpace(turnId) ? Guid.NewGuid().ToString("D") : turnId.Trim(),
            UtcTimestamp: (utcTimestamp ?? DateTimeOffset.UtcNow).ToUniversalTime(),
            Kind: kind.Trim(),
            ReqVersionId: reqVersionId,
            SimReqId: simReqId,
            AcceptedId: acceptedId,
            SurfaceHash: surfaceHash,
            RunId: runId,
            BodyLines: ChunkText(body),
            ReceiptSummary: receiptSummary,
            WallTimeMs: wallTimeMs,
            ErrorCode: errorCode);
    }

    public static StudioDecisionSnapshot CreateDecision(
        string decisionKind,
        string outcome,
        string prompt,
        string rationale,
        string? selectedCandidateSlug = null,
        string? selectedArchetype = null,
        string? acceptedId = null,
        string? surfaceHash = null,
        int? feasibleCount = null,
        int? evaluatedCount = null,
        IReadOnlyList<string>? participatingProviders = null,
        IReadOnlyList<string>? standingVetoes = null,
        IReadOnlyList<string>? appliedRepairs = null,
        IReadOnlyList<StudioExplainScalarFact>? keyMetrics = null,
        string? decisionId = null,
        DateTimeOffset? utcTimestamp = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(decisionKind);
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome);
        return new StudioDecisionSnapshot(
            DecisionId: string.IsNullOrWhiteSpace(decisionId) ? Guid.NewGuid().ToString("D") : decisionId.Trim(),
            UtcTimestamp: (utcTimestamp ?? DateTimeOffset.UtcNow).ToUniversalTime(),
            DecisionKind: decisionKind.Trim(),
            Outcome: outcome.Trim(),
            PromptLines: ChunkText(prompt ?? ""),
            RationaleLines: ChunkText(rationale ?? ""),
            SelectedCandidateSlug: string.IsNullOrWhiteSpace(selectedCandidateSlug) ? null : selectedCandidateSlug.Trim(),
            SelectedArchetype: string.IsNullOrWhiteSpace(selectedArchetype) ? null : selectedArchetype.Trim(),
            AcceptedId: acceptedId,
            SurfaceHash: surfaceHash,
            FeasibleCount: feasibleCount,
            EvaluatedCount: evaluatedCount,
            ParticipatingProviders: TrimBoundedList(participatingProviders, 12, 128),
            StandingVetoes: TrimBoundedList(standingVetoes, 24, 512),
            AppliedRepairs: TrimBoundedList(appliedRepairs, 24, 512),
            KeyMetrics: keyMetrics is { Count: > 0 } ? keyMetrics.Take(32).ToArray() : null);
    }

    public static WorkbenchAuditEntry CreateAuditEntry(
        string sessionId,
        long sequence,
        string area,
        string action,
        string outcome,
        string summary,
        string? projectId = null,
        string? revisionLabel = null,
        string? acceptedId = null,
        string? surfaceHash = null,
        string? errorCode = null,
        double? durationMs = null,
        string? promptOrCommand = null,
        IReadOnlyList<string>? findings = null,
        IReadOnlyList<StudioExplainScalarFact>? metrics = null,
        string? eventId = null,
        DateTimeOffset? timestampUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(area);
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome);
        return new WorkbenchAuditEntry(
            EventId: string.IsNullOrWhiteSpace(eventId) ? Guid.NewGuid().ToString("D") : eventId.Trim(),
            TimestampUtc: (timestampUtc ?? DateTimeOffset.UtcNow).ToUniversalTime(),
            Sequence: Math.Max(0, sequence),
            SessionId: sessionId.Trim(),
            Area: area.Trim(),
            Action: action.Trim(),
            Outcome: outcome.Trim(),
            SummaryLines: ChunkText(string.IsNullOrWhiteSpace(summary) ? outcome.Trim() : summary.Trim()),
            ProjectId: string.IsNullOrWhiteSpace(projectId) ? null : projectId.Trim(),
            RevisionLabel: string.IsNullOrWhiteSpace(revisionLabel) ? null : revisionLabel.Trim(),
            AcceptedId: string.IsNullOrWhiteSpace(acceptedId) ? null : acceptedId.Trim(),
            SurfaceHash: string.IsNullOrWhiteSpace(surfaceHash) ? null : surfaceHash.Trim(),
            ErrorCode: string.IsNullOrWhiteSpace(errorCode) ? null : errorCode.Trim(),
            DurationMs: durationMs is { } d && double.IsFinite(d) && d >= 0 ? Math.Round(d, 3) : null,
            PromptOrCommandLines: string.IsNullOrWhiteSpace(promptOrCommand) ? null : ChunkText(promptOrCommand.Trim()),
            Findings: TrimBoundedList(findings, 24, 512),
            Metrics: metrics is { Count: > 0 } ? metrics.Take(32).ToArray() : null);
    }

    public static StudioCouncilPriorContext? ExtractCouncilPriorContext(StudioSessionRecord? session)
    {
        if (session is null) return null;
        int turnCount = Transcript(session).Count();
        var decisions = session.Decisions ?? [];
        if (turnCount == 0 && decisions.Count == 0) return null;

        var lastDec = decisions.Count > 0 ? decisions[^1] : null;
        var vetoes = decisions
            .Where(d => d.StandingVetoes is { Count: > 0 })
            .SelectMany(d => d.StandingVetoes!)
            .Distinct(StringComparer.Ordinal)
            .TakeLast(8)
            .ToArray();
        var repairs = decisions
            .Where(d => d.AppliedRepairs is { Count: > 0 })
            .SelectMany(d => d.AppliedRepairs!)
            .Distinct(StringComparer.Ordinal)
            .TakeLast(8)
            .ToArray();
        return new StudioCouncilPriorContext(
            SessionId: session.SessionId,
            PriorTurnCount: turnCount,
            LastOutcome: lastDec?.Outcome,
            PriorStandingVetoes: vetoes,
            PriorAppliedRepairs: repairs);
    }

    private static IReadOnlyList<string>? TrimBoundedList(IReadOnlyList<string>? items, int maxItems, int maxItemBytes)
    {
        if (items is null || items.Count == 0) return null;
        var list = new List<string>(Math.Min(items.Count, maxItems));
        foreach (string raw in items)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string s = raw.Trim();
            while (Encoding.UTF8.GetByteCount(s) > maxItemBytes && s.Length > 8)
                s = s[..^8] + "…";
            list.Add(s);
            if (list.Count >= maxItems) break;
        }
        return list.Count > 0 ? list : null;
    }

    public static StudioCouncilRunRecord CreateCouncilRun(
        CfdWorkbench.Core.WingDesign.WingCouncilReport report,
        string rawCommand,
        string? turnId = null,
        string? offlineBaselineSummary = null,
        DateTimeOffset? recordedUtc = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        report.VerifyArtifacts();
        byte[] jsonBytes = report.ToJsonBytes();
        string blake3 = Identity.Blake3(jsonBytes);
        string jsonText = Encoding.UTF8.GetString(jsonBytes);
        return new StudioCouncilRunRecord(
            RunId: report.RunId.Trim(),
            RecordedUtc: (recordedUtc ?? DateTimeOffset.UtcNow).ToUniversalTime(),
            CommandLines: ChunkText(string.IsNullOrWhiteSpace(rawCommand) ? "/wing council" : rawCommand.Trim()),
            ReportJsonLines: ChunkText(jsonText),
            ReportBlake3: blake3,
            TurnId: string.IsNullOrWhiteSpace(turnId) ? null : turnId.Trim(),
            OfflineBaselineSummary: string.IsNullOrWhiteSpace(offlineBaselineSummary) ? null : offlineBaselineSummary.Trim());
    }

    public static IReadOnlyList<StudioCouncilRunRecord> AddCouncilRun(
        IReadOnlyList<StudioCouncilRunRecord>? prior,
        StudioCouncilRunRecord added)
    {
        ArgumentNullException.ThrowIfNull(added);
        var list = new List<StudioCouncilRunRecord>((prior?.Count ?? 0) + 1);
        if (prior is { Count: > 0 })
        {
            foreach (var item in prior)
            {
                if (!string.Equals(item.RunId, added.RunId, StringComparison.Ordinal))
                    list.Add(item);
            }
        }
        list.Add(added);
        return list.Count <= MaxCouncilRuns ? [.. list] : [.. list.Skip(list.Count - MaxCouncilRuns)];
    }

    public static CfdWorkbench.Core.WingDesign.WingCouncilReport ReadCouncilReport(StudioCouncilRunRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        byte[] jsonBytes = Encoding.UTF8.GetBytes(JoinChunks(record.ReportJsonLines));
        Guard.Require(Identity.Blake3(jsonBytes) == record.ReportBlake3, "DOC-INTEGRITY");
        try
        {
            return CfdWorkbench.Core.WingDesign.WingCouncilReport.Read(jsonBytes);
        }
        catch (ContractError err) when (err.Code.StartsWith("WING-ARTIFACT-", StringComparison.Ordinal))
        {
            throw err.Reason is { } reason ? new ContractError("DOC-INTEGRITY", reason) : new ContractError("DOC-INTEGRITY");
        }
    }

    public static StudioSessionRecord FinalizeSession(StudioSessionRecord draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return draft with { ContentHash = SessionContentHash(draft) };
    }

    public static string SessionContentHash(StudioSessionRecord session) =>
        Blake3Jcs(Canonical(JsonSerializer.SerializeToElement(session, HashJsonOptions), drop: "contentHash"));

    public static bool VerifySessionHash(StudioSessionRecord session)
    {
        try { return session.ContentHash == SessionContentHash(session); }
        catch (ContractError) { return false; }
    }

    /// <summary>
    /// Structural, chunk-size, referential, and BLAKE3 integrity checks shared by <c>NativeProject.Check</c>
    /// and <see cref="AuthoringSession.RecordStudioSession"/>.
    /// </summary>
    internal static void CheckStore(
        StudioSessionRecord session,
        Func<string, bool> acceptedExists,
        Func<string, string?> acceptedSurfaceHash)
    {
        if (session is null || session.FoilReqs is null || session.SimReqs is null || session.Turns is null || session.ProofFacts is null)
            throw new ContractError("DOC-SCHEMA");
        NativeProject.Uuid(session.SessionId);
        Guard.Require(!string.IsNullOrWhiteSpace(session.Title) && Encoding.UTF8.GetByteCount(session.Title) <= 512, "DOC-SCHEMA");
        int decisionCount = session.Decisions?.Count ?? 0;
        int auditCount = session.AuditEntries?.Count ?? 0;
        int councilRunCount = session.CouncilRuns?.Count ?? 0;
        Guard.Require(session.FoilReqs.Count + session.SimReqs.Count + session.Turns.Count + session.ProofFacts.Count + decisionCount + auditCount + councilRunCount > 0, "DOC-SCHEMA");
        Guard.Require(session.FoilReqs.Count <= MaxSpecs && session.SimReqs.Count <= MaxSpecs &&
                      session.Turns.Count <= MaxTurns && session.ProofFacts.Count <= MaxProofFacts &&
                      decisionCount <= MaxDecisions && auditCount <= MaxAuditEntries &&
                      councilRunCount <= MaxCouncilRuns, "DOC-SCHEMA");
        RequireHash(session.ContentHash);
        Guard.Require(VerifySessionHash(session), "DOC-INTEGRITY");

        var foilReqIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var req in session.FoilReqs)
        {
            Guard.Require(req is not null, "DOC-SCHEMA");
            NativeProject.Uuid(req!.ReqVersionId);
            Guard.Require(foilReqIds.Add(req.ReqVersionId), "DOC-REFERENCE");
            if (req.ParentReqVersionId is not null)
                Guard.Require(foilReqIds.Contains(req.ParentReqVersionId), "DOC-REFERENCE");
            CheckChunks(req.DslLines);
            RequireHash(req.ContentHash);
            var parsed = FoilReq2Parser.Parse(JoinChunks(req.DslLines));
            Guard.Require(parsed.IsValid && parsed.Document is not null, "DOC-SCHEMA");
            Guard.Require(FoilReq2Serializer.ComputeContentHash(parsed.Document!) == req.ContentHash, "DOC-INTEGRITY");
        }

        var simReqById = new Dictionary<string, SimReqVersionRecord>(StringComparer.Ordinal);
        foreach (var sim in session.SimReqs)
        {
            Guard.Require(sim is not null, "DOC-SCHEMA");
            NativeProject.Uuid(sim!.SimReqId);
            Guard.Require(simReqById.TryAdd(sim.SimReqId, sim), "DOC-REFERENCE");
            RequireHash(sim.TargetSurfaceHash);
            CheckChunks(sim.DslLines);
            RequireHash(sim.ContentHash);
            var parsed = SimReqParser.Parse(JoinChunks(sim.DslLines));
            Guard.Require(parsed.IsValid && parsed.Document is not null, "DOC-SCHEMA");
            Guard.Require(SimReqSerializer.ComputeContentHash(parsed.Document!) == sim.ContentHash, "DOC-INTEGRITY");
            Guard.Require(parsed.Document!.Target.SurfaceHash == sim.TargetSurfaceHash, "DOC-INTEGRITY");
        }

        var turnIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var turn in session.Turns)
        {
            Guard.Require(turn is not null, "DOC-SCHEMA");
            NativeProject.Uuid(turn!.TurnId);
            Guard.Require(turnIds.Add(turn.TurnId), "DOC-REFERENCE");
            Guard.Require(!string.IsNullOrWhiteSpace(turn.Kind), "DOC-SCHEMA");
            if (turn.ReqVersionId is not null) Guard.Require(foilReqIds.Contains(turn.ReqVersionId), "DOC-REFERENCE");
            if (turn.SimReqId is not null) Guard.Require(simReqById.ContainsKey(turn.SimReqId), "DOC-REFERENCE");
            if (turn.AcceptedId is not null)
            {
                NativeProject.Uuid(turn.AcceptedId);
                Guard.Require(acceptedExists(turn.AcceptedId), "DOC-REFERENCE");
                if (turn.SurfaceHash is not null)
                    Guard.Require(acceptedSurfaceHash(turn.AcceptedId) == turn.SurfaceHash, "DOC-REFERENCE");
            }
            else if (turn.SurfaceHash is not null)
            {
                RequireHash(turn.SurfaceHash);
            }
            if (turn.ReceiptSummary is not null)
                Guard.Require(Encoding.UTF8.GetByteCount(turn.ReceiptSummary) <= MaxRawChunkUtf8Bytes, "DOC-SIZE");
            CheckChunks(turn.BodyLines);
        }

        var factIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fact in session.ProofFacts)
        {
            Guard.Require(fact is not null, "DOC-SCHEMA");
            NativeProject.Uuid(fact!.FactId);
            Guard.Require(factIds.Add(fact.FactId), "DOC-REFERENCE");
            Guard.Require(StudioProofGateIds.Ordered.Contains(fact.GateId, StringComparer.Ordinal), "DOC-SCHEMA");
            Guard.Require(!string.IsNullOrWhiteSpace(fact.Summary) && Encoding.UTF8.GetByteCount(fact.Summary) <= MaxRawChunkUtf8Bytes, "DOC-SIZE");
            if (fact.ReqVersionId is not null) Guard.Require(foilReqIds.Contains(fact.ReqVersionId), "DOC-REFERENCE");
            SimReqVersionRecord? linkedSim = null;
            if (fact.SimReqId is not null)
                Guard.Require(simReqById.TryGetValue(fact.SimReqId, out linkedSim), "DOC-REFERENCE");
            if (fact.AcceptedId is not null)
            {
                NativeProject.Uuid(fact.AcceptedId);
                Guard.Require(acceptedExists(fact.AcceptedId), "DOC-REFERENCE");
                if (fact.SurfaceHash is not null)
                    Guard.Require(acceptedSurfaceHash(fact.AcceptedId) == fact.SurfaceHash, "DOC-REFERENCE");
            }
            if (fact.SurfaceHash is not null)
            {
                RequireHash(fact.SurfaceHash);
                if (linkedSim is not null)
                    Guard.Require(linkedSim.TargetSurfaceHash == fact.SurfaceHash, "DOC-REFERENCE");
            }
            if (fact.BundleHash is not null) RequireHash(fact.BundleHash);
        }

        if (session.Decisions is not null)
        {
            var decIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var dec in session.Decisions)
            {
                Guard.Require(dec is not null, "DOC-SCHEMA");
                NativeProject.Uuid(dec!.DecisionId);
                Guard.Require(decIds.Add(dec.DecisionId), "DOC-REFERENCE");
                Guard.Require(!string.IsNullOrWhiteSpace(dec.DecisionKind) && Encoding.UTF8.GetByteCount(dec.DecisionKind) <= 128, "DOC-SCHEMA");
                Guard.Require(!string.IsNullOrWhiteSpace(dec.Outcome) && Encoding.UTF8.GetByteCount(dec.Outcome) <= 128, "DOC-SCHEMA");
                CheckChunks(dec.PromptLines);
                CheckChunks(dec.RationaleLines);
                if (dec.AcceptedId is not null)
                {
                    NativeProject.Uuid(dec.AcceptedId);
                    Guard.Require(acceptedExists(dec.AcceptedId), "DOC-REFERENCE");
                    if (dec.SurfaceHash is not null)
                        Guard.Require(acceptedSurfaceHash(dec.AcceptedId) == dec.SurfaceHash, "DOC-REFERENCE");
                }
                else if (dec.SurfaceHash is not null)
                {
                    RequireHash(dec.SurfaceHash);
                }
                if (dec.StandingVetoes is not null) CheckChunks(dec.StandingVetoes);
                if (dec.AppliedRepairs is not null) CheckChunks(dec.AppliedRepairs);
                if (dec.ParticipatingProviders is not null) CheckChunks(dec.ParticipatingProviders);
            }
        }

        if (session.AuditEntries is not null)
        {
            var audIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var aud in session.AuditEntries)
            {
                Guard.Require(aud is not null, "DOC-SCHEMA");
                NativeProject.Uuid(aud!.EventId);
                Guard.Require(audIds.Add(aud.EventId), "DOC-REFERENCE");
                Guard.Require(!string.IsNullOrWhiteSpace(aud.SessionId) && Encoding.UTF8.GetByteCount(aud.SessionId) <= 128, "DOC-SCHEMA");
                Guard.Require(!string.IsNullOrWhiteSpace(aud.Area) && Encoding.UTF8.GetByteCount(aud.Area) <= 128, "DOC-SCHEMA");
                Guard.Require(!string.IsNullOrWhiteSpace(aud.Action) && Encoding.UTF8.GetByteCount(aud.Action) <= 128, "DOC-SCHEMA");
                Guard.Require(!string.IsNullOrWhiteSpace(aud.Outcome) && Encoding.UTF8.GetByteCount(aud.Outcome) <= 128, "DOC-SCHEMA");
                CheckChunks(aud.SummaryLines);
                if (aud.PromptOrCommandLines is not null) CheckChunks(aud.PromptOrCommandLines);
                if (aud.Findings is not null) CheckChunks(aud.Findings);
                if (aud.AcceptedId is not null)
                {
                    NativeProject.Uuid(aud.AcceptedId);
                    Guard.Require(acceptedExists(aud.AcceptedId), "DOC-REFERENCE");
                    if (aud.SurfaceHash is not null)
                        Guard.Require(acceptedSurfaceHash(aud.AcceptedId) == aud.SurfaceHash, "DOC-REFERENCE");
                }
                else if (aud.SurfaceHash is not null)
                {
                    RequireHash(aud.SurfaceHash);
                }
            }
        }

        if (session.CouncilRuns is not null)
        {
            var runIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var run in session.CouncilRuns)
            {
                Guard.Require(run is not null, "DOC-SCHEMA");
                Guard.Require(!string.IsNullOrWhiteSpace(run!.RunId) && Encoding.UTF8.GetByteCount(run.RunId) <= 128, "DOC-SCHEMA");
                Guard.Require(runIds.Add(run.RunId), "DOC-REFERENCE");
                CheckChunks(run.CommandLines);
                CheckChunks(run.ReportJsonLines);
                RequireHash(run.ReportBlake3);
                if (run.TurnId is not null)
                    NativeProject.Uuid(run.TurnId);
                if (run.OfflineBaselineSummary is not null)
                    Guard.Require(Encoding.UTF8.GetByteCount(run.OfflineBaselineSummary) <= MaxRawChunkUtf8Bytes, "DOC-SIZE");
                _ = ReadCouncilReport(run);
            }
        }
    }

    private static void CheckChunks(IReadOnlyList<string> chunks)
    {
        Guard.Require(chunks is not null, "DOC-SCHEMA");
        foreach (string chunk in chunks!)
            Guard.Require(chunk is not null && Encoding.UTF8.GetByteCount(chunk) <= MaxRawChunkUtf8Bytes, "DOC-SIZE");
    }

    private static int EstimateJsonEscapedBytes(Rune rune)
    {
        int v = rune.Value;
        if (v is '"' or '\\' or '\b' or '\f' or '\n' or '\r' or '\t') return 2;
        if (v < 0x20 || v is '<' or '>' or '&' or '\'' or '+') return 6;
        if (v > 0x7F) return v <= 0xFFFF ? 6 : 12;
        return 1;
    }

    private static void RequireHash(string? hash) =>
        Guard.Require(hash is not null && Hex64.IsMatch(hash), "DOC-INTEGRITY");

    private static string Blake3Jcs(object? canonical) =>
        Identity.Blake3(Encoding.UTF8.GetBytes(Jcs.Write(canonical)));

    private static object? Canonical(JsonElement element, string? drop) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().Where(member => member.Name != drop)
            .ToDictionary(member => member.Name, member => Canonical(member.Value, null), StringComparer.Ordinal) as IDictionary<string, object?>,
        JsonValueKind.Array => element.EnumerateArray().Select(item => Canonical(item, null)).ToList(),
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => element.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null
    };
}

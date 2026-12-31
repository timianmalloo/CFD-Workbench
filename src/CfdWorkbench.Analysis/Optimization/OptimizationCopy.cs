using System.Globalization;

namespace CfdWorkbench.Analysis.Optimization;

/// <summary>
/// LAB-01-compliant user-facing strings and exact Spec A5.9 fixed refusal strings for Area 4 Optimization.
/// Zero forbidden claims ("cavitation-free", "ventilation-safe", "validated", "optimized", "best", "recommended", "certified").
/// </summary>
public static class OptimizationCopy
{
    // Exact Spec A5.9 fixed refusal strings (docs/specs/cfd-workbench-v1.md §A5.9, XS-02).
    public const string SinglePointRefusal =
        "Single-point optimization fills the design to one condition and degrades the others (Drela 1998; Garg 2017) — add at least a second operating point or accept the multipoint default";

    public const string FrozenThicknessRefusal =
        "Thickness is frozen until a structural proxy row or the Beam tier exists — without one, thickness collapses to the floor (Garg 2017)";

    public const string UndersampledAdvisory =
        "Advisory (optimize.undersampled): fewer than 1 operating point per 8 free variables (Drela's rule, Inferred).";

    public const string CavitationAreaBasis =
        "Inferred on the 2D strip-Cp basis; spike Q-A_cav";

    public const string StructureNotAssessed = "Structure: not assessed."; // COPY-2160

    /// <summary>A record made before one Ncrit alone refused a point: its order of designs mixes two drags.</summary>
    public static string OneNcritStatement(int designs) =>
        $"Not comparable: in {designs} of these designs the drag at one point is known at one Ncrit only, so the order of the designs is not reliable. Run the optimization again."; // COPY-2386

    public const string StiffnessScreenNotRecorded =
        "Stiffness screen: not recorded for this run. This record does not show whether its designs were compared with the starting wing for bending at the tip."; // COPY-2164

    public const string StiffnessScreenStatement =
        "Stiffness screen: a design that bends more at the tip than the starting wing under the same fixed load is not returned (beam estimate, solid section). The starting wing itself is not judged."; // COPY-2161

    public const string StiffnessLimitRangeRefusal =
        "The stiffness limit is a tip deflection in percent of the semispan. Enter a number above 0, or leave it empty."; // COPY-2170

    public const string StiffnessRuleMissingRefusal =
        "This optimization was queued by an older version and does not record its stiffness rule. Queue it again as a new optimization to run it."; // COPY-2179

    private const string ThinnerSections = "Individual sections may become thinner even when tip deflection stays unchanged."; // COPY-2177

    private const string StatedLimitBasis = "beam estimate: solid section, standard unidirectional carbon, a fixed load of";

    /// <summary>What a stored record shows of the stiffness screen, and that structure is not assessed.</summary>
    public static string ScreenStatement(Core.OptimizationExperiment record, Func<string, byte[]?>? sourceOf = null) => Statement([], record, sourceOf);

    /// <summary>What a stored record did and did not judge: the tier's own statement, the stiffness screen, and that structure is not
    /// assessed. No sentence stands twice.</summary>
    public static string RecordStatement(Core.OptimizationExperiment record, Func<string, byte[]?>? sourceOf = null) => Statement(NotJudged(record), record, sourceOf);

    private static string Statement(IReadOnlyList<string> notJudged, Core.OptimizationExperiment record, Func<string, byte[]?>? sourceOf)
    {
        var reading = StiffnessScreen.Read(record);
        string? screen = reading.State switch
        {
            StiffnessScreenState.RelativeFloor => StiffnessScreenStatement,
            StiffnessScreenState.StatedLimit when StiffnessScreen.IsOfAnotherWing(reading.Stored!) => StiffnessBasisRefusal(reading.Stored!),
            StiffnessScreenState.StatedLimit => StatedLimitStatement(reading.Stored!.MaxTipDeflectionPercentSemispan!.Value,
                StiffnessScreen.LoadN(record.Definition.OperatingPoints), StiffnessScreen.StartPercent(record, sourceOf)),
            StiffnessScreenState.NotRecorded => StiffnessScreenNotRecorded,
            _ => null
        };
        return string.Join(" ", notJudged.Append(screen).Append(StructureNotAssessed).Where(sentence => sentence is not null).Distinct());
    }

    internal static string StatedLimitStatement(double limit, double loadN, double? start) =>
        $"Stiffness limit: a design that bends more than {Number(limit)} % of the semispan at the tip is not returned ({StatedLimitBasis} {Load(loadN)} N spread as an ellipse). " +
        (start is { } s ? $"The starting wing bends {StartingWing(s, limit)} % in the same estimate. " : "The starting wing's value in this estimate is not recorded. ") +
        "A person gave this limit for the run; the tool did not choose it and does not judge it. It replaces the comparison with the starting wing, so a design may bend more than the starting wing. A high limit may exclude no design. " + ThinnerSections; // COPY-2165

    /// <summary>The refusal of a starting wing that the stiffness sizing cannot size.</summary>
    public static string StartingWingNotSizedRefusal(string sizingCode, bool limitStated) => limitStated
        ? $"The starting wing cannot be sized for stiffness ({sizingCode}), so your limit cannot be checked. Clear the limit and free only twist and dihedral, or start from a wing that can be sized." // COPY-2169
        : $"The starting wing cannot be sized for stiffness ({sizingCode}), so no design can be compared with it. Free only twist and dihedral, or start from a wing that can be sized."; // COPY-2168

    public static string StartingWingOverLimitRefusal(double start, double limit, double loadN) =>
        $"The starting wing bends {StartingWing(start, limit)} % of the semispan at the tip, more than the limit you set, {Number(limit)} % ({StatedLimitBasis} {Load(loadN)} N spread as an ellipse). " +
        "The run did not start. Change or clear the limit, or start from a wing that bends less."; // COPY-2167

    public static string StiffnessBasisRefusal(Core.OptimizationStiffnessRule rule) =>
        $"This optimization states its stiffness limit for {rule.Construction} in {rule.LaminateId}. This version sizes only {StiffnessScreen.Construction} in {StiffnessScreen.LaminateId}, so it does not run it."; // COPY-2180

    /// <summary>What the setup says once a valid limit is stated and the starting wing passes it.</summary>
    internal static string LimitPreviewStatement(double start, double limit, bool thicknessFree) =>
        $"The starting wing bends {StartingWing(start, limit)} % in this estimate; your limit is {Number(limit)} %. A design may bend up to the limit." + // COPY-2175
        (thicknessFree
            ? " Thickness is free. Under this limit it may fall to its floor." + // COPY-2176
              " " + ThinnerSections
            : "");

    /// <summary>The count of refused designs in words; null when the record does not show that a screen ran.</summary>
    public static string? StiffnessRefusalStatement(Core.OptimizationExperiment record) => StiffnessScreen.Count(record) is not { } count ? null
        : $"Refused for stiffness: {count.OverRule} bent more at the tip than {(StiffnessScreen.Read(record).State == StiffnessScreenState.StatedLimit ? "the stated limit" : "the starting wing")}; {count.NotSized} could not be sized."; // COPY-2171, COPY-2172

    // Rounded up, so that the value typed back as a limit admits the wing; with more decimals when two would put a passing wing over its limit.
    private static string StartingWing(double percent, double limit)
    {
        if (percent is not (>= 0 and < 1e9)) return Number(percent);
        for (int decimals = 2; decimals <= 12; decimals++)
        {
            decimal scale = (decimal)Math.Pow(10, decimals);
            decimal shown = Math.Ceiling((decimal)percent * scale) / scale;
            if ((double)shown < percent) shown += 1 / scale;
            if (percent > limit || (double)shown <= limit) return shown.ToString("0.00##########", CultureInfo.InvariantCulture);
        }
        return Number(percent);
    }

    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static string Load(double newtons) => newtons.ToString("0.##", CultureInfo.InvariantCulture);

    public const string FooterNote =
        "Local search evaluates VLM + strip or Estimator candidates in process; no candidate modifies accepted geometry until you select Accept into CAD.";

    public const string EmptyStateText =
        "Define a multipoint objective, design-variable bounds, and constraints to explore local foil candidates without external solvers.";

    public const string NoCandidatesText =
        "Queue and run a local search to populate the two-objective Pareto frontier, parallel coordinates, and candidate provenance cards.";

    public const string AcceptHintText =
        "Accept into CAD creates one undoable Design revision from the selected candidate's checked FoilDSL source.";

    public const string VlmEnvelopeNote =
        "Tier: VLM + strip (local · in-process, gradient-free pattern search). Omissions: free-surface waves, ventilation, tip-vortex roll-up, junction/mast drag, and the wing's deflection under load (the flow sees a rigid wing)."; // COPY-2162

    public const string EstimatorEnvelopeNote =
        "Tier: Estimator (local · in-process, e = 1 induced-drag screening). Omissions: profile drag, transition, strip Cp / cavitation area, pitching moment, and the wing's deflection under load (the flow sees a rigid wing)."; // COPY-2163

    public const string StallNeedsStripsRefusal =
        "A stall margin is checked on each strip of the wing, and the Estimator has none. Choose VLM + strip or remove the stall margin."; // COPY-1160

    public const string StallUnsourcedRefusal =
        "A stall margin needs a measured maximum lift for every section of the wing. Only NACA 0012 has one here (NACA Report 586). Remove the stall margin to continue."; // COPY-1161

    public const string StallMarginRangeRefusal =
        "The stall margin is a fraction of the maximum lift: from 0 to less than 1."; // COPY-1162

    public const string BendingNeedsStripsRefusal =
        "A bending limit you set is checked on the wing's strips, and the Estimator has none. Choose VLM + strip or remove the bending limit."; // COPY-1163

    public const string BendingNotJudgedStatement =
        "The bending limit is not judged in the Estimator tier, which has no strips: a design it keeps may bend the root more than the starting wing."; // COPY-1164

    public const string ThicknessNotHeldStatement =
        "Thickness is free. A design that bends more at the tip than the starting wing under the same load is not returned (beam estimate, solid section). Thickness at one station may still fall to its floor. Root bending and strength are not judged here."; // COPY-1165

    /// <summary>Ruling 334 T3-4: what the Estimator does not judge while a bending limit is on; null otherwise. Ruling 338 (b): with
    /// thickness free, the frozen-thickness rule rests on that unjudged limit, and the statement says what holds it instead. COPY-1165 says
    /// that softer designs are not returned, so it stands only where the record shows that they were compared.</summary>
    public static string? NotJudgedStatement(Core.OptimizationExperiment record) => Sentences(NotJudged(record));

    /// <summary>The same for a setup that is not stored yet.</summary>
    internal static string? NotJudgedStatement(string tier, IReadOnlyList<Core.OptimizationConstraintRow> constraints,
        IReadOnlyList<Core.OptimizationVariable> variables, Core.OptimizationStiffnessRule? rule) =>
        Sentences(NotJudged(tier, constraints, variables, StiffnessScreen.StateOf(rule), rule?.MaxTipDeflectionPercentSemispan));

    /// <summary>The same for the stored text of a candidate: it names a stated limit and never its value, whose one home is the rule.</summary>
    internal static string? StoredNotJudgedStatement(Core.OptimizationDefinition definition) =>
        Sentences(NotJudged(definition.Tier, definition.Constraints, definition.Variables, StiffnessScreen.StateOf(definition.StiffnessRule), null));

    private static string? Sentences(IReadOnlyList<string> sentences) => sentences.Count == 0 ? null : string.Join(" ", sentences);

    private static IReadOnlyList<string> NotJudged(Core.OptimizationExperiment record)
    {
        var reading = StiffnessScreen.Read(record);
        var sentences = NotJudged(record.Definition.Tier, record.Definition.Constraints, record.Definition.Variables, reading.State, reading.Stored?.MaxTipDeflectionPercentSemispan);
        return sentences.Count > 1 && reading.Stored is { } rule && StiffnessScreen.IsOfAnotherWing(rule) ? [sentences[0], StiffnessBasisRefusal(rule)] : sentences;
    }

    private static IReadOnlyList<string> NotJudged(string tier, IReadOnlyList<Core.OptimizationConstraintRow> constraints,
        IReadOnlyList<Core.OptimizationVariable> variables, StiffnessScreenState state, double? limit)
    {
        if (tier != Core.SweepRecords.TierEstimator || !constraints.Any(OptimizationValidator.IsBendingRow)) return [];
        if (!OptimizationValidator.IsThicknessFree(variables)) return [BendingNotJudgedStatement];
        return [BendingNotJudgedStatement, state switch
        {
            StiffnessScreenState.RelativeFloor => ThicknessNotHeldStatement,
            StiffnessScreenState.StatedLimit => $"Thickness is free. A design that bends more at the tip than the stated limit{(limit is { } l ? $" of {Number(l)} % of the semispan" : "")} is not returned (beam estimate, solid section, standard unidirectional carbon). It may bend more than the starting wing. Thickness at one station may still fall to its floor. Root bending and strength are not judged here.", // COPY-2166, COPY-2178
            _ => StiffnessScreenNotRecorded
        }];
    }

    public static string DepthUnsetCavitationNote =>
        "Reference depth h_ref is unset — free surface not modelled; cavitation area A_cav and V_cav,min read Unavailable.";

    public static string RunningProgress(int done, int budget, int feasible, string? notJudged = null) =>
        notJudged is null
            ? $"Evaluating candidate {done} / {budget} ({feasible} feasible)…"
            : $"Evaluating candidate {done} / {budget} ({feasible} feasible)… {notJudged}";

    public static string TerminationLabel(string reason) => reason switch
    {
        "converged" => "Converged (step floor reached)",
        "budget-exhausted" => "Evaluation budget reached",
        "wall-budget-exhausted" => "Wall-time budget reached",
        "cancelled" => "Cancelled by user (partial results kept)",
        "doc-size" => "Stopped at 32 MB document limit",
        OptimizationEngine.StartingWingFailsReason => "Stopped: the starting wing fails a point or a limit, so no design can be compared with it",
        _ => reason
    };

    public static string LadderRungLabel(string rung) => rung switch
    {
        // FR-224: the stored older value names the same check, so it reads the same; no COMMIT-01 rung was earned by it.
        Core.OptimizationRecords.LadderRungVlmStripSearched or Core.OptimizationRecords.LadderRungVlmCheckedStored =>
            "vlm-strip-searched (by the search itself; not re-checked)", // COPY-2150
        Core.OptimizationRecords.LadderRungSurrogateCandidate => "surrogate-candidate (COMMIT-01 rung 1)",
        _ => rung
    };
}

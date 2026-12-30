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

    public const string StiffnessScreenNotRecorded =
        "Stiffness screen: not recorded for this run. This record does not show whether its designs were compared with the starting wing for bending at the tip."; // COPY-2164

    public const string StiffnessScreenStatement =
        "Stiffness screen: a design that bends more at the tip than the starting wing under the same fixed load is not returned (beam estimate, solid section). The starting wing itself is not judged."; // COPY-2161

    /// <summary>What a result says it did and did not judge: the tier's own statement, the stiffness screen when it ran, and that
    /// structure is not assessed.</summary>
    public static string ResultStatement(IEnumerable<Core.OptimizationVariable> variables, string? notJudged = null) =>
        string.Join(" ", new[] { notJudged, OptimizationValidator.IsStiffnessScreened(variables) ? StiffnessScreenStatement : null, StructureNotAssessed }
            .Where(statement => statement is not null));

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

    /// <summary>Ruling 334 T3-4: the statement an Estimator setup or result carries while a bending limit is on; null otherwise.
    /// Ruling 338 (b): with thickness free, the frozen-thickness rule rests on that unjudged limit, and the statement says so too.</summary>
    public static string? NotJudgedStatement(string tier, IEnumerable<Core.OptimizationConstraintRow> constraints, IEnumerable<Core.OptimizationVariable> variables)
    {
        if (tier != Core.SweepRecords.TierEstimator || !constraints.Any(OptimizationValidator.IsBendingRow)) return null;
        bool thicknessFree = variables.Any(v => !v.Frozen && v.Channel == "thickness");
        return thicknessFree ? $"{BendingNotJudgedStatement} {ThicknessNotHeldStatement}" : BendingNotJudgedStatement;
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

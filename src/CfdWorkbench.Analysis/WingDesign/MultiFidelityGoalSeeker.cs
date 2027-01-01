using System.Diagnostics;
using System.Globalization;
using System.Text;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Analysis.Optimization;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

public sealed record WingGoalSeekRequest(
    WingDesignBrief Brief,
    WingStrategyReport Strategy,
    int MaxEvalsPerArchetype = 8,
    int WallBudgetSeconds = 300,
    int Seed = 42,
    bool UnfreezeThickness = false,
    double? MaxDeflectionPercentSpan = null,
    string LaminateId = "ud-sm-carbon-135")
{
    /// <summary>
    /// The one switch for Ruling 426 D1. A stated speed that is too low for steady flight does not bar the wing: it is kept as not
    /// met, and the wing is measured from the lowest speed at which it trims. A speed that was stated as a limit still bars. A drag
    /// above the range of the section data is named and does not bar (Ruling 417). Off for the council, which has its own rules.
    /// </summary>
    public bool OfferWithUnmetSpeed { get; init; }

    /// <summary>One or two more speeds for every wing, so that two speeds have a drag. Set by the run itself.</summary>
    internal IReadOnlyList<double> AddedSpeedsKn { get; init; } = [];
}

/// <summary>One completed trial, without geometry or a Pareto rank. Partial results cannot be promoted.</summary>
public sealed record WingTrial(string CandidateSlug, int Number, double? WeightedDragN, string? RefusalReason);

/// <summary>A tier transition or one completed evaluation across all archetypes.</summary>
public sealed record WingGoalSeekProgress(int Tier, int Completed, int Budget, TimeSpan Elapsed, WingTrial? Evaluation);

/// <summary>
/// Multi-fidelity Tier-1 + Tier-2 Pareto goal-seeker (<c>FR-150</c>, <c>FR-152</c>, <c>D-W2..D-W5</c>).
/// Drives inner LHS + Hooke-Jeeves directly over <see cref="FoilSource.PatchControlValues"/>,
/// evaluates <see cref="ProductWingMethod"/> + <see cref="OperatingSearch.FindAlpha"/> at <c>Ncrit = {2, 4}</c>,
/// <see cref="Cavitation"/>, <see cref="StiffnessSizingEngine"/>, <see cref="Tier2ProxyCalculator"/>, and
/// <see cref="ExploitationGuard"/>, and ranks non-dominated Pareto leaders by absolute physical <c>WeightedDragN</c>.
/// </summary>
public sealed class MultiFidelityGoalSeeker
{
    private const double FindAlphaLowerDeg = StudioSolvePlan.MinHoldAlphaDeg;
    private const double FindAlphaUpperDeg = StudioSolvePlan.MaxHoldAlphaDeg;
    private const double StepFloor = 1e-3;
    private const int CavPanelCount = PanelMethod.DefaultPanelCount;
    private static readonly double[] CavEtas = [0.0, 0.25, 0.50, 0.75, 0.92];

    private readonly IWingMethod method;
    /// <summary>The same method on twice the strips, for the wings that a search leaves. Null for a method that is given from outside.</summary>
    private readonly MultiFidelityGoalSeeker? doubled;
    private readonly Section2dEvaluator sectionEvaluator;
    private readonly Tier1StationScreener tier1Screener;

    /// <summary>
    /// The inner search over twist, sweep and thickness. No product path sets it (Ruling 440): the recipe is measured and offered. Its own checks
    /// and the measurement over the disciplines reach it.
    /// </summary>
    // simplify: kept until that measurement is read. No gain above the grid floor: it is deleted with its checks. A gain: it goes back to the Owner.
    internal bool SearchesBeyondTheRecipe { get; init; }

    public MultiFidelityGoalSeeker(IWingMethod? method = null, Section2dEvaluator? sectionEvaluator = null)
    {
        if (method is null) doubled = new MultiFidelityGoalSeeker(CreateTier2Method(2 * Tier2Strips), sectionEvaluator);
        this.method = method ?? CreateDefaultTier2Method();
        this.sectionEvaluator = sectionEvaluator ?? new Section2dEvaluator();
        this.tier1Screener = new Tier1StationScreener(this.sectionEvaluator);
    }

    internal const int Tier2Strips = 24;
    public static IWingMethod CreateDefaultTier2Method() => CreateTier2Method(Tier2Strips);
    internal static IWingMethod CreateTier2Method(int stripsPerHalf) => new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = stripsPerHalf, NChord = 3 }));

    /// <summary>
    /// How far the mean drag of one wing may move when the strips are doubled. The recipes before a search move by at most 3.02 %
    /// (fifteen recipes of five disciplines, 2026-12-31), and the limit was written down before a searched wing was held against it.
    /// </summary>
    internal const double MostChangeOnDoubledStrips = 0.031;

    /// <summary>
    /// A gain that comes from the lattice goes with it (Ruling 434). The wing must have less drag than its recipe on both lattices, each time by
    /// more than its own drag moves between the two, which is what is known of its uncertainty.
    /// </summary>
    internal static bool GainHolds(double recipe, double found, double recipeDoubled, double foundDoubled) =>
        Math.Min(recipe - found, recipeDoubled - foundDoubled) > Math.Abs(foundDoubled - found) && Math.Abs(foundDoubled / found - 1) <= MostChangeOnDoubledStrips;

    private bool HoldsOnDoubledStrips(InnerEvaluation recipe, InnerEvaluation found, WingGoalSeekRequest request, CancellationToken cancellation)
    {
        var (planned, own) = (doubled!.EvaluateCandidateVector(0, recipe.PatchedBytes!, [], [], request, cancellation), doubled.EvaluateCandidateVector(0, found.PatchedBytes!, [], [], request, cancellation));
        if (!planned.Feasible || !own.Feasible) return false;
        double[] common = [.. new[] { recipe, found, planned, own }.Select(e => (IEnumerable<double>)e.DragBySpeed!.Keys).Aggregate((a, b) => a.Intersect(b))];
        return common.Length > 0 && GainHolds(Compared(recipe, common), Compared(found, common), Compared(planned, common), Compared(own, common));
    }

    /// <summary>One smooth change of the shape. Its value is the change at the last point; each point takes its share of it.</summary>
    private sealed record InnerVariable(IReadOnlyList<(string Channel, string VertexId, double Own, double Share)> Moves, double LowerBound, double UpperBound);

    private sealed record InnerEvaluation(
        int EvaluationIndex,
        double[] Vector,
        byte[]? PatchedBytes,
        string? SourceBlake3,
        string? SurfaceHash,
        bool Feasible,
        string? RefusalCode,
        string? RefusalReason,
        double WeightedDragN,
        double WeightedDragNcrit2N,
        double WeightedDragNcrit4N,
        double EffectiveDragWithTrimN,
        double? CriticalCavitationSpeedKn,
        double? MaxDeflectionPercentSpan,
        Tier2ProxyMetrics Proxies,
        ExploitationGuardVerdict GuardVerdict,
        IReadOnlyList<WingSpeedCavitation>? SpeedCavitation,
        IReadOnlyList<WingSpeedNote>? SpeedNotes = null,
        double? LowestSteadySpeedKn = null,
        IReadOnlyDictionary<double, (double Ncrit2, double Ncrit4)>? DragBySpeed = null,
        (double LowKn, double HighKn)? DragRangeKn = null,
        WingTipStrips? TipStrips = null,
        double? NoDragAtLowestStatedKn = null,
        WingLoadSpeed? LowestSpeed = null);

    private sealed record ArchetypeSearchOutcome(
        int ArchetypeIndex,
        WingStrategyCandidateRecord StrategyCandidate,
        IReadOnlyList<Tier1StationScreenResult> Tier1Screens,
        InnerEvaluation Best,
        bool WallBudgetHit);

    /// <param name="progress">Optional synchronous observer. Calls are serialized across search workers.</param>
    public WingGoalSeekReport Run(WingGoalSeekRequest request, CancellationToken cancellation = default,
        Action<WingGoalSeekProgress>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        var brief = request.Brief ?? throw new ContractError("WING-BRIEF-INVALID", "Design brief is required.");
        var strategy = request.Strategy ?? throw new ContractError("WING-STRATEGY-INVALID", "Wing strategy is required.");

        if (brief.OperatingTargets.Count < 2)
            throw new ContractError("WING-GOALSEEK-MULTIPOINT-REQUIRED", AssistantValidators.SinglePointOptimizeRefusal);

        if (request.UnfreezeThickness && (!request.MaxDeflectionPercentSpan.HasValue ||
            !double.IsFinite(request.MaxDeflectionPercentSpan.Value) || request.MaxDeflectionPercentSpan.Value <= 0.0))
        {
            throw new ContractError("WING-STIFFNESS-REQUIRED", AssistantValidators.UnfrozenThicknessRefusal);
        }

        if (request.UnfreezeThickness)
            _ = StiffnessLaminates.GetLaminate(request.LaminateId);

        if (request.MaxEvalsPerArchetype < 1 || request.MaxEvalsPerArchetype > 500)
            throw new ContractError("WING-GOALSEEK-INVALID", "MaxEvalsPerArchetype must be between 1 and 500.");
        if (request.WallBudgetSeconds < 1 || request.WallBudgetSeconds > 3600)
            throw new ContractError("WING-GOALSEEK-INVALID", "WallBudgetSeconds must be between 1 and 3600.");
        if (strategy.Candidates.Count == 0)
            throw new ContractError("WING-STRATEGY-INVALID", "Strategy contains no wing candidates.");

        using var activity = WingDesignTelemetry.ActivitySource.StartActivity("wing.goalseek");
        var globalSw = Stopwatch.StartNew();

        var candidates = strategy.Candidates;
        var outcomes = new ArchetypeSearchOutcome[candidates.Count];
        int totalEvalsRun = 0;
        var progressLock = new object();
        void Publish(int tier, string slug, InnerEvaluation? trial)
        {
            // Serialize only publication. Stop and the next completed trial share this boundary.
            lock (progressLock)
            {
                cancellation.ThrowIfCancellationRequested();
                if (trial != null) totalEvalsRun++;
                progress?.Invoke(new WingGoalSeekProgress(tier, totalEvalsRun,
                    candidates.Count * (SearchesBeyondTheRecipe ? request.MaxEvalsPerArchetype : 1), globalSw.Elapsed,
                    trial == null ? null : new WingTrial(slug, trial.EvaluationIndex + 1,
                        trial.Feasible ? trial.WeightedDragN : null, trial.RefusalReason)));
            }
        }

        int maxWorkers = Math.Clamp(Environment.ProcessorCount / 2, 1, candidates.Count);

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = maxWorkers,
            CancellationToken = cancellation
        };

        var asked = request.OfferWithUnmetSpeed ? request with { AddedSpeedsKn = AddedSpeeds(request, parallelOptions, cancellation) } : request;

        Parallel.For(0, candidates.Count, parallelOptions, archetypeIdx =>
        {
            cancellation.ThrowIfCancellationRequested();
            var cand = candidates[archetypeIdx];
            int archSeed = unchecked(request.Seed * 397 ^ (archetypeIdx + 1));
            var outcome = OptimizeSingleArchetype(
                archetypeIdx,
                cand,
                asked,
                archSeed,
                globalSw,
                Publish,
                cancellation);
            // About a second for each offered wing, beside the others. The verdict of the promoted wing takes it from the same place.
            outcomes[archetypeIdx] = asked.OfferWithUnmetSpeed && outcome.Best is { Feasible: true, PatchedBytes: { } wing }
                ? outcome with { Best = outcome.Best with { LowestSpeed = WingLowestSpeed.Read(wing, brief, cancellation) } } : outcome;
        });
        cancellation.ThrowIfCancellationRequested();

        bool anyWallBudget = outcomes.Any(o => o.WallBudgetHit);
        string terminationReason = anyWallBudget ? "wall-budget-exhausted" : "completed";

        var resultCandidates = BuildRankedResults(outcomes);
        int feasibleCount = resultCandidates.Count(c => c.Feasible);

        globalSw.Stop();
        WingDesignTelemetry.GoalSeekRuns.Add(1, new KeyValuePair<string, object?>("termination", terminationReason));
        WingDesignTelemetry.GoalSeekEvaluations.Add(totalEvalsRun);
        WingDesignTelemetry.GoalSeekDurationMs.Record(globalSw.Elapsed.TotalMilliseconds);
        activity?.SetTag("evaluations", totalEvalsRun);
        activity?.SetTag("feasible", feasibleCount);

        return new WingGoalSeekReport(
            SchemaVersion: resultCandidates.Any(c => c.TipStrips is not null || c.SpeedNotes?.Any(n => n.SlowTip is not null) == true) ? WingReportModels.TipStripsSchemaVersion : resultCandidates.Any(c => c.SpeedNotes is not null) ? WingReportModels.UnmetSpeedSchemaVersion : WingReportModels.CurrentSchemaVersion,
            ArtifactKind: WingReportModels.GoalSeekArtifactKind,
            VerificationStatus: WingReportModels.Unverified3dRansStatus,
            BriefBlake3: brief.BriefBlake3,
            StrategyBlake3: strategy.StrategyBlake3,
            Brief: brief,
            Seed: request.Seed,
            MaxEvalsPerArchetype: SearchesBeyondTheRecipe ? request.MaxEvalsPerArchetype : 1,
            WallBudgetSeconds: request.WallBudgetSeconds,
            TerminationReason: terminationReason,
            EvaluationsRun: totalEvalsRun,
            FeasibleCount: feasibleCount,
            RulebookVersion: DesignPrincipleRulebook.RulebookVersion,
            Candidates: resultCandidates,
            WallMs: globalSw.Elapsed.TotalMilliseconds);
    }

    /// <summary>
    /// A drag stands only where the wing lies inside the lift method and the section data. Where that leaves one of the recipes with
    /// fewer than two speeds, what is missing is added for all of them, inside what they share, so that they can be compared: one speed
    /// in the middle, or two at a quarter from its ends. They lie inside a stated range (Ruling 426 D1). Speeds that are stated one by
    /// one get none.
    /// </summary>
    private IReadOnlyList<double> AddedSpeeds(WingGoalSeekRequest request, ParallelOptions options, CancellationToken cancellation)
    {
        var brief = request.Brief;
        // Who states every speed one by one gets none. Beside one stated speed Workbench chose the others, and no wing is refused for its choice.
        if (brief.StatedSpeedsKn is { Count: > 0 } own && brief.StatedSpeedRangeKn is null && brief.OperatingTargets.All(t => own.Any(s => Math.Abs(s - t.SpeedKn) < 0.05))) return [];
        var recipes = new InnerEvaluation[request.Strategy.Candidates.Count];
        Parallel.For(0, recipes.Length, options, i =>
        {
            var wing = request.Strategy.Candidates[i];
            var (bytes, _) = WingReportModels.VerifyAndDecodeFoilDsl(wing.FoilDslBase64Chunks, wing.SourceBlake3, wing.SurfaceHash);
            recipes[i] = EvaluateCandidateVector(0, bytes, [], [], request, cancellation, seekRange: true);
        });
        var known = recipes.Where(r => r.DragRangeKn is not null).ToArray();
        if (known.All(r => r.DragBySpeed!.Count >= 2)) return [];
        double low = known.Max(r => r.DragRangeKn!.Value.LowKn), high = known.Min(r => r.DragRangeKn!.Value.HighKn);
        if (!(high - low >= 0.5)) return [];
        if (known.Any(r => r.DragBySpeed!.Count == 0)) return [Math.Round(low + 0.25 * (high - low), 1), Math.Round(low + 0.75 * (high - low), 1)];
        // A speed beside one that is measured says nothing new, so the middle below that one is taken.
        double Middle(double top) => Math.Round((low + top) / 2, 1);
        double middle = Middle(high);
        if (brief.OperatingTargets.FirstOrDefault(t => Math.Abs(t.SpeedKn - middle) < 0.5) is { } near) middle = Middle(near.SpeedKn);
        return middle >= low && !brief.OperatingTargets.Any(t => Math.Abs(t.SpeedKn - middle) < 0.05) ? [middle] : [];
    }

    private ArchetypeSearchOutcome OptimizeSingleArchetype(
        int archetypeIndex,
        WingStrategyCandidateRecord stratCand,
        WingGoalSeekRequest request,
        int archSeed,
        Stopwatch globalSw,
        Action<int, string, InnerEvaluation?> publish,
        CancellationToken cancellation)
    {
        publish(1, stratCand.CandidateSlug, null);
        var (baselineBytes, _) = WingReportModels.VerifyAndDecodeFoilDsl(
            stratCand.FoilDslBase64Chunks,
            stratCand.SourceBlake3,
            stratCand.SurfaceHash);

        var tier1Screens = tier1Screener.ScreenStations(request.Brief, stratCand, baselineBytes, cancellation);
        publish(2, stratCand.CandidateSlug, null);
        var vars = BuildSearchVariables(baselineBytes, request.UnfreezeThickness);
        double[] baselineVec = new double[vars.Count];

        int evalsRun = 0;
        bool wallBudgetHit = false;

        bool BudgetExhausted()
        {
            if (evalsRun >= request.MaxEvalsPerArchetype) return true;
            if (globalSw.Elapsed.TotalSeconds >= request.WallBudgetSeconds)
            {
                wallBudgetHit = true;
                return true;
            }
            return false;
        }

        InnerEvaluation EvalVector(double[] vec)
        {
            cancellation.ThrowIfCancellationRequested();
            InnerEvaluation trial;
            try { trial = EvaluateCandidateVector(evalsRun, baselineBytes, vec, vars, request, cancellation); }
            // A trial that moves an edge can leave no room for the rounded corners. It is one trial that fails, and no failed run.
            catch (ContractError error) when (error.Code == "DSL-TIP-CORNER-BOUNDS")
            {
                trial = InfeasibleEval(evalsRun, vec, null, null, error.Code, "The rounded tip corners do not fit the edges of this trial.");
            }
            evalsRun++;
            publish(2, stratCand.CandidateSlug, trial);
            return trial;
        }

        var baseEval = EvalVector(baselineVec);
        var bestEval = baseEval;
        double[] bestVec = baselineVec.ToArray();

        bool searching = SearchesBeyondTheRecipe && baseEval.Feasible;
        var rng = new Random(archSeed);

        // Phase 1: Deterministic seeded Latin-Hypercube exploration.
        int lhsBudget = Math.Min(Math.Max(2, vars.Count / 2 + 1), Math.Max(1, (request.MaxEvalsPerArchetype - 1) / 3));
        if (searching && vars.Count > 0 && !BudgetExhausted())
        {
            var perms = new int[vars.Count][];
            for (int d = 0; d < vars.Count; d++)
            {
                perms[d] = Enumerable.Range(0, lhsBudget).ToArray();
                for (int k = lhsBudget - 1; k > 0; k--)
                {
                    int swap = rng.Next(k + 1);
                    (perms[d][k], perms[d][swap]) = (perms[d][swap], perms[d][k]);
                }
            }

            for (int s = 0; s < lhsBudget && !BudgetExhausted(); s++)
            {
                cancellation.ThrowIfCancellationRequested();
                double[] probe = baselineVec.ToArray();
                for (int d = 0; d < vars.Count; d++)
                {
                    double u = (perms[d][s] + rng.NextDouble()) / lhsBudget;
                    probe[d] = Clamp(vars[d].LowerBound + u * (vars[d].UpperBound - vars[d].LowerBound), vars[d].LowerBound, vars[d].UpperBound);
                }
                var ev = EvalVector(probe);
                if (IsBetter(ev, bestEval))
                {
                    bestEval = ev;
                    bestVec = probe;
                }
            }
        }

        // Phase 2: Deterministic coordinate pattern search (Hooke-Jeeves).
        double stepFrac = 0.25;
        while (searching && !BudgetExhausted() && stepFrac >= StepFloor && vars.Count > 0)
        {
            cancellation.ThrowIfCancellationRequested();
            bool improved = false;
            double[] candidateVec = bestVec.ToArray();

            for (int d = 0; d < vars.Count; d++)
            {
                if (BudgetExhausted()) break;
                cancellation.ThrowIfCancellationRequested();
                var vdef = vars[d];
                double delta = (vdef.UpperBound - vdef.LowerBound) * stepFrac;
                if (!(delta > 1e-9)) continue;

                double orig = candidateVec[d];
                double bestAxisVal = orig;
                foreach (double dir in new[] { 1.0, -1.0 })
                {
                    if (BudgetExhausted()) break;
                    double trialVal = Clamp(orig + dir * delta, vdef.LowerBound, vdef.UpperBound);
                    if (Math.Abs(trialVal - orig) <= 1e-12) continue;

                    double[] probe = candidateVec.ToArray();
                    probe[d] = trialVal;
                    var ev = EvalVector(probe);
                    if (IsBetter(ev, bestEval))
                    {
                        bestEval = ev;
                        bestAxisVal = trialVal;
                        improved = true;
                    }
                }
                candidateVec[d] = bestAxisVal;
            }

            if (improved)
            {
                double[] patternProbe = new double[vars.Count];
                bool moved = false;
                for (int d = 0; d < vars.Count; d++)
                {
                    double extrap = Clamp(2.0 * candidateVec[d] - bestVec[d], vars[d].LowerBound, vars[d].UpperBound);
                    patternProbe[d] = extrap;
                    if (Math.Abs(extrap - candidateVec[d]) > 1e-12) moved = true;
                }
                bestVec = candidateVec;
                if (moved && !BudgetExhausted())
                {
                    var ev = EvalVector(patternProbe);
                    if (IsBetter(ev, bestEval))
                    {
                        bestEval = ev;
                        bestVec = patternProbe;
                    }
                }
            }
            else
            {
                stepFrac *= 0.5;
            }
        }

        if (doubled is not null && !ReferenceEquals(bestEval, baseEval) && !HoldsOnDoubledStrips(baseEval, bestEval, request, cancellation)) bestEval = baseEval;

        return new ArchetypeSearchOutcome(
            ArchetypeIndex: archetypeIndex,
            StrategyCandidate: stratCand,
            Tier1Screens: tier1Screens,
            Best: bestEval,
            WallBudgetHit: wallBudgetHit);
    }

    private InnerEvaluation EvaluateCandidateVector(
        int evaluationIndex,
        byte[] baselineBytes,
        double[] vector,
        IReadOnlyList<InnerVariable> vars,
        WingGoalSeekRequest request,
        CancellationToken cancellation,
        bool seekRange = false)
    {
        cancellation.ThrowIfCancellationRequested();
        var brief = request.Brief;

        // 1. Patch FoilDSL via single geometric authority (ADR-0010).
        var edits = new List<(string Channel, string VertexId, double Value)>(vars.Count);
        // Two changes can move the same point, so their shares add up.
        foreach (var point in vars.SelectMany((v, i) => v.Moves.Select(m => (m.Channel, m.VertexId, m.Own, Change: m.Share * vector[i]))).GroupBy(m => (m.Channel, m.VertexId)))
            edits.Add((point.Key.Channel, point.Key.VertexId, point.First().Own + point.Sum(m => m.Change)));

        byte[] patched;
        try
        {
            patched = edits.Count == 0 ? baselineBytes : FoilSource.PatchControlValues(baselineBytes, edits);
        }
        catch (ContractError ex)
        {
            return InfeasibleEval(evaluationIndex, vector, null, null, ex.Code, ex.Reason ?? "FoilDSL control patch failed.");
        }

        var parsed = FoilSource.Parse(patched);
        if (!parsed.IsParsed || parsed.SurfaceHash is null)
            return InfeasibleEval(evaluationIndex, vector, null, null, parsed.Diagnostics.FirstOrDefault()?.Code ?? "DSL-INVALID", "Patched FoilDSL failed parse.");

        var (rootChord, tipChord) = FoilSource.RootAndTipChords(patched);
        if (!TipChord.Meets(tipChord, rootChord))
            return InfeasibleEval(evaluationIndex, vector, parsed.SurfaceHash, null, TipChord.RefusalCode, TipChord.TypedRefusalReason(rootChord));

        var assessment = Geometry.Assess(parsed);
        if (assessment.Status != GeometryStatus.Certified)
            return InfeasibleEval(evaluationIndex, vector, parsed.SurfaceHash, null, assessment.Code ?? "DSL-NOT-ASSESSED", assessment.Reason);

        string sourceBlake3 = Identity.Blake3(patched);
        // A trial of the search alone: the unchanged recipe has a vector of zeros, and the check only informs about it.
        if (vector.Any(v => v != 0) && WingShapeSteps.Of(patched) is { } step)
            return InfeasibleEval(evaluationIndex, vector, parsed.SurfaceHash, sourceBlake3, WingShapeSteps.RefusalCode, string.Create(CultureInfo.InvariantCulture, $"The {step.Channel} changes within less span than the lattice resolves, {step.SpanMm:0} mm from the root."));
        // The search moves the edges of the wing, so each stated size is held against the built wing again. One that gave way in the recipe is known.
        var known = RecipeSize.Missed(brief.StatedLimits, WingEstimates.From(baselineBytes, "recipe", 0));
        if (edits.Count > 0 && RecipeSize.Missed(brief.StatedLimits, WingEstimates.From(patched, "trial", 0)).FirstOrDefault(m => m.Relation != WingLimitRelation.About && !known.Any(k => k.Kind == m.Kind)) is { } left)
            return InfeasibleEval(evaluationIndex, vector, parsed.SurfaceHash, sourceBlake3, "OPT-STATED-SIZE", string.Create(CultureInfo.InvariantCulture, $"The trial leaves the stated {left.Kind} of {left.Stated:0.##}: {left.Actual:0.##}."));
        var reference = method.Reference(patched);
        var vlmSections = Placement.Sections(patched, method.Settings.SectionEtas!, method.Settings.SectionXs!, cancellation);
        var cavSections = PanelMethod.SampleSections(patched, CavEtas, CavPanelCount, cancellation);
        var rootDatum = cavSections[0].Frame;

        // Prepare panel matrices ONCE per candidate for cavitation + alpha 0..6 deg air-dam screening.
        var preparedPanels = new PanelMethod.Prepared[cavSections.Count];
        double maxSuctionNegCp0To6 = 0.0;
        double cmSum = 0.0;
        for (int s = 0; s < cavSections.Count; s++)
        {
            cancellation.ThrowIfCancellationRequested();
            var prep = PanelMethod.Prepare(cavSections[s], cancellation);
            preparedPanels[s] = prep;
            foreach (double a in Section2dEvaluator.SuctionAlphasDeg)
            {
                var pr = prep.Solve(a, cancellation);
                maxSuctionNegCp0To6 = Math.Max(maxSuctionNegCp0To6, -pr.CpMin);
                if (Math.Abs(a) < 1e-9) cmSum += pr.CmQuarter;
            }
        }
        double meanWingCm = cmSum / cavSections.Count;

        // 2. Stiffness sizing gate when thickness is unfrozen (D-W2).
        double? maxDeflectionPct = null;
        if (request.UnfreezeThickness)
        {
            var stiffSpec = new StiffnessSpecInput(StiffnessConstructions.MonolithicSpar, request.LaminateId, 0.0, brief.LoadN);
            var stiffResult = StiffnessSizingEngine.Evaluate(patched, stiffSpec);
            maxDeflectionPct = stiffResult.OneG.TipDeflectionPercentSemispan;
            if (maxDeflectionPct > request.MaxDeflectionPercentSpan!.Value)
            {
                return InfeasibleEval(
                    evaluationIndex, vector, parsed.SurfaceHash, sourceBlake3,
                    "OPT-STIFFNESS-DEFLECTION",
                    string.Create(CultureInfo.InvariantCulture,
                        $"1g tip deflection {maxDeflectionPct:0.00}% exceeds limit {request.MaxDeflectionPercentSpan.Value:0.00}%."));
            }
        }

        // 3. Evaluate all operating speed points using ProductWingMethod + OperatingSearch.FindAlpha.
        var points = brief.OperatingTargets.ToList();
        var notes = new List<WingSpeedNote>();
        foreach (double extra in request.AddedSpeedsKn.Where(v => !points.Any(p => Math.Abs(p.SpeedKn - v) < 0.05)).ToArray())
        {
            points.Insert(points.FindIndex(p => p.SpeedKn > extra) is var place && place < 0 ? points.Count : place, At(points[0], extra));
            notes.Add(new(extra, WingSpeedState.Added));
        }
        IReadOnlyDictionary<double, double>? zeroLift = null;
        (double LowKn, double HighKn)? dragRange = null;
        double? lowestSteadyKn = null;
        WingTipStrips? tipStrips = null;
        int measured = 0, withDrag = 0;
        var dragBySpeed = new Dictionary<double, (double, double)>();
        double dragN2Sum = 0.0;
        double dragN4Sum = 0.0;
        double minVcritMps = double.PositiveInfinity;
        double minConfidence = double.PositiveInfinity;
        var speedCavitation = new List<WingSpeedCavitation>(points.Count);

        var flown = new List<IReadOnlyList<StripLoad>>(points.Count);

        // Precompute root/mid/tip NeuralFoil sections for exact confidence tracking.
        double[] confEtas = [0.0, 0.55, 1.0];
        var confSections = RunPolarResolver.SectionsAt(patched, confEtas, cancellation);

        for (int t = 0; t < points.Count; t++)
        {
            cancellation.ThrowIfCancellationRequested();
            var target = points[t];
            double q = target.DynamicPressurePa;
            double targetCl = brief.LoadN / (q * reference.SRef);
            double depthOverChord = brief.DepthM / reference.CRef;
            if (depthOverChord < FindAlpha.DepthFloorHOverC)
                return InfeasibleEval(evaluationIndex, vector, parsed.SurfaceHash, sourceBlake3, "ANA-FIND-DEPTH-BELOW-FLOOR", "Operating depth is below h/c floor.");

            var baseOp = new OperatingPoint(target.SpeedMps, DisciplinePresets.StandardAtmospherePa, brief.DepthM,
                DisciplinePresets.RootLeadingEdgeDatum, 0.0, brief.LoadN);
            string basis = depthOverChord < Labels.DeepWaterHc
                ? $"deep water, uncorrected (h/c = {Labels.Number(depthOverChord, "0.00")})"
                : "deep water, uncorrected";

            // Use ProductWingMethod.Solve during bisection (zero redundant NeuralFoil calls until alpha converges).
            LatticeSolution? lastSol = null;
            double lastAlpha = double.NaN;
            Func<double, StripValue> clAt = alpha =>
            {
                var at = baseOp with { AlphaDeg = alpha };
                var sol = method.Solve(vlmSections, at, brief.Water, cancellation);
                lastSol = sol;
                lastAlpha = alpha;
                double rad = VortexLattice.ToRadians(alpha);
                double lift = sol.Forces.Sum(f => -f.Fx * Math.Sin(rad) + f.Fz * Math.Cos(rad));
                return double.IsFinite(lift)
                    ? new StripValue(lift / (q * reference.SRef), null)
                    : new StripValue(null, "ANA-NONFINITE");
            };

            if (request.OfferWithUnmetSpeed && lowestSteadyKn is null && clAt(FindAlphaUpperDeg).Value is > 0 and var given)
            {
                // The lift coefficient at the end of the trim range does not depend on the speed. Half a percent and the next tenth of a knot keep the trim inside.
                lowestSteadyKn = Math.Ceiling(10 * 1.005 * target.SpeedKn * Math.Sqrt(targetCl / given)) / 10;
                foreach (var low in points.Where(p => p.SpeedKn < lowestSteadyKn && !request.AddedSpeedsKn.Contains(p.SpeedKn) && brief.RequiredSpeedsKn?.Contains(p.SpeedKn) != true).ToArray())
                {
                    if (!(brief.LoadN / (low.DynamicPressurePa * reference.SRef) > given)) continue;
                    notes.Add(new(low.SpeedKn, WingSpeedState.NotMet, brief.LoadN / (low.DynamicPressurePa * reference.SRef), given));
                    points.Remove(low);
                }
                if (notes.Any(n => n.State == WingSpeedState.NotMet) && points.Count > 0)
                {
                    if (!points.Any(p => Math.Abs(p.SpeedKn - lowestSteadyKn.Value) < 0.05))
                    {
                        points.Insert(points.FindIndex(p => p.SpeedKn > lowestSteadyKn) is var next && next < 0 ? points.Count : next, At(brief.OperatingTargets[0], lowestSteadyKn.Value));
                        notes.Add(new(lowestSteadyKn.Value, WingSpeedState.LowestSteady));
                    }
                    t--;
                    continue;
                }
            }

            SearchResult found;
            try
            {
                found = OperatingSearch.FindAlpha(clAt, targetCl, FindAlphaLowerDeg, FindAlphaUpperDeg, basis, cancellation);
            }
            catch (ContractError ce)
            {
                return InfeasibleEval(evaluationIndex, vector, parsed.SurfaceHash, sourceBlake3, ce.Code, ce.Reason ?? "FindAlpha failed.");
            }

            if (found.Value is not double alphaSolved)
                return InfeasibleEval(evaluationIndex, vector, parsed.SurfaceHash, sourceBlake3, found.TerminationCode,
                    clAt(FindAlphaUpperDeg).Value is { } most && most < targetCl
                        ? string.Create(CultureInfo.InvariantCulture, $"No steady trim at {target.SpeedKn:0.##} kn: {brief.LoadN:0} N on {reference.SRef * 1e4:0} cm² needs CL {targetCl:0.00}, more than the wing gives up to {FindAlphaUpperDeg:0.#} degrees. Lower the load, raise the area or raise the lowest speed.")
                        : string.Create(CultureInfo.InvariantCulture, $"Could not trim to CL={targetCl:0.000} at {target.SpeedKn:0.##} kn."));

            var atSolved = baseOp with { AlphaDeg = alphaSolved };
            var solvedLattice = lastSol is not null && Math.Abs(lastAlpha - alphaSolved) <= 1e-12
                ? lastSol
                : method.Solve(vlmSections, atSolved, brief.Water, cancellation);
            var strips = method.Couple(patched, vlmSections, solvedLattice, atSolved, brief.Water, cancellation);

            flown.Add(strips);
            measured++;

            WingEnvelopeReading? envelope = null;
            if (request.OfferWithUnmetSpeed)
            {
                zeroLift ??= WingSourceEvaluator.ZeroLiftOf(patched, strips, cancellation);
                envelope = WingSourceEvaluator.EnvelopeOf(solvedLattice, strips, zeroLift);
                if (seekRange && dragRange is null && envelope.InsideButTip)
                {
                    // simplify: what a strip carries is taken with the inverse square of the speed, also the part of its twist. The middle of the
                    // range stands far from both ends, and the speed that is chosen is judged again. Upgrade: solve for the lowest speed.
                    var limits = MethodRecord.VlmStrip.Envelope;
                    double load = Math.Max(envelope.PeakClLocal / limits.ClLocalMax, envelope.MostFromZeroLiftDeg / limits.AlphaEffFromZeroLiftMaxDeg);
                    double most = WingBriefCompiler.AdmittedReMax / strips.Max(s => s.ReLocal);
                    // Below this the outermost strip leaves the section data at their lower end.
                    double least = WingBriefCompiler.AdmittedReMin / strips.Min(s => s.ReLocal);
                    dragRange = (Math.Max(brief.OperatingTargets[0].SpeedKn, target.SpeedKn * Math.Max(least, Math.Sqrt(load))), Math.Min(brief.OperatingTargets[^1].SpeedKn, target.SpeedKn * most));
                }
            }

            var inputs = Freshness.Inputs(new SessionView(sourceBlake3, parsed.SourceHash, parsed.SurfaceHash, patched, null, null, false));
            var vlmRun = new AnalysisRun(
                sourceBlake3[..16],
                sourceBlake3,
                sourceBlake3,
                new RunOutcome.Completed(),
                SweepRecords.TierVlmStrip,
                method.Method,
                method.Settings,
                RunRecord.SettingsHash(method.Settings),
                inputs,
                brief.Water,
                atSolved,
                reference,
                method.ReconciliationTolerance,
                strips,
                0,
                new RunPlatform("local", "in-process", "10.0"));

            var wd2 = Loads.WingDrag(vlmRun, 2);
            var wd4 = Loads.WingDrag(vlmRun, 4);
            var ind = Loads.InducedDrag(vlmRun);
            // Outside the lift method the drag holds no separation and reads too good, so none stands there.
            bool beyond = envelope is { InsideButTip: false };
            if (beyond) notes.Add(new(target.SpeedKn, WingSpeedState.NoDragBeyondMethod));
            bool aboveRange = !beyond && request.OfferWithUnmetSpeed && (wd2.Value is null || wd4.Value is null) && WingSourceEvaluator.IsAboveDragRange(patched, strips, brief.Water, cancellation);
            if (aboveRange) notes.Add(new(target.SpeedKn, WingSpeedState.NoDrag));
            var slowTip = beyond || aboveRange || !request.OfferWithUnmetSpeed || wd2.Value is not null && wd4.Value is not null ? null
                : WingSourceEvaluator.SlowTipOf(patched, strips, brief.Water, s => Loads.StripWidth(vlmRun, s), CavEtas[^1], s => Math.Abs(solvedLattice.Strips[s.J].SweepDeg) > MethodRecord.VlmStrip.Envelope.QuarterChordSweepMaxDeg, cancellation);
            if (slowTip is not null) notes.Add(new(target.SpeedKn, WingSpeedState.NoDragBelowData, SlowTip: slowTip));
            if (beyond || aboveRange || slowTip is not null) { }
            else if (wd2.Value is not double d2 || wd4.Value is not double d4 || !(d2 > 0) || !(d4 > 0))
            {
                string refusalCode = ind.Value is null
                    ? (ind.UnavailableReason ?? "ANA-DRAG-UNAVAILABLE")
                    : OptimizationEngine.SectionDragMissingCode;
                string profReason = Loads.ProfileDrag(vlmRun, 2).UnavailableReason
                                    ?? Loads.ProfileDrag(vlmRun, 4).UnavailableReason
                                    ?? wd2.UnavailableReason
                                    ?? wd4.UnavailableReason
                                    ?? "Section polar outside admitted Re/alpha bracket.";
                double minAe = strips.Min(s => s.AlphaEff);
                double maxAe = strips.Max(s => s.AlphaEff);
                double minRe = strips.Min(s => s.ReLocal);
                double maxRe = strips.Max(s => s.ReLocal);
                return InfeasibleEval(evaluationIndex, vector, parsed.SurfaceHash, sourceBlake3, refusalCode,
                    $"Point {target.SpeedKn:0.#} kn refused fail-closed ({profReason}; alphaSolved={alphaSolved:0.00}, alphaEff=[{minAe:0.00}..{maxAe:0.00}], Re=[{minRe:0}..{maxRe:0}]).");
            }

            else
            {
                dragN2Sum += d2;
                dragN4Sum += d4;
                withDrag++;
                dragBySpeed[target.SpeedKn] = (d2, d4);
                if (envelope is { TipSwept: > 0 })
                {
                    double limit = MethodRecord.VlmStrip.Envelope.QuarterChordSweepMaxDeg;
                    double Width(StripLoad s) => Loads.StripWidth(vlmRun, s);
                    var tips = strips.Where(s => !s.Provisional && Math.Abs(solvedLattice.Strips[s.J].SweepDeg) > limit).ToArray();
                    double Share(Func<StripLoad, double> of) => tips.Sum(of) / strips.Sum(of);
                    double drag = new[] { 2, 4 }.Max(ncrit => Share(s => s.Chord * Width(s) * (ncrit == 2 ? s.CdNcrit2 : s.CdNcrit4).Value!.Value));
                    tipStrips = new(tips.Length, Share(Width), Share(s => s.Chord * Width(s)), Math.Max(drag, tipStrips?.ProfileDragShare ?? 0));
                }
            }

            // Cavitation screen across pre-prepared stations
            var starboard = strips.Where(s => s.Y >= 0).OrderBy(s => s.Y).ToArray();
            var screens = new List<CavitationResult>(cavSections.Count);
            var screenAlphas = new List<double>(cavSections.Count);
            double opAlphaRad = VortexLattice.ToRadians(alphaSolved);
            for (int s = 0; s < cavSections.Count; s++)
            {
                cancellation.ThrowIfCancellationRequested();
                var sec = cavSections[s];
                double eff = NearestStripAlphaEff(starboard, sec.Frame.Eta, alphaSolved);
                var panel = preparedPanels[s].Solve(eff, cancellation);
                double rise = (sec.Frame.ElevationMeters - rootDatum.ElevationMeters) * Math.Cos(opAlphaRad)
                            - (sec.Frame.LeadingMeters - rootDatum.LeadingMeters) * Math.Sin(opAlphaRad);
                double depth = brief.DepthM - rise;
                screenAlphas.Add(eff);
                string stName = "eta " + sec.Frame.Eta.ToString("0.###", CultureInfo.InvariantCulture);
                screens.Add(Cavitation.Screen(panel.CpMin, panel.StationCount, depth, target.SpeedMps,
                    brief.Water.Rho, DisciplinePresets.StandardAtmospherePa, brief.Water.Pv, stName));
            }
            var cav = Cavitation.SelectWing(screens);
            speedCavitation.Add(FlownCavitation(target.SpeedKn, screens, screenAlphas));
            // At the added lowest speed the wing is at the end of the trim range. Where it stands at or beyond the limits of the lift
            // method, the screen informs. Inside them it bars, and at every other speed it bars too (Ruling 428 D1).
            if (!(speedCavitation[^1].Margin > 0) && notes.FindIndex(n => n.State == WingSpeedState.LowestSteady && n.SpeedKn == target.SpeedKn) is >= 0 and var added &&
                WingSourceEvaluator.IsAtOrBeyondMethod(envelope!))
                notes[added] = notes[added] with { BeyondMethod = true };
            if (cav.CriticalSpeed is { } vc && vc < minVcritMps)
                minVcritMps = vc;

            // Where no drag stands, nothing is asked of its confidence.
            if (beyond || aboveRange || slowTip is not null) continue;
            // Sample NeuralFoil analysis_confidence at root/mid/tip
            foreach (double eta in confEtas)
            {
                var st = NearestStrip(starboard, eta);
                var nfRes = sectionEvaluator.EvaluateNeuralFoilOnly(confSections[eta], st.ReLocal, st.AlphaEff, cancellation);
                minConfidence = Math.Min(minConfidence, nfRes.MinConfidence);
            }
        }

        if (seekRange) return InfeasibleEval(evaluationIndex, vector, parsed.SurfaceHash, sourceBlake3, "OPT-DRAG-RANGE", "Only the range of the drag was asked for.") with { DragBySpeed = dragBySpeed, DragRangeKn = dragRange };
        if (request.OfferWithUnmetSpeed)
        {
            // Two of the measured speeds need a drag, and every one passes the cavitation screen (Rulings 417, 418, 426 and 428).
            if (withDrag < 2)
                return InfeasibleEval(evaluationIndex, vector, parsed.SurfaceHash, sourceBlake3, "OPT-DRAG-SPEEDS", string.Create(CultureInfo.InvariantCulture, $"The drag is known at {withDrag} of {measured} speeds, and two are needed.")) with { SpeedNotes = notes, LowestSteadySpeedKn = lowestSteadyKn };
            if (speedCavitation.FirstOrDefault(c => !(c.Margin > 0) && !notes.Any(n => n.BeyondMethod && n.SpeedKn == c.SpeedKn)) is { } bubbles)
                return InfeasibleEval(evaluationIndex, vector, parsed.SurfaceHash, sourceBlake3, "OPT-CAVITATION", string.Create(CultureInfo.InvariantCulture, $"Cavitation can start at {bubbles.SpeedKn:0.##} kn: the margin is {bubbles.Margin ?? double.NaN:0.00} at {bubbles.Station ?? "the wing"}.")) with { SpeedNotes = notes, LowestSteadySpeedKn = lowestSteadyKn };
        }
        double weightedDragN2 = dragN2Sum / withDrag;
        double weightedDragN4 = dragN4Sum / withDrag;
        double weightedDragN = Math.Max(weightedDragN2, weightedDragN4);
        double ncritSpreadPct = 100.0 * Math.Abs(weightedDragN2 - weightedDragN4) / Math.Max(1e-9, Math.Min(weightedDragN2, weightedDragN4));

        var proxies = Tier2ProxyCalculator.Compute(
            brief,
            reference,
            vlmSections,
            flown[flown.Count / 2],
            flown[^1],
            maxSuctionNegCp0To6,
            meanWingCm);

        double minSigmaAtVMax = brief.OperatingTargets[^1].CavitationNumberSigma;
        var guardVerdict = ExploitationGuard.Evaluate(
            minConfidence,
            ncritSpreadPct,
            proxies.OuterPanelClAtVMax,
            proxies.MaxSuctionNegCpAlpha0To6,
            minSigmaAtVMax);

        double effectiveDrag = weightedDragN + (proxies.FuselageTrimDragN ?? 0.0);
        double? vCritKn = double.IsFinite(minVcritMps) ? minVcritMps / DisciplinePresets.KnotsToMps : null;

        bool feasible = guardVerdict.Passed;
        string? codeOut = feasible ? null : guardVerdict.Failures[0].Split(':')[0];
        string? reasonOut = feasible ? null : string.Join(" ", guardVerdict.Failures);

        return new InnerEvaluation(
            EvaluationIndex: evaluationIndex,
            Vector: vector.ToArray(),
            PatchedBytes: patched,
            SourceBlake3: sourceBlake3,
            SurfaceHash: parsed.SurfaceHash,
            Feasible: feasible,
            RefusalCode: codeOut,
            RefusalReason: reasonOut,
            WeightedDragN: weightedDragN,
            WeightedDragNcrit2N: weightedDragN2,
            WeightedDragNcrit4N: weightedDragN4,
            EffectiveDragWithTrimN: effectiveDrag,
            CriticalCavitationSpeedKn: vCritKn,
            MaxDeflectionPercentSpan: maxDeflectionPct,
            Proxies: proxies,
            GuardVerdict: guardVerdict,
            SpeedCavitation: speedCavitation,
            SpeedNotes: notes.Count > 0 ? notes : null,
            LowestSteadySpeedKn: lowestSteadyKn,
            DragBySpeed: dragBySpeed,
            TipStrips: tipStrips,
            NoDragAtLowestStatedKn: brief.LowestStatedKn is { } lowestStated && notes.Any(n => n.State == WingSpeedState.NoDragBelowData && Math.Abs(n.SpeedKn - lowestStated) < 0.05) ? lowestStated : null);
    }

    /// <summary>A target of the brief at another speed: the same water and depth, so all follow from the ratio of the speeds.</summary>
    private static WingOperatingTarget At(WingOperatingTarget target, double speedKn)
    {
        double ratio = speedKn / target.SpeedKn;
        return target with
        {
            SpeedKn = speedKn, SpeedMps = target.SpeedMps * ratio, DynamicPressurePa = target.DynamicPressurePa * ratio * ratio, CavitationNumberSigma = target.CavitationNumberSigma / (ratio * ratio),
            RequiredCl = target.RequiredCl / (ratio * ratio), EstimatedReRoot = target.EstimatedReRoot * ratio, EstimatedReTip = target.EstimatedReTip * ratio
        };
    }

    // Preserve the measured geometry and guard verdict together. An offline comparison is never a council pick.
    internal static WingGoalSeekCandidateResult? FeasibleBaseline(WingGoalSeekReport measured) =>
        measured.Candidates.Where(c => c is { Feasible: true, TakesPartInTheOrder: true })
            .OrderBy(c => c.ParetoRank ?? int.MaxValue)
            .ThenBy(c => c.EffectiveDragWithTrimN)
            .ThenBy(c => c.CandidateSlug, StringComparer.Ordinal)
            .FirstOrDefault();

    private static IReadOnlyList<WingGoalSeekCandidateResult> BuildRankedResults(ArchetypeSearchOutcome[] outcomes)
    {
        // simplify: a wing with tip strips that are not judged takes no part in the order, whatever the difference. Upgrade: Ruling 438 D3, with the order of round 2.
        // Without a drag at the lowest speed that the person states a wing has no place either: that speed asks the most of it.
        static bool Ordered(ArchetypeSearchOutcome o) => o.Best.TipStrips is null && o.Best.NoDragAtLowestStatedKn is null;
        var unordered = outcomes.Where(o => o.Best.Feasible && !Ordered(o)).ToList();
        var feasibleOutcomes = outcomes.Where(o => o.Best.Feasible && Ordered(o)).ToList();
        var nonDominated = new HashSet<int>();
        // Wings are compared over the speeds at which each of them has a drag: a mean over other speeds is another quantity.
        double[] common = [.. feasibleOutcomes.Select(o => (IEnumerable<double>)o.Best.DragBySpeed!.Keys).DefaultIfEmpty([]).Aggregate((a, b) => a.Intersect(b)).Order()];
        double DragOf(ArchetypeSearchOutcome o) => Compared(o.Best, common);

        foreach (var a in feasibleOutcomes)
        {
            bool dominated = false;
            double dragA = DragOf(a);
            double vcA = a.Best.CriticalCavitationSpeedKn ?? 0.0;

            foreach (var b in feasibleOutcomes)
            {
                if (ReferenceEquals(a, b)) continue;
                double dragB = DragOf(b);
                double vcB = b.Best.CriticalCavitationSpeedKn ?? 0.0;
                // A wing that misses more of what is stated does not put one that holds it in its shadow.
                if (Misses(b) > Misses(a)) continue;
                bool noWorse = dragB <= dragA + 1e-12 && vcB >= vcA - 1e-12;
                bool strictlyBetter = dragB < dragA - 1e-12 || vcB > vcA + 1e-12;
                if (noWorse && strictlyBetter)
                {
                    dominated = true;
                    break;
                }
            }

            if (!dominated) nonDominated.Add(a.ArchetypeIndex);
        }

        // Deterministic tie-break sort: (EffectiveDragWithTrimN, -V_crit_kn, SurfaceHash, Slug)
        var orderedPareto = feasibleOutcomes
            .Where(o => nonDominated.Contains(o.ArchetypeIndex))
            .OrderBy(Misses)
            .ThenBy(DragOf)
            .ThenByDescending(o => o.Best.CriticalCavitationSpeedKn ?? 0.0)
            .ThenBy(o => o.Best.SurfaceHash ?? "", StringComparer.Ordinal)
            .ThenBy(o => o.StrategyCandidate.CandidateSlug, StringComparer.Ordinal)
            .ToList();

        var orderedDominated = feasibleOutcomes
            .Where(o => !nonDominated.Contains(o.ArchetypeIndex))
            .OrderBy(Misses)
            .ThenBy(DragOf)
            .ThenByDescending(o => o.Best.CriticalCavitationSpeedKn ?? 0.0)
            .ThenBy(o => o.Best.SurfaceHash ?? "", StringComparer.Ordinal)
            .ThenBy(o => o.StrategyCandidate.CandidateSlug, StringComparer.Ordinal)
            .ToList();

        var orderedInfeasible = outcomes
            .Where(o => !o.Best.Feasible)
            .OrderBy(o => o.StrategyCandidate.CandidateSlug, StringComparer.Ordinal)
            .ToList();

        var results = new List<WingGoalSeekCandidateResult>(outcomes.Length);
        int rank = 1;
        foreach (var o in orderedPareto)
            results.Add(ToCandidateResult(o, rank++));
        foreach (var o in orderedDominated)
            results.Add(ToCandidateResult(o, null));
        // It has no place in the order, so it keeps the one of the recipes: the wing of the person's own words stands first there.
        results.InsertRange(0, unordered.Select(o => ToCandidateResult(o, null)));
        // What holds the stated sizes stands first, also when another wing has less drag.
        results = [.. results.OrderBy(r => r.Misses)];
        foreach (var o in orderedInfeasible)
            results.Add(ToCandidateResult(o, null));

        return results;

        static int Misses(ArchetypeSearchOutcome o) => o.StrategyCandidate.GaveWay?.Any(g => g.Relation != WingLimitRelation.About && !g.Wish) == true ? 2 : o.StrategyCandidate.GaveWay is { Count: > 0 } || o.StrategyCandidate.TipStaysSharp ? 1 : 0;
    }

    private static WingGoalSeekCandidateResult ToCandidateResult(ArchetypeSearchOutcome o, int? paretoRank)
    {
        var b = o.Best;
        var s = o.StrategyCandidate;
        var chunks = b.PatchedBytes is not null
            ? WingReportModels.ChunkBytes(b.PatchedBytes)
            : s.FoilDslBase64Chunks;
        string sourceHash = b.SourceBlake3 ?? s.SourceBlake3;
        string surfaceHash = b.SurfaceHash ?? s.SurfaceHash;
        string candId = Identity.Blake3(Encoding.UTF8.GetBytes($"{s.CandidateSlug}:{sourceHash}"))[..16];

        return new WingGoalSeekCandidateResult(
            ParetoRank: paretoRank,
            Feasible: b.Feasible,
            RefusalCode: b.RefusalCode,
            RefusalReason: b.RefusalReason,
            CandidateSlug: s.CandidateSlug,
            CandidateId: candId,
            ArchetypeTitle: s.ArchetypeTitle,
            Stations: s.Stations,
            PlanformOutline: s.PlanformOutline,
            ArchFamily: s.ArchFamily,
            WeightedDragN: b.WeightedDragN,
            WeightedDragNcrit2N: b.WeightedDragNcrit2N,
            WeightedDragNcrit4N: b.WeightedDragNcrit4N,
            EffectiveDragWithTrimN: b.EffectiveDragWithTrimN,
            CriticalCavitationSpeedKn: b.CriticalCavitationSpeedKn,
            MaxDeflectionPercentSpan: b.MaxDeflectionPercentSpan,
            Tier1Screens: o.Tier1Screens,
            Proxies: b.Proxies,
            GuardVerdict: b.GuardVerdict,
            RuleCitations: s.RuleCitations,
            SourceBlake3: sourceHash,
            SurfaceHash: surfaceHash,
            FoilDslBase64Chunks: chunks,
            SpeedCavitation: b.SpeedCavitation,
            SpeedNotes: b.SpeedNotes is { Count: > 0 } ? b.SpeedNotes : null) { LowestSteadySpeedKn = b.LowestSteadySpeedKn, LowestSpeed = b.LowestSpeed, GaveWay = s.GaveWay, TipStaysSharp = s.TipStaysSharp, TipStrips = b.TipStrips, NoDragAtLowestStatedKn = b.NoDragAtLowestStatedKn };
    }

    private static IReadOnlyList<InnerVariable> BuildSearchVariables(byte[] source, bool unfreezeThickness)
    {
        // The search changes the outer part of a channel as one smooth curve, and never one point beside another that stands 0.4 mm away
        // (Ruling 434). The arch is no part of it: its shape is what the person asked for. The chords stay, so no trial wins by losing area.
        var controls = FoilSource.MasterCurveControls(source).ToLookup(c => c.Channel);
        var vars = new List<InnerVariable>();

        // Shares grow with the square of the way from the inboard point to the tip.
        void Outer(string[] channels, double inboard, double most, double? least = null, double? greatest = null)
        {
            var moves = new List<(string, string, double, double)>();
            foreach (string channel in channels)
            {
                var places = Channels.View(source, channel, "search", 0).Points;
                var own = controls[channel].ToArray();
                for (int k = 2; k < places.Count; k++)
                {
                    double way = Math.Max(0, (places[k].Eta - inboard) / (1 - inboard)), share = way * way;
                    if (share == 0) continue;
                    if (own[k].IsLocked) return;
                    moves.Add((channel, own[k].VertexId, own[k].Value, share));
                }
            }
            if (moves.Count == 0) return;
            double low = Math.Max(-most, least is { } l ? moves.Max(m => (l - m.Item3) / m.Item4) : -most), high = Math.Min(most, greatest is { } g ? moves.Min(m => (g - m.Item3) / m.Item4) : most);
            if (Math.Min(low, 0) < Math.Max(high, 0) - 1e-9) vars.Add(new InnerVariable(moves, Math.Min(low, 0), Math.Max(high, 0)));
        }

        Outer(["twist"], 0.15, 1.5, -6, 4);
        Outer(["twist"], 0.55, 1.5, -6, 4);
        // Both edges move aft or forward together: sweep, and no chord.
        Outer(["leading", "trailing"], 0.15, 0.012);
        Outer(["leading", "trailing"], 0.55, 0.012);
        if (unfreezeThickness)
        {
            Outer(["thickness"], 0.15, 0.015, 0.06, 0.18);
            Outer(["thickness"], 0.55, 0.015, 0.06, 0.18);
        }

        return vars;
    }

    /// <summary>The drag of a wing over the given speeds, with its trim. A mean over other speeds is another quantity.</summary>
    private static double Compared(InnerEvaluation wing, IReadOnlyList<double> speeds) => speeds.Count == 0 || speeds.Count == wing.DragBySpeed!.Count ? wing.EffectiveDragWithTrimN
        : Math.Max(speeds.Average(v => wing.DragBySpeed[v].Ncrit2), speeds.Average(v => wing.DragBySpeed[v].Ncrit4)) + (wing.EffectiveDragWithTrimN - wing.WeightedDragN);

    private static bool IsBetter(InnerEvaluation candidate, InnerEvaluation incumbent)
    {
        if (candidate.Feasible && !incumbent.Feasible) return true;
        if (!candidate.Feasible) return false;
        // A trial that leaves the lift method at a slow speed has no drag there, and its mean falls. That is no better wing.
        if (candidate.DragBySpeed!.Count != incumbent.DragBySpeed!.Count) return candidate.DragBySpeed.Count > incumbent.DragBySpeed.Count;
        double[] common = [.. candidate.DragBySpeed.Keys.Intersect(incumbent.DragBySpeed.Keys)];
        return Compared(candidate, common) < Compared(incumbent, common) - 1e-9;
    }

    private static InnerEvaluation InfeasibleEval(
        int idx,
        double[] vector,
        string? surfaceHash,
        string? sourceBlake3,
        string code,
        string reason) =>
        new(
            EvaluationIndex: idx,
            Vector: vector.ToArray(),
            PatchedBytes: null,
            SourceBlake3: sourceBlake3,
            SurfaceHash: surfaceHash,
            Feasible: false,
            RefusalCode: code,
            RefusalReason: reason,
            WeightedDragN: 0.0,
            WeightedDragNcrit2N: 0.0,
            WeightedDragNcrit4N: 0.0,
            EffectiveDragWithTrimN: 0.0,
            CriticalCavitationSpeedKn: null,
            MaxDeflectionPercentSpan: null,
            Proxies: new Tier2ProxyMetrics(0, 0, 0, 0, 0, null, "not applied"),
            GuardVerdict: new ExploitationGuardVerdict(false, 0, 0, 0, 0, 0, [reason], []),
            SpeedCavitation: null);

    /// <summary>The governing screen of one brief speed. <paramref name="alphaEffDeg"/> runs beside <paramref name="screens"/>.</summary>
    internal static WingSpeedCavitation FlownCavitation(double speedKn, IReadOnlyList<CavitationResult> screens,
        IReadOnlyList<double> alphaEffDeg)
    {
        var governing = Cavitation.SelectWing(screens);
        int station = Enumerable.Range(0, screens.Count).First(i => ReferenceEquals(screens[i], governing));
        return new(speedKn, alphaEffDeg[station], governing.GoverningStation, governing.Sigma, -governing.CpMin,
            governing.Sigma + governing.CpMin, governing.Reason);
    }

    private static double NearestStripAlphaEff(IReadOnlyList<StripLoad> starboard, double eta, double fallback)
    {
        double bestDist = double.PositiveInfinity;
        double bestVal = fallback;
        foreach (var s in starboard)
        {
            double d = Math.Abs(s.Eta - eta);
            if (d < bestDist)
            {
                bestDist = d;
                bestVal = s.AlphaEff;
            }
        }
        return bestVal;
    }

    private static StripLoad NearestStrip(IReadOnlyList<StripLoad> starboard, double eta)
    {
        StripLoad best = starboard[0];
        double bestDist = double.PositiveInfinity;
        foreach (var s in starboard)
        {
            double d = Math.Abs(s.Eta - eta);
            if (d < bestDist)
            {
                bestDist = d;
                best = s;
            }
        }
        return best;
    }

    private static double Clamp(double value, double min, double max) =>
        value < min ? min : (value > max ? max : value);
}

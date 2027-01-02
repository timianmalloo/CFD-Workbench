using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>What a draft is measured for: the stated and added speeds, and a brief compiled with exactly those speeds.</summary>
public sealed record WingDraftSetup
{
    public WingDraftSetup(WingDesignBrief brief, WingRequest request)
    {
        ArgumentNullException.ThrowIfNull(brief);
        ArgumentNullException.ThrowIfNull(request);
        // A brief whose speeds were moved, dropped or replaced is refused here, never measured in silence (spec L14).
        if (request.Speeds.Count == 0 || !brief.OperatingTargets.Select(t => t.SpeedKn).SequenceEqual(request.Speeds.Select(s => s.SpeedKn)))
            throw new ContractError("WING-BRIEF-INVALID", "The brief does not hold the speeds of the request as they were typed.");
        // Every derived number (speed, pressure, lift coefficient) is made again from the stated ones, by the one compiler.
        var again = WingBriefCompiler.Compile(new WingBriefRequest(brief.Discipline, brief.LoadN, null, null, request.Speeds.Select(s => s.SpeedKn).ToArray(),
            brief.DepthM, brief.MaxSpanM, brief.TargetAreaM2, brief.FuselageLengthMm, brief.TeFloorMm, brief.AllowThinTeOverride, brief.ThinTeOverrideReason,
            brief.EstimatedTaper, brief.RawUserPrompt, brief.TargetWashoutDeg, brief.TargetRootThicknessPercent, brief.Water));
        static (double, double, double, double, double) Numbers(WingOperatingTarget t) => (t.SpeedKn, t.SpeedMps, t.DynamicPressurePa, t.CavitationNumberSigma, t.RequiredCl);
        if (again.BriefBlake3 != brief.BriefBlake3 || !again.OperatingTargets.Select(Numbers).SequenceEqual(brief.OperatingTargets.Select(Numbers)))
            throw new ContractError("WING-BRIEF-INVALID", "The brief holds numbers that do not follow from its stated speeds, load, depth and water.");
        Brief = again;
        Request = request;
    }

    public WingDesignBrief Brief { get; }
    public WingRequest Request { get; }
}

/// <summary>Why a draft cannot be promoted. The code is stable, the words belong to the surfaces.</summary>
public sealed record WingDraftReason(string Code, double? SpeedKn = null, string? Detail = null);

/// <summary>One stated limit beside what was measured, both as they are shown. <paramref name="Met"/> is null for "around". A goal that is not met blocks no wing, and it is shown as not met.</summary>
public sealed record WingLimitResult(WingLimit Limit, string Quantity, double Measured, bool? Met);

/// <summary><see cref="AboveRange"/>: every strip without drag is above the upper Reynolds limit of the drag data, and nothing else is wrong.</summary>
public enum WingDragState { NotAssessed, AboveRange, Assessed }

/// <summary>The strips the method judges, against its own limits. The strips it does not judge are counted, not passed.</summary>
public sealed record WingEnvelopeReading(int Judged, int Outside, int NotJudged, double MostFromZeroLiftDeg, double PeakClLocal,
    double PeakClEta, double MostSweepDeg)
{
    public bool Inside => Judged > 0 && Outside == 0;

    /// <summary>Of the strips outside: those past the sweep limit alone that reach from the tip inward without a gap. They are not judged (Ruling 435 D2).</summary>
    public int TipSwept { get; init; }

    /// <summary>Every strip inboard of such tip strips lies inside, and they are a tip and no part of the wing. A strip outside anywhere else refuses as before.</summary>
    public bool InsideButTip => Judged > TipSwept && Outside == TipSwept && (TipSwept == 0 || Math.Max(UnjudgedArea, UnjudgedLift) <= WingTipStrips.MostShare);

    /// <summary>The shares of the area and of the lift that such tip strips and those not judged by rule hold together.</summary>
    public double UnjudgedArea { get; init; }
    public double UnjudgedLift { get; init; }
}

/// <summary>One speed of a draft. A value that was not computed is null, never a stand-in.</summary>
public sealed record WingDraftPoint(double SpeedKn, bool Stated)
{
    public double? AlphaDeg { get; init; }
    public double? LiftNewtons { get; init; }
    /// <summary>The load that the lift must carry.</summary>
    public double? RequiredLiftNewtons { get; init; }
    /// <summary>Why the lattice left strips out, one line each. A lift or drag without them is no value of the wing.</summary>
    public IReadOnlyList<string> StripsLeftOut { get; init; } = [];
    public WingEnvelopeReading? Envelope { get; init; }
    /// <summary>σ + Cp_min at the governing station, from the refined screen.</summary>
    public double? CavitationMargin { get; init; }
    public CavitationResult? Cavitation { get; init; }
    public WingDragState Drag { get; init; }
    public double? DragNcrit2Newtons { get; init; }
    public double? DragNcrit4Newtons { get; init; }
    public double? HighestReynolds { get; init; }
    /// <summary>The causes of missing drag, each once. Empty when the drag was assessed.</summary>
    public IReadOnlyList<string> DragCauses { get; init; } = [];
    /// <summary>The drag data is checked on NACA 0012 only (Ruling 117). A flag, not a reason.</summary>
    public bool SectionOutsideCheckedFamily { get; init; }
}

/// <summary>The least and greatest trailing-edge thickness over the sampled sections, and where the least one is.</summary>
public sealed record WingTrailingEdge(double LeastMm, double LeastSpanMm, double GreatestMm, double SampledFromEta, double SampledToEta);

/// <summary>Everything Workbench measured of one draft. Eligibility also needs a review and a run, which are not read here.</summary>
public sealed record WingDraftAssessment(string SourceBlake3, string? SurfaceHash, string EvaluatorVersion, string BriefBlake3,
    CouncilSourceAssessment Geometry)
{
    public WingEstimates? Dimensions { get; init; }
    public IReadOnlyList<WingLimitResult> Limits { get; init; } = [];
    public IReadOnlyList<WingCornerCheck> Corners { get; init; } = [];
    public WingTrailingEdge? TrailingEdge { get; init; }
    public IReadOnlyList<WingDraftPoint> Points { get; init; } = [];
    /// <summary>The speed up to which the drag data covers the root chord of this draft in this water.</summary>
    public double? DragCoveredUpToKn { get; init; }
    /// <summary>Means over the speeds with a drag. <see cref="DragSpeedCount"/> stands beside them.</summary>
    public double? MeanDragNcrit2Newtons { get; init; }
    public double? MeanDragNcrit4Newtons { get; init; }
    public int DragSpeedCount { get; init; }
    public ExploitationGuardVerdict? Guard { get; init; }
    public IReadOnlyList<WingDraftReason> Reasons { get; init; } = [];
}

/// <summary>
/// Measures one unchanged FoilDSL source at every speed of a request (design-council-native-design, round r4, part 2). It
/// composes the functions that measure wings today and holds no formula of its own: the lattice trim, the method envelope,
/// the refined cavitation screen of the Analysis view, and <see cref="Loads"/>.
/// </summary>
public sealed class WingSourceEvaluator
{
    public const string Rules = "wing-draft/2";
    /// <summary>The load is carried within 1 %, the tolerance of the trim search (ANA-05, ANA-12).</summary>
    public const double LiftTolerance = 0.01;
    private static readonly double[] ConfidenceEtas = [0.0, 0.55, 1.0]; // as MultiFidelityGoalSeeker samples it

    private readonly IWingMethod method;
    private readonly Section2dEvaluator sections2d;

    public WingSourceEvaluator(IWingMethod? method = null)
    {
        this.method = method ?? MultiFidelityGoalSeeker.CreateDefaultTier2Method();
        sections2d = new Section2dEvaluator();
        Version = $"{Rules} {WingRequestReader.Version} {this.method.Method.Id}@{this.method.Method.Version} {RunRecord.SettingsHash(this.method.Settings)}";
    }

    public string Version { get; }

    /// <param name="workers">How many processors this draft may use.</param>
    public WingDraftAssessment Evaluate(WingDraftSetup setup, string foilDsl, int workers, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentOutOfRangeException.ThrowIfLessThan(workers, 1);
        var geometry = CouncilSourceAssessment.Assess(foilDsl, cancellation);
        var empty = new WingDraftAssessment(geometry.SourceBlake3, geometry.SurfaceHash, Version, setup.Brief.BriefBlake3, geometry);
        if (!geometry.Certified) return empty with { Reasons = [new("geometry", Detail: geometry.Status)] };

        byte[] source = System.Text.Encoding.UTF8.GetBytes(foilDsl);
        var parsed = FoilSource.Parse(source);
        var certificate = Core.Geometry.Assess(parsed).Certificate!;
        var dimensions = WingEstimates.From(source, "draft", 0);
        var limits = JudgeLimits(setup.Request.Limits, dimensions, geometry);
        IReadOnlyList<WingCornerCheck> corners = [];
        var reasons = new List<WingDraftReason>();
        reasons.AddRange(limits.Where(l => l.Met == false && !l.Limit.Wish).Select(l => new WingDraftReason("limit", Detail: l.Quantity)));

        var points = new WingDraftPoint[setup.Request.Speeds.Count];
        var strips = new IReadOnlyList<StripLoad>?[points.Length];
        var confidence = new double[points.Length];
        var failed = new string?[points.Length + 1];
        Shared? shared = null;
        try { shared = Prepare(source, cancellation); }
        catch (ContractError error) { failed[^1] = error.Code; }
        // The rounding is the last item: exact arithmetic that needs none of the shared data.
        Parallel.For(0, points.Length + 1, new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = cancellation }, i =>
        {
            if (i == points.Length) corners = WingRoundingCheck.Measure(source, certificate, setup.Request.Rounding?.LeadingMinMm / 1000, setup.Request.Rounding?.TrailingMinMm / 1000, workers, cancellation);
            else if (shared is not null)
                try { (points[i], strips[i], confidence[i]) = MeasurePoint(setup, i, shared, cancellation); }
                catch (ContractError error) { failed[i] = error.Code; }
        });
        if (setup.Request.Rounding is { } rounding)
            reasons.AddRange(corners.Where(c => c.Refusal != null && (c.Rail == "leading" ? rounding.Leading : rounding.Trailing))
                .Select(c => new WingDraftReason("rounding", Detail: c.Rail + ":" + c.Refusal)));
        ExploitationGuardVerdict? guard = null;
        double? mean2 = null, mean4 = null;
        var withDrag = points.Select((p, i) => (Point: p, Confidence: confidence[i])).Where(p => p.Point?.Drag == WingDragState.Assessed).ToArray();
        if (withDrag.Length > 0)
        {
            mean2 = withDrag.Average(p => p.Point.DragNcrit2Newtons!.Value);
            mean4 = withDrag.Average(p => p.Point.DragNcrit4Newtons!.Value);
            double spread = 100 * Math.Abs(mean2.Value - mean4.Value) / Math.Min(mean2.Value, mean4.Value);
            // The outer-panel rule reads the fastest speed. It needs no drag, so it holds there too.
            double outer = strips[^1] is { } fastest
                ? Tier2ProxyCalculator.Compute(setup.Brief, shared!.Reference, shared.Sections, fastest, fastest, double.NaN, 0).OuterPanelClAtVMax : double.NaN;
            guard = ExploitationGuard.Evaluate(withDrag.Min(p => p.Confidence), spread, outer, double.NaN, double.NaN);
        }
        reasons.AddRange(failed.OfType<string>().Distinct().Select(code => new WingDraftReason("method", Detail: code)));
        for (int i = 0; i < points.Length; i++)
            points[i] ??= new(setup.Request.Speeds[i].SpeedKn, setup.Request.Speeds[i].Stated);
        foreach (var point in points) reasons.AddRange(PointReasons(point));
        if (!EnoughDrag(points)) reasons.Add(new("drag-speeds"));
        if (guard is { Passed: false }) reasons.AddRange(guard.Failures.Select(f => new WingDraftReason("guard", Detail: f.Split(':')[0])));

        return empty with
        {
            Dimensions = dimensions,
            Limits = limits,
            Corners = corners,
            TrailingEdge = TrailingEdgeOf(source, cancellation),
            Points = points,
            DragCoveredUpToKn = WingBriefCompiler.AdmittedReMax * setup.Brief.Water.Nu / geometry.RootChordMeters!.Value / DisciplinePresets.KnotsToMps,
            MeanDragNcrit2Newtons = mean2,
            MeanDragNcrit4Newtons = mean4,
            DragSpeedCount = points.Count(p => p.Drag == WingDragState.Assessed),
            Guard = guard,
            Reasons = reasons
        };
    }

    /// <summary>What does not depend on the speed: the placed stations, the reference, the zero-lift angles and the polar sections.</summary>
    private sealed record Shared(byte[] Source, SourceParse Parsed, string SourceBlake3, IReadOnlyList<SectionSample> Sections,
        RunReference Reference, IReadOnlyDictionary<double, NeuralFoilSection> Polars,
        System.Collections.Concurrent.ConcurrentDictionary<double, Lazy<double>> ZeroLift)
    {
        /// <summary>The lattice is the same at every speed, so its strips are too: one sample of the source serves them all.</summary>
        public void NeedZeroLift(IReadOnlyList<StripLoad> strips, CancellationToken cancellation)
        {
            double[] etas = strips.Select(s => Math.Abs(s.Eta)).Distinct().ToArray();
            var samples = new Lazy<IReadOnlyList<SectionSample>>(() => PanelMethod.SampleSections(Source, etas, PanelMethod.DefaultPanelCount, cancellation));
            for (int i = 0; i < etas.Length; i++)
            {
                int at = i;
                ZeroLift.TryAdd(etas[i], new(() => SectionEstimator.Estimate(samples.Value[at], 0, MethodRecord.ZeroLiftRe, cancellation).AlphaL0Deg));
            }
        }
    }

    private Shared Prepare(byte[] source, CancellationToken cancellation) => new(source, FoilSource.Parse(source), Identity.Blake3(source),
        Placement.Sections(source, method.Settings.SectionEtas!, method.Settings.SectionXs!, cancellation), method.Reference(source),
        RunPolarResolver.SectionsAt(source, ConfidenceEtas, cancellation), new());

    private (WingDraftPoint, IReadOnlyList<StripLoad>?, double) MeasurePoint(WingDraftSetup setup, int index, Shared shared, CancellationToken cancellation)
    {
        var speed = setup.Request.Speeds[index];
        var point = new WingDraftPoint(speed.SpeedKn, speed.Stated);
        var brief = setup.Brief;
        var target = brief.OperatingTargets[index];
        OperatingPoint At(double alpha) => new(target.SpeedMps, DisciplinePresets.StandardAtmospherePa, brief.DepthM,
            DisciplinePresets.RootLeadingEdgeDatum, alpha, brief.LoadN);
        double force = target.DynamicPressurePa * shared.Reference.SRef;
        double LiftOf(LatticeSolution solution, double alpha) => solution.Forces.Sum(f => Loads.Lift(f.Fx, f.Fz, alpha));

        var trim = OperatingSearch.FindAlpha(alpha => LiftOf(method.Solve(shared.Sections, At(alpha), brief.Water, cancellation), alpha) is var lift &&
                double.IsFinite(lift) ? new StripValue(lift / force, null) : new StripValue(null, "ANA-NONFINITE"),
            brief.LoadN / force, Studio.StudioSolvePlan.MinHoldAlphaDeg, Studio.StudioSolvePlan.MaxHoldAlphaDeg, "deep water, uncorrected", cancellation);
        if (trim.Value is not { } alphaDeg) return (point with { DragCauses = [trim.TerminationCode] }, null, double.NaN);

        var op = At(alphaDeg);
        var solved = method.Solve(shared.Sections, op, brief.Water, cancellation);
        var strips = method.Couple(shared.Source, shared.Sections, solved, op, brief.Water, cancellation);
        shared.NeedZeroLift(strips, cancellation);
        var envelope = EnvelopeOf(strips, strip => shared.ZeroLift[Math.Abs(strip.Eta)].Value, strip => solved.Strips[strip.J].SweepDeg, strip => solved.Strips[strip.J].Dy);
        var screen = SectionTier.Evaluate(shared.Source, method.Settings.SectionEtas!, strips, op, brief.Water, cancellation).Cavitation;
        var leftOut = StripsLeftOut(solved, strips, 2 * method.Settings.NSpanPerHalf);
        var (state, causes) = DragStateOf(strips, PolarAt(shared.Source, strips, brief.Water, cancellation));
        StripValue d2 = new(null, null), d4 = new(null, null);
        double confidence = double.NaN;
        if (state == WingDragState.Assessed)
        {
            var run = RunOf(shared, op, brief.Water, strips);
            d2 = Loads.WingDrag(run, 2);
            d4 = Loads.WingDrag(run, 4);
            if (d2.Value is not > 0 || d4.Value is not > 0)
                (state, causes, d2, d4) = (WingDragState.NotAssessed, [d2.UnavailableReason ?? d4.UnavailableReason ?? "drag-not-positive"], new(null, null), new(null, null));
            else
                confidence = ConfidenceEtas.Min(eta =>
                {
                    var strip = strips.Where(s => s.Y >= 0).MinBy(s => Math.Abs(s.Eta - eta))!;
                    return sections2d.EvaluateNeuralFoilOnly(shared.Polars[eta], strip.ReLocal, strip.AlphaEff, cancellation).MinConfidence;
                });
        }
        return (point with
        {
            AlphaDeg = alphaDeg,
            LiftNewtons = LiftOf(solved, alphaDeg),
            RequiredLiftNewtons = brief.LoadN,
            StripsLeftOut = leftOut,
            Envelope = envelope,
            Cavitation = screen,
            CavitationMargin = screen.Sigma + screen.CpMin,
            Drag = state,
            DragNcrit2Newtons = d2.Value,
            DragNcrit4Newtons = d4.Value,
            HighestReynolds = strips.Max(s => s.ReLocal),
            DragCauses = causes,
            SectionOutsideCheckedFamily = strips.Any(s => StripFlags.Has(s.CdNcrit2.FlagCode, StripFlags.SectionUnvalidated) ||
                StripFlags.Has(s.CdNcrit4.FlagCode, StripFlags.SectionUnvalidated))
        }, strips, confidence);
    }

    /// <summary>
    /// The strips that are not in the answer. The one cause the lattice knows is a chord under 10 µm, which no draft with a
    /// buildable tip has, so every line here refuses the speed. A strip that is gone without a cause is named as that.
    /// </summary>
    internal static IReadOnlyList<string> StripsLeftOut(LatticeSolution solution, IReadOnlyList<StripLoad> strips, int expected)
    {
        var lines = new List<string>(solution.Exclusions);
        int unexplained = expected - Math.Min(solution.Strips.Count, strips.Count) - lines.Count;
        if (unexplained != 0) lines.Add(FormattableString.Invariant($"{unexplained} of {expected} strips without a cause"));
        return lines;
    }

    /// <summary>The polar of one strip as the drag of the run used it, asked again with everything that it reports.</summary>
    private static Func<StripLoad, int, PolarResult?> PolarAt(byte[] source, IReadOnlyList<StripLoad> strips, WaterRecord water, CancellationToken cancellation)
    {
        var sections = new Lazy<IReadOnlyDictionary<double, NeuralFoilSection>>(() =>
            RunPolarResolver.SectionsAt(source, strips.Select(s => Math.Abs(s.Eta)).Distinct().ToArray(), cancellation));
        return (strip, ncrit) =>
        {
            var section = sections.Value[Math.Abs(strip.Eta)];
            return new NeuralFoilPolarSource(_ => section).Sample(section.ProfileHash, strip.ReLocal, ncrit, strip.AlphaEff, water, cancellation);
        };
    }

    private AnalysisRun RunOf(Shared shared, OperatingPoint op, WaterRecord water, IReadOnlyList<StripLoad> strips) => new(
        shared.SourceBlake3[..16], shared.SourceBlake3, shared.SourceBlake3, new RunOutcome.Completed(), SweepRecords.TierVlmStrip, method.Method,
        method.Settings, RunRecord.SettingsHash(method.Settings),
        Freshness.Inputs(new SessionView(shared.SourceBlake3, shared.Parsed.SourceHash, shared.Parsed.SurfaceHash!, shared.Source, null, null, false)),
        water, op, shared.Reference, method.ReconciliationTolerance, strips, 0, new RunPlatform("local", "in-process", "10.0"));

    internal static WingEnvelopeReading EnvelopeOf(IReadOnlyList<StripLoad> strips, Func<StripLoad, double> zeroLift, Func<StripLoad, double> sweep, Func<StripLoad, double> width)
    {
        int judged = 0, outside = 0, notJudged = 0;
        double angle = 0, peak = double.NegativeInfinity, peakEta = 0, most = 0;
        // Per half: how far each strip stands out, and whether it is inside (null: not judged) or past the sweep limit alone.
        var seen = new List<(StripLoad Strip, bool? Inside, bool SweptOnly)>(strips.Count);
        foreach (var strip in strips)
        {
            // Only the tip strip and the strips of a corner blend are left unjudged by rule. Any other reason is no excuse.
            if (strip.Provisional && strip.ProvisionalReason is StripLoad.TipProvisionalReason or StripLoad.BlendProvisionalReason) { notJudged++; seen.Add((strip, null, false)); continue; }
            double zero = zeroLift(strip), swept = sweep(strip);
            judged++;
            // JudgeStrip compares with ">", which a missing number would pass.
            bool known = double.IsFinite(zero) && double.IsFinite(swept) && double.IsFinite(strip.AlphaEff) && double.IsFinite(strip.ClLocal);
            bool inside = known && MethodRecord.JudgeStrip(strip.AlphaEff, zero, strip.ClLocal, swept).Inside;
            if (!inside) outside++;
            seen.Add((strip, inside, known && !inside && MethodRecord.JudgeStrip(strip.AlphaEff, zero, strip.ClLocal, 0).Inside));
            angle = Math.Max(angle, Math.Abs(strip.AlphaEff - zero));
            most = Math.Max(most, Math.Abs(swept));
            if (strip.ClLocal > peak) { peak = strip.ClLocal; peakEta = Math.Abs(strip.Eta); }
        }
        int tipSwept = seen.GroupBy(s => s.Strip.Y >= 0).Sum(half => half.OrderByDescending(s => Math.Abs(s.Strip.Eta)).TakeWhile(s => s.Inside is null || s.SweptOnly).Count(s => s.SweptOnly));
        var unjudged = seen.Where(s => s.Inside is null || s.SweptOnly).Select(s => s.Strip).ToArray();
        return new(judged, outside, notJudged, angle, peak, peakEta, most) { TipSwept = tipSwept, UnjudgedArea = ShareOf(unjudged, strips, s => s.Chord * width(s)), UnjudgedLift = ShareOf(unjudged, strips, s => Math.Abs(s.ClLocal) * s.Chord * width(s)) };
    }

    /// <summary>Reads every strip at both Ncrit values. Only an upper Reynolds exceedance alone excuses a missing drag.</summary>
    internal static (WingDragState State, IReadOnlyList<string> Causes) DragStateOf(IReadOnlyList<StripLoad> strips, Func<StripLoad, int, PolarResult?> polarAt)
    {
        var causes = new SortedSet<string>(StringComparer.Ordinal);
        bool excused = true;
        foreach (var strip in strips)
            foreach (var (ncrit, cd) in new[] { (2, strip.CdNcrit2), (4, strip.CdNcrit4) })
            {
                if (cd.Value is not null) continue;
                string code = cd.UnavailableReason ?? "ANA-POLAR-UNAVAILABLE";
                bool range = code == "ANA-POLAR-RE-OUTSIDE";
                bool above = range && strip.ReLocal > WingBriefCompiler.AdmittedReMax;
                // The Reynolds code hides every other refusal of the same point, so the polar itself is asked for them.
                string? hidden = above ? RefusalBesideReynolds(polarAt, strip, ncrit) : null;
                causes.Add(hidden ?? (above ? "re-above-range" : range ? "re-below-range" : code));
                excused &= above && hidden is null;
            }
        return causes.Count == 0 && strips.Count > 0 ? (WingDragState.Assessed, [])
            : (excused && strips.Count > 0 ? WingDragState.AboveRange : WingDragState.NotAssessed, [.. causes]);
    }

    /// <summary>The angle of zero lift of the section of every strip. It does not depend on the speed.</summary>
    internal static IReadOnlyDictionary<double, double> ZeroLiftOf(byte[] source, IReadOnlyList<StripLoad> strips, CancellationToken cancellation)
    {
        double[] etas = [.. strips.Select(s => Math.Abs(s.Eta)).Distinct()];
        var samples = PanelMethod.SampleSections(source, etas, PanelMethod.DefaultPanelCount, cancellation);
        return etas.Select((eta, i) => (eta, SectionEstimator.Estimate(samples[i], 0, MethodRecord.ZeroLiftRe, cancellation).AlphaL0Deg)).ToDictionary(z => z.eta, z => z.AlphaL0Deg);
    }

    internal static WingEnvelopeReading EnvelopeOf(LatticeSolution solved, IReadOnlyList<StripLoad> strips, IReadOnlyDictionary<double, double> zeroLift) =>
        EnvelopeOf(strips, s => zeroLift[Math.Abs(s.Eta)], s => solved.Strips[s.J].SweepDeg, s => solved.Strips[s.J].Dy);

    private static double ShareOf(IEnumerable<StripLoad> part, IEnumerable<StripLoad> whole, Func<StripLoad, double> of) => part.Sum(of) / whole.Sum(of);

    /// <summary>True when a strip of the wing stands at or beyond a limit of the method record: 10 degrees from zero lift, a strip lift coefficient of 1.0, or its sweep.</summary>
    internal static bool IsAtOrBeyondMethod(WingEnvelopeReading reading)
    {
        var limits = MethodRecord.VlmStrip.Envelope;
        return !reading.InsideButTip || reading.MostFromZeroLiftDeg >= limits.AlphaEffFromZeroLiftMaxDeg || reading.PeakClLocal >= limits.ClLocalMax;
    }

    /// <summary>
    /// The outer part of the wing when its drag is missing for one cause alone: strips below the Reynolds numbers of the section data that reach
    /// from both tips inward without a gap. Null for any other cause, for a gap, and where a station of the pressure screen would lie in them.
    /// </summary>
    internal static WingSlowTip? SlowTipOf(byte[] source, IReadOnlyList<StripLoad> strips, WaterRecord water, Func<StripLoad, double> width, double outermostScreen, Func<StripLoad, bool> swept, CancellationToken cancellation)
    {
        var polar = PolarAt(source, strips, water, cancellation);
        bool Lacks(StripLoad s) => s.CdNcrit2.Value is null || s.CdNcrit4.Value is null;
        bool Slow(StripLoad s) => s.ReLocal < WingBriefCompiler.AdmittedReMin && new[] { (2, s.CdNcrit2), (4, s.CdNcrit4) }.All(c => c.Item2.Value is not null || c.Item2.UnavailableReason == "ANA-POLAR-RE-OUTSIDE" && RefusalBesideReynolds(polar, s, c.Item1) is null);
        return strips.Where(Lacks).All(Slow) ? SlowTipOf(strips, Lacks, width, outermostScreen, swept) : null;
    }

    /// <summary>The outer part that <paramref name="slow"/> marks, or null without one, with a gap in it, or where it holds a station of the pressure screen.</summary>
    internal static WingSlowTip? SlowTipOf(IReadOnlyList<StripLoad> strips, Func<StripLoad, bool> slow, Func<StripLoad, double> width, double outermostScreen, Func<StripLoad, bool> swept)
    {
        var outer = strips.Where(slow).ToArray();
        if (outer.Length == 0) return null;
        foreach (var half in strips.GroupBy(s => s.Y >= 0))
            if (half.OrderByDescending(s => Math.Abs(s.Eta)).TakeWhile(slow).Count() != half.Count(slow)) return null;
        if (outer.Min(s => Math.Abs(s.Eta)) <= outermostScreen) return null;
        var unjudged = strips.Where(s => slow(s) || s.Provisional || swept(s)).ToArray();
        double Area(StripLoad s) => s.Chord * width(s);
        double Lift(StripLoad s) => Math.Abs(s.ClLocal) * Area(s);
        return new(ShareOf(outer, strips, width), ShareOf(outer, strips, Area)) { LiftShare = ShareOf(outer, strips, Lift), UnjudgedShare = Math.Max(ShareOf(unjudged, strips, Area), ShareOf(unjudged, strips, Lift)) };
    }

    /// <summary>True when the drag is missing for one cause alone: a Reynolds number above the section data.</summary>
    internal static bool IsAboveDragRange(byte[] source, IReadOnlyList<StripLoad> strips, WaterRecord water, CancellationToken cancellation) =>
        DragStateOf(strips, PolarAt(source, strips, water, cancellation)).State == WingDragState.AboveRange;

    private static string? RefusalBesideReynolds(Func<StripLoad, int, PolarResult?> polarAt, StripLoad strip, int ncrit)
    {
        try
        {
            if (polarAt(strip, ncrit) is not { } polar) return "ANA-POLAR-UNAVAILABLE";
            var rest = polar with { OutsideBracketReasons = polar.OutsideBracketReasons.Where(r => !r.StartsWith("Re ", StringComparison.Ordinal)).ToArray() };
            return rest.AvailabilityCode ?? (polar.Sample.Cd is > 0 and < double.PositiveInfinity ? null : "ANA-POLAR-CD-UNAVAILABLE");
        }
        catch (ContractError error) when (error.Code.StartsWith("ANA-POLAR-", StringComparison.Ordinal)) { return error.Code; }
    }

    /// <summary>At least two measured speeds have a drag, and at least one of them is stated.</summary>
    internal static bool EnoughDrag(IReadOnlyList<WingDraftPoint> points)
    {
        var known = points.Where(p => p.Drag == WingDragState.Assessed).DistinctBy(p => p.SpeedKn).ToArray();
        return known.Length >= 2 && known.Any(p => p.Stated);
    }

    internal static IEnumerable<WingDraftReason> PointReasons(WingDraftPoint point)
    {
        if (point.AlphaDeg is null)
        {
            yield return new("trim", point.SpeedKn, point.DragCauses.FirstOrDefault());
            yield break;
        }
        if (point.StripsLeftOut.Count > 0) yield return new("strips-left-out", point.SpeedKn, string.Join("; ", point.StripsLeftOut));
        if (!(Math.Abs(point.LiftNewtons - point.RequiredLiftNewtons ?? double.NaN) <= LiftTolerance * point.RequiredLiftNewtons)) yield return new("lift", point.SpeedKn);
        if (point.Envelope is not { Inside: true }) yield return new("envelope", point.SpeedKn);
        if (!(point.CavitationMargin > 0)) yield return new("cavitation", point.SpeedKn, point.Cavitation?.Reason);
        if (point.Drag == WingDragState.NotAssessed) yield return new("drag", point.SpeedKn, string.Join(",", point.DragCauses));
    }

    internal static IReadOnlyList<WingLimitResult> JudgeLimits(IReadOnlyList<WingLimit> limits, WingEstimates size, CouncilSourceAssessment tip)
    {
        double root = tip.RootChordMeters!.Value, corner = tip.CornerChordMeters!.Value, flat = tip.FlatTipEdgeMeters!.Value;
        var results = new List<WingLimitResult>();
        foreach (var limit in limits)
        {
            (string Name, double Value, int Decimals)[] measured = limit.Kind switch
            {
                WingLimitKind.Span => [("span-with-tip-caps", size.OverallSpanMeters * 1000, 3)],
                WingLimitKind.AspectRatio => [("aspect-ratio-without-tip-caps", size.AspectRatio, 4)],
                WingLimitKind.Area => [("area", size.AreaSquareMeters * 10_000, 2)],
                WingLimitKind.RootChord => [("root-chord", root * 1000, 3)],
                WingLimitKind.TipChord => [("tip-chord-before-rounding", corner * 1000, 3), ("straight-tip-edge", flat * 1000, 3)],
                _ => [("tip-chord-before-rounding", 100 * corner / root, 4), ("straight-tip-edge", 100 * flat / root, 4)]
            };
            foreach (var (name, value, decimals) in measured)
            {
                double shown = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
                results.Add(new(limit, name, shown, limit.Relation switch
                {
                    WingLimitRelation.Below => shown < limit.Value,
                    WingLimitRelation.AtMost => shown <= limit.Value,
                    WingLimitRelation.Above => shown > limit.Value,
                    WingLimitRelation.AtLeast => shown >= limit.Value,
                    _ => null
                }));
            }
        }
        return results;
    }

    private static WingTrailingEdge TrailingEdgeOf(byte[] source, CancellationToken cancellation)
    {
        var surface = Placement.Surface(source, "draft", 0, cancellation);
        var (least, at, greatest) = StlExport.TrailingEdge(surface);
        return new(least, at, greatest, surface.Sections.Min(s => s.Eta), surface.Sections.Max(s => s.Eta));
    }
}

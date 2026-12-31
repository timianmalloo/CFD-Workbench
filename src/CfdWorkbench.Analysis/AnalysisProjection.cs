using System.Globalization;
using CfdWorkbench.Core;
using CfdWorkbench.Analysis.NeuralFoil;

namespace CfdWorkbench.Analysis;

/// <summary>Read-only inputs absent from the durable run. A missing verdict remains indeterminate.</summary>
public sealed record ProjectionContext(IReadOnlyList<StripVerdict>? Verdicts = null,
    IReadOnlyList<StationFrame>? Stations = null, double? RootThicknessRatio = null,
    RunIntegrity Integrity = RunIntegrity.Intact, AnalysisRun? PreviousCompleted = null,
    IReadOnlySet<string>? HiddenLayers = null, IReadOnlyList<Loads.Vec>? StripNormals = null, string? FeedUnavailable = null,
    byte[]? Source = null, SectionTierResult? SectionTier = null,
    RevisionLabel? Revision = null, string? HistoricalText = null, string? SectionFailureCode = null,
    bool RoundedTipCap = false, IReadOnlyList<TipBlendSpan>? TipBlends = null,
    UnitPreferences? UnitPreferences = null, WingDesign.WingShapeStep? ArchTurn = null);

/// <summary>What the Compare projection reads besides the two runs: freshness, units, the coefficient source, the outcome of recording.</summary>
public sealed record CompareContext(CurrentInputs Current, Units Units, Func<AnalysisRun, Coefficients> Values, Func<string, int?> Ordinal)
{
    public UnitPreferences EffectiveUnitPreferences => UnitPreferences ?? Analysis.UnitPreferences.ScientificLegacy(Units);
    public UnitPreferences? UnitPreferences { get; init; }
    /// <summary>The recorded or read record, when the pair was compared (null before, or when blocked).</summary>
    public Compare.CompareResult? Result { get; init; }
    /// <summary>How the stored record re-verified, when there is one.</summary>
    public DiscrepancyIntegrity? Integrity { get; init; }
    /// <summary>Recording was refused (for example <c>DOC-SIZE</c>): the reason and the stable code. No delta is shown.</summary>
    public string? ErrorReason { get; init; }
    public string? ErrorCode { get; init; }
    public RunIntegrity BaseIntegrity { get; init; } = RunIntegrity.Intact;
    public RunIntegrity ComparedIntegrity { get; init; } = RunIntegrity.Intact;
    /// <summary>The run's envelope verdict sentence (for example <c>MethodRecord.JudgeRun</c>), or null when it cannot be derived.</summary>
    public Func<AnalysisRun, string?>? EnvelopeVerdict { get; init; }
    /// <summary>The key an estimator run at the current inputs would have (null: no estimator run is Current), for the estimator column's freshness.</summary>
    public string? EstimatorCurrentKey { get; init; }
}

/// <summary>
/// Pure projection of a shown pair into the Compare pane (design a3d-compare.md 2, 5). The deltas are always recomputed from the
/// two runs in the shown orientation with <see cref="Compare.Lines"/>; a stored record only supplies the status and the integrity.
/// </summary>
public static class CompareProjection
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private const double LbfPerNewton = 0.224808943099711;

    public static CompareViewModel Build(AnalysisRun? a, AnalysisRun? b, CompareContext context)
    {
        if (a is null || b is null)
            return new(CompareState.NoSecondRun, "", null, [Labels.NeedsTwoRuns], null, null, [], [], null);
        var columns = (Column(a, context), Column(b, context));
        if (a.Outcome is RunOutcome.Failed || b.Outcome is RunOutcome.Failed)
            return new(CompareState.FailedRun, "", null, [Labels.FailedRunCompare], columns.Item1, columns.Item2, [], [], null);
        if (context.BaseIntegrity != RunIntegrity.Intact || context.ComparedIntegrity != RunIntegrity.Intact)
            return new(CompareState.Unavailable, "", null, [Labels.RunFailedCheck], columns.Item1, columns.Item2, [], [], null);
        var inputs = Inputs(a, b, context);
        var notices = new List<string>();
        if (columns.Item1.Historical || columns.Item2.Historical) notices.Add(Labels.HistoricalCompareNote);
        if (context.ErrorReason is { } reason)
            return new(CompareState.Error, "", null, [Labels.NotRecorded(reason, context.ErrorCode ?? "ANA-UNEXPECTED")], columns.Item1, columns.Item2, inputs, [], null);
        var blocks = Compare.Compatibility(a, b);
        if (Compare.DimensionalApplies(blocks))
            return ReferenceDiffers(a, b, context, columns, inputs, notices, string.Join(", ", blocks[0].Fields));
        if (blocks.Count > 0)
        {
            notices.InsertRange(0, blocks.Select(block => block.Reason switch
            {
                BlockReason.Reference => Labels.DeltaBlockedReference(string.Join(", ", block.Fields)),
                BlockReason.Point => Labels.DeltaBlockedPoint(string.Join(", ", block.Fields)),
                _ => Labels.DeltaBlockedWater(string.Join(", ", block.Fields))
            }));
            return new(CompareState.Blocked, "", null, notices, columns.Item1, columns.Item2, inputs, [], Labels.CompareFootnote);
        }
        IReadOnlyList<DiscrepancyLine> lines;
        try { lines = Compare.Lines(a, b, CompareRule.Current, context.Values); }
        catch (ContractError)
        {
            notices.Insert(0, Labels.QuantityUnavailable("CL, CDi or e", columns.Item1.Title + " or " + columns.Item2.Title));
            return new(CompareState.Unavailable, "", null, notices, columns.Item1, columns.Item2, inputs, [], null);
        }
        bool estimator = a.Tier == WingEstimator.TierId || b.Tier == WingEstimator.TierId;
        var outputs = lines.Select(line => Output(line, estimator)).ToList();
        outputs.AddRange(Loads(a, b, context));
        var cl = lines[0];
        string headlineDelta = cl.Delta is { } delta ? Percent(delta) : DeltaText(cl, false);
        string headline = a.Tier != b.Tier && a.Inputs.AcceptedId == b.Inputs.AcceptedId ? Labels.TiersHeadline(headlineDelta) : Labels.RevisionsHeadline(headlineDelta);
        string? status = context.Result is { Record: not null } result ? result.Created ? Labels.RecordStored : Labels.RecordRead : null;
        switch (context.Integrity)
        {
            case DiscrepancyIntegrity.NoLongerReproduces or DiscrepancyIntegrity.PayloadFailedCheck: notices.Insert(0, Labels.RecordNoLongerReproduces); break;
            case DiscrepancyIntegrity.RunFailedCheck: notices.Insert(0, Labels.RunFailedCheck); break;
            case DiscrepancyIntegrity.RuleUnknown:
                var rule = context.Result?.Record?.Rule;
                notices.Insert(0, Labels.RuleUnknown(rule?.Id ?? "", rule?.Version ?? ""));
                break;
        }
        return new(CompareState.Compatible, headline, status, notices, columns.Item1, columns.Item2, inputs, outputs, Labels.CompareFootnote);
    }

    private static CompareColumn Column(AnalysisRun run, CompareContext context)
    {
        bool current = IsCurrent(run, context);
        string chip = TierChip(run);
        string title = $"r{context.Ordinal(run.Inputs.AcceptedId)?.ToString(Inv) ?? "?"} · {chip}";
        return new CompareColumn(run.RunId, title, chip, run.Method.Id + " " + run.Method.Version, current ? "Current" : "Historical", !current);
    }

    // ANA-07: a run is Current when its recomputed key equals the key of the current inputs for its own method.
    private static bool IsCurrent(AnalysisRun run, CompareContext context) => run.Tier == WingEstimator.TierId
        ? context.EstimatorCurrentKey is { } key && RunRecord.RecomputedKey(run) == key
        : RunRecord.RecomputedKey(run) == Freshness.CurrentKey(context.Current);

    private static string TierChip(AnalysisRun run) => run.Tier == WingEstimator.TierId ? Labels.EstimatorChip : Labels.VlmChip;

    private static IReadOnlyList<CompareInputRow> Inputs(AnalysisRun a, AnalysisRun b, CompareContext context)
    {
        var rows = new List<CompareInputRow>();
        void Add(string field, Func<AnalysisRun, string> value) => rows.Add(new CompareInputRow(field, value(a), value(b), value(a) != value(b)));
        Add("Revision", run => "r" + (context.Ordinal(run.Inputs.AcceptedId)?.ToString(Inv) ?? "?"));
        Add("Tier", TierChip);
        Add("Method", run => run.Method.Id + " " + run.Method.Version + (run.Tier == WingEstimator.TierId ? " · " + Labels.EstimatorNotValidated : ""));
        Add("Envelope", run => run.Settings.Envelope + (context.EnvelopeVerdict?.Invoke(run) is { } verdict ? " · " + verdict : ""));
        Add("Settings", run => run.SettingsHash[..12]);
        Add("Lattice", run => run.Tier == WingEstimator.TierId ? "none" : run.Settings.NSpanPerHalf + " × " + run.Settings.NChord);
        var prefs = context.EffectiveUnitPreferences;
        Add("Speed", run => Num(Labels.Speed(run.Op.Speed, prefs), "0.###") + " " + Labels.SpeedUnit(prefs));
        Add("α", run => Num(run.Op.AlphaDeg, "0.##") + "°");
        Add("Depth h_ref", run => run.Op.HRef is { } h ? Num(Labels.Depth(h, prefs), "0.###") + " " + Labels.DepthUnit(prefs) : "not set");
        Add("Datum", run => run.Op.Datum);
        Add("Water", run => Num(run.Water.TemperatureC, "0.##") + " °C · " + Num(run.Water.SalinityGPerKg, "0.###") + " g/kg");
        Add("ρ", run => Num(run.Water.Rho, "0.###") + " kg/m³");
        Add("ν", run => Num(run.Water.Nu, "0.#####E+0") + " m²/s");
        Add("S_ref", run => Num(run.Reference.SRef, "0.####") + " m²");
        Add("b_ref", run => Num(run.Reference.BRef, "0.###") + " m");
        Add("c_ref", run => Num(run.Reference.CRef, "0.###") + " m");
        Add("Moment datum", run => run.Reference.MomentDatum);
        Add("Axes", run => run.Reference.Axes);
        Add("Omissions", run => run.Tier == WingEstimator.TierId
            ? "elliptic loading assumed (e = 1); no viscous drag" : Labels.NotModelled(run.Op.HRef.HasValue));
        Add("Freshness", run => IsCurrent(run, context) ? "Current" : "Historical");
        return rows;
    }

    private static CompareOutputRow Output(DiscrepancyLine line, bool estimator)
    {
        string quantity = line.Quantity;
        string delta = DeltaText(line, estimator && quantity == "CDi");
        string spoken = line.Delta is { } value
            ? $"{quantity}, delta {(value < 0 ? "minus" : "plus")} {Math.Abs(value * 100).ToString("0.00", Inv)} percent of base"
            : $"{quantity}, {delta}";
        return new CompareOutputRow(quantity, Num(line.Base, quantity == "CDi" ? "0.00000" : "0.0000"),
            Num(line.Compared, quantity == "CDi" ? "0.00000" : "0.0000"), delta,
            estimator && quantity == "CDi" ? Labels.EstimatorCdiNote : null, spoken, line.Base, line.Compared, line.Delta);
    }

    private static string DeltaText(DiscrepancyLine line, bool estimatorCdi)
    {
        if (line.Delta is { } delta) return Percent(delta) + (estimatorCdi ? " " + Labels.EstimatorCdiNote : "");
        return line.Undefined switch
        {
            Compare.BaseZero => Labels.UndefinedBaseZero,
            Compare.BaseFloor => Labels.UndefinedBelowFloor(line.Quantity switch
            {
                "CL" => Num(Compare.ClFloor, "0.#####E+0"), "CDi" => Num(Compare.CdiFloor, "0.#####E+0"), _ => Num(Compare.EFloor, "0.#####E+0")
            }),
            Compare.EIllConditioned => Labels.UndefinedE,
            _ => line.NotCompared is not null ? Labels.EstimatorENotCompared : "—"
        };
    }

    // L and D_i side by side with no delta: at a compatible pair they differ by the same fraction as CL and CDi (design 1.4).
    private static IEnumerable<CompareOutputRow> Loads(AnalysisRun a, AnalysisRun b, CompareContext context)
    {
        var prefs = context.EffectiveUnitPreferences;
        string unit = Labels.ForceUnit(prefs);
        double scale = Labels.Force(1.0, prefs);
        var first = Compare.Dimensional(a, context.Values(a));
        var second = Compare.Dimensional(b, context.Values(b));
        foreach (var (name, x, y) in new (string, double?, double?)[] { ("L", first.L, second.L), ("D_i", first.Di, second.Di) })
        {
            double? shownFirst = x * scale, shownSecond = y * scale;
            yield return new CompareOutputRow(name, Num(shownFirst, "0.##") + " " + unit, Num(shownSecond, "0.##") + " " + unit, "—", Labels.LoadNote,
                name + ", no delta", shownFirst, shownSecond, null);
        }
    }

    // Only S_ref, b_ref, c_ref or the moment datum differ (design 12): the coefficient deltas stay blocked, e is not compared, and
    // L and D_i carry a delta from each run's own q · S_ref. Derived on read; nothing is recorded.
    private static CompareViewModel ReferenceDiffers(AnalysisRun a, AnalysisRun b, CompareContext context, (CompareColumn, CompareColumn) columns,
        IReadOnlyList<CompareInputRow> inputs, List<string> notices, string fields)
    {
        notices.Insert(0, Labels.DeltaBlockedReferenceDimensional(fields));
        bool estimator = a.Tier == WingEstimator.TierId || b.Tier == WingEstimator.TierId;
        var prefs = context.EffectiveUnitPreferences;
        string unit = Labels.ForceUnit(prefs);
        double scale = Labels.Force(1.0, prefs);
        Coefficients x = context.Values(a), y = context.Values(b);
        CompareOutputRow Coefficient(string quantity, double? first, double? second, string format) => new(quantity, Num(first, format), Num(second, format),
            Labels.ReferenceDiffersCell, estimator && quantity == "CDi" ? Labels.EstimatorCdiNote : null, quantity + ", blocked, reference differs", first, second, null);
        double? E(AnalysisRun run, Coefficients c) => run.Tier == WingEstimator.TierId ? null : c.E;
        var outputs = new List<CompareOutputRow>
        {
            Coefficient("CL", x.Cl, y.Cl, "0.0000"), Coefficient("CDi", x.Cdi, y.Cdi, "0.00000"),
            new("e", Num(E(a, x), "0.000"), Num(E(b, y), "0.000"), Labels.ENotComparedSpan, null, "e, not compared", E(a, x), E(b, y), null)
        };
        // The floors in newtons are the coefficient floors through the same Compare.Dimensional (one formula).
        var floor = Compare.Dimensional(a, new Coefficients(Compare.ClFloor, Compare.CdiFloor, null));
        var lines = Compare.DimensionalLines(a, b, context.Values)!;
        foreach (var line in lines)
        {
            bool drag = line.Quantity == "D_i";
            string floorText = drag ? Labels.DimensionalFloorDrag(Num(floor.Di * scale, "G3"), unit) : Labels.DimensionalFloorLift(Num(floor.L * scale, "G3"), unit);
            string delta = line.Delta is { } value ? Percent(value) + (estimator && drag ? " " + Labels.EstimatorCdiNote : "") : line.Undefined switch
            {
                Compare.BaseZero => Labels.UndefinedBaseZero,
                Compare.BaseFloor => Labels.UndefinedBelowFloor(floorText),
                _ => "—"
            };
            string Cell(double? number, CompareColumn column) => number is { } v
                ? Num(v * scale, "0.##") + " " + unit : Labels.QuantityUnavailable(line.Quantity, column.Title);
            string spoken = line.Delta is { } d
                ? $"{line.Quantity}, delta {(d < 0 ? "minus" : "plus")} {Math.Abs(d * 100).ToString("0.00", Inv)} percent of base" : $"{line.Quantity}, {delta}";
            outputs.Add(new CompareOutputRow(line.Quantity, Cell(line.Base, columns.Item1), Cell(line.Compared, columns.Item2), delta, Labels.DimensionalNote,
                spoken, line.Base * scale, line.Compared * scale, line.Delta));
        }
        var lift = lines[0];
        string headlineDelta = lift.Delta is { } delta0 ? Percent(delta0) : lift.Undefined switch
        {
            Compare.BaseZero => Labels.UndefinedBaseZero,
            Compare.BaseFloor => Labels.UndefinedBelowFloor(Num(floor.L * scale, "G3") + " " + unit),
            _ => "—"
        };
        return new(CompareState.ReferenceDiffers, Labels.DimensionalHeadline(headlineDelta), Labels.DimensionalNotRecorded, notices, columns.Item1, columns.Item2,
            inputs, outputs, Labels.CompareFootnote);
    }

    private static string Percent(double fraction)
    {
        string text = Math.Abs(fraction * 100).ToString("0.00", Inv);
        return (fraction < 0 ? "−" : "+") + text + " %";
    }

    private static string Num(double? value, string format) => value is { } v ? v.ToString(format, Inv) : "—";
}

/// <summary>Pure projection of the selected run into rows, chart points and layer data.</summary>
public static class AnalysisProjection
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    // COPY-250/251 (Ruling 101): a value cell that cannot be computed reads "Unavailable — <reason>", the reason being the code's own.
    private const string NoVerdictReason = "ANA-VERDICT-MISSING";
    private const string SurrogateLabel = Labels.SurrogateAccuracy;
    private enum VerdictState { Inside, Outside, Provisional, Indeterminate }

    public static AnalysisViewModel Build(AnalysisRun? run, CurrentInputs current, Units units) => Build(run, current, units, null);

    public static AnalysisViewModel Build(AnalysisRun? run, CurrentInputs current, Units units, ProjectionContext? context)
    {
        ArgumentNullException.ThrowIfNull(current);
        context ??= new ProjectionContext();
        // This projection words VLM + strip results (the tier chip, the strip tables). Another tier's run, an estimator run, has
        // no strips: it reads as no result here and is shown by CompareProjection, never labelled as a VLM result.
        if (run is not null && run.Tier != "vlm-strip") run = null;
        if (run is null) return new(RunState.NoResult, "Analysis: no result", null, null,
            [new ResultGroup("Wing result", [Row("Result", Labels.NoResult)])], [], null);
        if (context.Integrity != RunIntegrity.Intact || RunRecord.ContentHash(run) != run.ContentHash)
            return new(RunState.Unavailable, "Analysis: Unavailable", null, null,
                [new ResultGroup("Wing result", [Row("Result", Labels.PayloadFailed, note: Labels.TamperedNote)])], [], run.RunKey);
        if (run.Outcome is RunOutcome.Failed failed)
        {
            string error = $"Analysis failed — {failed.Reason} ({failed.Code}). The previous result is kept as Historical.";
            if (context.PreviousCompleted is { } previous)
            {
                var old = Build(previous, current, units, context with { PreviousCompleted = null });
                // COPY-279: the chip reads Historical while a failed attempt shows the previous result.
                var kept = old.Groups.Select(group => group with
                {
                    Rows = [.. group.Rows.Select(row => row.Label == "Tier" ? row with { Value = Labels.HistoricalChip } : row)]
                }).ToArray();
                return old with { State = RunState.Failed, StatusText = "Analysis: Failed", ErrorCard = error,
                    Banner = "Historical — previous result", Groups = kept };
            }
            return new(RunState.Failed, "Analysis: Failed", null, error,
                [new ResultGroup("Wing result", [Row("Result", Labels.UnavailableBecause(failed.Reason), note: error)])], [], run.RunKey);
        }

        bool isCurrent = RunRecord.RecomputedKey(run) == Freshness.CurrentKey(current);
        string? banner = isCurrent ? null : context.HistoricalText ?? "Historical — " + string.Join(", ", Freshness.WhatChanged(run, current));
        double q = 0.5 * run.Water.Rho * run.Op.Speed * run.Op.Speed;
        int missingCd = run.Strips.Count(strip => strip.CdNcrit2.Value is null || strip.CdNcrit4.Value is null);
        double a = VortexLattice.ToRadians(run.Op.AlphaDeg);
        double lift = run.Strips.Sum(s => -s.Fx * Math.Sin(a) + s.Fz * Math.Cos(a));
        var coefficients = WingCoefficients.Of(run);
        double? cl = coefficients.Cl;
        StripValue induced = Loads.InducedDrag(run);
        double? drag = induced.Value;
        string inducedReason = induced.UnavailableReason ?? "ANA-INDUCED-DRAG-MISSING-AREA";
        StripValue profile2 = Loads.ProfileDrag(run, 2), profile4 = Loads.ProfileDrag(run, 4);
        StripValue wing2 = Loads.WingDrag(run, 2), wing4 = Loads.WingDrag(run, 4);
        double? cdi = coefficients.Cdi;
        double? e = coefficients.E;
        var derived = OperatingPoints.Derive(run.Op, run.Water, run.Reference.CRef);
        SectionTierResult? section = context.SectionTier;
        string? sectionFailure = context.SectionFailureCode;
        if (section is null && context.Source is { } source)
        {
            try { section = SectionTier.Derive(run, source); }
            catch (ContractError error) { sectionFailure = error.Code; }
        }
        var prefs = context.UnitPreferences ?? UnitPreferences.ScientificLegacy(units);
        bool depth = run.Op.HRef.HasValue;
        double? shallowHc = ShallowDepthOverChord(run, context.Stations);
        bool shallow = shallowHc.HasValue;
        var groups = new List<ResultGroup>();
        groups.Add(new("Wing result", [
            Row("Tier", isCurrent ? Labels.VlmChip : Labels.HistoricalChip),
            Row("CL", Val(cl, "0.000", q > 0 ? "ANA-REFERENCE-AREA-MISSING" : "ANA-SPEED-NOT-POSITIVE"), note: "Wing only · S_ref " + Num(run.Reference.SRef, "0.####") + " m²"),
            Row("Envelope", RunVerdict(context, run.Strips)),
            Row("CDi (Trefftz)", Val(cdi, "0.00000", inducedReason)),
            Row("e (computed)", Val(e, "0.000", "ANA-OSWALD-UNDEFINED"), note: EAdvisory(e, run.Settings)),
            Force("Lift L", lift, prefs), Force("Induced drag", drag, prefs, reason: inducedReason),
            WingDragRow(wing2, wing4, prefs, run.Settings.Polar is null, missingCd, LowStrips(run)),
            WingRatioRow(lift, wing2, wing4, LowStrips(run)),
            Row("CL/CD", run.Settings.Polar is null ? Loads.TotalDragReason : Labels.TotalDragMissingWithProfile),
            Row("Basis", "b " + Num(run.Reference.BRef, "0.###") + " m · moment datum: " + run.Reference.MomentDatum + " · " + Labels.BodyAxes)
        ]));
        groups.Add(new("Conditions", [
            Row("Speed", Num(Labels.Speed(run.Op.Speed, prefs), "0.00"), Labels.SpeedUnit(prefs)),
            Row("α", Num(run.Op.AlphaDeg, "0.00"), "°"),
            Row("q", Derived(derived.Q, "0.##"), "Pa"), Row("Re_ref", Derived(derived.ReRef, "0.###E+0")),
            Row("h/c", Derived(derived.DepthOverChord, "0.00")), Row("Fr_h", Derived(derived.FroudeDepth, "0.00")),
            Row("σ", Derived(derived.Sigma, "0.00")),
            Row("V_crit", section?.Cavitation.CriticalSpeed is { } vcrit
                ? Num(Labels.Speed(vcrit, prefs), "0.###")
                : section?.Cavitation.Reason == StripLoad.TipProvisionalReason ? Labels.TipNotJudged // Ruling 142: every station is a tip strip
                : depth ? Labels.NoVcrit : "Unavailable — depth not set",
                section?.Cavitation.CriticalSpeed is null ? null : Labels.SpeedUnit(prefs),
                section?.Cavitation.CriticalSpeed is null ? null : PanelMethod.ModelLabel +
                    (section.GoverningProvisional ? " · " + Labels.Provisional : "") +
                    Labels.NotJudgedSuffix(section))
        ]));
        var blends = TipBlends(context);
        int? fewestBlendStrips = blends.Count == 0 ? null
            : blends.Min(blend => run.Strips.Count(strip => strip.Eta > blend.StartEta)); // starboard strips inside each blend
        var basis = new List<ResultRow>
        {
            Row("Confidence", "Computed estimate · Model uncertainty not quantified"),
            Row("Method", run.Method.Id + " " + run.Method.Version),
            Row("Lattice", run.Settings.NSpanPerHalf + " × " + run.Settings.NChord + " " + run.Settings.SpanSpacing + "/" + run.Settings.ChordSpacing,
                note: fewestBlendStrips < Labels.MinBlendStrips ? Labels.LatticeClaim(run.Settings, fewestBlendStrips)
                    : Labels.DefaultLattice(run.Settings) ? Labels.VerifiedLattice : Labels.NearFieldFlag),
            Row("Basis", Labels.FixedVlm(depth && !shallow)), Row("Not modelled", Labels.NotModelled(depth && !shallow))
        };
        bool roundedTipCap = context.RoundedTipCap || (context.Source is { } tipSrc && FoilSource.Parse(tipSrc).Authored().Tip == "rounded");
        if (roundedTipCap) basis.Add(Row("Tip cap", Labels.RoundedTipCapNotice));
        if (blends.Count > 0) basis.Add(Row("Tip corners", Labels.TipCornersDisclosure));
        if ((context.ArchTurn ?? (context.Source is { } drawn ? WingDesign.WingShapeSteps.ArchTurn(drawn, run.Settings.SpanSpacing, run.Settings.NSpanPerHalf) : null)) is { } bend) basis.Add(Row("Shape", Labels.LatticeStep(bend.Channel, bend.SpanMm)));
        if (depth)
        {
            double h = run.Op.HRef!.Value;
            if (shallowHc is { } hc) basis.Add(Row("Depth basis", $"Deep-water result; free surface not modelled (h/c = {Num(hc, "0.00")}, Fr_h = {Derived(derived.FroudeDepth, "0.00")}; effects measured below h/c 5)"));
            basis.Add(Row("Ventilation", "Static geometry; steady analysis cannot predict ventilation onset; onset is dynamic and hysteretic"));
            if (context.Stations is { Count: > 0 })
            {
                double tipDepth = h - context.Stations.Max(s => s.ElevationMeters);
                basis.Add(Row("Tip depth", tipDepth > 0 ? Num(tipDepth, "0.###") : "Unavailable — surface piercing", tipDepth > 0 ? "m" : null));
            }
            else basis.Add(Row("Tip depth", Labels.TipDepthMissing));
        }
        groups.Add(new("Labels", basis));

        double? centre = CentreOfLift(run, a), rootMoment = RootBending(run);
        groups.Add(new("Loads", [
            Row("Safety", "Loads are hydrodynamic estimates. Not a structural assessment. Strength, stiffness and fatigue are not evaluated."),
            Force("Lift (Wing only)", lift, prefs, "near field, Σ strips"),
            Row("Centre of lift, half span", Val(centre, "0.###", "ANA-CENTRE-OF-LIFT-UNDEFINED"), "m", "from the root plane"),
            Row("Root bending moment", Val(rootMoment, "0.###", "ANA-ROOT-MOMENT-MISSING-WIDTH"), "N·m", Labels.RootMoment),
            Row("Wing loading L/S_ref", run.Reference.SRef > 0 ? Num(lift / run.Reference.SRef / 1000, "0.###") : Labels.UnavailableBecause("ANA-REFERENCE-AREA-MISSING"), "kPa"),
            Row("Moment about attachment point", Loads.AttachmentReason),
            DragBandRow("Profile drag", profile2, profile4, prefs, run.Settings.Polar is null ? Labels.NoPolar : null,
                Labels.ProfileDragNote + " · " + SurrogateLabel, null, run.Strips.Count(strip => strip.CdNcrit2.Value is null || strip.CdNcrit4.Value is null), LowStrips(run)),
            WingDragRow(wing2, wing4, prefs, run.Settings.Polar is null, missingCd, LowStrips(run)),
            WingRatioRow(lift, wing2, wing4, LowStrips(run)),
            Row("Structural", "Structural: Not assessed", note: Labels.StructuralList),
            Row("t/c (root)", context.RootThicknessRatio.HasValue ? Num(context.RootThicknessRatio.Value * 100, "0.#") : Labels.ThicknessMissing,
                context.RootThicknessRatio.HasValue ? "%" : null),
            Row("EI/EI_ref ∝ (t/c)³", context.RootThicknessRatio.HasValue ? Num(Math.Pow(context.RootThicknessRatio.Value / 0.10, 3), "0.###") : Labels.ThicknessMissing)
        ]));
        groups.Add(new("Strips", run.Strips.Select(s => Row("Strip " + s.J + " · η " + Num(s.Eta, "0.###"),
            "Cl_local " + Num(s.ClLocal, "0.###") + " · α_eff " + Num(s.AlphaEff, "0.##") + "° · Re_local " + Num(s.ReLocal, "0.###E+0"),
            note: VerdictText(s, context))).ToArray()));
        groups.Add(new("Section (2D)", SectionRows(section, sectionFailure)));
        var provenance = new List<ResultRow>
        {
            Row("Run", run.RunId + " · " + run.Outcome.GetType().Name + " · " + run.RunKey),
            Row("Method", run.Method.Id + " " + run.Method.Version + " · " + run.Settings.NSpanPerHalf + " × " + run.Settings.NChord),
            Row("Polar method", run.Settings.Polar is null ? Labels.NoPolar : NeuralFoilPolarSource.Method.Id),
            Row("Inputs", "revision " + (context.Revision is { } revision ? "r" + revision.Ordinal.ToString(Inv) : run.Inputs.AcceptedId) +
                " · surface " + run.Inputs.SurfaceHash + " · profiles " + string.Join(", ", run.Inputs.ProfileHashes) +
                " · evaluator " + run.Inputs.Evaluator),
            Row("Water", Num(run.Water.SalinityGPerKg, "0.#####") + " g/kg · " + Num(run.Water.TemperatureC, "0.##") +
                " °C · ρ " + Num(run.Water.Rho, "0.###") + " kg/m³ · ν " + Num(run.Water.Nu, "0.#####E+0") +
                " m²/s · p_v " + Num(run.Water.Pv / 1000, "0.####") + " kPa · " + run.Water.Source),
            Row("Operating point", Num(run.Op.Speed, "0.###") + " m/s · p_atm " + Num(run.Op.PAtm / 1000, "0.###") +
                " kPa · α " + Num(run.Op.AlphaDeg, "0.##") + "° · datum " + run.Op.Datum),
            Row("Run key", RunRecord.RecomputedKey(run)), Row("Content hash", RunRecord.ContentHash(run)),
            Row("Water table hash", run.Water.TableHash), Row("Settings hash", run.SettingsHash)
        };
        if (banner is not null) provenance.Add(Row("Changed since", banner));
        groups.Add(new("Provenance", provenance));
        return new(isCurrent ? RunState.Current : RunState.Historical, isCurrent ? "Analysis: Current" : "Analysis: Historical",
            banner, null, groups, Layers(run, context, rootMoment, prefs), run.RunKey)
        {
            Loading = Loading(run, cl, a), StripDetails = StripDetails(run, context, a, prefs),
            SectionTier = section, Run = run,
            PolarConsistency = section?.PolarConsistency,
            WingDragNcrit2 = wing2, WingDragNcrit4 = wing4,
            FreeSurface = run.Op.HRef is { } correctionDepth ? FreeSurfaceCorrection.Evaluate(lift, wing2.Value,
                wing4.Value,
                run.Strips.Count > 0 ? run.Strips.Sum(strip => strip.My) : null,
                correctionDepth, run.Reference.CRef, run.Op.Speed,
                run.Op.Speed * run.Reference.CRef / run.Water.Nu, run.Op.AlphaDeg) : null
        };
    }

    private static IReadOnlyList<ResultRow> SectionRows(SectionTierResult? section, string? failure = null)
    {
        // Row 10 (Ruling 116): no accepted profile, or the panel solve failed; never a number and never a code.
        if (section is null)
            return [Row("Cl, Cd, Cm, x_tr", Labels.NoPolar),
                Row("Cp_min", failure is not null && PanelFailure(failure) ? Labels.CpSolveFailed : Labels.CpNoProfile)];
        SectionStationResult station = section.Stations.MinBy(item => Math.Abs(item.Eta - section.GoverningEta))!;
        string stationLabel = "η " + Num(station.Eta, "0.###");
        string provisional = section.GoverningProvisional ? " · " + Labels.Provisional : "";
        if (station.EstimatorAvailabilityCode is { } code)
        {
            string unavailable = Labels.UnavailableBecause(code);
            return [Row("Cl", unavailable), Row("Cm_c/4", unavailable), Row("α_L0", unavailable),
                Row("Cd", unavailable), Row("Cp_min", unavailable), Row("Cavitation", unavailable)];
        }
        var rows = new List<ResultRow>
        {
            Row("Cl", Num(station.Estimate.Cl, "0.###"), note: PanelMethod.ModelLabel),
            Row("Cm_c/4", Num(station.Estimate.CmQuarter, "0.###"), note: PanelMethod.ModelLabel),
            Row("α_L0", Num(station.Estimate.AlphaL0Deg, "0.###"), "°", PanelMethod.ModelLabel),
            Row(Labels.CdBoundLabel, Num(station.Estimate.CdTurbulentBound, "0.#####"), note: Labels.CdBoundNote),
            station.TipNotJudged ? Row("Cp_min", Labels.NotJudged(station)) // Ruling 142: only reachable when every station is a tip strip
                : Row("Cp_min", Num(station.Estimate.Panel.CpMin, "0.###"),
                    note: PanelMethod.ModelLabel + " · " + stationLabel + provisional),
            Row("N", station.Estimate.Panel.StationCount.ToString(Inv), note: PanelMethod.ModelLabel),
            Row("η", Num(station.Eta, "0.###"), note: PanelMethod.ModelLabel),
            Row("Cavitation", section.Cavitation.Reason is { } why ? Labels.UnavailableBecause(why) : section.Cavitation.State switch
                {
                    CavitationState.Clear => Labels.CavClear,
                    CavitationState.InsideMargin => Labels.CavInside,
                    _ => Labels.CavPossible
                } + Labels.NotJudgedSuffix(section), // Ruling 142 (2), as the run sentence below
                note: PanelMethod.ModelLabel + " · " + section.Cavitation.ScreenText + " · " + stationLabel + provisional)
        };
        if (section.PolarNcrit2 is not null || section.PolarNcrit4 is not null ||
            section.PolarReason2 is not null || section.PolarReason4 is not null)
        {
            rows.Add(Row("Ncrit 2", PolarText(section.PolarNcrit2, section.PolarReason2), note: SurrogateLabel + FamilyNote(section.PolarNcrit2)));
            rows.Add(Row("Ncrit 4", PolarText(section.PolarNcrit4, section.PolarReason4), note: SurrogateLabel + FamilyNote(section.PolarNcrit4)));
            PolarResult? polar = section.PolarNcrit2 ?? section.PolarNcrit4;
            if (polar is not null)
            {
                rows.Add(Row("CST residual", Labels.CstResidual(polar.CstResidualMax, polar.CstResidualRms), note: SurrogateLabel));
                rows.Add(Row("analysis_confidence", polar.Sample.Confidence is { } confidence && double.IsFinite(confidence)
                        ? Labels.Confidence(confidence) : Labels.ConfidenceNotRecorded,
                    note: SurrogateLabel + (polar.LowConfidence ? " · " + Labels.LowConfidence(polar.Sample.Confidence) : "")));
            }
        }
        return rows;
    }

    private static bool PanelFailure(string code) => code.StartsWith("ANA-PANEL-", StringComparison.Ordinal) ||
        code.StartsWith("ANA-SOLVE-", StringComparison.Ordinal) || code is "ANA-SECTION-GEOMETRY" or "ANA-SECTION-RE" or "ANA-SECTION-ZEROLIFT";

    /// <summary>A stored reason that is a code reads its approved text; a reason that is already text stays as it is.</summary>
    private static string ReasonText(string reason, int missingCd = 0)
    {
        const string missingCdPrefix = "ANA-PROFILE-DRAG-MISSING-CD";
        if (reason.StartsWith(missingCdPrefix, StringComparison.Ordinal) || (reason == "ANA-TOTAL-DRAG-MISSING-PROFILE" && missingCd > 0))
            return Labels.CdMissingAt(Math.Max(1, missingCd));
        return reason.StartsWith("ANA-", StringComparison.Ordinal) ? Labels.UnavailableBecause(reason) : reason;
    }

    /// <summary>Ruling 117: a computed point on a section outside the NACA 0012 family carries COPY-364.</summary>
    private static string FamilyNote(PolarResult? result) =>
        result is { SectionUnvalidated: true } ? " · " + Labels.BracketOutsideFamily : "";

    /// <summary>One note per distinct flag on the values a row aggregates (COPY-364, COPY-316), in a fixed order.</summary>
    private static string FlagNotes(StripValue[] values, int? lowStrips = null)
    {
        var codes = values.SelectMany(value => StripFlags.Codes(value.FlagCode)).ToHashSet();
        var notes = new List<string>();
        if (codes.Contains(StripFlags.SectionUnvalidated)) notes.Add(Labels.BracketOutsideFamily);
        if (codes.Contains(StripFlags.LowConfidence))
            notes.Add(lowStrips is { } count ? Labels.LowConfidenceStrips(count) : Labels.LowConfidence(null));
        return string.Join(" · ", notes);
    }

    /// <summary>Strips whose cd at either Ncrit is flagged low confidence: the k of the drag band note (Ruling 118).</summary>
    private static int LowStrips(AnalysisRun run) => run.Strips.Count(strip =>
        StripFlags.Has(strip.CdNcrit2.FlagCode, StripFlags.LowConfidence) || StripFlags.Has(strip.CdNcrit4.FlagCode, StripFlags.LowConfidence));

    private static string PolarText(PolarResult? result, string? reason)
    {
        if (reason is not null) return ReasonText(reason);
        if (result is null) return Labels.NoPolar;
        PolarSample sample = result.Sample;
        return "Cl " + Val(sample.Cl, "0.###") + " · Cd " + Val(sample.Cd, "0.#####") +
            " · Cm " + Val(sample.Cm, "0.###") + " · x_tr " + Val(sample.XtrUpper, "0.###") +
            "/" + Val(sample.XtrLower, "0.###");
    }

    /// <summary>The one band formatter (Ruling 119): low to high, two decimals on both ends, e.g. "13.10–14.61".</summary>
    private static string Band(double a, double b) => Num(Math.Min(a, b), "0.00") + "–" + Num(Math.Max(a, b), "0.00");

    private static ResultRow DragBandRow(string label, StripValue n2, StripValue n4, UnitPreferences prefs,
        string? legacyReason, string? tierNote = null, string? reasonLine = null, int missingCd = 0, int lowStrips = 0)
    {
        if (n2.Value is not { } low || n4.Value is not { } high)
            return Row(label, ReasonText(legacyReason ?? n2.UnavailableReason ?? n4.UnavailableReason ?? "ANA-DRAG-UNAVAILABLE", missingCd));
        string flagNotes = FlagNotes([n2, n4], lowStrips);
        string? note = flagNotes.Length > 0
            ? string.Join(" · ", new[] { tierNote, flagNotes }.Where(part => part is not null))
            : tierNote;
        if (reasonLine is not null) note = note is null ? reasonLine : note + "\n" + reasonLine;
        return Row(label, Band(Labels.Force(low, prefs), Labels.Force(high, prefs)),
            Labels.ForceUnit(prefs), note);
    }

    /// <summary>Ruling 109: the one Drag (Wing only) row (COPY-354..356). The craft total is never shown; CL/CD for the craft is Unavailable.</summary>
    private static ResultRow WingDragRow(StripValue n2, StripValue n4, UnitPreferences prefs, bool noPolar, int missingCd = 0, int lowStrips = 0) =>
        DragBandRow(Labels.WingDragLabel, n2, n4, prefs, noPolar ? Loads.TotalDragReason : null,
            Labels.WingDragNote + " · " + SurrogateLabel, Labels.WingDragNotIncluded, missingCd, lowStrips);

    /// <summary>Shallowest h/c over the root reference chord and every station; null when depth is unset or every h/c is at least 5 (Ruling 101 3a).</summary>
    private static double? ShallowDepthOverChord(AnalysisRun run, IReadOnlyList<StationFrame>? stations)
    {
        if (run.Op.HRef is not { } h) return null;
        double least = run.Reference.CRef > 0 ? h / run.Reference.CRef : double.PositiveInfinity;
        if (stations is not null)
            foreach (StationFrame station in stations)
                if (station.ChordMeters > 0) least = Math.Min(least, (h - station.ElevationMeters) / station.ChordMeters);
        return least < Labels.DeepWaterHc ? least : null;
    }

    private static ResultRow WingRatioRow(double lift, StripValue n2, StripValue n4, int lowStrips = 0)
    {
        if (n2.Value is null || n4.Value is null)
            return Row("Wing-only CL/CD", Labels.UnavailableBecause("ANA-WING-RATIO-UNAVAILABLE"));
        if (n2.Value <= 0 || n4.Value <= 0) return Row("Wing-only CL/CD", Labels.CdNonPositive);
        double a = lift / n2.Value.Value, b = lift / n4.Value.Value;
        return Row("Wing-only CL/CD", Band(a, b),
            note: Labels.ReasonTexts["ANA-WING-ONLY-RATIO"] + " · " + SurrogateLabel +
                (FlagNotes([n2, n4], lowStrips) is { Length: > 0 } flagNotes ? " · " + flagNotes : ""));
    }

    public static ResultGroup StripAt(AnalysisViewModel view, double eta)
    {
        if (view.StripDetails.Count == 0) return new("Strip result", [Row("Result", Labels.NoResult)]);
        StripDetail nearest = view.StripDetails.MinBy(strip => Math.Abs(strip.Eta - eta))!;
        return new(Labels.StripHeader + " " + Num(nearest.Eta, "0.###"), nearest.Rows);
    }

    private static IReadOnlyList<StripDetail> StripDetails(AnalysisRun run, ProjectionContext context, double alpha, UnitPreferences prefs)
    {
        var details = new List<StripDetail>();
        foreach (var s in run.Strips)
        {
            double width = Width(run, s);
            double localLift = -s.Fx * Math.Sin(alpha) + s.Fz * Math.Cos(alpha);
            details.Add(new(s.Eta, [
                Row("Cl_local", Num(s.ClLocal, "0.###")), Row("α_eff", Num(s.AlphaEff, "0.##"), "°"),
                Row("Re_local", Num(s.ReLocal, "0.###E+0")),
                Row("Lift / span", width > 0 ? Num(Labels.ForcePerSpan(localLift / width, prefs), "0.###") : Labels.StripWidthMissing,
                    width > 0 ? Labels.ForcePerSpanUnit(prefs) : null),
                Row("Envelope (this strip)", VerdictText(s, context),
                    note: s.ProvisionalReason == StripLoad.PanelUnderreadReason ? Labels.Provisional : null),
                Row("Polar Re range", s.ProvisionalReason is StripLoad.TipProvisionalReason or StripLoad.BlendProvisionalReason ? Labels.NotJudged(s.ProvisionalReason) :
                    s.CdNcrit2.Value.HasValue
                        ? Labels.ReInside(s.ReLocal, NeuralFoilPolarSource.ReynoldsMin, NeuralFoilPolarSource.ReynoldsMax)
                        : s.CdNcrit2.UnavailableReason == "ANA-POLAR-RE-OUTSIDE"
                            ? Labels.ReOutside(s.ReLocal, NeuralFoilPolarSource.ReynoldsMin, NeuralFoilPolarSource.ReynoldsMax)
                            : ReasonText(s.CdNcrit2.UnavailableReason ?? Labels.NoPolar),
                    note: s.CdNcrit2.Value.HasValue ? SurrogateLabel : null),
                Row("cd (profile)", s.CdNcrit2.Value.HasValue ? Num(s.CdNcrit2.Value.Value, "0.#####") : ReasonText(s.CdNcrit2.UnavailableReason ?? Labels.NoPolar),
                    note: s.CdNcrit2.Value.HasValue ? SurrogateLabel + (FlagNotes([s.CdNcrit2]) is { Length: > 0 } flagNotes ? " · " + flagNotes : "") : null),
                Row("Not modelled", Labels.NotModelled(run.Op.HRef.HasValue))
            ]));
        }
        return details;
    }

    private static VerdictState State(StripLoad strip, StripVerdict? verdict)
    {
        if (Labels.IsNotJudged(strip) || verdict?.Provisional == true)
            return VerdictState.Provisional;
        if (verdict is null) return VerdictState.Indeterminate;
        if (verdict.Inside) return VerdictState.Inside;
        return verdict.Exceeded.Count > 0 ? VerdictState.Outside : VerdictState.Indeterminate;
    }

    private static StripVerdict? At(IReadOnlyList<StripVerdict>? verdicts, StripLoad strip) =>
        verdicts is { } v && strip.J >= 0 && strip.J < v.Count ? v[strip.J] : null;

    private static string NoVerdict(ProjectionContext context) => context.FeedUnavailable ?? Labels.UnavailableBecause(NoVerdictReason);

    private static string VerdictText(StripLoad strip, ProjectionContext context)
    {
        IReadOnlyList<StripVerdict>? verdicts = context.Verdicts;
        StripVerdict? verdict = At(verdicts, strip);
        return State(strip, verdict) switch
        {
            VerdictState.Provisional => Labels.NotJudged(strip.ProvisionalReason),
            VerdictState.Indeterminate => verdict?.Text ?? NoVerdict(context),
            _ => verdict!.Text
        };
    }

    /// <summary>The run source's corner blends: the context's own list (Desktop), else derived from the source; none when neither is given.</summary>
    private static IReadOnlyList<TipBlendSpan> TipBlends(ProjectionContext context)
    {
        if (context.TipBlends is { } given) return given;
        if (context.Source is not { } source) return [];
        try { return Planform.TipBlends(source); }
        catch (ContractError) { return []; } // corners that do not fit never reach a Completed run
    }

    private static string RunVerdict(ProjectionContext context, IReadOnlyList<StripLoad> strips)
    {
        IReadOnlyList<StripVerdict>? verdicts = context.Verdicts;
        // Only the outermost strip of each half reads "Not judged — tip strip" (Ruling 78); a missing verdict is Unavailable.
        if (verdicts is not null && verdicts.Count != strips.Count) verdicts = null;
        var judged = new List<StripVerdict>(strips.Count);
        int provisional = 0, blend = 0, indeterminate = 0;
        foreach (StripLoad strip in strips)
        {
            StripVerdict? verdict = At(verdicts, strip);
            switch (State(strip, verdict))
            {
                case VerdictState.Provisional:
                    if (strip.ProvisionalReason == StripLoad.BlendProvisionalReason) blend++; else provisional++;
                    judged.Add(new StripVerdict(false, [], Labels.NotJudged(strip.ProvisionalReason)) { Provisional = true });
                    break;
                case VerdictState.Indeterminate:
                    indeterminate++;
                    break;
                default:
                    judged.Add(verdict!);
                    break;
            }
        }
        int decided = judged.Count(v => !v.Provisional);
        string sentence = decided > 0 ? MethodRecord.JudgeRun(judged) : indeterminate > 0 ? NoVerdict(context) : Labels.TipNotJudged;
        if (provisional > 0 && (decided > 0 || indeterminate > 0)) sentence += $"; {provisional} {Labels.TipNotJudged}";
        if (blend > 0 && (decided > 0 || indeterminate > 0)) sentence += $"; {blend} {Labels.TipBlendNotJudged}";
        if (indeterminate > 0 && decided > 0) sentence += $"; {indeterminate} strips: {NoVerdict(context)}";
        return sentence;
    }

    private static double Width(AnalysisRun run, StripLoad strip) => Loads.StripWidth(run, strip);
    private static double? RootBending(AnalysisRun run) => run.Strips.Count == 0 ? null :
        run.Strips.Where(s => s.Y >= 0).All(s => Width(run, s) > 0)
            ? run.Water.Rho * run.Op.Speed * run.Strips.Where(s => s.Y >= 0).Sum(s => s.Gamma * s.Y * Width(run, s)) : null;
    private static double? CentreOfLift(AnalysisRun run, double a)
    {
        double weighted = 0, total = 0;
        foreach (var s in run.Strips.Where(s => s.Y >= 0))
        {
            double local = -s.Fx * Math.Sin(a) + s.Fz * Math.Cos(a);
            weighted += local * s.Y; total += local;
        }
        return total == 0 ? null : weighted / total;
    }
    private static IReadOnlyList<LoadingPoint> Loading(AnalysisRun run, double? cl, double a) =>
        run.Strips.Where(s => s.Y >= 0).OrderBy(s => s.Eta).Select(s => new LoadingPoint(s.Eta,
            run.Reference.CRef > 0 ? s.ClLocal * s.Chord / run.Reference.CRef : null,
            cl * 4 / Math.PI * Math.Sqrt(Math.Max(0, 1 - s.Eta * s.Eta)), s.AlphaEff,
            Width(run, s) > 0 ? (-s.Fx * Math.Sin(a) + s.Fz * Math.Cos(a)) / Width(run, s) : null)).ToArray();
    private static IReadOnlyList<LayerData> Layers(AnalysisRun run, ProjectionContext context, double? rootMoment, UnitPreferences prefs)
    {
        bool Shown(string id) => context.HiddenLayers?.Contains(id) != true;
        double max = run.Strips.Count == 0 ? 0 : run.Strips.Max(s => Math.Abs(s.Gamma));
        string key = run.RunKey.Length >= 12 ? run.RunKey[..12] : run.RunKey;
        var layers = new List<LayerData>
        {
            new LayerData("plan-gamma", "Γ per strip", Shown("plan-gamma"), "Γ per strip · batlow 1.0 · 0–" + Num(max, "0.###") + " m²/s · run " + key, "strips-table")
            {
                Samples = run.Strips.Select(s => new LayerSample(s.Eta, s.Y, s.Gamma, null,
                    State(s, At(context.Verdicts, s)) == VerdictState.Outside, s.Provisional)
                    { Verdict = VerdictText(s, context), YLow = s.YLow, YHigh = s.YHigh }).ToArray(),
                Note = "Outside strips have dashed outlines and a text count."
            },
            new LayerData("strip-lift", "Lift per strip", Shown("strip-lift"), "Lift per strip · " + Labels.ForcePerSpanUnit(prefs) + " · " + Labels.BodyAxes + " · " + Labels.VlmChip, "loads-table")
            {
                Samples = run.Strips.Select(s => new LayerSample(s.Eta, s.Y,
                    Width(run, s) > 0 ? s.Fz / Width(run, s) : null,
                    Width(run, s) > 0 ? new Loads.Vec(s.Fx / Width(run, s), s.Fy / Width(run, s), s.Fz / Width(run, s)) : null,
                    false, s.Provisional) { Normal = context.StripNormals is { } n && s.J >= 0 && s.J < n.Count ? n[s.J] : null }).ToArray(),
                Note = run.Strips.Any(s => Width(run, s) <= 0) ? Labels.StripWidthMissing : context.FeedUnavailable
            }
        };
        if (rootMoment.HasValue) layers.Add(new LayerData("root-moment", "Root moment arc", Shown("root-moment"),
            Labels.RootMoment + " · " + Num(rootMoment.Value, "0.###") + " N·m", "loads-table")
        {
            Samples = [new LayerSample(0, 0, rootMoment.Value, new Loads.Vec(rootMoment.Value, 0, 0), false, false)]
        });
        if (run.Op.HRef.HasValue && context.Stations is { Count: > 0 })
            // Margin = HRef − Elevation, so each view's z = Elevation + Margin recovers the same free-surface HRef.
            layers.Add(new LayerData("depth-band", "Free surface and tip depth", Shown("depth-band"),
                "h_ref " + Num(run.Op.HRef.Value, "0.###") + " m · datum " + run.Op.Datum, "conditions-table")
            { Samples = context.Stations.Select(s => new LayerSample(s.Eta, s.SpanMeters,
                run.Op.HRef.Value - s.ElevationMeters, null, false, false) { Elevation = s.ElevationMeters }).ToArray() });
        return layers;
    }
    private static string? EAdvisory(double? e, RunSettings settings) => e is null ? null
        : e < 0.85 ? Labels.EBelowBand
        : e > 1 && e <= 1.02 && Labels.DefaultLattice(settings) ? Labels.EAboveOne
        : e > 1.02 || (e > 1 && !Labels.DefaultLattice(settings)) ? Labels.EAboveLatticeCheck : null;
    private static string Derived(DerivedValue value, string format) => value.Value.HasValue ? Num(value.Value.Value, format)
        : value.Reason == DerivedReason.DepthNotSet ? "Unavailable — depth not set" : "Undefined — speed ≤ 0";
    private static string Val(double? value, string format, string reason = "ANA-POLAR-VALUE-MISSING") =>
        value.HasValue && double.IsFinite(value.Value) ? Num(value.Value, format) : Labels.UnavailableBecause(reason);
    private static string Num(double value, string format) => value.ToString(format, Inv);
    private static ResultRow Row(string label, string value, string? unit = null, string? note = null) => new(label, value, unit, note);
    private static ResultRow Force(string label, double? value, UnitPreferences prefs, string? note = null, string? reason = null) =>
        Row(label, Val(value.HasValue ? Labels.Force(value.Value, prefs) : null, "0.###", reason ?? "ANA-FORCE-NOT-FINITE"), Labels.ForceUnit(prefs), note);
}

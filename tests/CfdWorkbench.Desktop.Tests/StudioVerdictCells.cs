using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Studio;
using static CfdWorkbench.Desktop.Tests.ExportTests;
using static CfdWorkbench.Desktop.Tests.StudioVerdictTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// The product of every field of the question with every consumer. One row changes one field by its own route: a flag, the words, the
/// document or a selection. Each consumer is then read twice, at once and when the window is idle. It may hold the new value, or nothing;
/// a token of the old one makes its cell red. The fields come from the types, and the consumers from the source.
/// </summary>
internal static class StudioVerdictCells
{
    private const string Words = "wingfoil race, 91 kg rider, 7 kg kit, 10 to 18 kn, salt water 22 °C, depth 47 cm, max span 951 mm, area 903 cm2, AR between 9 and 11, tip chord less than 31% of root chord, root chord 133 mm, cavitation above 27 kn";

    /// <summary>One change of one field. <paramref name="Shows"/> names the consumers that must hold the new value when the window is idle.</summary>
    private sealed record Row(string Name, string[] Covers, string Command, string[] Old, params (string Consumer, string Token)[] Shows)
    {
        /// <summary>The limits of the walkthrough that this brief does not state, beside those of <see cref="NeverStated"/>.</summary>
        public string[] Defaults { get; init; } = [];
        /// <summary>Those of <see cref="NeverStated"/> that this brief does state.</summary>
        public string[] States { get; init; } = [];
        /// <summary>The first words do not name this value, so the document keeps it when they are typed again.</summary>
        public bool Stays { get; init; }
    }

    /// <summary>The words give a range and no cruise speed, and the thickness and the washout are not in them.</summary>
    private static readonly string[] NeverStated = [nameof(InfeasibleGrillInput.CruiseSpeedKnots), nameof(InfeasibleGrillInput.RootThicknessPercent), nameof(InfeasibleGrillInput.WashoutDeg)];
    private static readonly string[] Ratio = [nameof(InfeasibleGrillInput.MinAspectRatio), nameof(InfeasibleGrillInput.MaxAspectRatio)];

    /// <summary>The same flags behind words that give the older value: the third route beside the words alone and the flags alone.</summary>
    private static Row Mixed(Row typed) => typed with { Name = typed.Name.Replace(", by flag", ", by words and flag", StringComparison.Ordinal), Command = typed.Command.Replace("/wing brief ", $"/wing brief {Words} ", StringComparison.Ordinal) };

    private static Row Typed(string name, string[] covers, string flags, string[] old, params (string, string)[] shows) => new(name + ", by flag", covers, "/wing brief " + flags, old, shows);

    private static Row Said(string name, string[] covers, string from, string to, string[] old, params (string, string)[] shows)
    {
        Require(Words.Contains(from, StringComparison.Ordinal), "the words hold " + from);
        return new(name + ", by words", covers, "/wing brief " + Words.Replace(from, to, StringComparison.Ordinal), old, shows);
    }

    private static readonly string[] OldRider = ["91 kg", "98 kg", "961 N"], OldKit = ["98 kg", "961 N", "7 kg gear"], OldSpeeds = ["10 to 18 kn", "18 kn", "13.5 kn"];
    private static readonly string[] OldSpan = ["951 mm", "0.951"], OldArea = ["903 cm2", "0.0903"], OldRatio = ["AR >= 9", "AR <= 11", "AR 9–11"];

    private static (string, string)[] Load(double kilograms) =>
        [("point line", $"{kilograms:0} kg"), ("rows", $"{kilograms:0} kg"), ("scorecard", $"(load {kilograms * GoalStateVersion.StandardGravity:0} N)"), ("/analyze", $"{kilograms:0} kg"), ("walkthrough", $"evaluated: {kilograms:0} kg ("), ("council brief", $"\"LoadN\":{(int)(kilograms * GoalStateVersion.StandardGravity)}"), ("candidates", $"{kilograms:0} kg")];
    private static (string, string)[] Speed(string knots) => [("point line", knots + " kn"), ("preview", knots + " kn"), ("/analyze", knots + " kn"), ("decision", knots + " kn")];
    private static (string, string)[] Water(string shown, string density) => [("point line", shown), ("/analyze", shown), ("preview", density), ("decision", density == "fresh" ? "" : Regex.Match(shown, "[0-9]+ °C").Value)];
    private static (string, string)[] Depth(string metres) => [("rows", metres), ("/analyze", metres), ("preview", "depth " + metres), ("council brief", "\"DepthM\":" + metres.Split(' ')[0]), ("candidates", metres)];
    private static (string, string)[] Size(string shown) => [("scorecard", shown), ("table", shown), ("/explain", shown)];

    private static readonly Row[] ByFlag =
    [
        Typed("rider mass", ["MassKg", "Load", "RiderMass"], "--mass-kg 83", OldRider, [.. Load(90), ("intent", "83 kg"), .. Size("83 kg")]),
        Typed("kit mass", ["KitKg", "KitMass"], "--mass-kg 91 --kit-kg 12", OldKit, Load(103)),
        Typed("load in newtons", ["LoadN"], "--load-n 777", [.. OldRider, "91.0"], ("point line", "79.2 kg"), ("scorecard", "(load 777 N)"), ("walkthrough", "evaluated: 79.2 kg ("), ("candidates", "79.2 kg")),
        Typed("one speed above the older limit of the preview", ["SpeedsKn", "Speeds"], "--speeds-kn 50", OldSpeeds, [.. Speed("50"), ("walkthrough", "50 kn")]) with { Defaults = [nameof(InfeasibleGrillInput.TakeoffSpeedKnots)], States = [nameof(InfeasibleGrillInput.CruiseSpeedKnots)] },
        Typed("two speeds", ["SpeedsKn"], "--speeds-kn 12,16", OldSpeeds, [.. Speed("12"), ("walkthrough", "12–16 kn"), ("candidates", "16 kn")]),
        Typed("two speeds beside each other", ["SpeedsKn"], "--speeds-kn 16,17.5", [.. OldSpeeds, "22 kn"], ("walkthrough", "16–17.5 kn"), ("candidates", "17.5 kn")),
        Typed("depth", ["DepthM", "Depth"], "--depth-m 0.63", ["0.47", "47 cm"], Depth("0.63 m")),
        Typed("span limit", ["MaxSpanM", "Span"], "--max-span-m 0.877", [.. OldSpan, .. OldRatio], [.. Size("877 mm"), ("intent", "877 mm"), ("walkthrough", "877 mm")]) with { Defaults = Ratio },
        Typed("area limit", ["TargetAreaM2", "Area"], "--area-cm2 777", [.. OldArea, .. OldRatio], [.. Size("777 cm2"), ("walkthrough", "777 cm²"), ("candidates", "777 cm²")]) with { Defaults = Ratio },
        Typed("tip ratio", ["Taper", "TipChordRatio"], "--taper 0.44", ["0.31", "31%"], ("scorecard", "0.44"), ("walkthrough", "taper 0.44")),
        Typed("discipline", ["Discipline"], "--discipline surf", ["wingfoil-race"], [.. Size("surf"), ("candidates", "surf")]),
    ];

    private static readonly Row[] Rows =
    [
        // A flag alone and the same flag behind words ask one question, so beside each other its verdict is worked out once.
        .. ByFlag.SelectMany(row => new[] { row, Mixed(row) }),

        Said("rider mass", ["RiderMass", "NaturalBriefText", "DocumentHash", "CompiledHash"], "91 kg", "83 kg", OldRider, [.. Load(90), ("intent", "83 kg"), .. Size("83 kg")]),
        Said("kit mass", ["KitMass"], "7 kg", "12 kg", OldKit, Load(103)),
        Said("range", ["Speeds", "TakeoffSpeed", "TopSpeed"], "10 to 18 kn", "11 to 12 kn", OldSpeeds, [.. Speed("12"), ("walkthrough", "11–12 kn")]),
        Said("cruise", ["CruiseSpeed"], "10 to 18 kn", "cruise 16 kn", OldSpeeds, [.. Speed("16"), ("walkthrough", "16 kn cruise")]) with { Defaults = [nameof(InfeasibleGrillInput.TakeoffSpeedKnots), nameof(InfeasibleGrillInput.TopSpeedKnots)], States = [nameof(InfeasibleGrillInput.CruiseSpeedKnots)] },
        Said("water temperature", ["Water", "WaterTemperature"], "water 22 °C", "water 14 °C", ["22 °C"], Water("14 °C", "1026")),
        Said("water kind", ["Water"], "salt water 22 °C", "fresh water 22 °C", ["salt water"], Water("fresh water, 22 °C", "998")),
        Said("depth", ["Depth"], "depth 47 cm", "depth 63 cm", ["0.47", "47 cm"], Depth("0.63 m")),
        Said("span limit", ["Span", "Limits"], "951 mm", "933 mm", OldSpan, [.. Size("933 mm"), ("intent", "933 mm"), ("walkthrough", "933 mm")]),
        Said("area limit", ["Area"], "903 cm2", "877 cm2", OldArea, [.. Size("877 cm2"), ("walkthrough", "877 cm²")]),
        Said("aspect ratio", ["AspectRatio"], "between 9 and 11", "between 8 and 12", OldRatio, [.. Size("AR >= 8"), ("walkthrough", "AR 8–12")]),
        Said("tip ratio", ["TipChordRatio"], "31%", "44%", ["0.31", "31%"], ("scorecard", "0.44"), ("walkthrough", "taper 0.44")),
        Said("tip chord", ["TipChord"], "tip chord less than 31% of root chord", "tip chord less than 44 mm", []),
        Said("root chord", ["RootChord"], "133 mm", "144 mm", ["133"]),
        // The last one of its window, because its value stays in the document.
        new("root thickness, by words", ["RootThickness"], $"/wing brief {Words}, root thickness 12 %", [], ("walkthrough", "12 % t/c")) { States = [nameof(InfeasibleGrillInput.RootThicknessPercent)], Stays = true },
        Said("cavitation speed", ["Cavitation"], "27 kn", "24 kn", ["27 kn", "27.0 kn"], ("intent", "24 kn"), ("pressure screen", "24 kn")),

        new("the bytes of the wing, by an edit", ["WingHash"], "/edit tip-chord 44mm", []),
        new("the seed", ["SeedPresetId"], "/seed surf --acknowledge-flagged", []),
    ];

    /// <summary>Fields of the types that no consumer of a verdict reads, each with its reason.</summary>
    private static readonly Dictionary<string, string> Nowhere = new()
    {
        ["FuselageMm"] = "the verdict is of the front wing alone", ["TeFloorMm"] = "a floor of the recipe", ["AllowThinTeOverride"] = "a floor of the recipe",
        ["ThinTeOverrideReason"] = "a floor of the recipe", ["DefaultWater"] = "answers a question; the water itself is a field", 
        ["DropSpeed"] = "no surface beside the verdict shows it", ["SolvedPoint"] = "its own check, StudioVerdict_Cells_SolvedPoint", ["Local"] = "the same question without the solved point"
    };

    private static readonly Dictionary<string, Func<WorkbenchController, StudioWorkspaceView, string>> Consumers = new()
    {
        ["point line"] = (_, s) => s.FindControl<TextBlock>("VerdictPointText") is { IsVisible: true, Text: { } text } ? text : "",
        ["intent"] = (_, s) => s.LatestNarrative?.DesignIntentRecap ?? "",
        ["rows"] = (_, s) => Of(s, "VerdictGoalRows"),
        ["summary"] = (_, s) => s.FindControl<TextBlock>("VerdictSummaryText")!.Text ?? "",
        ["actions"] = (_, s) => Of(s, "VerdictActionsPanel"),
        ["details"] = (_, s) => s.FindControl<SelectableTextBlock>("VerdictDetailsText")!.Text ?? "",
        ["scorecard"] = (_, s) => Of(s, "RevisionScorecardPanel"),
        ["preview"] = (_, s) => s.Viewport.Bundle is not { } flow ? "" : FormattableString.Invariant(
            $"{flow.Provenance.SpeedMps / DisciplinePresets.KnotsToMps:0.##} kn, {flow.Provenance.AlphaDeg:0.00}°, {flow.Provenance.WaterRhoKgPerM3:0} kg/m3, depth {flow.Provenance.DepthRefMeters:0.##} m, {flow.Provenance.SurfaceHash[..8]}"),
        ["pressure screen"] = (_, s) => s.LatestLocalEvaluation is { Screens: { } screens } local ? StudioScreenWords.Pressure(screens, local.Point!.Load) : "",
        ["slice"] = (_, s) => s.FindControl<TextBlock>("SliceMetricsText")!.Text ?? "",
        ["walkthrough"] = (_, s) => Walkthrough(s.WalkthroughInput()),
        ["council brief"] = (_, s) => s.ActiveWingBrief is { } brief ? JsonSerializer.Serialize(brief with { RawUserPrompt = null, WallMs = 0 }) : "",
    };

    /// <summary>What the walkthrough of /analyze and /grill says of the brief, without the values that it only suggests.</summary>
    private static string Walkthrough(InfeasibleGrillInput input)
    {
        var plan = InfeasibleParameterGriller.BuildPlan(input);
        return string.Join("\n", plan.Questions.SelectMany(q => new[] { q.CurrentValueText, q.WhyItConflicts, Kept(q).Label }).Concat(plan.ResidualNotes).Append(plan.DiagnosisSummary).Append(InfeasibleParameterGriller.BriefLine(input)));
    }

    private static InfeasibleGrillOption Kept(InfeasibleGrillQuestion question) => question.Options.Single(o => o.OptionId.EndsWith("-keep", StringComparison.Ordinal));

    /// <summary>The fields of the walkthrough, each with the field of the brief that changes it.</summary>
    private static readonly Dictionary<string, string> Offered = new()
    {
        [nameof(InfeasibleGrillInput.Discipline)] = "Discipline", [nameof(InfeasibleGrillInput.RiderMassKg)] = "MassKg", [nameof(InfeasibleGrillInput.GearMassKg)] = "KitKg",
        [nameof(InfeasibleGrillInput.MaxSpanMm)] = "MaxSpanM", [nameof(InfeasibleGrillInput.TargetAreaCm2)] = "TargetAreaM2", [nameof(InfeasibleGrillInput.MinAspectRatio)] = "AspectRatio",
        [nameof(InfeasibleGrillInput.MaxAspectRatio)] = "AspectRatio", [nameof(InfeasibleGrillInput.TakeoffSpeedKnots)] = "SpeedsKn", [nameof(InfeasibleGrillInput.CruiseSpeedKnots)] = "SpeedsKn",
        [nameof(InfeasibleGrillInput.TopSpeedKnots)] = "SpeedsKn", [nameof(InfeasibleGrillInput.SubmergenceMeters)] = "DepthM", [nameof(InfeasibleGrillInput.TipTaperRatio)] = "Taper",
        [nameof(InfeasibleGrillInput.Water)] = "Water", [nameof(InfeasibleGrillInput.RootThicknessPercent)] = "RootThickness",
    };
    private static readonly string[] NotOfTheBrief = [nameof(InfeasibleGrillInput.WashoutDeg), nameof(InfeasibleGrillInput.FailureSummaries),
        nameof(InfeasibleGrillInput.PreferImperialDisplay), nameof(InfeasibleGrillInput.Typed), nameof(InfeasibleGrillInput.NotStated), nameof(InfeasibleGrillInput.StatedSpeedsKn)];

    /// <summary>The walkthrough of a brief calls a default what the brief does not state, and "keep" on every question sends the typed flags and nothing else.</summary>
    private static List<string> Invented(Row row, InfeasibleGrillInput before, InfeasibleGrillInput input)
    {
        var red = new List<string>();
        string[] defaults = [.. NeverStated.Except(row.States), .. row.Defaults];
        if (!defaults.ToHashSet().SetEquals(input.NotStated)) red.Add($"defaults are {string.Join(", ", input.NotStated.Order())} in place of {string.Join(", ", defaults.Order())}");
        foreach (var (field, source) in Offered.Where(o => row.Covers.Contains(o.Value)))
            if (Equals(Value(field, before), Value(field, input)) && field != nameof(InfeasibleGrillInput.CruiseSpeedKnots)) red.Add($"{field} does not follow {source}");
        var plan = InfeasibleParameterGriller.BuildPlan(input);
        var answer = InfeasibleParameterGriller.CompileAdjustment(input, [.. plan.Questions.Select(q => new InfeasibleGrillChoice(q.QuestionId, q.Parameter, Kept(q).NumericValue))]);
        string Flags(string command) => JsonSerializer.Serialize(StudioSlashCommandParser.Parse(command).Command is StudioSlashCommand.Wing { Brief: { } args } ? args with { NaturalBriefText = null } : new StudioWingBriefArgs());
        if (Flags(answer.WingSlashCommand) != Flags(row.Command)) red.Add($"\"{answer.WingSlashCommand}\" is sent, and the person typed \"{row.Command.Replace(Words, "<words>", StringComparison.Ordinal)}\"");
        return red;
        static object? Value(string field, InfeasibleGrillInput of) => typeof(InfeasibleGrillInput).GetProperty(field)!.GetValue(of);
    }

    private static string Of(StudioWorkspaceView studio, string name) => string.Join("\n", Texts(studio, name));

    private static string CandidatesPane(StudioWorkspaceView studio) => string.Join("\n",
        studio.GetLogicalDescendants().OfType<WingCandidatePane>()
            .SelectMany(p => p.GetSelfAndLogicalDescendants().OfType<TextBlock>())
            .Where(t => t.IsVisible && !string.IsNullOrWhiteSpace(t.Text)).Select(t => t.Text!));

    /// <summary>The consumers that are read only when the window is idle: one draws on its own surface, and the others wait for the verdict by themselves.</summary>
    private static Dictionary<string, string> Settled(WorkbenchController controller, StudioWorkspaceView studio) => Settled(controller, studio, out _);

    private static Dictionary<string, string> Settled(WorkbenchController controller, StudioWorkspaceView studio, out (string Pane, string Text) candidates)
    {
        StudioDesktopTests.WaitIdle(controller, studio);
        studio.SetRightSurface(StudioRightSurface.Table);
        var told = new Dictionary<string, string> { ["table"] = studio.FindControl<TextBlock>("TableBriefGoals")!.Text + "\n" + Of(studio, "TableComparisonRows") };
        studio.SetRightSurface(StudioRightSurface.Verdict);
        StudioDesktopTests.WaitIdle(controller, studio);
        foreach (var (name, read) in Consumers) told[name] = read(controller, studio);
        // A sentence that refuses a comparison names both points, and that is its purpose.
        told["/analyze"] = string.Join("\n", Do(studio, "/analyze").ReceiptLine.Split('\n').Where(line => !line.StartsWith("Not compared", StringComparison.Ordinal)));
        told["/explain"] = Do(studio, "/explain planform --offline").ReceiptLine;
        Do(studio, "/wing strategize --structured-only --candidates 2");
        var goalSeek = Wait(studio.ExecuteCommandAsync("/wing goal-seek --candidates 2"));
        Require(goalSeek.Succeeded == (studio.ActiveWingBrief?.OperatingTargets.Count > 1), $"/wing goal-seek --candidates 2: {goalSeek.ReceiptLine}");
        if (studio.GetLogicalDescendants().OfType<WingCandidatePane>().SingleOrDefault() is { } pane) Wait(pane.PreviewReady);
        StudioDesktopTests.WaitIdle(controller, studio);
        candidates = (CandidatesPane(studio), goalSeek.ReceiptLine);
        told["candidates"] = candidates.Pane + "\n" + candidates.Text;
        return told;
    }

    public static void Run()
    {
        // Two in one: the checks are dealt to the parts of the suite by their number, and a long part is stopped.
        DesktopChecks.Check("StudioVerdict_Cells_EveryFieldAndConsumerHasItsPlace_AndARunWithoutAMassComesBack", () => { Complete(); RunWithoutMass(); });
        foreach (var (part, rows) in Rows.Chunk(2).Index())
            DesktopChecks.Check($"StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_{part + 1}", () => EachRow(rows));
        DesktopChecks.Check("StudioVerdict_Cells_SolvedPoint", SolvedPoint);
        DesktopChecks.Check("StudioVerdict_Cells_AFailedPressureScreenEnds", FailedScreen);
    }

    private const string Prose = "The wing glides well at the older point.";

    // The verdict of the first brief stays known: each row comes back to it. The rows ask other questions, and each of those is worked out.
    private static void EachRow(Row[] rows) => WithSeed(Words, forget: false, check: (controller, studio) =>
    {
        var red = new List<string>();
        studio.SetRightSurface(StudioRightSurface.Verdict);
        var first = Settled(controller, studio, out var firstShown);
        var firstReport = studio.ActiveWingGoalSeek!;
        Require(firstShown.Pane.Length > 0 && firstShown.Text.Length > 0, "candidates shows something on the pane and in the text for the first brief");
        foreach (var (name, text) in first) if (name != "details") Require(text.Length > 0, name + " shows something for the first brief");
        foreach (var row in rows)
        {
            Require(!row.Stays || row == rows[^1], row.Name + " is the last row of its window");
            int before = red.Count;
            var clock = Stopwatch.StartNew();
            void Red(string consumer, string when, string why) => red.Add($"{row.Name} x {consumer}, {when}: {why}");
            if (studio.ActiveWingGoalSeek is null)
            {
                studio.ReplaceWingGoalSeekForTesting(firstReport);
                if (studio.GetLogicalDescendants().OfType<WingCandidatePane>().SingleOrDefault() is { } mounted) Wait(mounted.PreviewReady);
                StudioDesktopTests.WaitIdle(controller, studio);
            }
            var older = studio.LatestLocalEvaluation!;
            var asked = studio.QuestionNow;
            var offered = studio.WalkthroughInput();
            studio.PlantAssistantSummary(Prose);
            if (row.Covers is ["WingHash"] or ["SeedPresetId"]) StudioWorkspaceView.ForgetVerdicts();
            Do(studio, row.Command);
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);   // what the next picture shows
            var question = studio.QuestionNow;
            if (question == asked) Red("consent", "at once", "the question is still the older one, so a request of the older brief would be sent");
            var atOnce = Consumers.ToDictionary(c => c.Key, c => c.Value(controller, studio));
            atOnce["candidates"] = CandidatesPane(studio);
            studio.RecordDecision("edit", "applied", "a planted act", "A planted act.", null);
            string act = controller.ActiveSession.ReadStudioSession()!.Decisions![^1].DecisionId;
            foreach (string why in Invented(row, offered, studio.WalkthroughInput())) Red("walkthrough", "at once", why);
            var idle = Settled(controller, studio, out var shownCandidates);
            var newer = studio.LatestLocalEvaluation;
            if (newer is null) { Red("the verdict", "idle", "none stands"); continue; }
            idle["decision"] = string.Join("\n", StudioExplainBuilder.DecisionLines(controller.ActiveSession.ReadStudioSession()!.Decisions!.Single(d => d.DecisionId == act)));

            // What a value of the older verdict looks like, where the new one has another.
            string Drag(StudioLocalEvaluation of) => FormattableString.Invariant($"{of.GlideLd:0.0}, drag {of.TotalDragNewtons:0.0} N");
            var old = row.Old.Append(Prose).Concat(new[] { (Drag(older), Drag(newer)), (older.SurfaceHash[..8], newer.SurfaceHash[..8]) }.Where(p => p.Item1 != p.Item2).Select(p => p.Item1)).ToArray();
            foreach (var (when, texts) in new[] { ("at once", atOnce), ("idle", idle) })
                foreach (var (consumer, text) in texts)
                    foreach (string token in old.Where(t => Holds(text, t)))
                        Red(consumer, when, $"the older {token} stands in \"{Around(text, token)}\"");
            foreach (var (consumer, token) in row.Shows.Where(s => s.Consumer != "candidates" && !idle[s.Consumer].Contains(s.Token, StringComparison.Ordinal)))
                Red(consumer, "idle", $"no {token} in \"{Short(idle[consumer])}\"");
            foreach (var (_, token) in row.Shows.Where(s => s.Consumer == "candidates"))
            {
                if (!shownCandidates.Pane.Contains(token, StringComparison.Ordinal)) Red("candidates pane", "idle", $"no {token} in \"{Short(shownCandidates.Pane)}\"");
                if (!shownCandidates.Text.Contains(token, StringComparison.Ordinal)) Red("candidates text", "idle", $"no {token} in \"{Short(shownCandidates.Text)}\"");
            }

            var point = newer.Point!;
            var flow = studio.Viewport.Bundle?.Provenance;
            if (flow is null || Math.Abs(flow.SpeedMps - newer.SpeedMps) > 0.01 || Math.Abs(flow.AlphaDeg - newer.AlphaDeg) > 0.01 || Math.Abs(flow.WaterRhoKgPerM3 - point.Water.Rho) > 0.01)
                Red("preview", "idle", $"it shows {idle["preview"]}, the verdict is at {point.SpeedKn} kn and {newer.AlphaDeg:0.00}°");

            // Live GPU goes up to 45 kn by itself; up to there it starts at the point of the verdict.
            var live = studio.ResolveInitialLiveOperatingPoint(newer.SurfaceHash, null, null);
            if (Math.Abs(live.SpeedKnots - Math.Min(45, point.SpeedKn)) > 0.01 || Math.Abs(live.AlphaDeg - newer.AlphaDeg) > 0.01)
                Red("live GPU start", "idle", $"{live.SpeedKnots:0.##} kn and {live.AlphaDeg:0.00}°, the verdict is at {point.SpeedKn} kn and {newer.AlphaDeg:0.00}°");

            long read = clock.ElapsedMilliseconds;
            foreach (string difference in Reopened(controller, idle, question!)) Red("save and reopen", "idle", difference);

            long reopened = clock.ElapsedMilliseconds;
            if (row.Covers is ["WingHash"]) Require(studio.ExecuteUndo(), "undo");
            else if (row.Covers is ["SeedPresetId"]) Do(studio, "/seed downwind --acknowledge-flagged");
            Do(studio, "/wing brief " + Words);
            StudioDesktopTests.WaitIdle(controller, studio);
            if (row.Covers is not ["SeedPresetId"])
            {
                var again = Consumers.ToDictionary(c => c.Key, c => c.Value(controller, studio));
                foreach (string consumer in Consumers.Keys.Where(c => c != "summary" && !(row.Stays && c == "walkthrough") && again[c] != first[c])) Red(consumer, "the first brief again", Difference(first[consumer], again[consumer]));
                if (studio.QuestionNow == asked && again["summary"] != Prose) Red("summary", "the first brief again", "the words of the assistant for this question are gone");
            }
            Console.WriteLine($"ROW {row.Name}: {(red.Count == before ? "ok" : $"{red.Count - before} red")} ({read} ms read, {reopened - read} ms reopened, {clock.ElapsedMilliseconds - reopened} ms back)");
        }
        Require(red.Count == 0, $"{red.Count} cells\n" + string.Join("\n", red));
    });

    /// <summary>/wing run assumes a rider where the brief names none, and /wing brief takes the load of the discipline. Each comes back as it was.</summary>
    private static void RunWithoutMass() => WithSeed("", (controller, studio) =>
    {
        studio.SetRightSurface(StudioRightSurface.Verdict);
        var loads = new List<double>();
        foreach (string verb in new[] { "brief", "run" })
        {
            // A run of words without a council is refused after its brief was accepted; the brief is what counts here.
            Wait(studio.ExecuteCommandAsync($"/wing {verb} wingfoil race, 10 to 18 kn, salt water 22 °C --speeds-kn 12"));
            var idle = Settled(controller, studio);
            loads.Add(studio.ActiveWingBrief!.LoadN);
            var red = Reopened(controller, idle, studio.QuestionNow!);
            Require(red.Count == 0, $"/wing {verb}, saved and opened again: {string.Join("\n", red)}");
        }
        Require(Math.Abs(loads[0] - loads[1]) > 1, $"the two commands differ in their load: {string.Join(", ", loads)}");
    });

    /// <summary>What a project shows that was saved and opened again, where it differs from the window that saved it.</summary>
    private static List<string> Reopened(WorkbenchController controller, Dictionary<string, string> idle, StudioVerdictQuestion question)
    {
        string folder = TestTemp.NewDirectory("verdict-cells-"), project = Path.Combine(folder, "verdict.cfdw.json");
        try
        {
            Require(Wait(controller.SaveAsync(project)).Code == "OK", "the project is saved");
            using var second = new WorkbenchController { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
            var view = new StudioWorkspaceView { Width = 1024, Height = 700 };
            var window = new Window { Content = view, Width = 1024, Height = 700 };
            window.Show();
            try
            {
                Require(Wait(second.OpenAsync(project)) is OpenOutcome.Opened, "the project opens again");
                view.BindController(second);
                view.SetRightSurface(StudioRightSurface.Verdict);
                StudioDesktopTests.WaitIdle(second, view);
                if (view.QuestionNow != question) return [.. typeof(StudioVerdictQuestion).GetProperties().Where(p => p.Name != nameof(StudioVerdictQuestion.Local) && !Equals(p.GetValue(view.QuestionNow), p.GetValue(question))).Select(p => $"the question has {p.Name} {p.GetValue(view.QuestionNow)} in place of {p.GetValue(question)}")];
                // The brief of the council is compiled by an act, and a reopened project waits for that act.
                return [.. Consumers.Where(c => c.Key != "council brief").Select(c => (c.Key, Text: c.Value(second, view))).Where(c => c.Text != idle[c.Key]).Select(c => $"{c.Key}: {Difference(idle[c.Key], c.Text)}")];
            }
            finally { window.Close(); }
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static bool Holds(string text, string token) => Regex.IsMatch(text, @"(?<![\d.])" + Regex.Escape(token) + @"(?!\d)");
    private static string Short(string text) => text.Length > 400 ? text[..400] : text;
    private static string Around(string text, string token)
    {
        int at = text.IndexOf(token, StringComparison.Ordinal);
        return text[Math.Max(0, at - 40)..Math.Min(text.Length, at + token.Length + 30)].ReplaceLineEndings(" ");
    }
    private static string Difference(string expected, string shown)
    {
        int at = expected.Zip(shown).TakeWhile(p => p.First == p.Second).Count();
        string Cut(string of) => of[Math.Max(0, Math.Min(of.Length, at) - 20)..Math.Min(of.Length, at + 60)].ReplaceLineEndings(" ");
        return $"\"{Cut(shown)}\" in place of \"{Cut(expected)}\"";
    }

    /// <summary>A solved point that is chosen, with another speed, angle, water or depth: the local side of the comparison is at that point, or it says that it is being worked out.</summary>
    private static void SolvedPoint() => WithSeed(Words, (controller, studio) =>
    {
        var red = new List<string>();
        studio.SetRightSurface(StudioRightSurface.Verdict);
        var local = studio.LatestLocalEvaluation!;
        var flow = StudioDesktopTests.BuildSampleFlowBundle(local.SurfaceHash);
        var at = flow.Provenance with { SpeedMps = local.SpeedMps, AlphaDeg = local.AlphaDeg, WaterRhoKgPerM3 = local.Point!.Water.Rho, WaterPvPa = local.Point.Water.Pv, DepthRefMeters = 0.47 };
        var cold = WaterTable.At(4, 0);
        foreach (var (name, chosen) in new[]
        {
            ("its own point", at), ("another speed", at with { SpeedMps = at.SpeedMps * 1.3 }), ("another angle", at with { AlphaDeg = at.AlphaDeg + 1.5 }),
            ("another water", at with { WaterRhoKgPerM3 = cold.Rho, WaterPvPa = cold.Pv }), ("another depth", at with { DepthRefMeters = 1.9 })
        })
        {
            studio.LoadFlowBundle(flow with { ContentHash = Identity.Blake3(System.Text.Encoding.UTF8.GetBytes(name)), Provenance = chosen });
            string atOnce = Of(studio, "VerdictGoalRows");
            bool working = studio.IsEstimatingAtFlow;
            StudioDesktopTests.WaitIdle(controller, studio);
            string idle = Of(studio, "VerdictGoalRows");
            string own = FormattableString.Invariant($"{StudioOrchestrator.EvaluateAt(controller.ActiveSession.Snapshot().Source, chosen).GlideLd:0.0} (");
            if (!idle.Contains(own, StringComparison.Ordinal)) red.Add($"{name}, idle: no {own} in \"{Short(idle)}\"");
            if (name != "its own point" && working && !atOnce.Contains(StudioVerdictWords.WorkingOut, StringComparison.Ordinal)) red.Add($"{name}, at once: a local value stands before the one of this point is there: \"{Short(atOnce)}\"");
        }
        Require(red.Count == 0, $"{red.Count} cells\n" + string.Join("\n", red));
    });

    /// <summary>The lift stands, and then the pressure screen throws: that part says that it failed, and no surface goes on "working out".</summary>
    private static void FailedScreen()
    {
        WithSeed(Words, (controller, studio) =>
        {
            studio.SetRightSurface(StudioRightSurface.Verdict);
            foreach (var (knots, error) in new (int, Exception)[] { (12, new InvalidOperationException("index 7 of 3")), (14, new ContractError("STU-LOCAL-INPUT", "The accepted foil does not parse.")) })
            {
                studio.WorkScreens = (_, _, _) => throw error;
                Do(studio, $"/wing brief --speeds-kn {knots}");
                StudioDesktopTests.WaitIdle(controller, studio);
                string shown = Of(studio, "VerdictGoalRows"), told = Do(studio, "/analyze").ReceiptLine;
                Require(studio.LatestLocalEvaluation is { GlideLd: not null } stands && stands.Point!.SpeedKn == knots, "the lift and the drag stand");
                foreach (var (where, text) in new[] { ("the verdict", shown), ("/analyze", told) })
                    Require(!text.Contains("Working out", StringComparison.Ordinal) && text.Contains("pressure screen could not be worked out", StringComparison.Ordinal), $"{where} after a failed screen: {text}");
                Require(!studio.IsWorkingOutVerdict && !studio.FindControl<Control>("VerdictBusyPanel")!.IsVisible, "the run has ended");
                studio.WorkScreens = StudioVerdictScreens.Take;
                Do(studio, "/verdict --offline");
                StudioDesktopTests.WaitIdle(controller, studio);
                Require(studio.LatestLocalEvaluation?.Screens is not null && !Of(studio, "VerdictGoalRows").Contains("could not be worked out", StringComparison.Ordinal), "asked again, the screen stands");
            }
        });
    }

    /// <summary>
    /// The members of the Studio that read a verdict, its question or its brief, each with the consumer of the table that watches it. A new reader
    /// is in no row here, so it makes this check red until it has one.
    /// </summary>
    private static readonly Dictionary<string, string> Readers = new()
    {
        ["AnalyzeCandidateAsync"] = "/analyze", ["ExecuteExplainSlashCommandAsync"] = "/explain", ["RecordDecision"] = "decision", ["RefreshTableSurface"] = "table",
        ["RefreshRevisionScorecard"] = "scorecard", ["RefreshLocalFlowPreview"] = "preview", ["LandPreviewAsync"] = "preview", ["RefreshVerdictWords"] = "point line",
        ["RefreshVerdictSurface"] = "rows", ["RebuildNarrative"] = "summary", ["latestNarrative"] = "rows", ["LatestNarrative"] = "intent", ["ResolveInitialLiveOperatingPoint"] = "live GPU start",
        ["ExecuteVisualizeCommandAsync"] = "live GPU start", ["ConfirmByokConsentAsync"] = "consent", ["DropOlderConsent"] = "consent", ["StartVerdictAssistantRewriteAsync"] = "consent",
        ["PlantAssistantSummary"] = "summary", ["WingLoad"] = "candidates",
        ["BriefAsTyped"] = "(the source itself)", ["StandingWingBrief"] = "(the source itself)", ["TypedLoad"] = "(the source itself)", ["QuestionNow"] = "(the source itself)", ["LocalQuestion"] = "(the source itself)",
        ["VerdictRequest"] = "(the source itself)", ["latestLocalEval"] = "(the source itself)", ["LatestLocalEvaluation"] = "(the source itself)",
        ["DrawSoon"] = "(compares questions)", ["KeepVerdictCurrent"] = "(compares questions)", ["FailureNow"] = "(compares questions)", ["SyncFromController"] = "(starts a run)", ["LoadFlowBundle"] = "(starts a run)",
        ["WorkOutVerdictAsync"] = "(starts a run)", ["RunVerdictAsync"] = "(the run)", ["ShowVerdict"] = "(the run)", ["ShowVerdictProgress"] = "(the run)",
        ["UpdateSliceCardReadout"] = "slice", ["WalkthroughInput"] = "walkthrough", ["ResolveEffectiveStage2QuickAnswer"] = "(offers the brief for a solve)", ["PopulateStage2InteractiveOptions"] = "(offers the brief for a solve)",
        ["BriefDepthMeters"] = "(offers the brief for a solve)", ["BriefSpeedConflict"] = "(offers the brief for a solve)",
        ["RefreshPerformanceCurve"] = "(drawn again for each other verdict)", ["ShownProof"] = "(a gate of the shape and the shown verdict)", ["UngroundedVerdictNumerals"] = "(a gate of the shape and the shown verdict)",
        ["FinishSizingGate"] = "(the sizing of the shape)", ["PersistTurnToEnvelope"] = "(the sizing of the shape)", ["EndCandidateReview"] = "(the sizing of the shape)", ["CollectRenderedCopy"] = "(read by checks)",
        ["RefreshAllSurfaces"] = "(notes what was drawn)", ["ExecuteSingleSlashCommandAsync"] = "(/verdict, its own check)", ["StartPoint"] = "(a solve keeps the question of its start)",
    };

    private static void Complete()
    {
        static IEnumerable<string> Properties(Type type) => type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name);
        var fields = Properties(typeof(StudioVerdictQuestion)).Concat(Properties(typeof(StudioWingBriefArgs))).Concat(Enum.GetNames<WingLimitKind>()).Concat(Enum.GetNames<WingBriefField>()).ToHashSet();
        var covered = Rows.SelectMany(r => r.Covers).Concat(Nowhere.Keys).ToHashSet();
        Require(fields.SetEquals(covered), $"fields without a row: {string.Join(", ", fields.Except(covered))}; rows without a field: {string.Join(", ", covered.Except(fields))}");

        var offers = Properties(typeof(InfeasibleGrillInput)).ToHashSet();
        Require(offers.SetEquals(Offered.Keys.Concat(NotOfTheBrief)) && Offered.Values.All(covered.Contains), "fields of the walkthrough without a row: " + string.Join(", ", offers.Except(Offered.Keys.Concat(NotOfTheBrief))));

        string folder = Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", "src", "CfdWorkbench.Desktop", "Studio");
        var readers = new HashSet<string>();
        foreach (string file in Directory.EnumerateFiles(folder, "StudioWorkspaceView*.cs"))
        {
            string member = "";
            foreach (string line in File.ReadLines(file))
            {
                // A member that gives a tuple: its parentheses are no parameters.
                string plain = Regex.Replace(line, @"^(    (?:public|private|internal) (?:static )?)\((?:[^()]|\([^()]*\))*\)\??(?= \w)", "$1var");
                if (Regex.Match(plain, @"^    (?:public|private|internal|protected)[^=;(]*?\b(\w+)\s*(?:\(|=>|\{|=|;|$)") is { Success: true } declared) member = declared.Groups[1].Value;
                string code = line.Split("//")[0];
                if (Regex.IsMatch(code, @"\b(latestLocalEval|LatestLocalEvaluation|latestNarrative|QuestionNow|BriefAsTyped|StandingWingBrief|TypedLoad)\b") || Regex.IsMatch(code, @"(?:DescribeBriefContext|FromFoilReq2|BuildFromBytes|WaterOf|StudioLocalLoad\.Of)\(")) readers.Add(member);
            }
        }
        var known = Readers.Keys.ToHashSet();
        Require(readers.SetEquals(known), $"readers without a consumer: {string.Join(", ", readers.Except(known).Order())}; gone: {string.Join(", ", known.Except(readers).Order())}");
        var unknown = Readers.Values.Where(v => !v.StartsWith('(') && !Consumers.ContainsKey(v) && v is not ("table" or "/analyze" or "/explain" or "candidates" or "decision" or "consent" or "live GPU start")).Distinct();
        Require(!unknown.Any(), "no such consumer: " + string.Join(", ", unknown));
    }

    private static string Here([CallerFilePath] string self = "") => self;
}

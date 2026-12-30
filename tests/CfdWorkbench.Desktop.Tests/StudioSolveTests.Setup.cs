using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.LiveGpu;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.CfdRun;
using CfdWorkbench.Desktop.Studio;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>What <c>/solve</c> asks and says before a run, and that Studio's labels and receipts say what is true.</summary>
internal static partial class StudioSolveTests
{
    private const string WideBrief = "/wing brief --discipline surf --mass-kg 90 --kit-kg 8 --speeds-kn 10,17,25 --depth-m 0.45 --max-span-m 0.90 --area-m2 0.080";

    private static void RunSetup()
    {
        DesktopChecks.Check("StudioWing_Water_SetupWarm", () => CheckBriefWater(28, "28 °C"));
        DesktopChecks.Check("StudioWing_Water_SetupFresh", () => CheckBriefWater(22, "22 °C", "fresh"));
        DesktopChecks.Check("StudioWing_Water_SetupCold", () => CheckBriefWater(2, "2 °C"));
        DesktopChecks.Check("StudioWing_Water_SetupFraction", () => CheckBriefWater(22.25, "22.25 °C"));
        DesktopChecks.Check("StudioWing_Water_SetupSmallFraction", () => CheckBriefWater(0.000001, "0.000001 °C"));
        DesktopChecks.Check("StudioWing_Water_SetupExact", () => CheckBriefWater(22.1234567, "22.1234567 °C"));
        DesktopChecks.Check("StudioWing_Water_SetupTiny", () => CheckBriefWater(0.000000123456789, "0.000000123456789 °C"));
        DesktopChecks.Check("StudioSetup_LiveGpuHandOff_AsksSpeedFirst_QuickAnswerNamesTheConflict", () => CheckLiveGpuHandOff(byButton: false));
        DesktopChecks.Check("StudioSetup_LiveGpuHandOff_VerifyButton_AsksSpeedFirst_QuickAnswerNamesTheConflict", () => CheckLiveGpuHandOff(byButton: true));
        DesktopChecks.Check("StudioSetup_LiveGpuHandOff_ReopenedSession_QuickAnswerNamesTheConflict", CheckReopenedConflict);
        DesktopChecks.Check("StudioSetup_LiveGpuHandOff_ReopenedSession_KeepsTheBriefsDepth", CheckReopenedDepth);
        DesktopChecks.Check("StudioSetup_SolverNotReady_SaidBeforeTheFirstQuestion_WithAnActionButton", CheckSolverNotReadyFirst);
        DesktopChecks.Check("StudioSetup_ViewerToolbar_SolveIn3D_SendsBareSolve_LiveGpuOff", CheckToolbarSolve);
        DesktopChecks.Check("StudioCopy_OneTimeEstimate_StartReceiptHoldsAFinishTime", CheckTimeEstimate);
        DesktopChecks.Check("StudioCopy_StartReceipt_SaysClosingTheFoilStopsTheRun_AndItDoes", CheckStartReceiptClose);
        DesktopChecks.Check("StudioCopy_CouncilReceipt_NoUnitOne_ThreeFigures_TrueMinus", CheckCouncilReceipt);
        DesktopChecks.Check("StudioCopy_LiveGpuStatus_SteadyEstimateOnly_TierLabelQualitative", CheckLiveGpuStatus);
        DesktopChecks.Check("StudioCopy_LocalSweepButton_SaysLocal", CheckLocalSweepLabel);
        DesktopChecks.Check("StudioCopy_OneLabelForYPlus_DegreeSignInEveryTemperature", CheckYPlusAndDegrees);
        DesktopChecks.Check("StudioCopy_YPlusValue_NamesItsWallTreatment", CheckYPlusWallTreatment);
        DesktopChecks.Check("StudioWing_CandidateWithoutConfidence_SaysNotRecorded", CheckConfidenceNotRecorded);
        DesktopChecks.Check("StudioWing_CandidateWithoutConfidence_RanksLast_LoadsPromotesAndSaves", CheckMissingConfidenceEveryUse);
        DesktopChecks.Check("StudioCopy_DesignRows_NameTheBuiltColormapsAndRunView", CheckDesignRows);
    }

    private static void CheckBriefWater(double celsius, string value, string kind = "salt") => With((controller, studio, pump, _) =>
    {
        var brief = Wait(studio.ExecuteCommandAsync(WideBrief.Replace("brief ", $"brief {kind} water at {value} ", StringComparison.Ordinal)));
        Require(brief.Succeeded, brief.ReceiptLine);
        double? stored = studio.ActiveFoilReq?.Water.Temp.Value;
        double? computed = studio.ActiveWingBrief?.Water.TemperatureC;
        Require(Wait(studio.ExecuteCommandAsync("/solve")).Succeeded, "the setup opens");
        pump(() => studio.UxState == StudioUxState.CfdGrilling);
        var quick = studio.FindControl<Button>("Stage2QuickAnswerButton")!;
        string label = (string)quick.Content!;
        TriggerButton(quick);
        StudioDesktopTests.WaitIdle(controller, studio);
        var step = studio.ActiveSimReqStep!;
        double? actual = step.Draft.WaterTemp?.Value;
        double? setup = step.Document?.Physics.WaterTemp.Value;
        string? submitted = step.Document?.Physics.WaterKind;
        var saved = SimReqParser.Parse(StudioRecords.JoinChunks(controller.ActiveSession.ReadStudioSession()?.SimReqs.LastOrDefault()?.DslLines ?? [])).Document;
        Console.WriteLine($"INFO Use brief {value}. Document {stored:R}, computed {computed:R}, label '{label}', answer {actual:R}, setup {setup:R}.");
        Require(stored == celsius && computed == celsius && brief.ReceiptLine.Contains(value + " (stated)", StringComparison.Ordinal) &&
            label.Contains($"{kind} {value}", StringComparison.Ordinal) && actual == celsius && setup == celsius,
            $"Use brief carries {value}. Document {stored:R}, computed {computed:R}, label '{label}', answer {actual:R}, setup {setup:R}. {brief.ReceiptLine}");
        string expected = kind == "salt" ? "ittc_seawater" : "ittc_freshwater";
        Require(submitted == expected, $"the submitted setup is in {kind} water: {submitted}");
        Require(saved?.Physics.WaterKind == expected && saved.Physics.WaterTemp.Value == celsius,
            $"the saved draft reads back in {kind} water at {value}: {saved?.Physics.WaterKind ?? "no saved draft"}, {saved?.Physics.WaterTemp.Value:R}");
    });

    private static string SourceRoot([System.Runtime.CompilerServices.CallerFilePath] string self = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, "..", ".."));

    private static IEnumerable<string> SourceFiles(params string[] folders) =>
        folders.SelectMany(f => Directory.EnumerateFiles(Path.Combine(SourceRoot(), "src", f), "*.*", SearchOption.AllDirectories))
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".axaml", StringComparison.Ordinal)) &&
                !Regex.IsMatch(f, @"[\\/](obj|bin)[\\/]"));

    /// <summary>FR-196: the Live GPU speed never answers the setup's speed question; it stays a quick answer that says it misses the brief.</summary>
    private static void CheckLiveGpuHandOff(bool byButton) => With((controller, studio, pump, _) =>
    {
        studio.LiveGpuOptionsOverride = new LiveGpuSimulatorOptions(LiveGpuGridPreset.Compact, SubStepsPerFrame: 4, ParticleCount: 96, AllowHardwareGpu: false);
        Require(Wait(studio.ExecuteCommandAsync(WideBrief)).Succeeded, "the brief is read");
        var quick = studio.FindControl<Button>("Stage2QuickAnswerButton")!;
        Require(Wait(studio.ExecuteCommandAsync("/visualize 6kn 3deg")).Succeeded && studio.IsLiveGpuActive, "Live GPU runs at 6 kn");
        if (byButton)
        {
            TriggerButton(studio.FindControl<Button>("LiveGpuVerifySolveButton")!);
            StudioDesktopTests.WaitIdle(controller, studio);
        }
        else Require(Wait(studio.ExecuteCommandAsync("/solve")).Succeeded, "the setup opens");
        StudioDesktopTests.WaitIdle(controller, studio);
        pump(() => studio.UxState == StudioUxState.CfdGrilling);
        var step = studio.ActiveSimReqStep!;
        Require(step.Draft.Speeds.Count == 0 && step.Draft.Trims.Count == 0 && step.MissingSlot == "speed",
            $"the speed is asked first (button {byButton}): {step.Draft.Speeds.Count} speeds, asks '{step.MissingSlot}'");
        Require(studio.FindControl<TextBlock>("Stage2QuestionText")!.Text!.Contains("speed", StringComparison.Ordinal), "the first question is the speed");
        string label = (string)quick.Content!;
        Require(quick.IsVisible && label.Contains("6.0 kn", StringComparison.Ordinal) && label.Contains("below your 10 kn minimum", StringComparison.Ordinal),
            "the quick answer names the conflict: " + label);

        Require(Wait(studio.ExecuteCommandAsync("/visualize 12kn 3deg")).Succeeded, "Live GPU runs inside the brief");
        Require(Wait(studio.ExecuteCommandAsync("/solve")).Succeeded, "the setup opens again");
        Require(!((string)quick.Content!).Contains("your", StringComparison.Ordinal), "a speed inside the brief has no conflict: " + quick.Content);
        TriggerButton(quick);
        StudioDesktopTests.WaitIdle(controller, studio);
        pump(() => studio.ActiveSimReqStep is { Ready: true });
        Require(studio.ActiveSimReqStep!.Draft.Speeds is [{ Value: 12 }], "the quick answer still answers every question");
    });

    /// <summary>FR-196: a reopened foil keeps the brief's stated speeds, so the quick answer still names the conflict.</summary>
    private static void CheckReopenedConflict() => Reopened(WideBrief, (_, _, label) =>
        Require(label.Contains("6.0 kn", StringComparison.Ordinal) && label.Contains("below your 10 kn minimum", StringComparison.Ordinal),
            "the quick answer names the conflict after a reopen: " + label));

    /// <summary>K-24: a brief at 60 cm, saved and reopened, is offered and answered at 60 cm, not at the 45 cm that stands in for no brief.</summary>
    private static void CheckReopenedDepth() => Reopened(WideBrief.Replace("--depth-m 0.45", "--depth-m 0.60", StringComparison.Ordinal), (again, reopened, label) =>
    {
        reopened.FindControl<Button>("Stage2QuickAnswerButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        StudioDesktopTests.WaitIdle(again, reopened);
        double? depth = reopened.ActiveSimReqStep!.Draft.Depth?.Value;
        Console.WriteLine($"INFO reopened brief at 0.60 m: label '{label}', the command's depth {depth}");
        Require(label.Contains("60 cm", StringComparison.Ordinal) && depth is 0.6, $"the label and the command say the brief's depth: '{label}', {depth}");
    });

    private static void Reopened(string brief, Action<WorkbenchController, StudioWorkspaceView, string> read) => With((controller, studio, pump, root) =>
    {
        Require(Wait(studio.ExecuteCommandAsync(brief)).Succeeded, "the brief is read");
        string project = Path.Combine(root, "reopened-brief.cfdw.json");
        Require(Wait(controller.SaveAsync(project)).Code == "OK", "the foil is saved");
        using var again = new WorkbenchController { CfdSubstrateFactory = new ThrowingSubstrateFactory() };
        var reopened = new StudioWorkspaceView { LiveGpuOptionsOverride = new LiveGpuSimulatorOptions(LiveGpuGridPreset.Compact, SubStepsPerFrame: 4, ParticleCount: 96, AllowHardwareGpu: false) };
        var window = new Window { Width = 1440, Height = 900, Content = reopened };
        try
        {
            window.Show();
            Require(Wait(again.OpenAsync(project)) is OpenOutcome.Opened, "the foil opens again");
            reopened.BindController(again);
            Require(Wait(reopened.ExecuteCommandAsync("/visualize 6kn 3deg")).Succeeded, "Live GPU runs at 6 kn");
            Require(Wait(reopened.ExecuteCommandAsync("/solve")).Succeeded, "the setup opens");
            pump(() => reopened.UxState == StudioUxState.CfdGrilling);
            read(again, reopened, (string)reopened.FindControl<Button>("Stage2QuickAnswerButton")!.Content!);
        }
        finally { window.Close(); }
    });

    /// <summary>FR-213: a solver that is not ready is said when the setup opens, not after the last answer; the probe never trims runs.</summary>
    private static void CheckSolverNotReadyFirst() => With((controller, studio, pump, root) =>
    {
        var factory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing);
        controller.CfdSubstrateFactory = factory;
        string why = RunCopy.Refusal(CfdSubstrateRefusal.DistroMissing);
        string said = Wait(studio.ExecuteCommandAsync("/solve")).ReceiptLine;
        int at = said.IndexOf(why, StringComparison.Ordinal), asked = said.IndexOf("What speed", StringComparison.Ordinal);
        Require(at >= 0 && asked > at, "the receipt says it before the first question: " + said);
        var card = studio.FindControl<Border>("Stage2GrillCard")!;
        var shown = card.GetLogicalDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).ToList();
        int notice = shown.FindIndex(c => c is TextBlock { Text: { } t } && t == why);
        int question = shown.FindIndex(c => c.Name == "Stage2QuestionText");
        Require(notice >= 0 && notice < question, $"the card says it above the question ({notice}, {question})");
        Require(shown.OfType<Button>().Any(b => b.Content as string == "Open Solver setup"), "with a button that opens Solver setup");
        Require(factory.CreateCalls == 0, "asking builds nothing and trims nothing");

        controller.CfdSubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
        Require(!Wait(studio.ExecuteCommandAsync("/solve")).ReceiptLine.Contains(why, StringComparison.Ordinal), "a ready solver is not remarked on");
        Require(!card.GetLogicalDescendants().OfType<Button>().Any(b => b.Content as string == "Open Solver setup" && b.IsEffectivelyVisible), "and has no button");
    });

    private static void CheckToolbarSolve() => With((controller, studio, pump, _) =>
    {
        var button = studio.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b => b.Content as string == "Solve in 3D (OpenFOAM)");
        Require(button is { IsEffectivelyVisible: true, IsEnabled: true } && !studio.IsLiveGpuActive, "the viewer toolbar offers the 3D solve with Live GPU off");
        Require(button!.Parent == studio.FindControl<Button>("RunPolarSweepButton")!.Parent, "beside the other viewer actions");
        TriggerButton(button);
        StudioDesktopTests.WaitIdle(controller, studio);
        pump(() => studio.UxState == StudioUxState.CfdGrilling);
        Require(studio.StreamEntries[^1].CommandOrPrompt == "/solve" && studio.ActiveSimReqStep!.MissingSlot == "speed", "it sends a bare /solve: " + studio.StreamEntries[^1].CommandOrPrompt);
        string question = studio.FindControl<TextBlock>("Stage2QuestionText")!.Text!;
        Require(studio.FindControl<Border>("Stage2GrillCard")!.IsVisible && question.Contains("What speed", StringComparison.Ordinal), "the person is asked the speed: " + question);

        var solver = new GatedStagingSubstrate();
        controller.CfdSubstrateFactory = new StubSubstrateFactory(solver);
        Require(Confirm(studio, Answer).Succeeded, "a run starts");
        pump(() => solver.Entered.Task.IsCompleted);
        TriggerButton(button);
        StudioDesktopTests.WaitIdle(controller, studio);
        pump(() => studio.StreamEntries[^1].CommandOrPrompt == "/solve");
        string refusal = studio.StreamEntries[^1].Summary;
        Wait(studio.ExecuteCommandAsync("/solve stop"));
        pump(() => studio.ActiveSolve.IsCompleted);
        Require(refusal == "A simulation is already running. Type /solve stop to cancel it first.", "a click during a run is refused in the log: " + refusal);
    });

    /// <summary>FR-215: one constant says how long a point takes; the start receipt says when the run should end.</summary>
    private static void CheckTimeEstimate() => With((controller, studio, pump, _) =>
    {
        var literal = SourceFiles("CfdWorkbench.Core", "CfdWorkbench.Analysis", "CfdWorkbench.Desktop", "CfdWorkbench.Cli")
            .Where(f => Path.GetFileName(f) != "SolveTimeEstimate.cs" &&
                Regex.IsMatch(File.ReadAllText(f), @"\b(two|2|1\.5|one and a half)[ -]?h(ours?|rs?)?\b|\b(90|120)[ -]?min(utes?|s)?\b", RegexOptions.IgnoreCase)).Select(Path.GetFileName).ToArray();
        Require(literal.Length == 0, "no file writes the time out: " + string.Join(", ", literal));

        var solver = new GatedStagingSubstrate();
        controller.CfdSubstrateFactory = new StubSubstrateFactory(solver);
        var before = DateTime.Now;
        Wait(studio.ExecuteCommandAsync("/solve"));
        Wait(studio.ExecuteCommandAsync(TwoPoints));
        var plan = StudioSolvePlan.From(controller.ActiveSession, studio.ActiveSimReqStep!.Document!, false);
        string shown = StudioCopy.SolveStarted(plan, new DateTime(2026, 12, 29, 12, 0, 0));
        Require(shown.Contains("Each point takes about 2 hours on 16 processor cores, so expect it to finish about 2026-12-29 16:00.", StringComparison.Ordinal), "two points from noon: " + shown);
        string said = Wait(studio.ConfirmSimReqSetupAsync()).ReceiptLine;
        pump(() => solver.Entered.Task.IsCompleted);
        Wait(studio.ExecuteCommandAsync("/solve stop"));
        pump(() => studio.ActiveSolve.IsCompleted);
        var time = Regex.Match(said, @"finish(?:es)? about (\d{4}-\d{2}-\d{2} \d{2}:\d{2})");
        Require(time.Success, "the start receipt holds a finish time: " + said);
        var finish = DateTime.ParseExact(time.Groups[1].Value, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        double minutes = (finish - before).TotalMinutes, expected = 240;
        Require(Math.Abs(minutes - expected) < 2, $"two points end after twice the estimate ({minutes:0} min, {expected} min)");
    });

    /// <summary>FR-215: closing the foil stops the point that is solving, not only the later ones, and the start receipt says so.</summary>
    private static void CheckStartReceiptClose() => With((controller, studio, pump, _) =>
    {
        var solver = new GatedStagingSubstrate();
        controller.CfdSubstrateFactory = new StubSubstrateFactory(solver);
        string said = Confirm(studio, TwoPoints).ReceiptLine;
        pump(() => solver.Entered.Task.IsCompleted);
        controller.CloseFoil();
        pump(() => studio.ActiveSolve.IsCompleted);
        Require(!solver.Release.Task.IsCompleted, "the point was still solving when the close ended it");
        Require(said.Contains("the run stops and the point it is solving has no result", StringComparison.Ordinal) && !said.Contains("later points", StringComparison.Ordinal),
            "the receipt says what closing the foil does: " + said);
    });

    private static CouncilReportProjection Council(object[] rows, bool feasible, WingStrategyReport strategy, out WingCouncilReport report)
    {
        var c = strategy.Candidates[0];
        report = new WingCouncilReport("run", "consent", "packet", strategy.BriefBlake3, 42, new Dictionary<string, string>(), [],
            [new CouncilCandidateLedgerRow("a", ["seat"], c.FoilDslBase64Chunks, c.SourceBlake3, c.SurfaceHash, Slug: c.CandidateSlug)],
            [new("one", "receipts", "open", JsonSerializer.SerializeToElement(new { candidate = "g1:a", feasible, rows })),
             new("two", "disposition", "converge", JsonSerializer.SerializeToElement(new { candidate = "g1:a", disposition = feasible ? "pick" : "ruled-out", reason = feasible ? "FR-150 guarded Pareto order" : "standing HardVeto" })),
             new("three", "terminal", "converge", JsonSerializer.SerializeToElement(new { outcome = feasible ? "Converged" : "NoFeasibleCandidate", pick = feasible ? "g1:a" : null }))]);
        return CouncilReportProjection.Build(report);
    }

    private static WingStrategyReport Strategy(StudioWorkspaceView studio)
    {
        Require(Wait(studio.ExecuteCommandAsync(WideBrief)).Succeeded, "the brief is read");
        Require(Wait(studio.ExecuteCommandAsync("/wing strategize --candidates 2 --stations 3 --seed 42")).Succeeded, "two wings are proposed");
        return studio.ActiveWingStrategy!;
    }

    private static void CheckCouncilReceipt() => With((_, studio, _, _) =>
    {
        object[] rows =
        [
            new { dimension = "cavitation", metric = "cavitation-margin", value = -1.0028, unit = "1", threshold = 0.0, comparator = "<", crossed = true },
            new { dimension = "cavitation", metric = "critical-speed", value = 13.8069, unit = "kn", threshold = 17.5, comparator = "<", crossed = true },
            new { dimension = "exploitation", metric = "analysis-confidence", value = 0.49996, unit = "1", threshold = 0.5, comparator = "<", crossed = true },
        ];
        string reason = Council(rows, false, Strategy(studio), out _).RuledOut.Single().BlockingReason!;
        Require(!Regex.IsMatch(reason, @"\d 1\b"), "a value without a unit has none: " + reason);
        Require(reason.Contains("cavitation margin \u22121.00 below the limit of 0.", StringComparison.Ordinal), "three figures and a true minus: " + reason);
        Require(reason.Contains("critical speed 13.8 kn below the limit of 17.5 kn", StringComparison.Ordinal), "a unit stays: " + reason);
        Require(!reason.Contains("0.500 below the limit of 0.500", StringComparison.Ordinal), "a crossed value never reads equal to its limit: " + reason);
    });

    /// <summary>FR-206: the words give the steady estimate as the number; the lattice is the picture.</summary>
    private static void CheckLiveGpuStatus() => With((controller, studio, pump, _) =>
    {
        Require(LiveGpuProvenance.TierBadgeLabel.Contains("qualitative", StringComparison.Ordinal) &&
            LiveGpuProvenance.CompactBadgeLabel.Contains("qualitative", StringComparison.Ordinal), "both tier labels say qualitative: " + LiveGpuProvenance.CompactBadgeLabel);
        studio.LiveGpuOptionsOverride = new LiveGpuSimulatorOptions(LiveGpuGridPreset.Compact, SubStepsPerFrame: 4, ParticleCount: 96, AllowHardwareGpu: false);
        Require(Wait(studio.ExecuteCommandAsync("/visualize 18kn 4deg")).Succeeded, "Live GPU runs");
        Wait(studio.PumpLiveGpuFrameOnceAsync());
        Dispatcher.UIThread.RunJobs();
        string status = Wait(studio.ExecuteCommandAsync("/visualize status")).ReceiptLine;
        string hud = studio.FindControl<TextBlock>("LiveGpuHudText")!.Text!;
        foreach (string text in new[] { status, hud })
            Require(Regex.IsMatch(text, @"CL -?\d\.\d\d, steady CPU vortex-lattice estimate, deep water, no stall \(not from the GPU flow\)") && !text.Contains("min Cp", StringComparison.Ordinal) &&
                !Regex.IsMatch(text, @"\bCd\b"), "only the steady lift, to two decimals, with its words: " + text);
        Require(File.Exists(Path.Combine(SourceRoot(), "docs", "notes", "note-20261229-live-gpu-tier-limits.md")), "a decision note records the tier's limits");
    });

    private static void CheckLocalSweepLabel() => With((_, studio, _, _) =>
    {
        string label = (string)studio.FindControl<Button>("RunPolarSweepButton")!.Content!;
        Require(label.Contains("local", StringComparison.OrdinalIgnoreCase), "the local sweep says it is local: " + label);
    });

    private static StudioStreamFrame YPlusFrame(double? yPlusMax) => new(1, 60, "running",
        new FlowRunTelemetry("500", 500, new Dictionary<string, double>(), new Dictionary<string, double>(), 0.2, 0.01, null, null, null, null, yPlusMax, null), null, null, "");

    private static void CheckYPlusAndDegrees() => With((controller, studio, pump, _) =>
    {
        var strip = studio.FindControl<TextBlock>("RunYPlusText")!;
        Require(strip.Text!.StartsWith("y+ max", StringComparison.Ordinal), "the strip opens with one label: " + strip.Text);
        studio.ApplyStreamFrame(YPlusFrame(null));
        Require(strip.Text!.StartsWith("y+ max", StringComparison.Ordinal), "one label while it waits: " + strip.Text);
        studio.ApplyStreamFrame(YPlusFrame(1.2));
        Require(strip.Text!.StartsWith("y+ max 1.20", StringComparison.Ordinal), "and with a value: " + strip.Text);

        // The parser reads the sign, so what a button says is also what it sends.
        var read = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", new string('a', 64)).Draft, "15 kn at 3 degrees, 45 cm deep, salt water at 22 °C");
        Require(read is { Ready: true, Draft: { WaterTemp: { Value: 22, Unit: "C" }, Trims.Count: 1 } }, "the setup reads 22 °C: " + read.NextQuestion);

        // A temperature in a FoilReq or SimReq document is grammar ("temp: 15 C"), and the --water answer is text only the parser reads.
        var bare = SourceFiles("CfdWorkbench.Desktop/Studio", "CfdWorkbench.Desktop/Setup", "CfdWorkbench.Desktop/Run", "CfdWorkbench.Analysis/Studio", "CfdWorkbench.Core/Studio")
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (File: Path.GetFileName(f), Line: i + 1, Text: line)))
            .Where(l => !l.Text.TrimStart().StartsWith("//", StringComparison.Ordinal) && l.Text.Contains('"') && Regex.IsMatch(l.Text, @"(\d|\}|\]) C(?=[""., )}…]|$)"))
            .Where(l => !l.Text.Contains("temp: 15 C", StringComparison.Ordinal) && !(l.File == "StudioSolvePlan.cs" && l.Text.Contains(":R} C", StringComparison.Ordinal)))
            .Select(l => $"{l.File}:{l.Line} {l.Text.Trim()}").ToArray();
        Require(bare.Length == 0, "every temperature has the degree sign:\n" + string.Join("\n", bare));

        controller.CfdSubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
        Wait(studio.ExecuteCommandAsync("/solve"));
        Wait(studio.ExecuteCommandAsync("15 kn at 3 degrees, salt water at 22 °C"));
        string chips = string.Join(" ", studio.FindControl<WrapPanel>("Stage2SlotChipsPanel")!.Children.OfType<Button>().Select(b => b.Content));
        Require(chips.Contains("22 °C", StringComparison.Ordinal), "the water chip shows the sign: " + chips);
    });

    private static void CheckYPlusWallTreatment() => With((controller, studio, pump, _) =>
    {
        var strip = studio.FindControl<TextBlock>("RunYPlusText")!;
        studio.ApplyStreamFrame(YPlusFrame(1.2));
        Require(strip.Text!.Contains("wall treatment not recorded", StringComparison.Ordinal), "an unknown treatment is said: " + strip.Text);

        var bundle = StudioDesktopTests.BuildSampleFlowBundle(controller.ActiveSession.Snapshot().SurfaceHash) with { YPlusP95 = 0.9 };
        var fact = StudioOrchestrator.BuildLedger(null, bundle, null).Single(f => f.Name.StartsWith("y+", StringComparison.Ordinal));
        Require(fact.Name.Contains("wall treatment not recorded", StringComparison.Ordinal), "the evidence line says it too: " + fact.Name);

        foreach (var (kind, words) in new[] { (WallTreatmentKind.WallResolved, "wall-resolved"), (WallTreatmentKind.SpaldingAllYPlus, "Spalding") })
        {
            studio.ApplyStreamFrame(YPlusFrame(1.2) with { WallTreatment = kind });
            Require(strip.Text!.Contains(words, StringComparison.Ordinal), $"the strip names {kind}: {strip.Text}");
            var known = StudioOrchestrator.BuildLedger(null, bundle with { WallTreatment = kind }, null).Single(f => f.Name.StartsWith("y+", StringComparison.Ordinal));
            Require(known.Name.Contains(words, StringComparison.Ordinal), $"the evidence line names {kind}: {known.Name}");
        }
        string json = JsonSerializer.Serialize(bundle);
        Require(!json.Contains("WallTreatment", StringComparison.OrdinalIgnoreCase), "a bundle without one writes no key, so older hashes hold");
    });

    /// <summary>P5: a council row whose confidence was never recorded says so; no number stands in for it.</summary>
    private static void CheckConfidenceNotRecorded() => With((_, studio, _, _) =>
    {
        var strategy = Strategy(studio);
        var projection = Council([new { dimension = "drag", metric = "weighted-drag", value = 31.6, unit = "N", crossed = false }], true, strategy, out var report);
        Require(projection.Pick is { Confidence: null, DragN: 31.6 }, "the pick has a drag and no confidence");
        studio.ReplaceWingCouncilGoalSeekForTesting(StudioWorkspaceView.ProjectCouncilToGoalSeekReport(strategy.Brief, report, projection), report);
        var pane = studio.GetLogicalDescendants().OfType<WingCandidatePane>().Single();
        string text = string.Join(" | ", pane.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
        Require(text.Contains("not recorded", StringComparison.Ordinal) && !text.Contains("0.900", StringComparison.Ordinal) && !text.Contains("0.400", StringComparison.Ordinal)
            && !text.Contains("Low confidence", StringComparison.Ordinal), "the row says not recorded: " + text);
    });

    /// <summary>F-20: the missing confidence passes the ranking, the load, the promote, the audit and the project file. Nothing throws and no number stands in.</summary>
    private static void CheckMissingConfidenceEveryUse() => With((controller, studio, pump, root) =>
    {
        var strategy = Strategy(studio);
        void ShowsNotRecorded(string row)
        {
            string text = string.Join(" | ", Pane().GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
            Require(text.Contains("not recorded", StringComparison.Ordinal) && !Regex.IsMatch(text, @"\b0\.[49]00\b"), $"the {row} row shows no stand-in confidence: {text}");
        }
        WingCandidatePane Pane() => studio.GetLogicalDescendants().OfType<WingCandidatePane>().Single();
        object[] rows = [new { dimension = "drag", metric = "weighted-drag", value = 31.6, unit = "N", crossed = false }];

        var refused = Council(rows, false, strategy, out var refusedReport);
        var gap = StudioWorkspaceView.ProjectCouncilToGoalSeekReport(strategy.Brief, refusedReport, refused);
        var missing = gap.Candidates.Single() with { CandidateSlug = "missing" };
        Require(!missing.Feasible && missing.WeightedDragN == 31.6, "a failed row with a drag and no confidence");
        var recorded = missing with { CandidateSlug = "recorded", CandidateId = "recorded", GuardVerdict = missing.GuardVerdict with { MinAnalysisConfidence = 0.3 } };
        studio.ReplaceWingCouncilGoalSeekForTesting(gap with { Candidates = [missing, recorded] }, refusedReport);
        string closest = string.Join(" | ", Pane().NextActions.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
        Require(closest.Contains("recorded \u00B7", StringComparison.Ordinal) && !closest.Contains("missing \u00B7", StringComparison.Ordinal), "a missing confidence ranks after a recorded one: " + closest);

        studio.ReplaceWingCouncilGoalSeekForTesting(gap with { Candidates = [missing] }, refusedReport);
        ShowsNotRecorded("failed");
        var load = Pane().NextActions.ActionButtons[0];
        load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, load));
        StudioDesktopTests.WaitIdle(controller, studio);
        pump(() => studio.StreamEntries[^1].Summary.Contains("Your wing is unchanged", StringComparison.Ordinal));

        var picked = Council(rows, true, strategy, out var pickedReport);
        var report = StudioWorkspaceView.ProjectCouncilToGoalSeekReport(strategy.Brief, pickedReport, picked);
        studio.ReplaceWingCouncilGoalSeekForTesting(report, pickedReport);
        ShowsNotRecorded("picked");
        Wait(Pane().PreviewReady);
        var promoted = Wait(studio.ExecuteCommandAsync("/wing promote " + report.Candidates.Single().CandidateSlug));
        Require(promoted is { Succeeded: true, MutatedGeometry: true }, "the wing is promoted: " + promoted.ReceiptLine);
        var decision = controller.ActiveSession.ReadStudioSession()!.Decisions![^1];
        Require(decision.DecisionKind == "wing-promote" && decision.KeyMetrics!.Any(m => m.Name == "Drag") && decision.KeyMetrics!.All(m => double.IsFinite(m.Value) && !m.Name.Contains("onfidence", StringComparison.Ordinal)),
            "the decision holds the drag and no confidence");

        string path = Path.Combine(root, "missing-confidence.cfdw.json");
        Require(Wait(controller.SaveAsync(path)).Code == "OK" && File.Exists(path), "the project saves");
    });

    private static void CheckDesignRows()
    {
        string[] lines = File.ReadAllLines(Path.Combine(SourceRoot(), "DESIGN.md"));
        string field = lines.Single(l => l.StartsWith("| Result field |", StringComparison.Ordinal)), run = lines.Single(l => l.StartsWith("| Run console |", StringComparison.Ordinal));
        Require(field.Contains("batlow", StringComparison.Ordinal) && field.Contains("vik", StringComparison.Ordinal) && !field.Contains("cividis", StringComparison.Ordinal), "the colormaps the build uses: " + field);
        foreach (string built in new[] { "Run queue & history", "Pipeline status", "Mesh quality gate", "Residuals & force coefficients", "Failure diagnostics & case diff" })
            Require(run.Contains(built, StringComparison.Ordinal), $"the Run view as built has '{built}': {run}");
        Require(!run.Contains("log axis", StringComparison.Ordinal) && !run.Contains("resource meters", StringComparison.Ordinal), "and names nothing it does not have: " + run);
    }
}

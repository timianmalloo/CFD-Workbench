using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Notebook;
using CfdWorkbench.Desktop.Studio;
using CfdWorkbench.Desktop.Sweeps;
using CfdWorkbench.Persistence;
using static CfdWorkbench.Desktop.Tests.ExportTests;

namespace CfdWorkbench.Desktop.Tests;

public static class StudioWave6GrillingAndChartsTests
{
    private const string Surf = "/wing brief Wave riding, 90kg rider, board, wing and additional components weight less than 8kg, " +
        "keep total span under 950mm, keep AR above 8.5 but no more than 11, target surface area between 600cm2 and 800 cm2, " +
        "tip chord less than 25% of root chord, takeoff <= 11 kn, cruise 13..17 kn, top speed 22 kn";

    /// <summary>The mode --wave6-long.</summary>
    public static void RunLong()
    {
        DesktopChecks.Check("Wave6Studio_SurfBriefAndWalkthrough", Walkthrough);
        DesktopChecks.Check("Wave6Studio_BriefOfNumbers_ApplyScreensIt", BriefOfNumbers);
    }

    public static void Run()
    {
        DesktopChecks.Check("Wave6Studio_RepairConsensus", Consensus);
        DesktopChecks.Check("Wave6Studio_StatedTipTaper_StaysAndIsDisclosed", StatedTipTaper);
        DesktopChecks.Check("Wave6Studio_UnitsChartAndLedger", Chart);
        DesktopChecks.Check("Wave6Studio_SessionRoundTripAndAudit", Session);
        DesktopChecks.Check("Wave7Studio_GrillingAlwaysHasOtherAndFoldsCriteria", Wave7GrillingOtherAcrossSurfaces);
        DesktopChecks.Check("Wave7Studio_ResizableFlowSidePane", Wave7ResizableFlowSidePane);
        DesktopChecks.Check("Wave7Studio_FlowPresetChipsAndLocalPreview", Wave7FlowPresetChipsAndLocalPreview);
    }

    private static T WaitStudio<T>(Task<T> task, int timeoutSeconds = 90)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(timeoutSeconds);
        while (!task.IsCompleted)
        {
            if (DateTime.UtcNow >= deadline) throw new TimeoutException("studio check did not complete");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        return task.GetAwaiter().GetResult();
    }

    private static void WaitStudio(Task task, int timeoutSeconds = 90)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(timeoutSeconds);
        while (!task.IsCompleted)
        {
            if (DateTime.UtcNow >= deadline) throw new TimeoutException("studio check did not complete");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        task.GetAwaiter().GetResult();
    }

    private static string Run(StudioWorkspaceView studio, string prompt)
    {
        var outcome = WaitStudio(studio.ExecuteCommandAsync(prompt));
        True(outcome.Succeeded, outcome.ReceiptLine);
        return outcome.ReceiptLine;
    }

    private static StudioWorkspaceView Seed(WorkbenchController controller)
    {
        var studio = new StudioWorkspaceView();
        studio.BindController(controller);
        Run(studio, "/seed wingfoil-surf --acknowledge-flagged");
        return studio;
    }

    private static void Accessible(Control control)
    {
        True(!string.IsNullOrWhiteSpace(AutomationProperties.GetName(control)), "Missing name " + control.Name);
        True(!string.IsNullOrWhiteSpace(ToolTip.GetTip(control)?.ToString()), "Missing tip " + control.Name);
    }

    private static void Consensus()
    {
        var a = new CouncilRepairAction(CouncilRepairKind.SetWashout, -0.8);
        var b = a with { Value = -0.5 };
        Equal(-0.65, MultiModelRigorCouncil.MergeRepairs([b, a])!.Value!.Value);
        Equal(-0.5, MultiModelRigorCouncil.MergeRepairs([a, b, b])!.Value!.Value);
        True(MultiModelRigorCouncil.MergeRepairs([a, b with { Op = CouncilRepairKind.SetArchAngle }]) == null,
            "Separate operations must conflict");
        var channel = new CouncilRepairAction(CouncilRepairKind.ChannelDelta, 0.1, "twist");
        True(MultiModelRigorCouncil.MergeRepairs([channel, channel with { Channel = "sweep" }]) == null,
            "Separate channels must conflict");
        var profile = new CouncilRepairAction(CouncilRepairKind.AssignProfile, Eta: 0.51, ProfileId: "one");
        Equal(0.5, MultiModelRigorCouncil.MergeRepairs([profile, profile with { Eta = 0.49 }])!.Eta!.Value);
        True(MultiModelRigorCouncil.MergeRepairs([profile, profile with { ProfileId = "two" }]) == null, "Separate profiles");
    }

    private static string[] Applies(WorkbenchController of) =>
        of.ActiveSession.ReadStudioSession()!.AuditEntries!.Where(e => e.Action == "grill.apply").Select(e => e.Outcome).ToArray();

    private static void Walkthrough()
    {
        using var controller = new WorkbenchController();
        var studio = Seed(controller);
        var receipt = Run(studio, Surf);
        var brief = studio.ActiveWingBrief!;
        True(Math.Abs(brief.LoadN - 98 * Labels.StandardGravity) < 0.01 && Math.Abs(brief.AspectRatio - 9.755) < 1e-6 &&
             Math.Abs(brief.MaxSpanM - Math.Sqrt(0.07 * 9.755)) < 1e-6 && Math.Abs(brief.EstimatedTaper - 0.249) < 1e-9, receipt);   // "above 8.5" and "less than 25 %" leave their own value out
        var card = studio.FindControl<InfeasibleGrillCard>("StudioInfeasibleGrillCard")!;
        foreach (var prompt in new[] { "/analyze the issues with the current candidate and grill me", "analyze the issues with the current candidate",
            "grill me on how to change the parameters", "/grill" })
        {
            card.Clear();
            string analysis = Run(studio, prompt);
            True(card.IsVisible && card.Plan != null && card.CurrentAdjustment != null, prompt);
            True(analysis.Contains("inside every limit of the lift method") && analysis.Contains("Pressure screen at ") && analysis.Contains("Drag") &&   // the words that the lenses cleared in ST r6
                analysis.Contains("Lift") && analysis.Contains("taper"), analysis);
        }
        True(StudioSlashCommandParser.Parse(card.CurrentAdjustment!.WingSlashCommand).Command is
            StudioSlashCommand.Wing { Brief.TargetAreaM2: > 0, Brief.KitKg: null }, "Adjusted command can be recalled from history; it holds the change, and the words keep what they state: " + card.CurrentAdjustment.WingSlashCommand);
        // The brief is words and no council is ready: Apply is refused, and the numbers run only by the person's own choice.
        card.CommitChoices();
        WaitStudio(studio.ActiveAdjustment);
        True(studio.ActiveWingGoalSeek is null && studio.StreamEntries[^1].RepairCommand?.EndsWith(" --structured-only", StringComparison.Ordinal) == true,
            studio.StreamEntries[^1].Summary);
        True(Applies(controller) is ["refused"] && StudioRecords.ExtractCouncilPriorContext(controller.ActiveSession.ReadStudioSession())!.PriorAppliedRepairs.Count == 0,
            "A refused Apply is recorded as: " + string.Join(",", Applies(controller)));
        Run(studio, studio.StreamEntries[^1].RepairCommand!);
        True(studio.ActiveWingGoalSeek is { Candidates.Count: > 0 } && studio.ActiveWingBrief!.RawUserPrompt == Surf["/wing brief ".Length..],
            "The structured-only choice runs the local screening and keeps the words: " + studio.ActiveWingBrief!.RawUserPrompt);
    }

    private static void StatedTipTaper()
    {
        using var controller = new WorkbenchController();
        var studio = Seed(controller);
        Run(studio, "/wing brief 90 kg rider, area 600 cm2, span under 950mm, tip chord 3% of root, speeds 10, 14, 18 kn");
        // Rulings 417 D2 and 420 D5: the stated 3 % stays. Before, it became 28 %.
        True(studio.ActiveWingBrief!.EstimatedTaper == 0.03 && studio.StreamEntries[^1].Summary.Contains("the tip is under the checked range"), "Tip Reynolds disclosure");
    }

    // A brief of numbers has no words to lose: Apply screens it as before.
    private static void BriefOfNumbers()
    {
        using var numbers = new WorkbenchController();
        var studio = Seed(numbers);
        var card = studio.FindControl<InfeasibleGrillCard>("StudioInfeasibleGrillCard")!;
        Run(studio, "/wing brief --discipline surf --mass-kg 90 --kit-kg 8 --area-cm2 700 --max-span-m 0.826 --taper 0.25 --speeds-kn 11,15,22");
        Run(studio, "/grill");
        card.CommitChoices();
        WaitStudio(studio.ActiveAdjustment);
        True(Applies(numbers) is ["applied"], "Adjustment audit: " + string.Join(",", Applies(numbers)));
        True(!card.IsBusy && studio.ActiveWingGoalSeek is { } report && card.IsVisible == (report.FeasibleCount == 0) &&
            (!card.IsVisible || card.ResidualWarningBand.IsVisible), studio.StreamEntries[^1].Summary);
    }

    private static void Chart()
    {
        using var controller = new WorkbenchController();
        var studio = Seed(controller);
        var window = new Window { Content = studio, Width = 1440, Height = 850 };
        try
        {
            window.Show();
            StudioDesktopTests.WaitIdle(controller, studio);
            var chart = studio.FindControl<PerformanceCurveChart>("StudioLiftDragChart")!;
            var picker = studio.FindControl<WrapPanel>("StudioAlphaSwitcherPanel")!;
            var toggle = studio.FindControl<Button>("StudioUnitsToggleButton")!;
            Accessible(toggle);
            var data = chart.ChartData!;
            True(double.IsFinite(studio.LatestLocalEvaluation!.ZeroLiftAlphaDeg), "Finite round-nose integral");
            True(chart.IsVisible && data.TableRows.Count == 16 && data.Series[1].UseSecondaryYAxis &&
                data.YAxisLabel.Contains("kg") && data.SecondaryYAxisLabel!.Contains("kg") && data.XAxisLabel.Contains("kn"), $"Dual axes visible {chart.IsVisible}, {data?.TableRows.Count} rows, {data?.YAxisLabel}, {data?.SecondaryYAxisLabel}, {data?.XAxisLabel}, local {studio.LatestLocalEvaluation != null}, {studio.UxState}");
            True(data!.AvailableAlphasDeg.SequenceEqual(new double[] { 0, 2, 4, 6 }), "Angles");
            foreach (var button in picker.Children.OfType<ToggleButton>()) Accessible(button);
            picker.Children.OfType<ToggleButton>().Last().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            StudioDesktopTests.WaitIdle(controller, studio);
            Equal(6.0, chart.ChartData!.SelectedAlphaDeg!.Value);
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            StudioDesktopTests.WaitIdle(controller, studio);
            Equal(Units.Imperial, controller.AnalysisUnits);
            True(chart.ChartData!.YAxisLabel.Contains("lb") && chart.ChartData.SecondaryYAxisLabel!.Contains("lb") &&
                chart.ChartData.XAxisLabel.Contains("kn") && chart.ChartData.SelectedAlphaDeg == 6, "Imperial readback");
            var ledger = StudioOrchestrator.BuildLedger(studio.LatestLocalEvaluation, null, null);
            // Without a stated speed the verdict stands in the middle of the cruise band, where each strip of this wing has its section drag (ST r6).
            True(studio.LatestLocalEvaluation is { TotalDragNewtons: > 0, DragNotAssessed: null } && ledger.Any(f => f.Name == "drag"), $"a drag at the speed of the verdict: {studio.LatestLocalEvaluation?.DragNotAssessed}");
            foreach (string name in new[] { "lift", "load" })
                foreach (string unit in new[] { "N", "kg", "lb" })
                    True(ledger.Any(f => f.Name.StartsWith(name) && f.Unit == unit), $"{name} {unit}");
            // At the 25 kn that the verdict once took for every wing, the wide strips have none: the estimate says so, and it gives no drag.
            const string noDrag = "Not assessed: a part of the wing has no section drag, because Re is outside the polar's range";
            var at25 = controller.ActiveSession.Snapshot();
            var fast = StudioOrchestrator.EvaluateLocal(new StudioLocalRequest(at25.Source, at25.AcceptedId!, 25 * DisciplinePresets.KnotsToMps, 2.5, 1026.02));
            Equal(noDrag, fast.DragNotAssessed!);
            True(!StudioOrchestrator.BuildLedger(fast, null, null).Any(f => f.Name == "drag"), "a drag that is not assessed is no fact");
            // The same wing where every strip has its section drag: the drag stands in three units, each the same force.
            var snap = controller.ActiveSession.Snapshot();
            var slow = StudioOrchestrator.EvaluateLocal(new StudioLocalRequest(snap.Source, snap.AcceptedId!, 5.0, 2.5, 1026.02));
            double force = slow.TotalDragNewtons ?? throw new InvalidOperationException("the seeded wing has a drag at 5 m/s: " + slow.DragNotAssessed);
            var drags = StudioOrchestrator.BuildLedger(slow, null, null).Where(f => f.Name.StartsWith("drag")).ToArray();
            foreach (var (unit, value) in new[] { ("N", force), ("kg", force / 9.80665), ("lb", force / 4.4482216152605) })
                True(drags.Any(f => f.Unit == unit && Math.Abs(f.Value - value) < 1e-6 * value), $"drag {value:0.###} {unit} in {string.Join(", ", drags.Select(f => $"{f.Value:0.###} {f.Unit}"))}");
            True(ledger.Any(f => f.Unit == "kn") && ledger.Any(f => f.Unit == "m/s"), "Speed facts");
            // A person who states 25 kn alone still reads in the verdict and in /analyze why there is no drag, and the ledger holds none.
            Run(studio, "/wing brief 90 kg rider, 25 kn");
            Run(studio, "/verdict --offline");
            StudioDesktopTests.WaitIdle(controller, studio);
            var stated = studio.LatestLocalEvaluation!;
            string rows = string.Join("\n", studio.FindControl<StackPanel>("VerdictGoalRows")!.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
            string analyzed = Run(studio, "/analyze");
            Console.WriteLine($"MARGIN stated 25 kn: {stated.DragNotAssessed} | {rows.ReplaceLineEndings(" / ")} | {analyzed.ReplaceLineEndings(" / ")}");
            True(stated is { TotalDragNewtons: null, DragNotAssessed.Length: > 0 } && rows.Contains(stated.DragNotAssessed!, StringComparison.Ordinal) && analyzed.Contains("Drag " + StudioVerdictWords.NotAssessed(stated, controller.UnitPreferences), StringComparison.Ordinal), $"the reason is lost: {stated.DragNotAssessed}\n{rows}\n{analyzed}");
            True(!StudioOrchestrator.BuildLedger(stated, null, null).Any(f => f.Name == "drag"), "no drag of the wing in the ledger");
        }
        finally { window.Close(); }
    }

    private static void Session()
    {
        string folder = TestTemp.NewDirectory("studio-history-");
        string path = Path.Combine(folder, "surf.cfdw");
        try
        {
            using (var controller = new WorkbenchController())
            {
                var studio = Seed(controller);
                Run(studio, "/session new Surf");
                True(Run(studio, "/explain your last decision").Contains("No decision"), "No decision fallback");
                Run(studio, Surf);
                Run(studio, "/edit washout -0.4deg");
                Run(studio, "/solve");
                Run(studio, "/session Maui surf");
                True(Run(studio, "/session status").Contains("Maui surf"), "Title");
                Equal("OK", Wait(controller.SaveAsync(path)).Code);
            }
            using var opened = new WorkbenchController();
            True(Wait(opened.OpenAsync(path)) is OpenOutcome.Opened, "Open native project");
            var saved = opened.ActiveSession.ReadStudioSession()!;
            var view = new StudioWorkspaceView();
            view.BindController(opened);
            view.SyncFromController();
            int lines = StudioRecords.Transcript(saved).Count();   // the stored words of the brief are state, not a line
            True(saved.Turns.Count(t => t.Kind == StudioRecords.BriefWordsKind) == 1, "The words of the brief are stored once");
            Equal(lines, view.StreamEntries.Count);
            Equal(lines, view.FindControl<StackPanel>("StreamItemsPanel")!.Children.Count);
            True(view.TerminalHistory.Count > 0 && view.ActiveFoilReq!.Rider.Find("foil_mass")?.Quantity.Value == 8, "Restore");
            True(saved.Decisions?.Count >= 3 && saved.AuditEntries?.Count >= 4, "Preserve decisions and audit");
            var badge = view.FindControl<TextBlock>("StudioSessionBadge")!;
            Accessible(badge);
            True(badge.Text!.Contains("Maui surf"), badge.Text);
            foreach (var prompt in new[] { "/explain your last decision", "explain last decision", "why did the council veto this?" })
                True(Run(view, prompt).Contains("solve"), "Follow-up after reopen");
            True(Run(view, "/audit path").Contains(opened.AuditLog.ResolvedPath), "Audit path");
            True(Run(view, "/audit tail 1").Contains("1 entry"), "Audit tail");
            True(Run(view, "/audit area studio").Contains("studio/"), "Audit area");
            True(Run(view, "/audit outcome applied").Contains("applied"), "Audit outcome");
            True(Run(view, "/history").Contains("wing-brief"), "Project audit");
            opened.ActiveSession.AppendStudioDecision(StudioRecords.CreateDecision("council", "converged", "review", "Compare tips",
                "surf", "Gull", participatingProviders: ["A", "B"], standingVetoes: ["Tip lift"],
                appliedRepairs: ["Washout"], keyMetrics: [new("Drag", 98.0665, "N", "screening"), new("Speed", 15, "kn", "brief")]));
            opened.AnalysisUnits = Units.Imperial;
            string decision = Run(view, "explain your last decision");
            foreach (var token in new[] { "A, B", "surf", "Gull", "Tip lift", "Washout", "22.05 lb", "15 kn", "/grill" })
                True(decision.Contains(token), decision);
            Run(view, "/session new Next");
            var fresh = opened.ActiveSession.ReadStudioSession()!;
            True(fresh.SessionId != saved.SessionId && fresh.Turns.Count == 0 && fresh.Decisions is not { Count: > 0 } &&
                fresh.AuditEntries?.Count == 1 && view.TerminalHistory.Count == 0, "New session isolation");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static void Wave7GrillingOtherAcrossSurfaces()
    {
        using var controller = new WorkbenchController();
        var studio = Seed(controller);
        var window = new Window { Content = studio, Width = 1440, Height = 860 };
        try
        {
            window.Show();
            StudioDesktopTests.WaitIdle(controller, studio);

            // 1. InfeasibleGrillCard per-question "Other…" + global "Other…" criteria override
            Run(studio, Surf);
            Run(studio, "/grill");
            var card = studio.FindControl<InfeasibleGrillCard>("StudioInfeasibleGrillCard")!;
            True(card.IsVisible && card.Plan is { Questions.Count: > 0 }, "InfeasibleGrillCard opened");

            var otherRadio0 = card.FindControl<RadioButton>("GrillOptionOther_0")!;
            var otherInput0 = card.FindControl<TextBox>("GrillOtherInput_0")!;
            var globalCard = card.FindControl<Border>("GrillGlobalOtherCard")!;
            var globalInput = card.FindControl<TextBox>("GrillGlobalOtherInput")!;
            Accessible(otherRadio0);
            Accessible(otherInput0);
            Accessible(globalInput);
            True(globalCard.IsVisible && !otherInput0.IsVisible, "Global Other visible; per-question Other input hidden until selected");

            otherRadio0.IsChecked = true;
            StudioDesktopTests.WaitIdle(controller, studio);
            True(otherInput0.IsVisible, "Selecting GrillOptionOther_0 reveals GrillOtherInput_0");

            // Numeric override in GrillOtherInput_0
            otherInput0.Text = "740";
            StudioDesktopTests.WaitIdle(controller, studio);
            True(Math.Abs(card.CurrentAdjustment!.RevisedRequest.TargetAreaM2!.Value - 0.074) < 1e-4, "Numeric per-question Other updates area");

            // Free-text goal/criterion override in GrillOtherInput_0 + GrillGlobalOtherInput
            otherInput0.Text = "AR 13.5 reflex glider outline";
            globalInput.Text = "keep 680 cm2 area, top speed 24 kn, 84 kg rider";
            StudioDesktopTests.WaitIdle(controller, studio);

            var previewAdj = card.CurrentAdjustment!;
            True(!string.IsNullOrWhiteSpace(previewAdj.CustomGoalsAndCriteriaText) &&
                 previewAdj.CustomGoalsAndCriteriaText.Contains("680 cm2", StringComparison.Ordinal) &&
                 previewAdj.SelectedOutlinePresetId == "reflex-glider-ar14",
                 $"Expected custom criteria + reflex-glider-ar14 preset, got '{previewAdj.CustomGoalsAndCriteriaText}' / '{previewAdj.SelectedOutlinePresetId}'");

            card.CommitChoices();
            WaitStudio(studio.ActiveAdjustment);
            StudioDesktopTests.WaitIdle(controller, studio);

            Equal(84.0, studio.ActiveFoilReq!.Rider.Find("mass")?.Quantity.Value);
            var priorCtx = StudioRecords.ExtractCouncilPriorContext(controller.ActiveSession.ReadStudioSession());
            True(priorCtx is not null &&
                 priorCtx.PriorAppliedRepairs.Any(s => s.Contains("680 cm2", StringComparison.Ordinal)),
                 "AI Council prior context records custom goal/criterion alteration");

            // 2. Studio Stage1GrillCard explicit [Other] option + inline Stage1OtherInputBox
            studio.SetUxState(StudioUxState.Grilling);
            StudioDesktopTests.WaitIdle(controller, studio);
            var stage1Options = studio.FindControl<StackPanel>("Stage1OptionsPanel")!;
            var stage1OtherBtn = stage1Options.Children.OfType<Button>()
                .FirstOrDefault(b => b.Name == "Stage1OtherOptionButton")!;
            True(stage1OtherBtn is not null, "Stage1OptionsPanel includes explicit [Other] button");
            Accessible(stage1OtherBtn!);

            stage1OtherBtn!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            StudioDesktopTests.WaitIdle(controller, studio);
            var stage1OtherRow = studio.FindControl<Grid>("Stage1OtherInputRow")!;
            var stage1OtherBox = studio.FindControl<TextBox>("Stage1OtherInputBox")!;
            var stage1OtherApply = studio.FindControl<Button>("Stage1OtherApplyButton")!;
            Accessible(stage1OtherBox);
            Accessible(stage1OtherApply);
            True(stage1OtherRow.IsVisible, "Clicking Stage1 [Other] reveals Stage1OtherInputRow");

            stage1OtherBox.Text = "78 kg rider, top speed 25 kn";
            stage1OtherApply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            StudioDesktopTests.WaitIdle(controller, studio);
            Equal(78.0, studio.ActiveFoilReq!.Rider.Find("mass")?.Quantity.Value);

            studio.SetUxState(StudioUxState.Candidate);
            StudioDesktopTests.WaitIdle(controller, studio);

            // 3. Studio EditGrillCard explicit [Other] option + inline EditGrillOtherInputBox
            WaitStudio(studio.ExecuteCommandAsync("make the span wider"));
            StudioDesktopTests.WaitIdle(controller, studio);
            var editGrillCard = studio.FindControl<Border>("EditGrillCard")!;
            True(editGrillCard.IsVisible, "Comparative prompt opens EditGrillCard");
            var editOtherBtn = studio.FindControl<StackPanel>("EditGrillOptionsPanel")!.Children.OfType<Button>()
                .FirstOrDefault(b => b.Name == "EditGrillOtherOptionButton");
            True(editOtherBtn is not null, "EditGrillOptionsPanel includes explicit [Other] button");
            Accessible(editOtherBtn!);
            editOtherBtn!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            StudioDesktopTests.WaitIdle(controller, studio);
            True(studio.FindControl<Grid>("EditGrillOtherInputRow")!.IsVisible, "EditGrillOtherInputRow revealed");
            var editOtherBox = studio.FindControl<TextBox>("EditGrillOtherInputBox")!;
            var editOtherApply = studio.FindControl<Button>("EditGrillOtherApplyButton")!;
            Accessible(editOtherBox);
            Accessible(editOtherApply);
            editOtherBox.Text = "cancel";
            editOtherApply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            StudioDesktopTests.WaitIdle(controller, studio);
            True(!editGrillCard.IsVisible, "EditGrillOtherApplyButton submits through secondary command pipeline");

            // 4. Notebook Clarifying Grill & Notebook InfeasibleGrillCard
            var notebook = new NotebookWorkspaceView();
            notebook.Bind(controller);
            window.Content = notebook;
            notebook.ApplyPreviewState(NotebookWorkspaceState.Grill);
            StudioDesktopTests.WaitIdle(controller, studio);

            var nbOptions = notebook.FindControl<StackPanel>("GrillOptionsPanel")!;
            var nbOtherBtn = nbOptions.Children.OfType<Button>().FirstOrDefault(b => b.Name == "GrillOtherOptionButton");
            True(nbOtherBtn is not null, "Notebook GrillOptionsPanel always appends explicit Other button");
            Accessible(nbOtherBtn!);
            var nbCustomBox = notebook.FindControl<TextBox>("GrillCustomAnswerBox")!;
            True((nbCustomBox.Watermark ?? "").StartsWith("Other:", StringComparison.Ordinal), $"Notebook watermark: {nbCustomBox.Watermark}");

            nbOtherBtn!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            StudioDesktopTests.WaitIdle(controller, studio);
            nbCustomBox.Text = "920 mm span, 81 kg rider, top speed 23 kn";
            notebook.FindControl<Button>("GrillCustomApplyButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            StudioDesktopTests.WaitIdle(controller, studio);
            Equal(81.0, notebook.CurrentDocument!.Rider.Find("mass")?.Quantity.Value);

            notebook.OpenInfeasibleGrillWalkthrough();
            StudioDesktopTests.WaitIdle(controller, studio);
            var nbWalkCard = notebook.FindControl<InfeasibleGrillCard>("NotebookInfeasibleGrillCard")!;
            True(nbWalkCard.IsVisible, "Notebook InfeasibleGrillCard visible");
            var nbGlobalOther = nbWalkCard.FindControl<TextBox>("GrillGlobalOtherInput")!;
            nbGlobalOther.Text = "76 kg rider, keep 710 cm2 area";
            nbWalkCard.ApplyRerunButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            StudioDesktopTests.WaitIdle(controller, studio);
            Equal(76.0, notebook.CurrentDocument!.Rider.Find("mass")?.Quantity.Value);
        }
        finally
        {
            window.Close();
        }
    }

    private static void Wave7ResizableFlowSidePane()
    {
        using var controller = new WorkbenchController();
        var studio = Seed(controller);
        var reportedWidths = new List<double>();
        studio.OnStudioSidePaneWidthChanged = w => reportedWidths.Add(w);

        var window = new Window { Content = studio, Width = 1440, Height = 850 };
        try
        {
            window.Show();
            StudioDesktopTests.WaitIdle(controller, studio);

            var pane = studio.FindControl<Border>("FlowSidePane")!;
            var splitter = studio.FindControl<GridSplitter>("FlowSidePaneSplitter")!;
            Accessible(splitter);
            True(pane.IsVisible && splitter.IsVisible && splitter.Focusable, "Side pane and splitter visible and focusable");
            Equal(DisplayPreferences.DefaultStudioSidePaneWidth, studio.StudioSidePaneWidth);
            Equal(300.0, pane.Width);

            // Programmatic resize + callback reporting
            studio.SetStudioSidePaneWidth(420.0);
            studio.UpdateLayout();
            StudioDesktopTests.WaitIdle(controller, studio);
            Equal(420.0, studio.StudioSidePaneWidth);
            Equal(420.0, pane.Width);
            True(reportedWidths.Count == 1 && Math.Abs(reportedWidths[^1] - 420.0) < 1e-6, "Reported 420 px width");

            // Keyboard Left (+24 px) and Right (-24 px) arrow nudging on FlowSidePaneSplitter
            splitter.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Left });
            studio.UpdateLayout();
            Equal(444.0, studio.StudioSidePaneWidth);
            Equal(444.0, pane.Width);

            splitter.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Right });
            studio.UpdateLayout();
            Equal(420.0, studio.StudioSidePaneWidth);
            Equal(420.0, pane.Width);

            // Dynamic clamp keeps FlowViewport >= 260 px when window narrows while side pane stays visible (>= 664 px viewer)
            studio.SetStudioSidePaneWidth(760.0);
            window.Width = 1140; // ~706 px viewer at 0.38 prompt ratio -> max side pane ~436 px so viewport keeps >= 260 px
            window.UpdateLayout();
            studio.UpdateLayout();
            StudioDesktopTests.WaitIdle(controller, studio);
            True(!studio.IsSidePaneCollapsed, "Viewer >= 664 px keeps side pane open");
            True(studio.Viewport.Bounds.Width >= 259.5, $"FlowViewport must retain >= 260 px width, got {studio.Viewport.Bounds.Width:0.0}");

            // Restore wide window and double-tap FlowSidePaneSplitter to reset to 300 px
            window.Width = 1440;
            window.UpdateLayout();
            studio.UpdateLayout();
            splitter.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
            studio.UpdateLayout();
            Equal(300.0, studio.StudioSidePaneWidth);
            Equal(300.0, pane.Width);

            // Narrow-viewer auto-collapse hides both FlowSidePane and FlowSidePaneSplitter
            studio.OnViewerWidthChanged(600.0);
            True(studio.IsSidePaneCollapsed && !splitter.IsVisible, "Narrow collapse hides FlowSidePaneSplitter");
            studio.OnViewerWidthChanged(900.0);
            True(!studio.IsSidePaneCollapsed && splitter.IsVisible, "Wide reopen restores FlowSidePaneSplitter");
        }
        finally
        {
            window.Close();
        }
    }

    private static void Wave7FlowPresetChipsAndLocalPreview()
    {
        using var controller = new WorkbenchController();
        var studio = Seed(controller);
        var window = new Window { Content = studio, Width = 1440, Height = 850 };
        try
        {
            window.Show();
            StudioDesktopTests.WaitIdle(controller, studio);

            // Automatic < 80 ms local synthesized 3D FlowArtifactBundle preview on open foil (without touching LatestFlowBundle)
            string hash1 = controller.Inspection!.Authored.Binding.SurfaceHash!;
            var preview1 = studio.Viewport.Bundle;
            True(studio.LatestFlowBundle is null, "LatestFlowBundle remains reserved for solved OpenFOAM bundles");
            True(preview1 is { IsLocalSynthesis: true } &&
                 preview1.Provenance.SurfaceHash == hash1 &&
                 preview1.SurfaceSamples.Count > 0 &&
                 preview1.Streamlines.Count > 0 &&
                 preview1.VortexRibbons.Count > 0 &&
                 preview1.VelocityVectors is { Count: > 0 } &&
                 preview1.SpanForceVectors is { Count: > 0 },
                 "Automatic local 3D flow synthesis populated for open candidate foil");

            // Geometry mutation automatically updates local 3D preview bundle to new SurfaceHash
            Run(studio, "/edit washout -0.6deg");
            StudioDesktopTests.WaitIdle(controller, studio);
            string hash2 = controller.Inspection!.Authored.Binding.SurfaceHash!;
            True(hash2 != hash1 && studio.Viewport.Bundle is { IsLocalSynthesis: true } preview2 && preview2.Provenance.SurfaceHash == hash2,
                "Geometry edit refreshes local synthesized 3D flow preview");

            // Exercise all 5 1-click flow preset chips
            (string Name, FlowVisualizationPreset Preset, StudioFlowFieldMode ExpectedMode, bool Streamlines, bool Vortices, bool Slice)[] chips =
            [
                ("FlowPresetVelocityForcesChip", FlowVisualizationPreset.VelocityVectorsAndForces, StudioFlowFieldMode.SurfaceCp, false, false, false),
                ("FlowPresetPressureSepChip", FlowVisualizationPreset.SurfacePressureAndSeparation, StudioFlowFieldMode.SurfaceCp, false, false, false),
                ("FlowPresetStreamlinesSliceChip", FlowVisualizationPreset.StreamlinesAndSpanwiseSlices, StudioFlowFieldMode.SurfaceCp, true, false, true),
                ("FlowPresetTipVorticesChip", FlowVisualizationPreset.WingtipVortices, StudioFlowFieldMode.SurfaceCp, false, true, false),
                ("FlowPresetCavitationChip", FlowVisualizationPreset.Cavitation, StudioFlowFieldMode.CavitationVCrit, false, false, false)
            ];

            foreach (var (name, preset, mode, streamlines, vortices, slice) in chips)
            {
                var chip = studio.FindControl<ToggleButton>(name)!;
                Accessible(chip);
                chip.IsChecked = true;
                chip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                StudioDesktopTests.WaitIdle(controller, studio);

                Equal(preset, studio.ActiveFlowVisualizationPreset);
                Equal(true, chip.IsChecked);
                Equal(mode, studio.Viewport.FieldMode);
                Equal(streamlines, studio.Viewport.ShowStreamlines);
                Equal(vortices, studio.Viewport.ShowTipVortex);
                Equal(slice, studio.Viewport.ShowSlicePlane);
            }

            // Clicking an individual layer toggle returns ActiveFlowVisualizationPreset to Custom
            var cpToggle = studio.FindControl<ToggleButton>("LayerSurfaceCpToggle")!;
            cpToggle.IsChecked = true;
            cpToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            StudioDesktopTests.WaitIdle(controller, studio);
            Equal(FlowVisualizationPreset.Custom, studio.ActiveFlowVisualizationPreset);

            // Loading a non-local OpenFOAM bundle is never overwritten by RefreshAllSurfaces
            var cfdBundle = StudioDesktopTests.BuildSampleFlowBundle(hash2);
            studio.LoadFlowBundle(cfdBundle);
            StudioDesktopTests.WaitIdle(controller, studio);
            True(ReferenceEquals(cfdBundle, studio.Viewport.Bundle) && !studio.Viewport.Bundle!.IsLocalSynthesis,
                "Non-local OpenFOAM bundle is never overwritten by local preview");
        }
        finally
        {
            window.Close();
        }
    }
}

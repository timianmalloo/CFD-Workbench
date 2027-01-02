using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Desktop.Studio;
using static CfdWorkbench.Desktop.Tests.ExportTests;

namespace CfdWorkbench.Desktop.Tests;

public static class StudioWave5SeamlessUxTests
{
    private const string Maui = "design a hydrofoil for wing foiling for a 90kg rider in Maui, ocean temperature 22 degree Celsius. Foiling velocity range 8kts to 25kts, primarily for wave riding rather than downwind. Surface area around 700 cm2, aspect ratio above 8.5 but no more than 11. Total foil weight less than 8kg. Fast turning, breach recovery, good pump and glide.";

    public static void Run()
    {
        DesktopChecks.Check("Wave5Studio_MauiTrimHistoryArchScorecardAndTooltips", Workflow);
        DesktopChecks.Check("Wave5Studio_SectionAtSlice", Handoff);
        DesktopChecks.Check("Wave5Studio_CouncilGapsAndRecovery", Recovery);
    }

    private static StudioCommandOutcome RunCommand(StudioWorkspaceView studio, string text)
    {
        var result = Wait(studio.ExecuteCommandAsync(text));
        True(result.Succeeded, result.ReceiptLine);
        return result;
    }

    private static void CheckTips(Control root)
    {
        var missing = root.GetLogicalDescendants().OfType<Control>()
            .Where(c => c is Button or TextBox or Slider or ComboBox or TabItem)
            .Where(c => string.IsNullOrWhiteSpace(ToolTip.GetTip(c)?.ToString()))
            .Select(c => c.Name ?? c.GetType().Name).ToArray();
        True(missing.Length == 0, "Missing tips on " + string.Join(", ", missing));
    }

    private static void Workflow()
    {
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView();
        studio.BindController(controller);
        var window = new Window { Content = studio, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            RunCommand(studio, "/seed wingfoil-surf --acknowledge-flagged");
            var command = RunCommand(studio, "/wing brief " + Maui);
            var brief = studio.ActiveWingBrief!;
            True(Math.Abs(brief.LoadN - 98 * CfdWorkbench.Analysis.Labels.StandardGravity) < 1 && Math.Abs(brief.TargetAreaM2 - 0.07) < 1e-6, command.ReceiptLine);
            var speeds = brief.OperatingTargets;
            // Rulings 417 D2 and 420 D5: the stated 8 and 25 kn stay, and the receipt says what cannot be computed there. Before, they were cut to 11.5 and 18 kn.
            True(speeds.Select(s => s.SpeedKn).SequenceEqual([8.0, 16.5, 25.0]) && command.ReceiptLine.Contains("added by Workbench") &&
                command.ReceiptLine.Contains("the root passes Reynolds 1,000,000") && command.ReceiptLine.Contains("lift coefficient above 0.82") &&
                command.ReceiptLine.Contains("Steady 1g"), command.ReceiptLine);
            Console.WriteLine($"INFO Maui screening {string.Join(", ", speeds.Select(t => t.SpeedKn))} kn, AR {brief.AspectRatio:0.00}");
            var active = studio.ActiveFoilReq!;
            Equal(22.0, active.Water.Temp!.Value);
            Equal(8.0, active.FindObjective("takeoff_speed")!.Quantity!.Value);
            Equal(25.0, active.FindObjective("top_speed")!.Quantity!.Value);
            Equal(FoilReq2Serializer.ComputeContentHash(active), controller.ActiveSession.ReadStudioSession()!.FoilReqs[^1].ContentHash);
            RunCommand(studio, "/edit dihedral moustache");
            Equal(2, controller.CurrentRevisionOrdinal);
            RunCommand(studio, "/edit washout -0.4deg");
            var answer = RunCommand(studio, "/explain section --offline");
            True(answer.ReceiptLine.Contains("22 °C") && answer.ReceiptLine.Contains("90 kg") && answer.ReceiptLine.Contains("25 kn"), answer.ReceiptLine);
            studio.SetRightSurface(StudioRightSurface.Table);
            True(studio.FindControl<TextBlock>("TableBriefGoals")!.Text!.Contains("700 cm2"), "Table lost brief targets");
            studio.SetRightSurface(StudioRightSurface.Verdict);
            StudioDesktopTests.WaitIdle(controller, studio);   // the rows are worked out beside the window
            var panel = studio.FindControl<StackPanel>("RevisionScorecardPanel")!;
            var pickers = panel.GetLogicalDescendants().OfType<ComboBox>().ToArray();
            True(pickers.Select(b => b.SelectedItem).SequenceEqual(new[] { "r1", "r2", "r3" }), "Expected three accepted revisions");
            string text = string.Join(" ", panel.GetLogicalDescendants().OfType<TextBlock>().Select(b => b.Text));
            True(text.Contains("700") && text.Contains("8.5") && text.Contains("25.0") && text.Contains("Gap"), text);
            var topics = studio.GetLogicalDescendants().OfType<ExplainFlyoutButton>().ToArray();
            foreach (string id in new[] { "section.cp-envelope", "workflow.proof-gates", "cfd.wall-shear-reversal",
                "cfd.q-criterion-vortex", "struct.cantilever-deflection", "scorecard.goal-status" })
                True(topics.Any(t => t.TopicId == id), id);
            var explain = topics.First(t => t.TopicId == "scorecard.goal-status");
            explain.OnAskAiDeeper!(explain.Topic);
            True(studio.CommandInput.Text!.StartsWith("/explain "), "Explain command");
            True(studio.GetLogicalDescendants().OfType<AiNextActionsBar>().Count() >= 3, "Edit and explain follow-ups");
            CheckTips(studio);
            RunCommand(studio, "/wing brief 60 kg rider, area 700 cm2, speeds 10, 14, 18 kn");
            True(studio.ActiveWingBrief!.OperatingTargets.Select(t => t.SpeedKn).SequenceEqual(new double[] { 10, 14, 18 }),
                "Preserve trimmable discrete points");
        }
        finally { window.Close(); }
    }

    private static void Handoff()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Wait(controller.OpenExampleAsync());
            host.SwitchToStudio();
            host.StudioView.FindControl<Button>("RunPolarSweepButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PropertiesViewTests.WaitIdle(controller, window);
            Equal(WorkbenchArea.Experiment, controller.ActiveArea);
            host.SwitchToStudio();
            host.StudioView.FindControl<Button>("FineTuneCadButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PropertiesViewTests.WaitIdle(controller, window);
            Equal(WorkbenchArea.Cad, controller.ActiveArea);
            host.SwitchToStudio();
            host.StudioView.SetSliceEta(0.96);
            var button = host.StudioView.FindControl<Button>("EditSectionAtEtaButton")!;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PropertiesViewTests.WaitIdle(controller, window);
            True(!host.IsStudioActive && controller.ActiveArea == WorkbenchArea.Cad && controller.Section != null, "Section handoff");
            Equal(controller.Inspection!.Authored.Assignments.Count - 1, controller.Section!.Draft.Assignment);
        }
        finally { window.Close(); }
    }

    private static void Recovery()
    {
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView();
        studio.BindController(controller);
        var window = new Window { Content = studio, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            RunCommand(studio, "/wing brief " + Maui);
            RunCommand(studio, "/wing strategize --candidates 2 --stations 3 --seed 42 --structured-only");
            RunCommand(studio, "/wing goal-seek --budget 1 --seed 42");
            // Ruling 426 D1: no recipe wing of 700 cm2 carries 98 kg at the stated 8 kn. Each is offered and says so. Before, the speeds were cut in silence.
            True(studio.ActiveWingGoalSeek is { } wide && wide.Candidates.All(item => item.SpeedNotes!.Any(n => n is { State: WingSpeedState.NotMet, SpeedKn: 8 })) && studio.StreamText.Contains("Your 8 kn is not met", StringComparison.Ordinal),
                "The stated speed that is not met: " + studio.StreamText);
            // The person narrows the speeds. The words stay.
            RunCommand(studio, "/wing brief --speeds-kn 11.5,15,18");
            RunCommand(studio, "/wing strategize --candidates 2 --stations 3 --seed 42 --structured-only");
            var strategy = studio.ActiveWingStrategy!;
            RunCommand(studio, "/wing goal-seek --budget 1 --seed 42");
            var screened = studio.ActiveWingGoalSeek!;
            Console.WriteLine($"INFO Maui local {screened.FeasibleCount}/{screened.Candidates.Count} passed. " +
                string.Join(" ", screened.Candidates.Where(item => !item.Feasible).Select(StudioWorkspaceView.WingGuardReason)));
            True(screened.FeasibleCount > 0, "Maui cruise window left no feasible local pick");
            True(screened.Candidates.Where(item => !item.Feasible).All(item =>
                !StudioWorkspaceView.WingGuardReason(item).Contains("ANA-")), "Solver code leaked into the refusal");
            True(screened.Candidates.Count == 2 && screened.Candidates.All(item => item.FoilDslBase64Chunks.Count > 0), "Local geometry unavailable");
            True(studio.GetLogicalDescendants().OfType<WingCandidatePane>().Single().NextActions.ActionButtons.Count >= 2, "Local follow-ups");
            var c = strategy.Candidates[0];
            var row = new CouncilCandidateLedgerRow("a", ["seat"], c.FoilDslBase64Chunks, c.SourceBlake3, c.SurfaceHash, Slug: c.CandidateSlug);
            foreach (bool feasible in new[] { true, false })
            {
                var report = new WingCouncilReport("run", "consent", "packet", strategy.BriefBlake3, 42, new Dictionary<string, string>(), [], [row],
                    [new("one", "receipts", "open", JsonSerializer.SerializeToElement(new
                    {
                        candidate = "g1:a", feasible, refusalReason = feasible ? "" : "Lift exceeds the steady limit",
                        rows = new[] { new { dimension = "lift", metric = "lift", value = 1.45, unit = "CL", threshold = 0.82, comparator = ">", crossed = !feasible } }
                    })),
                    new("two", "disposition", "converge", JsonSerializer.SerializeToElement(new
                    {
                        candidate = "g1:a", disposition = feasible ? "pick" : "ruled-out", reason = feasible ? "FR-150 guarded Pareto order" : "standing HardVeto"
                    })),
                    new("three", "terminal", "converge", JsonSerializer.SerializeToElement(new
                    {
                        outcome = feasible ? "Converged" : "NoFeasibleCandidate", pick = feasible ? "g1:a" : null
                    }))]);
                var projection = CouncilReportProjection.Build(report);
                var card = new CouncilConvergenceCard(report, projection, _ => { }, () => { });
                True(card.NextActions.ActionButtons.Count >= 2, "Council actions");
                CheckTips(card);
                if (feasible) True(projection.Pick != null, "Pick missing");
                else
                {
                    string reason = projection.RuledOut.Single().BlockingReason!;
                    True(reason.Contains("1.45") && reason.Contains("0.82") && reason.Contains("Lift exceeds"), reason);
                }
            }

            var rejected = new WingGoalSeekCandidateResult(null, false, null, "Lift exceeds the steady limit", c.CandidateSlug,
                c.CandidateId, c.ArchetypeTitle, c.Stations, c.PlanformOutline, c.ArchFamily, 0, 0, 0, 0, null, null, [],
                new(0, 0, 0, 0, 0, null, "not applied"), new(false, .7, 5, 0, 0, 0, ["Lift"], []),
                c.RuleCitations, c.SourceBlake3, c.SurfaceHash, c.FoilDslBase64Chunks);
            studio.ReplaceWingGoalSeekForTesting(new(WingReportModels.CurrentSchemaVersion, WingReportModels.GoalSeekArtifactKind,
                WingReportModels.Unverified3dRansStatus, strategy.BriefBlake3, strategy.StrategyBlake3, strategy.Brief, 42,
                1, 120, "completed", 1, 0, strategy.RulebookVersion, [rejected], 0));
            var pane = studio.GetLogicalDescendants().OfType<WingCandidatePane>().Single();
            CheckTips(pane);
            var tips = pane.GetLogicalDescendants().OfType<Control>().Select(e => ToolTip.GetTip(e)?.ToString() ?? "").ToArray();
            True(c.RuleCitations.All(r => !tips.Any(t => t.Contains(r.RuleId))), "Rule key leaked");
            True(pane.NextActions.Diagnosis!.Contains("review constraint gap") && !pane.Promote.IsEnabled, "Recovery disclosure");
            pane.NextActions.ActionButtons[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PropertiesViewTests.WaitIdle(controller, window);
            True(studio.CommandInput.Text!.Contains("784") && StudioSlashCommandParser.Parse(studio.CommandInput.Text).IsValid, studio.CommandInput.Text!);
            pane.NextActions.ActionButtons[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PropertiesViewTests.WaitIdle(controller, window);
            True(controller.Inspection is null && studio.StreamEntries[^1].Summary.Contains("Your wing is unchanged"),
                "FR-205: a candidate that failed its checks is shown, not opened");
        }
        finally { window.Close(); }
    }
}

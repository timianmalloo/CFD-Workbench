using System.Diagnostics;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Notebook;
using CfdWorkbench.Desktop.Studio;
using static CfdWorkbench.Desktop.Tests.ExportTests;

namespace CfdWorkbench.Desktop.Tests;

public static class StudioWingReviewTests
{
    public static void Run()
    {
        DesktopChecks.Check("StudioWing_InfeasibleCertifiedBytes_NoOpen", () => Guard(false));
        DesktopChecks.Check("StudioWing_InfeasibleCertifiedBytes_NoReplacement", () => Guard(true));
        DesktopChecks.Check("StudioWing_SessionChange_RefusesOldReport", Stale);
        DesktopChecks.Check("StudioWing_MixedResults_SelectableTable", Table);
        DesktopChecks.Check("StudioWing_DominatedPreview_RevisionScopedUndo", Revision);
        DesktopChecks.Check("StudioWing_LoadClosestCandidate_ShowsIt_AddsNoRevision", ClosestAddsNoRevision);
        DesktopChecks.Check("StudioWing_LocalScreening_StopRetainsTrialsAndPreviousReport", Stop);
        DesktopChecks.Check("StudioWing_Water_HumanPrompt_ReceiptNames22C", WaterReceipt);
        DesktopChecks.Check("StudioWing_Water_HumanPrompt_ShownReceiptNames22C", WaterReceiptShown);
        DesktopChecks.Check("StudioWing_Water_HumanPrompt_HoldsTheTableValuesAt22C", WaterValues);
        DesktopChecks.Check("StudioWing_Water_DragCoverage_FollowsTheWater", WaterTopSpeed);
        DesktopChecks.Check("StudioWing_Water_FirstLift_FollowsTheDensity", WaterFirstSpeed);
        DesktopChecks.Check("StudioWing_Water_Fresh_IsComputedAtSalinityZero", WaterFresh);
        DesktopChecks.Check("StudioWing_Water_OneValueStated_TheOtherIsMarkedDefault", WaterOneStated);
        DesktopChecks.Check("StudioWing_Water_NothingStated_KeepsTheBriefHash", WaterHash);
        DesktopChecks.Check("StudioWing_Water_OutsideTheTable_IsRefusedWithTheCompilersCode", WaterRefused);
        DesktopChecks.Check("StudioWing_Water_StaysForABriefByFlags", WaterByFlags);
        DesktopChecks.Check("StudioWing_Water_DecimalComma", () => WaterSpelling("22,5 °C", 22.5));
        DesktopChecks.Check("StudioWing_Water_PreciseReceipt", () => WaterSpelling("0,000001 °C", 0.000001));
        DesktopChecks.Check("StudioWing_Water_BareC", () => WaterSpelling("22C", 22));
        DesktopChecks.Check("StudioWing_Water_SpacedC", () => WaterSpelling("22 C", 22));
        DesktopChecks.Check("StudioWing_Water_Minimum", () => WaterSpelling("+0C", 0));
        DesktopChecks.Check("StudioWing_Water_Maximum", () => WaterSpelling("+50 C", 50));
        DesktopChecks.Check("StudioWing_Water_RetainedNegative", () => WaterRetained("-5 °C", "/wing brief"));
        DesktopChecks.Check("StudioWing_Water_RetainedHot", () => WaterRetained("60 °C", "/wing brief"));
        DesktopChecks.Check("StudioWing_Water_RetainedFlags", () => WaterRetained("−2,5C", "/wing brief --mass-kg 80" + Root115));
        DesktopChecks.Check("StudioWing_Water_RetainedEnDash", () => WaterRetained("–5 °C", "/wing brief"));
        DesktopChecks.Check("StudioWing_Water_RetainedMinusWord", () => WaterRetained("minus 5 °C", "/wing brief"));
        DesktopChecks.Check("StudioWing_Water_MalformedDecimal", WaterMalformedDecimal);
        DesktopChecks.Check("StudioWing_Water_SignsRangesAndDashes", WaterSignsRangesAndDashes);
        DesktopChecks.Check("StudioWing_Water_RefusalPreservesDocument", WaterPreserved);
        DesktopChecks.Check("StudioWing_Water_UnknownForms_AreAskedByName", WaterUnknownForms);
        DesktopChecks.Check("StudioWing_Water_OrdinaryBriefs_AreRead", WaterBriefsRead);
        DesktopChecks.Check("StudioWing_Water_OrdinaryBriefs_AreAsked", WaterBriefsRefused);
        DesktopChecks.Check("StudioWing_Water_NotebookAnswer_IsRefusedBeforeAdoption", () => WaterNotebook(addendum: false));
        DesktopChecks.Check("StudioWing_Water_NotebookAddendum_IsRefusedBeforeAdoption", () => WaterNotebook(addendum: true));
        DesktopChecks.Check("StudioWing_Water_RefusedPrompt_KeepsTheAcceptedBrief", WaterAcceptedPromptKept);
        DesktopChecks.Check("StudioWing_Water_RefusedText_IsNotReplacedByTheDefault", WaterRefusedTextStands);
        DesktopChecks.Check("StudioWing_Water_Stage1Answer_IsRefusedBeforeAdoption", () => WaterAnswer("question"));
        DesktopChecks.Check("StudioWing_Water_Stage1Answer_NoQuestionLeft_IsRefusedBeforeAdoption", () => WaterAnswer("no question"));
        DesktopChecks.Check("StudioWing_Water_EditGrillAnswer_IsRefusedBeforeAdoption", () => WaterAnswer("make the span wider"));
        DesktopChecks.Check("StudioWing_Water_TradeoffAddendum_IsRefusedBeforeAdoption", WaterAddendum);
        DesktopChecks.Check("StudioWing_Water_RestoredTemperature", WaterRestored);
    }

    private sealed class Fixture : IDisposable
    {
        public readonly WorkbenchController Controller = new()
        {
            CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing)
        };
        public readonly StudioWorkspaceView Studio = new();
        public WingCandidatePane Pane => Studio.GetLogicalDescendants().OfType<WingCandidatePane>().Single();
        public IntPtr Handle => window.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("Missing Studio HWND.");
        private readonly Window window;

        public Fixture(bool seed = true, bool show = false)
        {
            Studio.BindController(Controller);
            window = new Window { Content = Studio, Width = 1024, Height = 700 };
            if (show) window.Show();
            if (seed) Execute("/seed wingfoil-race");
        }

        public void WaitIdle() => StudioDesktopTests.WaitIdle(Controller, Studio);

        public StudioCommandOutcome Execute(string command)
        {
            var result = Wait(Studio.ExecuteCommandAsync(command));
            Require(result.Succeeded, result.ReceiptLine);
            return result;
        }

        // The guard fixture uses real, integrity-checked strategy bytes. Supply the screening
        // verdict independently so both gate outcomes exercise precisely the same geometry.
        public WingGoalSeekReport Report()
        {
            Execute("/wing brief --discipline downwind --load-n 1050 --speeds-kn 9.5,14,19.5 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060");
            Execute("/wing strategize --candidates 2 --stations 3 --seed 42");
            var strategy = Studio.ActiveWingStrategy!;
            var c = strategy.Candidates[0];
            var candidate = new WingGoalSeekCandidateResult(1, true, null, null, c.CandidateSlug, c.CandidateId,
                c.ArchetypeTitle, c.Stations, c.PlanformOutline, c.ArchFamily, 12, 13, 11, 12, 21, null, [],
                new(0, 0, 0, 0, 0, null, "not applied"), new(true, .85, 5, 0, 0, 0, [], []),
                c.RuleCitations, c.SourceBlake3, c.SurfaceHash, c.FoilDslBase64Chunks);
            return new(WingReportModels.CurrentSchemaVersion, WingReportModels.GoalSeekArtifactKind,
                WingReportModels.Unverified3dRansStatus, strategy.BriefBlake3, strategy.StrategyBlake3,
                strategy.Brief, 42, 1, 120, "completed", 1, 1, strategy.RulebookVersion, [candidate], 0);
        }

        public void Dispose()
        {
            foreach (var pane in Studio.GetLogicalDescendants().OfType<WingCandidatePane>()) pane.CancelPreview();
            window.Close();
            Controller.Dispose();
        }
    }

    private static void Guard(bool seed)
    {
        using var f = new Fixture(seed);
        var report = f.Report();
        var rejected = report.Candidates.First(c => c.Feasible) with
        {
            Feasible = false, RefusalCode = "WING-GUARD", RefusalReason = null,
            GuardVerdict = report.Candidates[0].GuardVerdict with { Passed = false, Failures = ["SEC-08: Suction exceeds limit."] }
        };
        _ = WingReportModels.VerifyAndDecodeFoilDsl(rejected.FoilDslBase64Chunks, rejected.SourceBlake3, rejected.SurfaceHash);
        f.Studio.ReplaceWingGoalSeekForTesting(report with { Candidates = [rejected], FeasibleCount = 0 });
        var session = f.Controller.ActiveSession;
        var accepted = session.CurrentAcceptedId;
        bool undo = f.Controller.CanUndo;

        var result = Wait(f.Studio.ExecuteCommandAsync($"/wing promote {rejected.CandidateSlug}"));

        Require(!result.Succeeded && !result.MutatedGeometry && result.RefusalCode == "WING-INFEASIBLE"
            && result.ReceiptLine.Contains("Suction exceeds limit.") && result.RepairCommand != null,
            $"Expected a guard refusal and repair, got {result}");
        Require(ReferenceEquals(session, f.Controller.ActiveSession) && accepted == session.CurrentAcceptedId
            && seed == (f.Controller.Inspection != null) && undo == f.Controller.CanUndo, "Refusal changed the document or history.");
        Require(!f.Pane.Promote.IsEnabled && Text(f.Pane).Contains("No feasible wings") &&
            Text(f.Pane).Contains("Suction exceeds limit."), "The failed row needs its reason and empty state.");
        var c = report.Candidates[0];
        byte[] malformed = "foil invalid"u8.ToArray();
        foreach (var (damaged, code) in new[]
        {
            (c with { FoilDslBase64Chunks = ["%%%"] }, "WING-ARTIFACT-INVALID"),
            (c with { SourceBlake3 = new string('0', 64) }, "WING-ARTIFACT-TAMPERED"),
            (c with { SurfaceHash = new string('0', 64) }, "WING-ARTIFACT-TAMPERED"),
            (c with { FoilDslBase64Chunks = WingReportModels.ChunkBytes(malformed),
                SourceBlake3 = Identity.Blake3(malformed) }, "WING-ARTIFACT-INVALID")
        })
        {
            f.Studio.ReplaceWingGoalSeekForTesting(report with { Candidates = [damaged] });
            Wait(f.Pane.PreviewReady);
            var invalid = Wait(f.Studio.ExecuteCommandAsync("/wing promote " + damaged.CandidateSlug));
            Require(!f.Pane.Promote.IsEnabled && invalid.RefusalCode == code && accepted == session.CurrentAcceptedId &&
                ReferenceEquals(session, f.Controller.ActiveSession), $"Damaged feasible candidate passed {code}.");
        }
    }

    private static void Stale()
    {
        using var f = new Fixture(false);
        var report = f.Report();
        f.Studio.ReplaceWingGoalSeekForTesting(report);
        foreach (var changed in new[] { report with { Seed = 43 }, report with { BriefBlake3 = "different" } })
        {
            f.Studio.ReplaceWingGoalSeekForTesting(changed);
            var stale = Wait(f.Studio.ExecuteCommandAsync("/wing promote " + report.Candidates[0].CandidateSlug));
            Require(stale.RefusalCode == "WING-STALE" && !f.Pane.Promote.IsEnabled && f.Controller.Inspection == null,
                "A report with a different seed or brief inherited the current preview.");
        }
        f.Studio.ReplaceWingGoalSeekForTesting(report);
        f.Execute("/seed wingfoil-race");
        var before = f.Controller.ActiveSession.CurrentAcceptedId;
        var outcome = Wait(f.Studio.ExecuteCommandAsync("/wing promote " + report.Candidates[0].CandidateSlug));
        Require(!outcome.Succeeded && outcome.RefusalCode == "WING-STALE" && outcome.RepairCommand == "/wing goal-seek"
            && f.Controller.ActiveSession.CurrentAcceptedId == before, $"Stale promotion: {outcome}");
    }

    private static void Table()
    {
        using var f = new Fixture(seed: false, show: true);
        var report = f.Report();
        var a = report.Candidates[0];
        var other = f.Studio.ActiveWingStrategy!.Candidates[1];
        var b = a with
        {
            CandidateId = "b", CandidateSlug = "second", ParetoRank = 2, WeightedDragN = 10,
            FoilDslBase64Chunks = other.FoilDslBase64Chunks, SurfaceHash = other.SurfaceHash, SourceBlake3 = other.SourceBlake3,
            ArchetypeTitle = new string('W', 95),
            Proxies = a.Proxies with { FuselageTrimProvenance = "Inferred (K3D-SEC-08, 640 mm fuselage)" },
            GuardVerdict = a.GuardVerdict with { MinAnalysisConfidence = .849, Warnings = ["WING-TIP: Check tip depth (COMMIT-02)."] }
        };
        var d = a with { CandidateId = "d", CandidateSlug = "dominated", ParetoRank = null, WeightedDragN = 16 };
        var rejected = a with { CandidateId = "x", CandidateSlug = "rejected", Feasible = false, WeightedDragN = 0,
            RefusalReason = "WING-GUARD-TIP-LIFT: Tip lift failed. (K3D-TWIST-02)" };
        b = b with { SpeedCavitation = [new(20, 2.1, "eta 0.25", 1.9, 0.5, 1.4, null), new(15, 4.2, "eta 0.5", 3.4, 2.19, 1.21, null)] };
        f.Studio.ReplaceWingGoalSeekForTesting(report with { Candidates = [a, b, d, rejected], FeasibleCount = 3 });
        var pane = f.Pane;
        var list = Named<ListBox>(pane, "WingCandidates");
        Click(pane.GetLogicalDescendants().OfType<Button>().Single(x => Equals(x.Content, "Sort by drag")));
        f.WaitIdle();
        Require(pane.Selected == a && list.SelectedIndex == 1, "Sorting lost the selected ID.");
        Wait(pane.PreviewReady);
        string? firstTable = Named<SelectableTextBlock>(pane, "WingStationTable").Text;
        KeyPress(list, Key.Up);
        KeyPress(list, Key.Enter);
        Wait(pane.PreviewReady);
        f.WaitIdle();
        f.Studio.UpdateLayout();
        foreach (string s in f.Studio.CollectRenderedCopy())
            Require(StudioNarrativeBuilder.IsCopyClean(s, out string? bad), $"Dirty copy '{bad}': {s}");
        string copy = Text(pane);
        Require(pane.Selected == b && pane.Promote.IsEnabled && copy.Contains("Preview · second") &&
            copy.Contains("Trim · Inferred (640 mm fuselage)\nCheck tip depth.") &&
            copy.Contains(other.SurfaceHash[..8]) && Named<SelectableTextBlock>(pane, "WingStationTable").Text != firstTable &&
            copy.Contains("scalar σ") && copy.Contains(a.RuleCitations[0].Title), copy);
        var first = (ListBoxItem)list.Items[0]!;
        string name = AutomationProperties.GetName(first)!;
        Require(name.Contains("Ncrit 2 13.00 N") && name.Contains("Ncrit 4 11.00 N") && name.Contains("smallest pressure margin 1.21") &&
            name.Contains("0.849") && name.Contains(b.ArchetypeTitle) && Text(first).Contains("Low confidence") &&
            !Text((ListBoxItem)list.Items[1]!).Contains("Low confidence"), name);
        Require(f.Studio.StreamScrollViewer.Extent.Width <= f.Studio.StreamScrollViewer.Viewport.Width + 1 &&
            pane.Bounds.Width > 0, $"Outer overflow at 1024 × 700. Pane {pane.Bounds}.");
        var (nodes, pid) = UiaCurrentStateTests.ReadOutOfProcess(f.Handle);
        Require(pid != Environment.ProcessId && nodes.Any(n => n.AutomationId == "WingCandidate_b" && n.Name.Contains("Ncrit 4 11.00 N"))
            && nodes.Any(n => n.AutomationId == "WingPromote" && n.Name == "Promote second"),
            "Windows UIA did not expose the candidate and scoped action. " +
            string.Join(", ", nodes.Where(n => n.AutomationId.StartsWith("Wing")).Select(n => n.AutomationId + " " + n.Name)));

        var eta = Named<TextBox>(pane, "WingEta");
        var slider = Named<Slider>(pane, "WingStation");
        var plots = Named<Grid>(pane, "WingPlots");
        var charts = plots.Children.Cast<StackPanel>().Select(group => group.Children.Last()).ToArray();
        var initial = charts.Select(Render).ToArray();
        eta.Text = "0.55";
        KeyPress(eta, Key.Enter);
        f.WaitIdle();
        Require(slider.Value == .55 && Text(pane).Contains("Nearest sample · η 0.55") &&
            charts.Length == 4 && charts.Select((chart, i) => !initial[i].SequenceEqual(Render(chart))).All(moved => moved),
            "Typed η did not move all four plot cursors.");
        slider.Value = 1;
        Require(eta.Text == "1" && Named<SelectableTextBlock>(pane, "WingStationTable").Text!.Contains("› 1.000"),
            "Slider, table and input disagree.");
        Click(pane.GetLogicalDescendants().OfType<Button>().Single(x => Equals(x.Content, "Table only")));
        f.WaitIdle();
        Require(!plots.IsVisible && Named<SelectableTextBlock>(pane, "WingStationTable").IsVisible, "Table-only view hid the data.");
        KeyPress(list, Key.Down);
        KeyPress(list, Key.Down);
        KeyPress(list, Key.Down);
        Require(pane.Selected == rejected && !pane.Promote.IsEnabled && Text(pane).Contains("Tip lift failed.")
            && !Text(pane).Contains("Nearest sample") && f.Controller.Inspection == null, "A stale row or preview survived.");
    }

    /// <summary>FR-205: looking at a candidate that failed its checks changes no wing, with or without one open.</summary>
    private static void ClosestAddsNoRevision()
    {
        foreach (bool seed in new[] { true, false })
        {
            using var f = new Fixture(seed, show: true);
            var report = f.Report();
            var failed = report.Candidates[0] with
            {
                Feasible = false, ParetoRank = null,
                GuardVerdict = report.Candidates[0].GuardVerdict with { Passed = false, Failures = ["SEC-08: Suction exceeds limit."] }
            };
            var damaged = failed with { SourceBlake3 = new string('0', 64) };
            var viewport = f.Studio.GetLogicalDescendants().OfType<StudioFlowViewportControl>().Single();
            foreach (var candidate in new[] { failed, damaged })
            {
                f.Studio.ReplaceWingGoalSeekForTesting(report with { Candidates = [candidate], FeasibleCount = 0 });
                f.WaitIdle();
                var shownBefore = viewport.CandidateSurface;
                int before = f.Controller.CurrentRevisionOrdinal;
                string? accepted = f.Controller.ActiveSession.CurrentAcceptedId;
                Click(f.Pane.NextActions.ActionButtons[0]);
                f.WaitIdle();
                Require(f.Controller.CurrentRevisionOrdinal == before && f.Controller.ActiveSession.CurrentAcceptedId == accepted
                    && seed == (f.Controller.Inspection != null),
                    $"Looking at a candidate added a revision (wing open {seed}, intact {candidate == failed}).");
                if (candidate != failed) continue;
                var shown = viewport.CandidateSurface;
                Require(shown != null && !ReferenceEquals(shown, shownBefore) && viewport.Bundle is null, "The candidate is not in the 3D view.");
                Require(f.Studio.StreamEntries[^1].Summary.Contains("Your wing is unchanged"), "The receipt must say it is a preview: " + f.Studio.StreamEntries[^1].Summary);
                f.Execute("/history");
                Require(seed ? viewport.CandidateSurface is { } own && !ReferenceEquals(own, shown) : viewport.CandidateSurface is null,
                    "The next command shows the open wing again.");
            }
        }
    }

    private static void Revision()
    {
        using var f = new Fixture(show: true);
        var report = f.Report();
        var c = report.Candidates[0] with { ParetoRank = null };
        var before = f.Controller.ActiveSession.Snapshot();
        int rev = f.Controller.CurrentRevisionOrdinal;
        f.Studio.ReplaceWingGoalSeekForTesting(report with { Candidates = [c] });
        Wait(f.Pane.PreviewReady);
        string label = $"r{rev} ({before.SurfaceHash[..8]})";
        Require(f.Controller.ActiveSession.CurrentAcceptedId == before.AcceptedId && f.Pane.Promote.IsEnabled &&
            Text(f.Pane).Contains($"Undo will restore {label}") && Text(f.Pane).Contains("Root chord") && Text(f.Pane).Contains("→"),
            "Preview changed the base or did not disclose the geometric delta.");
        var applied = new TaskCompletionSource<StudioCommandOutcome>();
        f.Studio.OnCommandExecuted = outcome => applied.TrySetResult(outcome);
        Click(f.Pane.Promote);
        var result = Wait(applied.Task);
        f.WaitIdle();
        Require(result.MutatedGeometry && result.ReceiptLine.Contains("Dominated") &&
            result.ReceiptLine.Contains($"Undo restores {label}") && f.Controller.CurrentRevisionOrdinal == rev + 1,
            result.ReceiptLine);
        var undo = Named<Button>(f.Studio, "WingUndo");
        Require(undo.IsVisible && !f.Pane.Promote.IsEnabled && f.Pane.Rerun.IsVisible, "Stale row remained active.");
        Click(undo);
        f.WaitIdle();
        var restored = f.Controller.ActiveSession.Snapshot();
        Require(before.AcceptedId == restored.AcceptedId && before.SurfaceHash == restored.SurfaceHash &&
            before.Source.SequenceEqual(restored.Source) && !undo.IsVisible, "Undo did not restore the exact source once.");

        var same = c with { FoilDslBase64Chunks = WingReportModels.ChunkBytes(before.Source),
            SourceBlake3 = Identity.Blake3(before.Source), SurfaceHash = before.SurfaceHash };
        f.Studio.ReplaceWingGoalSeekForTesting(report with { Candidates = [same] });
        var unchanged = f.Execute("/wing promote " + c.CandidateSlug);
        Require(!unchanged.MutatedGeometry && f.Controller.CurrentRevisionOrdinal == rev &&
            f.Controller.ActiveSession.CurrentAcceptedId == before.AcceptedId, "Identical promotion created a revision.");

        f.Studio.ReplaceWingGoalSeekForTesting(report with { Candidates = [c] });
        Wait(f.Pane.PreviewReady);
        f.Execute("/edit washout -0.5deg");
        var edited = f.Controller.ActiveSession.CurrentAcceptedId;
        var refusal = Wait(f.Studio.ExecuteCommandAsync("/wing promote " + c.CandidateSlug));
        Require(edited != before.AcceptedId && !f.Pane.Promote.IsEnabled && f.Pane.Rerun.IsVisible &&
            refusal.RefusalCode == "WING-STALE" && f.Controller.ActiveSession.CurrentAcceptedId == edited, refusal.ReceiptLine);
        Click(undo);
        f.WaitIdle();
        Require(f.Controller.ActiveSession.CurrentAcceptedId == edited, "Old Undo reverted an unrelated edit.");
    }

    private static void Stop()
    {
        int calls = 0;
        using var server = CfdWorkbench.Tests.Shared.LoopbackServer.Start(ctx =>
        {
            Interlocked.Increment(ref calls);
            return CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(ctx.Response, 500, "{}");
        });
        using var f = new Fixture(false);
        Wait(f.Controller.Assistant.SaveSettingsAsync(AssistantSettings.CreateDefault() with
        {
            ProviderKind = AssistantProviderKind.Anthropic, EndpointUrl = server.BaseUrl, ModelId = "claude-fable-5-2"
        }));
        var help = f.Execute("/wing help");
        const string local = "Local screening · no API key used";
        Require(help.ReceiptLine.Contains(local) && !f.Controller.Assistant.HasApiKey, "Missing local disclosure.");
        foreach (string preset in new[] { "downwind", "surf", "wingfoil-freeride", "pump", "wingfoil-race" })
        {
            Click(f.Studio.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, preset)));
            f.WaitIdle();
            Require(f.Studio.CommandInput.Text?.Trim() == "/wing brief --discipline " + preset, "Starter did not stage " + preset);
        }
        f.Report();
        const string command = "/wing goal-seek --budget 2 --seed 42 --unfreeze-thickness --max-deflection-pct 0.001";
        var stop = f.Studio.FindControl<Button>("StudioBusyCancelButton")!;
        var phase = f.Studio.FindControl<TextBlock>("StudioBusyPhaseText")!;
        using (var holdZero = new ManualResetEventSlim())
        {
            f.Studio.OnWingGoalSeekProgress = tick =>
            {
                if (tick.Completed == 0) holdZero.Wait(TimeSpan.FromSeconds(10));
            };
            try
            {
                var pending = f.Studio.ExecuteCommandAsync(command);
                Require(Equals(stop.Content, "Stop") && phase.Text!.Contains(local) && phase.Text.Contains("0 / 2"),
                    "Missing local Stop action.");
                Click(stop);
                holdZero.Set();
                var zero = Wait(pending);
                f.WaitIdle();
                Require(zero.RefusalCode == "WING-CANCELLED" && zero.ReceiptLine.Contains("0 / 2") &&
                    f.Studio.ActiveWingGoalSeek == null, zero.ReceiptLine);
            }
            finally
            {
                holdZero.Set();
                f.Studio.OnWingGoalSeekProgress = null;
            }
        }
        Require(f.Controller.Assistant.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-wing-local-test").Succeeded,
            "Could not configure an in-memory key.");
        var completed = f.Execute(command);
        var prior = f.Studio.ActiveWingGoalSeek;
        Require(completed.ReceiptLine.Contains(local) && prior?.EvaluationsRun == 2, completed.ReceiptLine);
        var clock = new Stopwatch();
        var statuses = new List<string>();
        bool liveProgress = false;
        StudioCommandOutcome partial;
        using (var holdAfterFirst = new ManualResetEventSlim())
        {
            f.Studio.OnWingGoalSeekProgress = tick =>
            {
                if (tick.Completed == 1 && tick.Evaluation is not null)
                    holdAfterFirst.Wait(TimeSpan.FromSeconds(10));
            };
            try
            {
                f.Studio.OnStatusReported = status =>
                {
                    statuses.Add(status.Text);
                    if (status.Text.Contains("Tier 2 · 1 / 2"))
                    {
                        liveProgress = phase.Text!.Contains(local) && phase.Text.Contains("Tier 2 · 1 / 2") &&
                            f.Studio.FindControl<TextBlock>("StudioBusyDetailText")!.Text!.Contains("Elapsed") &&
                            f.Studio.FindControl<ProgressBar>("StudioBusyProgressBar")!.Value == 50;
                        clock.Start();
                        Click(stop);
                        holdAfterFirst.Set();
                    }
                };
                var stopped = new TaskCompletionSource<StudioCommandOutcome>();
                f.Studio.OnCommandExecuted = outcome => stopped.TrySetResult(outcome);
                Click(f.Pane.Rerun);
                partial = Wait(stopped.Task);
                clock.Stop();
                f.WaitIdle();
            }
            finally
            {
                holdAfterFirst.Set();
                f.Studio.OnWingGoalSeekProgress = null;
            }
        }
        Require(liveProgress && statuses.Any(s => s.Contains("Tier 1 · 0 / 2")) && clock.Elapsed > TimeSpan.Zero &&
            clock.Elapsed < TimeSpan.FromSeconds(2) && partial.RefusalCode == "WING-CANCELLED" &&
            partial.ReceiptLine.Contains("Partial results only") && partial.ReceiptLine.Contains("read-only"),
            $"Stop after first completion took {clock.Elapsed}. {partial}");
        int rows = partial.ReceiptLine.Split('\n').Count(line => line.Contains(" #1 · "));
        Console.WriteLine($"INFO StudioWing Stop {clock.Elapsed.TotalMilliseconds:0} ms, trials={rows}, requests={calls}");
        Require(rows is 1 or 2 && partial.ReceiptLine.Contains($"{rows} / 2") && partial.RepairCommand == command &&
            ReferenceEquals(prior, f.Studio.ActiveWingGoalSeek)
            && f.Controller.Inspection == null && calls == 0 && f.Controller.Assistant.DailyRequestsUsedUtc == 0,
            $"Partial results drifted, mutated the wing or used a provider. {partial}");
    }

    private static byte[] Render(Control control)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(control.Bounds.Width),
            (int)Math.Ceiling(control.Bounds.Height)));
        bitmap.Render(control);
        using var stream = new MemoryStream();
        bitmap.Save(stream);
        return stream.ToArray();
    }

    // FR-199: the water that a brief states is the water that Studio computes in.
    private const string Root115 = " --speeds-kn 10,15,20 --max-span-m 0.93 --area-cm2 895.70625 --taper 0.35";

    private static string HumanPrompt([System.Runtime.CompilerServices.CallerFilePath] string self = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(self)!, "..", "fixtures", "wing-brief", "human-prompt-2026-12-30.txt"));

    // A slash command is one line: Studio reads each further line of the input as a command of its own.
    private static string HumanBrief() => "/wing brief " + HumanPrompt().ReplaceLineEndings(" ");

    private static double[] Speeds(Fixture f) => [.. f.Studio.ActiveWingBrief!.OperatingTargets.Select(t => t.SpeedKn)];

    private static void WaterReceipt()
    {
        using var f = new Fixture(seed: false);
        string receipt = f.Execute(HumanBrief()).ReceiptLine;
        Require(receipt.Contains("Salt water (stated), 22 \u00B0C (stated)", StringComparison.Ordinal), "the receipt names the stated water: " + receipt);
    }

    private static void WaterReceiptShown()
    {
        using var f = new Fixture(seed: false, show: true);
        // As a person does it with no assistant set up: the prompt as it stands, then the command.
        Wait(f.Studio.ExecuteCommandAsync(HumanPrompt()));
        f.Execute("/wing brief");
        f.WaitIdle();
        string shown = string.Join("\n", f.Studio.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
        Require(shown.Contains("Salt water (stated), 22 \u00B0C (stated)", StringComparison.Ordinal), "the shown receipt names 22 \u00B0C: " + shown);
        Require(!shown.Contains("fixed seawater model", StringComparison.Ordinal), "the sentence on the fixed model is gone: " + shown);
    }

    private static void WaterValues()
    {
        using var f = new Fixture(seed: false);
        f.Execute(HumanBrief());
        // The 22 \u00B0C salt row of IttcWater.csv, as literals.
        Require(f.Studio.ActiveWingBrief!.Water is { TemperatureC: 22, SalinityGPerKg: 35.16504, Rho: 1024.2656, Nu: 1.0027e-6, Pv: 2591.2 },
            "the brief holds the 22 \u00B0C salt row: " + f.Studio.ActiveWingBrief.Water);
    }

    private static void WaterTopSpeed()
    {
        // Rulings 417 D2 and 420 D5: a stated 20 kn stays 20 kn. The water decides whether the drag data covers it: a root of 115 mm is
        // at Re 995,000 in 15 \u00B0C and at 1,180,000 in 22 \u00B0C. Before, the speed was cut to 19.0 and 16.0 kn.
        foreach (var (celsius, covered) in new[] { (15, true), (22, false) })
        {
            using var f = new Fixture(seed: false);
            string receipt = f.Execute($"/wing brief 90kg rider in {celsius} degree Celsius sea water" + Root115).ReceiptLine;
            Require(Math.Abs(f.Studio.ActiveWingBrief!.EstimatedRootChordM - 0.115) < 1e-6, "the fixture has a root of 115 mm");
            Require(Speeds(f).SequenceEqual([10.0, 15.0, 20.0]), $"at {celsius} \u00B0C the typed speeds stay: " + string.Join(", ", Speeds(f)));
            // 1,000,000 x 1.0027e-6 / 0.115 m is 16.95 kn. It is rounded down, so the speed that is named still has a drag.
            Require(receipt.Contains("drag not assessed above 16.9 kn in this water: the root passes Reynolds 1,000,000, where the checked section data ends. A limit of the data, not of the wing", StringComparison.Ordinal) == !covered, $"at {celsius} \u00B0C the drag at 20 kn is {(covered ? "" : "not ")}covered: " + receipt);
        }
    }

    private static void WaterFirstSpeed()
    {
        // Rulings 417 D2 and 420 D5: the stated 9 kn stays. Before, it became 11.5 kn, from the lift coefficient in this water.
        using var f = new Fixture(seed: false);
        f.Execute("/wing brief fresh water at 22 \u00B0C --load-n 1165.4 --speeds-kn 9,14,18 --max-span-m 0.93 --area-cm2 895.70625 --taper 0.35");
        Require(Speeds(f).SequenceEqual([9.0, 14.0, 18.0]), "the typed speeds stay: " + string.Join(", ", Speeds(f)));
        double cl = f.Studio.ActiveWingBrief!.OperatingTargets[0].RequiredCl, v = 9 * DisciplinePresets.KnotsToMps;
        Require(Math.Abs(cl - 1165.4 / (0.5 * 997.7735 * v * v * f.Studio.ActiveWingBrief.TargetAreaM2)) < 1e-9, $"its lift coefficient is from the density of the brief: {cl}");
    }

    private static void WaterFresh()
    {
        using var f = new Fixture(seed: false);
        string receipt = f.Execute("/wing brief 90kg rider in fresh water at 22 \u00B0C" + Root115).ReceiptLine;
        Require(f.Studio.ActiveWingBrief!.Water is { SalinityGPerKg: 0, TemperatureC: 22, Rho: 997.7735 }, "fresh water has salinity 0: " + f.Studio.ActiveWingBrief.Water);
        Require(receipt.Contains("Fresh water (stated), 22 \u00B0C (stated)", StringComparison.Ordinal), "and the receipt says fresh: " + receipt);
    }

    private static void WaterOneStated()
    {
        foreach (var (text, salinity, celsius, words) in new[]
        {
            ("90kg rider on a lake", 0.0, 15.0, "Fresh water (stated), 15 \u00B0C (default)"),
            ("90kg rider at 22 \u00B0C", 35.16504, 22.0, "Salt water (default), 22 \u00B0C (stated)"),
            ("90kg rider", 35.16504, 15.0, "Salt water (default), 15 \u00B0C (default)")
        })
        {
            using var f = new Fixture(seed: false);
            string receipt = f.Execute("/wing brief " + text + Root115).ReceiptLine;
            Require(receipt.Contains(words, StringComparison.Ordinal), $"'{text}' reads '{words}': {receipt}");
            Require(f.Studio.ActiveWingBrief!.Water.SalinityGPerKg == salinity && f.Studio.ActiveWingBrief.Water.TemperatureC == celsius,
                $"'{text}' is computed in that water: {f.Studio.ActiveWingBrief.Water}");
        }
    }

    private static void WaterHash()
    {
        using var f = new Fixture(seed: false);
        f.Execute("/wing brief --discipline downwind --load-n 1050 --speeds-kn 9.5,14,19.5 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060");
        // Rulings 417 D2 and 420 D5: these speeds are computed as typed. The hash of before belongs to the speeds that they were cut to.
        Equal("76fdf739b880de79db2df6b983f126a6753ec14b2d0aaa85a0476c36d9007c10", f.Studio.ActiveWingBrief!.BriefBlake3);
        f.Execute("/wing brief --discipline downwind --load-n 1050 --speeds-kn 9.5,14,19 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060");
        Equal("53b9b740c1de30bc7e1fb631aee341fcb895b49313b0d31e090a34511ffe7c6e", f.Studio.ActiveWingBrief!.BriefBlake3);
        // Salt water at 15 \u00B0C is the default row, so stating it changes no hash.
        f.Execute("/wing brief 90kg rider" + Root115);
        string unstated = f.Studio.ActiveWingBrief!.BriefBlake3;
        f.Execute("/wing brief 90kg rider in sea water at 15 \u00B0C" + Root115);
        Equal(unstated, f.Studio.ActiveWingBrief!.BriefBlake3);
        f.Execute("/wing brief 90kg rider in sea water at 22 \u00B0C" + Root115);
        Require(f.Studio.ActiveWingBrief!.BriefBlake3 != unstated, "a brief in stated 22 \u00B0C water has its own hash");
    }

    private static void WaterRefused()
    {
        foreach (string stated in new[] { "60 \u00B0C", "-5 \u00B0C" })
        {
            using var f = new Fixture(seed: false);
            var result = Wait(f.Studio.ExecuteCommandAsync($"/wing brief 90kg rider in sea water at {stated}" + Root115));
            Require(!result.Succeeded && result.RefusalCode == "WING-BRIEF-INVALID", $"{stated} is refused: {result}");
            Require(result.ReceiptLine.Contains(stated, StringComparison.Ordinal) && f.Studio.ActiveWingBrief is null, "with its value, and no brief: " + result.ReceiptLine);
        }
    }

    private static void WaterSpelling(string text, double expected)
    {
        using var f = new Fixture(seed: false);
        var result = f.Execute($"/wing brief 90kg rider in sea water at {text}" + Root115);
        Require(f.Studio.ActiveFoilReq!.Water.Temp.Value == expected && f.Studio.ActiveWingBrief!.Water.TemperatureC == expected &&
            result.ReceiptLine.Contains(FormattableString.Invariant($"{expected:0.######} °C (stated)"), StringComparison.Ordinal),
            $"the document, computation and receipt agree on {text}: {result.ReceiptLine}");
    }

    private static void WaterRetained(string text, string command)
    {
        using var f = new Fixture(seed: false);
        var before = f.Studio.ActiveFoilReq;
        var prompt = Wait(f.Studio.ExecuteCommandAsync($"90kg rider in sea water at {text}"));
        var result = Wait(f.Studio.ExecuteCommandAsync(command));
        Require(result.RefusalCode == "WING-BRIEF-INVALID" && f.Studio.ActiveWingBrief is null,
            $"the retained {text} is refused by {command}: {result.ReceiptLine}");
        Require(prompt.RefusalCode == "WING-BRIEF-INVALID" && f.Studio.ActiveFoilReq == before,
            $"the prompt is refused before adoption: {prompt.ReceiptLine}");
    }

    private static void WaterMalformedDecimal()
    {
        foreach (string text in new[] { "22,,5 °C", "22.,5 C", "22,5,7C", "22..5 °C" })
        {
            var stated = StudioBriefExtractor.ReadTemperature(text);
            var extracted = StudioBriefExtractor.ExtractFromPlainText($"90kg rider in sea water at {text}");
            Require(stated is null && extracted.Document.Water.TempTag.Kind == "@defaulted",
                $"a malformed decimal cannot state its last digits as a temperature: {text} gave {stated}");
        }
    }

    private static void WaterSignsRangesAndDashes()
    {
        var wrong = new List<string>();
        foreach (var (text, expected) in new (string Text, double? Expected)[]
        {
            // One minus sign or word that belongs to the number, with or without a space.
            ("at -5 °C", -5), ("at –5 °C", -5), ("at \u20115 °C", -5), ("at − 5 °C", -5), ("at minus 5 °C", -5), ("at MINUS 5C", -5),
            ("at negative 5 °C", -5), ("at + 5 °C", 5), ("-0 °C", 0),
            // A dash or slash that is set apart after a word is punctuation, and so is a bullet.
            ("sea water — 22 °C", 22), ("sea water - 22 °C", 22), ("sea water – 22 °C", 22), ("90kg / 22 °C / sea water", 22),
            ("goals:\n- 22 °C sea water\n- 10 to 19 kn", 22), ("22 °C - 10 to 19 kn", 22), ("22 °C — 90kg rider", 22), ("22 °C (72 °F)", 22),
            // Known text before the number.
            ("90kg,22 °C", 22), ("90 kg, 22 °C", 22), ("area 1060 cm2, 22 °C", 22), ("terminus 22 °C", null), /* a word that Workbench does not know: named, not used */ ("set to 22 °C", 22), ("temp=22C", 22),
            ("on a lake. 22 °C", 22), ("in 22 degree Celsius sea water", 22),
            // A letter C that is not a temperature.
            ("AR 9 C", null), ("AR 9 C, water 22 C", 22), ("option 3 C", null), ("NACA 4412 C", null), ("model X22C", null)
        })
        {
            double? read = StudioBriefExtractor.ReadTemperature(text)?.Value;
            if (read != expected) wrong.Add(FormattableString.Invariant($"'{text}' gave {read?.ToString() ?? "nothing"}"));
        }
        Require(wrong.Count == 0, "each sign, range and dash reads as written: " + string.Join("; ", wrong));
    }

    private static void WaterUnknownForms()
    {
        using var f = new Fixture(seed: false);
        f.Execute("/wing brief 90kg rider in fresh water at 22 °C" + Root115);
        var doc = f.Studio.ActiveFoilReq;
        var brief = f.Studio.ActiveWingBrief;
        var wrong = new List<string>();
        foreach (string text in new[]
        {
            "minus about 5 °C", "about 22 °C", "5 °C below zero", "-1/2 °C", "21 1/2 °C", "22½ °C", "—5 °C", "—22 °C", "at-5 °C", "at- 5 °C", "at - 5 °C",
            "at — 5 °C", "minus -5 °C", "+-5 °C", "18 to 22 °C", "18-22 °C", "18–22 °C", "18—22 °C", "18−22 °C", "18- 22 °C", "18 – 22 °C", "18 - 22 °C",
            "18 — 22 °C", "18 °C - 22 °C", "18 °C to 22 °C", "18 °C-22", "18…22 °C", "between 18 and 22 °C", "18 or 22 °C", "~22 °C", "22 ±2 °C", "22 °C ±2",
            "22 °C or so", "up to 22 °C", "below 22 °C", "22,,5 °C", "22.,5 C", "22,5,7C", "22..5 °C", "22. 5 °C", "22, 5 °C", "22 ,5 °C", "1 000 °C", "minus five °C"
        })
        {
            var refused = Wait(f.Studio.ExecuteCommandAsync($"/wing brief 80kg rider in sea water {text}" + Root115));
            string number = Regex.Match(text, @"[0-9][0-9.,]*(?=[^0-9]*$)|five").Value;
            // Ruling 426 D2: the rest of the brief stands, nothing is computed, and nothing says "stated" for the water.
            bool below = text.Contains("minus", StringComparison.Ordinal) || text.Contains("below zero", StringComparison.Ordinal);
            if (refused.RefusalCode != "WING-WATER-QUESTION" && !(below && refused.RefusalCode == "WING-BRIEF-INVALID") || f.Studio.ActiveWingBrief is not null && refused.RefusalCode == "WING-WATER-QUESTION" ||
                refused.RefusalCode == "WING-WATER-QUESTION" && f.Studio.ActiveFoilReq!.Water.TempTag.Kind == "@stated" ||
                !refused.ReceiptLine.Contains(number, StringComparison.Ordinal) || !refused.ReceiptLine.Contains("for example \"22 °C\"", StringComparison.Ordinal))
                wrong.Add($"'{text}': {refused.ReceiptLine.Split('\n').FirstOrDefault(l => l.Contains("water", StringComparison.OrdinalIgnoreCase))}");
        }
        Require(wrong.Count == 0, $"each unknown form is asked for with its words and the way to write it; {wrong.Count} were not: " + string.Join("; ", wrong));
    }

    /// <summary>Ordinary briefs, typed as a person writes them. Each states 22 °C.</summary>
    private static void WaterBriefsRead()
    {
        var wrong = new List<string>();
        foreach (string text in new[]
        {
            "90kg rider, 22 °C", "90kg rider, 22C", "90kg rider in 22 °C water", "90kg rider, water 22 degrees Celsius", "90kg rider, AR 9, 22 °C water",
            "mass 90, 22 °C", "90kg rider, 15kts to 25kts wind, 22 °C water", "90kg rider, 10 kn to 20 kn at 22 °C", "90kg rider, span 95 cm, 22 °C water",
            "90kg rider, span 95 cm 22 °C", "90kg rider\nAR 9\n22 °C\nwater", "90kg rider at 22 °C\nwater is salt", "speeds 12, 15, 19, 22 °C sea water",
            "speeds 10 to 19, 22 °C sea water", "aspect ratio of 9, 22 °C", "goals:\n- 90kg rider\n- AR above 8.5 but no more than 11\n- 22 °C sea water\n- 10 to 19 kn",
            "90kg rider, 3 degrees of trim, 22 °C", "90kg rider in sea water — 22 °C", "90kg rider (22 °C sea water)", "90kg rider, AR 9 C, water 22 °C"
        })
        {
            using var f = new Fixture(seed: false);
            var result = Wait(f.Studio.ExecuteCommandAsync(text));
            if (f.Studio.ActiveFoilReq?.Water is not { Temp.Value: 22, TempTag.Kind: "@stated" })
                wrong.Add($"'{text.Replace('\n', '|')}': {result.ReceiptLine.Split('\n')[0]}");
        }
        Require(wrong.Count == 0, $"each ordinary brief states 22 °C; {wrong.Count} do not: " + string.Join("; ", wrong));
    }

    /// <summary>Ordinary briefs whose temperature is not one stated value.</summary>
    private static void WaterBriefsRefused()
    {
        var wrong = new List<string>();
        foreach (string text in new[]
        {
            "18° to 22 °C", "18°-22 °C", "18 degrees to 22 °C", "18\nto 22 °C", "18 to\n22 °C", "18 -\n22 °C", "18\n- 22 °C", "18 °C\nto 22 °C", "18 °C\n- 22 °C",
            "22, 5 °C", "22,\\n5 °C", "22. 5 °C", "18 to 22 °C", "18–22 °C", "between 18° and 22 °C", "about 22 °C", "5 °C below zero", "minus about 5 °C", "-1/2 °C", "22,,5 °C", "1 000 °C"
        })
        {
            using var f = new Fixture(seed: false);
            var before = f.Studio.ActiveFoilReq;
            var result = Wait(f.Studio.ExecuteCommandAsync($"90kg rider in sea water at {text}"));
            if (result.RefusalCode == "WING-BRIEF-INVALID" || f.Studio.ActiveFoilReq!.Water.TempTag.Kind == "@stated" || !f.Studio.StreamText.Contains("Which water temperature?", StringComparison.Ordinal) || !f.Studio.StreamText.Contains("Stated \"90kg rider", StringComparison.Ordinal))
                wrong.Add($"'{text.Replace('\n', '|')}' gave {f.Studio.ActiveFoilReq?.Water.Temp.Value} °C");
        }
        Require(wrong.Count == 0, $"each unclear temperature is asked for; {wrong.Count} are not: " + string.Join("; ", wrong));
    }

    /// <summary>The Notebook writes its answers into the Studio's stored brief, so it uses the same gate.</summary>
    private static void WaterNotebook(bool addendum)
    {
        foreach (string text in new[] { "-5 °C", "18-22 °C" })
        {
            using var f = new Fixture();
            f.Execute("/wing brief 90kg rider in sea water at 18 °C" + Root115);
            var notebook = new NotebookWorkspaceView();
            var window = new Window { Content = notebook, Width = 1024, Height = 700 };
            try
            {
                notebook.Bind(f.Controller);
                notebook.ApplyPreviewState(NotebookWorkspaceState.Grill);
                var doc = notebook.CurrentDocument;
                string? open = notebook.CurrentGrillState?.ActiveQuestion?.QuestionId;
                Require(open is not null, "the Notebook asks a question");
                var stored = f.Controller.ActiveSession.ReadStudioSession()!;
                string answer = $"80kg rider in sea water at {text}";
                string shown;
                if (addendum)
                {
                    var card = notebook.FindControl<InfeasibleGrillCard>("NotebookInfeasibleGrillCard")!;
                    string? said = null;
                    card.OnStatusReported += report => said = report.Text;
                    card.OnAdjustmentCommitted!(new InfeasibleGrillAdjustment("Other goal", [], null!, "/wing brief", [], answer));
                    shown = said ?? "";
                }
                else shown = notebook.AnswerActiveGrill(null, answer) ? "" : notebook.FindControl<TextBlock>("GrillErrorText")!.Text ?? "";
                var now = f.Controller.ActiveSession.ReadStudioSession()!;
                Require(notebook.CurrentDocument == doc && notebook.CurrentGrillState?.ActiveQuestion?.QuestionId == open &&
                    now.FoilReqs.Count == stored.FoilReqs.Count && now.FoilReqs[^1].ReqVersionId == stored.FoilReqs[^1].ReqVersionId && now.Turns.Count == stored.Turns.Count,
                    $"a Notebook answer with {text} changes no document: {stored.FoilReqs.Count} stored versions became {now.FoilReqs.Count}");
                Require(shown.Contains("temperature", StringComparison.Ordinal), $"and the Notebook says why: '{shown}'");
            }
            finally { window.Close(); }
        }
    }

    private static void WaterAcceptedPromptKept()
    {
        using var f = new Fixture(seed: false);
        Wait(f.Studio.ExecuteCommandAsync("90kg rider in fresh water at 22 °C"));
        // A temperature that is not understood is asked for (Ruling 426 D2), so only the impossible one refuses here.
        foreach (string text in new[] { "-5 °C" })
        {
            var refused = Wait(f.Studio.ExecuteCommandAsync($"80kg rider in sea water at {text}"));
            Require(refused.RefusalCode == "WING-BRIEF-INVALID", $"the later prompt with {text} is refused: {refused.ReceiptLine}");
            foreach (string command in new[] { "/wing brief", "/wing brief --mass-kg 80" + Root115 })
            {
                var kept = Wait(f.Studio.ExecuteCommandAsync(command));
                Require(kept.Succeeded && f.Studio.ActiveWingBrief!.Water is { SalinityGPerKg: 0, TemperatureC: 22 },
                    $"{command} computes the accepted brief after {text} was refused: {kept.ReceiptLine}");
                // Numbers keep the accepted words (Ruling 413 D7, the read of record of CN).
                const string expected = "90kg rider in fresh water at 22 °C";
                Require(f.Studio.ActiveWingBrief!.RawUserPrompt == expected,
                    $"{command} compiles the accepted prompt after {text} was refused: '{f.Studio.ActiveWingBrief.RawUserPrompt}'");
            }
            Wait(f.Studio.ExecuteCommandAsync("90kg rider in fresh water at 22 °C"));
        }
    }

    private static void WaterRefusedTextStands()
    {
        foreach (string first in new[] { "", "/wing brief " })
        {
            using var f = new Fixture(seed: false);
            Wait(f.Studio.ExecuteCommandAsync($"{first}90kg rider in sea water at 18-22 °C"));
            var flags = Wait(f.Studio.ExecuteCommandAsync("/wing brief --mass-kg 80" + Root115));
            Require(flags.RefusalCode == "WING-WATER-QUESTION" && f.Studio.ActiveWingBrief is null,
                $"no default stands in for the refused text ('{first}'): {flags.ReceiptLine}");
            f.Execute("/wing brief 90kg rider in sea water at 22 °C" + Root115);
            f.Execute("/wing brief --mass-kg 80" + Root115);
            Require(f.Studio.ActiveWingBrief!.Water.TemperatureC == 22, "a readable brief takes its place: " + f.Studio.ActiveWingBrief.Water);
        }
    }

    /// <summary>The words stand, their water is one question, and nothing of the older brief is computed on.</summary>
    private static void Asked(Fixture f, string path) =>
        Require(f.Studio.StreamText.Contains("Which water temperature? \"18-22 °C\"", StringComparison.Ordinal) && f.Studio.ActiveWingBrief is null && f.Studio.ActiveFoilReq!.Water.TempTag.Kind != "@stated",
            $"{path}: the water is asked for: {f.Studio.ActiveFoilReq!.Water}\n{f.Studio.StreamText}");

    private static void WaterAnswer(string open)
    {
        foreach (string text in new[] { "-5 °C", "18-22 °C" })
        {
            using var f = new Fixture();
            f.Execute("/wing brief 90kg rider in sea water at 18 °C" + Root115);
            if (open.EndsWith("question", StringComparison.Ordinal))
            {
                f.Studio.SetUxState(StudioUxState.Grilling);
                for (int i = 0; open == "no question" && StudioOrchestrator.NextFoilReqQuestion(f.Studio.ActiveFoilReq!, []) is not null && i < 12; i++)
                {
                    f.Execute("1");
                    f.Studio.SetUxState(StudioUxState.Grilling);
                }
                Require(StudioOrchestrator.NextFoilReqQuestion(f.Studio.ActiveFoilReq!, []) is null == (open == "no question"), $"the state is '{open}'");
            }
            else
            {
                f.Execute(open);
                Require(f.Studio.FindControl<Border>("EditGrillCard")!.IsVisible, $"'{open}' asks a question");
            }
            if (text == "18-22 °C") { Wait(f.Studio.ExecuteCommandAsync($"80kg rider in sea water at {text}")); Asked(f, open); continue; }
            RefusedUnchanged(f, text, () => Wait(f.Studio.ExecuteCommandAsync($"80kg rider in sea water at {text}")).RefusalCode);
        }
    }

    private static void WaterAddendum()
    {
        foreach (string text in new[] { "-5 °C", "18-22 °C" })
        {
            using var f = new Fixture();
            f.Execute("/wing brief 90kg rider in sea water at 18 °C" + Root115);
            StudioCommandOutcome? last = null;
            f.Studio.OnCommandExecuted += outcome => last = outcome;
            if (text == "18-22 °C")
            {
                f.Studio.FindControl<InfeasibleGrillCard>("StudioInfeasibleGrillCard")!.OnAdjustmentCommitted!(
                    new InfeasibleGrillAdjustment("Other goal", [], null!, "/wing brief", [], $"80kg rider in sea water at {text}"));
                Asked(f, "other goal");
                continue;
            }
            RefusedUnchanged(f, text, () =>
            {
                f.Studio.FindControl<InfeasibleGrillCard>("StudioInfeasibleGrillCard")!.OnAdjustmentCommitted!(
                    new InfeasibleGrillAdjustment("Other goal", [], null!, "/wing brief", [], $"80kg rider in sea water at {text}"));
                return last?.RefusalCode;
            });
        }
    }

    private static void RefusedUnchanged(Fixture f, string text, Func<string?> answer)
    {
        var doc = f.Studio.ActiveFoilReq;
        var brief = f.Studio.ActiveWingBrief;
        string? wing = f.Controller.ActiveSession.CurrentAcceptedId;
        string version = f.Controller.ActiveSession.ReadStudioSession()!.FoilReqs[^1].ReqVersionId;
        string? code = answer();
        Require(f.Studio.ActiveFoilReq == doc && f.Studio.ActiveWingBrief == brief && f.Controller.ActiveSession.CurrentAcceptedId == wing &&
            f.Controller.ActiveSession.ReadStudioSession()!.FoilReqs[^1].ReqVersionId == version && code == "WING-BRIEF-INVALID",
            $"an answer with {text} is refused and changes nothing: code '{code}', water {f.Studio.ActiveFoilReq!.Water.Temp.Value} °C");
        f.Execute("/wing brief --mass-kg 80" + Root115);
        Require(f.Studio.ActiveWingBrief!.Water.TemperatureC == 18, "the accepted 18 °C stays: " + f.Studio.ActiveWingBrief.Water);
    }

    private static void WaterPreserved()
    {
        using var f = new Fixture();
        f.Execute("/wing brief 90kg rider in fresh water at 22 °C" + Root115);
        var accepted = f.Controller.ActiveSession.ReadStudioSession()!.FoilReqs[^1];
        string? wing = f.Controller.ActiveSession.CurrentAcceptedId;
        int versions = f.Controller.ActiveSession.ReadStudioSession()!.FoilReqs.Count;
        foreach (string text in new[] { "-5 °C", "60 °C", "−0,5C", "+50,1 C", "–5 °C", "minus 5 °C", "− 5 °C", "Minus  0,5C" })
        {
            var doc = f.Studio.ActiveFoilReq;
            var brief = f.Studio.ActiveWingBrief;
            var refused = Wait(f.Studio.ExecuteCommandAsync($"/wing brief 80kg rider in sea water at {text}" + Root115));
            Require(refused.RefusalCode == "WING-BRIEF-INVALID" && !refused.Succeeded &&
                f.Studio.ActiveFoilReq == doc && f.Studio.ActiveWingBrief == brief &&
                f.Controller.ActiveSession.CurrentAcceptedId == wing &&
                f.Controller.ActiveSession.ReadStudioSession()!.FoilReqs is var stored && stored.Count == versions &&
                stored[^1].ReqVersionId == accepted.ReqVersionId,
                $"{text} is refused before changing the active document or wing: {refused.ReceiptLine}");
            f.Execute("/wing brief --mass-kg 80" + Root115);
            Require(f.Studio.ActiveWingBrief!.Water is { SalinityGPerKg: 0, TemperatureC: 22 } &&
                f.Controller.ActiveSession.ReadStudioSession()!.FoilReqs[^1].ReqVersionId == accepted.ReqVersionId,
                $"refusing {text} leaves the accepted water and version intact: {f.Studio.ActiveWingBrief.Water}");
        }
    }

    private static void WaterRestored()
    {
        using var f = new Fixture();
        var doc = f.Studio.ActiveFoilReq!;
        var stored = StudioRecords.CreateFoilReqVersion(doc with
        {
            Water = doc.Water with { Temp = new(60, "C"), TempTag = new("@stated") }
        }, "v1");
        var session = StudioRecords.FinalizeSession(new StudioSessionRecord(
            Guid.NewGuid().ToString("D"), "Stored water", DateTimeOffset.UtcNow, [stored], [], [], [], ""));
        f.Controller.ActiveSession.RecordStudioSession(session);
        f.Studio.SyncFromController();
        Require(f.Studio.ActiveFoilReq!.Water.Temp.Value == 60, "the historical document loaded");
        var refused = Wait(f.Studio.ExecuteCommandAsync("/wing brief --mass-kg 80" + Root115));
        Require(refused.RefusalCode == "WING-BRIEF-INVALID" && refused.ReceiptLine.Contains("60 °C", StringComparison.Ordinal),
            "the stored temperature alone prevents compilation: " + refused.ReceiptLine);
    }

    private static void WaterByFlags()
    {
        using var f = new Fixture(seed: false);
        f.Execute("/wing brief 90kg rider in fresh water at 22 \u00B0C" + Root115);
        string receipt = f.Execute("/wing brief --mass-kg 80" + Root115).ReceiptLine;
        Require(f.Studio.ActiveWingBrief!.Water is { SalinityGPerKg: 0, TemperatureC: 22 }, "the stated water stays: " + f.Studio.ActiveWingBrief.Water);
        Require(receipt.Contains("Fresh water (stated), 22 \u00B0C (stated)", StringComparison.Ordinal), "and is shown: " + receipt);
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));

    private static void KeyPress(Control control, Key key) =>
        control.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = control });

    private static T Named<T>(Control parent, string name) where T : Control =>
        parent.GetLogicalDescendants().OfType<T>().Single(t => t.Name == name);

    private static string Text(Control parent) => string.Join("\n", parent.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}

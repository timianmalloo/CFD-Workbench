using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Export;
using CfdWorkbench.Persistence;
using CfdWorkbench.Core;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Ruling 318 (W4 track E5): every Desktop element that sets <c>AutomationProperties.LiveSetting</c> reaches a screen reader, read
/// OUT of process. For each element the reader holds only the window, cold (Ruling 324: a screen reader that has the window and has
/// reached nothing in it; the double-read rows walk it first and say why), subscribes to LiveRegionChanged, Notification and Name
/// on the window, and the real flow that changes the element's text runs. The check passes when the reader
/// received a LiveRegionChanged from the element, or a Notification carrying the element's words, or when the element
/// holds keyboard focus. Each check prints one <c>INFO live-region</c> row: the inventory in <c>docs/proof/w4-live-region-sweep</c>.
/// <c>tools/check-live-regions.py</c> fails a LiveSetting use whose element has no <c>UiaOutOfProcess_LiveRegion_&lt;name&gt;</c>
/// check here. Registered from <c>--uia-probe</c>; select with <c>CFD_TEST_ONLY=UiaOutOfProcess_LiveRegion_</c>.
/// </summary>
public static class LiveRegionUiaTests
{
    private const string Prefix = "UiaOutOfProcess_LiveRegion_";
    private const string BarrierName = "UiaListenBarrier";
    private const string AllWalkFirstVariable = "CFD_LIVE_REGION_ALL_WALK_FIRST";
    private const string WalkFirstWhy = "a walk makes the text's node, so Avalonia raises its own event and an echo would read it twice";

    public static void Run()
    {
        DesktopChecks.Check("LiveRegionVerdict_OwnWordsAndLastFocus", VerdictRules);
        Guided("FeedbackText", rig => rig.ApplyEdit("Make the tip rounder", "edit-rounder-tip.json"));
        Guided("GuidedRefusalText", rig => rig.PreviewEdit("Make the leading tip corner 95 mm", "edit-corner-95.json", mint: false));
        // Ruling 321 (track E8): FR-038's CFD check reads its outcome by focus only while focus stays on the step. The user moved
        // focus back to the plan view while it ran, so the outcome must reach the reader as a live region.
        CfdCheckFocusAway("CfdCheckStatusText");
        Guided("BaseDriftText", rig =>
        {
            rig.Controller.Select(new Selection.Foil());
            rig.Settle();
            Type(rig.Controller, rig.Window, Need<TextBox>(rig.Host.Properties, "TipTeCornerInput"), "9");
        }, before: rig => rig.PreviewEdit("Make the tip rounder", "edit-rounder-tip.json", mint: false));
        Guided("GuideStatusText", rig => GuidedDesktopStoryTests.Click(rig, Need<Button>(rig.Sidebar, "Spotlight_run-vlm-sweep")),
            before: rig => rig.SelectTab("GuideTab"), foil: GuidedDesktopStoryTests.SharpTip());
        Guided("GoalSummaryText", rig => rig.Step("SetGoalButton", "loop-goal.json"), before: GoalTyped);
        Guided("CandidateSummaryText", rig => rig.Step("ProposeCandidateButton", "loop-candidate.json"), before: rig =>
        {
            GoalTyped(rig);
            rig.Step("SetGoalButton", "loop-goal.json");
        });
        Guided("GuidedStateText", rig =>
        {
            rig.Ask("What is my wing area?", "state-rate-limit.json");
            rig.Send(TimeSpan.FromSeconds(20));
        }, before: rig => rig.SelectTab("AskTab"));
        // The race the owner's join measured, made deterministic: a reader's walk can leave a peer without a UIA node (a parent's
        // children are listed as peers, a node is made per element reached). The second text, set while shown, has a peer.
        Guided("GuidedStateText", rig =>
        {
            rig.Ask("What is my wing area?", "state-rate-limit.json");
            rig.Send(TimeSpan.FromSeconds(20));
        }, before: rig =>
        {
            rig.SelectTab("AskTab");
            Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(Need<Control>(rig.Sidebar, "GuidedStateText"));
        }, check: "GuidedStateText_PeerWithoutNode");
        Guided("GuidedStateText", rig =>
        {
            rig.Ask("What is my wing area?", "state-rate-limit.json");
            rig.Send(TimeSpan.FromSeconds(20));
        }, before: rig =>
        {
            rig.SelectTab("AskTab");
            Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(Need<Control>(rig.Sidebar, "GuidedStateText"));
        }, check: "GuidedStateText_PeerWithoutNode_WalkFirst", walkFirst: "a walk that lists the card's children leaves a peer without a node");
        // E5 Major 1: a text that changed while shown, whose card hid before LiveRegionAnnouncer's pass (ShowState then HideState in
        // one turn), is read when the card is shown again.
        Guided("GuidedStateText", rig =>
        {
            var card = Need<Control>(rig.Sidebar, "GuidedStateCard");
            var text = Need<TextBlock>(rig.Sidebar, "GuidedStateText");
            card.IsVisible = true;
            text.Text = "Live region check: the first state.";
            rig.Settle();
            text.Text = "Live region check: the state the card hid.";
            card.IsVisible = false;
            rig.Settle();
            card.IsVisible = true;
            rig.Settle();
        }, before: rig => rig.SelectTab("AskTab"), check: "GuidedStateText_HiddenBeforePass");
        // E6 review Major 5: words set while the text was out of the tree, put back with no visibility change.
        Guided("GuidedStateText", rig =>
        {
            var (text, parent, index) = Detachable(rig);
            parent.Children.RemoveAt(index);
            text.Text = "Live region check: words set while detached.";
            rig.Settle();
            parent.Children.Insert(index, text);
            rig.Settle();
        }, before: ShownState, check: "GuidedStateText_Reattached");
        // E6 review Major 4: a text the reader reached, taken out of the tree and put back, then changed (Avalonia's node may stay
        // subscribed to the old peer, so the echo could be skipped while the stale node raises nothing a reader can use).
        Guided("GuidedStateText", rig =>
        {
            var (text, parent, index) = Detachable(rig);
            parent.Children.RemoveAt(index);
            rig.Settle();
            parent.Children.Insert(index, text);
            rig.Settle();
            text.Text = "Live region check: words after a reattach.";
            rig.Settle();
        }, before: ShownState, check: "GuidedStateText_ReattachedNode");
        Guided("GuidedStateText", rig =>
        {
            var (text, parent, index) = Detachable(rig);
            parent.Children.RemoveAt(index);
            rig.Settle();
            parent.Children.Insert(index, text);
            rig.Settle();
            text.Text = "Live region check: words after a reattach.";
            rig.Settle();
        }, before: ShownState, check: "GuidedStateText_ReattachedNode_WalkFirst", walkFirst: "a node the walk made may stay on the old peer after a reattach");
        Guided("AskAnswerText", rig =>
        {
            rig.Ask("Why is my takeoff speed what it is?", "qa-grounded.json");
            rig.Send();
        }, before: rig => rig.SelectTab("AskTab"));
        Guided("AskWithheldText", rig =>
        {
            rig.Ask("Why is my takeoff speed what it is?", "qa-ungrounded.json");
            rig.Send();
        }, before: rig => rig.SelectTab("AskTab"));
        // The Ask answer when the user left the sidebar during the wait: focus stays put, a notification reads the answer. The reply
        // is held 2.5 s so the move is inside the wait on every run (the owner's join measured the race when it was not).
        AskThenRail("AskAnswerText_FocusMovedAway", "qa-grounded-slow.json", answerFirst: false, mustBe: "notification");
        // The answer arrives while the user is still in the sidebar: it takes focus, so focus reads it, and the user moves on after.
        AskThenRail("AskAnswerText_AnswerThenMove", "qa-grounded.json", answerFirst: true, mustBe: "focus");

        Shell("StatusText", host => host.Report(new StatusReport("Live region check: the strip reports.")));
        // Ruling 324 (track E10): the double-read rows run walk-first beside their cold row. A walk makes the text's UIA node, so
        // Avalonia raises its own LiveRegionChanged and the announcer must not echo it: each proves the node probe still sees.
        Shell("StatusText", host => host.Report(new StatusReport("Live region check: the strip reports.")), check: "StatusText_WalkFirst",
            walkFirst: WalkFirstWhy);
        Shell("AlertBand", host => host.ModelView.ShowAlertBand("Live region check: the open failed."));
        // Ruling 323 (track E9): the rows that must be heard by the notification. Every row's listener is cold (Ruling 324): it holds
        // only the window element from its HWND and walks nothing, as a screen reader that has the window and has reached nothing in it.
        Shell("AlertBand", host => host.ModelView.ShowAlertBand("Live region check: the open failed."), check: "Cold_AlertBand",
            mustBe: "notification");
        AskThenRail("Cold_AskAnswerText_FocusMovedAway", "qa-grounded-slow.json", answerFirst: false, mustBe: "notification");
        Guided("GuidedStateText", rig =>
        {
            rig.Ask("What is my wing area?", "state-rate-limit.json");
            rig.Send(TimeSpan.FromSeconds(20));
        }, before: rig => rig.SelectTab("AskTab"), check: "Cold_GuidedStateText", mustBe: "notification");
        CfdCheckFocusAway("CfdCheckStatusText", mustBe: "notification");
        // Ruling 324 (track E10): an Assertive alert and a Polite status line in one pass of the announcer. Under one shared
        // activityId the line supersedes the alert; each region has its own, so the reader keeps both.
        Shell("AlertBand", host =>
        {
            host.ModelView.ShowAlertBand("Live region check: the open failed.");
            host.Report(new StatusReport("Live region check: the strip reports."));
            Settle((Window)TopLevel.GetTopLevel(host)!);
        }, check: "Cold_AlertBand_StatusSamePass", mustBe: "notification");
        Shell("ValidationBannerText", host =>
        {
            host.Controller.Sweeps.SpeedsText = "10, 14, 14";
            host.Controller.Sweeps.RefreshPreview();
        }, before: host =>
        {
            host.Controller.EnterSweeps();
            host.Controller.Sweeps.NewSweep();
        });
        Shell("AlertPanel", host => host.ModelView.StartCardView.ShowAlert("bad.foil", new OpenFailure.Unreadable("DOC-IO", "bad.foil")), open: false);
        Shell("Message_", host =>
        {
            var tip = (TextBox)Named((Window)TopLevel.GetTopLevel(host)!, "TipChordInput");
            tip.Text = "3";
            Key(tip, Avalonia.Input.Key.Enter);
            WaitIdle(host.Controller, (Window)TopLevel.GetTopLevel(host)!);
        }, before: host => host.Controller.Select(new Selection.Foil()), name: "Message_w_tip");

        // Ruling 319, the Properties and section areas of the main window.
        Shell("Note_", host =>
        {
            host.Properties.Bind(host.Controller, host.Controller.Estimates! with { MacMeters = double.NaN });
            Settle((Window)TopLevel.GetTopLevel(host)!);
        }, before: host => host.Controller.Select(new Selection.Foil()), name: "Note_wing_0");
        Shell("RecoveryPanel", host =>
        {
            string path = Path.Combine(TestTemp.NewDirectory("cfdw-e6-recovery"), "rail-recovery.cfdw.json");
            File.Copy(Path.Combine(RepoRoot(), "tests", "CfdWorkbench.Core.Tests", "Fixtures", "m12b", "m12a-rail-recovery.cfdw"), path, overwrite: true);
            DesktopChecks.PumpToCompletion(host.OpenFileAsync(path), "open the recovery project", TimeSpan.FromSeconds(30));
            Settle((Window)TopLevel.GetTopLevel(host)!);
        }, open: false);
        Shell("PointError_", host =>
        {
            var box = Need<TextBox>(host.Points, "PointX_upper_cv-5");
            box.Text = "abc";
            Key(box, Avalonia.Input.Key.Enter);
            if (host.Points.Pending is { } pending) DesktopChecks.PumpToCompletion(pending, "the point commit", TimeSpan.FromSeconds(10));
            Settle((Window)TopLevel.GetTopLevel(host)!);
        }, before: EnterSection, name: "PointError_upper_cv-5");
        Shell("ModeReason", host =>
        {
            var point = host.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            DesktopChecks.PumpToCompletion(host.Controller.ApplySectionStepAsync(
                new SectionStep.Move(SurfaceSide.Upper, point.Id, point.SpanMeters + .001, point.Ordinate)), "a section step", TimeSpan.FromSeconds(10));
            var strip = (StackPanel)Named((Window)TopLevel.GetTopLevel(host)!, "StationStrip");
            ((Button)strip.Children[1]).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            WaitIdle(host.Controller, (Window)TopLevel.GetTopLevel(host)!);   // the station switch may commit off the UI thread
        }, before: EnterSection);

        // Ruling 319, the plan view. A locked nudge makes the canvas Assertive and puts the lock words on the status line, so the
        // row reads the status line's words (the canvas itself holds focus and has no text of its own).
        Shell("PlanCanvas", host =>
        {
            var canvas = (PlanCanvas)Named((Window)TopLevel.GetTopLevel(host)!, "PlanCanvas");
            var point = host.Controller.Planform!.Leading.Points[0];
            canvas.FocusPoint(new PointRef(point.Curve, point.Id));
            Key(canvas, Avalonia.Input.Key.Down);
            Settle((Window)TopLevel.GetTopLevel(host)!);
            Require(host.Controller.Status.Contains("fixed", StringComparison.OrdinalIgnoreCase), "the nudge was not refused as locked: " + host.Controller.Status);
        }, name: "StatusText", check: "PlanCanvas");
        Shell("PlanTracingStrip", host =>
        {
            var canvas = (PlanCanvas)Named((Window)TopLevel.GetTopLevel(host)!, "PlanCanvas");
            canvas.FocusPoint(new PointRef("leading", host.Controller.Planform!.Leading.Points[3].Id));
            Key(canvas, Avalonia.Input.Key.OemCloseBrackets);
            Settle((Window)TopLevel.GetTopLevel(host)!);
        });
        // Ruling 324 (track E10): the mouse rests over the plan view, so the strip shows the pointer's quiet reading, and the user
        // walks with ]. A cold reader hears the walked point.
        Shell("PlanTracingStrip", host =>
        {
            var canvas = (PlanCanvas)Named((Window)TopLevel.GetTopLevel(host)!, "PlanCanvas");
            Key(canvas, Avalonia.Input.Key.OemCloseBrackets);
            Settle((Window)TopLevel.GetTopLevel(host)!);
        }, before: host =>
        {
            var canvas = (PlanCanvas)Named((Window)TopLevel.GetTopLevel(host)!, "PlanCanvas");
            canvas.FocusPoint(new PointRef("leading", host.Controller.Planform!.Leading.Points[3].Id));
            canvas.HoverAt(new Avalonia.Point(canvas.Bounds.Width / 2, canvas.Bounds.Height / 2));
            Settle((Window)TopLevel.GetTopLevel(host)!);
            Require(canvas.TracingText.StartsWith("At pointer:", StringComparison.Ordinal), "the pointer's reading is not on the strip: " + canvas.TracingText);
        }, check: "Cold_PlanTracingStrip_PointerOver", mustBe: "notification");
        Shell("AddPointError", host =>
        {
            host.ModelView.BeginAddPoint(host.Controller.Planform!.Leading.Points[3]);
            Settle((Window)TopLevel.GetTopLevel(host)!);
            Need<TextBox>(host.ModelView, "AddPointTextBox").Text = "abc";
            DesktopChecks.PumpToCompletion(host.ModelView.ApplyAddPointAsync(), "add a point", TimeSpan.FromSeconds(10));
            Settle((Window)TopLevel.GetTopLevel(host)!);
        });
        Shell("ErrorText", host =>
        {
            var canvas = (PlanCanvas)Named((Window)TopLevel.GetTopLevel(host)!, "PlanCanvas");
            host.ModelView.BeginRebuild("trailing", canvas);
            Settle((Window)TopLevel.GetTopLevel(host)!);
            host.ModelView.RebuildPanel.SetCount(99);
            Settle((Window)TopLevel.GetTopLevel(host)!);
        });

        // Ruling 319, the analysis area: a failed evaluation after a completed one, and a bad typed speed.
        Analysis("PanelErrorText", (host, method) =>
        {
            method.Fail = true;
            EvaluateAt(host, 3);
        });
        Analysis("PanelBanner", (host, method) =>
        {
            method.Fail = true;
            EvaluateAt(host, 3);
        });
        Analysis("AlertBanner", (host, method) =>
        {
            method.Fail = true;
            EvaluateAt(host, 3);
        });
        // The Sweeps area (on the analysis rig: the shell's default method leaves the optimize refusal empty, E5's note).
        Analysis("RunStatusBanner", (host, _) =>
        {
            var sweeps = host.Controller.Sweeps;
            sweeps.NewSweep();
            sweeps.SpeedsText = "10, 14";
            sweeps.AnglesText = "0, 2";
            sweeps.RefreshPreview();
            if (sweeps.Queue() is null) throw new InvalidOperationException("Queue failed");
            sweeps.SetSubTab(Sweeps.SweepSubTab.LocalRun);
            Settle((Window)TopLevel.GetTopLevel(host)!);
            DesktopChecks.PumpToCompletion(sweeps.RunSelectedAsync(), "the local run", TimeSpan.FromSeconds(60));
            Settle((Window)TopLevel.GetTopLevel(host)!);
        }, before: host => host.Controller.EnterSweeps());
        Analysis("OptRefusalText", (host, _) =>
        {
            var sweeps = host.Controller.Sweeps;
            sweeps.NewOptimizationDraft();
            sweeps.OptSinglePointMode = true;
            sweeps.RefreshOptimizationPreview();
            var window = (Window)TopLevel.GetTopLevel(host)!;
            window.GetVisualDescendants().OfType<Sweeps.OptimizeWorkspaceView>().First().Refresh();
            Settle(window);
        }, before: host =>
        {
            host.Controller.EnterSweeps();
            host.Controller.Sweeps.SetSubTab(Sweeps.SweepSubTab.Optimize);
        });
        Analysis("InputError", (host, _) =>
        {
            Need<TextBox>(host.ModelView, "SpeedInput").Text = "-5";
            Settle((Window)TopLevel.GetTopLevel(host)!);
        });

        // Ruling 319, dialogs over the section: the catalog's match count (a fixed explicit name, so Avalonia never raises it),
        // a library failure on Save, and an export into a folder that is gone.
        Window("MatchCount", rig => new CatalogDialog(InSection(rig).Controller, rig.Controller.OpenCatalog()), dialog =>
        {
            var count = Need<TextBlock>(dialog, "MatchCount");
            string before = count.Text ?? "";
            Need<TextBox>(dialog, "SearchBox").Text = "E817";
            var start = DateTime.UtcNow;
            while (count.Text == before && DateTime.UtcNow - start < TimeSpan.FromSeconds(5)) Settle(dialog);   // the count waits 300 ms
        });
        Window("SaveError", rig => new SaveSectionDialog(InSection(rig).Controller, _ => Task.FromException(new ContractError("LIB-IO"))), dialog =>
        {
            Need<TextBox>(dialog, "NameBox").Text = "Kept";
            DesktopChecks.PumpToCompletion(((SaveSectionDialog)dialog).SaveAsync(), "a failing save", TimeSpan.FromSeconds(10));
        });
        Window("FailureText", rig => new ExportDialog(ExportTests.Session(rig.Controller)), dialog =>
        {
            string gone = Path.Combine(TestTemp.NewDirectory("cfdw-e6-export"), "missing", "x.dat");
            DesktopChecks.PumpToCompletion(((ExportDialog)dialog).ExportAsync((_, _) => Task.FromResult<string?>(gone)), "an export", TimeSpan.FromSeconds(20));
        });

        // Track E7 (Ruling 319): the last 14 elements, grouped by rig.
        // The main window: the comb plate's limit, the front elevation's lock (its words go to the status line, as PlanCanvas), and
        // SavedRegion, whose dialog closes as it speaks, so its words are read from the status line (the E7 fallback, decision request).
        Shell("LiveText", host =>
        {
            var window = (Window)TopLevel.GetTopLevel(host)!;
            var larger = Need<Button>(host.ModelView.CombPlate, "LargerButton");
            for (int step = 0; step < 12 && host.Controller.CanStepScale(larger: true); step++)
            {
                larger.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                WaitIdle(host.Controller, window);
            }
            larger.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            WaitIdle(host.Controller, window);
        }, before: host => host.Controller.CombVisible = true);
        Shell("FrontElevation", host =>
        {
            var window = (Window)TopLevel.GetTopLevel(host)!;
            var root = host.Controller.CurveFor("dihedral")!.Points[0];
            host.Controller.Select(new Selection.Foil());
            var front = (ElevationView)Named(window, "FrontElevation");
            front.FocusPoint(new PointRef(root.Curve, root.Id));
            Key(front, Avalonia.Input.Key.Up);
            Settle(window);
            Require(host.Controller.Status == WorkbenchController.DihedralRootLocked, "the root nudge was not refused as locked: " + host.Controller.Status);
        }, before: host =>
        {
            // The four-view layout shows the front elevation; it takes keys once its mesh and camera exist (ElevationTests' rig).
            host.Controller.Layout = ViewLayout.Four;
            var window = (Window)TopLevel.GetTopLevel(host)!;
            var start = DateTime.UtcNow;
            while ((host.Controller.Surface is null || host.Controller.SurfaceUpdating || ((ElevationView)Named(window, "FrontElevation")).Camera is null)
                && DateTime.UtcNow - start < TimeSpan.FromSeconds(20)) Settle(window);
        }, name: "StatusText", check: "FrontElevation");
        Shell("SavedRegion", host =>
        {
            var window = (Window)TopLevel.GetTopLevel(host)!;
            host.ShowSaveDialog = async () =>
            {
                var dialog = new SaveSectionDialog(host.Controller, _ => Task.CompletedTask);
                dialog.Show(window);
                Need<TextBox>(dialog, "NameBox").Text = "Live region check";
                await dialog.SaveAsync();
                return dialog.SavedName;
            };
            DesktopChecks.PumpToCompletion(host.RunCommand("section.save-mine"), "save to My sections", TimeSpan.FromSeconds(20));
            Settle(window);
        }, before: EnterSection, name: "StatusText", check: "SavedRegion");

        // The analysis rig: the compare headline (the estimator as the second run) and an optimize run's status.
        Analysis("HeadlineText", (host, _) =>
        {
            DesktopChecks.PumpToCompletion(host.Controller.CompareWithEstimatorAsync(), "compare with the estimator", TimeSpan.FromSeconds(60));
            host.RefreshPanes();
            Settle((Window)TopLevel.GetTopLevel(host)!);
        }, before: host =>
        {
            host.AnalysisPanel.PanelTabs.SelectedItem = host.AnalysisPanel.CompareTab;
            host.AnalysisPanel.ComparePaneView.Bind(host.Controller);
        });
        Analysis("OptRunStatusText", (host, _) =>
        {
            var window = (Window)TopLevel.GetTopLevel(host)!;
            DesktopChecks.PumpToCompletion(host.Controller.Sweeps.RunSelectedOptimizationAsync(), "the optimize run", TimeSpan.FromSeconds(90));
            window.GetVisualDescendants().OfType<Sweeps.OptimizeWorkspaceView>().First().Refresh();
            Settle(window);
        }, before: host =>
        {
            var sweeps = host.Controller.Sweeps;
            host.Controller.EnterSweeps();
            sweeps.SetSubTab(Sweeps.SweepSubTab.Optimize);
            sweeps.NewOptimizationDraft();
            sweeps.OptMaxEvaluations = 4;
            sweeps.OptSeed = 42;
            sweeps.RefreshOptimizationPreview();
            Require(sweeps.QueueOptimization(), "QueueOptimization failed");
            var window = (Window)TopLevel.GetTopLevel(host)!;
            Settle(window);
            var view = window.GetVisualDescendants().OfType<Sweeps.OptimizeWorkspaceView>().First();
            view.SetPanelMode(Sweeps.OptimizePanelMode.Run);
            view.Refresh();
        });

        // The consent preview and the settings dialog over a loopback provider that holds its reply, so the busy state lasts.
        Loopback("BusyStatusText", TimeSpan.FromSeconds(4), Consent, (dialog, server) =>
        {
            _ = ((Assistant.AssistantConsentPreviewDialog)dialog).SendAsync();
            SpinUntilRequest(dialog, server);
        });
        Loopback("VerdictBannerText", TimeSpan.FromSeconds(4), Consent, (dialog, server) =>
        {
            var sending = ((Assistant.AssistantConsentPreviewDialog)dialog).SendAsync();
            SpinUntilRequest(dialog, server);
            Need<Button>(dialog, "CancelButton").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            DesktopChecks.PumpToCompletion(sending, "the cancelled send", TimeSpan.FromSeconds(20));
            Settle(dialog);
        });
        Loopback("OpOutcomeSummaryText", TimeSpan.Zero, Consent, (dialog, _) =>
        {
            DesktopChecks.PumpToCompletion(((Assistant.AssistantConsentPreviewDialog)dialog).SendAsync(), "the send", TimeSpan.FromSeconds(20));
            Settle(dialog);
        }, fixture: "cad-edit-one-op-refused.json");
        Loopback("EvalBusyStatusText", TimeSpan.FromSeconds(4), (controller, _) => new Assistant.AssistantSettingsDialog(controller.Assistant), (dialog, server) =>
        {
            _ = ((Assistant.AssistantSettingsDialog)dialog).RunEvaluationNowAsync();
            SpinUntilRequest(dialog, server);
        });

        // The export dialog: a mesh that does not close, a large mesh's write (the dialog closes when it is written, so the reader
        // listens on the desktop), and a foil that is not accepted (the dialog opens blocked: the reader hears it open).
        Window("ClosureText", rig => new ExportDialog(new ExportSession(rig.Controller.ExportSnapshot()!, (_, _, _, _, _, _) => throw new ContractError("EXPORT-NOT-CLOSED"))), dialog =>
        {
            Need<ListBoxItem>(dialog, "StlFormatItem").IsSelected = true;
            DesktopChecks.PumpToCompletion(((ExportDialog)dialog).Preparation ?? Task.CompletedTask, "the mesh build", TimeSpan.FromSeconds(30));
            Settle(dialog);
        });
        Row("WritingText", () => GuidedDesktopStoryTests.WithRig(GuidedDesktopStoryTests.Baseline(), key: true, rig =>
        {
            var session = ExportTests.Session(rig.Controller);
            session.Set(format: ExportFormat.Stl, preset: StlPreset.Fine);
            DesktopChecks.PumpToCompletion(session.PrepareAsync(), "the fine mesh", TimeSpan.FromSeconds(60));
            Require(session.Stl!.Triangles > ExportSession.ProgressTriangles, $"the mesh has {session.Stl.Triangles} triangles, too few for the progress band");
            var dialog = new ExportDialog(session);
            dialog.Show(rig.Window);
            string target = Path.Combine(TestTemp.NewDirectory("cfdw-e7-export"), "wing.stl");
            try
            {
                Settle(dialog);
                RequireReaches(rig.Window, "WritingText", () => Need<Control>(dialog, "WritingText"), () =>
                {
                    DesktopChecks.PumpToCompletion(dialog.ExportAsync((_, _) => Task.FromResult<string?>(target)), "the write", TimeSpan.FromSeconds(30));
                    Settle(rig.Window);
                }, onDesktop: true);
            }
            finally { dialog.Close(); }
        }));
        Row("BlockedText", () => GuidedDesktopStoryTests.WithRig(GuidedDesktopStoryTests.Baseline(), key: true, rig =>
        {
            ExportDialog? dialog = null;
            try
            {
                RequireReaches(rig.Window, "BlockedText", () => Need<Control>(dialog!, "BlockedText"), () =>
                {
                    dialog = new ExportDialog(new ExportSession(rig.Controller.ExportSnapshot()! with { Geometry = GeometryStatus.NotAssessed }));
                    dialog.Show(rig.Window);
                    Settle(dialog);
                }, onDesktop: true);
            }
            finally { dialog?.Close(); }
        }));

        // The main window over a OneDrive project (opened read-only), and the save-blocked dialog's refusal after Clear.
        Row("ReadOnlyNotice", () =>
        {
            var (folder, path) = ControllerShellOneDriveTests.Fixture();
            ControllerShellOneDriveTests.WithOneDrive(folder, () =>
            {
                var (window, host, _) = ControllerShellOneDriveTests.Show(ControllerShellOneDriveTests.Hooks());
                try
                {
                    Settle(window);
                    RequireReaches(window, "ReadOnlyNotice", () => Named(window, "ReadOnlyNotice"), () =>
                    {
                        DesktopChecks.PumpToCompletion(host.OpenFileAsync(path), "open the OneDrive project", TimeSpan.FromSeconds(30));
                        Settle(window);
                    });
                }
                finally { window.Close(); }
            });
        });
        Row("SaveBlockedMessage", () =>
        {
            Task<ClearResult>? clearing = null;
            var dialog = new SaveBlockedDialog(() => clearing = Task.FromResult(new ClearResult(ClearOutcome.InUse, "DOC-CONFLICT", 0)));
            try
            {
                dialog.Show();
                Settle(dialog);
                Button Labeled(string label) => dialog.GetVisualDescendants().OfType<Button>().Single(b => (string?)b.Content == label);
                RequireReaches(dialog, "SaveBlockedMessage", () => Named(dialog, "SaveBlockedMessage"), () =>
                {
                    Labeled("Clear unfinished save…").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    Settle(dialog);
                    Labeled("Clear unfinished save").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    DesktopChecks.PumpToCompletion(clearing ?? Task.CompletedTask, "the clear", TimeSpan.FromSeconds(10));
                    Settle(dialog);
                });
            }
            finally { dialog.Close(); }
        });

        Window("EndpointErrorText", rig => new Assistant.AssistantSettingsDialog(rig.Controller.Assistant),
            dialog => Need<TextBox>(dialog, "EndpointUrlBox").Text = "http://localhost.evil.com");
        Window("KeyFeedbackText", rig => new Assistant.AssistantSettingsDialog(rig.Controller.Assistant),
            dialog => Need<Button>(dialog, "RemoveKeyButton").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)));
        Window("FindSentence", rig => new Analysis.FindAlphaDialog(rig.Controller, 5.14, _ => { }),
            dialog => DesktopChecks.PumpToCompletion(((Analysis.FindAlphaDialog)dialog).FindAsync(), "an empty Find", TimeSpan.FromSeconds(10)));
        Window("FindSentence", rig => new Analysis.FindAlphaDialog(rig.Controller, 5.14, _ => { }),
            dialog => DesktopChecks.PumpToCompletion(((Analysis.FindAlphaDialog)dialog).FindAsync(), "an empty Find", TimeSpan.FromSeconds(10)),
            check: "FindSentence_WalkFirst", walkFirst: WalkFirstWhy);
    }

    // An element of the shell in Analysis, over the example evaluated once by a method a row can make fail (the analysis area).
    private static void Analysis(string element, Action<Shell.ShellHost, AnalysisPanelTests.FlakyMethod> trigger, string? check = null,
        Action<Shell.ShellHost>? before = null) =>
        DesktopChecks.Check(Prefix + (check ?? element), () =>
        {
            var method = new AnalysisPanelTests.FlakyMethod(new ProductWingMethod(
                Settings.Default with { NSpanPerHalf = 4, NChord = 1, SectionEtas = null, SectionXs = null }));
            using var controller = new WorkbenchController(analysisMethod: method);
            DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open the example", TimeSpan.FromSeconds(30));
            if (!controller.IsAnalysis) controller.ToggleAnalysis();
            var host = new Shell.ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800, RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light };
            try
            {
                window.Show();
                EvaluateAt(host, 2);
                before?.Invoke(host);
                Settle(window);
                RequireReaches(window, element, () => Named(window, element), () => trigger(host, method));
            }
            finally
            {
                window.Close();
            }
        });

    // Section mode on the first station, in the Precision workspace (the points pane), as PointsPaneTests' rig does.
    private static void EnterSection(Shell.ShellHost host)
    {
        host.ApplyWorkspace(CfdWorkbench.Persistence.WorkspaceId.Precision);
        DesktopChecks.PumpToCompletion(host.Controller.EnterSectionAsync(0, EntryOrigin.Properties), "enter the section", TimeSpan.FromSeconds(20));
        var window = (Window)TopLevel.GetTopLevel(host)!;
        var start = DateTime.UtcNow;
        while (host.Controller.Section is { } mode && mode.Draft.StepCount > 0 && mode.Assessment is null && DateTime.UtcNow - start < TimeSpan.FromSeconds(8))
            Dispatcher.UIThread.RunJobs();
        Settle(window);
    }

    private static GuidedDesktopStoryTests.Rig InSection(GuidedDesktopStoryTests.Rig rig)
    {
        DesktopChecks.PumpToCompletion(rig.Controller.EnterSectionAsync(0, EntryOrigin.Palette), "enter the section", TimeSpan.FromSeconds(20));
        rig.Settle();
        return rig;
    }

    private static string RepoRoot([System.Runtime.CompilerServices.CallerFilePath] string self = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, "..", ".."));

    private static void EvaluateAt(Shell.ShellHost host, double alpha)
    {
        var task = host.Controller.EvaluateAnalysisAsync(OperatingPoints.Custom(5.14, alpha, null), host.Controller.AnalysisWater);
        DesktopChecks.PumpToCompletion(task, "evaluate", TimeSpan.FromSeconds(60));
        host.RefreshPanes();
        Settle((Window)TopLevel.GetTopLevel(host)!);
    }

    // An element of the main window, over the example foil in CAD.
    private static void Shell(string element, Action<Shell.ShellHost> trigger, Action<Shell.ShellHost>? before = null, string? name = null,
        bool open = true, string? check = null, string? mustBe = null, string? walkFirst = null) =>
        DesktopChecks.Check(Prefix + (check ?? element), () =>
        {
            var window = new MainWindow(null) { Width = 1280, Height = 800, RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light };
            try
            {
                window.Show();
                Settle(window);
                var host = (Shell.ShellHost)window.Content!;
                if (open) DesktopChecks.PumpToCompletion(host.Controller.OpenExampleAsync(), "open the example", TimeSpan.FromSeconds(30));
                if (open) host.Controller.EnterCad();
                before?.Invoke(host);
                Settle(window);
                RequireReaches(window, name ?? element, () => Named(window, name ?? element), () => trigger(host), mustBe: mustBe, walkFirst: walkFirst);
            }
            finally
            {
                window.Close();
            }
        });

    // An element of a dialog the rig's window owns (the rig keeps the assistant's settings and key out of the user's profile).
    private static void Window(string element, Func<GuidedDesktopStoryTests.Rig, Window> open, Action<Window> trigger, string? check = null,
        string? walkFirst = null) =>
        DesktopChecks.Check(Prefix + (check ?? element), () => GuidedDesktopStoryTests.WithRig(GuidedDesktopStoryTests.Baseline(), key: true, rig =>
        {
            var dialog = open(rig);
            try
            {
                dialog.Show(rig.Window);
                Settle(dialog);
                RequireReaches(dialog, element, () => Named(dialog, element), () => trigger(dialog), walkFirst: walkFirst);
            }
            finally
            {
                dialog.Close();
            }
        }));

    // A row with its own rig; tools/check-live-regions.py reads the element from the first argument.
    private static void Row(string element, Action body) => DesktopChecks.Check(Prefix + element, body);

    // A dialog over the example foil whose assistant talks to a loopback provider that holds its reply for `delay` (a pinned CAD
    // edit reply, as the sidebar's consent flow uses), with a key and a prior v2 receipt, so proposals are enabled.
    private static void Loopback(string element, TimeSpan delay, Func<WorkbenchController, Window, Window> open,
        Action<Window, CfdWorkbench.Tests.Shared.LoopbackServer> trigger, string fixture = "cad-edit-all-ops-apply.json") =>
        DesktopChecks.Check(Prefix + element, () =>
        {
            using var controller = new WorkbenchController();
            var host = new Shell.ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800, RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light };
            try
            {
                window.Show();
                Settle(window);
                DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open the example", TimeSpan.FromSeconds(30));
                string baseId = controller.Inspection!.Authored.Binding.AcceptedId!;
                string eta = AssistantApplyHonestTests.MovablePoint(controller.CurveFor("trailing")!).Eta.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                using var server = CfdWorkbench.Tests.Shared.LoopbackServer.Pinned(CfdWorkbench.Tests.Shared.LoopbackReply.AnthropicText(
                    GuidedSidebarDesktopTests.PinnedReply(fixture, baseId, eta), inputTokens: 110, outputTokens: 90) with { Delay = delay });
                DesktopChecks.PumpToCompletion(controller.Assistant.SaveSettingsAsync(CfdWorkbench.Core.Assistant.AssistantSettings.CreateDefault() with
                {
                    ProviderKind = CfdWorkbench.Core.Assistant.AssistantProviderKind.Anthropic,
                    EndpointUrl = server.BaseUrl,
                    ModelId = "claude-loopback-test"
                }), "save the settings", TimeSpan.FromSeconds(10));
                Require(controller.Assistant.SaveKey(CfdWorkbench.Core.Assistant.AssistantProviderKind.Anthropic, "sk-ant-track-e7-loopback").Succeeded, "saving the key failed");
                Require(GuidedDesktopStoryTests.SeedPriorV2Receipt(controller.Assistant).ProposalsEnabled, "the prior v2 receipt did not enable proposals");
                var dialog = open(controller, window);
                try
                {
                    dialog.Show(window);
                    Settle(dialog);
                    RequireReaches(dialog, element, () => Named(dialog, element), () => trigger(dialog, server));
                }
                finally
                {
                    dialog.Close();
                    Settle(window);
                }
            }
            finally
            {
                window.Close();
            }
        });

    // The consent preview the sidebar opens for a CAD prompt: the component prepares it and plans its edit, as the sidebar does.
    private static Window Consent(WorkbenchController controller, Window owner)
    {
        var component = controller.AssistantComponent;
        var preparation = component.PrepareCadPreviewAsync("Make the tip rounder");
        DesktopChecks.PumpToCompletion(preparation, "prepare the preview", TimeSpan.FromSeconds(20));
        var prepared = preparation.Result;
        Require(prepared.Preview.Allowed, "the preview was not allowed: " + prepared.Preview.Message);
        return new Assistant.AssistantConsentPreviewDialog(component.Hub, prepared.Preview.Prepared!, prepared.ValidationInput!,
            currentAcceptedIdProvider: () => component.CurrentAcceptedId, planGeometryEdit: component.PreviewGeometryEdit);
    }

    // The request is in flight: the loopback holds its reply, so the busy state is on screen.
    private static void SpinUntilRequest(Window dialog, CfdWorkbench.Tests.Shared.LoopbackServer server)
    {
        var start = DateTime.UtcNow;
        while (server.RequestCount < 1 && DateTime.UtcNow - start < TimeSpan.FromSeconds(10)) Settle(dialog);
        Require(server.RequestCount >= 1, "the loopback provider received no request");
        Settle(dialog);
    }

    // The live element with this name (a name can repeat: ComparePane has a StatusText that is not live).
    private static Control Named(Window window, string name)
    {
        var named = window.GetVisualDescendants().OfType<Control>().Where(c => c.Name == name).ToList();
        return named.FirstOrDefault(c => AutomationProperties.GetLiveSetting(c) != AutomationLiveSetting.Off) ?? named.FirstOrDefault()
            ?? throw new InvalidOperationException($"no element named {name}");
    }

    // An Ask, then the user focuses the CAD rail: during the wait (answerFirst false) or after the answer arrived (true).
    private static void AskThenRail(string check, string fixture, bool answerFirst, string mustBe) =>
        DesktopChecks.Check(Prefix + check, () => GuidedDesktopStoryTests.WithRig(GuidedDesktopStoryTests.Baseline(), key: true, rig =>
        {
            rig.MintV3ThroughSettings();
            rig.OpenSidebar();
            rig.SelectTab("AskTab");
            rig.Settle();
            var rail = (Button)Named(rig.Window, "RailCadButton");
            var answer = Need<Control>(rig.Sidebar, "AskAnswerText");
            RequireReaches(rig.Window, "AskAnswerText", () => answer, () =>
            {
                rig.Ask("Why is my takeoff speed what it is?", fixture);
                GuidedDesktopStoryTests.Click(rig, Need<Button>(rig.Sidebar, "GuidedSendButton"));
                if (answerFirst) rig.PumpGuided();
                Require(answer.IsVisible == answerFirst, answerFirst ? "the answer did not arrive" : "the answer arrived before the user moved");
                if (!answerFirst) rail.Focus();   // the user leaves during the wait
                rig.PumpGuided();
            }, mustBe: mustBe);
            if (answerFirst) rail.Focus();   // the user moves on after the reader read the answer (E6 review Major 3)
            rig.PumpGuided();
            Require(rail.IsFocused, $"focus is not on {rail.Name}, where the user moved it");
            string help = AutomationProperties.GetHelpText(answer) ?? "";
            string citations = Need<TextBlock>(rig.Sidebar, "AskCitationsText").Text ?? "";
            Require(citations.Length > 0 && help.Contains(citations, StringComparison.Ordinal),
                $"the answer's help text '{help}' leaves out its citations '{citations}'");
        }));

    private static void ShownState(GuidedDesktopStoryTests.Rig rig)
    {
        rig.SelectTab("AskTab");
        Need<Control>(rig.Sidebar, "GuidedStateCard").IsVisible = true;
        Need<TextBlock>(rig.Sidebar, "GuidedStateText").Text = "Live region check: the state before.";
    }

    private static (TextBlock Text, Panel Parent, int Index) Detachable(GuidedDesktopStoryTests.Rig rig)
    {
        var text = Need<TextBlock>(rig.Sidebar, "GuidedStateText");
        var parent = text.Parent as Panel ?? throw new InvalidOperationException("GuidedStateText is not in a panel");
        return (text, parent, parent.Children.IndexOf(text));
    }

    private static void CfdCheckFocusAway(string element, string? mustBe = null) =>
        DesktopChecks.Check(Prefix + (mustBe == "notification" ? "Cold_" : "") + element, () => GuidedCfdCheckUiaTests.WithCheckRunning((window, sidebar, end) =>
        {
            var away = (Control)Named(window, "PlanCanvas");
            away.Focus();
            Settle(window);
            Require(away.IsFocused, "the plan view did not take focus, so the row does not test focus away from the step");
            RequireReaches(window, element, () => Need<Control>(sidebar, element), end, mustBe: mustBe);
        }));

    private static void GoalTyped(GuidedDesktopStoryTests.Rig rig)
    {
        rig.SelectTab("GuideTab");
        Need<TextBox>(rig.Sidebar, "GoalBox").Text = "A 90 kg advanced wingfoil-surf rider, span under 950 mm";
    }

    // A guided-sidebar element: the rig mints the receipt through the settings dialog and opens the sidebar first.
    private static void Guided(string element, Action<GuidedDesktopStoryTests.Rig> trigger, Action<GuidedDesktopStoryTests.Rig>? before = null,
        byte[]? foil = null, string? check = null, string? mustBe = null, string? walkFirst = null) =>
        DesktopChecks.Check(Prefix + (check ?? element), () => GuidedDesktopStoryTests.WithRig(foil ?? GuidedDesktopStoryTests.Baseline(), key: true, rig =>
        {
            rig.MintV3ThroughSettings();
            rig.OpenSidebar();
            before?.Invoke(rig);
            rig.Settle();
            RequireReaches(rig.Window, element, () => Need<Control>(rig.Sidebar, element), () => trigger(rig), mustBe: mustBe, walkFirst: walkFirst);
        }));

    /// <summary>
    /// The out-of-process reading for one element of <paramref name="window"/>: listen while <paramref name="trigger"/> runs, print
    /// the inventory row, and fail unless the element's words reached the other process. The listener is cold by default (Ruling
    /// 324): it holds only the window element (or, <paramref name="onDesktop"/>, the desktop root) and walks nothing, as a screen
    /// reader that has the window. <paramref name="walkFirst"/>, the reason, makes it walk the window first, so every node a walk
    /// makes exists: only the double-read rows do, and their verdict says "walk-first:", never a claim that a real reader heard it.
    /// </summary>
    internal static void RequireReaches(Window window, string element, Func<Control> target, Action trigger, string? mustBe = null,
        bool onDesktop = false, string? walkFirst = null)
    {
        // Measurement: CFD_LIVE_REGION_ALL_WALK_FIRST=1 runs every row walk-first, so each also proves Avalonia's own events and no
        // double read with a node in place (the default before Ruling 324).
        walkFirst ??= Environment.GetEnvironmentVariable(AllWalkFirstVariable) == "1" ? AllWalkFirstVariable : null;
        bool cold = walkFirst is null;
        Settle(window);
        IntPtr hwnd = window.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("the window has no HWND");
        // The barrier: words the reader must receive after the flow, so it stops only when every earlier event is in. Walk-first: a
        // live text whose node the walk made. Cold: a notification from the window's root, the path the product uses (no node can
        // exist for a text in a cold reader). Track E7: the ring's silent FeedbackText was a reader stopped early.
        var barrier = new TextBlock { Name = BarrierName, Width = 1, Height = 1, Opacity = 0, IsHitTestVisible = false };
        AutomationProperties.SetLiveSetting(barrier, AutomationLiveSetting.Polite);
        var layer = Avalonia.Controls.Primitives.OverlayLayer.GetOverlayLayer(window) ?? throw new InvalidOperationException("the window has no overlay layer");
        if (!cold) layer.Children.Add(barrier);
        Settle(window);
        // A dialog that opens or closes during the flow is heard on the desktop; the reader was using this window, so it walks it
        // first (its barrier needs a node). A cold one does not.
        if (onDesktop && !cold) UiaCurrentStateTests.ReadOutOfProcess(hwnd);
        var (events, subscriptions, readerPid) = UiaCurrentStateTests.ListenOutOfProcess(onDesktop ? IntPtr.Zero : hwnd, trigger, () => Settle(window), () =>
        {
            string token = "Barrier" + Guid.NewGuid().ToString("N");
            if (cold) CfdWorkbench.Desktop.Shell.UiaNotification.Raise(window, token, CfdWorkbench.Desktop.Shell.UiaNotification.Processing.All, BarrierName);
            else barrier.Text = token;
            Settle(window);
            return token;
        }, cold: cold);
        layer.Children.Remove(barrier);
        events = events.Where(e => !e.Name.Contains("Barrier", StringComparison.Ordinal) && e.AutomationId != BarrierName).ToList();
        Require(readerPid != Environment.ProcessId, "the UIA listener ran in the app's own process");
        Require(subscriptions.All(s => s.EndsWith("0x00000000", StringComparison.Ordinal)), "a UIA subscription failed: " + string.Join("; ", subscriptions));
        string message = MessageOf(target());
        bool focusedAtEnd = events.Any(e => e.EventId == UiaCurrentStateTests.FocusAtStopId && e.AutomationId == element);
        var (verdict, own, notified, focused) = Verdict(events, element, message, focusedAtEnd);
        string reading = cold || verdict == "silent" ? verdict : "walk-first:" + verdict;
        int names = events.Count(e => e.EventId == UiaCurrentStateTests.NamePropertyId && e.AutomationId == element);
        var notes = events.Where(e => e.EventId == UiaCurrentStateTests.NotificationEventId).ToList();
        Console.WriteLine($"INFO live-region\t{element}\tlistener={(cold ? onDesktop ? "cold-desktop" : "cold" : $"walk-first\twhy='{walkFirst}'")}\tLiveRegionChanged={own}\tnotification={notified}\t" +
            $"Name={names}\tfocus={focused}\t{reading}\t'{message}'\tlate={events.Count(e => e.Late)}\t" +
            $"notifications [{string.Join("; ", notes.Select(e => $"'{e.Name}' kind={e.Kind} processing={e.Processing} activity={e.Activity} root={e.SenderWindow == hwnd.ToInt64()}"))}]\t" +
            $"events [{string.Join("; ", events.Select(e => $"{e.EventId} {e.AutomationId}" + $" @{e.Milliseconds}{(e.Late ? " late" : "")}"))}]");
        Require(message.Length > 0, $"the flow left {element} without words, so it proves nothing");
        Require(mustBe is null || verdict == mustBe, $"{element} reached the {(cold ? "cold" : "walk-first")} reader by {verdict}, not by {mustBe}");
        // A text Avalonia raised and the announcer echoed is read twice (a Minor, and the sign that the node probe went blind).
        Require(own == 0 || notified == 0, $"{element} was read twice: {own} LiveRegionChanged of its own and {notified} notifications");
        Require(verdict != "silent",
            $"out of process, {element} raised no LiveRegionChanged, no notification carried '{message}', and it does not hold keyboard focus");
    }

    /// <summary>
    /// How the reader heard <paramref name="element"/>'s <paramref name="message"/>: "announces" (its own LiveRegionChanged),
    /// "notification" (a Notification event carried the words), "focus", or "silent". Pure, so the rules have their own check.
    /// </summary>
    internal static (string Verdict, int Own, int Notified, bool Focused) Verdict(IReadOnlyList<UiaCurrentStateTests.ReadEvent> events,
        string element, string message, bool focusedAtEnd)
    {
        // Focus reads the text only while it stays: the last focus move the reader saw is to the text, or the text holds focus at the
        // end (a move to an element with no AutomationId is not seen; E6 review Major 3).
        bool focused = focusedAtEnd || events.LastOrDefault(e => e.EventId == UiaCurrentStateTests.FocusChangedEventId && e.AutomationId.Length > 0)?.AutomationId == element;
        // The reader speaks the words the event carries, so an event counts only with this message (Major 2).
        bool Says(UiaCurrentStateTests.ReadEvent e) => Fold(e.Name).Contains(Fold(message), StringComparison.Ordinal);
        int own = events.Count(e => e.EventId == UiaCurrentStateTests.LiveRegionChangedEventId && e.AutomationId == element && Says(e));
        var notes = events.Where(e => e.EventId == UiaCurrentStateTests.NotificationEventId).ToList();
        // Ruling 324 (track E10): a reader keeps only the newest notification of one activityId when the newer one's processing is
        // ImportantMostRecent, MostRecent or CurrentThenMostRecent (NotificationProcessing, uiautomationcore.h), so a notification a
        // later one of the same activityId superseded is not heard.
        bool Superseded(int index) => notes[index].Activity.Length > 0 && notes.Skip(index + 1)
            .Any(later => later.Activity == notes[index].Activity && later.Processing is 1 or 3 or 4);
        int notified = notes.Where((e, index) => Says(e) && !Superseded(index)).Count();
        string verdict = own > 0 ? "announces" : notified > 0 ? "notification" : focused ? "focus" : "silent";
        return (verdict, own, notified, focused);
    }

    // E6 review Majors 2 and 3 (track E7): the rules a verdict must keep, on events the reader could receive.
    private static void VerdictRules()
    {
        const int Live = UiaCurrentStateTests.LiveRegionChangedEventId, Focus = UiaCurrentStateTests.FocusChangedEventId;
        UiaCurrentStateTests.ReadEvent E(int id, string automationId, string name = "") => new(id, automationId, name);
        // Major 2: the element's own event says other words (an earlier text), so the reader did not hear this message.
        var stale = Verdict([E(Live, "StatusText", "Opening the file.")], "StatusText", "The open failed.", focusedAtEnd: false);
        Require(stale.Verdict == "silent", $"an own LiveRegionChanged with other words counts as heard ({stale.Verdict})");
        var said = Verdict([E(Live, "StatusText", "The open failed.")], "StatusText", "The open failed.", focusedAtEnd: false);
        Require(said.Verdict == "announces", $"an own LiveRegionChanged with the words is not heard ({said.Verdict})");
        // Major 3: focus that moved on at once; the reader stops reading the text at the next focus change.
        var passed = Verdict([E(Focus, "AskAnswerText"), E(Focus, "RailCadButton")], "AskAnswerText", "The answer.", focusedAtEnd: false);
        Require(passed.Verdict == "silent", $"focus that moved on at once counts as heard ({passed.Verdict})");
        var stayed = Verdict([E(Focus, "GuidedSendButton"), E(Focus, "AskAnswerText")], "AskAnswerText", "The answer.", focusedAtEnd: false);
        Require(stayed.Verdict == "focus", $"focus that stayed on the text is not heard ({stayed.Verdict})");
        // Ruling 323: a notification counts only with the element's words (its sender is the window, never the element).
        const int Note = UiaCurrentStateTests.NotificationEventId;
        var noted = Verdict([E(Note, "", "Live region check: the open failed.")], "AlertBand", "Live region check: the open failed.", focusedAtEnd: false);
        Require(noted.Verdict == "notification", $"a notification with the words is not heard ({noted.Verdict})");
        var other = Verdict([E(Note, "", "Opening the file.")], "AlertBand", "Live region check: the open failed.", focusedAtEnd: false);
        Require(other.Verdict == "silent", $"a notification with other words counts as heard ({other.Verdict})");
        // Ruling 324 (track E10): a Polite line after an Assertive alert under the same activityId supersedes it; under its own it does not.
        UiaCurrentStateTests.ReadEvent N(string words, int processing, string activity) => new(Note, "", words, Processing: processing, Activity: activity);
        const string Alert = "Live region check: the open failed.", Line = "Live region check: the strip reports.";
        var dropped = Verdict([N(Alert, 1, "CfdWorkbench.LiveRegion"), N(Line, 3, "CfdWorkbench.LiveRegion")], "AlertBand", Alert, focusedAtEnd: false);
        Require(dropped.Verdict == "silent", $"an alert a later notification of the same activityId superseded counts as heard ({dropped.Verdict})");
        var kept = Verdict([N(Alert, 1, "CfdWorkbench.LiveRegion.AlertBand"), N(Line, 3, "CfdWorkbench.LiveRegion.StatusText")], "AlertBand", Alert, focusedAtEnd: false);
        Require(kept.Verdict == "notification", $"an alert followed by another region's line is not heard ({kept.Verdict})");
        var queued = Verdict([N(Alert, 2, "CfdWorkbench.LiveRegion"), N(Line, 2, "CfdWorkbench.LiveRegion")], "AlertBand", Alert, focusedAtEnd: false);
        Require(queued.Verdict == "notification", $"processing All keeps every notification, yet the alert is not heard ({queued.Verdict})");
    }

    // The element's words as a screen reader should hear them: its text, else its shown texts outside buttons, else its name.
    private static string MessageOf(Control control) => CfdWorkbench.Desktop.Shell.LiveRegionAnnouncer.MessageOf(control);

    // The reader prints through a console code page, so a dash or a superscript can come back changed: compare letters and digits.
    private static string Fold(string text) => new(text.Where(char.IsAsciiLetterOrDigit).ToArray());

    internal static void Settle(Window window)
    {
        for (int i = 0; i < 8; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Thread.Sleep(20);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}

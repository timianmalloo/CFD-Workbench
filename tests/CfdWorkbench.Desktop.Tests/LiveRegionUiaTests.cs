using CfdWorkbench.Analysis;
using CfdWorkbench.Core;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Ruling 318 (W4 track E5): every Desktop element that sets <c>AutomationProperties.LiveSetting</c> reaches a screen reader, read
/// OUT of process. For each element the reader walks the window (as a running screen reader has), subscribes to LiveRegionChanged,
/// Notification and Name on the window, and the real flow that changes the element's text runs. The check passes when the reader
/// received a LiveRegionChanged from the element, or from the window's announcer carrying the element's words, or when the element
/// holds keyboard focus. Each check prints one <c>INFO live-region</c> row: the inventory in <c>docs/proof/w4-live-region-sweep</c>.
/// <c>tools/check-live-regions.py</c> fails a LiveSetting use whose element has no <c>UiaOutOfProcess_LiveRegion_&lt;name&gt;</c>
/// check here. Registered from <c>--uia-probe</c>; select with <c>CFD_TEST_ONLY=UiaOutOfProcess_LiveRegion_</c>.
/// </summary>
public static class LiveRegionUiaTests
{
    private const string Prefix = "UiaOutOfProcess_LiveRegion_";
    private const string Announcer = "LiveRegionAnnouncer";
    private const string BarrierName = "UiaListenBarrier";

    public static void Run()
    {
        Guided("FeedbackText", rig => rig.ApplyEdit("Make the tip rounder", "edit-rounder-tip.json"));
        Guided("GuidedRefusalText", rig => rig.PreviewEdit("Make the leading tip corner 95 mm", "edit-corner-95.json", mint: false));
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
        // E5 Major 1: a text that changed while shown, whose card hid before the announcer's pass (ShowState then HideState in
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
        // The Ask answer when the user left the sidebar during the wait: focus stays put, the announcer reads the answer. The reply
        // is held 2.5 s so the move is inside the wait on every run (the owner's join measured the race when it was not).
        AskThenRail("AskAnswerText_FocusMovedAway", "qa-grounded-slow.json", answerFirst: false, mustBe: "announcer");
        // The answer arrives while the user is still in the sidebar: it takes focus, so focus reads it, and the user moves on after.
        AskThenRail("AskAnswerText_AnswerThenMove", "qa-grounded.json", answerFirst: true, mustBe: "focus");

        Shell("StatusText", host => host.Report(new StatusReport("Live region check: the strip reports.")));
        Shell("AlertBand", host => host.ModelView.ShowAlertBand("Live region check: the open failed."));
        // E5 Major 2: a reader that subscribed and has walked nothing (no node below the window) still hears both remedies.
        Shell("AlertBand", host => host.ModelView.ShowAlertBand("Live region check: the open failed."), check: "AlertBand_ColdReader", walkFirst: false);
        Shell("StatusText", host => host.Report(new StatusReport("Live region check: the strip reports.")), check: "StatusText_ColdReader", walkFirst: false);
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

        Window("EndpointErrorText", rig => new Assistant.AssistantSettingsDialog(rig.Controller.Assistant),
            dialog => Need<TextBox>(dialog, "EndpointUrlBox").Text = "http://localhost.evil.com");
        Window("KeyFeedbackText", rig => new Assistant.AssistantSettingsDialog(rig.Controller.Assistant),
            dialog => Need<Button>(dialog, "RemoveKeyButton").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)));
        Window("FindSentence", rig => new Analysis.FindAlphaDialog(rig.Controller, 5.14, _ => { }),
            dialog => DesktopChecks.PumpToCompletion(((Analysis.FindAlphaDialog)dialog).FindAsync(), "an empty Find", TimeSpan.FromSeconds(10)));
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
        bool open = true, string? check = null, bool walkFirst = true) =>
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
                RequireReaches(window, name ?? element, () => Named(window, name ?? element), () => trigger(host), walkFirst: walkFirst);
            }
            finally
            {
                window.Close();
            }
        });

    // An element of a dialog the rig's window owns (the rig keeps the assistant's settings and key out of the user's profile).
    private static void Window(string element, Func<GuidedDesktopStoryTests.Rig, Window> open, Action<Window> trigger) =>
        DesktopChecks.Check(Prefix + element, () => GuidedDesktopStoryTests.WithRig(GuidedDesktopStoryTests.Baseline(), key: true, rig =>
        {
            var dialog = open(rig);
            try
            {
                dialog.Show(rig.Window);
                Settle(dialog);
                RequireReaches(dialog, element, () => Named(dialog, element), () => trigger(dialog));
            }
            finally
            {
                dialog.Close();
            }
        }));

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
                rail.Focus();
                rig.PumpGuided();
            }, mustBe: mustBe);
            Require(rail.IsFocused, $"focus is not on {rail.Name}, where the user moved it");
            string help = AutomationProperties.GetHelpText(answer) ?? "";
            string citations = Need<TextBlock>(rig.Sidebar, "AskCitationsText").Text ?? "";
            Require(citations.Length > 0 && help.Contains(citations, StringComparison.Ordinal),
                $"the answer's help text '{help}' leaves out its citations '{citations}'");
        }));

    private static void GoalTyped(GuidedDesktopStoryTests.Rig rig)
    {
        rig.SelectTab("GuideTab");
        Need<TextBox>(rig.Sidebar, "GoalBox").Text = "A 90 kg advanced wingfoil-surf rider, span under 950 mm";
    }

    // A guided-sidebar element: the rig mints the receipt through the settings dialog and opens the sidebar first.
    private static void Guided(string element, Action<GuidedDesktopStoryTests.Rig> trigger, Action<GuidedDesktopStoryTests.Rig>? before = null,
        byte[]? foil = null, string? check = null) =>
        DesktopChecks.Check(Prefix + (check ?? element), () => GuidedDesktopStoryTests.WithRig(foil ?? GuidedDesktopStoryTests.Baseline(), key: true, rig =>
        {
            rig.MintV3ThroughSettings();
            rig.OpenSidebar();
            before?.Invoke(rig);
            rig.Settle();
            RequireReaches(rig.Window, element, () => Need<Control>(rig.Sidebar, element), () => trigger(rig));
        }));

    /// <summary>
    /// The out-of-process reading for one element of <paramref name="window"/>: walk, listen while <paramref name="trigger"/> runs,
    /// print the inventory row, and fail unless the element's words reached the other process.
    /// </summary>
    internal static void RequireReaches(Window window, string element, Func<Control> target, Action trigger, string? mustBe = null,
        bool walkFirst = true)
    {
        Settle(window);
        IntPtr hwnd = window.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("the window has no HWND");
        // The barrier: a live text the reader must hear after the flow, so it stops only when every earlier event is in (by its own
        // node after a walk, by the announcer for a cold reader). Track E7: the ring's silent FeedbackText was a reader stopped early.
        var barrier = new TextBlock { Name = BarrierName, Width = 1, Height = 1, Opacity = 0, IsHitTestVisible = false };
        AutomationProperties.SetLiveSetting(barrier, AutomationLiveSetting.Polite);
        var layer = Avalonia.Controls.Primitives.OverlayLayer.GetOverlayLayer(window) ?? throw new InvalidOperationException("the window has no overlay layer");
        layer.Children.Add(barrier);
        Settle(window);
        if (walkFirst)
        {
            // The nodes a screen reader has reached exist before it listens. walkFirst false is a reader that has walked nothing.
            var (_, walker) = UiaCurrentStateTests.ReadOutOfProcess(hwnd);
            Require(walker != Environment.ProcessId, "the UIA reader ran in the app's own process");
        }
        string held = "";
        var (events, subscriptions, readerPid) = UiaCurrentStateTests.ListenOutOfProcess(hwnd, trigger, () =>
        {
            Settle(window);
            held = CfdWorkbench.Desktop.Shell.LiveRegionAnnouncer.AnnouncerFor(window)?.Text ?? "";
        }, () =>
        {
            string token = "Barrier" + Guid.NewGuid().ToString("N");
            barrier.Text = token;
            Settle(window);
            return token;
        });
        layer.Children.Remove(barrier);
        events = events.Where(e => !e.Name.Contains("Barrier", StringComparison.Ordinal) && e.AutomationId != BarrierName).ToList();
        Require(readerPid != Environment.ProcessId, "the UIA listener ran in the app's own process");
        Require(subscriptions.All(s => s.EndsWith("0x00000000", StringComparison.Ordinal)), "a UIA subscription failed: " + string.Join("; ", subscriptions));
        string message = MessageOf(target());
        var (nodes, _) = UiaCurrentStateTests.ReadOutOfProcess(hwnd);
        bool focused = nodes.Any(n => n.AutomationId == element && n.HasKeyboardFocus)
            || events.Any(e => e.EventId == UiaCurrentStateTests.FocusChangedEventId && e.AutomationId == element);
        int own = events.Count(e => e.EventId == UiaCurrentStateTests.LiveRegionChangedEventId && e.AutomationId == element);
        int carried = events.Count(e => e.EventId == UiaCurrentStateTests.LiveRegionChangedEventId && e.AutomationId == Announcer && Fold(e.Name).Contains(Fold(message), StringComparison.Ordinal));
        int names = events.Count(e => e.EventId == UiaCurrentStateTests.NamePropertyId && e.AutomationId == element);
        string verdict = own > 0 ? "announces" : carried > 0 ? "announcer" : focused ? "focus" : "silent";
        Console.WriteLine($"INFO live-region\t{element}\tLiveRegionChanged={own}\tannouncer={carried}\tName={names}\tfocus={focused}\t{verdict}\t'{message}'\t" +
            $"late={events.Count(e => e.Late)}\theld='{held}'\t" +
            $"events [{string.Join("; ", events.Select(e => (e.AutomationId == Announcer ? $"{e.EventId} {Announcer} '{e.Name}'" : $"{e.EventId} {e.AutomationId}") + $" @{e.Milliseconds}{(e.Late ? " late" : "")}"))}]");
        Require(message.Length > 0, $"the flow left {element} without words, so it proves nothing");
        Require(mustBe is null || verdict == mustBe, $"{element} reached the reader by {verdict}, not by {mustBe}");
        // A text Avalonia raised and the announcer echoed is read twice (a Minor, and the sign that the node probe went blind).
        Require(own == 0 || carried == 0, $"{element} was read twice: {own} LiveRegionChanged of its own and {carried} from the announcer");
        Require(verdict != "silent",
            $"out of process, {element} raised no LiveRegionChanged, no announcer carried '{message}', and it does not hold keyboard focus");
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

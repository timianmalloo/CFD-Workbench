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
    }

    private static void GoalTyped(GuidedDesktopStoryTests.Rig rig)
    {
        rig.SelectTab("GuideTab");
        Need<TextBox>(rig.Sidebar, "GoalBox").Text = "A 90 kg advanced wingfoil-surf rider, span under 950 mm";
    }

    // A guided-sidebar element: the rig mints the receipt through the settings dialog and opens the sidebar first.
    private static void Guided(string element, Action<GuidedDesktopStoryTests.Rig> trigger, Action<GuidedDesktopStoryTests.Rig>? before = null,
        byte[]? foil = null) =>
        DesktopChecks.Check(Prefix + element, () => GuidedDesktopStoryTests.WithRig(foil ?? GuidedDesktopStoryTests.Baseline(), key: true, rig =>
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
    internal static void RequireReaches(Window window, string element, Func<Control> target, Action trigger)
    {
        Settle(window);
        IntPtr hwnd = window.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("the window has no HWND");
        var (_, walker) = UiaCurrentStateTests.ReadOutOfProcess(hwnd);   // the peers a screen reader has reached exist before it listens
        Require(walker != Environment.ProcessId, "the UIA reader ran in the app's own process");
        var (events, subscriptions, readerPid) = UiaCurrentStateTests.ListenOutOfProcess(hwnd, trigger, () => Settle(window));
        Require(readerPid != Environment.ProcessId, "the UIA listener ran in the app's own process");
        Require(subscriptions.All(s => s.EndsWith("0x00000000", StringComparison.Ordinal)), "a UIA subscription failed: " + string.Join("; ", subscriptions));
        string message = MessageOf(target());
        var (nodes, _) = UiaCurrentStateTests.ReadOutOfProcess(hwnd);
        bool focused = nodes.Any(n => n.AutomationId == element && n.HasKeyboardFocus);
        int own = events.Count(e => e.EventId == UiaCurrentStateTests.LiveRegionChangedEventId && e.AutomationId == element);
        int carried = events.Count(e => e.EventId == UiaCurrentStateTests.LiveRegionChangedEventId && e.AutomationId == Announcer && e.Name == message);
        int names = events.Count(e => e.EventId == UiaCurrentStateTests.NamePropertyId && e.AutomationId == element);
        string verdict = own > 0 ? "announces" : carried > 0 ? "announcer" : focused ? "focus" : "silent";
        Console.WriteLine($"INFO live-region\t{element}\tLiveRegionChanged={own}\tannouncer={carried}\tName={names}\tfocus={focused}\t{verdict}\t'{message}'\t" +
            $"events [{string.Join("; ", events.Select(e => $"{e.EventId} {e.AutomationId}"))}]");
        Require(message.Length > 0, $"the flow left {element} without words, so it proves nothing");
        Require(verdict != "silent",
            $"out of process, {element} raised no LiveRegionChanged, no announcer carried '{message}', and it does not hold keyboard focus");
    }

    // The element's words as a screen reader should hear them: its text, else its shown texts outside buttons, else its name.
    private static string MessageOf(Control control) => CfdWorkbench.Desktop.Shell.LiveRegionAnnouncer.MessageOf(control);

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

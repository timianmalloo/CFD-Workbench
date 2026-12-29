using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Core;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop.Tests;

// Design group-move-node-m §9 (Desktop rows), Rulings 107, 111, 116: select several points of one curve and drag, nudge or type
// a value to move them as one rigid, undoable group. Controller checks need no window (ring --controller-shell, tens of ms each);
// the pane, canvas and elevation checks open the Example foil in a window (readiness ring: 0.8-2.3 s each, over the ~500 ms a join ring may spend).
// Wording asserted: COPY-G1..G12 and design §5a as approved by Ruling 116.
public static class GroupDragTests
{
    private const string Tip = "Tip chord is at its minimum, 5 mm.";

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static WorkbenchController Example()
    {
        var controller = new WorkbenchController();
        controller.OpenExampleAsync().GetAwaiter().GetResult();
        return controller;
    }

    private static PointView At(WorkbenchController c, string curve, int index) => c.CurveFor(curve)!.Points[index];

    private static PointRef Ref(WorkbenchController c, string curve, int index) => new(curve, At(c, curve, index).Id);

    private static void Pick(WorkbenchController c, string curve, params int[] indexes) =>
        c.Select(new Selection.Points(indexes.Select(index => Ref(c, curve, index)).ToArray()));

    private static void DragTo(WorkbenchController c, double span, double aft)
    {
        c.UpdateGesture(span, aft, 50);
        c.FlushGestureFrame();
    }

    private static string Report(WorkbenchController c, string curve, params int[] indexes) =>
        string.Join(" ", indexes.Select(index => $"{At(c, curve, index).SpanMeters * 1000:F2},{At(c, curve, index).Ordinate * 1000:F2}"));

    /// <summary>
    /// The SETTLE-BEFORE-OFF-THREAD-COMMIT control (rung: automated check). In every Desktop test file, an input that can start
    /// an off-thread commit (a button click, Enter or Return, or a <c>Click</c> helper other than this file's pumping
    /// <c>Click(rig, …)</c>) reaches its next assertion only through a wait for the commit (<c>Pump</c>, <c>WaitIdle</c>,
    /// <c>TypeInto</c>, or a condition wait such as <c>PumpUntil</c>, <c>StationWait</c> or <c>SpinUntil</c>). A settle alone is
    /// accepted only with a <c>// settle-only: &lt;reason&gt;</c> note on the input or settle line. The walk ends without a site
    /// at the next member or check, so an input inside a helper body is not a site (track K3). Track N2 closed two blind spots:
    /// a menu item's click and a <c>Command.Execute</c> are inputs too, and a condition wait (a lambda) is a proxy unless its
    /// condition names the commit (<c>Gesture</c>, <c>Busy</c>, <c>WaitIdle</c>) or the line carries the note; a wait for a task
    /// still counts. Ruling 389 D3: a helper of one expression that raises an input is itself a site unless the input pattern
    /// knows its name, so a new click helper cannot hide its calls; the Studio tests' <c>pump(() => …)</c> is a condition wait.
    /// </summary>
    internal static IReadOnlyList<string> SettleOnlySites(string directory)
    {
        var input = new System.Text.RegularExpressions.Regex(
            @"(Button|MenuItem)\.ClickEvent|Key\.(Enter|Return)\b|(?<![\w.])(Click|TriggerButton|ClickSidePane)\((?!rig\b)|\bCommand!?\.Execute\(");
        // Every harness process runs the scan: a plain text look keeps the patterns off the lines that can hold no input.
        bool Input(string line) => (line.Contains("Click", StringComparison.Ordinal) || line.Contains("TriggerButton", StringComparison.Ordinal) ||
            line.Contains("Key.", StringComparison.Ordinal) || line.Contains("Command", StringComparison.Ordinal)) && input.IsMatch(line);
        var anyWait = new System.Text.RegularExpressions.Regex(
            @"\b(Pump|WaitIdle|U2WaitIdle|WaitGesture|TypeInto|WaitFor|WaitUntil|PumpUntil|PumpToCompletion|StationWait|Await|SpinUntil|pump)\(|\bClick\(rig\b|// settle-only: \S");
        var proxy = new System.Text.RegularExpressions.Regex(@"\b(Pump|pump|WaitFor|WaitUntil|PumpUntil|StationWait|SpinUntil)\([^;]*=>");
        var namesCommit = new System.Text.RegularExpressions.Regex(@"Gesture|Busy|WaitIdle|IsSubmittingCommand|IsSolveRunning|ActiveSolve\.IsCompleted|// settle-only: \S");
        var otherWait = new System.Text.RegularExpressions.Regex(@"\b(WaitIdle|U2WaitIdle|TypeInto|PumpToCompletion|Await)\(|\bClick\(rig\b");
        bool Wait(string line) => anyWait.IsMatch(line) &&
            (!proxy.IsMatch(line) || namesCommit.IsMatch(line) || otherWait.IsMatch(proxy.Replace(line, "")));
        var assertion = new System.Text.RegularExpressions.Regex(@"\bRequire\(|\bNeed\(|\bEqual\(|\bthrow new\b");
        var boundary = new System.Text.RegularExpressions.Regex(@"^\s*(private|internal|public|protected)\b|DesktopChecks\.Check\(|^\s*(static\s+)?void\s+\w+\(");
        var declaration = new System.Text.RegularExpressions.Regex(@"^\s*(private|internal|public|protected)?\s*(static\s+)?\w+\s+\w+\([^)]*\)\s*(=>|$)");
        // A helper of one expression: its name, and the body when that stands on the same line.
        var helper = new System.Text.RegularExpressions.Regex(
            @"^\s*(?:(?:private|internal|public|protected|static|async)\s+)*[\w<>?\[\], .]+?\s(\w+)(?:<\w+>)?\((?:[^()]|\([^()]*\))*\)\s*=>(.*)$");
        var sites = new List<string>();
        foreach (string path in Directory.GetFiles(directory, "*.cs").Order(StringComparer.Ordinal))
        {
            string[] lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Contains("=>", StringComparison.Ordinal) && (Input(lines[i]) || i + 1 < lines.Length && Input(lines[i + 1])) &&
                    helper.Match(lines[i]) is { Success: true } named && !lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal))
                {
                    string body = named.Groups[2].Value.Trim() is { Length: > 0 } same ? same : i + 1 < lines.Length ? lines[i + 1] : "";
                    if (Input(body) && !Wait(body) && !input.IsMatch(named.Groups[1].Value + "("))
                        sites.Add($"{Path.GetFileName(path)}:{i + 1} {named.Groups[1].Value} raises an input and the scan does not know its name");
                }
                if (!Input(lines[i]) || lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal) || Wait(lines[i]) ||
                    declaration.IsMatch(lines[i])) continue;
                int next = i + 1;
                while (next < lines.Length && !Wait(lines[next]) && !Input(lines[next]) && !assertion.IsMatch(lines[next]) &&
                    !boundary.IsMatch(lines[next])) next++;
                if (next < lines.Length && assertion.IsMatch(lines[next]) && !Wait(lines[next]) && !boundary.IsMatch(lines[next]))
                    sites.Add($"{Path.GetFileName(path)}:{i + 1} {lines[i].Trim()}");
            }
        }
        return sites;
    }

    /// <summary>The allowlist size reviewed at the track K3 join, raised at track N2 by the notes on the sites its widened scan flagged. A note added without review changes the count and fails the scan check.</summary>
    private const int ReviewedSettleOnlyNotes = 188;   // +1 ST r1b (Ruling 389 D3): StudioSolveTests side-pane pick while a run solves (the handler shows the chart before it returns); -1 wave6-t3: RunFromProductTests Metric RunButton refusal now uses WaitIdle; -1 t1-studio-ui (Ruling 359): StudioSolveTests receipt Enter went with the one-line receipt collapse (receipts are shown whole); +2 W2-S S-b: StudioSolveTests receipt Enter (expands the receipt in the handler, no commit) and Revise click (the revise is synchronous in the handler); +4 W2-R2 (FR-117): RunsFolderChoiceTests Run-button clicks in the folder-refusal and live checks (the refusal is set before the first await; the live one waits in a bounded loop), the live Cancel click (the record is awaited), and the Use the default folder click (a synchronous file delete); -1 T9 (Ruling 346): the Solver setup Restart now click went with RunOnce; +4 T8 setup refusals: RunFromProductTests Run-button clicks in the speed and runs-folder refusal checks (each refusal is set before the handler's first await); +1 T1b: RunFromProductTests retention-note Run click (waits in a bounded loop on the run's end); +2 T1 studio-loop: StudioSolveTests verdict next-action click (staging is synchronous in the handler) and point-picker chip click (it loads its flow in the handler); +2 Studio runs the solver: StudioSolveTests Stop click (the next line pumps until the solve has ended) and the Run area's refusal (set before its first await); +1 W4 track E: GuidedSidebarDesktopTests nav-button toggle (no commit); +3 W6 track R: RunFromProductTests Run-button clicks (a run control; each waits in a bounded loop or asserts on the refusal it renders); +6 wing from the app: RunFromProductTests Run, Retry, Cancel and Accept IDs clicks, each followed by a bounded wait on the run record, the refusal, the question or the first iteration

    /// <summary>Counts the settle-only notes in every Desktop test file, skipping doc comments and the scan's own regex.</summary>
    internal static int SettleOnlyNoteCount(string directory)
    {
        var note = new System.Text.RegularExpressions.Regex(@"//\s*settle-only:\s*\S");
        return Directory.GetFiles(directory, "*.cs").SelectMany(File.ReadLines)
            .Count(line => line.Contains("settle-only", StringComparison.Ordinal) && note.IsMatch(line) && !line.TrimStart().StartsWith("///", StringComparison.Ordinal) && !line.Contains("@\"", StringComparison.Ordinal));
    }

    /// <summary>The scan as every harness process runs it (<see cref="DesktopChecks.SettleGuard"/>), over the tests or a planted folder, which holds no reviewed note.</summary>
    internal static void RequireNoSettleOnlySites(string? planted)
    {
        string root = planted ?? TestsDirectory();
        var sites = SettleOnlySites(root);
        Require(sites.Count == 0, "an input reaches an assertion through a settle only (SETTLE-BEFORE-OFF-THREAD-COMMIT): " + string.Join(" | ", sites));
        int notes = SettleOnlyNoteCount(root), reviewed = planted is null ? ReviewedSettleOnlyNotes : 0;
        Require(notes == reviewed, $"{notes} settle-only notes, {reviewed} reviewed: each note silences the scan at its site, " +
            "so raise the pinned count only in a reviewed diff (docs/proof/track-k-readiness, section 9)");
    }

    private static string TestsDirectory([System.Runtime.CompilerServices.CallerFilePath] string self = "") => Path.GetDirectoryName(self)!;

    public static void RunController()
    {
        DesktopChecks.Check("SettleWait_SourceScan_NamesOneLineHelpers", () =>
        {
            string root = TestTemp.NewDirectory("cfdw-settle-helpers-");
            File.WriteAllLines(Path.Combine(root, "Planted.cs"),
            [
                "    private static void SameLine(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));",
                "    private static void NextLine(Button button) =>",
                "        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));",
                "    private static void Choose(ListBox list, int index) => list.SelectedIndex = index;",
                "    private static void Waits(Rig rig) => Click(rig, rig.Save);",
                "    void Proxy() { Trigger" + "Button(save);",   // in two pieces: this file is scanned too
                "        pump(() => true);",
                "        Require(saved, \"saved\"); }",
                "    void Commit() { TriggerButton(save);",
                "        pump(() => !studio.IsSubmittingCommand);",
                "        Require(saved, \"saved\"); }",
            ]);
            var sites = SettleOnlySites(root);
            Require(sites.Select(s => s.Split(' ')[0]).SequenceEqual(["Planted.cs:1", "Planted.cs:2", "Planted.cs:6"]),
                "the two helpers with unknown names and the pump of nothing, no other line: " + string.Join(" | ", sites));
        });
        DesktopChecks.Check("SettleWait_SourceScan_RunsInEverySuite", () =>
        {
            string offender = TestTemp.NewDirectory("cfdw-settle-offender-"), clean = TestTemp.NewDirectory("cfdw-settle-clean-");
            File.WriteAllLines(Path.Combine(offender, "Offender.cs"), ["        TriggerButton(save);", "        Require(saved, \"saved\");"]);
            File.WriteAllLines(Path.Combine(clean, "Clean.cs"), ["        TriggerButton(save);", "        WaitIdle(controller);", "        Require(saved, \"saved\");"]);
            // One part of a suite that does not register the scan, the same suite under a selector that names another check, and the suite without named checks.
            foreach (var (mode, only) in new[] { ("--shell-model --part=2/2", ""), ("--shell-model", "CommandTable_PointRemove_"), ("--section-canvas", "") })
            {
                var red = DesktopChecks.RunBufferedWithin($"{mode} {DesktopChecks.SettleRootArgument}{offender}", 120, only: only);
                Require(red.ExitCode != 0 && red.Lines.Any(l => l.Text.StartsWith("FAIL SettleWait_SourceScan", StringComparison.Ordinal) && l.Text.Contains("Offender.cs:1", StringComparison.Ordinal)),
                    $"{mode} [{only}]: a planted offender fails the run by name (exit {red.ExitCode})");
                var green = DesktopChecks.RunBufferedWithin($"{mode} {DesktopChecks.SettleRootArgument}{clean}", 120, only: only);
                Require(green.ExitCode == 0 && green.Lines.Count(l => l.Text.StartsWith("PASS SettleWait_SourceScan", StringComparison.Ordinal)) == 1,
                    $"{mode} [{only}]: without an offender the run passes (exit {green.ExitCode}): {string.Join(" | ", green.Lines.Where(l => l.Text.StartsWith("FAIL", StringComparison.Ordinal)).Select(l => l.Text))}");
            }
            var unmatched = DesktopChecks.RunBufferedWithin($"--shell-model {DesktopChecks.SettleRootArgument}{clean}", 120, only: "NoSuchCheck_");
            Require(unmatched.ExitCode != 0 && unmatched.Lines.Any(l => l.Text.StartsWith("FAIL SELECTOR", StringComparison.Ordinal)), "a selector that names no check still fails");
        });
        DesktopChecks.Check("GroupDrag_PressOnMember_KeepsSelection", () =>
        {
            using var c = Example();
            Pick(c, "trailing", 2, 3, 4);
            Require(c.BeginGesture(Ref(c, "trailing", 3), GestureInput.Pointer), "begin refused");
            Require(c.Selection is Selection.Points { Items.Count: 3 }, "the press dropped the group: " + c.Selection);
            Require(c.GestureGroup is { Count: 3 } && c.Gesture == GestureState.Pressed, "no group gesture");
            c.EndGestureAsync(GestureEnd.Escape).GetAwaiter().GetResult();
            Require(c.Selection is Selection.Points { Items.Count: 3 }, "Escape dropped the group");
        });
        DesktopChecks.Check("GroupDrag_ClickWithoutDrag_CollapsesOnRelease", () =>
        {
            using var c = Example();
            string before = c.AcceptedSource;
            Pick(c, "trailing", 2, 3, 4);
            var grabbed = Ref(c, "trailing", 3);
            Require(c.BeginGesture(grabbed, GestureInput.Pointer), "begin refused");
            c.UpdateGesture(At(c, "trailing", 3).SpanMeters + 0.0001, At(c, "trailing", 3).Ordinate, 1);   // 1 px: under the 3 px threshold
            c.EndGestureAsync(GestureEnd.Release).GetAwaiter().GetResult();
            Require(c.Selection is Selection.Points { Items: [var only] } && only == grabbed, "release did not collapse to the pressed point");
            Require(c.AcceptedSource == before && c.Draft is null, "a click changed the source");
        });
        DesktopChecks.Check("GroupDrag_OneUndoStep_EscapeNone_AnalysisInert", () =>
        {
            using var c = Example();
            string before = c.AcceptedSource;
            Pick(c, "trailing", 2, 3, 4);
            var start = new[] { 2, 3, 4 }.Select(index => At(c, "trailing", index)).ToArray();
            Require(c.BeginGesture(Ref(c, "trailing", 3), GestureInput.Pointer), "begin refused");
            DragTo(c, start[1].SpanMeters + 0.010, start[1].Ordinate + 0.005);
            Require(c.Status == "Moving 3 trailing edge points.", "strip while dragging: " + c.Status);
            for (int member = 0; member < 3; member++)
            {
                var now = At(c, "trailing", member + 2);
                Require(Math.Abs(now.SpanMeters - start[member].SpanMeters - 0.010) < 1.1e-6 && Math.Abs(now.Ordinate - start[member].Ordinate - 0.005) < 1.1e-6,
                    $"member {member} did not move by the one delta: {now.SpanMeters - start[member].SpanMeters} {now.Ordinate - start[member].Ordinate}");
            }
            var outcome = c.EndGestureAsync(GestureEnd.Release).GetAwaiter().GetResult();
            Require(outcome is GestureOutcome.Committed { Report: "Moved 3 trailing edge points." }, "release: " + outcome);
            Require(c.Status == "Moved 3 trailing edge points.", "strip after release: " + c.Status);
            c.Undo();
            Require(c.AcceptedSource == before, "one Undo did not restore every point");
            // Escape: nothing changes and the group stays selected.
            Pick(c, "trailing", 2, 3, 4);
            Require(c.BeginGesture(Ref(c, "trailing", 3), GestureInput.Pointer), "begin refused (Escape)");
            DragTo(c, start[1].SpanMeters + 0.010, start[1].Ordinate + 0.005);
            c.EndGestureAsync(GestureEnd.Escape).GetAwaiter().GetResult();
            Require(c.AcceptedSource == before && c.Draft is null && c.Selection is Selection.Points { Items.Count: 3 }, "Escape left a change or dropped the group");
            Require(!c.CanUndo && c.CanRedo, $"Escape changed the history: CanUndo {c.CanUndo}, CanRedo {c.CanRedo} (the undone move must stay redoable, nothing new to undo)");
            // Analysis: selecting works, the drag does not begin.
            (typeof(WorkbenchController).GetMethod("ToggleAnalysis") ?? throw new InvalidOperationException("no Analysis toggle")).Invoke(c, null);
            Require(!c.BeginGesture(Ref(c, "trailing", 3), GestureInput.Pointer) && c.GestureGroup is null, "Analysis began a group gesture");
        });
        DesktopChecks.Check("GroupDrag_HoldsRigid_GrabNotTheBinder_AppliedNotRequested", () =>
        {
            // Mockup frame D: grab point 4 (an interior control point), the tip (point 7) binds. The strip, the inspector and the
            // readout show the move that was applied; only the tether keeps the request.
            using var c = Example();
            Pick(c, "trailing", 3, 6);
            var (grab, tip) = (At(c, "trailing", 3), At(c, "trailing", 6));
            string before = c.AcceptedSource;
            Require(c.BeginGesture(Ref(c, "trailing", 3), GestureInput.Pointer), "begin refused");
            DragTo(c, grab.SpanMeters, grab.Ordinate - 0.200);
            Require(c.GestureBinding is { Kind: "TipMinimum" } binding && binding.Point.VertexId == tip.Id, "binding: " + c.GestureBinding);
            Require(c.GestureLimitPoint == c.GestureBinding!.Point, "the warn outline is not on the binding member");
            Require(c.Status == Tip, "strip: " + c.Status);
            var applied = c.GestureApplied!.Value;
            Require(Math.Abs(applied.Ordinate - (grab.Ordinate - 0.115)) < 1.1e-6, "applied " + applied.Ordinate);
            Require(Math.Abs(c.GestureRequested!.Value.Ordinate - (grab.Ordinate - 0.200)) < 1e-9, "the request was not kept for the tether");
            Require(c.GroupHold == "Applied −115.00 mm · held by point 7", "inspector line: " + c.GroupHold);
            Require(Math.Abs(At(c, "trailing", 3).Ordinate - At(c, "trailing", 6).Ordinate) < 1.1e-6 &&
                Math.Abs(At(c, "trailing", 6).Ordinate - 0.005) < 1.1e-6, "the group changed shape or missed the 5 mm tip");
            var outcome = c.EndGestureAsync(GestureEnd.Release).GetAwaiter().GetResult();
            Require(outcome is GestureOutcome.Committed { Report: "Moved 2 trailing edge points. Tip chord 5.00 mm." }, "release: " + outcome);
            c.Undo();
            Require(c.AcceptedSource == before, "Undo did not restore");
            var end = ShellEvents.Read().Last(item => item.Name == "gesture.end");
            Require(end.ClampReason == "TipMinimum:trailing edge 7", "clamp reason names the binding point: " + end.ClampReason);
        });
        DesktopChecks.Check("GroupDrag_NeighbourHolds_NamesThePoint", () =>
        {
            using var c = Example();
            Pick(c, "trailing", 2, 3);
            var grab = At(c, "trailing", 3);
            Require(c.BeginGesture(Ref(c, "trailing", 3), GestureInput.Pointer), "begin refused");
            double gapBefore = grab.SpanMeters - At(c, "trailing", 2).SpanMeters;
            DragTo(c, grab.SpanMeters + 0.300, grab.Ordinate);
            Require(c.GestureBinding is { Kind: "Neighbour" } held && held.Point.VertexId == At(c, "trailing", 4).Id, "binding: " + c.GestureBinding);
            Require(c.Status == "The selection is held by point 5. Points can't close up on a neighbour.", "strip: " + c.Status);
            Require(Math.Abs(At(c, "trailing", 3).SpanMeters - At(c, "trailing", 2).SpanMeters - gapBefore) < 1.1e-6, "the group deformed at the neighbour");
            c.EndGestureAsync(GestureEnd.Escape).GetAwaiter().GetResult();
        });
        DesktopChecks.Check("GroupDrag_RootSeeded_HeldAxisSaysSo_LockedMemberRefusesBeforeADraft", () =>
        {
            using var c = Example();
            // {1, 2} on the trailing rail: the root joins; its span lock holds the group's span (COPY-G4, tokenised).
            Pick(c, "trailing", 1, 2);
            var (root, two) = (At(c, "trailing", 0), At(c, "trailing", 2));
            Require(c.BeginGesture(Ref(c, "trailing", 2), GestureInput.Pointer), "begin refused");
            DragTo(c, two.SpanMeters + 0.020, two.Ordinate + 0.004);
            Require(c.Status == "The root end can't move along the span, so the selection moves in aft only.", "strip: " + c.Status);
            Require(Math.Abs(At(c, "trailing", 2).SpanMeters - two.SpanMeters) < 1e-9 && Math.Abs(At(c, "trailing", 2).Ordinate - two.Ordinate - 0.004) < 1.1e-6, "the span was not held");
            Require(Math.Abs(At(c, "trailing", 0).Ordinate - root.Ordinate - 0.004) < 1.1e-6, "the root was not seeded into the group");
            c.EndGestureAsync(GestureEnd.Release).GetAwaiter().GetResult();
            // The leading root is fixed: the group is refused before any draft opens and the strip names it (COPY-G3).
            Pick(c, "leading", 1, 2);
            string before = c.AcceptedSource;
            Require(c.BeginGesture(Ref(c, "leading", 2), GestureInput.Pointer), "begin refused");
            c.UpdateGesture(0.2, 0.01, 50);
            Require(c.Draft is null && c.Gesture == GestureState.Idle && c.Status == "Point 1 is locked. Deselect it to move the others.", "locked: " + c.Status);
            Require(c.Selection is Selection.Points { Items.Count: 2 } && c.AcceptedSource == before, "the refusal changed the selection or the source");
        });
        DesktopChecks.Check("GroupDrag_TwoCurves_HandleWithoutAnchor_RefuseWithTheirWords", () =>
        {
            using var c = Example();
            c.Select(new Selection.Points([Ref(c, "trailing", 2), Ref(c, "leading", 2)]));
            Require(c.BeginGesture(Ref(c, "trailing", 2), GestureInput.Pointer), "begin refused");
            c.UpdateGesture(0.2, 0.1, 50);
            Require(c.Draft is null && c.Status == "Select points on one curve to move them together.", "two curves: " + c.Status);
            Require(c.ApplyGroupValueAsync(GroupValueMode.MoveBy, GroupValueAxis.Value, 0.001).GetAwaiter().GetResult() is CommitOutcome.Refused { Copy: "Select points on one curve to move them together." },
                "typed entry on two curves");
            var made = c.ApplyPointCommandAsync(new PointCommand.MakeAnchor("trailing", At(c, "trailing", 3).Id)).GetAwaiter().GetResult();
            Require(made is CommitOutcome.Committed, "fixture: make anchor refused");
            var handle = c.CurveFor("trailing")!.Points.First(point => point.Role == PointRole.AnchorHandle);
            Pick(c, "trailing", handle.Index, 2);
            Require(c.BeginGesture(new PointRef("trailing", handle.Id), GestureInput.Keyboard) == false &&
                c.Status == "Handles move on their own, or with their anchor. Deselect the handle or select its anchor.", "handle: " + c.Status);
        });
        DesktopChecks.Check("GroupNudge_TenPressesPastLimit_OneAnnouncement_OneUndoRow", () =>
        {
            using var c = Example();
            Require(c.ApplyChordAsync("tip-chord", "8").GetAwaiter().GetResult() is CommitOutcome.Committed, "fixture: the 8 mm tip was refused");
            string before = c.AcceptedSource;
            Pick(c, "trailing", 3, 6);
            double three = At(c, "trailing", 3).Ordinate, tip = At(c, "trailing", 6).Ordinate;
            Require(c.BeginGesture(Ref(c, "trailing", 3), GestureInput.Keyboard), "begin refused");
            var held = new List<long>();
            for (int press = 0; press < 16; press++)
            {
                c.Nudge(0, -1, NudgeModifier.Shift);
                if (c.Status == Tip) held.Add(c.StatusVersion);
            }
            Require(c.GestureLimit is { Kind: GestureLimitKind.TipMinimum } && held.Count >= 10, "the run never reached the limit");
            Require(held.Distinct().Count() == 1, $"the hold was written {held.Distinct().Count()} times; it is one announcement");
            double heldTip = At(c, "leading", 6).Ordinate + 0.005;   // a 5 mm chord behind the leading tip
            Require(Math.Abs(At(c, "trailing", 6).Ordinate - heldTip) < 1.1e-6 && Math.Abs(At(c, "trailing", 3).Ordinate - (three + heldTip - tip)) < 1.1e-6,
                $"held values: tip {At(c, "trailing", 6).Ordinate}, three {At(c, "trailing", 3).Ordinate}, was {three}/{tip}");
            c.EndGestureAsync(GestureEnd.KeyUp).GetAwaiter().GetResult();
            c.Undo();
            Require(c.AcceptedSource == before, "one Undo did not restore the whole run");
        });
    }

    // ---------------------------------------------------------------- window checks

    private sealed class Rig : IDisposable
    {
        public WorkbenchController Controller { get; } = new();
        public ShellHost Host { get; }
        public Window Window { get; }
        public PlanCanvas Canvas => Host.ModelView.FindControl<PlanCanvas>("PlanCanvas")!;
        public ElevationView Side => Host.ModelView.FindControl<ElevationView>("SideElevation")!;

        public Rig()
        {
            PropertiesViewTests.Pump(Controller.OpenExampleAsync());
            Host = new ShellHost(Controller);
            Window = new Window { Content = Host, Width = 1400, Height = 1000 };
            Window.Show();
            Host.RefreshPanes();
            Controller.Layout = ViewLayout.Four;
            Settle();
            var deadline = System.Diagnostics.Stopwatch.StartNew();
            while ((Controller.Surface is null || Controller.SurfaceUpdating || Side.Camera is null) && deadline.Elapsed.TotalSeconds < 30)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Yield();
            }
            Settle();
        }

        public void Settle()
        {
            for (int i = 0; i < 6; i++)
            {
                Dispatcher.UIThread.RunJobs();
                Window.UpdateLayout();
            }
        }

        public Point Win(Visual visual, Point local) => visual.TranslatePoint(local, Window) ?? throw new InvalidOperationException("no window point");

        public Pointer Press(InputElement target, Point local, int clicks = 1, KeyModifiers modifiers = KeyModifiers.None, bool right = false)
        {
            var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
            var (raw, kind) = right ? (RawInputModifiers.RightMouseButton, PointerUpdateKind.RightButtonPressed)
                : (RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
            target.RaiseEvent(new PointerPressedEventArgs(target, pointer, Window, Win((Visual)target, local), 1,
                new PointerPointProperties(raw, kind), modifiers, clicks));
            Settle();
            return pointer;
        }

        public void Move(InputElement target, Pointer pointer, Point local)
        {
            target.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, target, pointer, Window, Win((Visual)target, local), 2,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other), KeyModifiers.None));
            Settle();
        }

        public void Release(InputElement target, Pointer pointer, Point local, bool right = false)
        {
            target.RaiseEvent(new PointerReleasedEventArgs(target, pointer, Window, Win((Visual)target, local), 3,
                new PointerPointProperties(RawInputModifiers.None, right ? PointerUpdateKind.RightButtonReleased : PointerUpdateKind.LeftButtonReleased),
                KeyModifiers.None, right ? MouseButton.Right : MouseButton.Left));
            pointer.Dispose();
            Pump();
        }

        public void Key(InputElement target, Key key, KeyModifiers modifiers = KeyModifiers.None, bool up = false)
        {
            target.RaiseEvent(new KeyEventArgs { RoutedEvent = up ? InputElement.KeyUpEvent : InputElement.KeyDownEvent, Source = target, Key = key, KeyModifiers = modifiers });
            Settle();
        }

        /// <summary>
        /// Lets a release's validate-and-apply, or a typed value's or a Use click's off-thread commit, finish: pumps the
        /// dispatcher until the controller's Gesture is Idle, then settles. A commit still running after <paramref name="seconds"/>
        /// throws, naming the Gesture state, so a check never asserts on a commit that has not landed (SETTLE-BEFORE-OFF-THREAD-COMMIT).
        /// </summary>
        public void Pump(double seconds = 10)
        {
            var deadline = System.Diagnostics.Stopwatch.StartNew();
            while (Controller.Gesture != GestureState.Idle)
            {
                if (deadline.Elapsed.TotalSeconds >= seconds)
                    throw new TimeoutException($"Pump: Gesture is still {Controller.Gesture} after {seconds:F0} s; the off-thread commit did not finish");
                Dispatcher.UIThread.RunJobs();
                Thread.Yield();
            }
            Settle();
        }

        public void Dispose()
        {
            Window.Close();
            Controller.Dispose();
        }
    }

    private static void Pump(Task task) => PropertiesViewTests.Pump(task);

    /// <summary>
    /// Holds every pool thread that starts work flowed from this check's UI thread (the controller's <c>Task.Run</c> of a direct
    /// command) until <c>holdFor</c> has passed, so the controller stays Busy (class SETTLE-BEFORE-OFF-THREAD-COMMIT, made to
    /// fail every time). The hold rides the execution context: an <see cref="AsyncLocal{T}"/> set here flows into each
    /// <c>Task.Run</c>, and its change handler runs on the pool thread before the work item, where it sleeps out the hold. The
    /// UI thread is never held (holding the session's lock was tried and blocks it too). <see cref="Dispose"/> waits out the
    /// rest of the hold, and the controller leaves Busy only in a dispatcher job, so a helper that settles without waiting
    /// reads the old state on every run.
    /// </summary>
    private sealed class CommitHold : IDisposable
    {
        private static readonly AsyncLocal<CommitHold?> Flowing = new(Hold);
        private readonly long until;

        public CommitHold(TimeSpan holdFor)
        {
            until = System.Diagnostics.Stopwatch.GetTimestamp() + (long)(holdFor.TotalSeconds * System.Diagnostics.Stopwatch.Frequency);
            Flowing.Value = this;
        }

        private TimeSpan Left => TimeSpan.FromSeconds(Math.Max(0, until - System.Diagnostics.Stopwatch.GetTimestamp()) / (double)System.Diagnostics.Stopwatch.Frequency);

        // The sleeps are the hold itself (the blocked resource), not a wait for async work.
        private static void Hold(AsyncLocalValueChangedArgs<CommitHold?> change)
        {
            if (change.ThreadContextChanged && change.CurrentValue is { } hold && Thread.CurrentThread.IsThreadPoolThread) Thread.Sleep(hold.Left);
        }

        public void Dispose()
        {
            Thread.Sleep(Left);
            Flowing.Value = null;
        }
    }

    /// <summary>The commit hold of the off-thread-commit checks: far longer than a dispatcher settle, far shorter than Pump's 10 s.</summary>
    private static readonly TimeSpan HeldCommit = TimeSpan.FromSeconds(1.5);

    private static Exception? Record(Action action)
    {
        try { action(); return null; }
        catch (Exception exception) { return exception; }
    }

    /// <summary>Clicks a button that may start an off-thread commit (a Use offer, an entry-mode switch).</summary>
    private static void Click(Rig rig, Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        rig.Pump();
    }

    /// <summary>Types a value and presses Enter, then waits for the commit it starts off the UI thread.</summary>
    private static void TypeInto(Rig rig, TextBox box, string text)
    {
        box.Focus();
        box.Text = text;
        rig.Key(box, Avalonia.Input.Key.Enter);
        rig.Pump();
    }

    private static void Check(string name, Action<Rig> body) => DesktopChecks.Check(name, () =>
    {
        using var rig = new Rig();
        body(rig);
    });

    private static TextBox Aft(Rig rig) => PropertiesViewTests.Need<TextBox>(rig.Host.Properties, "PointAftInput");

    private static string Msg(Rig rig, string key) => PropertiesViewTests.Text(rig.Host.Properties, key);

    /// <summary>Writes the window or a control to a PNG under GRP_CAPTURE_DIR (the exit evidence against the mockup); no-op when unset.</summary>
    private static void Capture(Rig rig, Visual visual, string name)
    {
        if (Environment.GetEnvironmentVariable("GRP_CAPTURE_DIR") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir);
        rig.Settle();
        var size = new PixelSize((int)visual.Bounds.Width, (int)visual.Bounds.Height);
        using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size, new Vector(96, 96));
        bitmap.Render(visual);
        bitmap.Save(Path.Combine(dir, name + ".png"));
    }

    /// <summary>The Plan readout has no Δ and its chord is the model's at the η it names (repair 1, cycle 2).</summary>
    private static void PlanReadoutIsTheModels(Rig rig, string when)
    {
        string probe = rig.Canvas.ProbeText ?? "";
        Require(!probe.Contains('Δ', StringComparison.Ordinal), $"{when}: the readout keeps a Δ: {probe}");
        var eta = System.Text.RegularExpressions.Regex.Match(probe, @"η (\d\.\d+)");
        var chord = System.Text.RegularExpressions.Regex.Match(probe, @"chord (\d+\.\d+) mm");
        Require(eta.Success && chord.Success, $"{when}: no η and chord in '{probe}'");
        double wanted = Planform.Probe(rig.Controller.Planform!, double.Parse(eta.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).ChordMeters * 1000;
        Require(Math.Abs(wanted - double.Parse(chord.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)) < 0.06,
            $"{when}: the chord reads {chord.Groups[1].Value} mm, the model's is {wanted:F2} mm: {probe}");
    }

    public static void RunReadiness()
    {
        // The mockup captures cost ~8 s, so they are registered only when asked for (GRP_CAPTURE_DIR), never in the ring.
        if (Environment.GetEnvironmentVariable("GRP_CAPTURE_DIR") is { Length: > 0 }) Check("GroupDrag_Captures_AgainstTheMockup", rig =>
        {
            var c = rig.Controller;
            // Frame A: a group mid-drag in the Plan. Frame D: grab point 4, the tip (point 7) binds and holds the group.
            Pick(c, "trailing", 2, 3, 4);
            rig.Settle();
            var origin = rig.Canvas.ScreenPoint(At(c, "trailing", 3));
            var pointer = rig.Press(rig.Canvas, origin);
            for (int step = 1; step <= 10; step++) rig.Move(rig.Canvas, pointer, origin + new Vector(3 * step, 1.2 * step));
            Capture(rig, rig.Window, "drag-plan");
            rig.Release(rig.Canvas, pointer, origin + new Vector(30, 12));
            c.Undo();
            Pick(c, "trailing", 3, 6);
            rig.Settle();
            origin = rig.Canvas.ScreenPoint(At(c, "trailing", 3));
            pointer = rig.Press(rig.Canvas, origin);
            for (int step = 1; step <= 40; step++) rig.Move(rig.Canvas, pointer, origin + new Vector(0, -4 * step));
            Require(rig.Host.Properties.GetVisualDescendants().OfType<TextBlock>().Any(text => text.IsVisible && text.Text == "Applied −115.00 mm · held by point 7"),
                "the inspector does not show the applied move and the binding point");
            Capture(rig, rig.Window, "hold-grab4-tip7-binds");
            rig.Release(rig.Canvas, pointer, origin + new Vector(0, -160));
            c.Undo();
            // Typed: Set to, Move by, and a refusal with its Use action.
            Pick(c, "trailing", 3, 6);
            rig.Settle();
            Capture(rig, rig.Host.Properties, "typed-set-to");
            Click(rig, PropertiesViewTests.Need<ToggleButton>(rig.Host.Properties, "GroupModeMoveBy"));
            Capture(rig, rig.Host.Properties, "typed-move-by");
            TypeInto(rig, Aft(rig), "-200");
            Capture(rig, rig.Host.Properties, "typed-refusal-use");
            // An elevation group drag (twist).
            var free = c.CurveFor("twist")!.Points.Where(point => point.Role is PointRole.Control or PointRole.Anchor && point.Freedom == PointFreedom.Free).Take(2).ToArray();
            c.Select(new Selection.Points(free.Select(point => new PointRef("twist", point.Id)).ToArray()));
            rig.Settle();
            var at = rig.Side.ScreenPoint(free[0]);
            var drag = rig.Press(rig.Side, at);
            for (int step = 1; step <= 12; step++) rig.Move(rig.Side, drag, at + new Vector(0, -3 * step));
            Capture(rig, rig.Window, "drag-elevation-twist");
            rig.Release(rig.Side, drag, at + new Vector(0, -36));
            c.Undo();
            // A twist domain hold: both points at 56°, dragged past the 57.30° limit.
            c.Select(new Selection.Points(free.Select(point => new PointRef("twist", point.Id)).ToArray()));
            var setup = c.ApplyGroupValueAsync(GroupValueMode.SetTo, GroupValueAxis.Value, 56);
            Pump(setup);
            rig.Settle();
            free = free.Select(point => c.CurveFor("twist")!.Points.First(item => item.Id == point.Id)).ToArray();
            at = rig.Side.ScreenPoint(free[0]);
            drag = rig.Press(rig.Side, at);
            for (int step = 1; step <= 30; step++) rig.Move(rig.Side, drag, at + new Vector(0, -step * 4));
            Capture(rig, rig.Window, "hold-twist-domain");
            rig.Release(rig.Side, drag, at + new Vector(0, -120));
        });
        Check("SettleWait_HeldCommit_SettleReadsTheOldValue_PumpThrowsNamingGesture", rig =>
        {
            // The mechanism, made deterministic: with the commit's pool thread held, a settle returns before the commit and reads
            // the old value; Pump does not return quietly while the controller is Busy, it throws and names the Gesture state.
            var c = rig.Controller;
            Pick(c, "trailing", 2, 3, 4);
            rig.Settle();
            Exception? timeout;
            using (new CommitHold(TimeSpan.FromSeconds(3)))
            {
                var aft = Aft(rig);
                aft.Focus();
                aft.Text = "30";
                rig.Key(aft, Avalonia.Input.Key.Enter);
                rig.Settle();   // settle-only: the check shows a settle reading the old value while the commit is held
                Require(c.Gesture == GestureState.Busy && Math.Abs(At(c, "trailing", 3).Ordinate - 0.120) < 1e-9,
                    $"with the commit held, a settle reads the old value: {c.Gesture}, aft {At(c, "trailing", 3).Ordinate * 1000:F2} mm");
                timeout = Record(() => rig.Pump(1));
            }
            Require(timeout is TimeoutException && timeout.Message.Contains("Gesture", StringComparison.Ordinal) && timeout.Message.Contains("Busy", StringComparison.Ordinal),
                "Pump returned quietly or did not name the Gesture state: " + timeout?.Message);
            rig.Pump();
            Require(c.Gesture == GestureState.Idle && Math.Abs(At(c, "trailing", 3).Ordinate - 0.030) < 1.1e-6, "after the release, Pump waits for the commit: " + Report(c, "trailing", 2, 3, 4));
        });
        Check("SettleWait_TypeInto_WaitsForTheHeldCommit", rig =>
        {
            var c = rig.Controller;
            Pick(c, "trailing", 2, 3, 4);
            rig.Settle();
            using (new CommitHold(HeldCommit)) TypeInto(rig, Aft(rig), "30");
            Require(c.Gesture == GestureState.Idle && new[] { 2, 3, 4 }.All(index => Math.Abs(At(c, "trailing", index).Ordinate - 0.030) < 1.1e-6) && c.Status == "Set aft of 3 points to 30.00 mm.",
                $"TypeInto returned before the commit: {c.Gesture}, {Report(c, "trailing", 2, 3, 4)}, '{c.Status}'");
        });
        Check("SettleWait_UseClick_WaitsForTheHeldCommit", rig =>
        {
            var c = rig.Controller;
            Pick(c, "trailing", 3, 6);
            rig.Settle();
            TypeInto(rig, Aft(rig), "3");
            var use = PropertiesViewTests.Need<HyperlinkButton>(rig.Host.Properties, "UseLimit_p_aft");
            Require(use.IsVisible && use.Content?.ToString() == "Use 5 mm", "no Use offer: " + use.Content);
            using (new CommitHold(HeldCommit)) Click(rig, use);
            Require(c.Gesture == GestureState.Idle && Math.Abs(At(c, "trailing", 6).Ordinate - 0.005) < 1e-6, $"the Use click returned before the commit: {c.Gesture}, tip {At(c, "trailing", 6).Ordinate * 1000:F2} mm");
        });
        Check("PlanCanvas_ReleaseReadout_AfterAResizeMidDrag_NamesTheStationUnderThePointerNow", rig =>
        {
            // Track K item 4: the pointer stays still in the window while the canvas resizes under it mid-drag; the hover
            // readout that returns on release names the station under the pointer now, not the canvas-local point from
            // before the resize. The pointer is held in window coordinates and mapped into the canvas through TranslatePoint
            // (m12b §12.3 tier 3), and the station is read from the canvas's own model-to-screen map at release.
            var c = rig.Controller;
            var canvas = rig.Canvas;
            Pick(c, "trailing", 3);
            rig.Settle();
            Point Local(Point inWindow) => rig.Window.TranslatePoint(inWindow, canvas) ?? throw new InvalidOperationException("no canvas point");
            var grab = canvas.ScreenPoint(At(c, "trailing", 3));
            var target = rig.Win(canvas, grab) + new Vector(0, 12);
            var pressBounds = canvas.Bounds;
            var pressOrigin = rig.Win(canvas, new Point(0, 0));
            var pointer = rig.Press(canvas, grab);
            rig.Move(canvas, pointer, Local(target));
            rig.Window.Width -= 160;
            rig.Settle();
            var releaseBounds = canvas.Bounds;
            var releaseOrigin = rig.Win(canvas, new Point(0, 0));
            Require(releaseBounds.Size != pressBounds.Size || releaseOrigin != pressOrigin, $"the canvas did not resize mid-drag: {pressBounds} at {pressOrigin}");
            rig.Release(canvas, pointer, Local(target));
            // The station under the pointer now: the canvas's model-to-screen map is linear, so the screen points of η 0 and η 1
            // at one ordinate span its span axis, and the pointer's projection on that axis is its η.
            var plan = c.Planform!;
            var at = At(c, "trailing", 3);
            var eta0 = canvas.ScreenPoint(at with { SpanMeters = 0 });
            var eta1 = canvas.ScreenPoint(at with { SpanMeters = plan.HalfSpanMeters });
            var axis = eta1 - eta0;
            var offset = Local(target) - eta0;
            double expected = (offset.X * axis.X + offset.Y * axis.Y) / (axis.X * axis.X + axis.Y * axis.Y);
            string probe = canvas.ProbeText ?? "";
            var eta = System.Text.RegularExpressions.Regex.Match(probe, @"^At pointer: η (\d\.\d{3})");
            Require(eta.Success, "the hover readout did not return on release: " + probe);
            double named = double.Parse(eta.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            Require(Math.Abs(named - expected) <= 0.0006, $"the release readout names η {named:F3}; the pointer is at η {expected:F4} now (canvas {pressBounds.Size} -> {releaseBounds.Size})");
            c.Undo();
        });
        Check("Properties_MultiplePoints_SharedValueShown_MixedWhereDiffer", rig =>
        {
            var c = rig.Controller;
            Pick(c, "trailing", 2, 3, 4);
            rig.Settle();
            var aft = Aft(rig);
            Require(aft.IsEnabled && aft.Text == "120.00", "shared value: " + aft.Text);
            Require(PropertiesViewTests.Need<ToggleButton>(rig.Host.Properties, "GroupModeSetTo").IsChecked == true, "Set to is not the default");
            // One point moved 6 mm aft: the values differ, so the field is empty with Mixed as its placeholder and a range line.
            Pick(c, "trailing", 3);
            Require(c.BeginGesture(Ref(c, "trailing", 3), GestureInput.Pointer), "begin");
            DragTo(c, At(c, "trailing", 3).SpanMeters, 0.126);
            Pump(c.EndGestureAsync(GestureEnd.Release));
            Pick(c, "trailing", 2, 3, 4);
            rig.Settle();
            aft = Aft(rig);
            Require(aft.Text == "" && aft.Watermark == "Mixed", $"mixed: '{aft.Text}' / {aft.Watermark}");
            Require(Msg(rig, "Description_p_aft") == "Range 120.00 to 126.00 mm.", "range: " + Msg(rig, "Description_p_aft"));
            Require(Msg(rig, "Description_p_from") == "Range 135.00 to 315.00 mm. " + GroupCopy.SetToNotOffered, "span range: " + Msg(rig, "Description_p_from"));
            Require(PropertiesViewTests.Need<TextBox>(rig.Host.Properties, "PointSpanInput").IsEnabled, "From root is not editable");
        });
        Check("Properties_MultiplePoints_EntrySwitch_InlineInTheValueRow_FromRootCarriesMoveByTag_KeyboardWorks", rig =>
        {
            // Repair 4 (operator, 2026-10-06): the compact segmented switch of the mockup, in the value row, at row height.
            var c = rig.Controller;
            Pick(c, "trailing", 2, 3, 4);
            rig.Settle();
            var props = rig.Host.Properties;
            Require(!props.GetVisualDescendants().OfType<Control>().Any(control => control.Name == "Label_p_mode"), "the separate Entry row is still there");
            var setTo = PropertiesViewTests.Need<ToggleButton>(props, "GroupModeSetTo");
            var moveBy = PropertiesViewTests.Need<ToggleButton>(props, "GroupModeMoveBy");
            var valueRow = PropertiesViewTests.Need<Border>(props, "Row_p_aft");
            Require(setTo.GetVisualAncestors().Contains(valueRow) && moveBy.GetVisualAncestors().Contains(valueRow), "the switch is not inside the value row");
            Require(Math.Abs(setTo.Bounds.Height - 24) <= 3 && Math.Abs(moveBy.Bounds.Height - 24) <= 3, $"the switch is {setTo.Bounds.Height:F1} px high, not row height");
            var box = setTo.GetVisualParent()!.GetVisualParent() as Border;
            Require(box is { BorderThickness.Left: > 0 and <= 1.5 }, "the switch has no thin outline");
            Require(PropertiesViewTests.Need<TextBlock>(props, "Unit_p_aft") is not null, "fixture");
            var tag = props.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(text => text.IsVisible && text.Text == GroupCopy.MoveByTag);
            Require(tag is not null && PropertiesViewTests.Need<Border>(props, "Row_p_from").IsVisible && tag.GetVisualAncestors().Contains(PropertiesViewTests.Need<Border>(props, "Row_p_from")), "From root has no 'move by' tag");
            // Keyboard: focus the Move by side and press Space; the mode follows.
            moveBy.Focus();
            rig.Key(moveBy, Avalonia.Input.Key.Space);
            rig.Key(moveBy, Avalonia.Input.Key.Space, up: true);
            rig.Settle();
            Capture(rig, props, "entry-switch");
            Require(PropertiesViewTests.Need<ToggleButton>(props, "GroupModeMoveBy").IsChecked == true, "Space on Move by did not choose it");
        });
        Check("Properties_MultiplePoints_TypedSetTo_OneUndoStep", rig =>
        {
            var c = rig.Controller;
            string before = c.AcceptedSource;
            Pick(c, "trailing", 2, 3, 4);
            rig.Settle();
            TypeInto(rig, Aft(rig), "30");
            Require(new[] { 2, 3, 4 }.All(index => Math.Abs(At(c, "trailing", index).Ordinate - 0.030) < 1.1e-6), "values: " + Report(c, "trailing", 2, 3, 4));
            Require(c.Status == "Set aft of 3 points to 30.00 mm.", "echo: " + c.Status);
            Require(Aft(rig).Text == "30.00" && c.Selection is Selection.Points { Items.Count: 3 }, "row or selection after the commit");
            c.Undo();
            Require(c.AcceptedSource == before, "one Undo did not restore the source");
        });
        Check("Properties_MultiplePoints_TypedMoveBy_OneUndoStep", rig =>
        {
            var c = rig.Controller;
            string before = c.AcceptedSource;
            Pick(c, "trailing", 2, 3, 4);
            rig.Settle();
            var moveBy = PropertiesViewTests.Need<ToggleButton>(rig.Host.Properties, "GroupModeMoveBy");
            Click(rig, moveBy);
            Require(Aft(rig).Text == "0" && Msg(rig, "Description_p_aft") == "Now 120.00 mm.", $"move-by row: {Aft(rig).Text} / {Msg(rig, "Description_p_aft")}");
            TypeInto(rig, Aft(rig), "5");
            Require(new[] { 2, 3, 4 }.All(index => Math.Abs(At(c, "trailing", index).Ordinate - 0.125) < 1.1e-6), "values: " + Report(c, "trailing", 2, 3, 4));
            Require(c.Status == "Moved 3 points by +5.00 mm in aft.", "echo: " + c.Status);
            Require(Aft(rig).Text == "0" && Msg(rig, "Description_p_aft") == "Now 125.00 mm.", $"after: {Aft(rig).Text} / {Msg(rig, "Description_p_aft")}");
            Require(PropertiesViewTests.Need<ToggleButton>(rig.Host.Properties, "GroupModeMoveBy").IsChecked == true, "the mode did not stay while the selection was kept");
            TypeInto(rig, PropertiesViewTests.Need<TextBox>(rig.Host.Properties, "PointSpanInput"), "2");
            Require(Math.Abs(At(c, "trailing", 3).SpanMeters - 0.227) < 1.1e-6 && c.Status == "Moved 3 points by +2.00 mm in span.", "span: " + c.Status);
            c.Undo();
            c.Undo();
            Require(c.AcceptedSource == before, "two entries are two undo steps");
            Pick(c, "trailing", 2, 3);
            rig.Settle();
            Require(PropertiesViewTests.Need<ToggleButton>(rig.Host.Properties, "GroupModeSetTo").IsChecked == true, "the mode did not reset with the selection");
        });
        Check("Properties_MultiplePoints_RefusalKeepsText_UseNeverAutomatic", rig =>
        {
            var c = rig.Controller;
            Pick(c, "trailing", 3, 6);
            rig.Settle();
            string before = c.AcceptedSource;
            TypeInto(rig, Aft(rig), "3");
            Require(Aft(rig).Text == "3", "the typed text was rewritten: " + Aft(rig).Text);
            Require(Msg(rig, "Message_p_aft") == TipChord.TypedRefusalReason(c.Estimates!.RootChordMeters), "refusal: " + Msg(rig, "Message_p_aft"));
            var use = PropertiesViewTests.Need<HyperlinkButton>(rig.Host.Properties, "UseLimit_p_aft");
            Require(use.IsVisible && use.Content?.ToString() == "Use 5 mm" && c.AcceptedSource == before, "no Use offer, or the refusal applied something");
            Click(rig, use);
            Require(c.AcceptedSource != before && Math.Abs(At(c, "trailing", 6).Ordinate - 0.005) < 1e-6, "Use did not apply the minimum");
            // Move by past the tip limit: Core's amount and a Use of the most the group can move.
            c.Undo();
            Pick(c, "trailing", 3, 6);
            rig.Settle();
            Click(rig, PropertiesViewTests.Need<ToggleButton>(rig.Host.Properties, "GroupModeMoveBy"));
            TypeInto(rig, Aft(rig), "-200");
            Require(Msg(rig, "Message_p_aft").EndsWith("would take the tip chord below 5 mm. The most they can move that way is 115.00 mm.", StringComparison.Ordinal),
                "refusal: " + Msg(rig, "Message_p_aft"));
            Require(Msg(rig, "Message_p_aft").Contains("by −200.00 mm", StringComparison.Ordinal), "the refusal's amount has no U+2212: " + Msg(rig, "Message_p_aft"));
            Require(Aft(rig).Text == "-200" && c.AcceptedSource == before, "text rewritten or applied");
            use = PropertiesViewTests.Need<HyperlinkButton>(rig.Host.Properties, "UseLimit_p_aft");
            Require(use.IsVisible && use.Content?.ToString() == "Use −115.00 mm", "Use: " + use.Content);
            Click(rig, use);
            Require(Math.Abs(At(c, "trailing", 6).Ordinate - 0.005) < 1e-6, "Use did not move the group by the most it can");
        });
        Check("Properties_MultiplePoints_TwistMoveBySpan_RefusalHasUnitAndPointNumber_UseEqualsTheAllowedAmount", rig =>
        {
            // Repair 2, 8: the message carries mm and "point <n>", and the Use offer is the amount the message names.
            var c = rig.Controller;
            var free = c.CurveFor("twist")!.Points.Where(point => point.Role is PointRole.Control or PointRole.Anchor && point.Freedom == PointFreedom.Free).Take(2).ToArray();
            c.Select(new Selection.Points(free.Select(point => new PointRef("twist", point.Id)).ToArray()));
            rig.Settle();
            Click(rig, PropertiesViewTests.Need<ToggleButton>(rig.Host.Properties, "GroupModeMoveBy"));
            string before = c.AcceptedSource;
            TypeInto(rig, PropertiesViewTests.Need<TextBox>(rig.Host.Properties, "PointSpanInput"), "200");
            string message = Msg(rig, "Message_p_from");
            var match = System.Text.RegularExpressions.Regex.Match(message, @"^Moving these points by 200\.00 mm would pass point (\d+)\. The most they can move that way is (\d+\.\d\d) mm\.$");
            Require(match.Success, "refusal: " + message);
            var use = PropertiesViewTests.Need<HyperlinkButton>(rig.Host.Properties, "UseLimit_p_from");
            Require(use.IsVisible && use.Content?.ToString() == $"Use {match.Groups[2].Value} mm" && c.AcceptedSource == before, "Use offer: " + use.Content);
            Click(rig, use);
            double moved = (c.CurveFor("twist")!.Points.First(point => point.Id == free[0].Id).SpanMeters - free[0].SpanMeters) * 1000;
            Require(Math.Abs(moved - double.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture)) < 0.011, $"Use moved the group by {moved:F3} mm");
        });
        Check("Properties_MultiplePoints_TwistRangeRefusal_NamesPointAndRange_ClearsWhenADragStarts", rig =>
        {
            // Repair 7 (Ruling 119): COPY-400 through GroupCopy; a stale refusal does not survive a later gesture.
            var c = rig.Controller;
            var free = c.CurveFor("twist")!.Points.Where(point => point.Role is PointRole.Control or PointRole.Anchor && point.Freedom == PointFreedom.Free).Take(2).ToArray();
            c.Select(new Selection.Points(free.Select(point => new PointRef("twist", point.Id)).ToArray()));
            rig.Settle();
            Click(rig, PropertiesViewTests.Need<ToggleButton>(rig.Host.Properties, "GroupModeMoveBy"));
            TypeInto(rig, Aft(rig), "-200");
            string message = Msg(rig, "Message_p_aft");
            Require(System.Text.RegularExpressions.Regex.IsMatch(message, @"^Point \d+ would leave its allowed range \(−57\.30° to 57\.30°\)\.$"), "refusal: " + message);   // Ruling 120: each bound carries its unit
            Require(message == GroupCopy.Text("G13", ("n", System.Text.RegularExpressions.Regex.Match(message, @"\d+").Value), ("min", "−57.30°"), ("max", "57.30°")), "not through GroupCopy: " + message);
            var origin = rig.Side.ScreenPoint(free[0]);
            var pointer = rig.Press(rig.Side, origin);
            for (int step = 1; step <= 6; step++) rig.Move(rig.Side, pointer, origin + new Vector(0, -3 * step));
            Require(Aft(rig).Text != "-200", "the refused text stayed in the row during a drag: " + Aft(rig).Text);
            rig.Release(rig.Side, pointer, origin + new Vector(0, -18));
            c.Undo();
        });
        Check("GroupDrag_Plan_ReadoutDelta_EqualsTheAppliedMove_SpanAndAft", rig =>
        {
            // Repair 1 (marine-CAD BLOCK): the Δ is from the press, not from the live curve the drag has already moved.
            var c = rig.Controller;
            Pick(c, "trailing", 2, 3, 4);
            rig.Settle();
            var start = At(c, "trailing", 3);
            var origin = rig.Canvas.ScreenPoint(start);
            var pointer = rig.Press(rig.Canvas, origin);
            for (int step = 1; step <= 10; step++) rig.Move(rig.Canvas, pointer, origin + new Vector(3 * step, 1.2 * step));
            var now = At(c, "trailing", 3);
            double dSpan = (now.SpanMeters - start.SpanMeters) * 1000, dAft = (now.Ordinate - start.Ordinate) * 1000;
            Require(dSpan > 5 && dAft > 1, $"fixture: the drag moved span {dSpan:F2} aft {dAft:F2}");
            string probe = rig.Canvas.ProbeText ?? "";
            string wanted = $"Δ from root {Quantity.Delta(dSpan)} mm · Δ aft {Quantity.Delta(dAft)} mm";
            Require(probe.StartsWith(wanted, StringComparison.Ordinal), $"the Plan readout is '{probe}', wanted it to start '{wanted}'");
            // Ruling 291: no hover read-out mid-drag; it returns on release (asserted after the release below).
            Require(!probe.Contains("At pointer", StringComparison.Ordinal), "the readout reads the hover mid-drag (Ruling 291): " + probe);
            string hold = c.GroupHold ?? "";
            Require(hold.Contains($"{Quantity.Delta(dSpan)} mm from root", StringComparison.Ordinal), "the inspector's applied move has no span term: " + hold);
            rig.Release(rig.Canvas, pointer, origin + new Vector(30, 12));
            PlanReadoutIsTheModels(rig, "after release");
            Require(rig.Canvas.ProbeText?.StartsWith("At pointer", StringComparison.Ordinal) == true,
                "the hover read-out did not return after release: " + rig.Canvas.ProbeText);
            // A second gesture ended by Escape, then an undo: the readout never keeps the drag's Δ or a stale chord.
            var again = rig.Press(rig.Canvas, origin);
            for (int step = 1; step <= 6; step++) rig.Move(rig.Canvas, again, origin + new Vector(3 * step, 1.2 * step));
            rig.Key(rig.Canvas, Avalonia.Input.Key.Escape);
            rig.Pump();
            PlanReadoutIsTheModels(rig, "after Escape");
            c.Undo();
            rig.Settle();
            PlanReadoutIsTheModels(rig, "after the undo");
        });
        Check("GroupDrag_Canvas_Trackpad_TwelveSmallMoves_GlyphUnderPointer_GroupRigid", rig =>
        {
            var c = rig.Controller;
            string before = c.AcceptedSource;
            Pick(c, "trailing", 2, 3, 4);
            rig.Settle();
            var start = new[] { 2, 3, 4 }.Select(index => At(c, "trailing", index)).ToArray();
            var origin = rig.Canvas.ScreenPoint(start[1]);
            var pointer = rig.Press(rig.Canvas, origin);
            Require(c.Selection is Selection.Points { Items.Count: 3 }, "the press dropped the group");
            double worst = 0;
            for (int step = 1; step <= 12; step++)
            {
                var local = origin + new Vector(2.5 * step, 0.7 * step);   // a trackpad: small steps, never a jump
                rig.Move(rig.Canvas, pointer, local);
                if (step < 2) continue;
                worst = Math.Max(worst, Point.Distance(rig.Canvas.ScreenPoint(At(c, "trailing", 3)), local));
            }
            Require(worst <= 2, $"the grabbed glyph is {worst:F2} px from the pointer");
            var delta = (At(c, "trailing", 3).SpanMeters - start[1].SpanMeters, At(c, "trailing", 3).Ordinate - start[1].Ordinate);
            Require(delta.Item1 > 0 && delta.Item2 > 0, "the grabbed point did not follow the pointer");
            for (int member = 0; member < 3; member++)
            {
                var now = At(c, "trailing", member + 2);
                Require(Math.Abs(now.SpanMeters - start[member].SpanMeters - delta.Item1) < 1.1e-6 && Math.Abs(now.Ordinate - start[member].Ordinate - delta.Item2) < 1.1e-6,
                    $"member {member} is not on the one delta");
            }
            rig.Release(rig.Canvas, pointer, origin + new Vector(30, 8.4));
            Require(c.Status.StartsWith("Moved 3 trailing edge points.", StringComparison.Ordinal), "strip: " + c.Status);
            c.Undo();
            Require(c.AcceptedSource == before, "one Undo did not restore");
        });
        Check("GroupDrag_Canvas_ClickCollapses_ContextClickKeepsGroup_DoubleClickRestoresAndFocusesValueRow", rig =>
        {
            var c = rig.Controller;
            Pick(c, "trailing", 2, 3, 4);
            rig.Settle();
            var at = rig.Canvas.ScreenPoint(At(c, "trailing", 3));
            var grabbed = Ref(c, "trailing", 3);
            // A context click on a member keeps the group (the menu is closed again).
            var right = rig.Press(rig.Canvas, at, right: true);
            rig.Release(rig.Canvas, right, at, right: true);
            Require(c.Selection is Selection.Points { Items.Count: 3 }, "a context click dropped the group");
            rig.Canvas.ContextMenu?.Close();
            // A click without a drag collapses on release.
            var click = rig.Press(rig.Canvas, at);
            Require(c.Selection is Selection.Points { Items.Count: 3 }, "the press collapsed the group");
            rig.Release(rig.Canvas, click, at);
            Require(c.Selection is Selection.Points { Items: [var only] } && only == grabbed, "the release did not collapse");
            // The second press of a double-click puts the group back and sends focus to the group's value row.
            var second = rig.Press(rig.Canvas, at, clicks: 2);
            Require(c.Selection is Selection.Points { Items.Count: 3 }, "the double-click lost the group");
            Require(rig.Canvas.LastValueRequest == "group:trailing", "value request: " + rig.Canvas.LastValueRequest);
            Require(Aft(rig).IsKeyboardFocusWithin, "focus is not in the group's value row");
            rig.Release(rig.Canvas, second, at);
            Require(c.Selection is Selection.Points { Items.Count: 3 }, "the double-click's release dropped the group");
        });
        Check("GroupDrag_Keyboard_SelectNudgeTypeToTheGroupRow", rig =>
        {
            // GEO-05 without a pointer: Space and Shift+Space select, arrows nudge as one run, Return goes to the value row.
            var c = rig.Controller;
            string before = c.AcceptedSource;
            var canvas = rig.Canvas;
            canvas.Focus();
            c.Select(new Selection.Foil());
            canvas.FocusPoint(Ref(c, "trailing", 2));
            rig.Key(canvas, Avalonia.Input.Key.Space);
            canvas.FocusPoint(Ref(c, "trailing", 3));
            rig.Key(canvas, Avalonia.Input.Key.Space, KeyModifiers.Shift);
            Require(c.Selection is Selection.Points { Items.Count: 2 }, "Space and Shift+Space did not select two points: " + c.Selection);
            for (int press = 0; press < 3; press++) rig.Key(canvas, Avalonia.Input.Key.Down);
            rig.Key(canvas, Avalonia.Input.Key.Down, up: true);
            rig.Pump();
            Require(Math.Abs(At(c, "trailing", 2).Ordinate - 0.1203) < 1.1e-6 && Math.Abs(At(c, "trailing", 3).Ordinate - 0.1203) < 1.1e-6, "nudged: " + Report(c, "trailing", 2, 3));
            Require(c.Selection is Selection.Points { Items.Count: 2 }, "the nudge dropped the group");
            rig.Key(canvas, Avalonia.Input.Key.Return);   // settle-only: Return on the canvas moves focus to the value row; it starts no commit
            Require(Aft(rig).IsKeyboardFocusWithin, "Return did not go to the value row");
            TypeInto(rig, Aft(rig), "10");
            Require(Math.Abs(At(c, "trailing", 2).Ordinate - 0.010) < 1.1e-6 && Math.Abs(At(c, "trailing", 3).Ordinate - 0.010) < 1.1e-6, "typed: " + Report(c, "trailing", 2, 3));
            c.Undo();
            c.Undo();
            Require(c.AcceptedSource == before, "nudge run and typed entry are two undo steps");
        });
        Check("GroupDrag_Elevation_TwistDomainHold_NamesThePointAndTheReason", rig =>
        {
            // Repair 3: a group held by the twist domain says which point binds, plus the existing reason.
            var c = rig.Controller;
            var free = c.CurveFor("twist")!.Points.Where(point => point.Role is PointRole.Control or PointRole.Anchor && point.Freedom == PointFreedom.Free).Take(2).ToArray();
            c.Select(new Selection.Points(free.Select(point => new PointRef("twist", point.Id)).ToArray()));
            var setup = c.ApplyGroupValueAsync(GroupValueMode.SetTo, GroupValueAxis.Value, 56);
            Pump(setup);
            Require(setup.Result is CommitOutcome.Committed, "fixture: twist 56° refused: " + setup.Result);
            rig.Settle();
            free = free.Select(point => c.CurveFor("twist")!.Points.First(item => item.Id == point.Id)).ToArray();
            var origin = rig.Side.ScreenPoint(free[0]);
            var pointer = rig.Press(rig.Side, origin);
            for (int step = 1; step <= 30; step++) rig.Move(rig.Side, pointer, origin + new Vector(0, -step * 4));
            string probe = rig.Side.ProbeText ?? "";
            Require(c.StatusKind == ReportKind.Warning && c.Status == ElevationView.TwistClampReason, $"the strip shows '{c.Status}' as {c.StatusKind}, not the hold's warning");   // cycle 2, finding 3
            Require(c.GestureBinding is { Kind: "Domain" },"no domain binder: " + c.GestureBinding + " probe=" + probe + " ord=" + string.Join(",", free.Select(p => c.CurveFor("twist")!.Points.First(q => q.Id == p.Id).Ordinate)) + " lim=" + Channels.Unit("twist").DomainLower + ".." + Channels.Unit("twist").DomainUpper);
            Require(probe.Contains(" · held by point ", StringComparison.Ordinal) && probe.Contains(ElevationView.TwistClampReason, StringComparison.Ordinal),
                "the elevation readout does not name the domain hold: " + probe);
            rig.Release(rig.Side, pointer, origin + new Vector(0, -720));
            c.Undo();
        });
        Check("GroupDrag_Elevation_TwistPointsMoveAsOneGroup_ReadoutShowsTheAppliedMove", rig =>
        {
            var c = rig.Controller;
            string before = c.AcceptedSource;
            var free = c.CurveFor("twist")!.Points.Where(point => point.Role is PointRole.Control or PointRole.Anchor && point.Freedom == PointFreedom.Free).Take(2).ToArray();
            Require(free.Length == 2, "fixture: no two free twist points");
            c.Select(new Selection.Points(free.Select(point => new PointRef("twist", point.Id)).ToArray()));
            rig.Settle();
            var side = rig.Side;
            var origin = side.ScreenPoint(free[0]);
            var pointer = rig.Press(side, origin);
            Require(c.Selection is Selection.Points { Items.Count: 2 } && c.GestureGroup is { Count: 2 }, "the press dropped the group in the elevation");
            for (int step = 1; step <= 10; step++) rig.Move(side, pointer, origin + new Vector(0, -2.5 * step));
            var moved = free.Select(point => c.CurveFor("twist")!.Points.First(item => item.Id == point.Id)).ToArray();
            double d0 = moved[0].Ordinate - free[0].Ordinate, d1 = moved[1].Ordinate - free[1].Ordinate;
            Require(Math.Abs(d0) > 1e-4 && Math.Abs(d0 - d1) < 1e-4 && moved[0].SpanMeters == free[0].SpanMeters && moved[1].SpanMeters == free[1].SpanMeters,
                $"twist deltas {d0} / {d1}");
            // Repair 5, 6: the readout leads with the applied value, and it is the value the inspector shows (no one-frame lag).
            string applied = "Applied " + Quantity.WithUnit((d0 >= 0 ? "+" : "") + Quantity.Typed(d0), "°");
            Require(side.ProbeText?.StartsWith(applied, StringComparison.Ordinal) == true, $"the readout is '{side.ProbeText}', wanted it to start '{applied}'");
            Require(c.GroupHold?.StartsWith(applied, StringComparison.Ordinal) == true, $"the inspector says '{c.GroupHold}', not '{applied}'");
            rig.Release(side, pointer, origin + new Vector(0, -25));
            Require(c.Status.StartsWith("Moved 2 twist points.", StringComparison.Ordinal) && !c.Status.Contains("chord", StringComparison.Ordinal), "strip: " + c.Status);
            c.Undo();
            Require(c.AcceptedSource == before, "one Undo did not restore");
        });
    }
}

using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using CfdWorkbench.Desktop.Shell;
using static CfdWorkbench.Desktop.Tests.WindowsUiaTreeTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// FR-004 (WCAG 4.1.2 / 1.3.1, G10): the active rail item and the notebook's current phase pill say so in the UIA tree, not by
/// colour alone. The tree is read OUT of process: this harness re-launches itself as <c>--harness --uia-read &lt;hwnd&gt;</c>,
/// and that child reads the window through the UIA client (IUIAutomation, UIAutomationCore) and prints each element's
/// AutomationId, ItemStatus and owning process id. No in-process AutomationPeer is consulted. Registered from <c>--uia-probe</c>.
/// </summary>
public static unsafe class UiaCurrentStateTests
{
    public const string ReaderMode = "--uia-read-probe";   // "-probe": SelfLaunch runs it bare under a child wrapper, so the reader pid is the reader
    private const string Current = "current";
    private const int MaxDepth = 256, MaxElements = 20_000;

    /// <summary>One element as the reader saw it. <see cref="ToggleState"/> is Off, On, Indeterminate or empty (no toggle pattern).</summary>
    public sealed record ReadNode(string AutomationId, string Name, string ItemStatus, int ProcessId, string ToggleState = "", bool HasKeyboardFocus = false);

    public static void Run()
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("SKIP UiaOutOfProcess_ the UIA client is Windows-only");
            return;
        }
        DesktopChecks.Check("UiaOutOfProcess_RailActiveItem_ReportsCurrent_EveryItemNamed", RailActiveItem);
        DesktopChecks.Check("UiaOutOfProcess_NotebookPhasePill_ReportsCurrent", NotebookPhasePill);
        GuidedUiaTests.Run();
        ReaderNotificationTests.Run();
        LiveRegionUiaTests.Run();
    }

    private static void RailActiveItem() => WithWindow((hwnd, controller) =>
    {
        controller.EnterCad();
        var cad = ReadAfterSettle(hwnd);
        RequireCurrent(cad, "Rail", "RailCadButton", "CAD");
        RequireNamed(cad);
        controller.EnterNotebook();
        RequireCurrent(ReadAfterSettle(hwnd), "Rail", "RailNotebookButton", "Notebook");
    });

    private static void NotebookPhasePill() => WithWindow((hwnd, controller) =>
    {
        controller.EnterNotebook();
        RequireCurrent(ReadAfterSettle(hwnd), "Phase", "PhaseBriefText", "Notebook phase");
    });

    private static Window? current;

    private static IReadOnlyList<ReadNode> ReadAfterSettle(IntPtr hwnd)
    {
        Settle(current!);
        var (nodes, readerPid) = ReadOutOfProcess(hwnd);
        Require(readerPid != Environment.ProcessId, "the UIA reader ran in the app's own process");
        return nodes;
    }

    private static void WithWindow(Action<IntPtr, WorkbenchController> body)
    {
        var window = new MainWindow(null) { Width = 1280, Height = 800, RequestedThemeVariant = ThemeVariant.Light };
        current = window;
        try
        {
            window.Show();
            Settle(window);
            IntPtr hwnd = window.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("MainWindow HWND unavailable");
            var controller = ((ShellHost)window.Content!).Controller;
            DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open example", TimeSpan.FromSeconds(30));
            body(hwnd, controller);
        }
        finally
        {
            window.Close();
            current = null;
        }
    }

    // Exactly one element whose AutomationId starts with `prefix` reports ItemStatus "current", it is `expected`, and it lives in the
    // app's process (the reader's process is another).
    private static void RequireCurrent(IReadOnlyList<ReadNode> nodes, string prefix, string expected, string what)
    {
        var current = nodes.Where(n => n.AutomationId.StartsWith(prefix, StringComparison.Ordinal) && n.ItemStatus == Current).ToList();
        Require(current.Count == 1 && current[0].AutomationId == expected,
            $"{what}: expected only {expected} to report ItemStatus '{Current}' out of process; got [{string.Join(", ", current.Select(n => n.AutomationId))}] " +
            $"of [{string.Join(", ", nodes.Where(n => n.AutomationId.StartsWith(prefix, StringComparison.Ordinal)).Select(n => $"{n.AutomationId}='{n.ItemStatus}'"))}] " +
            $"({nodes.Count} elements; named: {string.Join(" | ", nodes.Where(n => n.AutomationId.Length > 0).Select(n => n.AutomationId).Distinct())})");
        Require(current[0].ProcessId == Environment.ProcessId, $"{what}: {expected} belongs to process {current[0].ProcessId}, not the app");
    }

    // Each rail item is announced by its title, never by its content's type name (WCAG 4.1.2 name).
    private static void RequireNamed(IReadOnlyList<ReadNode> nodes)
    {
        var rail = nodes.Where(n => n.AutomationId.StartsWith("Rail", StringComparison.Ordinal) && n.AutomationId.EndsWith("Button", StringComparison.Ordinal)).ToList();
        var unnamed = rail.Where(n => n.Name.Length == 0 || n.Name.StartsWith("Avalonia.", StringComparison.Ordinal)).ToList();
        Require(rail.Count >= 9 && unnamed.Count == 0, $"rail items without a name: {string.Join(", ", unnamed.Select(n => $"{n.AutomationId}='{n.Name}'"))}");
    }

    internal static (IReadOnlyList<ReadNode> Nodes, int ReaderPid) ReadOutOfProcess(IntPtr hwnd)
    {
        var start = SelfLaunch.StartInfo(ReaderMode);
        start.ArgumentList.Add(hwnd.ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.Environment.Remove("CFD_TEST_ONLY");
        string output = "", error = "";
        int exit = -1, pid = 0;
        var frame = new DispatcherFrame();
        var reader = new Thread(() =>
        {
            try
            {
                using var child = Process.Start(start)!;
                pid = child.Id;
                var stderr = child.StandardError.ReadToEndAsync();
                output = child.StandardOutput.ReadToEnd();
                if (!child.WaitForExit(30_000)) child.Kill();
                error = stderr.GetAwaiter().GetResult();
                exit = child.HasExited ? child.ExitCode : -1;
            }
            finally
            {
                Dispatcher.UIThread.Post(() => frame.Continue = false, DispatcherPriority.Send);
            }
        }) { IsBackground = true, Name = "UiaOutOfProcessReader" };
        reader.Start();
        // The app's UI thread must pump Win32 messages while the child's UIA calls arrive as WM_GETOBJECT.
        Dispatcher.UIThread.PushFrame(frame);
        Require(exit == 0, $"the UIA reader exited {exit}: {error.Trim()}");
        var nodes = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => line.StartsWith("UIA\t", StringComparison.Ordinal))
            .Select(line => line.Split('\t'))
            .Select(f => new ReadNode(f[1], f[2], f[3], int.Parse(f[4], System.Globalization.CultureInfo.InvariantCulture),
                f.Length > 5 ? f[5] : "", f.Length > 6 && f[6] == "1"))
            .ToList();
        foreach (string line in output.Split('\n').Where(l => l.StartsWith("UIAERR", StringComparison.Ordinal)))
            Console.WriteLine("INFO uia-reader " + line.Trim());
        // A capped walk hides whatever lies below the cap, so it is a failed read, never a short one.
        Require(!output.Contains("UIACAP", StringComparison.Ordinal), "the UIA reader hit its depth or element cap; the tree was not read whole");
        Require(nodes.Count > 0, "the UIA reader returned no elements");
        return (nodes, pid);
    }

    /// <summary>
    /// The child: walks the raw UIA view of <paramref name="hwndText"/> through IUIAutomation and prints one
    /// <c>UIA	automationId	name	itemStatus	processId</c> line per element. Returns the exit code.
    /// </summary>
    public static int ReaderMain(string hwndText, bool listen = false, bool cold = false)
    {
        var hwnd = new IntPtr(long.Parse(hwndText, System.Globalization.CultureInfo.InvariantCulture));
        int init = CoInitializeEx(IntPtr.Zero, COINIT_MULTITHREADED);
        try
        {
            // A listener needs IUIAutomation5 (AddNotificationEventHandler, the only handler that receives a notification's words), so
            // it creates CUIAutomation8; IUIAutomation5 derives from IUIAutomation, so slots 0-57 are the same (UIAutomationClient.h).
            Guid clsid = listen ? CLSID_CUIAutomation8 : CLSID_CUIAutomation, iid = listen ? IID_IUIAutomation5 : IID_IUIAutomation;
            int hr = CoCreateInstance(ref clsid, IntPtr.Zero, CLSCTX_INPROC_SERVER, ref iid, out void* uia);
            if (hr < 0 || uia is null) { Console.Error.WriteLine($"CoCreateInstance 0x{hr:X8}"); return 2; }
            void* walker = null, root = null;
            // IUIAutomation::get_RawViewWalker (slot 16), ElementFromHandle (slot 6)
            if (((delegate* unmanaged[Stdcall]<void*, void**, int>)VTable(uia)[16])(uia, &walker) < 0 || walker is null) return 3;
            // HWND 0 is the desktop (IUIAutomation::GetRootElement, slot 5): a listener for a window that opens during the flow. The
            // desktop is not walked.
            if (hwnd == IntPtr.Zero
                    ? ((delegate* unmanaged[Stdcall]<void*, void**, int>)VTable(uia)[5])(uia, &root) < 0 || root is null
                    : ((delegate* unmanaged[Stdcall]<void*, IntPtr, void**, int>)VTable(uia)[6])(uia, hwnd, &root) < 0 || root is null) return 4;
            int count = 0;
            // A cold listener (Ruling 323) holds only the window element, as a screen reader that has the window and has reached
            // nothing in it: no walk, so no Avalonia node exists below the root.
            if (hwnd != IntPtr.Zero && !cold) Visit(walker, root, 0, ref count);
            if (listen) Listen(uia, root);
            static void Visit(void* walker, void* elem, int depth, ref int count)
            {
                // The dock host nests the notebook's controls about 41 raw-view levels deep: the caps sit well above that, and
                // hitting one is reported (UIACAP) so the parent fails rather than reading a truncated tree.
                if (depth > MaxDepth || count >= MaxElements) { Console.WriteLine($"UIACAP\tdepth={depth}\tcount={count}"); return; }
                count++;
                void** vt = VTable(elem);
                int processId = 0;
                ((delegate* unmanaged[Stdcall]<void*, int*, int>)vt[20])(elem, &processId);   // get_CurrentProcessId
                string name = ReadBstr(elem, vt[23]), automationId = ReadBstr(elem, vt[29]), itemStatus = ReadBstr(elem, vt[42]);
                int focus = 0;
                ((delegate* unmanaged[Stdcall]<void*, int*, int>)vt[26])(elem, &focus);   // get_CurrentHasKeyboardFocus
                Console.WriteLine($"UIA\t{Clean(automationId)}\t{Clean(name)}\t{Clean(itemStatus)}\t{processId}\t{ToggleStateOf(elem, vt)}\t{(focus != 0 ? 1 : 0)}");
                void* child = null;
                // IUIAutomationTreeWalker::GetFirstChildElement (slot 4), GetNextSiblingElement (slot 6)
                int childHr = ((delegate* unmanaged[Stdcall]<void*, void*, void**, int>)VTable(walker)[4])(walker, elem, &child);
                if (childHr < 0) Console.WriteLine($"UIAERR	{Clean(automationId)}	0x{childHr:X8}");
                while (child is not null)
                {
                    Visit(walker, child, depth + 1, ref count);
                    void* next = null;
                    ((delegate* unmanaged[Stdcall]<void*, void*, void**, int>)VTable(walker)[6])(walker, child, &next);
                    Release(child);
                    child = next;
                }
            }
            Release(root); Release(walker); Release(uia);
            return 0;
        }
        finally
        {
            if (init is 0 or 1) CoUninitialize();
        }
    }

    /// <summary>One UIA event the listening reader received: its event id and the sender's AutomationId and Name.</summary>
    /// <c>Late</c>: it arrived after the parent's STOP; <c>Milliseconds</c>: when, counted from UIAREADY.
    /// <c>Kind</c>, <c>Processing</c>, <c>Activity</c>: a Notification event's NotificationKind, NotificationProcessing and
    /// activityId (its <c>Name</c> is the displayString), and <c>SenderWindow</c> the sender's own HWND; -1, empty and 0 for any
    /// other event.
    public sealed record ReadEvent(int EventId, string AutomationId, string Name, bool Late = false, long Milliseconds = -1,
        int Kind = -1, int Processing = -1, string Activity = "", long SenderWindow = 0);

    public const string ListenFlag = "--listen";

    /// <summary>The cold listener (Ruling 323): the window element from its HWND, no walk, then listen.</summary>
    public const string ColdListenFlag = "--listen-cold";

    /// <summary>How long the reader may take to hear the barrier: a circuit breaker; its firing fails the row.</summary>
    internal static readonly TimeSpan BarrierLimit = TimeSpan.FromSeconds(20);
    public const int LiveRegionChangedEventId = 20024, NotificationEventId = 20035, NamePropertyId = 30005, ToggleStatePropertyId = 30086,
        FocusChangedEventId = 20005;

    /// <summary>Not a UIA event: the element that holds keyboard focus when the listener stops.</summary>
    public const int FocusAtStopId = 0;

    /// <summary>
    /// Reads the tree out of process, then keeps the reader subscribed to LiveRegionChanged and Notification events on the whole
    /// window while <paramref name="trigger"/> runs on the UI thread. The trigger runs only after the reader prints UIAREADY (its
    /// handlers are registered); the reader stops when the trigger has returned and the window has settled. Returns the events
    /// the other process received, the tree it read after the trigger and each subscription's HRESULT.
    /// <para>
    /// With <paramref name="barrier"/>, the reader stops only when it has received an event whose Name holds the token the barrier
    /// raised after the settle. The reader's handler reads each sender's Name and AutomationId by calling back into this
    /// process's UI thread, which serves those calls only once the trigger's callback returns; under load that took longer than
    /// the old fixed 250 ms after STOP, and rows read "silent" while the overlay announcer of that time held the words (track E7, measured:
    /// every event of the row arrived after STOP). UIA delivers one client's events in order (Inferred), so the token's arrival
    /// means every earlier event arrived. A barrier not heard in <see cref="BarrierLimit"/> fails the row as a deaf listener.
    /// </para>
    /// </summary>
    internal static (IReadOnlyList<ReadEvent> Events, IReadOnlyList<string> Subscriptions, int ReaderPid) ListenOutOfProcess(
        IntPtr hwnd, Action trigger, Action settle, Func<string>? barrier = null, bool cold = false)
    {
        var start = SelfLaunch.StartInfo(ReaderMode);
        start.ArgumentList.Add(hwnd.ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add(cold ? ColdListenFlag : ListenFlag);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.RedirectStandardInput = true;
        start.Environment.Remove("CFD_TEST_ONLY");
        var lines = new List<string>();
        string error = "";
        int exit = -1, pid = 0;
        Exception? failure = null;
        bool barrierMissed = false;
        var frame = new DispatcherFrame();
        var reader = new Thread(() =>
        {
            try
            {
                using var child = Process.Start(start)!;
                pid = child.Id;
                var stderr = child.StandardError.ReadToEndAsync();
                int stopped = 0;
                string? token = null;
                void Stop()
                {
                    if (Interlocked.Exchange(ref stopped, 1) != 0) return;
                    child.StandardInput.WriteLine("STOP");
                    child.StandardInput.Flush();
                }
                using var limit = new Timer(_ => { barrierMissed = token is not null; Stop(); });
                while (child.StandardOutput.ReadLine() is { } line)
                {
                    lock (lines) lines.Add(line);
                    if (Volatile.Read(ref token) is { } t && line.StartsWith("UIAEVENT\t", StringComparison.Ordinal) && line.Contains(t, StringComparison.Ordinal))
                        Stop();
                    if (line != "UIAREADY") continue;
                    Dispatcher.UIThread.Post(() =>
                    {
                        try
                        {
                            trigger();
                            settle();
                            if (barrier is not null)
                            {
                                Volatile.Write(ref token, barrier());
                                limit.Change(BarrierLimit, Timeout.InfiniteTimeSpan);
                                return;   // the reader stops when the token arrives; this thread now serves its calls
                            }
                        }
                        catch (Exception ex) { failure = ex; }
                        Stop();
                    });
                }
                if (!child.WaitForExit(30_000)) child.Kill();
                error = stderr.GetAwaiter().GetResult();
                exit = child.HasExited ? child.ExitCode : -1;
            }
            finally
            {
                Dispatcher.UIThread.Post(() => frame.Continue = false, DispatcherPriority.Send);
            }
        }) { IsBackground = true, Name = "UiaOutOfProcessListener" };
        reader.Start();
        Dispatcher.UIThread.PushFrame(frame);
        if (failure is not null) throw new InvalidOperationException("the trigger failed while the reader listened", failure);
        Require(!barrierMissed, $"the reader did not hear the barrier in {BarrierLimit.TotalSeconds:F0} s: its events are not all in");
        Require(exit == 0, $"the UIA listener exited {exit}: {error.Trim()}");
        string[] output;
        lock (lines) output = lines.ToArray();
        Require(output.Contains("UIAREADY"), "the UIA listener never registered its handlers");
        int stopAt = Array.FindIndex(output, l => l.StartsWith("UIASTOP", StringComparison.Ordinal));
        var events = output.Select((l, i) => (Fields: l.Split('\t'), Late: stopAt >= 0 && i > stopAt))
            .Where(x => x.Fields[0] == "UIAEVENT")
            .Select(x => new ReadEvent(int.Parse(x.Fields[1], System.Globalization.CultureInfo.InvariantCulture), x.Fields[2], x.Fields[3], x.Late,
                x.Fields.Length > 4 ? long.Parse(x.Fields[4], System.Globalization.CultureInfo.InvariantCulture) : -1,
                x.Fields.Length > 6 ? int.Parse(x.Fields[5], System.Globalization.CultureInfo.InvariantCulture) : -1,
                x.Fields.Length > 6 ? int.Parse(x.Fields[6], System.Globalization.CultureInfo.InvariantCulture) : -1,
                x.Fields.Length > 7 ? x.Fields[7] : "",
                x.Fields.Length > 8 ? long.Parse(x.Fields[8], System.Globalization.CultureInfo.InvariantCulture) : 0)).ToList();
        var subscriptions = output.Where(l => l.StartsWith("UIASUB\t", StringComparison.Ordinal)).ToList();
        return (events, subscriptions, pid);
    }

    // The listening child: registers one IUIAutomationEventHandler (a four-slot vtable over UnmanagedCallersOnly functions) for
    // LiveRegionChanged and Notification on the window's subtree, prints UIAREADY, prints one UIAEVENT line per event received
    // (on UIA's MTA threads) and returns when the parent writes a line to stdin.
    private static void Listen(void* uia, void* root)
    {
        var vtable = (void**)NativeMemory.Alloc(4, (nuint)sizeof(void*));
        vtable[0] = (delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)&HandlerQueryInterface;
        vtable[1] = (delegate* unmanaged[Stdcall]<void*, uint>)&HandlerAddRef;
        vtable[2] = (delegate* unmanaged[Stdcall]<void*, uint>)&HandlerRelease;
        vtable[3] = (delegate* unmanaged[Stdcall]<void*, void*, int, int>)&HandleAutomationEvent;
        var handler = (void**)NativeMemory.Alloc(1, (nuint)sizeof(void*));
        handler[0] = vtable;
        const int TreeScopeSubtree = 7;
        // IUIAutomation::AddAutomationEventHandler (slot 32): eventId, element, scope, cacheRequest, handler.
        int liveHr = ((delegate* unmanaged[Stdcall]<void*, int, void*, int, void*, void*, int>)VTable(uia)[32])(
            uia, LiveRegionChangedEventId, root, TreeScopeSubtree, null, handler);
        Console.WriteLine($"UIASUB\t{LiveRegionChangedEventId}\t0x{liveHr:X8}");
        // Notification through IUIAutomationNotificationEventHandler, which carries the words, kind, processing and activityId.
        var notificationVtable = (void**)NativeMemory.Alloc(4, (nuint)sizeof(void*));
        notificationVtable[0] = (delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)&NotificationHandlerQueryInterface;
        notificationVtable[1] = (delegate* unmanaged[Stdcall]<void*, uint>)&HandlerAddRef;
        notificationVtable[2] = (delegate* unmanaged[Stdcall]<void*, uint>)&HandlerRelease;
        notificationVtable[3] = (delegate* unmanaged[Stdcall]<void*, void*, int, int, IntPtr, IntPtr, int>)&HandleNotificationEvent;
        var notificationHandler = (void**)NativeMemory.Alloc(1, (nuint)sizeof(void*));
        notificationHandler[0] = notificationVtable;
        // IUIAutomation5::AddNotificationEventHandler (slot 68: 3 IUnknown + 55 IUIAutomation + 6 IUIAutomation2 + 2 IUIAutomation3
        // + 2 IUIAutomation4; UIAutomationClient.h, SDK 10.0.26100): element, scope, cacheRequest, handler.
        int notificationHr = ((delegate* unmanaged[Stdcall]<void*, void*, int, void*, void*, int>)VTable(uia)[68])(
            uia, root, TreeScopeSubtree, null, notificationHandler);
        Console.WriteLine($"UIASUB\t{NotificationEventId}\t0x{notificationHr:X8}");
        // The positive control: Name property changes on the same subtree, through IUIAutomationPropertyChangedEventHandler. The
        // flow changes many names (the status line, the answer), so a listener that hears none of them is broken, not quiet.
        var propertyVtable = (void**)NativeMemory.Alloc(4, (nuint)sizeof(void*));
        propertyVtable[0] = (delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)&PropertyHandlerQueryInterface;
        propertyVtable[1] = (delegate* unmanaged[Stdcall]<void*, uint>)&HandlerAddRef;
        propertyVtable[2] = (delegate* unmanaged[Stdcall]<void*, uint>)&HandlerRelease;
        propertyVtable[3] = (delegate* unmanaged[Stdcall]<void*, void*, int, byte*, int>)&HandlePropertyChangedEvent;
        var propertyHandler = (void**)NativeMemory.Alloc(1, (nuint)sizeof(void*));
        propertyHandler[0] = propertyVtable;
        int* properties = stackalloc int[] { NamePropertyId, ToggleStatePropertyId };
        // IUIAutomation::AddPropertyChangedEventHandlerNativeArray (slot 34): element, scope, cacheRequest, handler, ids, count.
        int propertyHr = ((delegate* unmanaged[Stdcall]<void*, void*, int, void*, void*, int*, int, int>)VTable(uia)[34])(
            uia, root, TreeScopeSubtree, null, propertyHandler, properties, 2);
        Console.WriteLine($"UIASUB\t{NamePropertyId}\t0x{propertyHr:X8}");
        // Focus moves during the flow: a text that took focus was read then, even if the user moved on before the flow ended.
        var focusVtable = (void**)NativeMemory.Alloc(4, (nuint)sizeof(void*));
        focusVtable[0] = (delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)&FocusHandlerQueryInterface;
        focusVtable[1] = (delegate* unmanaged[Stdcall]<void*, uint>)&HandlerAddRef;
        focusVtable[2] = (delegate* unmanaged[Stdcall]<void*, uint>)&HandlerRelease;
        focusVtable[3] = (delegate* unmanaged[Stdcall]<void*, void*, int>)&HandleFocusChangedEvent;
        var focusHandler = (void**)NativeMemory.Alloc(1, (nuint)sizeof(void*));
        focusHandler[0] = focusVtable;
        // IUIAutomation::AddFocusChangedEventHandler (slot 39): cacheRequest, handler.
        int focusHr = ((delegate* unmanaged[Stdcall]<void*, void*, void*, int>)VTable(uia)[39])(uia, null, focusHandler);
        Console.WriteLine($"UIASUB\t{FocusChangedEventId}\t0x{focusHr:X8}");
        Console.WriteLine("UIAREADY");
        Console.Out.Flush();
        Since.Start();
        Console.In.ReadLine();
        Console.WriteLine($"UIASTOP\t{Since.ElapsedMilliseconds}");
        // Where keyboard focus is when the flow ends (IUIAutomation::GetFocusedElement, slot 8), without a second walk.
        void* focused = null;
        if (((delegate* unmanaged[Stdcall]<void*, void**, int>)VTable(uia)[8])(uia, &focused) >= 0 && focused is not null)
        {
            Console.WriteLine($"UIAEVENT\t{FocusAtStopId}\t{Clean(ReadBstr(focused, VTable(focused)[29]))}\t\t{Since.ElapsedMilliseconds}");
            Release(focused);
        }
        Thread.Sleep(250);   // without a barrier, an event raised just before the parent's STOP is still in flight on UIA's thread
        Console.WriteLine("UIAEND");
    }

    private static readonly Guid IidUnknown = new("00000000-0000-0000-C000-000000000046");
    private static readonly Guid IidAutomationEventHandler = new("146C3C17-F12E-4E22-8C27-F894B9B79C69");
    private static readonly Guid IidAgileObject = new("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90");
    private static readonly Guid IidPropertyChangedEventHandler = new("40CD37D4-C756-4B0C-8C6F-BDDFEEB13B50");

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static int PropertyHandlerQueryInterface(void* self, Guid* iid, void** result)
    {
        if (*iid == IidUnknown || *iid == IidPropertyChangedEventHandler || *iid == IidAgileObject)
        {
            *result = self;
            return 0;
        }
        *result = null;
        return unchecked((int)0x80004002);   // E_NOINTERFACE
    }

    // The VARIANT argument is 24 bytes, so both x64 and ARM64 pass it by address.
    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static int HandlePropertyChangedEvent(void* self, void* sender, int propertyId, byte* newValue)
    {
        try
        {
            void** vt = VTable(sender);
            Console.WriteLine($"UIAEVENT\t{propertyId}\t{Clean(ReadBstr(sender, vt[29]))}\t{Clean(ReadBstr(sender, vt[23]))}\t{Since.ElapsedMilliseconds}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"UIAEVENT\t{propertyId}\t?\t{Clean(ex.GetType().Name)}");
        }
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static int HandlerQueryInterface(void* self, Guid* iid, void** result)
    {
        if (*iid == IidUnknown || *iid == IidAutomationEventHandler || *iid == IidAgileObject)
        {
            *result = self;
            return 0;
        }
        *result = null;
        return unchecked((int)0x80004002);   // E_NOINTERFACE
    }

    // The handler lives until the process exits, so the reference count is not tracked.
    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static uint HandlerAddRef(void* self) => 2;

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static uint HandlerRelease(void* self) => 1;

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static int HandleAutomationEvent(void* self, void* sender, int eventId) => PrintEvent(sender, eventId);

    // UIAutomationClient.h (SDK 10.0.26100): CUIAutomation8, IUIAutomation5, IUIAutomationNotificationEventHandler.
    private static readonly Guid CLSID_CUIAutomation8 = new("E22AD333-B25F-460C-83D0-0581107395C9");
    private static readonly Guid IID_IUIAutomation5 = new("25F700C8-D816-4057-A9DC-3CBDEE77E256");
    private static readonly Guid IidNotificationEventHandler = new("C7CB2637-E6C2-4D0C-85DE-4948C02175C7");

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static int NotificationHandlerQueryInterface(void* self, Guid* iid, void** result)
    {
        if (*iid == IidUnknown || *iid == IidNotificationEventHandler || *iid == IidAgileObject)
        {
            *result = self;
            return 0;
        }
        *result = null;
        return unchecked((int)0x80004002);   // E_NOINTERFACE
    }

    // HandleNotificationEvent(sender, NotificationKind, NotificationProcessing, BSTR displayString, BSTR activityId): one line
    // UIAEVENT 20035 senderAutomationId displayString ms kind processing activityId. The BSTRs are the caller's ([in]).
    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static int HandleNotificationEvent(void* self, void* sender, int kind, int processing, IntPtr display, IntPtr activity)
    {
        try
        {
            string automationId = sender is null ? "" : ReadBstr(sender, VTable(sender)[29]);
            string words = display == IntPtr.Zero ? "" : Marshal.PtrToStringBSTR(display);
            string activityId = activity == IntPtr.Zero ? "" : Marshal.PtrToStringBSTR(activity);
            // IUIAutomationElement::get_CurrentNativeWindowHandle (slot 36, UIAutomationClient.h): the sender's own HWND, so the parent
            // can tell the window's root element from an element inside it (which has none).
            IntPtr senderHwnd = IntPtr.Zero;
            if (sender is not null) ((delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)VTable(sender)[36])(sender, &senderHwnd);
            Console.WriteLine($"UIAEVENT\t{NotificationEventId}\t{Clean(automationId)}\t{Clean(words)}\t{Since.ElapsedMilliseconds}\t{kind}\t{processing}\t{Clean(activityId)}\t{senderHwnd.ToInt64()}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"UIAEVENT\t{NotificationEventId}\t?\t{Clean(ex.GetType().Name)}\t{Since.ElapsedMilliseconds}");
        }
        return 0;
    }

    private static readonly Guid IidFocusChangedEventHandler = new("C270F6B5-5C69-4290-9745-7A7F97169468");

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static int FocusHandlerQueryInterface(void* self, Guid* iid, void** result)
    {
        if (*iid == IidUnknown || *iid == IidFocusChangedEventHandler || *iid == IidAgileObject)
        {
            *result = self;
            return 0;
        }
        *result = null;
        return unchecked((int)0x80004002);   // E_NOINTERFACE
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static int HandleFocusChangedEvent(void* self, void* sender) => PrintEvent(sender, FocusChangedEventId);

    private static int PrintEvent(void* sender, int eventId)
    {
        try
        {
            void** vt = VTable(sender);
            Console.WriteLine($"UIAEVENT\t{eventId}\t{Clean(ReadBstr(sender, vt[29]))}\t{Clean(ReadBstr(sender, vt[23]))}\t{Since.ElapsedMilliseconds}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"UIAEVENT\t{eventId}\t?\t{Clean(ex.GetType().Name)}\t{Since.ElapsedMilliseconds}");
        }
        return 0;
    }

    private static readonly Stopwatch Since = new();

    // IUIAutomationElement::GetCurrentPropertyValue (slot 10) for UIA_ToggleToggleStatePropertyId: a VT_I4 0/1/2 when the element
    // supports the toggle pattern, else the "not supported" sentinel (printed empty). The VARIANT is 24 bytes on 64-bit Windows.
    private static string ToggleStateOf(void* elem, void** vt)
    {
        const ushort VtI4 = 3;
        byte* variant = stackalloc byte[24];
        new Span<byte>(variant, 24).Clear();
        if (((delegate* unmanaged[Stdcall]<void*, int, byte*, int>)vt[10])(elem, ToggleStatePropertyId, variant) < 0) return "";
        string state = *(ushort*)variant == VtI4 ? *(int*)(variant + 8) switch { 0 => "Off", 1 => "On", 2 => "Indeterminate", _ => "" } : "";
        VariantClear(variant);
        return state;
    }

    [System.Runtime.InteropServices.DllImport("oleaut32.dll")]
    private static extern int VariantClear(byte* variant);

    private static string Clean(string text) => text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

    private static void Settle(Window window)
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
        if (!condition) throw new Exception(message);
    }
}

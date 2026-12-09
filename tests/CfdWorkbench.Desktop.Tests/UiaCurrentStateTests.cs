using System.Diagnostics;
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
    public static int ReaderMain(string hwndText)
    {
        var hwnd = new IntPtr(long.Parse(hwndText, System.Globalization.CultureInfo.InvariantCulture));
        int init = CoInitializeEx(IntPtr.Zero, COINIT_MULTITHREADED);
        try
        {
            Guid clsid = CLSID_CUIAutomation, iid = IID_IUIAutomation;
            int hr = CoCreateInstance(ref clsid, IntPtr.Zero, CLSCTX_INPROC_SERVER, ref iid, out void* uia);
            if (hr < 0 || uia is null) { Console.Error.WriteLine($"CoCreateInstance 0x{hr:X8}"); return 2; }
            void* walker = null, root = null;
            // IUIAutomation::get_RawViewWalker (slot 16), ElementFromHandle (slot 6)
            if (((delegate* unmanaged[Stdcall]<void*, void**, int>)VTable(uia)[16])(uia, &walker) < 0 || walker is null) return 3;
            if (((delegate* unmanaged[Stdcall]<void*, IntPtr, void**, int>)VTable(uia)[6])(uia, hwnd, &root) < 0 || root is null) return 4;
            int count = 0;
            Visit(walker, root, 0, ref count);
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

    // IUIAutomationElement::GetCurrentPropertyValue (slot 10) for UIA_ToggleToggleStatePropertyId: a VT_I4 0/1/2 when the element
    // supports the toggle pattern, else the "not supported" sentinel (printed empty). The VARIANT is 24 bytes on 64-bit Windows.
    private static string ToggleStateOf(void* elem, void** vt)
    {
        const int ToggleStatePropertyId = 30086;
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

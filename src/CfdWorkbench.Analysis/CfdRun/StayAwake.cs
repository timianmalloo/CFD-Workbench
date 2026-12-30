using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>
/// Keeps Windows out of idle sleep while a CFD run is going. On a Modern Standby laptop the idle timeout turns the display off and
/// the solve in WSL stalls with it, and a system-required request does not stop that, so this holds a display-required power
/// request: the screen stays on until it is disposed. A closed lid or the power button still suspends the computer.
/// </summary>
internal sealed partial class StayAwake : IDisposable
{
    private const uint SimpleReason = 0x1;
    private const int DisplayRequired = 0;

    private static int held;

    private readonly SafeFileHandle request;
    private int disposed;

    private StayAwake(SafeFileHandle request) => this.request = request;

    /// <summary>The requests this process holds now. Windows reports only the whole machine's state, which other programs set too.</summary>
    internal static int Held => Volatile.Read(ref held);

    /// <summary>Holds the request, or returns null when Windows refuses it or the host is not Windows; the run goes on without it.</summary>
    public static StayAwake? Hold(string reason)
    {
        if (!OperatingSystem.IsWindows()) return null;
        IntPtr text = Marshal.StringToHGlobalUni(reason);
        try
        {
            var context = new ReasonContext { Flags = SimpleReason, Reason = text };
            var handle = PowerCreateRequest(in context);
            if (!handle.IsInvalid && PowerSetRequest(handle, DisplayRequired))
            {
                Interlocked.Increment(ref held);
                return new StayAwake(handle);
            }
            handle.Dispose();
            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(text);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        // Balance PowerSetRequest before closing. Windows can defer cleanup of a closed handle.
        if (!request.IsInvalid && !request.IsClosed) PowerClearRequest(request, DisplayRequired);
        Interlocked.Decrement(ref held);
        request.Dispose();
    }

    /// <summary>REASON_CONTEXT; the last two fields pad the union to its detailed form's size.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ReasonContext
    {
        public uint Version;
        public uint Flags;
        public IntPtr Reason;
        public IntPtr Unused1;
        public IntPtr Unused2;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle PowerCreateRequest(in ReasonContext context);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PowerSetRequest(SafeFileHandle request, int type);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PowerClearRequest(SafeFileHandle request, int type);
}

using System.Runtime.InteropServices;

namespace CfdWorkbench.Azure;

/// <summary>Encrypts bytes for the current Windows account with the system's data protection, so that no key of ours exists.</summary>
internal static unsafe partial class AccountProtection
{
    // https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata: CRYPTPROTECT_UI_FORBIDDEN = 0x1
    private const uint NoWindow = 0x1;

    // Bound into the encryption, so that another program's protected bytes do not open as this store.
    private static ReadOnlySpan<byte> Purpose => "cfdw-azure-places/1"u8;

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob { internal uint Length; internal byte* Data; }

    public static byte[] Protect(ReadOnlySpan<byte> clear) => Run(clear, protect: true) ?? throw new InvalidOperationException("Windows did not encrypt the store, error " + Marshal.GetLastPInvokeError() + ".");

    /// <summary>The clear bytes, or null when these are not bytes that this account protected for this purpose.</summary>
    public static byte[]? Unprotect(ReadOnlySpan<byte> sealedBytes) => Run(sealedBytes, protect: false);

    private static byte[]? Run(ReadOnlySpan<byte> input, bool protect)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        fixed (byte* data = input)
        fixed (byte* purpose = Purpose)
        {
            var from = new Blob { Length = (uint)input.Length, Data = data };
            var bound = new Blob { Length = (uint)Purpose.Length, Data = purpose };
            Blob to = default;
            int done = protect
                ? CryptProtectData(&from, null, &bound, 0, 0, NoWindow, &to)
                : CryptUnprotectData(&from, 0, &bound, 0, 0, NoWindow, &to);
            if (done == 0) return null;
            var result = new Span<byte>(to.Data, checked((int)to.Length));
            try { return result.ToArray(); }
            finally
            {
                result.Clear();
                Marshal.FreeHGlobal((nint)to.Data);   // LocalFree, as the page asks
            }
        }
    }

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int CryptProtectData(Blob* dataIn, char* description, Blob* entropy, nint reserved, nint prompt, uint flags, Blob* dataOut);

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int CryptUnprotectData(Blob* dataIn, nint description, Blob* entropy, nint reserved, nint prompt, uint flags, Blob* dataOut);
}

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using CfdWorkbench.Core.Assistant;

namespace CfdWorkbench.Persistence.Assistant;

/// <summary>
/// OS-native BYOK API key store (docs/design/byok-assistants.md §3.1, C1, spec A6 AI-01).
/// <para>
/// Windows: Win32 Credential Manager (<c>advapi32.dll</c> loaded strictly from <c>System32</c>) using
/// DPAPI-protected <c>CRED_TYPE_GENERIC</c> (<c>CRED_PERSIST_LOCAL_MACHINE</c>), <c>&lt;= 2560</c> byte cap,
/// <c>CredFree</c> in <c>finally</c>, and <see cref="CryptographicOperations.ZeroMemory"/> on secret buffers.
/// </para>
/// <para>
/// Unsupported OS: fails closed with <c>CRED-UNSUPPORTED-OS</c>. Zero plaintext file fallback and zero
/// environment-variable reads anywhere.
/// </para>
/// </summary>
public sealed partial class OsCredentialStore : ICredentialStore
{
    public const string DefaultTargetPrefix = "CfdWorkbench/BYOK";
    public const int MaxCredentialBlobBytes = 2_560;
    private const string CredentialUserName = "cfd-workbench";
    private const string CredentialComment = "CFD-Workbench BYOK API key";

    private readonly string targetPrefix;

    public OsCredentialStore(string targetPrefix = DefaultTargetPrefix)
    {
        if (string.IsNullOrWhiteSpace(targetPrefix))
            throw new ArgumentException("Target prefix is required.", nameof(targetPrefix));
        string trimmed = targetPrefix.Trim();
        foreach (char c in trimmed)
        {
            if (c < 0x20 || c == 0x7F || c == '"' || c == '\\')
                throw new ArgumentException("Target prefix contains disallowed characters.", nameof(targetPrefix));
        }
        this.targetPrefix = trimmed;
    }

    public bool IsSupported => OperatingSystem.IsWindows();

    public bool HasKey(AssistantProviderKind providerKind)
    {
        _ = ProviderSlug(providerKind);
        if (OperatingSystem.IsWindows())
            return WindowsHasKey(TargetName(providerKind));
        return false;
    }

    public CredentialStoreResult ReadKey(AssistantProviderKind providerKind)
    {
        if (!Enum.IsDefined(providerKind))
            return new(false, null, AssistantSettings.UnknownProviderCode, "Unknown assistant provider.");
        if (OperatingSystem.IsWindows())
        {
            var read = WindowsReadKey(TargetName(providerKind));
            // A shorter one can stand there from before the limit. It is not used, because no record could be kept free of it.
            return read.Succeeded && read.Secret?.Trim().Length < AssistantSettings.MinKeyLength
                ? new(false, null, "CRED-TOO-SHORT", $"An API key has at least {AssistantSettings.MinKeyLength} characters.") : read;
        }
        return UnsupportedOs();
    }

    public CredentialStoreResult WriteKey(AssistantProviderKind providerKind, string apiKey)
    {
        if (!Enum.IsDefined(providerKind))
            return new(false, null, AssistantSettings.UnknownProviderCode, "Unknown assistant provider.");
        if (!IsSupported)
            return UnsupportedOs();

        string trimmed = (apiKey ?? "").Trim();
        if (trimmed.Length == 0)
            return new CredentialStoreResult(false, null, "CRED-EMPTY", "Enter an API key before saving.");

        if (trimmed.Length < AssistantSettings.MinKeyLength)
            return new CredentialStoreResult(false, null, "CRED-TOO-SHORT", $"An API key has at least {AssistantSettings.MinKeyLength} characters.");

        foreach (char c in trimmed)
        {
            if (c <= 0x20 || c == 0x7F || char.IsWhiteSpace(c) || char.IsControl(c))
                return new CredentialStoreResult(false, null, "CRED-INVALID", "API key contains unsupported whitespace or control characters.");
        }

        byte[] secretBytes = Encoding.UTF8.GetBytes(trimmed);
        try
        {
            if (secretBytes.Length > MaxCredentialBlobBytes)
            {
                return new CredentialStoreResult(
                    false,
                    null,
                    "CRED-TOO-LARGE",
                    "API key exceeds the 2560-byte OS credential store limit.");
            }

            string target = TargetName(providerKind);
            if (OperatingSystem.IsWindows())
                return WindowsWriteKey(target, secretBytes);
            return UnsupportedOs();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secretBytes);
        }
    }

    public CredentialStoreResult DeleteKey(AssistantProviderKind providerKind)
    {
        if (!Enum.IsDefined(providerKind))
            return new(false, null, AssistantSettings.UnknownProviderCode, "Unknown assistant provider.");
        if (OperatingSystem.IsWindows())
            return WindowsDeleteKey(TargetName(providerKind));
        return UnsupportedOs();
    }

    public string TargetName(AssistantProviderKind providerKind) =>
        $"{targetPrefix}/{ProviderSlug(providerKind)}";

    private static string ProviderSlug(AssistantProviderKind providerKind) => providerKind switch
    {
        AssistantProviderKind.Anthropic => "anthropic",
        AssistantProviderKind.OpenAiCompatible => "openai-compatible",
        AssistantProviderKind.GoogleGemini => "google-gemini",
        AssistantProviderKind.XaiGrok => "xai-grok",
        _ => throw new Core.ContractError(AssistantSettings.UnknownProviderCode)
    };

    private static CredentialStoreResult UnsupportedOs() => new(
        Succeeded: false,
        Secret: null,
        ErrorCode: "CRED-UNSUPPORTED-OS",
        Message: "OS credential store is unavailable on this platform. Keys are never stored in files or environment variables.");

    // ---- Windows Credential Manager (advapi32.dll, DPAPI-protected generic credential) ----

    [SupportedOSPlatform("windows")]
    private static unsafe bool WindowsHasKey(string targetName)
    {
        if (WindowsCredNative.CredReadW(targetName, WindowsCredNative.CredTypeGeneric, 0, out nint ptr) == 0)
            return false;

        try
        {
            var cred = *(WindowsCredNative.NativeCredential*)ptr;
            return cred.CredentialBlob != 0 &&
                   cred.CredentialBlobSize > 0 &&
                   cred.CredentialBlobSize <= MaxCredentialBlobBytes;
        }
        finally
        {
            if (ptr != 0)
                WindowsCredNative.CredFree(ptr);
        }
    }

    [SupportedOSPlatform("windows")]
    private static unsafe CredentialStoreResult WindowsReadKey(string targetName)
    {
        if (WindowsCredNative.CredReadW(targetName, WindowsCredNative.CredTypeGeneric, 0, out nint ptr) == 0)
        {
            int err = Marshal.GetLastPInvokeError();
            if (err == WindowsCredNative.ErrorNotFound)
                return new CredentialStoreResult(false, null, "CRED-NOT-FOUND", "No API key configured.");
            return new CredentialStoreResult(false, null, "CRED-READ-FAILED", $"OS credential read failed (Win32 {err}).");
        }

        try
        {
            var cred = *(WindowsCredNative.NativeCredential*)ptr;
            if (cred.CredentialBlob == 0 || cred.CredentialBlobSize == 0)
                return new CredentialStoreResult(false, null, "CRED-NOT-FOUND", "No API key configured.");
            if (cred.CredentialBlobSize > MaxCredentialBlobBytes)
                return new CredentialStoreResult(false, null, "CRED-TOO-LARGE", "Stored credential exceeds the 2560-byte limit.");

            byte[] managed = new byte[cred.CredentialBlobSize];
            try
            {
                new ReadOnlySpan<byte>((void*)cred.CredentialBlob, managed.Length).CopyTo(managed);
                string secret = Encoding.UTF8.GetString(managed);
                return new CredentialStoreResult(true, secret, null, null);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(managed);
            }
        }
        finally
        {
            if (ptr != 0)
                WindowsCredNative.CredFree(ptr);
        }
    }

    [SupportedOSPlatform("windows")]
    private static unsafe CredentialStoreResult WindowsWriteKey(string targetName, byte[] secretBytes)
    {
        fixed (char* targetPtr = targetName)
        fixed (char* userPtr = CredentialUserName)
        fixed (char* commentPtr = CredentialComment)
        fixed (byte* blobPtr = secretBytes)
        {
            var cred = new WindowsCredNative.NativeCredential
            {
                Flags = 0,
                Type = WindowsCredNative.CredTypeGeneric,
                TargetName = (nint)targetPtr,
                Comment = (nint)commentPtr,
                LastWrittenLow = 0,
                LastWrittenHigh = 0,
                CredentialBlobSize = (uint)secretBytes.Length,
                CredentialBlob = (nint)blobPtr,
                Persist = WindowsCredNative.CredPersistLocalMachine,
                AttributeCount = 0,
                Attributes = 0,
                TargetAlias = 0,
                UserName = (nint)userPtr
            };

            if (WindowsCredNative.CredWriteW(&cred, 0) != 0)
                return new CredentialStoreResult(true, null, null, null);

            int err = Marshal.GetLastPInvokeError();
            return new CredentialStoreResult(false, null, "CRED-WRITE-FAILED", $"OS credential write failed (Win32 {err}).");
        }
    }

    [SupportedOSPlatform("windows")]
    private static CredentialStoreResult WindowsDeleteKey(string targetName)
    {
        if (WindowsCredNative.CredDeleteW(targetName, WindowsCredNative.CredTypeGeneric, 0) != 0)
            return new CredentialStoreResult(true, null, null, null);

        int err = Marshal.GetLastPInvokeError();
        if (err == WindowsCredNative.ErrorNotFound)
            return new CredentialStoreResult(true, null, null, null);

        return new CredentialStoreResult(false, null, "CRED-DELETE-FAILED", $"OS credential delete failed (Win32 {err}).");
    }

    [SupportedOSPlatform("windows")]
    private static unsafe partial class WindowsCredNative
    {
        internal const uint CredTypeGeneric = 1;
        internal const uint CredPersistLocalMachine = 2;
        internal const int ErrorNotFound = 1168;

        // wincred.h CREDENTIALW layout (80 bytes on x64, 52 bytes on x86).
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeCredential
        {
            internal uint Flags;
            internal uint Type;
            internal nint TargetName;
            internal nint Comment;
            internal uint LastWrittenLow;
            internal uint LastWrittenHigh;
            internal uint CredentialBlobSize;
            internal nint CredentialBlob;
            internal uint Persist;
            internal uint AttributeCount;
            internal nint Attributes;
            internal nint TargetAlias;
            internal nint UserName;
        }

        [LibraryImport("advapi32.dll", EntryPoint = "CredWriteW", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int CredWriteW(NativeCredential* credential, uint flags);

        [LibraryImport("advapi32.dll", EntryPoint = "CredReadW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int CredReadW(string targetName, uint type, uint flags, out nint credential);

        [LibraryImport("advapi32.dll", EntryPoint = "CredDeleteW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int CredDeleteW(string targetName, uint type, uint flags);

        [LibraryImport("advapi32.dll", EntryPoint = "CredFree")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial void CredFree(nint buffer);
    }
}

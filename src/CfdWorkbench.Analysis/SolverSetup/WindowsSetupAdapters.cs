using System.IO.Compression;
using System.Net.Http;
using System.Runtime.Versioning;
using System.Security.Authentication;
using System.Security.Cryptography;
using CfdWorkbench.Core.SolverSetup;
using Microsoft.Win32;

namespace CfdWorkbench.Analysis.SolverSetup;

/// <summary>
/// Injected Windows per-user RunOnce abstraction (DR-SETUP-6).
/// Unit tests ALWAYS inject <see cref="InMemoryRunOnceStore"/> and never touch real HKCU!
/// </summary>
public interface IRunOnceStore
{
    void RegisterResume(string entryName, string commandLine);
    string? TryRead(string entryName);
    void Remove(string entryName);
}

public sealed class InMemoryRunOnceStore : IRunOnceStore
{
    private readonly Dictionary<string, string> entries = new(StringComparer.Ordinal);

    public void RegisterResume(string entryName, string commandLine) => entries[entryName] = commandLine;
    public string? TryRead(string entryName) => entries.TryGetValue(entryName, out var v) ? v : null;
    public void Remove(string entryName) => entries.Remove(entryName);
}

[SupportedOSPlatform("windows")]
public sealed class WindowsRegistryRunOnceStore : IRunOnceStore
{
    private const string RunOnceSubKey = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";

    public void RegisterResume(string entryName, string commandLine)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunOnceSubKey, writable: true);
        key?.SetValue(entryName, commandLine, RegistryValueKind.String);
    }

    public string? TryRead(string entryName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunOnceSubKey, writable: false);
        return key?.GetValue(entryName) as string;
    }

    public void Remove(string entryName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunOnceSubKey, writable: true);
        key?.DeleteValue(entryName, throwOnMissingValue: false);
    }
}

public sealed record DownloadProgress(long BytesRead, long? TotalBytes);

public sealed record AdapterStepResult(
    bool Succeeded,
    string? CauseCode,
    string Message,
    long BytesDownloaded = 0,
    int? ExitCode = null,
    string? OutputExcerpt = null);

/// <summary>
/// T5 Windows setup adapters: download + SHA-256 verification (.part atomic rename / mismatch delete),
/// Ruling 133 ROUTE-PARENT-MISSING owned-parent check before every external command, WSL import,
/// SU2 unpack + verification, and Windows/WSL/apt failure classification.
/// </summary>
public static class WindowsSetupAdapters
{
    /// <summary>
    /// Ruling 133 (defect class ROUTE-PARENT-MISSING): before any external command, creates and verifies
    /// the destination's owned parent directory exists and is writable. Refuses cleanly before the command runs.
    /// </summary>
    public static AdapterStepResult EnsureOwnedParentDirectory(string destinationPath)
    {
        try
        {
            string full = Path.GetFullPath(destinationPath);
            string? parent = Path.GetDirectoryName(full);
            if (string.IsNullOrEmpty(parent))
                return new AdapterStepResult(false, "route.parent-missing", "Destination has no parent directory.");

            if (File.Exists(parent))
                return new AdapterStepResult(false, "route.parent-missing", $"Cannot create folder because a file exists at '{parent}'.");

            Directory.CreateDirectory(parent);
            if (!Directory.Exists(parent))
                return new AdapterStepResult(false, "route.parent-missing", "Parent directory could not be verified after creation.");

            // Probe writability with an exclusive temporary file and delete it immediately.
            string probe = Path.Combine(parent, ".cfdw-probe-" + Guid.NewGuid().ToString("N"));
            using (var fs = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.WriteByte(0x4F);
                fs.Flush(flushToDisk: true);
            }
            File.Delete(probe);

            return new AdapterStepResult(true, null, "Owned parent directory verified writable.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new AdapterStepResult(false, "route.parent-missing",
                $"Owned parent directory could not be created or written ({ex.GetType().Name}).");
        }
    }

    /// <summary>
    /// Downloads a pinned artifact to <c>.part</c>, verifies size and SHA-256, and renames atomically.
    /// Any hash mismatch or truncation deletes <c>.part</c> and returns <c>download.hash-mismatch</c>.
    /// </summary>
    public static async Task<AdapterStepResult> DownloadAndVerifyAsync(
        Uri url,
        string destinationPath,
        string expectedSha256,
        long? expectedSizeBytes,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken,
        HttpClient? httpClient = null)
    {
        var parentOk = EnsureOwnedParentDirectory(destinationPath);
        if (!parentOk.Succeeded) return parentOk;

        string partPath = destinationPath + ".part";
        bool ownsClient = httpClient is null;
        var client = httpClient ?? new HttpClient { Timeout = TimeSpan.FromMinutes(15) };

        try
        {
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return new AdapterStepResult(false, "net.offline",
                    $"Server returned HTTP {(int)response.StatusCode}.");
            }

            long? contentLength = response.Content.Headers.ContentLength ?? expectedSizeBytes;
            long totalRead = 0;

            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var remote = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var local = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] buffer = new byte[81920];
                int read;
                while ((read = await remote.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await local.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    hasher.AppendData(buffer, 0, read);
                    totalRead += read;
                    progress?.Report(new DownloadProgress(totalRead, contentLength));
                }
                local.Flush(flushToDisk: true);
            }

            string actualSha = Convert.ToHexStringLower(hasher.GetHashAndReset());
            bool sizeMismatch = expectedSizeBytes is { } expSize && totalRead != expSize;
            bool hashMismatch = !string.Equals(actualSha, expectedSha256, StringComparison.OrdinalIgnoreCase);

            if (sizeMismatch || hashMismatch)
            {
                TryDeleteQuietly(partPath);
                return new AdapterStepResult(false, "download.hash-mismatch",
                    sizeMismatch
                        ? $"Downloaded {totalRead} bytes; expected {expectedSizeBytes} bytes. Deleted partial file."
                        : "Downloaded file SHA-256 did not match the pinned hash. Deleted partial file.",
                    BytesDownloaded: totalRead);
            }

            File.Move(partPath, destinationPath, overwrite: true);
            return new AdapterStepResult(true, null, "Download verified and stored.", BytesDownloaded: totalRead);
        }
        catch (HttpRequestException ex) when (ex.InnerException is AuthenticationException ||
                                              ex.Message.Contains("SSL", StringComparison.OrdinalIgnoreCase) ||
                                              ex.Message.Contains("certificate", StringComparison.OrdinalIgnoreCase))
        {
            TryDeleteQuietly(partPath);
            return new AdapterStepResult(false, "net.proxy-tls", "A network filter or untrusted certificate blocked the download.");
        }
        catch (HttpRequestException)
        {
            TryDeleteQuietly(partPath);
            return new AdapterStepResult(false, "net.offline", "Network connection failed during download.");
        }
        catch (IOException)
        {
            TryDeleteQuietly(partPath);
            return new AdapterStepResult(false, "download.hash-mismatch", "Download stream ended unexpectedly; partial file deleted.");
        }
        catch (OperationCanceledException)
        {
            TryDeleteQuietly(partPath);
            throw;
        }
        finally
        {
            if (ownsClient) client.Dispose();
        }
    }

    /// <summary>
    /// Step 4 (`wsl.base.import`): enforces ROUTE-PARENT-MISSING owned-parent check BEFORE invoking `wsl.exe --import`.
    /// </summary>
    public static async Task<AdapterStepResult> RunWslImportStepAsync(
        string distroName,
        string destinationFolder,
        string wslImagePath,
        IProcessRunner runner,
        CancellationToken cancellationToken)
    {
        var parentCheck = EnsureOwnedParentDirectory(destinationFolder);
        if (!parentCheck.Succeeded) return parentCheck;

        if (!File.Exists(wslImagePath))
            return new AdapterStepResult(false, "wsl.import-failed", "Ubuntu WSL image file is missing.");

        var req = new ProcessRunRequest(
            Executable: "wsl.exe",
            Arguments: ["--import", distroName, destinationFolder, wslImagePath, "--version", "2"],
            WorkingDirectory: Path.GetDirectoryName(Path.GetFullPath(destinationFolder))!,
            Environment: WslEnvironment(Path.GetDirectoryName(Path.GetFullPath(destinationFolder))!),
            Timeout: TimeSpan.FromMinutes(10),
            KillGracePeriod: TimeSpan.FromSeconds(2));

        var res = await runner.RunAsync(req, cancellationToken);
        string excerpt = SetupReportBuilder.Redact(res.StandardOutput + "\n" + res.StandardError);
        if (res.ExitCode == 0)
            return new AdapterStepResult(true, null, "Private WSL 2 distribution imported.", ExitCode: 0, OutputExcerpt: excerpt);

        string cause = ClassifyWindowsFailure("wsl.base.import", res.ExitCode, excerpt);
        return new AdapterStepResult(false, cause, "WSL import failed.", ExitCode: res.ExitCode, OutputExcerpt: excerpt);
    }

    /// <summary>
    /// The clean environment for a <c>wsl.exe</c> call: the launcher's allowlist plus <c>WSL_UTF8=1</c>, so WSL's own messages (an
    /// import error's 0x8... code) arrive as UTF-8 and the failure classifier can read them.
    /// </summary>
    private static Dictionary<string, string> WslEnvironment(string workingDirectory)
    {
        var env = new Dictionary<string, string>(
            SolverLauncherPolicy.BuildCleanEnvironment(workingDirectory, @"C:\Windows\System32;C:\Windows",
                windowsSystemRoot: SolverLauncher.ResolveWindowsSystemRoot()),
            StringComparer.Ordinal)
        {
            ["WSL_UTF8"] = "1"
        };
        return env;
    }

    /// <summary>
    /// Runs one typed command as root inside <paramref name="distroName"/>: <c>wsl.exe -d &lt;distro&gt; -u root -e &lt;argv&gt;</c>.
    /// argv only (M3): no shell, no <c>-c</c>, no text split into words (Ruling 340). The caller reads the raw result.
    /// </summary>
    public static Task<ProcessRunResult> RunWslAsRootAsync(
        string distroName,
        IReadOnlyList<string> argv,
        string workingDirectory,
        TimeSpan timeout,
        IProcessRunner runner,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(distroName);
        ArgumentNullException.ThrowIfNull(argv);
        if (argv.Count == 0 || !argv[0].StartsWith('/'))
            throw new Core.ContractError("SETUP-LAUNCHER-ARG", "A command inside the distro starts with an absolute program path.");
        var args = new List<string> { "-d", distroName, "-u", "root", "-e" };
        args.AddRange(argv);
        return runner.RunAsync(new ProcessRunRequest("wsl.exe", args, workingDirectory, WslEnvironment(workingDirectory), timeout,
            TimeSpan.FromSeconds(2)), cancellationToken);
    }

    /// <summary>Unregisters one WSL distro by name (<c>wsl.exe --unregister</c>). Only the setup executor calls it, for a distro setup made.</summary>
    public static async Task<AdapterStepResult> UnregisterWslDistroAsync(
        string distroName, string workingDirectory, IProcessRunner runner, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(distroName);
        var res = await runner.RunAsync(new ProcessRunRequest("wsl.exe", ["--unregister", distroName], workingDirectory,
            WslEnvironment(workingDirectory), TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(2)), cancellationToken);
        string excerpt = SetupReportBuilder.Redact(res.StandardOutput + "\n" + res.StandardError);
        return res.ExitCode == 0
            ? new AdapterStepResult(true, null, "Distro unregistered.", ExitCode: 0, OutputExcerpt: excerpt)
            : new AdapterStepResult(false, "unknown", "WSL could not unregister the distro.", ExitCode: res.ExitCode, OutputExcerpt: excerpt);
    }

    /// <summary>
    /// Fetches a small file over HTTPS only (the package source's signing key): a redirect to plain HTTP is refused by the client, and
    /// anything above <paramref name="maxBytes"/> is refused. The caller checks the content (the key's fingerprint).
    /// </summary>
    public static async Task<(AdapterStepResult Result, byte[]? Bytes)> FetchHttpsAsync(
        Uri url, long maxBytes, CancellationToken cancellationToken, HttpClient? httpClient = null)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (url.Scheme != Uri.UriSchemeHttps)
            throw new Core.ContractError("SETUP-NOT-HTTPS", $"Setup downloads over HTTPS only: {url}");
        bool ownsClient = httpClient is null;
        var client = httpClient ?? new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        try
        {
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return (new AdapterStepResult(false, "net.offline", $"Server returned HTTP {(int)response.StatusCode}."), null);
            if (response.RequestMessage?.RequestUri is { } final && final.Scheme != Uri.UriSchemeHttps)
                return (new AdapterStepResult(false, "net.proxy-tls", "The download was redirected away from HTTPS."), null);
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var buffer = new MemoryStream();
            byte[] chunk = new byte[16384];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > maxBytes)
                    return (new AdapterStepResult(false, "download.hash-mismatch", "The file was larger than expected and was not used."), null);
            }
            byte[] bytes = buffer.ToArray();
            return (new AdapterStepResult(true, null, "Fetched.", BytesDownloaded: bytes.Length), bytes);
        }
        catch (HttpRequestException ex) when (ex.InnerException is AuthenticationException)
        {
            return (new AdapterStepResult(false, "net.proxy-tls", "A network filter or untrusted certificate blocked the download."), null);
        }
        catch (HttpRequestException)
        {
            return (new AdapterStepResult(false, "net.offline", "Network connection failed during download."), null);
        }
        finally
        {
            if (ownsClient) client.Dispose();
        }
    }

    /// <summary>
    /// The elevated start of the WSL install (the one elevated step): System32's wsl.exe by its full path, started from System32, so
    /// a wsl.exe planted in the current folder or a user-writable PATH folder is never the program Windows elevates.
    /// </summary>
    internal static System.Diagnostics.ProcessStartInfo ElevatedWslStartInfo() => new(Path.Combine(SystemFolder(), "wsl.exe"))
    {
        WorkingDirectory = SystemFolder(),
        UseShellExecute = true,
        Verb = "runas",
        Arguments = string.Join(' ', SetupCommands.WslEnableArguments)
    };

    private static string SystemFolder()
    {
        string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        return Path.IsPathFullyQualified(system) ? system : throw new Core.ContractError("SETUP-NO-SYSTEM32", "Windows' System32 folder could not be found.");
    }

    /// <summary>
    /// wsl.enable, the one elevated step (Ruling 340): Windows' administrator prompt runs <c>wsl.exe --install --no-distribution</c>
    /// with the fixed arguments of <see cref="SetupCommands.WslEnableArguments"/>. Choosing No returns <c>win.uac-declined</c>.
    /// assume: the elevated wsl.exe's exit code is readable through ShellExecuteEx's process handle, and 0 means WSL is turned on
    /// pending a restart; confirm on a computer without WSL (not possible on this laptop, where WSL is on). If false, a failed
    /// install reads as success and the restart step finds WSL still off, so the next run asks again.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static async Task<AdapterStepResult> RunElevatedWslEnableAsync(CancellationToken cancellationToken)
    {
        var psi = ElevatedWslStartInfo();
        try
        {
            using var process = System.Diagnostics.Process.Start(psi);
            if (process is null)
                return new AdapterStepResult(false, "unknown", "Windows did not start the WSL install.");
            await process.WaitForExitAsync(cancellationToken);
            return process.ExitCode == 0
                ? new AdapterStepResult(true, null, "WSL turned on; Windows needs a restart.", ExitCode: 0)
                : new AdapterStepResult(false, ClassifyWindowsFailure("wsl.enable", process.ExitCode, ""), "The WSL install did not finish.",
                    ExitCode: process.ExitCode);
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return new AdapterStepResult(false, "win.uac-declined", "You chose No. Nothing changed.", ExitCode: 1223);
        }
    }

    /// <summary>Unpacks SU2 zip safely (preventing Zip-Slip) and checks that SU2_CFD.exe exists and was not quarantined.</summary>
    public static AdapterStepResult UnpackAndVerifySu2(string zipPath, string destinationFolder)
    {
        var parentCheck = EnsureOwnedParentDirectory(Path.Combine(destinationFolder, "SU2_CFD.exe"));
        if (!parentCheck.Succeeded) return parentCheck;

        string fullDest = Path.GetFullPath(destinationFolder);
        Directory.CreateDirectory(fullDest);

        using (var fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        using (var archive = new ZipArchive(fs, ZipArchiveMode.Read))
        {
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name)) continue;
                string target = Path.GetFullPath(Path.Combine(fullDest, entry.FullName));
                if (!target.StartsWith(fullDest + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    return new AdapterStepResult(false, "download.hash-mismatch", "Archive contained an unsafe path traversal entry.");
                string? dir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                entry.ExtractToFile(target, overwrite: true);
            }
        }

        string? exe = Directory.EnumerateFiles(fullDest, "SU2_CFD.exe", SearchOption.AllDirectories).FirstOrDefault();
        if (exe is null || !File.Exists(exe))
            return new AdapterStepResult(false, "av.quarantined", "SU2_CFD.exe is missing after unpacking.");

        string sha = SolverLauncher.ComputeFileSha256(exe);
        return new AdapterStepResult(true, null, $"SU2_CFD.exe verified (sha256 {sha[..12]}...).");
    }

    public static string ClassifyWindowsFailure(string stepId, int exitCode, string output)
    {
        string text = output ?? "";
        if (exitCode == 1223 || text.Contains("ERROR_CANCELLED", StringComparison.OrdinalIgnoreCase))
            return "win.uac-declined";
        if (text.Contains("0x80370102", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("HCS_E_HYPERV_NOT_INSTALLED", StringComparison.OrdinalIgnoreCase))
            return "win.virtualization-off";
        if (text.Contains("0x8007019e", StringComparison.OrdinalIgnoreCase))
            return "win.wsl-feature-missing";
        if (text.Contains("Could not resolve", StringComparison.OrdinalIgnoreCase))
            return "apt.unreachable";
        if (text.Contains("was not found", StringComparison.OrdinalIgnoreCase) && stepId == "of.install")
            return "apt.version-gone";
        if (text.Contains("No space left on device", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("ERROR_DISK_FULL", StringComparison.OrdinalIgnoreCase))
            return "disk.low";
        // A name already registered (ERROR_ALREADY_EXISTS): the import made nothing, and the name is someone else's.
        if (stepId == "wsl.base.import" && (text.Contains("0x800700b7", StringComparison.OrdinalIgnoreCase) ||
                                            text.Contains("ERROR_ALREADY_EXISTS", StringComparison.OrdinalIgnoreCase) ||
                                            text.Contains("already exists", StringComparison.OrdinalIgnoreCase)))
            return "wsl.name-taken";
        if (stepId == "wsl.base.import")
            return "wsl.import-failed";
        return "unknown";
    }

    private static void TryDeleteQuietly(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}

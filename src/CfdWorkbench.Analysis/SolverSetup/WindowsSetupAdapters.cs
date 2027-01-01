using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.Versioning;
using System.Security.Authentication;
using System.Security.Cryptography;
using CfdWorkbench.Core.SolverSetup;

namespace CfdWorkbench.Analysis.SolverSetup;

/// <summary>What has arrived so far; <paramref name="Wait"/> is set while no data comes.</summary>
public sealed record DownloadProgress(long BytesRead, long? TotalBytes, SetupWait? Wait = null);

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
    /// Downloads a pinned artifact to <c>.part</c>, verifies size and SHA-256 of the whole file, and renames atomically. A wrong file is
    /// deleted. What arrived before a cut or a stop is kept, and the next call goes on from it where the server allows that.
    /// With <paramref name="progress"/> a person looks on: a download that gets no data says so with its seconds and size and offers to
    /// connect again, and no clock ends it. Without it, <see cref="SetupPace.UnseenSilence"/> does.
    /// </summary>
    public static async Task<AdapterStepResult> DownloadAndVerifyAsync(
        Uri url,
        string destinationPath,
        string expectedSha256,
        long? expectedSizeBytes,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken,
        HttpClient? httpClient = null,
        SetupPace? pace = null)
    {
        var parentOk = EnsureOwnedParentDirectory(destinationPath);
        if (!parentOk.Succeeded) return parentOk;

        // Every byte may be here already, from a try that ended just before the file got its name: then nothing is asked of the server.
        string full = destinationPath + ".part";
        if (expectedSizeBytes is { } size && File.Exists(full) && new FileInfo(full).Length >= size)
        {
            bool same = new FileInfo(full).Length == size && string.Equals(
                await Task.Run(() => SolverLauncher.ComputeFileSha256(full), cancellationToken).ConfigureAwait(false), expectedSha256, StringComparison.OrdinalIgnoreCase);
            if (same)
            {
                File.Move(full, destinationPath, overwrite: true);
                return new AdapterStepResult(true, null, "The file was complete; verified and stored.");
            }
            File.Delete(full);
        }

        bool ownsClient = httpClient is null;
        var client = httpClient ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        try
        {
            while (true)
            {
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                bool again = false;
                void TryAgain()
                {
                    again = true;
                    // The attempt may have ended by itself in the moment of the click.
                    try { attempt.Cancel(); }
                    catch (ObjectDisposedException) { }
                }
                try
                {
                    return await TransferAsync(client, url, destinationPath, expectedSha256, expectedSizeBytes, progress, pace ?? SetupPace.Normal, TryAgain, attempt.Token)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested && ex is HttpRequestException or IOException or OperationCanceledException)
                {
                    if (again) continue;
                    string cause = CauseOf(ex);
                    if (cause == "disk.low") TryDeleteQuietly(destinationPath + ".part");
                    return new AdapterStepResult(false, cause, "The download did not finish (" + ex.GetType().Name + ").");
                }
            }
        }
        finally
        {
            if (ownsClient) client.Dispose();
        }
    }

    private static async Task<AdapterStepResult> TransferAsync(
        HttpClient client, Uri url, string destinationPath, string expectedSha256, long? expectedSizeBytes, IProgress<DownloadProgress>? progress,
        SetupPace pace, Action tryAgain, CancellationToken ct)
    {
        string partPath = destinationPath + ".part";
        long have = File.Exists(partPath) ? new FileInfo(partPath).Length : 0;
        long? total = expectedSizeBytes;

        // Awaits data. While none comes, a person who looks on is told so and may connect again; where nobody does, the silence has a limit.
        async Task<T> DataAsync<T>(Task<T> work)
        {
            var silent = System.Diagnostics.Stopwatch.StartNew();
            while (await Task.WhenAny(work, Task.Delay(pace.Tick, CancellationToken.None)).ConfigureAwait(false) != work)
            {
                if (progress is null)
                {
                    if (silent.Elapsed >= pace.UnseenSilence) throw new IOException("No data arrived.");
                }
                else if (silent.Elapsed >= pace.SaidAfter)
                {
                    progress.Report(new DownloadProgress(have, total, new SetupWait(SetupRunCopy.NoData((int)silent.Elapsed.TotalSeconds, have, total ?? have), tryAgain)));
                }
            }
            return await work.ConfigureAwait(false);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (have > 0) request.Headers.Range = new RangeHeaderValue(have, null);
        using var response = await DataAsync(client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)).ConfigureAwait(false);
        bool goesOn = response.StatusCode == HttpStatusCode.PartialContent && response.Content.Headers.ContentRange?.From == have;
        if (have > 0 && !goesOn && response.StatusCode is HttpStatusCode.PartialContent or HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            // The server cannot go on from here: start once more without what was kept.
            File.Delete(partPath);
            return await TransferAsync(client, url, destinationPath, expectedSha256, expectedSizeBytes, progress, pace, tryAgain, ct).ConfigureAwait(false);
        }
        if (!response.IsSuccessStatusCode)
            return new AdapterStepResult(false, CauseOf(response.StatusCode), $"Server returned HTTP {(int)response.StatusCode}.");

        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[81920];
        int read;
        if (goesOn)
        {
            await using var kept = new FileStream(partPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            while ((read = await kept.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0) hasher.AppendData(buffer, 0, read);
        }
        else
        {
            have = 0;
        }
        total ??= response.Content.Headers.ContentLength is { } length ? have + length : null;

        await using (var remote = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
        await using (var local = new FileStream(partPath, goesOn ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None))
        {
            while (true)
            {
                var next = remote.ReadAsync(buffer, ct);
                read = next.IsCompleted ? await next.ConfigureAwait(false) : await DataAsync(next.AsTask()).ConfigureAwait(false);
                if (read == 0) break;
                await local.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                hasher.AppendData(buffer, 0, read);
                have += read;
                progress?.Report(new DownloadProgress(have, total));
            }
            local.Flush(flushToDisk: true);
        }

        // A connection that ended early without an error: what came is kept, and the next try goes on from it.
        if (expectedSizeBytes is { } expected && have < expected)
            return new AdapterStepResult(false, "net.interrupted", $"Downloaded {have} of {expected} bytes.", BytesDownloaded: have);
        if ((expectedSizeBytes is { } size && have != size) ||
            !string.Equals(Convert.ToHexStringLower(hasher.GetHashAndReset()), expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            TryDeleteQuietly(partPath);
            return new AdapterStepResult(false, "download.hash-mismatch", "The downloaded file did not match the pinned size and SHA-256. It was deleted.", BytesDownloaded: have);
        }
        File.Move(partPath, destinationPath, overwrite: true);
        return new AdapterStepResult(true, null, "Download verified and stored.", BytesDownloaded: have);
    }

    private static string CauseOf(HttpStatusCode status) => status switch
    {
        HttpStatusCode.ProxyAuthenticationRequired => "net.proxy-auth",
        HttpStatusCode.NotFound or HttpStatusCode.Gone => "net.file-gone",
        _ => "net.server"
    };

    /// <summary>The cause of a transfer that ended with an exception: a full disk, a proxy, a filter, a cut connection, or no connection.</summary>
    private static string CauseOf(Exception fault)
    {
        if (fault is HttpRequestException request)
        {
            // An HTTPS tunnel the proxy refused: .NET gives the proxy's status in the message only.
            if (request.StatusCode == HttpStatusCode.ProxyAuthenticationRequired ||
                (request.HttpRequestError == HttpRequestError.ProxyTunnelError && request.Message.Contains("407", StringComparison.Ordinal)))
                return "net.proxy-auth";
            if (request.HttpRequestError is HttpRequestError.ProxyTunnelError or HttpRequestError.SecureConnectionError || request.InnerException is AuthenticationException)
                return "net.proxy-tls";
            return request.HttpRequestError == HttpRequestError.ResponseEnded ? "net.interrupted" : "net.offline";
        }
        // ERROR_DISK_FULL and ERROR_HANDLE_DISK_FULL.
        return fault is IOException && (fault.HResult & 0xFFFF) is 112 or 39 ? "disk.low" : "net.interrupted";
    }

    /// <summary>
    /// Step 4 (`wsl.base.import`): enforces ROUTE-PARENT-MISSING owned-parent check BEFORE invoking `wsl.exe --import`.
    /// </summary>
    public static async Task<AdapterStepResult> RunWslImportStepAsync(
        string distroName,
        string destinationFolder,
        string wslImagePath,
        IProcessRunner runner,
        CancellationToken cancellationToken,
        TimeSpan? limit = null)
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
            Timeout: limit ?? TimeSpan.FromMinutes(10),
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
        string distroName, string workingDirectory, TimeSpan limit, IProcessRunner runner, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(distroName);
        var res = await runner.RunAsync(new ProcessRunRequest("wsl.exe", ["--unregister", distroName], workingDirectory,
            WslEnvironment(workingDirectory), limit, TimeSpan.FromSeconds(2)), cancellationToken);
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
        Uri url, long maxBytes, CancellationToken cancellationToken, HttpClient? httpClient = null, TimeSpan? limit = null)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (url.Scheme != Uri.UriSchemeHttps)
            throw new Core.ContractError("SETUP-NOT-HTTPS", $"Setup downloads over HTTPS only: {url}");
        bool ownsClient = httpClient is null;
        var client = httpClient ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        using var timed = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timed.CancelAfter(limit ?? TimeSpan.FromMinutes(2));
        try
        {
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timed.Token);
            if (!response.IsSuccessStatusCode)
                return (new AdapterStepResult(false, CauseOf(response.StatusCode), $"Server returned HTTP {(int)response.StatusCode}."), null);
            if (response.RequestMessage?.RequestUri is { } final && final.Scheme != Uri.UriSchemeHttps)
                return (new AdapterStepResult(false, "net.proxy-tls", "The download was redirected away from HTTPS."), null);
            await using var stream = await response.Content.ReadAsStreamAsync(timed.Token);
            using var buffer = new MemoryStream();
            byte[] chunk = new byte[16384];
            int read;
            while ((read = await stream.ReadAsync(chunk, timed.Token)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > maxBytes)
                    return (new AdapterStepResult(false, "download.hash-mismatch", "The file was larger than expected and was not used."), null);
            }
            byte[] bytes = buffer.ToArray();
            return (new AdapterStepResult(true, null, "Fetched.", BytesDownloaded: bytes.Length), bytes);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested && ex is HttpRequestException or IOException or OperationCanceledException)
        {
            return (new AdapterStepResult(false, CauseOf(ex), "The file could not be fetched (" + ex.GetType().Name + ")."), null);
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
        bool Any(params string[] parts) => parts.Any(p => text.Contains(p, StringComparison.OrdinalIgnoreCase));
        if (exitCode == 1223 || text.Contains("ERROR_CANCELLED", StringComparison.OrdinalIgnoreCase))
            return "win.uac-declined";
        if (text.Contains("0x80370102", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("HCS_E_HYPERV_NOT_INSTALLED", StringComparison.OrdinalIgnoreCase))
            return "win.virtualization-off";
        if (text.Contains("0x8007019e", StringComparison.OrdinalIgnoreCase))
            return "win.wsl-feature-missing";
        // A full disk first: dpkg then also says that it failed.
        if (Any("No space left on device", "ERROR_DISK_FULL", "0x80070070"))
            return "disk.low";
        if (Any("Could not get lock", "Unable to acquire the dpkg frontend lock", "Unable to lock"))
            return "apt.locked";
        if (Any("dpkg was interrupted", "Sub-process /usr/bin/dpkg returned an error code", "unmet dependencies"))
            return "apt.broken";
        if (Any("Could not resolve", "Temporary failure resolving", "Could not connect", "Unable to connect", "Failed to fetch", "Some index files failed"))
            return "apt.unreachable";
        if (stepId == "of.install" && Any("was not found"))
            return "apt.version-gone";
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

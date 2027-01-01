using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core.SolverSetup;
using Microsoft.Win32;

namespace CfdWorkbench.Analysis.SolverSetup;

public interface IHostSurveyProbe
{
    /// <param name="watcher">Set where a person looks on: a WSL that does not answer is then waited for until it does or the person stops.</param>
    Task<HostSurveyFact> SurveyAsync(CancellationToken cancellationToken, IProgress<SetupWait?>? watcher = null);
}

/// <summary>
/// Pure parsers for Windows wsl.exe output (UTF-16 LE / UTF-8).
/// </summary>
public static class HostSurveyParsers
{
    private static readonly Regex WslDistroLine = new(
        @"^\s*(\*)?\s*(\S.*?)\s{2,}(\S.*?)\s+(\d+)\s*$",
        RegexOptions.CultureInvariant);

    /// <summary>Decodes wsl.exe raw stdout bytes whether UTF-16 LE (with or without BOM) or UTF-8.</summary>
    public static string DecodeWslOutput(byte[] raw)
    {
        if (raw.Length == 0) return "";
        if (raw.Length >= 2 && raw[0] == 0xFF && raw[1] == 0xFE)
            return Encoding.Unicode.GetString(raw, 2, raw.Length - 2);
        if (raw.Length >= 2 && raw[0] == 0xFE && raw[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(raw, 2, raw.Length - 2);

        int samplePairs = Math.Min(raw.Length, 512) / 2;
        if (samplePairs >= 2)
        {
            int oddNulls = 0, evenNulls = 0;
            for (int i = 0; i < samplePairs * 2; i += 2)
            {
                if (raw[i] == 0) evenNulls++;
                if (raw[i + 1] == 0) oddNulls++;
            }
            if (oddNulls >= samplePairs * 0.7 && evenNulls <= samplePairs * 0.1)
                return Encoding.Unicode.GetString(raw);
            if (evenNulls >= samplePairs * 0.7 && oddNulls <= samplePairs * 0.1)
                return Encoding.BigEndianUnicode.GetString(raw);
        }

        return Encoding.UTF8.GetString(raw);
    }

    public static IReadOnlyList<WslDistroInfo> ParseWslListVerbose(string decodedText)
    {
        var result = new List<WslDistroInfo>();
        if (string.IsNullOrWhiteSpace(decodedText)) return result;

        foreach (string rawLine in decodedText.Split('\n'))
        {
            string line = rawLine.TrimEnd('\r').Replace("\0", "");
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (line.Contains("NAME", StringComparison.Ordinal) && line.Contains("VERSION", StringComparison.Ordinal))
                continue;

            var m = WslDistroLine.Match(line);
            if (!m.Success) continue;
            bool isDefault = m.Groups[1].Success && m.Groups[1].Value == "*";
            string name = m.Groups[2].Value;
            string state = m.Groups[3].Value;
            if (!int.TryParse(m.Groups[4].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int version))
                continue;
            result.Add(new WslDistroInfo(name, state, version, isDefault));
        }

        return result;
    }
}

/// <summary>
/// Strictly read-only Windows host survey executing under a 5 s budget.
/// Runs only <c>wsl.exe --status</c> and <c>wsl.exe --list --verbose</c> — NEVER starts, mutates,
/// imports, or unregisters any WSL distribution!
/// </summary>
public sealed class WindowsHostSurveyProbe : IHostSurveyProbe
{
    private static readonly TimeSpan FirstLimit = TimeSpan.FromMilliseconds(2500);
    /// <summary>The second look at a WSL that did not answer, where nobody watches: its service may only be starting.</summary>
    private static readonly TimeSpan UnseenLimit = TimeSpan.FromSeconds(15);
    private readonly Func<string[], TimeSpan, CancellationToken, Task<(int ExitCode, byte[] RawOut)?>> wsl;
    private readonly Func<bool?> virtualMachineService;
    private readonly Func<bool?> linuxRegistered;
    private readonly Func<bool?> wslInstalled;
    private readonly Func<IReadOnlyDictionary<string, string>> registrations;
    private readonly SetupPace pace;

    public WindowsHostSurveyProbe() : this(RunReadOnlyWslAsync, ReadVirtualMachineService) { }

    /// <summary>A check gives WSL's answers, the service's presence and whether any Linux is registered; the rest is read from this computer.</summary>
    internal WindowsHostSurveyProbe(Func<string[], TimeSpan, CancellationToken, Task<(int ExitCode, byte[] RawOut)?>> wsl, Func<bool?> virtualMachineService,
        Func<bool?>? linuxRegistered = null, SetupPace? pace = null,
        Func<bool?>? wslInstalled = null, Func<IReadOnlyDictionary<string, string>>? registrations = null)
    {
        this.registrations = registrations ?? ReadRegistrations;
        this.wslInstalled = wslInstalled ?? ReadWslInstalled;
        this.linuxRegistered = linuxRegistered ?? ReadLinuxRegistered;
        this.pace = pace ?? SetupPace.Normal;
        this.wsl = wsl;
        this.virtualMachineService = virtualMachineService;
    }

    public async Task<HostSurveyFact> SurveyAsync(CancellationToken cancellationToken, IProgress<SetupWait?>? watcher = null)
    {
        var sw = Stopwatch.StartNew();

        var arch = RuntimeInformation.OSArchitecture switch
        {
            Architecture.X64 => SetupArch.X64,
            Architecture.Arm64 => SetupArch.Arm64,
            _ => SetupArch.Other
        };

        int osBuild = Environment.OSVersion.Version.Build;
        string osName = osBuild >= 22000 ? "Windows 11" : "Windows 10";
        bool? rebootPending = null;
        string? maker = null;
        bool? managedHint = null;
        bool? hypervisorPresent = null;

        if (OperatingSystem.IsWindows())
        {
            (osName, osBuild) = ReadWindowsVersionRegistry(osName, osBuild);
            rebootPending = ReadRebootPendingRegistry();
            maker = ReadSystemManufacturerRegistry();
            managedHint = ReadManagedDeviceHintRegistry();
            hypervisorPresent = ReadHypervisorRegistryHint();
        }

        long? freeDisk = ReadSystemDriveFreeBytes();

        bool? wslAvailable = null;
        int? wslDefaultVersion = null;
        IReadOnlyList<WslDistroInfo> distros = [];

        if (OperatingSystem.IsWindows())
        {
            var statusRun = await AskAsync(["--status"], watcher, cancellationToken);
            if (statusRun is not null)
            {
                // The exit code only: WSL translates every line it prints here. An error of a WSL that is installed says that something is
                // wrong, not that WSL is off; it is off only where it is not installed.
                wslAvailable = statusRun.Value.ExitCode == 0 ? true : wslInstalled() == false ? false : null;
                if (wslAvailable == true) wslDefaultVersion = ReadWslDefaultVersion();
            }

            var listRun = statusRun is null ? null : await AskAsync(["--list", "--verbose"], watcher, cancellationToken);
            // With no Linux at all WSL ends the list with an error too, so its own record tells an empty list from a failed one.
            if (listRun is { ExitCode: 0 })
            {
                string decoded = HostSurveyParsers.DecodeWslOutput(listRun.Value.RawOut);
                var ids = registrations();
                distros = [.. HostSurveyParsers.ParseWslListVerbose(decoded).Select(d => d with { Registration = ids.GetValueOrDefault(d.Name) })];
            }
            // WSL is on, but nobody knows which Linux is there: that is no answer, and not an empty list.
            else if (wslAvailable == true && (listRun is null || linuxRegistered() != false))
                wslAvailable = null;
        }

        var existingInstalls = DetectLocalSu2Installs();

        sw.Stop();
        return new HostSurveyFact(
            FactId: "survey-" + Guid.NewGuid().ToString("N")[..12],
            AtUtc: DateTimeOffset.UtcNow,
            Os: SetupOs.Windows,
            OsName: osName,
            OsBuild: osBuild,
            Arch: arch,
            FreeDiskBytes: freeDisk,
            RebootPending: rebootPending,
            VirtualizationFirmwareEnabled: hypervisorPresent,
            HypervisorPresent: hypervisorPresent,
            WslAvailable: wslAvailable,
            WslDefaultVersion: wslDefaultVersion,
            WslDistros: distros,
            ExistingInstalls: existingInstalls,
            DeviceMaker: maker,
            ManagedDeviceHint: managedHint,
            ProxyDetected: null,
            DurationMs: sw.ElapsedMilliseconds,
            VirtualMachineService: virtualMachineService(),
            BootId: ReadBootId(),
            UptimeMs: Environment.TickCount64);
    }

    private async Task<(int ExitCode, byte[] RawOut)?> AskAsync(string[] args, IProgress<SetupWait?>? watcher, CancellationToken ct)
    {
        if (await wsl(args, FirstLimit, ct).ConfigureAwait(false) is { } first) return first;
        if (watcher is null) return await wsl(args, UnseenLimit, ct).ConfigureAwait(false);
        return await WatchedWait.RunAsync(wsl(args, Timeout.InfiniteTimeSpan, ct), s => SetupRunCopy.Waiting(SetupRunCopy.ForWsl, s), watcher, pace).ConfigureAwait(false);
    }

    /// <summary>
    /// Windows' number of this boot ("incremented for each boot attempt by the OS loader": KUSER_SHARED_DATA.BootId, ntddk.h), read from the
    /// page Windows shows every process at a fixed address, on x64 and ARM64 alike. It is no time, so a changed clock does not move it.
    /// assume: a shutdown with fast startup brings the same kernel back and so keeps the number, which is right, for it is no restart
    /// (inferred: the page belongs to the kernel that is saved and restored). Nothing rests on it: the number alone never shows a restart
    /// (<see cref="WslReadiness"/>). It is checked against the registry's copy on this ARM64 computer only.
    /// </summary>
    internal static long? ReadBootId()
    {
        if (!OperatingSystem.IsWindows()) return null;
        uint id = unchecked((uint)Marshal.ReadInt32((nint)0x7FFE_02C4));
        return id == 0 ? null : id;
    }

    /// <summary>Whether WSL is installed: its service, of today's WSL or of the older one that came with Windows. Null when it cannot be read.</summary>
    private static bool? ReadWslInstalled()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var today = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\WslService", writable: false);
            using var older = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\LxssManager", writable: false);
            return today is not null || older is not null;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// <summary>WSL's id of each registered Linux, by its name; without those that cannot be read.</summary>
    private static IReadOnlyDictionary<string, string> ReadRegistrations()
    {
        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!OperatingSystem.IsWindows()) return ids;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss", writable: false);
            foreach (string id in key?.GetSubKeyNames() ?? [])
            {
                using var entry = key!.OpenSubKey(id, writable: false);
                if (entry?.GetValue("DistributionName") is string name) ids[name] = id;
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return ids;
    }

    /// <summary>Whether WSL's own record names any Linux of this user; null when it cannot be read.</summary>
    private static bool? ReadLinuxRegistered()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss", writable: false);
            return key is not null && key.GetSubKeyNames().Any(name => Guid.TryParse(name, out _));
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// <summary>One read-only call: null when it gave no answer within <paramref name="limit"/>, exit code -1 when wsl.exe cannot be started.</summary>
    private static async Task<(int ExitCode, byte[] RawOut)?> RunReadOnlyWslAsync(string[] args, TimeSpan limit, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo("wsl.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (string a in args) psi.ArgumentList.Add(a);

            using var proc = Process.Start(psi);
            if (proc is null) return null;

            using var ms = new MemoryStream();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(limit);

            var copyTask = proc.StandardOutput.BaseStream.CopyToAsync(ms, timeout.Token);
            var errDrain = proc.StandardError.BaseStream.CopyToAsync(Stream.Null, timeout.Token);
            try
            {
                await Task.WhenAll(copyTask, errDrain, proc.WaitForExitAsync(timeout.Token)).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The silent wsl.exe goes; the Linux it asked about is not touched.
                try { proc.Kill(); }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                ct.ThrowIfCancellationRequested();
                return null;
            }
            return (proc.ExitCode, ms.ToArray());
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return (-1, []);
        }
    }

    /// <summary>WSL's default version from the value WSL itself reads; when it is absent WSL uses 2. Recorded for the report, never for a decision.</summary>
    private static int? ReadWslDefaultVersion()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss", writable: false);
            return key?.GetValue("DefaultVersion") as int? ?? 2;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether Windows' virtual machine service (<c>vmcompute</c>) is installed: the same sign WSL's own <c>--status</c> reads before it
    /// prints its virtualization warning. Null when the registry cannot be read.
    /// </summary>
    private static bool? ReadVirtualMachineService()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\vmcompute", writable: false);
            return key is not null;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    private static long? ReadSystemDriveFreeBytes()
    {
        try
        {
            string sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var drive = new DriveInfo(sysRoot);
            return drive.IsReady ? drive.AvailableFreeSpace : null;
        }
        catch
        {
            return null;
        }
    }

    private static IReadOnlyList<ExistingInstallInfo> DetectLocalSu2Installs()
    {
        var list = new List<ExistingInstallInfo>();
        try
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData)) return list;
            string su2Exe = Path.Combine(localAppData, "CFD Workbench", "su2-8.5.0", "SU2_CFD.exe");
            if (File.Exists(su2Exe))
            {
                string sha = SolverLauncher.ComputeFileSha256(su2Exe);
                list.Add(new ExistingInstallInfo("SU2", "v8.5.0", Path.GetDirectoryName(su2Exe)!, sha, true, true));
            }
        }
        catch
        {
            // Ignore unreadable optional paths.
        }
        return list;
    }

    [SupportedOSPlatform("windows")]
    private static (string Name, int Build) ReadWindowsVersionRegistry(string fallbackName, int fallbackBuild)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", writable: false);
            if (key is null) return (fallbackName, fallbackBuild);
            int build = fallbackBuild;
            if (key.GetValue("CurrentBuildNumber") is string bStr &&
                int.TryParse(bStr, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed))
                build = parsed;
            string product = key.GetValue("ProductName") as string ?? fallbackName;
            if (build >= 22000 && product.Contains("Windows 10", StringComparison.OrdinalIgnoreCase))
                product = product.Replace("Windows 10", "Windows 11", StringComparison.OrdinalIgnoreCase);
            return (product, build);
        }
        catch
        {
            return (fallbackName, fallbackBuild);
        }
    }

    [SupportedOSPlatform("windows")]
    private static bool? ReadRebootPendingRegistry()
    {
        try
        {
            using var cbs = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending", false);
            if (cbs is not null) return true;
            using var wu = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired", false);
            if (wu is not null) return true;
            return false;
        }
        catch
        {
            return null;
        }
    }

    [SupportedOSPlatform("windows")]
    private static string? ReadSystemManufacturerRegistry()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS", false);
            return key?.GetValue("SystemManufacturer") as string;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Whether the organisation's policy turns WSL off: the key and value WSL itself reads (microsoft/WSL, wslpolicies.h).</summary>
    [SupportedOSPlatform("windows")]
    private static bool? ReadManagedDeviceHintRegistry()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\WSL", false);
            if (key?.GetValue("AllowWSL") is int allow && allow == 0) return true;
            return false;
        }
        catch
        {
            return null;
        }
    }

    [SupportedOSPlatform("windows")]
    private static bool? ReadHypervisorRegistryHint()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\hvboot", false);
            if (key?.GetValue("Start") is int start && start <= 2) return true;
            return null;
        }
        catch
        {
            return null;
        }
    }
}

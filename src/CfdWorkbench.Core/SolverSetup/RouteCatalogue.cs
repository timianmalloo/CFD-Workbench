using System.Globalization;
using System.Text;

namespace CfdWorkbench.Core.SolverSetup;

/// <summary>
/// Product-published Route catalogue and Cause table (docs/design/guided-solver-setup.md §0, §3, §8; Ruling 69).
/// Pure zero-I/O data with deterministic BLAKE3/SHA-256 build-manifest verification (A8.5).
/// </summary>
public static class RouteCatalogue
{
    public const string WinWslOpenFoamId = "win-wsl-of2512";
    public const string WinSu2Id = "win-su2-850";

    public const string OpenFoamGpgFingerprint = "DC93C096174122E256DA24063386DD74948D208F";

    /// <summary>
    /// SHA-256 of the binary key ring setup writes to <c>signed-by=</c> (1157 bytes): https://dl.openfoam.com/pubkey.gpg, dearmored,
    /// as fetched on 2026-12-16 (one public key, one user id, one signature). A ring with any other byte is refused, so a second key
    /// can never ride in beside the real one (Security lens, Ruling 340 review).
    /// </summary>
    public const string OpenFoamKeyringSha256 = "6d17d37b82fc840b8a5c767545703df7264cfa3e30f9cf74556ebb124bda1a93";

    /// <summary>
    /// The one WSL distro name rule (Ruling 339, OQ-3). The guided setup imports <see cref="WslDistroName"/> on every processor.
    /// A distro installed by hand before the rule, <see cref="LegacyArm64WslDistroName"/>, keeps qualifying with no reinstall.
    /// A run tries <see cref="WslDistroCandidates"/> in order and uses the first the survey lists as WSL 2. Every other copy of
    /// the name in the product derives from these two.
    /// </summary>
    public const string WslDistroName = "cfdw-openfoam2512";

    /// <summary>The developer laptop's hand-installed distro (Ruling 339): tried after the neutral name, never created by setup.</summary>
    public const string LegacyArm64WslDistroName = WslDistroName + "-arm64";

    /// <summary>The names a run tries, in order: the neutral name first (Ruling 339, OQ-3).</summary>
    public static IReadOnlyList<string> WslDistroCandidates { get; } = [WslDistroName, LegacyArm64WslDistroName];

    /// <summary>The first candidate the list holds as a WSL 2 distro, or null when none qualifies.</summary>
    public static string? QualifiedWslDistro(IEnumerable<WslDistroInfo> distros)
    {
        ArgumentNullException.ThrowIfNull(distros);
        var list = distros as IReadOnlyCollection<WslDistroInfo> ?? distros.ToList();
        return WslDistroCandidates.FirstOrDefault(name =>
            list.Any(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase) && d.Version >= 2));
    }

    /// <summary>
    /// The distro a run uses: the first candidate that qualifies; else the first candidate listed at all (so a refusal can say
    /// it runs under WSL 1); else the name the setup imports.
    /// </summary>
    public static string PickWslDistro(IEnumerable<WslDistroInfo> distros)
    {
        ArgumentNullException.ThrowIfNull(distros);
        var list = distros as IReadOnlyCollection<WslDistroInfo> ?? distros.ToList();
        return QualifiedWslDistro(list)
            ?? WslDistroCandidates.FirstOrDefault(name => list.Any(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)))
            ?? WslDistroName;
    }

    /// <summary>The route's pins for one processor: those made for it, and those that serve every processor.</summary>
    public static IReadOnlyList<RoutePin> PinsFor(RouteDefinition route, SetupArch arch)
    {
        ArgumentNullException.ThrowIfNull(route);
        return route.Pins.Where(p => p.Arch is null || p.Arch == arch).ToList();
    }

    /// <summary>
    /// The pin a step card shows: the one carrying the step's licence, else the route's first, among the pins for the surveyed
    /// processor (all pins when the processor is not known yet).
    /// </summary>
    public static RoutePin? PinForStep(RouteDefinition route, StepDefinition step, SetupArch? arch)
    {
        ArgumentNullException.ThrowIfNull(step);
        var pins = arch is { } a ? PinsFor(route, a) : route.Pins;
        return pins.FirstOrDefault(p => p.LicenseId == step.TermsId) ?? pins.FirstOrDefault();
    }

    /// <summary>
    /// The download size a step card shows (FR-116): taken from the surveyed processor's pin, as the hash already is, so the ARM64
    /// card shows the arm64 package's size. A step that downloads nothing, or a computer not surveyed yet, keeps the catalogue text.
    /// </summary>
    public static string DownloadEstimateFor(RouteDefinition route, StepDefinition step, SetupArch? arch)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (arch is null || string.Equals(step.DownloadEstimate, "none", StringComparison.OrdinalIgnoreCase))
            return step.DownloadEstimate;
        var pin = PinForStep(route, step, arch);
        return pin is { SizeBytes: > 0 }
            ? Math.Round(pin.SizeBytes / 1e6, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + " MB"
            : step.DownloadEstimate;
    }

    public const string Gpl3SummaryText =
        "GNU GENERAL PUBLIC LICENSE Version 3, 29 June 2007. Copyright (C) 2007 Free Software Foundation, Inc. " +
        "Everyone is permitted to copy and distribute verbatim copies of this license document, but changing it is not allowed. " +
        "OpenFOAM is free software distributed under GPL-3.0 without any warranty.";

    public const string Lgpl21SummaryText =
        "GNU LESSER GENERAL PUBLIC LICENSE Version 2.1, February 1999. Copyright (C) 1991, 1999 Free Software Foundation, Inc. " +
        "SU2 is distributed under LGPL-2.1 without any warranty.";

    /// <summary>The verbatim licence text for <paramref name="termsId"/>, or null when no text is registered for that licence.</summary>
    public static string? TermsTextFor(string? termsId) => termsId switch
    {
        "GPL-3.0" => Gpl3SummaryText,
        "LGPL-2.1" => Lgpl21SummaryText,
        _ => null
    };

    public static IReadOnlyList<CauseEntry> AllCauses { get; } =
    [
        new("win.build-too-old", "Windows needs an update before WSL can run.", "Open Windows Update in Settings, install updates, then check again.", null, "Inferred"),
        new("win.virtualization-off", "Virtualization is off in this PC's firmware.", "Restart into your PC's firmware setup, turn on virtualization, save and restart, then check again.", null, "Inferred"),
        new("win.wsl-feature-missing", "WSL is not turned on yet.", "Start step 1 again to turn on WSL.", "wsl.enable", "Inferred"),
        new("win.uac-declined", "You chose No. Nothing changed.", "Start this step again when you are ready and choose Yes in the Windows prompt.", "wsl.enable", "Inferred"),
        new("win.restart-pending", "Windows still needs a restart.", "Save your work and restart Windows, then reopen CFD Workbench.", "os.restart", "Inferred"),
        new("win.policy-blocked", "Your organisation's settings block WSL on this PC.", "The 3D solve needs WSL, so it cannot run on this computer now. Designing wings and the quick analyses work without it. Ask your IT team to allow WSL. Solving in Azure is planned, but not available yet.", null, "Flagged"),
        new("win.store-blocked", "Windows could not download WSL.", "Check your internet connection and try step 1 again.", "wsl.enable", "Flagged"),
        new("net.offline", "No internet connection.", "Reconnect to the internet and try this step again.", null, "Inferred"),
        new("net.proxy-auth", "This network asks for a sign-in before it allows the download.", "Sign in to the network, or try another one, then try this step again. If it stays, copy a report for your IT team.", null, "Verified"),
        new("net.server", "The download server did not answer as it should.", "Nothing is wrong on this computer. Try this step again later.", null, "Verified"),
        new("net.file-gone", "The tested file is no longer at its address.", "Copy a report so a new tested file can be pinned.", null, "Verified"),
        new("net.interrupted", "The download was cut off before it was complete.", "What came so far is kept. Check your internet connection and try this step again; it goes on from there.", null, "Verified"),
        new("net.proxy-tls", "A network filter blocked the download.", "Try another network, or copy a report to share with your IT team.", null, "Flagged"),
        new("download.hash-mismatch", "The download did not match the tested file and was deleted.", "Try downloading once more; if it repeats, copy a report.", null, "Verified"),
        new("disk.low", "Not enough free disk space on the target drive.", "Free up disk space, then click Check again.", null, "Inferred"),
        new("route.parent-missing", "The setup folder could not be created or written to.", "Check folder permissions and disk space, then try this step again.", null, "Verified"),
        new("wsl.no-answer", "Setup could not confirm WSL, Windows' built-in Linux: it gave no answer, or an error.", "Nothing was changed. Save your work, restart Windows, then open Solver setup again.", null, "Inferred"),
        new("wsl.import-failed", "Windows could not create the private Linux.", "Try this step again, or copy a report.", "wsl.base.import", "Flagged"),
        new("wsl.name-taken", "A Linux with the name setup uses is already on this computer, and setup did not make it.", "Setup leaves it as it is. If you do not need it, you can remove it yourself, with everything in it: Technical details shows how. Then start setup again.", null, "Verified"),
        new("wsl.not-proven", "Setup cannot prove that it made the Linux with the name setup uses.", "Setup leaves it as it is. If you do not need it, you can remove it yourself, with everything in it: Technical details shows how. Then start setup again.", null, "Verified"),
        new("wsl.mark-unreadable", "Setup could not read its own mark in the Linux with the name setup uses.", "Setup leaves it as it is. Try this step again; if it repeats, copy a report.", null, "Inferred"),
        new("apt.unreachable", "The private Linux could not reach OpenFOAM's package server.", "Check your internet connection and try again.", null, "Inferred"),
        new("apt.version-gone", "The tested OpenFOAM build is no longer offered by its publisher.", "Copy a report so a new tested build can be pinned.", null, "Inferred"),
        new("apt.locked", "The private Linux is busy with its own updates, so OpenFOAM could not be installed yet.", "Wait a few minutes, then try this step again.", null, "Inferred"),
        new("apt.broken", "An earlier install in the private Linux was cut short and could not be repaired.", "Choose Remove what setup installed, then start setup again. Your designs stay as they are.", null, "Inferred"),
        new("av.quarantined", "Your security software removed SU2 after unpacking.", "Copy a report so we can help; do not turn off your security software.", null, "Flagged"),
        new("smoke.banner", "CFD Workbench could not switch off case code; this is an app fault.", "Copy a report so this app fault can be fixed.", null, "Verified"),
        new("smoke.build-mismatch", "This is a different OpenFOAM build than the tested one.", "Install the tested build.", null, "Verified"),
        new("smoke.scalar", "The test result did not match the tested build.", "Install the tested build, or copy a report.", null, "Verified"),
        new("smoke.no-outputs", "The test finished without writing its result files.", "Try the test again, or copy a report.", null, "Verified"),
        new("smoke.timeout", "The test run took longer than the 60 second limit.", "Try the test again.", null, "Inferred"),
        new("unknown", "Setup stopped with an error CFD Workbench does not recognise.", "Copy a report and share it with whoever helps you with this computer.", null, "Inferred")
    ];

    private static readonly Dictionary<string, CauseEntry> CauseMap =
        AllCauses.ToDictionary(c => c.Code, StringComparer.Ordinal);

    public static IReadOnlyList<FirmwareClickPath> FirmwareClickPaths { get; } =
    [
        new("lenovo", "Lenovo", "F1 (some models: F2)",
        [
            "Save your work, then restart.",
            "When the Lenovo logo appears, press F1 or F2 until firmware setup opens.",
            "Open Security, then Virtualization, then Intel Virtualization Technology or AMD SVM Mode, and choose Enabled.",
            "Press F10, then choose Yes to save and restart.",
            "Open CFD Workbench so setup checks again."
        ]),
        new("dell", "Dell", "F2",
        [
            "Save your work, then restart.",
            "When the Dell logo appears, press F2 repeatedly until firmware setup opens.",
            "Open Virtualization Support, choose Virtualization, and turn on Enable Intel Virtualization Technology or AMD SVM.",
            "Choose Apply, then Exit to restart.",
            "Open CFD Workbench so setup checks again."
        ]),
        new("hp", "HP", "F10",
        [
            "Save your work, then restart.",
            "When the HP logo appears, press F10 until firmware setup opens.",
            "Open Advanced or System Configuration, find Virtualization Technology (VTx or SVM), and choose Enabled.",
            "Press F10 to save changes and exit.",
            "Open CFD Workbench so setup checks again."
        ]),
        new("generic", "this PC", "F2 or Delete",
        [
            "Save your work, then restart.",
            "When your PC maker's logo appears, press F2 or Delete until firmware setup opens.",
            "Open Advanced or CPU settings, find Virtualization (Intel VT-x or AMD SVM), and choose Enabled.",
            "Save your changes and exit to restart.",
            "Open CFD Workbench so setup checks again."
        ])
    ];

    public static IReadOnlyList<RouteDefinition> AllRoutes { get; } = BuildRoutes();

    private static readonly Dictionary<string, RouteDefinition> RouteMap =
        AllRoutes.ToDictionary(r => r.Id, StringComparer.Ordinal);

    /// <summary>Pinned deterministic BLAKE3 hash of the canonical route catalogue (A8.5).</summary>
    public static string ExpectedManifestBlake3 { get; } =
        "5e21670d9685636c9baaedfdf8210ec401dbfc7197c8f15b9aa8f494455a248a";

    /// <summary>Pinned deterministic SHA-256 hash of the canonical route catalogue (A8.5).</summary>
    public static string ExpectedManifestSha256 { get; } =
        "bc4136a42a5e535f7a96342eb327e8ce916b9413e5eeb4d6d5a12de4b4faaeb8";

    public static RouteDefinition GetRoute(string routeId) =>
        RouteMap.TryGetValue(routeId, out var route)
            ? route
            : throw new ContractError("SETUP-ROUTE-UNKNOWN", $"Unknown solver route '{routeId}'.");

    public static bool TryGetRoute(string routeId, out RouteDefinition? route) =>
        RouteMap.TryGetValue(routeId, out route);

    public static CauseEntry GetCause(string? code) =>
        code is not null && CauseMap.TryGetValue(code, out var entry)
            ? entry
            : CauseMap["unknown"];

    public static FirmwareClickPath GetFirmwareClickPath(string? deviceMaker)
    {
        if (!string.IsNullOrWhiteSpace(deviceMaker))
        {
            foreach (var entry in FirmwareClickPaths)
            {
                if (entry.MakerKey != "generic" &&
                    deviceMaker.Contains(entry.MakerKey, StringComparison.OrdinalIgnoreCase))
                    return entry;
            }
        }
        return FirmwareClickPaths[^1];
    }

    public static (string Blake3, string Sha256) ComputeManifestHashes(IReadOnlyList<RouteDefinition>? routes = null)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(SerializeCanonical(routes ?? AllRoutes));
        return (Identity.Blake3(bytes), Identity.Sha256(bytes));
    }

    /// <summary>Verifies the route catalogue against its pinned build-manifest digest (A8.5).</summary>
    public static void VerifyManifest(IReadOnlyList<RouteDefinition>? routes = null)
    {
        var actual = ComputeManifestHashes(routes);
        if (!string.Equals(actual.Blake3, ExpectedManifestBlake3, StringComparison.Ordinal) ||
            !string.Equals(actual.Sha256, ExpectedManifestSha256, StringComparison.Ordinal))
        {
            throw new ContractError(
                "SETUP-MANIFEST-HASH",
                $"Solver route catalogue manifest mismatch (actual blake3={actual.Blake3}, sha256={actual.Sha256}).");
        }
    }

    internal static string SerializeCanonical(IReadOnlyList<RouteDefinition> routes)
    {
        var sb = new StringBuilder();
        foreach (var r in routes.OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            sb.Append("ROUTE|").Append(r.Id).Append('|').Append(r.Version).Append('|')
              .Append(r.Os).Append('|').Append(r.MinOsBuild.ToString(CultureInfo.InvariantCulture)).Append('|')
              .Append(r.BackendName).Append('|').Append(r.BackendVersion).Append('|')
              .Append(r.RequiredDiskBytes.ToString(CultureInfo.InvariantCulture)).Append('|')
              .Append(r.ExpectedBuildId ?? "").Append('|')
              .Append(r.SmokeScalarName ?? "").Append('|')
              .Append(r.SmokeScalarReference?.ToString("R", CultureInfo.InvariantCulture) ?? "").Append('|')
              .Append(r.SmokeRelativeTolerance?.ToString("R", CultureInfo.InvariantCulture) ?? "").Append('\n');
            foreach (var p in r.Pins)
            {
                sb.Append("PIN|").Append(p.Id).Append('|').Append(p.FileName).Append('|')
                  .Append(p.Url).Append('|').Append(p.SizeBytes.ToString(CultureInfo.InvariantCulture))
                  .Append('|').Append(p.Sha256).Append('|').Append(p.Arch?.ToString() ?? "").Append('\n');
            }
            foreach (var s in r.Steps)
            {
                sb.Append("STEP|").Append(s.Id).Append('|').Append(s.Kind).Append('|')
                  .Append(s.NeedsAdmin ? "1" : "0").Append('|').Append(s.NeedsRestart ? "1" : "0").Append('|')
                  .Append(s.DoneCheckId).Append('\n');
            }
        }
        return sb.ToString();
    }

    private static IReadOnlyList<RouteDefinition> BuildRoutes()
    {
        var winWslRoute = new RouteDefinition(
            Id: WinWslOpenFoamId,
            Version: "2512.1.0",
            DisplayName: "OpenFOAM v2512 on this PC (in WSL)",
            Reason: "The same OpenFOAM you already use, kept separate from anything else on your PC. Windows asks for permission once and needs one restart.",
            Os: SetupOs.Windows,
            SupportedArches: [SetupArch.X64, SetupArch.Arm64],
            MinOsBuild: 19041,
            BackendName: "OpenFOAM",
            BackendVersion: "v2512",
            RequiredDiskBytes: 4_294_967_296L,
            ExpectedBuildId: "_bd2b6720-20260127",
            SmokeScalarName: "courant_mean",
            SmokeScalarReference: 0.222158,
            SmokeRelativeTolerance: 1e-3,
            // The image and the package are picked by the surveyed processor (Ruling 339). Sources and hashes as opened on
            // 2026-12-15 (docs/proof/distro-name/README.md): Canonical publishes the amd64 WSL image on releases.ubuntu.com and
            // the arm64 one on cdimage.ubuntu.com, each in that folder's SHA256SUMS; the .deb hashes are the entries of OpenFOAM's
            // signed noble Packages index per processor (arm64 also in docs/proof/wsl-preflight/2026-10-21-arm64-download.json).
            Pins:
            [
                new("ubuntu-wsl-amd64", "ubuntu-24.04.5-wsl-amd64.wsl",
                    "https://releases.ubuntu.com/noble/ubuntu-24.04.5-wsl-amd64.wsl",
                    388_975_696L, "bb415d824822c4b878125729af451a5d18fb13d1cf5cbed9a7393ad64ac6039e", Arch: SetupArch.X64),
                new("ubuntu-wsl-arm64", "ubuntu-24.04.5-wsl-arm64.wsl",
                    "https://cdimage.ubuntu.com/releases/noble/release/ubuntu-24.04.5-wsl-arm64.wsl",
                    388_300_496L, "74478b5024d9047397ba79d17c27f73caf85ada4988f88cffc2892d65e6a806b", Arch: SetupArch.Arm64),
                new("openfoam2512-deb", "openfoam2512_2512.0-2_amd64.deb",
                    "https://dl.openfoam.com/repos/deb/dists/noble/main/binary-amd64/Packages",
                    68_264_976L, "c59e65ffd99c9143fd7c2594dc9776e9d7190124965efdb667e28677d93f3fed",
                    "GPL-3.0", Gpl3SummaryText, SetupArch.X64),
                new("openfoam2512-deb-arm64", "openfoam2512_2512.0-2_arm64.deb",
                    "https://dl.openfoam.com/repos/deb/dists/noble/main/binary-arm64/Packages",
                    61_532_936L, "f01ec4093ac66ad6afcb61ed0144e5ee3df2425a16ffea52f45c93f7c1e588a5",
                    "GPL-3.0", Gpl3SummaryText, SetupArch.Arm64),
                new("openfoam2512-gpg", "pubkey.gpg",
                    "https://dl.openfoam.com/pubkey.gpg",
                    0L, OpenFoamGpgFingerprint)
            ],
            Steps:
            [
                new("survey.win", StepKind.Survey, "Look at this PC",
                    "Checks Windows version, free disk space, virtualization, WSL state, and any existing OpenFOAM.",
                    "Reads basic machine information without changing anything.",
                    "a few seconds", "none", false, false, false, null, "survey.recorded",
                    "wsl.exe --status; wsl.exe --list --verbose; OS build and free disk check", null,
                    ["win.build-too-old", "win.virtualization-off", "disk.low"]),
                new("wsl.enable", StepKind.OsHandoff, "Turn on WSL, Windows' built-in Linux",
                    "OpenFOAM is Linux software. WSL is Microsoft's built-in way to run Linux programs on Windows.",
                    "Windows asks for your permission once, then turns on WSL.",
                    "about 3 min", "Windows component", true, true, false, null, "wsl.enabled",
                    "wsl.exe --install --no-distribution (via Windows administrator prompt)", null,
                    ["win.uac-declined", "win.virtualization-off", "win.wsl-feature-missing", "win.policy-blocked", "win.store-blocked"]),
                new("os.restart", StepKind.OsHandoff, "Restart Windows",
                    "Windows must restart to finish turning on WSL.",
                    "Restart Windows, then open CFD Workbench and continue setup. Setup never restarts Windows itself.",
                    "about 2 min", "none", false, true, false, null, "os.restarted",
                    "The user restarts Windows; setup then checks wsl.exe --status", null,
                    ["win.restart-pending"]),
                new("wsl.base.download", StepKind.Download, "Download Ubuntu for WSL",
                    "Ubuntu is the Linux system that OpenFOAM's publishers build packages for.",
                    "Downloads the official Ubuntu 24.04 image from Canonical and verifies its SHA-256 hash.",
                    "about 2 min", "389 MB", false, false, true, "cache.clear", "wsl.base-verified",
                    "GET the image for this PC's processor: https://releases.ubuntu.com/noble/ubuntu-24.04.5-wsl-amd64.wsl (x64) or " +
                    "https://cdimage.ubuntu.com/releases/noble/release/ubuntu-24.04.5-wsl-arm64.wsl (ARM64), checked against its pinned sha256",
                    null, ["net.offline", "net.proxy-tls", "download.hash-mismatch", "disk.low"]),
                new("wsl.base.import", StepKind.Place, "Create a private Linux for CFD Workbench",
                    "Keeps OpenFOAM separate from any other Linux or tools on your PC.",
                    "Creates the app-owned folder and imports Ubuntu into a private WSL 2 distribution.",
                    "about 1 min", "none", false, false, true, "wsl.unregister", "wsl.distro-imported",
                    $"wsl.exe --import {WslDistroName} %LOCALAPPDATA%\\CFD Workbench\\wsl\\{WslDistroName} ubuntu-24.04.5-wsl-amd64.wsl (x64) or ubuntu-24.04.5-wsl-arm64.wsl (ARM64) --version 2",
                    null, ["route.parent-missing", "wsl.import-failed", "disk.low"]),
                new("of.repo", StepKind.Run, "Add OpenFOAM's package source",
                    "Points the private Linux to OpenFOAM's official signed package repository.",
                    "Writes the repository configuration and verified signing key, then refreshes the package index.",
                    "a few seconds", "none", false, false, false, null, "of.repo-ready",
                    $"write /etc/apt/sources.list.d/openfoam.list (key {OpenFoamGpgFingerprint}); wsl.exe -d {WslDistroName} -u root -e /usr/bin/apt-get update",
                    null, ["route.parent-missing", "apt.unreachable", "net.proxy-tls"]),
                new("of.install", StepKind.Run, "Install OpenFOAM",
                    "Installs the tested OpenFOAM v2512 runtime without extra compilers.",
                    "Downloads and installs the pinned OpenFOAM runtime packages and verifies the package hash.",
                    "about 3 min", "68 MB", false, false, true, "wsl.unregister", "of.installed",
                    $"wsl.exe -d {WslDistroName} -u root -e /usr/bin/env DEBIAN_FRONTEND=noninteractive /usr/bin/apt-get install -y --no-install-recommends openfoam2512=2512.0-2 openfoam2512-common=2512.0-2",
                    "GPL-3.0", ["apt.unreachable", "apt.version-gone", "apt.locked", "apt.broken", "download.hash-mismatch", "disk.low"]),
                new("of.identify", StepKind.Run, "Start OpenFOAM once",
                    "Confirms OpenFOAM starts inside the private Linux and prints its build banner.",
                    "Starts OpenFOAM through CFD Workbench's clean launcher to read its build identifier.",
                    "a few seconds", "none", false, false, false, null, "of.identified",
                    $"wsl.exe -d {WslDistroName} -e /usr/bin/openfoam2512 foamVersion", null,
                    ["smoke.banner", "smoke.build-mismatch"]),
                new("smoke.openfoam", StepKind.Smoke, "Test run",
                    "Proves OpenFOAM solves accurately on this PC with case code switched off.",
                    "Runs the bundled cavity test case inside a fresh app-owned folder and checks outputs, banner, and Courant number.",
                    "about 5 s", "none", false, false, false, null, "smoke.openfoam-passed",
                    $"wsl.exe -d {WslDistroName} -e /usr/bin/openfoam2512 blockMesh && icoFoam (allowSystemOperations 0, Disallowing banner, Courant mean 0.222158)",
                    null, ["route.parent-missing", "smoke.banner", "smoke.build-mismatch", "smoke.scalar", "smoke.no-outputs", "smoke.timeout", "disk.low"])
            ],
            UndoStepIds: ["wsl.unregister", "cache.clear"],
            Causes: AllCauses);

        var winSu2Route = new RouteDefinition(
            Id: WinSu2Id,
            Version: "8.5.0.1",
            DisplayName: "SU2 v8.5.0 (runs directly on Windows)",
            Reason: "Installs in about 2 minutes with no administrator prompt and no restart. Does not support free surface or cavitation.",
            Os: SetupOs.Windows,
            SupportedArches: [SetupArch.X64, SetupArch.Arm64],
            MinOsBuild: 19041,
            BackendName: "SU2",
            BackendVersion: "v8.5.0",
            RequiredDiskBytes: 268_435_456L,
            ExpectedBuildId: "v8.5.0",
            SmokeScalarName: "cd_cylinder",
            SmokeScalarReference: 2.885552317,
            SmokeRelativeTolerance: 1e-2,
            Pins:
            [
                new("su2-win64-omp", "SU2-v8.5.0-win64-omp.zip",
                    "https://github.com/su2code/SU2/releases/download/v8.5.0/SU2-v8.5.0-win64-omp.zip",
                    28_043_921L, "4466fe21aedb5e0bad57afd45f829acbdec6ec79fe8c3f8954ddea06a4b4bc11",
                    "LGPL-2.1", Lgpl21SummaryText)
            ],
            Steps:
            [
                new("survey.win", StepKind.Survey, "Look at this PC",
                    "Checks Windows version and free disk space.",
                    "Reads basic machine information without changing anything.",
                    "a few seconds", "none", false, false, false, null, "survey.recorded",
                    "OS build and free disk check", null, ["win.build-too-old", "disk.low"]),
                new("su2.download", StepKind.Download, "Download SU2 v8.5.0",
                    "Downloads the tested native Windows SU2 package after you accept its licence.",
                    "Downloads SU2 from GitHub and verifies its SHA-256 hash and file size.",
                    "about 1 min", "28 MB", false, false, true, "cache.clear", "su2.zip-verified",
                    "GET https://github.com/su2code/SU2/releases/download/v8.5.0/SU2-v8.5.0-win64-omp.zip (sha256 4466fe21aedb5e0bad57afd45f829acbdec6ec79fe8c3f8954ddea06a4b4bc11)",
                    "LGPL-2.1", ["net.offline", "net.proxy-tls", "download.hash-mismatch", "disk.low"]),
                new("su2.place", StepKind.Place, "Unpack SU2 into CFD Workbench's folder",
                    "Places SU2 inside the app's own folder without administrator approval.",
                    "Unpacks SU2_CFD.exe and records its hash.",
                    "a few seconds", "none", false, false, true, "su2.remove", "su2.placed-verified",
                    "unzip SU2-v8.5.0-win64-omp.zip -> %LOCALAPPDATA%\\CFD Workbench\\su2-8.5.0", null,
                    ["route.parent-missing", "av.quarantined", "disk.low"]),
                new("smoke.su2", StepKind.Smoke, "Test run",
                    "Proves SU2 runs and produces valid aerodynamic output on this PC.",
                    "Runs the bundled small 2D incompressible test case and checks its output file and drag coefficient.",
                    "about 10 s", "none", false, false, false, null, "smoke.su2-passed",
                    "SU2_CFD.exe cylinder.cfg (2,048-cell incompressible smoke, reference CD 2.885552317)", null,
                    ["av.quarantined", "smoke.scalar", "smoke.no-outputs", "smoke.timeout", "disk.low"])
            ],
            UndoStepIds: ["su2.remove", "cache.clear"],
            Causes: AllCauses);

        return [winWslRoute, winSu2Route];
    }
}

/// <summary>
/// The typed commands the setup executor runs (Ruling 340): argv only, never a shell and never catalogue text split into words.
/// Inside the distro each runs as root through <c>wsl.exe -d &lt;distro&gt; -u root -e</c>; each step card's technical command
/// shows the same words (a check holds them equal).
/// </summary>
public static class SetupCommands
{
    /// <summary>The OpenFOAM package version the route installs and checks.</summary>
    public const string OpenFoamPackageVersion = "2512.0-2";

    /// <summary>OpenFOAM's signed package repository (HTTPS).</summary>
    public const string OpenFoamRepositoryUrl = "https://dl.openfoam.com/repos/deb";

    public const string SourceListPath = "/etc/apt/sources.list.d/openfoam.list";
    public const string KeyringPath = "/etc/apt/keyrings/openfoam-archive-keyring.gpg";

    /// <summary>The one elevated command in setup (wsl.enable): run by Windows' administrator prompt, never by a shell.</summary>
    public static IReadOnlyList<string> WslEnableArguments { get; } = ["--install", "--no-distribution"];

    public static IReadOnlyList<string> AptGetUpdate { get; } = ["/usr/bin/apt-get", "update"];

    public static IReadOnlyList<string> AptGetInstall { get; } =
    [
        "/usr/bin/env", "DEBIAN_FRONTEND=noninteractive", "/usr/bin/apt-get", "install", "-y", "--no-install-recommends",
        "openfoam2512=" + OpenFoamPackageVersion, "openfoam2512-common=" + OpenFoamPackageVersion
    ];

    /// <summary>Finishes a package install that was cut short, in a Linux setup made; the install is then tried once more.</summary>
    public static IReadOnlyList<string> RepairPackages { get; } =
        ["/usr/bin/env", "DEBIAN_FRONTEND=noninteractive", "/usr/bin/dpkg", "--configure", "-a"];

    /// <summary>The installed state of both packages: one line each, "name version status" (status <c>ii</c> when installed).</summary>
    public static IReadOnlyList<string> InstalledQuery { get; } =
        ["/usr/bin/dpkg-query", "-W", "-f", "${Package} ${Version} ${db:Status-Abbrev}\\n", "openfoam2512", "openfoam2512-common"];

    /// <summary>
    /// SHA-256 of openfoam2512-common 2512.0-2 (Architecture: all, 1,311,782 bytes) in the signed index, the same in the arm64 and
    /// amd64 indexes (fetched 2026-12-16). apt checks the downloaded package against the index, so pinning the index entry pins it.
    /// </summary>
    public const string OpenFoamCommonSha256 = "f438ecbfaff0248b9273502f3b43a6cb1b4f81c07224dbda811f1b48d989026f";

    /// <summary>The index entry of the pinned openfoam2512-common (read-only).</summary>
    public static IReadOnlyList<string> CommonIndexEntry { get; } =
        ["/usr/bin/apt-cache", "show", "--no-all-versions", "openfoam2512-common=" + OpenFoamPackageVersion];

    /// <summary>The signed index's entry for the pinned package version: its Architecture and SHA256 lines are checked against the pin.</summary>
    public static IReadOnlyList<string> IndexEntry { get; } =
        ["/usr/bin/apt-cache", "show", "--no-all-versions", "openfoam2512=" + OpenFoamPackageVersion];

    /// <summary>Where setup writes its mark in a Linux it makes: a random id that is also kept in setup's own record.</summary>
    public const string MarkPath = "/etc/cfd-workbench-setup-id";

    public static IReadOnlyList<string> ReadMark { get; } = ["/usr/bin/cat", MarkPath];

    /// <summary>What a person runs to remove a Linux that setup does not remove; shown under Technical details only.</summary>
    public static string RemoveYourself(string distro) => $"wsl.exe --unregister {distro}   (removes this Linux and everything in it)";

    public static IReadOnlyList<string> ReadSourceList { get; } = ["/usr/bin/cat", SourceListPath];

    /// <summary>The only root commands setup runs in a distro it did not make (a hand-installed one): each reads and writes nothing.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> ReadOnlyRootCommands { get; } = [InstalledQuery, IndexEntry, CommonIndexEntry, ReadSourceList];

    /// <summary>Places a staged file at a fixed path in the distro, creating its folder: <c>install -D -m 0644 src dst</c>.</summary>
    public static IReadOnlyList<string> Place(string wslSourcePath, string destinationPath) =>
        ["/usr/bin/install", "-D", "-m", "0644", wslSourcePath, destinationPath];

    /// <summary>The Debian name of a processor; the image, the package and the source line all use it.</summary>
    public static string DebArch(SetupArch arch) => arch switch
    {
        SetupArch.X64 => "amd64",
        SetupArch.Arm64 => "arm64",
        _ => throw new ContractError("SETUP-ARCH-UNSUPPORTED", $"No OpenFOAM package for processor '{arch}'.")
    };

    /// <summary>The one line of <see cref="SourceListPath"/> for this processor, signed by the key at <see cref="KeyringPath"/>.</summary>
    public static string SourceLine(SetupArch arch) =>
        $"deb [arch={DebArch(arch)} signed-by={KeyringPath}] {OpenFoamRepositoryUrl} noble main";
}

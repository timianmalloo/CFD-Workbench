using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>Relaunches this harness in a child mode with the same launch shape it was started with.</summary>
public static class SelfLaunch
{
    public static ProcessStartInfo StartInfo(string mode) =>
        StartInfo(Environment.ProcessPath!, Assembly.GetEntryAssembly()!.Location, mode);

    public static ProcessStartInfo StartInfo(string processPath, string entryAssembly, string mode)
    {
        // CR1: CFD_TEST_CHILD_WRAPPER="<program> <leading args>" (quote-free) runs a suite child under a crash-capturing wrapper such as ProcDump -x.
        string[] wrapper = Wrapper(mode);
        var info = new ProcessStartInfo(wrapper.Length > 0 ? wrapper[0] : processPath) { UseShellExecute = false };
        if (wrapper.Length > 0)
        {
            foreach (string argument in wrapper[1..]) info.ArgumentList.Add(argument);
            info.ArgumentList.Add(processPath);
        }
        // Under `dotnet X.dll` the process path is the muxer, which needs the entry assembly again; the apphost is the program itself.
        string program = Path.GetFileNameWithoutExtension(entryAssembly), host = Path.GetFileName(processPath);
        if (host != program && host != program + ".exe") info.ArgumentList.Add(entryAssembly);
        info.ArgumentList.Add("--harness");   // the test assembly's Main runs xunit unless told to run the harness (tests/HarnessTests.cs)
        info.ArgumentList.Add(mode);
        return info;
    }

    public const string WrapperVariable = "CFD_TEST_CHILD_WRAPPER";

    /// <summary>The wrapper program and its leading arguments for <paramref name="mode"/>; empty when unset or for a probe mode.</summary>
    /// <remarks>The probe modes (<c>--startup-failure-probe</c>, <c>--inflight-probe</c>, <c>--drain-probe</c>, <c>--drain-probe-hold</c>)
    /// assert their own exit code, process tree or pipe holders, which a wrapper would replace, so they run bare.</remarks>
    public static string[] Wrapper(string mode) => mode.Contains("-probe", StringComparison.Ordinal)
        ? []
        : (Environment.GetEnvironmentVariable(WrapperVariable) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
}

/// <summary>Reads a wrapped child's real exit code: ProcDump -x exits 0 whatever the child's code, and prints the code on stdout.</summary>
public static class ChildWrapper
{
    private static readonly Regex ExitText = new(@"Process Exit:\s*PID\s*\d+,\s*Exit Code\s*0x([0-9A-Fa-f]{1,8})", RegexOptions.None, TimeSpan.FromSeconds(5));

    /// <summary>The child's exit code from the last <c>Process Exit: PID n, Exit Code 0x...</c> line (NULs from ProcDump's UTF-16 text ignored); with no such line, the wrapper's code or 1, and a named FAIL line.</summary>
    public static (int Exit, string? Failure) Read(string mode, IEnumerable<string> lines, int wrapperExit)
    {
        Match? last = null;
        foreach (string line in lines)
        {
            var match = ExitText.Match(line.Replace("\0", "", StringComparison.Ordinal));
            if (match.Success) last = match;
        }
        if (last is null)
            return (wrapperExit != 0 ? wrapperExit : 1, $"FAIL CHILD-WRAPPER {mode}: no ProcDump \"Process Exit\" line in its output, so the child's exit code is unknown");
        return (unchecked((int)uint.Parse(last.Groups[1].Value, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture)), null);
    }
}

public static class SelfLaunchTests
{
    public const string FailureProbe = "--startup-failure-probe";

    public static void Run()
    {
        var failures = new List<string>();
        Check(failures, "unhandled child exception exits with a named code", UnhandledChildExitsNamed);
        Check(failures, "crash detail names the message and a frame; product shape stays type-only", CrashDetailNamesMessageAndFrame);
        Check(failures, "muxer launch passes the entry assembly", () => WithWrapper(null, MuxerLaunchPassesEntryAssembly));
        Check(failures, "apphost launch passes --harness and the mode only", () => WithWrapper(null, AppHostLaunchPassesHarnessAndMode));
        Check(failures, "a child wrapper prefixes its program and arguments", () => WithWrapper("W -a -b DIR", WrapperLaunchPrefixesProgramAndArgs));
        Check(failures, "probe modes run bare under a wrapper", () => WithWrapper("W -a", ProbeModesRunBare));
        Check(failures, "no raw Environment.ProcessPath relaunch", () => NoRawProcessPathRelaunch());
        Check(failures, "no test resolves the repo root at runtime", () => NoRuntimeRepoRootWalk());
        Check(failures, "no cwd-relative tests/ or src/ fixture path", () => NoCwdRelativeFixturePath());
        Check(failures, "no Desktop, Core or Cli test builds a scratch path from the raw temp directory", () => NoRawTempPath());
        Check(failures, "no test passes a literal windows: true|false to a platform branch without a host guard", () => NoForeignOsBranchWithoutHostGuard());
        Check(failures, "no test creates a symbolic link except through TestLinks", () => NoBareSymbolicLinkOutsideTestLinks());
        if (failures.Count > 0) throw new Exception("SelfLaunchTests failed:\n  " + string.Join("\n  ", failures));
        Console.WriteLine("SelfLaunchTests: all 12 cases passed.");
    }

    private static void CrashDetailNamesMessageAndFrame()
    {
        Exception thrown;
        try { ThrowForFrame("probe-message-7"); thrown = null!; } catch (Exception caught) { thrown = caught; }
        string detailed = StartupFailure.Describe(thrown, detail: true), product = StartupFailure.Describe(thrown, detail: false);
        string[] lines = detailed.Split('\n');
        if (lines[0].TrimEnd('\r') != "APP-UNHANDLED APP-CRASH System.InvalidOperationException")
            throw new Exception("first line changed: " + lines[0]);
        if (!detailed.Contains("probe-message-7") || !detailed.Contains(nameof(ThrowForFrame)))
            throw new Exception("detail lacks the message or a frame: " + detailed);
        if (product.Contains("probe-message-7") || product.Contains('\n'))
            throw new Exception("product shape leaked detail: " + product);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowForFrame(string message) => throw new InvalidOperationException(message);

    private static void Check(List<string> failures, string name, Action test)
    {
        try { test(); }
        catch (Exception error) { failures.Add($"{name}: {error.Message}"); }
    }

    // `dotnet X.dll` makes the muxer the process path; relaunching it with the mode alone runs `dotnet --mode`.
    private static void MuxerLaunchPassesEntryAssembly()
    {
        foreach (var muxer in new[] { "/usr/local/share/dotnet/dotnet", "/opt/homebrew/bin/dotnet", "C:/Program Files/dotnet/dotnet.exe" })
            Expect(SelfLaunch.StartInfo(muxer, "/b/CfdWorkbench.Desktop.Tests.dll", "--section-flow"),
                muxer, "/b/CfdWorkbench.Desktop.Tests.dll", "--harness", "--section-flow");
    }

    // The apphost is the program itself. Its name ends in ".Tests", which a naive extension strip would eat.
    private static void AppHostLaunchPassesHarnessAndMode()
    {
        foreach (var apphost in new[] { "/b/CfdWorkbench.Desktop.Tests", "C:/b/CfdWorkbench.Desktop.Tests.exe" })
            Expect(SelfLaunch.StartInfo(apphost, "/b/CfdWorkbench.Desktop.Tests.dll", "--section-flow"),
                apphost, "--harness", "--section-flow");
    }

    // CR1: CFD_TEST_CHILD_WRAPPER launches each child under a debugger-style wrapper (ProcDump -x) to capture a native crash.
    private static void WrapperLaunchPrefixesProgramAndArgs()
    {
        Expect(SelfLaunch.StartInfo("C:/b/CfdWorkbench.Desktop.Tests.exe", "/b/CfdWorkbench.Desktop.Tests.dll", "--section-flow"),
            "W", "-a", "-b", "DIR", "C:/b/CfdWorkbench.Desktop.Tests.exe", "--harness", "--section-flow");
        Expect(SelfLaunch.StartInfo("/usr/local/share/dotnet/dotnet", "/b/CfdWorkbench.Desktop.Tests.dll", "--section-flow"),
            "W", "-a", "-b", "DIR", "/usr/local/share/dotnet/dotnet", "/b/CfdWorkbench.Desktop.Tests.dll", "--harness", "--section-flow");
    }

    // N1/N2: the probe modes assert their own exit code, process tree or pipe holders, so a wrapper must not reach them.
    private static void ProbeModesRunBare()
    {
        const string apphost = "C:/b/CfdWorkbench.Desktop.Tests.exe", dll = "/b/CfdWorkbench.Desktop.Tests.dll";
        foreach (string probe in new[] { FailureProbe, FailureProbe + "=x", "--inflight-probe", "--drain-probe", "--drain-probe-hold" })
            Expect(SelfLaunch.StartInfo(apphost, dll, probe), apphost, "--harness", probe);
        Expect(SelfLaunch.StartInfo(apphost, dll, "--section-flow"), "W", "-a", apphost, "--harness", "--section-flow");
    }

    // The launch-shape and exit-code checks must not depend on the caller's wrapper (a wrapped run sets it for the real children).
    private static void WithWrapper(string? value, Action body)
    {
        const string variable = SelfLaunch.WrapperVariable;
        string? before = Environment.GetEnvironmentVariable(variable);
        try { Environment.SetEnvironmentVariable(variable, value); body(); }
        finally { Environment.SetEnvironmentVariable(variable, before); }
    }

    private static void Expect(ProcessStartInfo info, string file, params string[] arguments)
    {
        if (info.FileName != file || !info.ArgumentList.SequenceEqual(arguments))
            throw new Exception($"{info.FileName} [{string.Join(", ", info.ArgumentList)}] != {file} [{string.Join(", ", arguments)}]");
    }

    // A child that throws must exit with the named startup-failure code, never abort (SIGABRT, 134) with an OS crash report.
    // Covered in this run's own launch shape, under the muxer explicitly (the gate's shape), and for the product's Main.
    private static void UnhandledChildExitsNamed()
    {
        string entry = Assembly.GetEntryAssembly()!.Location;
        ExpectNamedExit(SelfLaunch.StartInfo(FailureProbe), "System.InvalidOperationException");
        ExpectNamedExit(SelfLaunch.StartInfo("dotnet", entry, FailureProbe), "System.InvalidOperationException");
        var product = new ProcessStartInfo("dotnet") { UseShellExecute = false };
        product.ArgumentList.Add(Path.Combine(Path.GetDirectoryName(entry)!, "CfdWorkbench.Desktop.dll"));
        product.Environment["CFDW_REVIEW_MODE"] = "2";
        ExpectNamedExit(product, "System.ArgumentException");
    }

    private static void ExpectNamedExit(ProcessStartInfo info, string exception)
    {
        info.RedirectStandardError = true;
        using var child = Process.Start(info)!;
        var stderr = child.StandardError.ReadToEndAsync();
        if (!child.WaitForExit(TimeSpan.FromSeconds(60)))
        {
            child.Kill(entireProcessTree: true);
            throw new Exception($"{string.Join(' ', info.ArgumentList)} did not exit within 60 s");
        }
        if (child.ExitCode != StartupFailure.ExitCode ||
            !stderr.Result.Split('\n').Any(line => line.TrimEnd('\r') == $"{StartupFailure.Code} {StartupFailure.FailureCode} {exception}"))
            throw new Exception($"{string.Join(' ', info.ArgumentList)}: exit {child.ExitCode}, stderr: {stderr.Result.Split('\n')[0]}");
    }

    // Every relaunch must go through SelfLaunch; the sources are located from this file's build-time path.
    private static void NoRawProcessPathRelaunch([CallerFilePath] string self = "")
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, "..", ".."));
        if (!File.Exists(Path.Combine(root, "CFDWorkbench.slnx"))) throw new Exception($"repository root not found from {self}");
        var offenders = new[] { "src", "tests" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                           !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                           !string.Equals(file, self, StringComparison.Ordinal) &&
                           File.ReadAllText(file).Contains("Environment.ProcessPath", StringComparison.Ordinal))
            .Select(file => Path.GetRelativePath(root, file)).ToList();
        if (offenders.Count > 0) throw new Exception("use SelfLaunch.StartInfo in " + string.Join(", ", offenders));
    }

    // Defect class TEST-TMP-ALIAS (docs/lessons/defect-classes.md): the store refuses a symlinked path and a temp root can be
    // under a link, so a test that takes the raw system temp directory or temp-file name fails outside
    // tools/run-tests.sh's exported TMPDIR. Only the file defining `static class TestTemp` may call them
    // (Core uses LayoutFileTests.cs, a store test file under tools/store_subset.py). This scans Desktop, Core
    // and Cli tests. Analysis.Tests has no TestTemp and uses Path.GetTempPath() directly, so it is outside the scan.
    // Ring: fast (every join), ~15 ms.
    private static void NoRawTempPath([CallerFilePath] string self = "")
    {
        var tests = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, ".."));
        var offenders = new[] { "CfdWorkbench.Desktop.Tests", "CfdWorkbench.Core.Tests", "CfdWorkbench.Cli.Tests" }
            .SelectMany(project => Directory.EnumerateFiles(Path.Combine(tests, project), "*.cs", SearchOption.AllDirectories))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                           !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                           Path.GetFileName(file) is not "SelfLaunch.cs")
            .Where(file =>
            {
                string text = File.ReadAllText(file);
                return !text.Contains("static class TestTemp", StringComparison.Ordinal) &&
                       (text.Contains("GetTempPath", StringComparison.Ordinal) || text.Contains("GetTempFileName", StringComparison.Ordinal));
            })
            .Select(file => Path.GetRelativePath(tests, file)).ToList();
        if (offenders.Count > 0) throw new Exception("use TestTemp.Root / TestTemp.NewDirectory instead of the raw temp path in " + string.Join(", ", offenders));
    }

    // Defect class TEST-FOREIGN-OS-BRANCH (docs/lessons/defect-classes.md): a test that passes a literal `windows: true|false` to a
    // platform branch runs the other OS's code on the host unless an OperatingSystem.Is* line sits in the same method before the call.
    // Ring: fast (every join), ~15 ms.
    private static void NoForeignOsBranchWithoutHostGuard([CallerFilePath] string self = "")
    {
        var tests = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, ".."));
        var literal = new Regex(@"\bwindows:\s*(true|false)\b");
        var declaration = new Regex(@"^\s*(?:(?:private|internal|public)\s+)?static\s");
        var offenders = new List<string>();
        foreach (string file in Directory.EnumerateFiles(tests, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
                file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
                string.Equals(file, self, StringComparison.Ordinal)) continue;
            string[] lines = File.ReadAllLines(file);
            int declared = -1, guarded = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                if (declaration.IsMatch(lines[i])) { declared = i; guarded = -1; }
                if (lines[i].Contains("OperatingSystem.Is", StringComparison.Ordinal)) guarded = i;
                if (literal.IsMatch(lines[i]) && guarded <= declared) offenders.Add($"{Path.GetRelativePath(tests, file)}:{i + 1}");
            }
        }
        if (offenders.Count > 0) throw new Exception("guard the call with OperatingSystem.IsWindows() / !IsWindows() in " + string.Join(", ", offenders));
    }

    // Defect class TEST-FOREIGN-OS-BRANCH, link shape (docs/lessons/defect-classes.md): File.CreateSymbolicLink and
    // Directory.CreateSymbolicLink need a privilege on Windows (IOException "A required privilege is not held"). Every test that
    // needs a link goes through `TestLinks` (one per test project, like `TestTemp`): a junction for a directory, NOT ASSESSED for a
    // file link the host may not make. The file that defines `static class TestLinks` is the one place that may call it.
    // ProjectStoreTests.cs is exempt: its Run() hands off to WindowsProjectStoreTests on Windows before any check registers
    // (ProjectStoreTests.cs:12), so its link checks never run. Ring: fast (every join), ~15 ms.
    private static void NoBareSymbolicLinkOutsideTestLinks([CallerFilePath] string self = "")
    {
        var tests = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, ".."));
        var offenders = Directory.EnumerateFiles(tests, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                           !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                           Path.GetFileName(file) is not ("SelfLaunch.cs" or "ProjectStoreTests.cs"))
            .Where(file =>
            {
                string text = File.ReadAllText(file);
                return !text.Contains("static class TestLinks", StringComparison.Ordinal) &&
                       text.Contains("CreateSymbolicLink(", StringComparison.Ordinal);
            })
            .Select(file => Path.GetRelativePath(tests, file)).ToList();
        if (offenders.Count > 0) throw new Exception("create links through TestLinks.TryFileLink / TestLinks.TryDirectoryLink in " + string.Join(", ", offenders));
    }

    // Track TEST-REPO-LAYOUT (docs/lessons/defect-classes.md): a test that walks AppContext.BaseDirectory
    // looking for CFDWorkbench.slnx breaks when the gate runs the built assembly from an artifacts
    // directory outside the repo (HARNESS-LAUNCH-SHAPE's sibling). The only safe way a test may resolve
    // the checked-out tree is the compile-time CallerFilePath path this file uses, never a runtime walk.
    private static void NoRuntimeRepoRootWalk([CallerFilePath] string self = "")
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, "..", ".."));
        var offenders = Directory.EnumerateFiles(Path.Combine(root, "tests"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                           !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(file =>
            {
                string text = File.ReadAllText(file);
                return text.Contains("CFDWorkbench.slnx", StringComparison.Ordinal) &&
                       !text.Contains("CallerFilePath", StringComparison.Ordinal);
            })
            .Select(file => Path.GetRelativePath(root, file)).ToList();
        if (offenders.Count > 0)
            throw new Exception("runtime repo-root walk toward CFDWorkbench.slnx outside CallerFilePath in " + string.Join(", ", offenders));
    }

    // TEST-REPO-LAYOUT recurrence (docs/lessons/defect-classes.md): NoRuntimeRepoRootWalk only scanned
    // for the CFDWorkbench.slnx walk pattern and missed the cwd-relative-literal variant (FoilSourceTests,
    // GeometryTests, PointGestureTests, PointModelTests, PointCommandTests, ReopenPointEditTests all read
    // fixtures through `"tests/CfdWorkbench.Core.Tests/Fixtures/m12b/" + name`, which resolves against the
    // process's current directory rather than the repo). That breaks only where a gate runs the built test
    // DLL from a directory other than the repo root — verified (read, not inferred) in
    // tools/verify-application-core.py: `store_masks(published / "...Core.Tests.dll", "published", published)`
    // runs the published Core.Tests DLL with cwd=published. tools/verify-application-adapters.py has no such
    // branch for CfdWorkbench.Desktop.Tests/Cli.Tests — every subprocess there launches with cwd=ROOT — so
    // this scan is scoped to CfdWorkbench.Core.Tests, the one project a gate relocates. A test project that
    // gains a relocated-cwd run must gain this scan's coverage in the same change.
    private static void NoCwdRelativeFixturePath([CallerFilePath] string self = "")
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, "..", ".."));
        var scope = Path.Combine(root, "tests", "CfdWorkbench.Core.Tests");
        var literal = new Regex("\"(tests|src)/[^\"]*\"", RegexOptions.None, TimeSpan.FromSeconds(5));
        var offenders = Directory.EnumerateFiles(scope, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                           !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                           literal.IsMatch(File.ReadAllText(file)))
            .Select(file => Path.GetRelativePath(root, file)).ToList();
        if (offenders.Count > 0)
            throw new Exception("cwd-relative tests/ or src/ path literal (breaks when the gate runs the published dll elsewhere) in " +
                                 string.Join(", ", offenders));
    }
}

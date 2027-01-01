using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// T2/T5 Setup Adapter tests:
/// Real read-only Windows ARM64 survey (< 5 s, UTF-16 wsl.exe parsing, zero distro mutation),
/// loopback HttpListener download + SHA-256 verification (good, truncated, hash-mismatch deletes .part),
/// ROUTE-PARENT-MISSING (Ruling 133) negative-path tests.
/// </summary>
internal static class SolverSetupAdapterTests
{
    internal static void Run()
    {
        Check("SolverSetup_WindowsLiveSurvey_ReadOnlyUnderFiveSeconds", LiveWindowsSurveyReadOnly);
        Check("SolverSetup_WslParser_HandlesUtf16LeAndUtf8", WslParserUtf16AndUtf8);
        Check("SolverSetup_Survey_WslStatusInEveryLanguage_ReadsAsOn", StatusInEveryLanguage);
        Check("SolverSetup_Survey_SilentWsl_AskedOnceMoreAndLonger_ThenNotKnown_NeverOff", SilentWslIsNotOff);
        Check("SolverSetup_Download_EachNetworkFault_HasItsOwnCause", NetworkFaultCauses);
        Check("SolverSetup_Classifier_AptTexts_HaveTheirOwnCause", AptTexts);
        Check("SolverSetup_Download_SilentWhileWatched_SaysSo_TryAgainGoesOn_NoClockEndsIt", SilentDownloadWatched);
        Check("SolverSetup_Survey_SilentWslWhileWatched_WaitsUntilItAnswersOrStop", SilentWslWatched);
        Check("SolverSetup_BootId_IsTheNumberWindowsKeeps", BootIdIsWindowsOwn);
        Check("SolverSetup_Survey_WslFails_IsNotConfirmed_OnlyAMissingWslIsOff", FailingWslIsNotOff);
        Check("SolverSetup_Download_AllBytesHere_NotPromoted_IsCheckedAndUsed_WithoutTheServer", FullPartIsUsed);
        Check("SolverSetup_FactStore_FullDisk_SaysWhereAndHowMuch", FullDiskSaysWhere);
        Check("SolverSetup_DownloadAndVerify_LoopbackHttpListener", LoopbackDownloadAndVerify);
        Check("SolverSetup_RouteParentMissing_CreatesOrRefusesBeforeCommand", RouteParentMissingRuling133);
    }

    private static void Require(bool holds, string message) => Equal(true, holds, message);

    private static void LiveWindowsSurveyReadOnly()
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("SKIP SolverSetup_LiveWindowsSurvey windows-only");
            return;
        }

        // Real read-only survey on this Windows 11 ARM64 host.
        var probe = new WindowsHostSurveyProbe();
        var first = probe.SurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
        Equal(SetupOs.Windows, first.Os);
        Equal(true, first.OsBuild >= 19041, "expected Windows build >= 19041, got " + first.OsBuild);
        Equal(true, first.DurationMs < 5000, "survey exceeded 5 s budget: " + first.DurationMs + " ms");
        Equal(true, first.FreeDiskBytes is > 0, "expected positive free disk bytes");

        // Verify read-only invariant: a second survey observes identical WSL distro states (never started/mutated).
        var second = probe.SurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
        Equal(first.WslDistros.Count, second.WslDistros.Count);
        for (int i = 0; i < first.WslDistros.Count; i++)
        {
            Equal(first.WslDistros[i].Name, second.WslDistros[i].Name);
            Equal(first.WslDistros[i].State, second.WslDistros[i].State);
            Equal(first.WslDistros[i].Version, second.WslDistros[i].Version);
        }
    }

    private static void WslParserUtf16AndUtf8()
    {
        const string sample =
            "  NAME                        STATE           VERSION\r\n" +
            "* Ubuntu-24.04                Stopped         2\r\n" +
            "  cfdw-openfoam2512-arm64     Stopped         2\r\n";

        byte[] utf16LeNoBom = Encoding.Unicode.GetBytes(sample);
        byte[] utf16LeBom = [0xFF, 0xFE, .. utf16LeNoBom];
        byte[] utf8 = Encoding.UTF8.GetBytes(sample);

        foreach (byte[] raw in new[] { utf16LeNoBom, utf16LeBom, utf8 })
        {
            string decoded = HostSurveyParsers.DecodeWslOutput(raw);
            var distros = HostSurveyParsers.ParseWslListVerbose(decoded);
            Equal(2, distros.Count);
            Equal("Ubuntu-24.04", distros[0].Name);
            Equal("Stopped", distros[0].State);
            Equal(2, distros[0].Version);
            Equal(true, distros[0].IsDefault);
            Equal("cfdw-openfoam2512-arm64", distros[1].Name);
            Equal("Stopped", distros[1].State);
            Equal(2, distros[1].Version);
            Equal(false, distros[1].IsDefault);
        }

        // Older WSL versions allowed a blank in a name and translated the state; both stay one row each.
        var named = HostSurveyParsers.ParseWslListVerbose(
            "  NAME              STATUS          VERSION\r\n* My own Linux      Wird ausgeführt 2\r\n  Ubuntu            Beendet         1\r\n");
        Equal("My own Linux,Ubuntu", string.Join(",", named.Select(d => d.Name)));
        Equal("2,1", string.Join(",", named.Select(d => d.Version)));
        Equal(true, named[0].IsDefault);

        // WSL on, but Windows' virtual machine part missing (WSL then still ends with 0): the window names what is missing.
        var half = new HostSurveyFact("half", DateTimeOffset.UtcNow, SetupOs.Windows, "Windows 11", 26100, SetupArch.X64, 200_000_000_000L, false, null, null,
            true, 2, [], [], null, false, null, 5, VirtualMachineService: false);
        string line = SolverSetupProjection.Build(RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId), half, [SetupFactEnvelope.ForSurvey(half)], _ => new RegistrationNow(false, null), "s1")
            .SurveyLines.Single(l => l.Label.StartsWith("WSL", StringComparison.Ordinal)).Value;
        Equal(true, line.Contains("virtual machine part", StringComparison.Ordinal), line);
    }

    /// <summary>
    /// WSL translates the line that names its default version. These 20 texts are every different one of its 22 languages, and one with version 1 (microsoft/WSL, localization/strings, entry
    /// MessageStatusDefaultVersion, read 2026-12-31), sent through the real probe as wsl.exe sends them, in UTF-16: with each, a WSL that
    /// answers is on, and setup's first step is the download and not the administrator prompt.
    /// </summary>
    private static void StatusInEveryLanguage()
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("SKIP SolverSetup_StatusInEveryLanguage windows-only");
            return;
        }

        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        string[] lines =
        [
            "Standardversion: 2", "既定のバージョン: 2", "Default Version: 2", "Default Version: 1", "Výchozí verze: 2",
            "Versión predeterminada: 2", "Oletusversio: 2", "Version par défaut : 2", "Alapértelmezett verzió: 2",
            "Versione predefinita: 2", "기본 버전: 2", "Standardversjon: 2", "Standaardversie: 2", "Wersja domyślna: 2", "Versão Padrão: 2",
            "Versão predefinida: 2", "Версия по умолчанию: 2", "Varsayılan Sürüm: 2", "默认版本: 2", "預設版本: 2"
        ];
        foreach (string line in lines)
        {
            HostSurveyFact Look(int exitCode) => new WindowsHostSurveyProbe(
                (args, _, _) => Task.FromResult<(int, byte[])?>(args[0] == "--status"
                    ? (exitCode, Encoding.Unicode.GetBytes(line + "\r\n"))
                    : (0, Encoding.Unicode.GetBytes("  NAME    STATE    VERSION\r\n"))),
                () => true, wslInstalled: () => false).SurveyAsync(CancellationToken.None).GetAwaiter().GetResult() with { RebootPending = false };
            var on = Look(0);
            Equal("wsl.base.download", StepSelector.RailsNext(route, on, [SetupFactEnvelope.ForSurvey(on)], _ => new RegistrationNow(false, null)), line);
            var failed = Look(1);
            Equal("wsl.enable", StepSelector.RailsNext(route, failed, [SetupFactEnvelope.ForSurvey(failed)], _ => new RegistrationNow(false, null)), "WSL failed, whatever it printed: " + line);
        }
    }

    /// <summary>
    /// SETUP r1, slice 3: a WSL that does not answer is not a WSL that is off. It is asked once more with a longer limit; still silent, its
    /// state is not known. A wsl.exe that cannot be started is off.
    /// </summary>
    private static void SilentWslIsNotOff()
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("SKIP SolverSetup_SilentWsl windows-only");
            return;
        }

        HostSurveyFact Look(Func<string, int, (int, byte[])?> answer, List<TimeSpan> limits)
        {
            var asked = new Dictionary<string, int>();
            return new WindowsHostSurveyProbe((args, limit, _) =>
            {
                limits.Add(limit);
                asked[args[0]] = asked.GetValueOrDefault(args[0]) + 1;
                return Task.FromResult(answer(args[0], asked[args[0]]));
            }, () => true, wslInstalled: () => false).SurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        byte[] list = Encoding.UTF8.GetBytes("  NAME    STATE    VERSION\r\n* cfdw-openfoam2512    Stopped    2\r\n");

        var limits = new List<TimeSpan>();
        var slow = Look((what, time) => time == 1 ? null : (0, what == "--list" ? list : []), limits);
        Equal(true, slow.WslAvailable, "the second, longer look is answered");
        Equal(1, slow.WslDistros.Count);
        Require(limits.Count == 4 && limits[1] > limits[0] && limits[3] > limits[2], "each second look waits longer: " + string.Join(",", limits));

        var silent = Look((_, _) => null, []);
        Equal((bool?)null, silent.WslAvailable, "no answer is not known");
        var noList = Look((what, _) => what == "--list" ? null : (0, []), []);
        Equal((bool?)null, noList.WslAvailable, "with no list nobody knows which Linux is there");
        foreach (var (registered, known) in new (bool?, bool?)[] { (false, true), (true, null), (null, null) })
        {
            var failedList = new WindowsHostSurveyProbe((args, _, _) => Task.FromResult<(int, byte[])?>(args[0] == "--list" ? (-1, list) : (0, [])), () => true,
                () => registered).SurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
            Equal(known, failedList.WslAvailable, $"a list that failed, with Linux registered {registered?.ToString() ?? "not known"}");
            Equal(0, failedList.WslDistros.Count, "the text of a failed call is not a list");
        }
        var none = Look((_, _) => (-1, []), []);
        Equal(false, none.WslAvailable, "a wsl.exe that does not start is off");
    }

    private sealed class Answer(Func<HttpResponseMessage> make) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(make());
    }

    /// <summary>A body that gives one byte and then fails, or stays silent.</summary>
    private sealed class BrokenBody(Exception? fault) : Stream
    {
        private bool given;
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (!given) { given = true; buffer.Span[0] = 1; return 1; }
            if (fault is not null) throw fault;
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static readonly SetupPace Fast = new(TimeSpan.FromMilliseconds(30), TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(300));

    /// <summary>A body that gives <paramref name="first"/>, then waits for <paramref name="rest"/> and gives that.</summary>
    private sealed class PausingBody(byte[] first, Task<byte[]> rest) : Stream
    {
        private Queue<byte[]>? parts;
        private bool waited;
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            parts ??= new Queue<byte[]>([first]);
            if (parts.Count == 0 && !waited)
            {
                parts.Enqueue(await rest.WaitAsync(cancellationToken));
                waited = true;
            }
            if (!parts.TryDequeue(out var part)) return 0;
            part.CopyTo(buffer);
            return part.Length;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class Server(Func<int, long?, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<long?> From { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            From.Add(request.Headers.Range?.Ranges.Single().From);
            return Task.FromResult(answer(From.Count, From[^1]));
        }
    }

    /// <summary>
    /// The product owner, 2026-12-31: no limit ends what a person looks at. A silent download says for how long and how much is here; it
    /// goes on by itself when data comes; Try again connects anew and goes on from what is here; Stop keeps it for the next time.
    /// </summary>
    private static void SilentDownloadWatched()
    {
        byte[] file = Enumerable.Range(0, 3000).Select(i => (byte)(i * 7)).ToArray();
        string sha = Convert.ToHexStringLower(SHA256.HashData(file));
        byte[] first = file[..1000], rest = file[1000..];
        var never = new TaskCompletionSource<byte[]>().Task;
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-silent-" + Guid.NewGuid().ToString("N"));
        string target = Path.Combine(dir, "image.wsl"), part = target + ".part";
        static HttpResponseMessage Send(System.Net.HttpStatusCode code, Stream body, long? from = null)
        {
            var response = new HttpResponseMessage(code) { Content = new StreamContent(body) };
            if (from is { } at) response.Content.Headers.ContentRange = new System.Net.Http.Headers.ContentRangeHeaderValue(at, 2999, 3000);
            return response;
        }
        Task<AdapterStepResult> Start(Server server, Action<DownloadProgress> seen, CancellationToken ct = default) =>
            WindowsSetupAdapters.DownloadAndVerifyAsync(new Uri("https://example.invalid/image.wsl"), target, sha, file.Length, new InlineProgress<DownloadProgress>(seen), ct,
                new HttpClient(server), Fast);
        AdapterStepResult End(Task<AdapterStepResult> run) => run.WaitAsync(TimeSpan.FromSeconds(20)).GetAwaiter().GetResult();
        try
        {
            // Data comes back by itself, long after the limit that holds where nobody watches.
            var later = new TaskCompletionSource<byte[]>();
            var one = new Server((_, _) => Send(System.Net.HttpStatusCode.OK, new PausingBody(first, later.Task)));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            SetupWait? said = null;
            var run = Start(one, p =>
            {
                if (p.Wait is null) return;
                said = p.Wait;
                Equal(1000L, p.BytesRead, "the size so far");
                if (clock.Elapsed > 2 * Fast.UnseenSilence) later.TrySetResult(rest);
            });
            Equal(true, End(run).Succeeded);
            Equal(1, one.From.Count, "one connection");
            Require(said is { TryAgain: not null } && said.Text.StartsWith("No data for ", StringComparison.Ordinal), said?.Text ?? "nothing said");

            // Try again: a new connection that goes on from the byte that is missing.
            File.Delete(target);
            var two = new Server((n, _) => n == 1 ? Send(System.Net.HttpStatusCode.OK, new PausingBody(first, never)) : Send(System.Net.HttpStatusCode.PartialContent, new MemoryStream(rest), 1000));
            Equal(true, End(Start(two, p => p.Wait?.TryAgain?.Invoke())).Succeeded);
            Equal(",1000", string.Join(",", two.From));

            // Stop keeps what is here; the next start goes on from it. A server that cannot go on sends it whole, and that works too.
            foreach (bool goesOn in new[] { true, false })
            {
                File.Delete(target);
                using var stop = new CancellationTokenSource();
                var stopped = Start(new Server((_, _) => Send(System.Net.HttpStatusCode.OK, new PausingBody(first, never))), p => { if (p.Wait is not null) stop.Cancel(); }, stop.Token);
                try { End(stopped); throw new InvalidOperationException("Stop did not end the download"); }
                catch (OperationCanceledException) { }
                Equal(1000L, new FileInfo(part).Length, "what came is kept");
                var next = new Server((_, _) => goesOn ? Send(System.Net.HttpStatusCode.PartialContent, new MemoryStream(rest), 1000) : Send(System.Net.HttpStatusCode.OK, new MemoryStream(file)));
                Equal(true, End(Start(next, _ => { })).Succeeded, $"goes on: {goesOn}");
                Equal("1000", string.Join(",", next.From));
                Equal(false, File.Exists(part));
            }

            // The whole file is checked, the kept part included: a part of another file is never accepted, and does not stay.
            File.Delete(target);
            File.WriteAllBytes(part, new byte[1000]);
            var wrong = End(Start(new Server((_, _) => Send(System.Net.HttpStatusCode.PartialContent, new MemoryStream(rest), 1000)), _ => { }));
            Equal("download.hash-mismatch", wrong.CauseCode);
            Equal(false, File.Exists(part) || File.Exists(target));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
    }

    /// <summary>Where a person looks on, the second look at a silent WSL has no limit: it says that it waits, and Stop ends it.</summary>
    private static void SilentWslWatched()
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("SKIP SolverSetup_SilentWslWatched windows-only");
            return;
        }

        var answer = new TaskCompletionSource<(int, byte[])?>();
        var limits = new List<TimeSpan>();
        var waits = new List<string>();
        WindowsHostSurveyProbe Probe() => new((args, limit, ct) =>
        {
            limits.Add(limit);
            return limit == Timeout.InfiniteTimeSpan ? answer.Task.WaitAsync(ct) : Task.FromResult<(int, byte[])?>(args[0] == "--status" ? null : (0, []));
        }, () => true, () => false, Fast);
        var survey = Probe().SurveyAsync(CancellationToken.None, new InlineProgress<SetupWait?>(w =>
        {
            if (w is not null) waits.Add(w.Text);
            if (waits.Count == 3) answer.TrySetResult((0, []));
        })).WaitAsync(TimeSpan.FromSeconds(20)).GetAwaiter().GetResult();
        Equal(true, survey.WslAvailable);
        Equal(Timeout.InfiniteTimeSpan, limits[1], "no clock ends it");
        Require(waits.All(w => w.Contains(SetupRunCopy.ForWsl, StringComparison.Ordinal)), string.Join("; ", waits));

        answer = new TaskCompletionSource<(int, byte[])?>();
        using var stop = new CancellationTokenSource();
        var held = Probe().SurveyAsync(stop.Token, new InlineProgress<SetupWait?>(_ => stop.Cancel()));
        try { held.WaitAsync(TimeSpan.FromSeconds(20)).GetAwaiter().GetResult(); throw new InvalidOperationException("Stop did not end the look"); }
        catch (OperationCanceledException) { }
    }

    private static void FailingWslIsNotOff()
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("SKIP SolverSetup_FailingWsl windows-only");
            return;
        }

        byte[] list = Encoding.UTF8.GetBytes("  NAME    STATE    VERSION\r\n* cfdw-openfoam2512    Stopped    2\r\n");
        foreach (var (installed, known) in new (bool?, bool?)[] { (true, null), (null, null), (false, false) })
        {
            var survey = new WindowsHostSurveyProbe((args, _, _) => Task.FromResult<(int, byte[])?>(args[0] == "--status" ? (1, []) : (0, list)),
                () => true, () => true, Fast, () => installed).SurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
            Equal(known, survey.WslAvailable, $"status failed, WSL installed: {installed?.ToString() ?? "not known"}");
        }
    }

    private static void FullDiskSaysWhere()
    {
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-notes-" + Guid.NewGuid().ToString("N"));
        var survey = new HostSurveyFact("s", DateTimeOffset.UtcNow, SetupOs.Windows, "Windows 11", 26100, SetupArch.X64, 0, false, null, null, true, 2, [], [], null, false, null, 5);
        string drive = Path.GetPathRoot(dir)!.TrimEnd('\\');
        foreach (var (code, says) in new[]
                 {
                     (0x80070070, $"Setup cannot write its notes: drive {drive} is full. Setup needs 5 GB free there. Free some space, then try again."),
                     (0x80070005, $"Setup cannot write its notes in its folder on drive {drive}. Check that the folder may be written to, then try again.")
                 })
        {
            var store = new SetupFactStore(dir) { Write = (_, _) => throw new IOException("fault", unchecked((int)code)) };
            try { store.Append(SetupFactEnvelope.ForSurvey(survey)); throw new InvalidOperationException("the fault was not told"); }
            catch (SetupNotesException e) { Equal(says, e.Message); }
        }
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }

    private static void FullPartIsUsed()
    {
        byte[] file = Enumerable.Range(0, 3000).Select(i => (byte)(i * 7)).ToArray();
        string sha = Convert.ToHexStringLower(SHA256.HashData(file));
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-full-" + Guid.NewGuid().ToString("N"));
        string target = Path.Combine(dir, "image.wsl"), part = target + ".part";
        try
        {
            Directory.CreateDirectory(dir);
            // A real server answers 416 when it is asked to go on from the end.
            Server Real() => new((_, from) => from is null
                ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(file) }
                : new HttpResponseMessage(System.Net.HttpStatusCode.RequestedRangeNotSatisfiable));
            AdapterStepResult Get(Server server) => WindowsSetupAdapters.DownloadAndVerifyAsync(new Uri("https://example.invalid/image.wsl"), target, sha, file.Length, null,
                CancellationToken.None, new HttpClient(server), Fast).WaitAsync(TimeSpan.FromSeconds(20)).GetAwaiter().GetResult();
            File.WriteAllBytes(part, file);
            var none = Real();
            Equal(true, Get(none).Succeeded);
            Equal(0, none.From.Count, "every byte was here, so nothing is asked for");
            Equal(true, File.Exists(target) && !File.Exists(part));

            // As long as the file, but another one: loaded anew, once.
            File.Delete(target);
            File.WriteAllBytes(part, new byte[file.Length]);
            var anew = Real();
            Equal(true, Get(anew).Succeeded);
            Equal(1, anew.From.Count, "one whole download");
            Equal((long?)null, anew.From[0]);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
    }

    /// <summary>The boot number read from Windows' shared page is the one its registry keeps, so the fixed address is the right one here.</summary>
    private static void BootIdIsWindowsOwn()
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("SKIP SolverSetup_BootId windows-only");
            return;
        }

        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters", writable: false);
        if (key?.GetValue("BootId") is not int registry)
        {
            Console.WriteLine("SKIP SolverSetup_BootId no registry copy on this computer");
            return;
        }
        Equal((long?)unchecked((uint)registry), WindowsHostSurveyProbe.ReadBootId());
    }

    private static void NetworkFaultCauses()
    {
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-net-" + Guid.NewGuid().ToString("N"));
        var url = new Uri("https://example.invalid/image.wsl");
        AdapterStepResult Get(HttpMessageHandler handler)
        {
            using var client = new HttpClient(handler);
            return WindowsSetupAdapters.DownloadAndVerifyAsync(url, Path.Combine(dir, "image.wsl"), new string('0', 64), 100, null, CancellationToken.None,
                client, Fast).WaitAsync(TimeSpan.FromSeconds(20)).GetAwaiter().GetResult();
        }
        try
        {
            foreach (var (status, cause) in new[] { (407, "net.proxy-auth"), (404, "net.file-gone"), (410, "net.file-gone"), (500, "net.server"), (503, "net.server"), (429, "net.server") })
            {
                Equal(cause, Get(new Answer(() => new HttpResponseMessage((System.Net.HttpStatusCode)status))).CauseCode, "HTTP " + status);
                using var client = new HttpClient(new Answer(() => new HttpResponseMessage((System.Net.HttpStatusCode)status)));
                Equal(cause, WindowsSetupAdapters.FetchHttpsAsync(url, 100, CancellationToken.None, client).GetAwaiter().GetResult().Result.CauseCode, "key, HTTP " + status);
            }
            Answer Body(Exception? fault) => new(() => new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StreamContent(new BrokenBody(fault)) });
            Equal("net.interrupted", Get(Body(new IOException("The response ended prematurely."))).CauseCode);
            Equal("disk.low", Get(Body(new IOException("There is not enough space on the disk.", unchecked((int)0x80070070)))).CauseCode);
            Equal("net.interrupted", Get(Body(null)).CauseCode, "a silent download that nobody watches ends by itself");
            Equal(true, File.Exists(Path.Combine(dir, "image.wsl.part")), "what came so far is kept, so the next try goes on from it");

            // A real proxy that wants a sign-in answers the tunnel request, before any HTTPS.
            var proxy = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            proxy.Start();
            var serve = Task.Run(async () =>
            {
                using var caller = await proxy.AcceptTcpClientAsync();
                var stream = caller.GetStream();
                byte[] request = new byte[4096];
                int got = await stream.ReadAsync(request);
                Require(Encoding.ASCII.GetString(request, 0, got).StartsWith("CONNECT ", StringComparison.Ordinal), "the tunnel request");
                await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 407 Proxy Authentication Required\r\nProxy-Authenticate: Basic realm=\"x\"\r\nContent-Length: 0\r\n\r\n"));
            });
            var viaProxy = new SocketsHttpHandler { UseProxy = true, Proxy = new System.Net.WebProxy("127.0.0.1", ((System.Net.IPEndPoint)proxy.LocalEndpoint).Port) };
            using (var client = new HttpClient(viaProxy))
            {
                var result = WindowsSetupAdapters.DownloadAndVerifyAsync(url, Path.Combine(dir, "image.wsl"), new string('0', 64), 100, null, CancellationToken.None, client)
                    .WaitAsync(TimeSpan.FromSeconds(20)).GetAwaiter().GetResult();
                Equal("net.proxy-auth", result.CauseCode, result.Message);
            }
            serve.GetAwaiter().GetResult();
            proxy.Stop();
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
    }

    /// <summary>The texts are apt 2.7.14's and dpkg's own (the versions of Ubuntu 24.04; apt's source read 2026-12-31).</summary>
    private static void AptTexts()
    {
        foreach (var (text, cause) in new[]
                 {
                     ("E: dpkg was interrupted, you must manually run 'dpkg --configure -a' to correct the problem.", "apt.broken"),
                     ("E: Sub-process /usr/bin/dpkg returned an error code (1)", "apt.broken"),
                     ("E: Could not get lock /var/lib/dpkg/lock-frontend. It is held by process 312 (unattended-upgr)", "apt.locked"),
                     ("E: Unable to acquire the dpkg frontend lock (/var/lib/dpkg/lock-frontend), is another process using it?", "apt.locked"),
                     ("Temporary failure resolving 'ports.ubuntu.com'", "apt.unreachable"),
                     ("Could not connect to dl.openfoam.com:443 (192.0.2.1), connection timed out", "apt.unreachable"),
                     ("W: Some index files failed to download. They have been ignored, or old ones used instead.", "apt.unreachable"),
                     ("Could not resolve 'dl.openfoam.com'", "apt.unreachable"),
                     ("E: Version '2512.0-2' for 'openfoam2512' was not found", "apt.version-gone"),
                     ("dpkg: error processing archive: No space left on device\nE: Sub-process /usr/bin/dpkg returned an error code (1)", "disk.low"),
                     ("something else", "unknown")
                 })
            Equal(cause, WindowsSetupAdapters.ClassifyWindowsFailure("of.install", 100, text), text);
        Equal("disk.low", WindowsSetupAdapters.ClassifyWindowsFailure("wsl.base.import", -1, "Error code: Wsl/Service/RegisterDistro/0x80070070"));
    }

    private static void LoopbackDownloadAndVerify()
    {
        byte[] payload = Encoding.UTF8.GetBytes("CFD-Workbench-Pinned-Solver-Artifact-Payload-0123456789");
        string goodSha = Convert.ToHexStringLower(SHA256.HashData(payload));

        int port = FindFreePort();
        string prefix = $"http://127.0.0.1:{port}/";
        using var listener = new HttpListener();
        listener.Prefixes.Add(prefix);
        listener.Start();

        using var cts = new CancellationTokenSource();
        var serverTask = Task.Run(async () =>
        {
            while (!cts.Token.IsCancellationRequested)
            {
                HttpListenerContext ctx;
                try { ctx = await listener.GetContextAsync(); }
                catch { break; }
                string path = ctx.Request.Url?.AbsolutePath ?? "/";
                if (path == "/good")
                {
                    ctx.Response.ContentLength64 = payload.Length;
                    await ctx.Response.OutputStream.WriteAsync(payload);
                    ctx.Response.OutputStream.Close();
                }
                else if (path == "/truncated")
                {
                    // Advertise full length but send only half and abort.
                    ctx.Response.ContentLength64 = payload.Length;
                    await ctx.Response.OutputStream.WriteAsync(payload.AsMemory(0, payload.Length / 2));
                    ctx.Response.Abort();
                }
                else if (path == "/wrong")
                {
                    // Exact same length as payload so ONLY SHA-256 hashMismatch catches it (not sizeMismatch).
                    byte[] wrong = (byte[])payload.Clone();
                    wrong[0] ^= 0xFF;
                    ctx.Response.ContentLength64 = wrong.Length;
                    await ctx.Response.OutputStream.WriteAsync(wrong);
                    ctx.Response.OutputStream.Close();
                }
                else
                {
                    ctx.Response.StatusCode = 404;
                    ctx.Response.Close();
                }
            }
        });

        string dir = Path.Combine(Path.GetTempPath(), "cfdw-dl-" + Guid.NewGuid().ToString("N"));
        try
        {
            // 1. Good download matches SHA-256 and atomically renames .part -> target.
            string goodDest = Path.Combine(dir, "sub", "artifact.bin");
            var goodRes = WindowsSetupAdapters.DownloadAndVerifyAsync(
                new Uri(prefix + "good"), goodDest, goodSha, payload.Length, null, CancellationToken.None)
                .GetAwaiter().GetResult();
            Equal(true, goodRes.Succeeded);
            Equal(true, File.Exists(goodDest));
            Equal(false, File.Exists(goodDest + ".part"));
            Equal(payload.Length, goodRes.BytesDownloaded);

            // 2. Wrong hash deletes .part and returns download.hash-mismatch!
            string wrongDest = Path.Combine(dir, "wrong.bin");
            var wrongRes = WindowsSetupAdapters.DownloadAndVerifyAsync(
                new Uri(prefix + "wrong"), wrongDest, goodSha, payload.Length, null, CancellationToken.None)
                .GetAwaiter().GetResult();
            Equal(false, wrongRes.Succeeded);
            Equal("download.hash-mismatch", wrongRes.CauseCode);
            Equal(false, File.Exists(wrongDest));
            Equal(false, File.Exists(wrongDest + ".part"));

            // 3. Truncated download deletes .part and fails cleanly (never leaves partial target).
            string truncDest = Path.Combine(dir, "trunc.bin");
            var truncRes = WindowsSetupAdapters.DownloadAndVerifyAsync(
                new Uri(prefix + "truncated"), truncDest, goodSha, payload.Length, null, CancellationToken.None)
                .GetAwaiter().GetResult();
            Equal(false, truncRes.Succeeded);
            Equal("net.interrupted", truncRes.CauseCode, "a download that was cut off is no wrong file");
            Equal(true, File.Exists(truncDest + ".part"), "what came so far is kept for the next try");
            Equal(false, File.Exists(truncDest));
        }
        finally
        {
            cts.Cancel();
            listener.Stop();
            try { serverTask.Wait(1000); } catch { }
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void RouteParentMissingRuling133()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-r133-" + Guid.NewGuid().ToString("N"));
        try
        {
            // 1. Parent absent -> adapter creates parent, verifies writable, THEN calls wsl.exe --import.
            string missingParentDest = Path.Combine(root, "new-parent", "wsl", RouteCatalogue.WslDistroName);
            string imageFile = Path.Combine(root, "ubuntu.wsl");
            Directory.CreateDirectory(root);
            File.WriteAllText(imageFile, "stub-image");

            var fakeRunner = new SolverLauncherSecurityTests.FakeProcessRunner(0, "Import complete", "");
            var ok = WindowsSetupAdapters.RunWslImportStepAsync(
                RouteCatalogue.WslDistroName, missingParentDest, imageFile, fakeRunner, CancellationToken.None)
                .GetAwaiter().GetResult();
            Equal(true, ok.Succeeded);
            Equal(true, Directory.Exists(Path.GetDirectoryName(missingParentDest)!));
            Equal(1, fakeRunner.CallCount);
            Equal("wsl.exe", fakeRunner.LastRequest!.Executable);
            Equal(true, fakeRunner.LastRequest!.Environment.TryGetValue("SystemRoot", out string? sysRoot) &&
                !string.IsNullOrWhiteSpace(sysRoot));

            // 2. Parent cannot be created (a regular file blocks the parent directory path) -> refuses cleanly
            // with route.parent-missing and NEVER invokes wsl.exe (CallCount == 0)!
            string blockingFile = Path.Combine(root, "not-a-directory");
            File.WriteAllText(blockingFile, "blocker");
            string impossibleDest = Path.Combine(blockingFile, "wsl", RouteCatalogue.WslDistroName);

            var neverCalledRunner = new SolverLauncherSecurityTests.FakeProcessRunner(0, "", "");
            var refused = WindowsSetupAdapters.RunWslImportStepAsync(
                RouteCatalogue.WslDistroName, impossibleDest, imageFile, neverCalledRunner, CancellationToken.None)
                .GetAwaiter().GetResult();
            Equal(false, refused.Succeeded);
            Equal("route.parent-missing", refused.CauseCode);
            Equal(0, neverCalledRunner.CallCount);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static int FindFreePort()
    {
        using var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        int port = ((IPEndPoint)tcp.LocalEndpoint).Port;
        tcp.Stop();
        return port;
    }
}

#:project ../../../src/CfdWorkbench.Cli/CfdWorkbench.Cli.csproj
#:property PublishAot=false
// One live run of the Stop timing measurement (docs/proof/stop-run-timing/README.md), started by stop_timing.py under SOLVER-BUSY.
// It runs the example foil through the product's own pipeline and LocalCfdRunSubstrate, and times every process the substrate starts.
// Usage: stop-timing <wing|section> <iterations> <empty runs root> <none|early|launch|between|write>
// early: 1 s into the solve step (the wing's step starts with decomposePar); launch: 1 s after the solver itself was started.
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Cli;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.SolverSetup;

if (args is not [("wing" or "section") and var kind, var limit, var root, ("none" or "early" or "launch" or "between" or "write") and var stop]) return 2;
if (Directory.Exists(root)) { Console.Error.WriteLine("The runs root exists; every run takes a fresh one."); return 2; }

var survey = await new WindowsHostSurveyProbe().SurveyAsync(CancellationToken.None);
string distro = RouteCatalogue.QualifiedWslDistro(survey.WslDistros) ?? throw new InvalidOperationException("no qualified distro");
using var session = new AuthoringSession();
session.Open(Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), true);
var water = WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg);
var op = OperatingPoints.Custom(7, 3, hRef: 0.5);
var model = (kind == "wing" ? CfdCaseModels.WingRun(session, op, water) : CfdCaseModels.Section(session, 0, op, water)) with
{
    MaxIterations = int.Parse(limit, CultureInfo.InvariantCulture)
};
string key = model.ComputeCaseKey();

var runner = new TimedRunner();
var substrate = new LocalCfdRunSubstrate(root, runner, activationPathOrDistro: distro);
using var cancel = new CancellationTokenSource();
int iteration = 0;
string caseDirectory = "";
var pipeline = new CfdCasePipelineService(session, substrate, progress: new Now(p =>
{
    if (p.CaseDirectory is { } dir) caseDirectory = dir;
    if (p.Iteration is { } n) iteration = n;
}));
var running = pipeline.ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512, ct: cancel.Token);

double? requested = null;
int filesAtRequest = 0;
object? holders = null;
string solver = kind == "wing" ? "mpirun" : "simpleFoam";
int firstWrite = Math.Max(50, model.MaxIterations / 4);
while (!running.IsCompleted)
{
    await Task.WhenAny(running, Task.Delay(10));
    var solving = runner.Calls.LastOrDefault(c => c.Command.Contains(" " + solver + " ", StringComparison.Ordinal) && !c.Command.Contains("-postProcess", StringComparison.Ordinal));
    if (stop == "early") solving = runner.Calls.FirstOrDefault(c => c.Command.Contains(" decomposePar ", StringComparison.Ordinal)) ?? solving;
    if (solving is null) continue;
    if (stop == "none" && holders is null && iteration >= 25)
        holders = new
        {
            iteration,
            ps = Distro("/usr/bin/ps", "-ww", "-eo", "pid,args").Where(l => l.Contains(key, StringComparison.Ordinal)).ToArray(),
            matchedByTermPattern = Distro("/usr/bin/pgrep", "-f", "--", key)
        };
    if (requested is not null) continue;
    string written = Path.Combine(caseDirectory, kind == "wing" ? "processor0" : "", firstWrite.ToString(CultureInfo.InvariantCulture));
    bool now = stop switch
    {
        "early" or "launch" => runner.Now - solving.StartMs >= 1000,
        "between" => iteration >= firstWrite + 10,
        "write" => Directory.Exists(written),
        _ => false
    };
    if (!now) continue;
    filesAtRequest = Directory.Exists(written) ? Directory.GetFiles(written, "*", SearchOption.AllDirectories).Length : 0;
    requested = runner.Now;
    cancel.Cancel();
}
var outcome = await running;
double ended = runner.Now;

Console.WriteLine(JsonSerializer.Serialize(new
{
    kind, stop, distro, key, maxIterations = model.MaxIterations, writeInterval = firstWrite,
    state = outcome.Run.CurrentState.ToString(), reason = outcome.Run.Events[^1].Reason, code = outcome.Run.Events[^1].Code,
    cells = outcome.Run.Resources.Cells, ranks = outcome.Run.Resources.Ranks, caseDirectory, lastIterationSeen = iteration,
    requestedMs = requested, filesInFirstWriteAtRequest = filesAtRequest, endedMs = ended,
    cancel = outcome.CancelResult is { } c
        ? new { c.SubstrateKillSent, c.TreeKillEscalated, c.WaitDurationMs, c.OrphanScan.Clean, c.OrphanScan.ScanFailed, Survivors = c.OrphanScan.SurvivingPids.Count }
        : null,
    recordedCancelMs = session.ReadLocalEvents().LastOrDefault(e => e.Operation == "cfd.cancel")?.DurationMilliseconds,
    meshBanner = outcome.MeshStep?.StandardOutput.Split('\n').Select(l => l.TrimEnd('\r')).Where(l =>
        l.StartsWith("Build ", StringComparison.Ordinal) || l.StartsWith("allowSystemOperations", StringComparison.Ordinal)).Distinct().ToArray(),
    holders, calls = runner.Calls
}));
return 0;

string[] Distro(params string[] argv)
{
    var start = new ProcessStartInfo("wsl.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
    foreach (string a in (string[])["-d", distro, "-u", "root", "-e", .. argv]) start.ArgumentList.Add(a);
    using var p = Process.Start(start)!;
    string text = p.StandardOutput.ReadToEnd();
    p.WaitForExit();
    return text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>One process the substrate started: its command, and when it was asked for and had ended (ms on one clock).</summary>
sealed class Call(string command, double startMs)
{
    public string Command { get; } = command;
    public double StartMs { get; } = startMs;
    public double? EndMs { get; set; }
    public int? ExitCode { get; set; }
}

sealed class TimedRunner : IProcessRunner
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly SystemProcessRunner inner = new();
    private readonly List<Call> calls = [];

    public double Now => clock.Elapsed.TotalMilliseconds;
    public IReadOnlyList<Call> Calls { get { lock (calls) return [.. calls]; } }

    public async Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken)
    {
        var call = new Call(request.Executable + " " + string.Join(' ', request.Arguments), Now);
        lock (calls) calls.Add(call);
        var result = await inner.RunAsync(request, cancellationToken);
        call.EndMs = Now;
        call.ExitCode = result.ExitCode;
        return result;
    }
}

sealed class Now(Action<CfdRunProgress> report) : IProgress<CfdRunProgress>
{
    public void Report(CfdRunProgress value) => report(value);
}

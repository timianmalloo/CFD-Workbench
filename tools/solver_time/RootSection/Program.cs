using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Cli;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

// Isolated qualification only. No user case, saved project, production solver override or imported commands.
if (args is not [("foam-cpu" or "foam-petsc-cpu" or "foam-gpu"), ("trace" or "full" or "prepare"), _]
    || !Guid.TryParseExact(args[2], "N", out var token))
    return 2;

string Distro = CfdWorkbench.Core.SolverSetup.RouteCatalogue.QualifiedWslDistro(
    (await new CfdWorkbench.Analysis.SolverSetup.WindowsHostSurveyProbe().SurveyAsync(CancellationToken.None)).WslDistros)
    ?? throw new InvalidDataException("no qualified WSL 2 distro");
Console.Error.WriteLine("distro " + Distro);
const string ExpectedKey = "e6fe402c75538b22554da129d50ace3917d3676f53d66b3608d064790a927c70";
const string ExpectedMesh = "aa85c0ded24393c56dc98a9802544e212de05e911fb870222858f2153fa8d0df";
const string ExpectedModel = "fae7bcf77924e44f8b803c02e505d338ebd2e699f06baf289c8f99389ac324f8";
string root = Path.GetFullPath(Path.Combine(".tmp-cfd", "section-" + token.ToString("N")));
Check(!Directory.Exists(root), "reused directory");
using var timer = new CancellationTokenSource(TimeSpan.FromHours(2));
Console.CancelKeyPress += (_, e) => { e.Cancel = true; timer.Cancel(); };
using var session = new AuthoringSession();
session.Open(Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), true);
var water = WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg);
var model = CfdCaseModels.Section(session, 0, OperatingPoints.Custom(7, 3, hRef: 0.5), water);
string key = model.ComputeCaseKey();
Check(key == ExpectedKey && model.ComputeCaseModelHash() == ExpectedModel &&
      model.ComputeMeshHash() == ExpectedMesh && model.MaxIterations == 6000, "section identity");
var (section, dat) = CfdCasePipelineService.BuildSection(session, 0);
Check(section.DatBlake3 == model.Section?.DatBlake3, "section revision");
var files = OpenFoamCaseEmitter.EmitCaseFiles(model);
OpenFoamCaseEmitter.ValidateNoUnsafeTokens(files);
var geometry = new Dictionary<string, byte[]>
{
    [CfdCasePipelineService.WingStlPath] = SectionCase.BuildRibbonStl(section),
    [SectionCase.DatPath] = dat
};
var substrate = new LocalCfdRunSubstrate(root, activationPathOrDistro: Distro);
var stage = await substrate.StageCaseAsync(model, files, geometry, timer.Token);
Check(stage.Succeeded, "staging");
string path = stage.CaseDirectory;
foreach (var (name, data) in geometry)
    Check(Identity.Blake3(await File.ReadAllBytesAsync(Path.Combine(path, name))) == Identity.Blake3(data), "geometry");

var mesh = await substrate.ExecuteStepAsync(new SubstrateStepRequest(key, path, stage.HomeDirectory,
    CfdBackendKind.OpenFoamEsi, SubstrateStepKind.Mesh, RootChordMeters: section.ChordMeters), timer.Token);
Check(mesh.ExitCode == 0 && !mesh.TimedOut && !mesh.Cancelled && mesh.CheckMesh?.Cells == 75078, "mesh");
var observed = mesh.ObservedMeshMetrics ?? throw new InvalidDataException("missing observed metrics");
var options = new MeshGateOptions(model.WallTreatment);
var pre = MeshGateEvaluator.EvaluateMeshGate(observed, options with { FieldIsStationary = false });
// Before there is a stationary field the product marks a passing R1-R5 screen as screen-only.
Check(pre.Passed && pre.IsScreenOnly, "pre-solve gate");
if (args[1] == "prepare")
{
    Console.WriteLine(JsonSerializer.Serialize(new { key, mesh.CheckMesh!.Cells, pre.Passed, pre.IsScreenOnly }));
    return 0;
}

// A new fixed experiment, separate from the production launcher. Only a random token and two enums cross.
var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "wsl.exe"))
{
    UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true
};
foreach (string word in new[] { "-d", Distro, "--exec", "/usr/bin/env", "CFDW_POWER_PIPE=1",
    "/usr/bin/python3", "-m", "tools.solver_time.root_section", "--guest", args[0], args[1], token.ToString("N") })
    start.ArgumentList.Add(word);
using var worker = Process.Start(start) ?? throw new IOException("WSL launch failed");
using var close = timer.Token.Register(() => worker.StandardInput.Close());
string response = await worker.StandardOutput.ReadToEndAsync();
await worker.WaitForExitAsync();
Check(worker.ExitCode == 0 && !timer.IsCancellationRequested, "guest or timeout");
using var evidence = JsonDocument.Parse(response);
var proof = evidence.RootElement;
Check(proof.GetProperty("route").GetString() == args[0] && proof.GetProperty("key").GetString() == key, "solver receipt");
if (args[1] == "trace")
{
    Console.WriteLine(response.Trim());
    return 0;
}

string log = await File.ReadAllTextAsync(Path.Combine(path, "solve.log"), timer.Token);
var result = CfdOutputHarvester.HarvestOpenFoam(path, token.ToString("D"), ExpectedMesh, model, log);
var residual = result.ResidualSummary;
Check(residual.CriterionMet && !residual.RanToIterationLimit && residual.TurbulenceBoundingCountInWindow == 0,
    "residual, drift, turbulence or cap");
Check(result.HasWallShearStress && result.FieldEvidence.Count >= 2 &&
      result.YPlusP95Basis == YPlusP95Bases.AreaWeighted && result.YPlusP95 is <= 1 && result.YPlusMax is <= 2,
    "surface outputs or y+");
Check(result.FinalTimeDirectory == proof.GetProperty("iterations").GetInt32().ToString(CultureInfo.InvariantCulture),
    "stale final field");
var post = MeshGateEvaluator.EvaluateMeshGate(observed with
{
    YPlusMin = result.YPlusMin, YPlusP95 = result.YPlusP95, YPlusMax = result.YPlusMax,
    YPlusP95Basis = result.YPlusP95Basis
}, options with { FieldIsStationary = true });
Check(post.Passed && !post.IsScreenOnly &&
      CfdRunStateMachine.FormatConvergedLabel(residual, true, post) is not null, "stationary gate");
Console.WriteLine(JsonSerializer.Serialize(new
{
    proof, cells = mesh.CheckMesh!.Cells, meshMs = mesh.DurationMs,
    cl = residual.ClWindowMean, cd = residual.CdWindowMean, clBand = residual.ClHalfBandUi,
    cdBand = residual.CdHalfBandUi, maxInitialResidualRatio = residual.MaxInitialResidualRatio,
    yPlusP95 = result.YPlusP95, yPlusMax = result.YPlusMax, fields = result.FieldEvidence.Count
}));
return 0;

static void Check(bool ok, string stage)
{
    if (!ok) throw new InvalidDataException("Section qualification refused at " + stage);
}

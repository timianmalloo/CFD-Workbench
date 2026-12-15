#:project ../../../src/CfdWorkbench.Analysis/CfdWorkbench.Analysis.csproj
#:property PublishAot=false
// PublishAot=false: under a file-based app's default AOT settings the .foil lexer refuses the example's version string (DSL-LEX at byte 8).
// FR-082: the example wing's 3D structured case at a water temperature the command line does not take. `cfd-run run` fixes salt
// water at 15 C (CfdRunVerb.Conditions); this calls the same pipeline (CfdCaseModels.WingRun + CfdCasePipelineService +
// LocalCfdRunSubstrate) with the water at another temperature, and prints the fields of the command line's JSON that the proof
// reads, plus the gate's full record and the water.
// Usage: dotnet run -c Release docs/proof/fr082-warm-water/warm-run.cs -- <runs-dir> <distro> <speed m/s> <alpha deg> <temperature C>
using System.Globalization;
using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

if (args.Length != 5) { Console.Error.WriteLine("usage: <runs-dir> <distro> <speed m/s> <alpha deg> <temperature C>"); return 2; }
double At(int i) => double.Parse(args[i], NumberStyles.Float, CultureInfo.InvariantCulture);
string runsRoot = Path.GetFullPath(args[0]);
double speed = At(2), alpha = At(3), temperature = At(4);

string example = Path.GetFullPath("src/CfdWorkbench.Desktop/Assets/example.foil");   // run from the repository root, as run-cases.sh does
using var session = new AuthoringSession();
session.Open(File.ReadAllBytes(example), Guid.NewGuid().ToString("D"), true);
var water = WaterTable.At(temperature, OperatingPoints.SaltSalinityGPerKg);
var model = CfdCaseModels.WingRun(session, OperatingPoints.Custom(speed, alpha, hRef: 0.5), water);
var substrate = new LocalCfdRunSubstrate(runsRoot, activationPathOrDistro: args[1]);
var outcome = await new CfdCasePipelineService(session, substrate).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512);

var run = outcome.Run;
Console.WriteLine(JsonSerializer.Serialize(new
{
    schemaVersion = 1,
    runId = run.RunId,
    runKey = run.RunKey,
    distro = args[1],
    state = run.CurrentState.ToString(),
    lastEvent = new { state = run.Events[^1].State.ToString(), code = run.Events[^1].Code, reason = run.Events[^1].Reason },
    water,
    speedMs = speed,
    alphaDeg = alpha,
    meshGate = run.MeshGate,
    meshObserved = outcome.MeshStep is { } ms ? new
    {
        cells = ms.CheckMesh?.Cells,
        firstLayerHeightMedianM = ms.WingLayers?.FirstLayerHeightMedian,
        firstLayerHeightMaxM = ms.WingLayers?.FirstLayerHeightMax,
        meshWallMs = ms.DurationMs
    } : null,
    resources = run.Resources,
    residualSummary = run.ResidualSummary,
    convergedLabel = outcome.ConvergedLabel
}, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
return run.CurrentState == CfdRunState.Completed ? 0 : 6;

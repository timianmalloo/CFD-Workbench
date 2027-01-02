#:project ../../../../src/CfdWorkbench.Analysis/CfdWorkbench.Analysis.csproj
#:property PublishAot=false
// What the product itself says of the solved first case, when it reads that case as one of its own: the mesh gate before and after the solve, the
// harvester, the lean of the cells, the boxes of the velocity sample, and the flow picture's extraction. It reads the case folder and writes
// nothing in it. The product's internal readers are called as they are, so that no second copy of them can differ.
// dotnet run -c Release docs/proof/closing-tip-mesh/first-solve/product-reads.cs -- <case folder> [--mesh-only]
//   --mesh-only: a folder with constant/polyMesh alone. Only the layers as the gate counts them, and the lean, are read.
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
string folder = Path.GetFullPath(args[0]);
bool meshOnly = args.Contains("--mesh-only");
var clock = Stopwatch.StartNew();
object? Call(Type type, string name, params object?[] with)
{
    var method = type.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public) ?? throw new InvalidOperationException($"{type.Name}.{name} is gone");
    try { return method.Invoke(null, with); }
    catch (TargetInvocationException e) { throw e.InnerException!; }
}
void Part(string name, Action run)
{
    Console.WriteLine($"== {name}");
    try { run(); }
    catch (ContractError e) { Console.WriteLine($"REFUSED {e.Code}: {e.Reason}"); }
    Console.WriteLine($"[{clock.Elapsed.TotalSeconds:0} s]");
}

Part("layers, as the gate counts them", () =>
{
    var layers = PolyMeshProbe.MeasureWallLayers((PolyMeshData)Call(typeof(LocalCfdRunSubstrate), "ReadPolyMesh", Path.Combine(folder, "constant", "polyMesh"))!)!;
    Console.WriteLine($"growth p95 {layers.ExpansionRatioP95:0.0000} (limit {MeshGateEvaluator.MaxLayerExpansionRatioLimit}), largest {layers.ExpansionRatioMax:0.00}; 20 layers on {layers.AtLeast20Fraction:0.0000} (limit {MeshGateEvaluator.MinLayer20CoverageFraction}), 10 on {layers.AtLeast10Fraction:0.0000}, least {layers.MinLayers}");
});
Part("lean of the cells", Lean);
if (meshOnly) return 0;

byte[] foil = File.ReadAllBytes(Path.Combine(folder, "wing.foil"));
using var session = new AuthoringSession();
session.Open(foil, Guid.NewGuid().ToString("D"), true);
var model = CfdCaseModels.WingRun(session, OperatingPoints.Custom(7, 3, 0.5), WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg)) with { MaxIterations = 4000 };
MeshMetrics? metrics = null;

Part("mesh gate before the solve", () =>
{
    var summary = OpenFoamMeshLog.ParseCheckMesh(File.ReadAllText(Path.Combine(folder, "checkMesh.log")));
    var step = (SubstrateProcessResult)Call(typeof(LocalCfdRunSubstrate), "Measure", folder, new SubstrateProcessResult(0, "", "", false, false, 0), summary, StructuredWingMesh.LargestChordMeters(foil))!;
    metrics = step.ObservedMeshMetrics!;
    Show(MeshGateEvaluator.EvaluateMeshGate(metrics, new MeshGateOptions(model.WallTreatment) with { FieldIsStationary = false }));
    Console.WriteLine($"upstream {metrics.UpstreamChords:0.00} chords, downstream {metrics.DownstreamChords:0.00}; growth p95 {metrics.LayerExpansionRatio:0.000}; 20 layers on {metrics.LayerCoverage20PlusFraction:0.0000}, 10 on {metrics.LayerCoverage10PlusFraction:0.0000}");
    foreach (var r in metrics.RegionCoverage) Console.WriteLine($"  {r}");
    Console.WriteLine($"geometry {metrics.Geometry}");
});

Part("harvest, and the gate after the solve", () =>
{
    var harvest = CfdOutputHarvester.HarvestOpenFoam(folder, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), model, File.ReadAllText(Path.Combine(folder, "log.simpleFoam")));
    Console.WriteLine($"time {harvest.FinalTimeDirectory}, files {harvest.FilesParsed}; {harvest.ResidualSummary}");
    Show(MeshGateEvaluator.EvaluateMeshGate(metrics! with { YPlusMin = harvest.YPlusMin, YPlusP95 = harvest.YPlusP95, YPlusMax = harvest.YPlusMax }, new MeshGateOptions(model.WallTreatment) with { FieldIsStationary = true }));
});

Part("boxes of the velocity sample", () =>
{
    string raw = Path.Combine(folder, "postProcessing", "wingSurface", "1057", "p_wing.raw");
    var points = Call(typeof(FlowFieldSampling), "WingPoints", raw);
    foreach (object box in (IEnumerable)Call(typeof(FlowFieldSampling), "Boxes", points)!) Console.WriteLine($"  {box}");
});

Part("flow picture", () =>
{
    var stations = FoilSource.Parse(foil).Authored().Assignments.Select(a => new FlowProfileStation(a.Eta, a.ProfileName)).ToArray();
    var bundle = FlowArtifactExtractor.Extract(new FlowExtractionRequest(folder, Guid.NewGuid().ToString("D"), model.Inputs.AcceptedId, model.Inputs.SurfaceHash, model.ComputeMeshHash(),
        Placement.TipOf(foil).HalfSpanMeters, 7, 3, model.Water.Rho, model.Water.Pv, 0.5, 1, stations, "v2512", "SpalartAllmaras"));
    Console.WriteLine($"samples {bundle.SurfaceSamples.Count}, Cl {bundle.Cl:0.00000}, Cd {bundle.Cd:0.000000}, y+ p95 {bundle.YPlusP95:0.000}, least Cp {bundle.MinCp:0.000}, reversal {bundle.HasShearReversal}");
    foreach (var pin in bundle.HotspotPins) Console.WriteLine($"  {pin}");
    foreach (var s in bundle.SectionSlices) Console.WriteLine($"  slice {s.Eta}: {s}");
});
return 0;

void Show(MeshGateResult gate)
{
    Console.WriteLine($"{(gate.Passed ? "PASSED" : "REFUSED")} branch {gate.Branch}, evaluator {gate.EvaluatorVersion}, angle {gate.MaxNonOrthogonalityDeg:0.0}, skewness {gate.MaxInternalSkewness:0.00}, weight {gate.MinFaceWeight:0.000}, y+ p95 {gate.YPlusP95:0.000}, y+ max {gate.YPlusMax:0.000}, failed checks {string.Join(" | ", gate.FailedCheckNames ?? [])}");
    foreach (var f in gate.Failures) Console.WriteLine($"  FAIL {f.Measure}: {f.Message}");
}

void Lean()
{
    var mesh = (PolyMeshData)Call(typeof(LocalCfdRunSubstrate), "ReadPolyMesh", Path.Combine(folder, "constant", "polyMesh"))!;
    var starts = new int[mesh.Faces.Length + 1];
    for (int f = 0; f < mesh.Faces.Length; f++) starts[f + 1] = starts[f] + mesh.Faces[f].Length;
    int cells = mesh.Owner.Max() + 1;
    // Only what the measure reads is real here; the columns belong to today's mesher and have no meaning on this mesh.
    var patch = PolyMeshProbe.PatchRange(mesh.Boundary, "wing")!.Value;
    var data = new StructuredWingMeshData
    {
        X = [.. mesh.Points.Select(p => p.X)], Y = [.. mesh.Points.Select(p => p.Y)], Z = [.. mesh.Points.Select(p => p.Z)],
        FaceStart = starts, FaceNodes = [.. mesh.Faces.SelectMany(f => f)], Owner = mesh.Owner, Neighbour = [.. mesh.Neighbour.Where(n => n >= 0)],
        Patches = [("wing", "wall", patch.Start, patch.Count)], Cells = cells, WingStations = 0, Stations = 0, WallNodesPerSection = 0, TipChordMeters = 0,
        CellColumn = [], RadialCells = 0, CoreColumnStart = 0, CoreCells = 0
    };
    var q = StructuredMeshQuality.Measure(data);
    Console.WriteLine($"outer tilt {q.OuterTipTilt:0.0} (warning {StructuredMeshQuality.OuterTiltWarningDegrees}), corner tilt {q.CornerTilt:0.0} (warning {StructuredMeshQuality.CornerTiltWarningDegrees})");
    Console.WriteLine($"angle {q.MaxNonOrthogonality:0.0}, weight {q.MinWeight:0.000}, skewness {q.MaxSkewness:0.00}, aspect {q.MaxAspectRatio:0}, bad tets {q.FaceTetFailures}, not numbers {q.NotNumbers.Count}");
}

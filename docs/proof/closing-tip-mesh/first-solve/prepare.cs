#:project ../../../../src/CfdWorkbench.Analysis/CfdWorkbench.Analysis.csproj
#:property PublishAot=false
// The first solve's case round the closing-tip mesh, PREPARED and not run: the product's own case text and reference STL beside a polyMesh that the
// spike's mesher wrote, and a record of what was checked. The drawn wing, 7 m/s, 3 degrees, salt water at 15 C, first cell 1.40 um, the default
// force bands (Cl 1e-3, Cd 2e-4) and at most 4000 iterations.
// dotnet run -c Release docs/proof/closing-tip-mesh/first-solve/prepare.cs -- <wing.foil> <case folder with constant/polyMesh and mesher.txt> <edge radius mm>
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
byte[] foil = File.ReadAllBytes(args[0]);
string folder = Path.GetFullPath(args[1]), poly = Path.Combine(folder, "constant", "polyMesh");
double radius = double.Parse(args[2], CultureInfo.InvariantCulture);
const double Speed = 7, Angle = 3, FirstCell = 1.4e-6;

using var session = new AuthoringSession();
session.Open(foil, Guid.NewGuid().ToString("D"), true);
var model = CfdCaseModels.WingRun(session, OperatingPoints.Custom(Speed, Angle, 0.5), WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg)) with { MaxIterations = 4000 };
if (model.EffectiveMesh.FirstLayerHeightMeters != FirstCell || model.WallTreatment != WallTreatmentKind.WallResolved)
    throw new InvalidOperationException($"The product would take {model.EffectiveMesh.FirstLayerHeightMeters} m and {model.WallTreatment} here.");
foreach (var (name, text) in OpenFoamCaseEmitter.EmitCaseFiles(model))
{
    // This dictionary tells the present mesher what to build. The mesh is there already and is another's.
    if (name == StructuredCase.DictPath) continue;
    string path = Path.Combine(folder, name);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, text);
}
File.WriteAllBytes(Path.Combine(folder, "wing.foil"), foil);
// The product's own reference: for an open tip the flat tip as drawn.
var stl = CfdCasePipelineService.BuildStructuredReferenceWingStl(session);
string stlPath = Path.Combine(folder, CfdCasePipelineService.WingStlPath);
Directory.CreateDirectory(Path.GetDirectoryName(stlPath)!);
File.WriteAllBytes(stlPath, stl.Bytes);

string Hash(string path) { using var s = File.OpenRead(path); return Convert.ToHexStringLower(SHA256.HashData(s)); }
string said = File.ReadAllText(Path.Combine(folder, "mesher.txt")), checkedBy = File.ReadAllText(Path.Combine(folder, "checkMesh.log"));
string Said(string text, string pattern) => Regex.Match(text, pattern) is { Success: true } m ? m.Groups[1].Value : throw new InvalidOperationException($"not found: {pattern}");
if (Regex.IsMatch(said, "^FAIL", RegexOptions.Multiline)) throw new InvalidOperationException("The mesher's own measures fail on this mesh.");
if (Math.Abs(double.Parse(Said(said, @"wake angle ([-\d.]+) deg")) - Angle) > 1e-9) throw new InvalidOperationException("The mesh's wake is not at the flow's angle.");
if (Math.Abs(double.Parse(Said(said, @"edges rounded by ([\d.]+) mm")) - radius) > 1e-9) throw new InvalidOperationException("The mesh was made with another edge radius.");

double half = Placement.TipOf(foil).HalfSpanMeters;
double[] etas = [.. Enumerable.Range(0, 801).Select(i => { double t = i / 800.0; return 1 - t * t; })];
var rail = Placement.PlacedSections(foil, etas, [0.0, 1.0]);
var tip = Placement.PlacedSections(foil, [1.0], [.. Enumerable.Range(0, 201).Select(i => i / 200.0)])[0];
var five = Placement.PlacedSections(foil, [1 - 0.005 / half], [0.0, 1.0])[0];
static double[] At(Point3 p) => [p.X, p.Y, p.Z];
var record = new
{
    mesher = "closing-tip", mesherRevision = 1,
    edges = $"edges rounded by {radius:0.##} mm in the mesh (trailing edge and tip face); influence not measured",
    edgeRadiusMm = radius,
    surfaceDistanceMm = double.Parse(Said(said, @"SURFACE-DISTANCE largest distance ([\d.]+) mm")),
    firstCellMeters = FirstCell, cells = long.Parse(Said(said, @"volume: (\d+) cells")), wakeAngleDeg = Angle,
    largestAngleDeg = double.Parse(Said(checkedBy, @"non-orthogonality Max: ([\d.]+)")),
    polyMeshSha256 = new[] { "points", "faces", "owner", "neighbour", "boundary" }.ToDictionary(n => n, n => Hash(Path.Combine(poly, n))),
    foilSha256 = Convert.ToHexStringLower(SHA256.HashData(foil)), stlSha256 = Hash(stlPath),
    // What the judge needs to know a squared tip and the named edges by, in metres.
    drawnChord5mmInboard = five.Upper[^1].X - five.Upper[0].X, halfSpan = half,
    trailingEdge = rail.Select(s => At(s.Upper[^1])), tipUpperEdge = tip.Upper.Select(At), tipLowerEdge = tip.Lower.Select(At),
    speed = Speed, alphaDeg = Angle, rho = model.Water.Rho, nu = model.Water.Nu, maxIterations = model.MaxIterations,
    clHalfBandCap = model.ClHalfBandCap, cdHalfBandCap = model.CdHalfBandCap, stopResidual = OpenFoamCaseEmitter.StopResidual,
    yPlusP95Limit = MeshGateEvaluator.WallResolvedYPlusP95Limit, yPlusMaxLimit = MeshGateEvaluator.WallResolvedYPlusMaxLimit,
    ranks = StructuredCase.Ranks, emitterRevision = OpenFoamCaseEmitter.Revision
};
File.WriteAllText(Path.Combine(folder, "mesh-record.json"), JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"prepared: {record.cells} cells, {record.edges}, {record.surfaceDistanceMm} mm from the drawing, stop at residual {record.stopResidual} and Cl {record.clHalfBandCap}, Cd {record.cdHalfBandCap}, at most {record.maxIterations} iterations");

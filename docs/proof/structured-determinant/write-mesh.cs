#:project ../../../src/CfdWorkbench.Analysis/CfdWorkbench.Analysis.csproj
#:property PublishAot=false
// The fine level of FR-086 as a build makes it, without a solve: its case text, and the mesh of that case's own dictionary. The example wing, 7 m/s,
// 3 degrees, salt water at 15 C, --refine 1.3225 --cl-band 6e-5 --cd-band 1.2e-5 --max-iterations 4000. It uses only what the program has at
// 7b8f4d62 and today, so nodes.sh runs this same file on both builds.
// dotnet run -c Release docs/proof/structured-determinant/write-mesh.cs -- <example.foil> <folder>
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

byte[] foil = File.ReadAllBytes(args[0]);
using var session = new AuthoringSession();
session.Open(foil, Guid.NewGuid().ToString("D"), true);
var model = CfdCaseModels.WingRun(session, OperatingPoints.Custom(7, 3, 0.5), WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg));
model = model with
{
    Mesh = model.EffectiveMesh with { Study = new StructuredGridStudy(Refinement: 1.3225) }, ClHalfBandCap = 6e-5, CdHalfBandCap = 1.2e-5, MaxIterations = 4000
};
var files = OpenFoamCaseEmitter.EmitCaseFiles(model);
foreach (var (name, text) in files)
{
    string path = Path.Combine(args[1], "case", name);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, text);
}
var (firstCell, domain, options) = StructuredCase.ParseDict(files[StructuredCase.DictPath]);
var mesh = StructuredWingMesh.Build(foil, firstCell, domain, options);
string poly = Path.Combine(args[1], "polyMesh");
Directory.CreateDirectory(poly);
StructuredWingMesh.Write(mesh, name => new StreamWriter(Path.Combine(poly, name)));
Console.WriteLine(FormattableString.Invariant(
    $"mesh revision {StructuredWingMesh.Revision}, emitter revision {OpenFoamCaseEmitter.Revision}: {mesh.Points} points, {mesh.Faces} faces, {mesh.Cells} cells"));

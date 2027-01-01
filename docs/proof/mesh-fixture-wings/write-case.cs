#:project ../../../src/CfdWorkbench.Analysis/CfdWorkbench.Analysis.csproj
#:property PublishAot=false
// A wing's case and mesh as a run at the default setup makes them, without a solve: 7 m/s, 3 degrees, salt water at 22 C (first cell 1.40 um).
// dotnet run -c Release docs/proof/mesh-fixture-wings/write-case.cs -- <wing.foil> <folder>
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

byte[] foil = File.ReadAllBytes(args[0]);
using var session = new AuthoringSession();
session.Open(foil, Guid.NewGuid().ToString("D"), true);
var files = OpenFoamCaseEmitter.EmitCaseFiles(CfdCaseModels.WingRun(session, OperatingPoints.Custom(7, 3, 0.5), WaterTable.At(22, OperatingPoints.SaltSalinityGPerKg)));
foreach (var (name, text) in files)
{
    string path = Path.Combine(args[1], name);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, text);
}
var (firstCell, domain, options) = StructuredCase.ParseDict(files[StructuredCase.DictPath]);
var mesh = StructuredWingMesh.Build(foil, firstCell, domain, options);
string poly = Path.Combine(args[1], "constant", "polyMesh");
Directory.CreateDirectory(poly);
StructuredWingMesh.Write(mesh, name => new StreamWriter(Path.Combine(poly, name)));
Console.WriteLine(FormattableString.Invariant($"first cell {firstCell * 1e6:0.###} um, revision {StructuredWingMesh.Revision}, {mesh.Cells} cells"));

// A higher CoarsenAbove leaves fewer columns coarsened, so fewer hanging sides; the product uses 960.
// usage: Small <foil> <structuredMeshDict> <new polyMesh folder> <CoarsenAbove>. The steps of StructuredMeshAsync, without checkMesh.
using System.Text;
using CfdWorkbench.Core.CfdRun;

var (first, domain, options) = StructuredCase.ParseDict(File.ReadAllText(args[1]));
options = options with { CoarsenAbove = double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) };
var mesh = StructuredWingMesh.Build(File.ReadAllBytes(args[0]), first, domain, options);
Directory.CreateDirectory(args[2]);
StructuredWingMesh.Write(mesh, name => new StreamWriter(Path.Combine(args[2], name), false, new UTF8Encoding(false)) { NewLine = "\n" });
Console.WriteLine($"cells={mesh.Cells} points={mesh.Points} faces={mesh.Faces} first_layer={first} refinement={options.Refinement} coarsen_above={options.CoarsenAbove}");

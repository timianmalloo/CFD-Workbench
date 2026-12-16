using System.Globalization;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// Ruling 315 route (b): Gmsh prism layers on a tetrahedral core. The wing surface Gmsh meshes, the .geo the emitter
/// writes, the patch types after gmshToFoam, and gmsh and gmshToFoam on the launcher allow-list. Pure; zero I/O.
/// </summary>
internal static class GmshRouteTests
{
    internal static void Run()
    {
        Check("GmshSurface_UpperLowerTipSolids_RootCapDropped", Surface);
        Check("OpenFoamEmitter_Gmsh_GeoReplacesBlockSnappyAndMeshDict_LayersFromMeshSettings", Emitter);
        Check("GmshCase_SetPatchTypes_WingWallSymmetryConstraint_MissingPatchRefused", PatchTypes);
        Check("SolverLauncher_GmshByAbsolutePathOutsideOpenFoam_GmshToFoamThroughWrapper", Launcher);
    }

    private static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{what}: expected {expected}; actual {actual}");
    }

    private static void Surface()
    {
        // A box wing 100 x 300 mm: four side quads (two lower, two upper), a root cap on y = 0 and a tip cap on y = 300.
        var section = new (double X, double Z)[] { (0, 0), (50, -5), (100, 0), (50, 5) };
        var tris = new List<((double X, double Y, double Z) A, (double X, double Y, double Z) B, (double X, double Y, double Z) C)>();
        for (int i = 0; i < 4; i++)
        {
            var a = section[i];
            var b = section[(i + 1) % 4];
            var a0 = (a.X, 0.0, a.Z); var b0 = (b.X, 0.0, b.Z); var a1 = (a.X, 300.0, a.Z); var b1 = (b.X, 300.0, b.Z);
            tris.Add((a0, a1, b1)); tris.Add((a0, b1, b0));
        }
        var s = section.Select(p => (p.X, 0.0, p.Z)).ToArray();
        var t = section.Select(p => (p.X, 300.0, p.Z)).ToArray();
        tris.Add((s[0], s[1], s[2])); tris.Add((s[0], s[2], s[3]));
        tris.Add((t[0], t[2], t[1])); tris.Add((t[0], t[3], t[2]));
        string text = GmshCase.BuildSurface(Binary(tris));

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var ys = new Dictionary<string, List<double>>(StringComparer.Ordinal);
        string current = "";
        foreach (string line in text.Split('\n'))
        {
            if (line.StartsWith("solid ", StringComparison.Ordinal)) { current = line[6..]; counts[current] = 0; ys[current] = []; }
            else if (line.StartsWith("outer loop", StringComparison.Ordinal)) counts[current]++;
            else if (line.StartsWith("vertex ", StringComparison.Ordinal))
                ys[current].Add(double.Parse(line.Split(' ')[2], CultureInfo.InvariantCulture));
        }
        Equal("upper,lower,tip", string.Join(",", counts.Keys), "three solids in order");
        Equal(4, counts["upper"], "upper: the two quads facing +z");
        Equal(4, counts["lower"], "lower: the two quads facing -z");
        Equal(2, counts["tip"], "tip cap kept");
        Equal(true, ys.Values.SelectMany(v => v).Count(y => y == 0.0) == 12 && ys["tip"].All(y => y == 300.0),
            "root cap dropped: only the side quads touch y = 0, in millimetres");
        Throws("CFD-SURFACE-ROOT", () => GmshCase.BuildSurface(Binary(tris.Take(8).ToList())));
    }

    private static void Emitter()
    {
        var snappy = CfdRunModelTests.SampleCase(speed: 7.0);
        var cf = snappy with { Mesh = snappy.EffectiveMesh with { Mesher = MeshGenerator.CfMesh } };
        var gm = snappy with { Mesh = snappy.EffectiveMesh with { Mesher = MeshGenerator.Gmsh, FirstLayerHeightMeters = 2.5e-6 } };
        var files = OpenFoamCaseEmitter.EmitCaseFiles(gm);
        Equal(true, files.ContainsKey(GmshCase.GeoPath), "the .geo is emitted");
        Equal(false, files.ContainsKey("system/blockMeshDict") || files.ContainsKey("system/snappyHexMeshDict") || files.ContainsKey("system/meshDict"),
            "no other mesher's dictionary");
        string geo = files[GmshCase.GeoPath];
        Equal(true, geo.Contains("Merge \"wing-gmsh.stl\";", StringComparison.Ordinal), "merges the staged surface beside it");
        Equal(true, geo.Contains("Recombine;", StringComparison.Ordinal), "prisms, not tetrahedra, in the layers");
        int open = geo.IndexOf("Layers{{", StringComparison.Ordinal);
        string[] layers = geo[(open + 8)..geo.IndexOf('}', open)].Split(", ");
        Equal(gm.EffectiveMesh.SurfaceLayers, layers.Length, "one extruded element per layer");
        int hs = geo.IndexOf("}, {", open, StringComparison.Ordinal) + 4;
        double[] heights = [.. geo[hs..geo.IndexOf('}', hs)].Split(", ").Select(v => double.Parse(v, CultureInfo.InvariantCulture))];
        Equal(true, Math.Abs(heights[0] - 0.005) < 1e-12, $"first layer twice the 2.5 um first-cell centre, in mm: {heights[0]}");
        Equal(true, Math.Abs((heights[2] - heights[1]) / (heights[1] - heights[0]) - 1.18) < 1e-9, "expansion ratio 1.18");
        Equal(true, geo.Contains("Physical Surface(\"wing\")", StringComparison.Ordinal) && geo.Contains("Physical Surface(\"symmetry\")", StringComparison.Ordinal)
            && geo.Contains("Physical Surface(\"farfield\")", StringComparison.Ordinal), "patch names the fields use");
        Equal(true, geo.Contains("Mesh.MshFileVersion = 2.2;", StringComparison.Ordinal) && geo.Contains("Mesh.ScalingFactor = 0.001;", StringComparison.Ordinal),
            "MSH 2.2 for gmshToFoam, millimetres to metres");
        // Hand mechanics check 3: an edge threshold without StopAtDistMax held the whole 4.4 x 2.9 m symmetry plane at the
        // wing cell size (gmsh at 4.5 GB, still meshing that one plane). Check 4: before meshing, an extruded face has
        // no bounding box, so a box query for the root side faces returned all nine lateral faces.
        Equal(true, geo.Contains("Field[2].StopAtDistMax = 1;", StringComparison.Ordinal), "the edge refinement stops at its outer distance");
        Equal(false, geo.Contains("In BoundingBox", StringComparison.Ordinal), "the root side faces are chosen by topology, not by a box");
        Equal(true, geo.Contains("Mesh.Algorithm3D = 10;", StringComparison.Ordinal), "configuration 2: HXT for the tet core");
        Equal(1.0, GmshCase.EdgeCellFraction, "configuration 3: no curve refinement");
        Equal(true, geo.Contains("rootc[] = CombinedBoundary{ Surface{wing[]}; };", StringComparison.Ordinal), "the root curves are the wing's free edges");
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(files);
        // The Gmsh lint (ADR-0014): the .geo language can run programs and read or write files.
        Throws("CFD-LINT-REFUSED", () => GmshCase.ValidateGeo(geo + "SystemCall \"id\";\n"));
        Throws("CFD-LINT-REFUSED", () => GmshCase.ValidateGeo(geo.Replace("wing-gmsh.stl", "/etc/passwd", StringComparison.Ordinal)));
        Throws("CFD-LINT-REFUSED", () => GmshCase.ValidateGeo(geo + "Include \"other.geo\";\n"));
        Throws("CFD-LINT-REFUSED", () => OpenFoamCaseEmitter.ValidateNoUnsafeTokens(
            new Dictionary<string, string>(files) { [GmshCase.GeoPath] = geo + "OnelabRun \"x\";\n" }));
        Equal(false, gm.ComputeMeshHash() == cf.ComputeMeshHash() || gm.ComputeMeshHash() == snappy.ComputeMeshHash(), "Gmsh is a different mesh");
        string[] fields = [.. files.Keys.Where(k => k.StartsWith("0/", StringComparison.Ordinal))];
        Equal(true, fields.Length > 0 && fields.All(k => !files[k].Contains("symmetryPlane", StringComparison.Ordinal)), "Gmsh: every field uses symmetry");
    }

    private const string GmshToFoamBoundary =
        "3\n(\n    farfield\n    {\n        type            patch;\n        physicalType    patch;\n        nFaces          10;\n        startFace       100;\n    }\n" +
        "    symmetry\n    {\n        type            patch;\n        physicalType    patch;\n        nFaces          5;\n        startFace       110;\n    }\n" +
        "    wing\n    {\n        type            patch;\n        physicalType    patch;\n        nFaces          7;\n        startFace       115;\n    }\n)\n";

    private static void PatchTypes()
    {
        string set = GmshCase.SetPatchTypes(GmshToFoamBoundary);
        string Block(string name)
        {
            int at = set.IndexOf("    " + name + "\n", StringComparison.Ordinal);
            return set[at..set.IndexOf('}', at)];
        }
        Equal(true, Block("wing").Contains("type            wall;", StringComparison.Ordinal), "wing is a wall");
        Equal(true, Block("symmetry").Contains("type            symmetry;", StringComparison.Ordinal), "the root plane is the symmetry constraint");
        Equal(true, Block("farfield").Contains("type            patch;", StringComparison.Ordinal), "far field stays a patch");
        Equal(true, Block("wing").Contains("nFaces          7;", StringComparison.Ordinal), "face counts kept");
        Throws("CFD-MESH-PATCHES", () => GmshCase.SetPatchTypes(GmshToFoamBoundary.Replace("    wing\n", "    defaultFaces\n", StringComparison.Ordinal)));
    }

    private static void Launcher()
    {
        var gmsh = SolverLauncherPolicy.BuildArgv(SetupOs.Windows, RouteCatalogue.WslDistroName, OpenFoamApp.Gmsh, ["/mnt/d/c/wing.geo", "-3"], "/home/cfdw");
        Equal(true, gmsh.Arguments.Contains("/usr/bin/gmsh"), "gmsh by its absolute path");
        Equal(false, gmsh.Arguments.Contains("/usr/bin/openfoam2512"), "gmsh runs outside the OpenFOAM wrapper");
        var convert = SolverLauncherPolicy.BuildArgv(SetupOs.Windows, RouteCatalogue.WslDistroName, OpenFoamApp.GmshToFoam, ["/mnt/d/c/wing.msh"], "/home/cfdw");
        int w = convert.Arguments.ToList().IndexOf("/usr/bin/openfoam2512");
        Equal("gmshToFoam", w >= 0 ? convert.Arguments[w + 1] : "", "gmshToFoam through the wrapper");
        Throws("SETUP-LAUNCHER-ARG", () => SolverLauncherPolicy.BuildArgv(SetupOs.Windows, RouteCatalogue.WslDistroName, OpenFoamApp.Gmsh, ["-c", "id"], "/home/cfdw"));
    }

    private static void Throws(string code, Action act)
    {
        try { act(); }
        catch (ContractError e) when (e.Code == code) { return; }
        catch (Exception e) { throw new InvalidOperationException($"expected {code}; actual {e.GetType().Name}: {e.Message}"); }
        throw new InvalidOperationException($"expected {code}; nothing thrown");
    }

    private static byte[] Binary(List<((double X, double Y, double Z) A, (double X, double Y, double Z) B, (double X, double Y, double Z) C)> tris)
    {
        var bytes = new byte[84 + 50 * tris.Count];
        BitConverter.GetBytes(tris.Count).CopyTo(bytes, 80);
        for (int t = 0; t < tris.Count; t++)
        {
            int o = 84 + 50 * t + 12;
            var (a, b, c) = tris[t];
            float[] v = [(float)a.X, (float)a.Y, (float)a.Z, (float)b.X, (float)b.Y, (float)b.Z, (float)c.X, (float)c.Y, (float)c.Z];
            for (int k = 0; k < 9; k++) BitConverter.GetBytes(v[k]).CopyTo(bytes, o + 4 * k);
        }
        return bytes;
    }
}

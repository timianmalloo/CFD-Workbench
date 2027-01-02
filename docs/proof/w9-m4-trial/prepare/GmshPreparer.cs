using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace W9M4Trial;

internal sealed record GmshRowParams(
    string Id,
    double WingSizeMm,
    double EdgeSizeMm,
    double FarSizeMm,
    int SurfaceLayers,
    double FirstLayerMm,
    double ExpansionRatio,
    int SmoothingSteps,
    double OptimizeThreshold,
    int CurveSampling,
    int SurfaceSampling,
    double DomainXMinMm,
    double DomainXMaxMm,
    double DomainYMaxMm,
    double DomainZMinMm,
    double DomainZMaxMm);

internal sealed record OpenFoamBoundaryPatch(
    string Name,
    string Type,
    string? PhysicalType,
    int NFaces,
    int StartFace);

internal static class GmshPreparer
{
    public const double G1WingSizeMm = 1.5625; // 0.05 / 2^5 * 1000 (product GmshCase Config 3 baseline)
    public const double G1EdgeSizeMm = 1.5625; // EdgeCellFraction = 1.0
    public const int G1SmoothingSteps = 1;     // Gmsh 4.12.1 default
    public const double G1OptimizeThreshold = 0.3; // Gmsh 4.12.1 default

    public const double G2WingSizeMm = 1.10;   // s / H = 1.50 > 1.0, ~6.2-6.8 M cells (~7 GB peak RSS < 12 GiB)
    public const double G2EdgeSizeMm = 1.10;   // uniform without curve pinch
    public const int G2SmoothingSteps = 5;     // 5 surface Laplacian smoothing passes before extrusion
    public const double G2OptimizeThreshold = 0.5; // wider built-in tet-quality optimiser band

    public const double FarSizeMm = 200.0;     // 0.05 * 4.0 * 1000 (GmshCase.FarFieldCellFactor)
    public const int AskedLayers = 20;
    public const double AskedFirstLayerMm = 0.005; // 5.0 um (twice 2.5 um first-cell centre)
    public const double AskedExpansionRatio = 1.18;

    private static readonly HashSet<string> AllowedGeometryOptions = new(StringComparer.Ordinal)
    {
        "ExtrudeReturnLateralEntities"
    };

    private static readonly HashSet<string> AllowedMeshOptions = new(StringComparer.Ordinal)
    {
        "Algorithm",
        "Algorithm3D",
        "MeshSizeExtendFromBoundary",
        "MeshSizeFromPoints",
        "MeshSizeFromCurvature",
        "Optimize",
        "OptimizeThreshold",
        "Smoothing",
        "MshFileVersion",
        "ScalingFactor"
    };

    private static readonly HashSet<string> AllowedFieldTypes = new(StringComparer.Ordinal)
    {
        "Distance",
        "Threshold",
        "Min"
    };

    private static readonly HashSet<string> AllowedFieldProperties = new(StringComparer.Ordinal)
    {
        "CurvesList",
        "SurfacesList",
        "Sampling",
        "InField",
        "SizeMin",
        "SizeMax",
        "DistMin",
        "DistMax",
        "StopAtDistMax",
        "FieldsList"
    };

    // Explicitly forbidden in Gmsh 4.12.1+ds1-1.1build2 3D trial:
    // - BoundaryLayer / BoundaryLayerFanElements: 2D only (gmsh.html; S6 W1 byte-identical proof)
    // - OptimizeNetgen: contrib/Netgen stripped from Debian/Ubuntu +ds1 package (/usr/share/doc/gmsh/copyright)
    // - ScaleLastLayer: rescales 20th layer by edge length, breaking R4 expansion ratio <= 1.2
    // - OpenCASCADE: topological Extrude{Surface...} only exists in built-in kernel (gmsh.html)
    private static readonly string[] ForbiddenGeoTokens =
    [
        "BoundaryLayer",
        "BoundaryLayerFanElements",
        "OptimizeNetgen",
        "ScaleLastLayer",
        "OpenCASCADE",
        "Using View",
        "Using Index"
    ];

    public static void RunGmsh(
        AuthoringSession session,
        OperatingPoint op,
        WaterRecord water,
        BluntSurfaceArtifact blunt,
        string outDir)
    {
        var gmshMesh = new MeshSettings(
            SurfaceLayers: AskedLayers,
            ExpansionRatio: AskedExpansionRatio,
            FirstLayerHeightMeters: 2.5e-6,
            BaseCellSizeMeters: 0.05,
            RefinementLevel: 5,
            Mesher: MeshGenerator.Gmsh);

        var model = CfdCaseModels.WingRun(session, op, water, gmshMesh);
        var bluntBounds = new WingBounds(
            blunt.CheckMm.MinXMm / 1000.0, blunt.CheckMm.MaxXMm / 1000.0,
            blunt.CheckMm.MinYMm / 1000.0, blunt.CheckMm.MaxYMm / 1000.0,
            blunt.CheckMm.MinZMm / 1000.0, blunt.CheckMm.MaxZMm / 1000.0);

        // Root-chord override: exact same 120 mm root chord as snappy and cfMesh trials so domain extents pass gate R (10c / 20c).
        model = model with
        {
            Bounds = bluntBounds,
            Reference = model.Reference with { CRef = blunt.RootChordMeters }
        };

        if (model.EffectiveMesh.Mesher != MeshGenerator.Gmsh)
            throw new InvalidOperationException($"Expected Gmsh, got {model.EffectiveMesh.Mesher}.");

        var box = OpenFoamCaseEmitter.DomainBox(model);
        double upstreamChords = (bluntBounds.MinX - box.XMin) / blunt.RootChordMeters;
        double downstreamChords = (box.XMax - bluntBounds.MaxX) / blunt.RootChordMeters;
        if (upstreamChords < MeshGateEvaluator.MinUpstreamChordsLimit || downstreamChords < MeshGateEvaluator.MinDownstreamChordsLimit)
            throw new InvalidOperationException($"Domain box chords ({upstreamChords:0.##}, {downstreamChords:0.##}) below gate floor (10, 20).");

        // Verify the 4-solid ASCII STL (upper, lower, tebase, tip; root cap dropped) matches the exact blunt wing area and is manifold.
        var (gmshTriCount, gmshAreaM2, solidCounts) = VerifyGmshSurfaceClosureAndSolids(
            blunt.GmshWingStlAsciiMm, blunt.GeometryMetres.HalfWettedAreaSquareMeters);
        byte[] gmshStlBytes = Encoding.UTF8.GetBytes(blunt.GmshWingStlAsciiMm);

        var g1Spec = new GmshRowParams(
            Id: "G1",
            WingSizeMm: G1WingSizeMm,
            EdgeSizeMm: G1EdgeSizeMm,
            FarSizeMm: FarSizeMm,
            SurfaceLayers: AskedLayers,
            FirstLayerMm: AskedFirstLayerMm,
            ExpansionRatio: AskedExpansionRatio,
            SmoothingSteps: G1SmoothingSteps,
            OptimizeThreshold: G1OptimizeThreshold,
            CurveSampling: 400,
            SurfaceSampling: 60,
            DomainXMinMm: box.XMin * 1000.0,
            DomainXMaxMm: box.XMax * 1000.0,
            DomainYMaxMm: box.YMax * 1000.0,
            DomainZMinMm: box.ZMin * 1000.0,
            DomainZMaxMm: box.ZMax * 1000.0);

        var g2Spec = g1Spec with
        {
            Id = "G2",
            WingSizeMm = G2WingSizeMm,
            EdgeSizeMm = G2EdgeSizeMm,
            SmoothingSteps = G2SmoothingSteps,
            OptimizeThreshold = G2OptimizeThreshold
        };

        var baseFiles = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (k, v) in OpenFoamCaseEmitter.EmitCaseFiles(model)) baseFiles[k] = v;
        if (!baseFiles.ContainsKey(GmshCase.GeoPath))
            throw new InvalidOperationException("Emitter did not produce constant/triSurface/wing.geo.");
        if (baseFiles.ContainsKey("system/snappyHexMeshDict") || baseFiles.ContainsKey("system/blockMeshDict") || baseFiles.ContainsKey(OpenFoamCaseEmitter.CfMeshDictPath))
            throw new InvalidOperationException("Unexpected snappy, blockMesh, or cfMesh dictionary in Gmsh case.");

        var g1Files = new SortedDictionary<string, string>(baseFiles, StringComparer.Ordinal)
        {
            [GmshCase.GeoPath] = BuildGmshGeo(g1Spec, "G1 constant/triSurface/wing.geo")
        };
        var g2Files = new SortedDictionary<string, string>(baseFiles, StringComparer.Ordinal)
        {
            [GmshCase.GeoPath] = BuildGmshGeo(g2Spec, "G2 constant/triSurface/wing.geo")
        };

        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(g1Files);
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(g2Files);

        Console.WriteLine();
        Console.WriteLine("=== Gmsh 4-Solid Surface Check ===");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"wing-gmsh.stl (mm): Triangles={gmshTriCount}, AreaM2={gmshAreaM2:0.000000}, Solids=upper:{solidCounts["upper"]},lower:{solidCounts["lower"]},tebase:{solidCounts["tebase"]},tip:{solidCounts["tip"]}"));

        Console.WriteLine();
        Console.WriteLine("=== Geo Differences (G1 vs G2) ===");
        var diffs = VerifyAndCollectG1G2Diff(g1Files, g2Files);
        foreach (string line in diffs) Console.WriteLine(line);

        Directory.CreateDirectory(outDir);
        var rows = new Dictionary<string, (SortedDictionary<string, string> Text, Dictionary<string, byte[]> Bin)>(StringComparer.Ordinal)
        {
            ["G1"] = (g1Files, new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                [GmshCase.SurfacePath] = gmshStlBytes,
                ["constant/triSurface/wing.stl"] = blunt.StlMmBytes
            }),
            ["G2"] = (g2Files, new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                [GmshCase.SurfacePath] = gmshStlBytes,
                ["constant/triSurface/wing.stl"] = blunt.StlMmBytes
            })
        };

        string caseModelHash = model.ComputeCaseModelHash();
        string meshHash = model.ComputeMeshHash();
        var summaries = new List<PreparedRowSummary>(CasePreparer.GmshRowIds.Length);

        foreach (string id in CasePreparer.GmshRowIds)
        {
            string caseDir = Path.Combine(outDir, id);
            if (Directory.Exists(caseDir)) Directory.Delete(caseDir, recursive: true);
            Directory.CreateDirectory(caseDir);

            var (textFiles, binFiles) = rows[id];
            var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);

            foreach (var (rel, content) in textFiles)
            {
                string full = Path.Combine(caseDir, rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                byte[] bytes = Encoding.UTF8.GetBytes(content);
                File.WriteAllBytes(full, bytes);
                hashes[rel] = CasePreparer.Sha256Hex(bytes);
            }
            foreach (var (rel, bytes) in binFiles)
            {
                string full = Path.Combine(caseDir, rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllBytes(full, bytes);
                hashes[rel] = CasePreparer.Sha256Hex(bytes);
            }

            var hashLines = new StringBuilder();
            foreach (var (rel, sha) in hashes)
                hashLines.Append(sha).Append("  ").Append(rel).Append('\n');
            File.WriteAllBytes(Path.Combine(caseDir, "hashes.sha256"), Encoding.UTF8.GetBytes(hashLines.ToString()));

            summaries.Add(new PreparedRowSummary(id, caseDir, caseModelHash, meshHash, hashes));
        }

        var meta = new
        {
            schemaVersion = 1,
            trial = CasePreparer.GmshTrial,
            trialName = "gmsh",
            rowIds = CasePreparer.GmshRowIds,
            evaluatorVersion = MeshGateEvaluator.CurrentEvaluatorVersion,
            gmshPackagePin = "gmsh=4.12.1+ds1-1.1build2",
            rootChordMeters = blunt.RootChordMeters,
            targetGapMm = BluntSurface.TargetGapMm,
            gapToleranceMm = BluntSurface.GapToleranceMm,
            ladder = new { stations = blunt.Stations, chordPoints = blunt.ChordPoints },
            surfaceCheckMm = new
            {
                closed = blunt.CheckMm.Closed,
                triangles = blunt.CheckMm.Triangles,
                vertices = blunt.CheckMm.Vertices,
                euler = blunt.CheckMm.Euler,
                zeroAreaTriangles = blunt.CheckMm.ZeroAreaTriangles,
                unpairedEdges = blunt.CheckMm.UnpairedEdges,
                volumeMm3 = blunt.CheckMm.VolumeMm3,
                minXMm = blunt.CheckMm.MinXMm,
                maxXMm = blunt.CheckMm.MaxXMm,
                minYMm = blunt.CheckMm.MinYMm,
                maxYMm = blunt.CheckMm.MaxYMm,
                minZMm = blunt.CheckMm.MinZMm,
                maxZMm = blunt.CheckMm.MaxZMm
            },
            gmshSurfaceSolids = solidCounts,
            halfWettedAreaSquareMeters = blunt.GeometryMetres.HalfWettedAreaSquareMeters,
            stationGaps = blunt.StationGaps.Select(g => new
            {
                eta = g.Eta,
                targetYMm = g.TargetYMm,
                gapMm = g.GapMm,
                deltaMm = g.GapMm - BluntSurface.TargetGapMm,
                trailingEdgeXMm = g.TrailingEdgeXMm
            }).ToArray(),
            domainBoxMeters = new
            {
                xMin = box.XMin,
                xMax = box.XMax,
                yMin = 0.0,
                yMax = box.YMax,
                zMin = box.ZMin,
                zMax = box.ZMax
            },
            rowSettings = new[] { g1Spec, g2Spec },
            geoDiffs = diffs,
            rows = summaries.Select(r => new
            {
                id = r.Id,
                caseModelHash = r.CaseModelHash,
                meshHash = r.MeshHash,
                fileCount = r.Sha256ByRelPath.Count,
                geoSha256 = r.Sha256ByRelPath[GmshCase.GeoPath],
                gmshStlSha256 = r.Sha256ByRelPath[GmshCase.SurfacePath],
                wingStlSha256 = r.Sha256ByRelPath["constant/triSurface/wing.stl"]
            }).ToArray()
        };

        string metaJson = JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true });
        CasePreparer.EnsureNoNonFiniteJson(metaJson);
        File.WriteAllBytes(Path.Combine(outDir, "trial-meta.json"), Encoding.UTF8.GetBytes(metaJson + "\n"));

        Console.WriteLine();
        Console.WriteLine($"Prepared {string.Join(", ", CasePreparer.GmshRowIds)} (trial gmsh) in '{outDir}' with hashes.sha256 and trial-meta.json.");
    }

    /// <summary>
    /// Emits a miniature 4-solid blunt wing case (DRY: 20 mm chord x 30 mm span, 1.07 mm TE base, 3 layers)
    /// using the exact same <see cref="BuildGmshGeo"/> writer and surface/keyword validators as G1 and G2,
    /// so the CI runner replays gmsh -> gmshToFoam -> boundary parser -> checkMesh in &lt; 5 s BEFORE G1/G2 starts.
    /// </summary>
    public static void RunGmshDryReplay(string outDir)
    {
        var (stlAscii, expectedAreaM2) = BuildDryReplayBluntWingStl();
        _ = VerifyGmshSurfaceClosureAndSolids(stlAscii, expectedAreaM2);

        var dryParams = new GmshRowParams(
            Id: "DRY",
            WingSizeMm: 2.0,
            EdgeSizeMm: 2.0,
            FarSizeMm: 15.0,
            SurfaceLayers: 3,
            FirstLayerMm: 0.05,
            ExpansionRatio: 1.4,
            SmoothingSteps: 1,
            OptimizeThreshold: 0.3,
            CurveSampling: 40,
            SurfaceSampling: 20,
            DomainXMinMm: -40.0,
            DomainXMaxMm: 80.0,
            DomainYMaxMm: 60.0,
            DomainZMinMm: -40.0,
            DomainZMaxMm: 40.0);

        string geo = BuildGmshGeo(dryParams, "DRY constant/triSurface/wing.geo");

        string caseDir = Path.Combine(outDir, "DRY");
        if (Directory.Exists(caseDir)) Directory.Delete(caseDir, recursive: true);
        Directory.CreateDirectory(Path.Combine(caseDir, "constant", "triSurface"));
        Directory.CreateDirectory(Path.Combine(caseDir, "system"));
        Directory.CreateDirectory(Path.Combine(caseDir, "0"));

        File.WriteAllBytes(Path.Combine(caseDir, "constant", "triSurface", "wing-gmsh.stl"), Encoding.UTF8.GetBytes(stlAscii));
        File.WriteAllBytes(Path.Combine(caseDir, "constant", "triSurface", "wing.geo"), Encoding.UTF8.GetBytes(geo));

        File.WriteAllBytes(Path.Combine(caseDir, "system", "controlDict"), Encoding.UTF8.GetBytes(
            "FoamFile { version 2.0; format ascii; class dictionary; object controlDict; }\n" +
            "application simpleFoam;\nstartFrom startTime;\nstartTime 0;\nstopAt endTime;\nendTime 1;\n" +
            "deltaT 1;\nwriteControl timeStep;\nwriteInterval 1;\nwriteFormat ascii;\nwritePrecision 6;\n" +
            "writeCompression off;\ntimeFormat general;\ntimePrecision 6;\nrunTimeModifiable true;\n"));

        File.WriteAllBytes(Path.Combine(caseDir, "system", "fvSchemes"), Encoding.UTF8.GetBytes(
            "FoamFile { version 2.0; format ascii; class dictionary; object fvSchemes; }\n" +
            "ddtSchemes { default steadyState; }\ngradSchemes { default Gauss linear; }\n" +
            "divSchemes { default none; }\nlaplacianSchemes { default Gauss linear corrected; }\n" +
            "interpolationSchemes { default linear; }\nsnGradSchemes { default corrected; }\n"));

        File.WriteAllBytes(Path.Combine(caseDir, "system", "fvSolution"), Encoding.UTF8.GetBytes(
            "FoamFile { version 2.0; format ascii; class dictionary; object fvSolution; }\n" +
            "solvers { p { solver GAMG; tolerance 1e-6; relTol 0.1; smoother GaussSeidel; } }\n" +
            "SIMPLE { nNonOrthogonalCorrectors 0; }\n"));

        Console.WriteLine($"Prepared Gmsh dry-replay case in '{caseDir}' via shared BuildGmshGeo writer.");
    }

    internal static string BuildGmshGeo(GmshRowParams p, string label)
    {
        static string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        var heights = new List<string>(p.SurfaceLayers);
        double t = 0.0, d = p.FirstLayerMm;
        for (int i = 0; i < p.SurfaceLayers; i++)
        {
            t += d;
            heights.Add(F(t));
            d *= p.ExpansionRatio;
        }
        string ones = string.Join(", ", Enumerable.Repeat("1", p.SurfaceLayers));

        var g = new StringBuilder(4096);
        g.Append("// W9 M4 Gmsh trial (Ruling 470): 4-solid blunt STL (upper, lower, tebase, tip), prism layers + HXT tet core. Millimetres in, metres out.\n");
        g.Append($"Merge \"{GmshCase.SurfaceFileName}\";\n");
        g.Append("CreateTopology;\nCreateGeometry;\n");
        g.Append("wing[] = Surface{:};\nedges[] = Curve{:};\n");
        g.Append("rootc[] = CombinedBoundary{ Surface{wing[]}; };\n");
        g.Append("Geometry.ExtrudeReturnLateralEntities = 0;\n");
        g.Append($"ext[] = Extrude{{Surface{{wing[]}}; Layers{{{{{ones}}}, {{{string.Join(", ", heights)}}}}}; Recombine;}};\n");
        g.Append("tops[] = {}; bl[] = {};\n");
        g.Append("For i In {0:#ext[]-1:2}\n  tops[] += ext[i]; bl[] += ext[i+1];\nEndFor\n");
        // Root side faces of the prism stack chosen by topology (extruded entities have no bounding box before meshing).
        g.Append("side[] = {};\nallS[] = Surface{:};\n");
        g.Append("For k In {0:#allS[]-1}\n  sk = allS[k]; isWing = 0;\n");
        g.Append("  For m In {0:#wing[]-1}\n    If (sk == wing[m])\n      isWing = 1;\n    EndIf\n  EndFor\n");
        g.Append("  If (isWing == 0)\n    bk[] = Boundary{ Surface{sk}; };\n");
        g.Append("    For m In {0:#bk[]-1}\n      For q In {0:#rootc[]-1}\n        If (Abs(bk[m]) == Abs(rootc[q]))\n          side[] += sk;\n        EndIf\n      EndFor\n    EndFor\n");
        g.Append("  EndIf\nEndFor\n");
        // Chain hole[] head-to-tail for any number of root curves (3 on the 4-solid blunt wing: upper, lower, tebase).
        g.Append("hole[] = CombinedBoundary{ Surface{tops[]}; };\n");
        g.Append("nH = #hole[];\nhUsed[] = {};\nFor k In {0:nH-1}\n  hUsed[k] = 0;\nEndFor\n");
        g.Append("c0 = Abs(hole[0]);\nhLoop[] = {c0};\nhUsed[0] = 1;\npts0[] = Boundary{ Curve{c0}; };\ncurPt = Abs(pts0[1]);\n");
        g.Append("For step In {1:nH-1}\n  found = 0;\n  For k In {0:nH-1}\n    If (hUsed[k] == 0 && found == 0)\n");
        g.Append("      ck = Abs(hole[k]);\n      pk[] = Boundary{ Curve{ck}; };\n      pStart = Abs(pk[0]); pEnd = Abs(pk[1]);\n");
        g.Append("      If (pStart == curPt)\n        hLoop[] += ck;\n        curPt = pEnd;\n        hUsed[k] = 1;\n        found = 1;\n");
        g.Append("      ElseIf (pEnd == curPt)\n        hLoop[] += -ck;\n        curPt = pStart;\n        hUsed[k] = 1;\n        found = 1;\n      EndIf\n");
        g.Append("    EndIf\n  EndFor\nEndFor\n");
        g.Append($"x0 = {F(p.DomainXMinMm)}; x1 = {F(p.DomainXMaxMm)}; y1 = {F(p.DomainYMaxMm)}; z0 = {F(p.DomainZMinMm)}; z1 = {F(p.DomainZMaxMm)}; lc = {F(p.FarSizeMm)};\n");
        g.Append("p1 = newp; Point(p1) = {x0, 0, z0, lc}; Point(p1+1) = {x1, 0, z0, lc}; Point(p1+2) = {x1, 0, z1, lc}; Point(p1+3) = {x0, 0, z1, lc};\n");
        g.Append("Point(p1+4) = {x0, y1, z0, lc}; Point(p1+5) = {x1, y1, z0, lc}; Point(p1+6) = {x1, y1, z1, lc}; Point(p1+7) = {x0, y1, z1, lc};\n");
        g.Append("l1 = newl;\n");
        g.Append("Line(l1) = {p1, p1+1}; Line(l1+1) = {p1+1, p1+2}; Line(l1+2) = {p1+2, p1+3}; Line(l1+3) = {p1+3, p1};\n");
        g.Append("Line(l1+4) = {p1+4, p1+5}; Line(l1+5) = {p1+5, p1+6}; Line(l1+6) = {p1+6, p1+7}; Line(l1+7) = {p1+7, p1+4};\n");
        g.Append("Line(l1+8) = {p1, p1+4}; Line(l1+9) = {p1+1, p1+5}; Line(l1+10) = {p1+2, p1+6}; Line(l1+11) = {p1+3, p1+7};\n");
        g.Append("cl = newll;\n");
        g.Append("Curve Loop(cl) = {l1, l1+1, l1+2, l1+3};\n");
        g.Append("Curve Loop(cl+1) = {hLoop[]};\n");
        g.Append("sym = news; Plane Surface(sym) = {cl, cl+1};\n");
        g.Append("Curve Loop(cl+2) = {l1+4, l1+5, l1+6, l1+7}; f1 = news; Plane Surface(f1) = {cl+2};\n");
        g.Append("Curve Loop(cl+3) = {l1, l1+9, -(l1+4), -(l1+8)}; f2 = news; Plane Surface(f2) = {cl+3};\n");
        g.Append("Curve Loop(cl+4) = {l1+1, l1+10, -(l1+5), -(l1+9)}; f3 = news; Plane Surface(f3) = {cl+4};\n");
        g.Append("Curve Loop(cl+5) = {l1+2, l1+11, -(l1+6), -(l1+10)}; f4 = news; Plane Surface(f4) = {cl+5};\n");
        g.Append("Curve Loop(cl+6) = {l1+3, l1+8, -(l1+7), -(l1+11)}; f5 = news; Plane Surface(f5) = {cl+6};\n");
        g.Append("sl = newsl; Surface Loop(sl) = {tops[], sym, f1, f2, f3, f4, f5};\n");
        g.Append("core = newv; Volume(core) = {sl};\n");
        g.Append($"Field[1] = Distance; Field[1].CurvesList = {{edges[]}}; Field[1].Sampling = {p.CurveSampling.ToString(CultureInfo.InvariantCulture)};\n");
        g.Append($"Field[2] = Threshold; Field[2].InField = 1; Field[2].SizeMin = {F(p.EdgeSizeMm)}; Field[2].SizeMax = {F(p.WingSizeMm)}; Field[2].DistMin = {F(2.0 * p.EdgeSizeMm)}; Field[2].DistMax = {F(8.0 * p.WingSizeMm)}; Field[2].StopAtDistMax = 1;\n");
        g.Append($"Field[3] = Distance; Field[3].SurfacesList = {{wing[]}}; Field[3].Sampling = {p.SurfaceSampling.ToString(CultureInfo.InvariantCulture)};\n");
        g.Append($"Field[4] = Threshold; Field[4].InField = 3; Field[4].SizeMin = {F(p.WingSizeMm)}; Field[4].SizeMax = lc; Field[4].DistMin = {F(2.0 * t)}; Field[4].DistMax = {F(10.0 * p.FarSizeMm)};\n");
        g.Append("Field[5] = Min; Field[5].FieldsList = {2, 4};\nBackground Field = 5;\n");
        g.Append("Mesh.MeshSizeExtendFromBoundary = 0; Mesh.MeshSizeFromPoints = 0; Mesh.MeshSizeFromCurvature = 0;\n");
        g.Append($"Mesh.Algorithm = 6; Mesh.Algorithm3D = 10; Mesh.Smoothing = {p.SmoothingSteps.ToString(CultureInfo.InvariantCulture)}; Mesh.Optimize = 1; Mesh.OptimizeThreshold = {F(p.OptimizeThreshold)};\n");
        g.Append("Physical Surface(\"wing\") = {wing[]};\n");
        g.Append("Physical Surface(\"symmetry\") = {sym, side[]};\n");
        g.Append("Physical Surface(\"farfield\") = {f1, f2, f3, f4, f5};\n");
        g.Append("Physical Volume(\"fluid\") = {bl[], core};\n");
        g.Append("Mesh.MshFileVersion = 2.2;\nMesh.ScalingFactor = 0.001;\n");

        string geo = g.ToString();
        ValidateGmshGeoKeywords(geo, label);
        return geo;
    }

    internal static void ValidateGmshGeoKeywords(string geo, string label)
    {
        GmshCase.ValidateGeo(geo);

        var meshValues = new Dictionary<string, string>(StringComparer.Ordinal);
        var geomValues = new Dictionary<string, string>(StringComparer.Ordinal);
        var fieldTypes = new Dictionary<int, string>();
        var fieldProps = new Dictionary<(int Field, string Prop), string>();

        foreach (string raw in geo.Split('\n'))
        {
            string line = raw;
            int comment = line.IndexOf("//", StringComparison.Ordinal);
            if (comment >= 0) line = line[..comment];
            line = line.Trim();
            if (line.Length == 0) continue;

            foreach (string bad in ForbiddenGeoTokens)
            {
                if (line.Contains(bad, StringComparison.Ordinal))
                    throw new InvalidOperationException($"{label}: forbidden Gmsh token '{bad}' (unsupported or excluded in pinned gmsh 4.12.1+ds1-1.1build2).");
            }

            foreach (Match m in Regex.Matches(line, @"\bGeometry\.([A-Za-z0-9_]+)\s*=\s*([^;]+);", RegexOptions.CultureInvariant))
            {
                string key = m.Groups[1].Value;
                if (!AllowedGeometryOptions.Contains(key))
                    throw new InvalidOperationException($"{label}: unknown or unverified Geometry option 'Geometry.{key}'.");
                geomValues[key] = m.Groups[2].Value.Trim();
            }

            foreach (Match m in Regex.Matches(line, @"\bMesh\.([A-Za-z0-9_]+)\s*=\s*([^;]+);", RegexOptions.CultureInvariant))
            {
                string key = m.Groups[1].Value;
                if (!AllowedMeshOptions.Contains(key))
                    throw new InvalidOperationException($"{label}: unknown or unverified Mesh option 'Mesh.{key}'.");
                meshValues[key] = m.Groups[2].Value.Trim();
            }

            foreach (Match m in Regex.Matches(line, @"\bField\[(\d+)\]\s*=\s*([A-Za-z0-9_]+)\s*;", RegexOptions.CultureInvariant))
            {
                int id = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                string ftype = m.Groups[2].Value;
                if (!AllowedFieldTypes.Contains(ftype))
                    throw new InvalidOperationException($"{label}: unverified Field type '{ftype}' on Field[{id}].");
                fieldTypes[id] = ftype;
            }

            foreach (Match m in Regex.Matches(line, @"\bField\[(\d+)\]\.([A-Za-z0-9_]+)\s*=\s*([^;]+);", RegexOptions.CultureInvariant))
            {
                int id = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                string prop = m.Groups[2].Value;
                if (!AllowedFieldProperties.Contains(prop))
                    throw new InvalidOperationException($"{label}: unverified Field property '{prop}' on Field[{id}].");
                fieldProps[(id, prop)] = m.Groups[3].Value.Trim();
            }
        }

        // Verify required options and exact pinned invariants for gmsh 4.12.1+ds1-1.1build2 + gmshToFoam.
        RequireGeoOpt(geomValues, "ExtrudeReturnLateralEntities", "0", label);
        RequireGeoOpt(meshValues, "Algorithm", "6", label);
        RequireGeoOpt(meshValues, "Algorithm3D", "10", label);
        RequireGeoOpt(meshValues, "Optimize", "1", label);
        RequireGeoOpt(meshValues, "MeshSizeExtendFromBoundary", "0", label);
        RequireGeoOpt(meshValues, "MeshSizeFromPoints", "0", label);
        RequireGeoOpt(meshValues, "MeshSizeFromCurvature", "0", label);
        RequireGeoOpt(meshValues, "MshFileVersion", "2.2", label);
        RequireGeoOpt(meshValues, "ScalingFactor", "0.001", label);
        if (!meshValues.ContainsKey("Smoothing"))
            throw new InvalidOperationException($"{label}: missing Mesh.Smoothing.");
        if (!meshValues.ContainsKey("OptimizeThreshold"))
            throw new InvalidOperationException($"{label}: missing Mesh.OptimizeThreshold.");

        if (!fieldProps.TryGetValue((2, "StopAtDistMax"), out string? stopAt) || stopAt != "1")
            throw new InvalidOperationException($"{label}: Field[2].StopAtDistMax must be 1 (prevents symmetry-plane over-refinement).");

        if (!geo.Contains("CreateTopology;\nCreateGeometry;", StringComparison.Ordinal))
            throw new InvalidOperationException($"{label}: missing CreateTopology/CreateGeometry.");
        if (!geo.Contains("Curve Loop(cl+1) = {hLoop[]};", StringComparison.Ordinal))
            throw new InvalidOperationException($"{label}: missing chained root curve loop hLoop[].");

        static void RequireGeoOpt(Dictionary<string, string> map, string key, string expected, string lbl)
        {
            if (!map.TryGetValue(key, out string? actual) || !string.Equals(actual, expected, StringComparison.Ordinal))
                throw new InvalidOperationException($"{lbl}: option '{key}' is '{actual ?? "<missing>"}', expected '{expected}'.");
        }
    }

    internal static (int Triangles, double AreaM2, Dictionary<string, int> SolidCounts) VerifyGmshSurfaceClosureAndSolids(
        string stlText, double expectedAreaM2)
    {
        var solidCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var directedEdges = new Dictionary<((double X, double Y, double Z) A, (double X, double Y, double Z) B), int>();
        var undirectedEdges = new Dictionary<((double X, double Y, double Z) Lo, (double X, double Y, double Z) Hi), int>();

        static double NormZero(double x) => x == 0.0 ? 0.0 : x;
        static int CmpPt((double X, double Y, double Z) a, (double X, double Y, double Z) b)
        {
            int c = a.X.CompareTo(b.X);
            if (c != 0) return c;
            c = a.Y.CompareTo(b.Y);
            return c != 0 ? c : a.Z.CompareTo(b.Z);
        }

        string? currentSolid = null;
        var verts = new (double X, double Y, double Z)[3];
        int vIdx = 0, totalTris = 0;
        double areaMm2 = 0.0;

        foreach (string raw in stlText.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("solid ", StringComparison.Ordinal))
            {
                currentSolid = line["solid ".Length..].Trim();
                solidCounts.TryAdd(currentSolid, 0);
            }
            else if (line.StartsWith("endsolid ", StringComparison.Ordinal))
            {
                currentSolid = null;
            }
            else if (line.StartsWith("vertex ", StringComparison.Ordinal))
            {
                string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 4)
                    throw new InvalidOperationException($"Malformed vertex in wing-gmsh.stl: '{line}'.");
                double x = NormZero(double.Parse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture));
                double y = NormZero(double.Parse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture));
                double z = NormZero(double.Parse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture));
                if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z))
                    throw new InvalidOperationException($"Non-finite vertex in wing-gmsh.stl: '{line}'.");
                verts[vIdx++] = (x, y, z);
                if (vIdx == 3)
                {
                    vIdx = 0;
                    var a = verts[0]; var b = verts[1]; var c = verts[2];
                    double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z;
                    double wx = c.X - a.X, wy = c.Y - a.Y, wz = c.Z - a.Z;
                    double cx = uy * wz - uz * wy, cy = uz * wx - ux * wz, cz = ux * wy - uy * wx;
                    double area2 = Math.Sqrt(cx * cx + cy * cy + cz * cz);
                    if (!(area2 > 0.0))
                        throw new InvalidOperationException("Degenerate zero-area triangle in wing-gmsh.stl.");
                    areaMm2 += 0.5 * area2;

                    foreach (var (p, q) in new[] { (a, b), (b, c), (c, a) })
                    {
                        directedEdges[(p, q)] = directedEdges.GetValueOrDefault((p, q)) + 1;
                        var key = CmpPt(p, q) <= 0 ? (p, q) : (q, p);
                        undirectedEdges[key] = undirectedEdges.GetValueOrDefault(key) + 1;
                    }
                    totalTris++;
                    if (currentSolid is not null) solidCounts[currentSolid]++;
                }
            }
        }

        if (vIdx != 0 || totalTris == 0)
            throw new InvalidOperationException($"wing-gmsh.stl triangle stream incomplete (triangles={totalTris}, trailing={vIdx}).");
        string[] expectedSolids = ["upper", "lower", "tebase", "tip"];
        foreach (string s in expectedSolids)
        {
            if (solidCounts.GetValueOrDefault(s) <= 0)
                throw new InvalidOperationException($"wing-gmsh.stl missing or empty required solid '{s}'.");
        }
        if (solidCounts.Count != expectedSolids.Length)
            throw new InvalidOperationException($"wing-gmsh.stl unexpected solids: [{string.Join(", ", solidCounts.Keys)}].");

        int nonManifold = 0, inconsistentWinding = 0, offRootOpenEdges = 0, rootOpenEdges = 0;
        foreach (var ((lo, hi), count) in undirectedEdges)
        {
            if (count == 1)
            {
                if (Math.Abs(lo.Y) <= 1e-6 && Math.Abs(hi.Y) <= 1e-6) rootOpenEdges++;
                else offRootOpenEdges++;
                continue;
            }
            if (count != 2) { nonManifold++; continue; }
            int fwd = directedEdges.GetValueOrDefault((lo, hi));
            int rev = directedEdges.GetValueOrDefault((hi, lo));
            if (fwd != 1 || rev != 1) inconsistentWinding++;
        }

        if (nonManifold != 0 || inconsistentWinding != 0 || offRootOpenEdges != 0 || rootOpenEdges < 3)
            throw new InvalidOperationException(
                $"wing-gmsh.stl failed manifold/root-opening check (nonManifold={nonManifold}, inconsistentWinding={inconsistentWinding}, offRootOpen={offRootOpenEdges}, rootOpen={rootOpenEdges}).");

        double areaM2 = areaMm2 * 1e-6;
        double relErr = Math.Abs(areaM2 - expectedAreaM2) / expectedAreaM2;
        if (!double.IsFinite(areaM2) || relErr > 1e-5)
            throw new InvalidOperationException(
                $"wing-gmsh.stl area {areaM2:G12} m^2 differs from expected wetted area {expectedAreaM2:G12} m^2 (relErr={relErr:G6}).");

        return (totalTris, areaM2, solidCounts);
    }

    internal static List<string> VerifyAndCollectG1G2Diff(
        SortedDictionary<string, string> g1,
        SortedDictionary<string, string> g2)
    {
        var changed = new List<string>();
        var lines = new List<string> { "--- G1 vs G2 ---" };
        var geoDiffs = new List<(int LineNo, string LineA, string LineB)>();

        foreach (string key in g1.Keys.Union(g2.Keys, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal))
        {
            bool hasA = g1.TryGetValue(key, out string? va);
            bool hasB = g2.TryGetValue(key, out string? vb);
            if (hasA && hasB && string.Equals(va, vb, StringComparison.Ordinal)) continue;
            changed.Add(key);
            if (!hasA || !hasB)
                throw new InvalidOperationException($"Unexpected added/removed file between G1 and G2: '{key}'.");
            lines.Add($"  ~ {key}:");
            string[] la = va!.Split('\n'), lb = vb!.Split('\n');
            int max = Math.Max(la.Length, lb.Length);
            for (int i = 0; i < max; i++)
            {
                string xa = i < la.Length ? la[i] : "<EOF>";
                string xb = i < lb.Length ? lb[i] : "<EOF>";
                if (!string.Equals(xa, xb, StringComparison.Ordinal))
                {
                    if (key == GmshCase.GeoPath) geoDiffs.Add((i + 1, xa, xb));
                    lines.Add($"    L{i + 1} G1: {xa}");
                    lines.Add($"    L{i + 1} G2: {xb}");
                }
            }
        }

        if (changed.Count != 1 || changed[0] != GmshCase.GeoPath)
            throw new InvalidOperationException($"Expected only {GmshCase.GeoPath} to differ between G1 and G2, got: {string.Join(", ", changed)}.");

        string d1 = g1[GmshCase.GeoPath];
        string d2 = g2[GmshCase.GeoPath];
        ValidateGmshGeoKeywords(d1, "G1 constant/triSurface/wing.geo");
        ValidateGmshGeoKeywords(d2, "G2 constant/triSurface/wing.geo");

        // Exactly 3 lines differ between G1 and G2: Field[2] (edge/wing size), Field[4] (wing size), and Mesh.Smoothing/OptimizeThreshold.
        if (geoDiffs.Count != 3)
            throw new InvalidOperationException($"Expected exactly 3 differing lines in wing.geo between G1 and G2 (Field[2], Field[4], Mesh options), got {geoDiffs.Count}.");

        if (!geoDiffs[0].LineA.Contains("Field[2] = Threshold;", StringComparison.Ordinal) ||
            !geoDiffs[1].LineA.Contains("Field[4] = Threshold;", StringComparison.Ordinal) ||
            !geoDiffs[2].LineA.Contains("Mesh.Smoothing = 1;", StringComparison.Ordinal) ||
            !geoDiffs[2].LineB.Contains("Mesh.Smoothing = 5;", StringComparison.Ordinal) ||
            !geoDiffs[2].LineA.Contains("Mesh.OptimizeThreshold = 0.3;", StringComparison.Ordinal) ||
            !geoDiffs[2].LineB.Contains("Mesh.OptimizeThreshold = 0.5;", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("G1 vs G2 wing.geo diffs do not match the protocol (Field[2], Field[4], Smoothing 1->5, OptimizeThreshold 0.3->0.5).");
        }

        // Verify Extrude Layers line (20 layers, 5 um first layer, 1.18 ratio) is identical between G1 and G2.
        string ext1 = ExtractSingleLine(d1, "ext[] = Extrude{");
        string ext2 = ExtractSingleLine(d2, "ext[] = Extrude{");
        if (!string.Equals(ext1, ext2, StringComparison.Ordinal))
            throw new InvalidOperationException("G1 and G2 must have identical Extrude layer stack.");

        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(g1);
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(g2);
        return lines;

        static string ExtractSingleLine(string text, string prefix) =>
            text.Split('\n').Single(l => l.StartsWith(prefix, StringComparison.Ordinal));
    }

    /// <summary>
    /// Tokenized OpenFOAM polyMesh/boundary parser: strips comments, parses FoamFile header, declared patch count N,
    /// and the N patch entries inside ( ... ) regardless of indentation, spacing, or quoted patch names.
    /// </summary>
    internal static IReadOnlyList<OpenFoamBoundaryPatch> ParseOpenFoamBoundary(string boundaryText, string label)
    {
        var tokens = TokenizeFoam(boundaryText, label);
        int pos = 0;

        // Skip optional FoamFile { ... } header.
        if (pos < tokens.Count && string.Equals(tokens[pos], "FoamFile", StringComparison.Ordinal))
        {
            pos++;
            if (pos >= tokens.Count || tokens[pos] != "{")
                throw new InvalidOperationException($"{label}: expected '{{' after FoamFile.");
            SkipBlock(tokens, ref pos, label);
        }

        if (pos >= tokens.Count || !int.TryParse(tokens[pos], NumberStyles.None, CultureInfo.InvariantCulture, out int declaredCount) || declaredCount < 0)
            throw new InvalidOperationException($"{label}: expected non-negative patch count, got '{(pos < tokens.Count ? tokens[pos] : "<EOF>")}'.");
        pos++;

        if (pos >= tokens.Count || tokens[pos] != "(")
            throw new InvalidOperationException($"{label}: expected '(' after patch count {declaredCount}.");
        pos++;

        var patches = new List<OpenFoamBoundaryPatch>(declaredCount);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (pos < tokens.Count && tokens[pos] != ")")
        {
            string rawName = tokens[pos++];
            string name = Unquote(rawName);
            if (string.IsNullOrWhiteSpace(name) || name is "{" or "}" or "(" or ")" or ";")
                throw new InvalidOperationException($"{label}: invalid patch name token '{rawName}'.");
            if (!seen.Add(name))
                throw new InvalidOperationException($"{label}: duplicate patch '{name}'.");

            if (pos >= tokens.Count || tokens[pos] != "{")
                throw new InvalidOperationException($"{label}: expected '{{' after patch '{name}'.");
            pos++;

            string? type = null, physType = null;
            int? nFaces = null, startFace = null;

            while (pos < tokens.Count && tokens[pos] != "}")
            {
                string key = tokens[pos++];
                var vals = new List<string>();
                int depth = 0;
                while (pos < tokens.Count)
                {
                    string v = tokens[pos++];
                    if (v == "(") depth++;
                    else if (v == ")") depth--;
                    else if (v == ";" && depth == 0) break;
                    else if (v == "{" && depth == 0)
                    {
                        SkipBlockBody(tokens, ref pos, label);
                        vals.Add("{...}");
                        break;
                    }
                    vals.Add(v);
                }
                if (vals.Count == 0)
                    throw new InvalidOperationException($"{label}: empty value for '{key}' in patch '{name}'.");

                if (string.Equals(key, "type", StringComparison.Ordinal))
                    type = Unquote(vals[0]);
                else if (string.Equals(key, "physicalType", StringComparison.Ordinal))
                    physType = Unquote(vals[0]);
                else if (string.Equals(key, "nFaces", StringComparison.Ordinal))
                {
                    if (!int.TryParse(vals[0], NumberStyles.None, CultureInfo.InvariantCulture, out int nf))
                        throw new InvalidOperationException($"{label}: invalid nFaces '{vals[0]}' in patch '{name}'.");
                    nFaces = nf;
                }
                else if (string.Equals(key, "startFace", StringComparison.Ordinal))
                {
                    if (!int.TryParse(vals[0], NumberStyles.None, CultureInfo.InvariantCulture, out int sf))
                        throw new InvalidOperationException($"{label}: invalid startFace '{vals[0]}' in patch '{name}'.");
                    startFace = sf;
                }
            }

            if (pos >= tokens.Count || tokens[pos] != "}")
                throw new InvalidOperationException($"{label}: unclosed '{{' in patch '{name}'.");
            pos++;

            if (type is null || nFaces is null || startFace is null)
                throw new InvalidOperationException($"{label}: patch '{name}' missing required type/nFaces/startFace.");

            patches.Add(new OpenFoamBoundaryPatch(name, type, physType, nFaces.Value, startFace.Value));
        }

        if (pos >= tokens.Count || tokens[pos] != ")")
            throw new InvalidOperationException($"{label}: missing closing ')' in boundary list.");
        pos++;
        if (pos != tokens.Count)
            throw new InvalidOperationException($"{label}: unexpected trailing token '{tokens[pos]}'.");

        if (patches.Count != declaredCount)
            throw new InvalidOperationException($"{label}: declared {declaredCount} patches but parsed {patches.Count}.");

        return patches;

        static string Unquote(string s) => s.Length >= 2 && s[0] == '"' && s[^1] == '"' ? s[1..^1] : s;

        static void SkipBlock(List<string> toks, ref int p, string lbl)
        {
            p++; // skip '{'
            SkipBlockBody(toks, ref p, lbl);
        }

        static void SkipBlockBody(List<string> toks, ref int p, string lbl)
        {
            int depth = 1;
            while (p < toks.Count && depth > 0)
            {
                if (toks[p] == "{") depth++;
                else if (toks[p] == "}") depth--;
                p++;
            }
            if (depth != 0) throw new InvalidOperationException($"{lbl}: unclosed '{{' block.");
        }
    }

    internal static IReadOnlyList<OpenFoamBoundaryPatch> VerifyOpenFoamBoundaryText(
        string boundaryText, bool requireTypedGmshPatches, string label)
    {
        var patches = ParseOpenFoamBoundary(boundaryText, label);
        var byName = patches.ToDictionary(p => p.Name, StringComparer.Ordinal);
        string[] required = ["wing", "symmetry", "farfield"];

        foreach (string req in required)
        {
            if (!byName.TryGetValue(req, out var p))
                throw new InvalidOperationException($"{label}: missing required patch '{req}' (found: {string.Join(", ", byName.Keys)}).");
            if (p.NFaces <= 0)
                throw new InvalidOperationException($"{label}: patch '{req}' has nFaces={p.NFaces} (expected > 0).");
            if (p.StartFace < 0)
                throw new InvalidOperationException($"{label}: patch '{req}' has negative startFace={p.StartFace}.");
        }

        var extra = patches.Where(p => !required.Contains(p.Name, StringComparer.Ordinal)).Select(p => $"{p.Name}(nFaces={p.NFaces})").ToArray();
        if (extra.Length > 0)
            throw new InvalidOperationException($"{label}: unexpected extra patch(es) in boundary (e.g. unmatched faces): {string.Join(", ", extra)}.");

        if (requireTypedGmshPatches)
        {
            CheckType(byName["wing"], "wall", label);
            CheckType(byName["symmetry"], "symmetry", label);
            CheckType(byName["farfield"], "patch", label);
        }

        return patches;

        static void CheckType(OpenFoamBoundaryPatch p, string expected, string lbl)
        {
            if (!string.Equals(p.Type, expected, StringComparison.Ordinal))
                throw new InvalidOperationException($"{lbl}: patch '{p.Name}' has type '{p.Type}', expected '{expected}'.");
        }
    }

    public static IReadOnlyList<OpenFoamBoundaryPatch> VerifyOpenFoamBoundaryFile(string caseDir, bool requireTypedGmshPatches)
    {
        string boundaryPath = Path.Combine(caseDir, "constant", "polyMesh", "boundary");
        if (!File.Exists(boundaryPath))
            throw new InvalidOperationException($"Missing boundary file at '{boundaryPath}'.");
        string text = BluntSurface.ReadAllTextShared(boundaryPath);
        var patches = VerifyOpenFoamBoundaryText(text, requireTypedGmshPatches, boundaryPath);
        Console.WriteLine("Parsed boundary OK: " + string.Join(", ", patches.Select(p => $"{p.Name}({p.Type}, nFaces={p.NFaces}, startFace={p.StartFace})")));
        return patches;
    }

    /// <summary>
    /// Parses constant/polyMesh/boundary with the tokenized OpenFOAM parser (no indent regex), sets wing=wall,
    /// symmetry=symmetry, farfield=patch, re-verifies the written file, and saves a copy in meta/boundary.txt.
    /// </summary>
    public static void FixAndVerifyGmshBoundary(string caseDir)
    {
        string boundaryPath = Path.Combine(caseDir, "constant", "polyMesh", "boundary");
        if (!File.Exists(boundaryPath))
            throw new InvalidOperationException($"Missing boundary file at '{boundaryPath}'.");

        string raw = BluntSurface.ReadAllTextShared(boundaryPath);
        var parsed = VerifyOpenFoamBoundaryText(raw, requireTypedGmshPatches: false, boundaryPath);

        var targetTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["wing"] = "wall",
            ["symmetry"] = "symmetry",
            ["farfield"] = "patch"
        };

        var sb = new StringBuilder(1024);
        sb.Append("FoamFile\n{\n    version     2.0;\n    format      ascii;\n    class       polyBoundaryMesh;\n    location    \"constant/polyMesh\";\n    object      boundary;\n}\n\n");
        sb.Append(parsed.Count.ToString(CultureInfo.InvariantCulture)).Append("\n(\n");
        foreach (var p in parsed)
        {
            string t = targetTypes[p.Name];
            sb.Append("    ").Append(p.Name).Append("\n    {\n")
              .Append("        type            ").Append(t).Append(";\n")
              .Append("        physicalType    ").Append(t).Append(";\n")
              .Append("        nFaces          ").Append(p.NFaces.ToString(CultureInfo.InvariantCulture)).Append(";\n")
              .Append("        startFace       ").Append(p.StartFace.ToString(CultureInfo.InvariantCulture)).Append(";\n")
              .Append("    }\n");
        }
        sb.Append(")\n");

        string updated = sb.ToString();
        var verified = VerifyOpenFoamBoundaryText(updated, requireTypedGmshPatches: true, boundaryPath + " (rewritten)");
        File.WriteAllBytes(boundaryPath, Encoding.UTF8.GetBytes(updated));

        string metaDir = Path.Combine(caseDir, "meta");
        Directory.CreateDirectory(metaDir);
        File.WriteAllBytes(Path.Combine(metaDir, "boundary.txt"), Encoding.UTF8.GetBytes(updated));

        Console.WriteLine("Fixed and verified Gmsh boundary: " + string.Join(", ", verified.Select(p => $"{p.Name}({p.Type}, nFaces={p.NFaces}, startFace={p.StartFace})")));
    }

    private static List<string> TokenizeFoam(string text, string label)
    {
        var tokens = new List<string>();
        int i = 0, n = text.Length;
        while (i < n)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '/' && i + 1 < n && text[i + 1] == '/') { i += 2; while (i < n && text[i] != '\n') i++; continue; }
            if (c == '/' && i + 1 < n && text[i + 1] == '*') { i += 2; while (i + 1 < n && !(text[i] == '*' && text[i + 1] == '/')) i++; i = Math.Min(n, i + 2); continue; }
            if (c is '{' or '}' or ';' or '(' or ')') { tokens.Add(c.ToString()); i++; continue; }
            if (c == '"')
            {
                int start = i++;
                while (i < n && text[i] != '"') i += (text[i] == '\\' && i + 1 < n) ? 2 : 1;
                if (i >= n) throw new InvalidOperationException($"{label}: unterminated string literal.");
                tokens.Add(text[start..++i]);
                continue;
            }
            int st = i;
            while (i < n && !char.IsWhiteSpace(text[i]) && text[i] is not ('{' or '}' or ';' or '(' or ')' or '"'))
            {
                if (text[i] == '/' && i + 1 < n && (text[i + 1] == '/' || text[i + 1] == '*')) break;
                i++;
            }
            tokens.Add(text[st..i]);
        }
        return tokens;
    }

    private static (string AsciiStl, double AreaM2) BuildDryReplayBluntWingStl()
    {
        // Miniature smooth blunt-TE wing: 20 mm chord, 30 mm span, 1.072 mm blunt TE base, flat tip cap, root cap dropped.
        const int nc = 21, ny = 9;
        const double chord = 20.0, span = 30.0;
        var xs = new double[nc];
        var zu = new double[nc];
        for (int j = 0; j < nc; j++)
        {
            double xi = 0.5 * (1.0 - Math.Cos(Math.PI * j / (nc - 1)));
            xs[j] = chord * xi;
            zu[j] = j == 0 ? 0.0 : 10.0 * (0.2969 * Math.Sqrt(xi) - 0.1260 * xi - 0.3516 * xi * xi + 0.2843 * xi * xi * xi - 0.05 * xi * xi * xi * xi);
        }
        var ys = new double[ny];
        for (int i = 0; i < ny; i++) ys[i] = span * i / (ny - 1);

        var upper = new List<((double X, double Y, double Z) A, (double X, double Y, double Z) B, (double X, double Y, double Z) C)>();
        var lower = new List<((double X, double Y, double Z) A, (double X, double Y, double Z) B, (double X, double Y, double Z) C)>();
        var tebase = new List<((double X, double Y, double Z) A, (double X, double Y, double Z) B, (double X, double Y, double Z) C)>();
        var tip = new List<((double X, double Y, double Z) A, (double X, double Y, double Z) B, (double X, double Y, double Z) C)>();

        for (int i = 0; i < ny - 1; i++)
        {
            double y0 = ys[i], y1 = ys[i + 1];
            for (int j = 0; j < nc - 1; j++)
            {
                var ua = (xs[j], y0, zu[j]); var ub = (xs[j + 1], y0, zu[j + 1]);
                var uc = (xs[j + 1], y1, zu[j + 1]); var ud = (xs[j], y1, zu[j]);
                upper.Add((ua, ub, uc)); upper.Add((ua, uc, ud));

                var la = (xs[j], y0, -zu[j]); var lb = (xs[j + 1], y0, -zu[j + 1]);
                var lc = (xs[j + 1], y1, -zu[j + 1]); var ld = (xs[j], y1, -zu[j]);
                lower.Add((la, lc, lb)); lower.Add((la, ld, lc));
            }
            var u0 = (xs[^1], y0, zu[^1]); var u1 = (xs[^1], y1, zu[^1]);
            var l0 = (xs[^1], y0, -zu[^1]); var l1 = (xs[^1], y1, -zu[^1]);
            tebase.Add((u0, l0, l1)); tebase.Add((u0, l1, u1));
        }

        for (int j = 0; j < nc - 1; j++)
        {
            var a = (xs[j], span, zu[j]); var b = (xs[j + 1], span, zu[j + 1]);
            var c = (xs[j + 1], span, -zu[j + 1]); var d = (xs[j], span, -zu[j]);
            if (j > 0) tip.Add((a, c, d));
            tip.Add((a, b, c));
        }

        double areaMm2 = 0.0;
        var sb = new StringBuilder(64_000);
        void AppendSolid(string name, List<((double X, double Y, double Z) A, (double X, double Y, double Z) B, (double X, double Y, double Z) C)> tris)
        {
            sb.Append("solid ").Append(name).Append('\n');
            foreach (var (a, b, c) in tris)
            {
                double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z;
                double wx = c.X - a.X, wy = c.Y - a.Y, wz = c.Z - a.Z;
                double cx = uy * wz - uz * wy, cy = uz * wx - ux * wz, cz = ux * wy - uy * wx;
                areaMm2 += 0.5 * Math.Sqrt(cx * cx + cy * cy + cz * cz);
                sb.Append("facet normal 0 0 0\nouter loop\n");
                foreach (var p in (ReadOnlySpan<(double X, double Y, double Z)>)[a, b, c])
                    sb.Append("vertex ")
                      .Append(p.X.ToString("R", CultureInfo.InvariantCulture)).Append(' ')
                      .Append(p.Y.ToString("R", CultureInfo.InvariantCulture)).Append(' ')
                      .Append(p.Z.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
                sb.Append("endloop\nendfacet\n");
            }
            sb.Append("endsolid ").Append(name).Append('\n');
        }

        AppendSolid("upper", upper);
        AppendSolid("lower", lower);
        AppendSolid("tebase", tebase);
        AppendSolid("tip", tip);

        return (sb.ToString(), areaMm2 * 1e-6);
    }
}

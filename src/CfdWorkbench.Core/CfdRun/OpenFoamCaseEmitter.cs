using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// Pure deterministic OpenFOAM ESI v2512 case emitter (docs/design/cfd-run-pipeline.md §4.2, C2, M4).
/// Strictly honors cases/tools/foam-dict-lint.py 25-entry TYPES_ALLOWED, LIBS_ALLOWED, runTimeModifiable false,
/// and cfdw-manifest.json. M1 allowSystemOperations 0 lives strictly in SolverLauncher HOME controlDict.
/// </summary>
public static class OpenFoamCaseEmitter
{
    /// <summary>
    /// Part of the run key: bump it when the emitted text changes, so two runs under different stop rules or solver settings never
    /// share a key (FR-076). 1: no revision in the key; the text changed under it with FR-066 and FR-075. 2: until the
    /// structured wing's non-orthogonal correction lost its cap (FR-077). 3: today's text. A check pins the text to the revision.
    /// </summary>
    public const int Revision = 3;

    public const int SpaldingRevision = 4;

    public static int EffectiveRevision(WallTreatmentKind wallTreatment) =>
        wallTreatment == WallTreatmentKind.SpaldingAllYPlus ? SpaldingRevision : Revision;

    public static readonly IReadOnlySet<string> TypesAllowed = new HashSet<string>(StringComparer.Ordinal)
    {
        "forceCoeffs", "solverInfo", "yPlus", "surfaces", "wallShearStress",
        "runTimeControl", "equationInitialResidual", "average",
        "patch", "wall", "empty", "symmetryPlane", "freestreamVelocity",
        "freestreamPressure", "noSlip", "zeroGradient", "inletOutlet", "fixedValue",
        "calculated", "triSurfaceMesh", "box", "cellSet", "hePsiThermo", "symmetry",
        "nutUSpaldingWallFunction"
    };

    public static readonly IReadOnlySet<string> LibsAllowed = new HashSet<string>(StringComparer.Ordinal)
    {
        "forces", "utilityFunctionObjects", "fieldFunctionObjects", "sampling"
    };

    private static readonly string[] RefusedWords =
        ["systemCall", "InfoSwitches", "OptimisationSwitches", "DebugSwitches", "DimensionSets"];

    private static readonly Regex TokenRegex = new(
        @"""(?:[^""\\]|\\.)*""|/\*.*?\*/|//[^\n]*|#\{|#\}|#[A-Za-z_]*|[A-Za-z_][\w.:<>,|*+-]*|-?[\d.][\w.+-]*|\S",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>Emits a complete deterministic OpenFOAM ESI v2512 case file map (LF endings, invariant-culture G17).</summary>
    public static IReadOnlyDictionary<string, string> EmitCaseFiles(TypedCaseModel model, bool startFromLatestTime = false)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.ValidateInputs();

        if (model.WallTreatment == WallTreatmentKind.WallFunction)
        {
            throw new ContractError("CFD-UNSUPPORTED-BC",
                "OpenFOAM Wave 10 cases emit wall-resolved BCs only (wall-function BC types are outside foam-dict-lint TYPES_ALLOWED).");
        }
        if (model.WallTreatment == WallTreatmentKind.SpaldingAllYPlus &&
            model.TurbulenceModel != TurbulenceModelKind.SpalartAllmaras)
        {
            throw new ContractError("CFD-UNSUPPORTED-BC",
                "OpenFOAM SpaldingAllYPlus wall treatment requires SpalartAllmaras turbulence (Ruling 358 §5).");
        }

        var uInf = model.InflowVelocity();
        var liftDir = model.LiftDirection();
        var dragDir = model.DragDirection();
        var dom = model.EffectiveDomain;
        var mesh = model.EffectiveMesh;

        double cRef = model.Reference.CRef;
        double bRef = model.Reference.BRef;
        var (xMin, xMax, yMax, zMin, zMax) = DomainBox(model);
        double yMin = 0.0; // Symmetry plane at root y = 0

        double refBoxMinX = model.Bounds.MinX - 1.5 * cRef;
        double refBoxMaxX = model.Bounds.MaxX + 4.0 * cRef;
        double refBoxMaxY = Math.Max(model.Bounds.MaxY, bRef * 0.5) + 1.0 * cRef;
        double refBoxMinZ = model.Bounds.MinZ - 1.5 * cRef;
        double refBoxMaxZ = model.Bounds.MaxZ + 1.5 * cRef;

        int nx = Math.Max(12, (int)Math.Round((xMax - xMin) / (mesh.BaseCellSizeMeters * 4.0)));
        int ny = Math.Max(6, (int)Math.Round((yMax - yMin) / (mesh.BaseCellSizeMeters * 4.0)));
        int nz = Math.Max(10, (int)Math.Round((zMax - zMin) / (mesh.BaseCellSizeMeters * 4.0)));

        double nuTildaInf = model.ViscosityRatio * model.Water.Nu;
        double kInf = 1.5 * Math.Pow(model.Op.Speed * model.TurbulenceIntensity, 2.0);
        double omegaInf = kInf / (model.ViscosityRatio * model.Water.Nu);

        string startFrom = startFromLatestTime ? "latestTime" : "startTime";
        string rasModel = model.TurbulenceModel == TurbulenceModelKind.KOmegaSst ? "kOmegaSST" : "SpalartAllmaras";
        string turbSolverFields = model.TurbulenceModel == TurbulenceModelKind.KOmegaSst ? "(U p k omega)" : "(U p nuTilda)";

        var files = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["system/controlDict"] = BuildControlDict(model, startFrom, liftDir, dragDir, turbSolverFields),
            ["system/fvSchemes"] = BuildFvSchemes(model.TurbulenceModel, model.EffectiveMesh.Mesher),
            ["system/fvSolution"] = BuildFvSolution(model.TurbulenceModel),
            ["constant/transportProperties"] = BuildTransportProperties(model.Water.Nu),
            ["constant/turbulenceProperties"] = BuildTurbulenceProperties(rasModel),
            ["0/U"] = BuildVelocityField(uInf),
            ["0/p"] = BuildPressureField(),
            ["0/nut"] = BuildNutField(model.WallTreatment, includeTipCap: model.Section is null)
        };

        if (model.Section is not null)
        {
            // The 2D-section case (Ruling 317): a C-grid around the .dat section, one cell deep, front and back empty.
            files["system/blockMeshDict"] = SectionCase.BuildBlockMeshDict(model);
        }
        else if (mesh.Mesher == MeshGenerator.Gmsh)
        {
            // Gmsh meshes the staged three-solid wing surface (GmshCase); gmshToFoam writes the polyMesh. No background block mesh.
            files[GmshCase.GeoPath] = GmshCase.BuildGeo(model);
        }
        else if (mesh.Mesher == MeshGenerator.CfMesh)
        {
            // cfMesh meshes the closed domain surface the pipeline stages (CfMeshSurface); no background block mesh.
            files[CfMeshDictPath] = BuildCfMeshDict(mesh, refBoxMinX, refBoxMaxX, refBoxMaxY, refBoxMinZ, refBoxMaxZ);
        }
        else if (StructuredCase.Meshes(mesh.Mesher))
        {
            // The product's own wing mesh (FR-057, FR-376): the mesh step builds it from the staged .foil and this dictionary;
            // no mesher app runs. The solve is parallel.
            files[StructuredCase.DictPath] = StructuredCase.BuildDict(model);
            files[StructuredCase.DecomposeParDictPath] = StructuredCase.BuildDecomposeParDict();
        }
        else
        {
            files["system/blockMeshDict"] = BuildBlockMeshDict(xMin, xMax, yMin, yMax, zMin, zMax, nx, ny, nz);
            files["system/snappyHexMeshDict"] = BuildSnappyHexMeshDict(mesh, xMin, refBoxMinX, refBoxMaxX, refBoxMaxY, refBoxMinZ, refBoxMaxZ);
        }

        if (model.TurbulenceModel == TurbulenceModelKind.KOmegaSst)
        {
            files["0/k"] = BuildScalarTurbField("k", "[0 2 -2 0 0 0 0]", kInf, wallValue: 1e-10);
            files["0/omega"] = BuildScalarTurbField("omega", "[0 0 -1 0 0 0 0]", omegaInf, wallValue: Math.Max(omegaInf * 100.0, 1.0));
        }
        else
        {
            files["0/nuTilda"] = BuildScalarTurbField("nuTilda", "[0 2 -1 0 0 0 0]", nuTildaInf, wallValue: 0.0);
        }

        // Write cfdw-manifest.json listing every emitted file in deterministic sorted order.
        var manifestKeys = files.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        var sb = new StringBuilder("[\n");
        for (int i = 0; i < manifestKeys.Length; i++)
        {
            sb.Append("  \"").Append(manifestKeys[i]).Append('"');
            if (i + 1 < manifestKeys.Length) sb.Append(',');
            sb.Append('\n');
        }
        sb.Append("]\n");
        files["cfdw-manifest.json"] = sb.ToString();

        ValidateNoUnsafeTokens(files);
        if (model.Section is not null)
        {
            // 2D: the front and back faces are empty; there is no symmetry plane.
            foreach (string key in files.Keys.Where(k => k.StartsWith("0/", StringComparison.Ordinal)).ToArray())
                files[key] = files[key].Replace(SymmetryPlaneField, EmptyFrontAndBackField, StringComparison.Ordinal);
        }
        else if (mesh.Mesher is MeshGenerator.CfMesh or MeshGenerator.Gmsh)
        {
            // cfMesh leaves the y = 0 plane flat to about 1e-11 m, but symmetryPlane demands one normal to SMALL (run
            // ba021284 refused it); the generic symmetry constraint applies the same mirror condition per face.
            foreach (string key in files.Keys.Where(k => k.StartsWith("0/", StringComparison.Ordinal)).ToArray())
                files[key] = files[key].Replace("type            symmetryPlane;", "type            symmetry;", StringComparison.Ordinal);
        }
        return files;
    }

    private const string SymmetryPlaneField = "    symmetry\n    {\n        type            symmetryPlane;\n    }\n";
    private const string EmptyFrontAndBackField = "    frontAndBack\n    {\n        type            empty;\n    }\n";

    /// <summary>Where the cfMesh dictionary goes, and the closed domain surface it meshes (staged by the pipeline).</summary>
    public const string CfMeshDictPath = "system/meshDict";
    public const string CfMeshSurfacePath = "constant/triSurface/domain.stl";
    public const string CfMeshFeatureSurfacePath = "constant/triSurface/domain.fms";

    /// <summary>The fluid domain box (the symmetry plane is y = 0): extents from the wing bounds and the domain in chords.</summary>
    public static (double XMin, double XMax, double YMax, double ZMin, double ZMax) DomainBox(TypedCaseModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var dom = model.EffectiveDomain;
        double cRef = model.Reference.CRef;
        double bRef = model.Reference.BRef;
        return (
            model.Bounds.MinX - dom.UpstreamChords * cRef,
            model.Bounds.MaxX + dom.DownstreamChords * cRef,
            Math.Max(model.Bounds.MaxY, bRef * 0.5) + dom.LateralHalfSpans * (bRef * 0.5),
            model.Bounds.MinZ - dom.VerticalChords * cRef,
            model.Bounds.MaxZ + dom.VerticalChords * cRef);
    }

    /// <summary>
    /// cfMesh cartesianMesh (Ruling 315 route e): far-field cells of BaseCellSizeMeters, wing cells halved RefinementLevel
    /// times, a refinement box around the wing and wake three levels coarser, and SurfaceLayers boundary layers on the wing
    /// whose first layer is capped at twice the first-cell-centre height. Feature edges come from the .fms surface that
    /// surfaceFeatureEdges writes, so the sharp trailing edge is kept.
    /// </summary>
    private static string BuildCfMeshDict(MeshSettings mesh, double minX, double maxX, double maxY, double minZ, double maxZ)
    {
        int lvl = Math.Max(1, mesh.RefinementLevel);
        double wingCell = mesh.BaseCellSizeMeters / Math.Pow(2, lvl);
        double boxCell = mesh.BaseCellSizeMeters / Math.Pow(2, Math.Max(1, lvl - 3));
        string I(int v) => v.ToString(CultureInfo.InvariantCulture);
        return
            Header("dictionary", "meshDict") +
            $"surfaceFile \"{CfMeshFeatureSurfacePath}\";\n\n" +
            $"maxCellSize {F(mesh.BaseCellSizeMeters)};\n\n" +
            "localRefinement\n{\n" +
            $"    wing\n    {{\n        cellSize {F(wingCell)};\n    }}\n" +
            "}\n\n" +
            "objectRefinements\n{\n" +
            "    wake\n    {\n        type box;\n" +
            $"        cellSize {F(boxCell)};\n" +
            $"        centre ({F(0.5 * (minX + maxX))} {F(0.5 * maxY)} {F(0.5 * (minZ + maxZ))});\n" +
            $"        lengthX {F(maxX - minX)};\n        lengthY {F(maxY)};\n        lengthZ {F(maxZ - minZ)};\n" +
            "    }\n}\n\n" +
            "boundaryLayers\n{\n" +
            "    patchBoundaryLayers\n    {\n" +
            "        wing\n        {\n" +
            $"            nLayers {I(mesh.SurfaceLayers)};\n" +
            $"            thicknessRatio {F(mesh.ExpansionRatio)};\n" +
            $"            maxFirstLayerThickness {F(mesh.FirstLayerHeightMeters * 2.0)};\n" +
            "            allowDiscontinuity 0;\n" +
            "        }\n    }\n" +
            "    untangleLayers 1;\n" +
            "    optimiseLayer 1;\n" +
            "    optimisationParameters\n    {\n" +
            "        nSmoothNormals 5;\n        maxNumIterations 10;\n        featureSizeFactor 0.3;\n" +
            "        reCalculateNormals 1;\n        relThicknessTol 0.1;\n    }\n" +
            "}\n\n" +
            "renameBoundary\n{\n" +
            "    newPatchNames\n    {\n" +
            "        wing\n        {\n            newName wing;\n            type wall;\n        }\n" +
            "        symmetry\n        {\n            newName symmetry;\n            type symmetry;\n        }\n" +
            "        farfield\n        {\n            newName farfield;\n            type patch;\n        }\n" +
            "    }\n}\n";
    }

    /// <summary>Pure in-process pre-flight mirror of cases/tools/foam-dict-lint.py (M4).</summary>
    public static void ValidateNoUnsafeTokens(IReadOnlyDictionary<string, string> files)
    {
        Guard.Require(files.ContainsKey("cfdw-manifest.json"), "CFD-LINT-REFUSED");
        bool sawRunTimeModifiableFalse = false;

        foreach (var (rel, text) in files)
        {
            if (rel == "cfdw-manifest.json") continue;
            // The .geo is read by Gmsh, not OpenFOAM: it has its own allow-list lint (ADR-0014 security note).
            if (rel == GmshCase.GeoPath) { GmshCase.ValidateGeo(text); continue; }
            var toks = new List<string>();
            foreach (Match m in TokenRegex.Matches(text))
            {
                string t = m.Value;
                if (t.StartsWith("//", StringComparison.Ordinal) || t.StartsWith("/*", StringComparison.Ordinal))
                    continue;
                toks.Add(t);
            }

            string prev = ";";
            for (int i = 0; i < toks.Count; i++)
            {
                string t = toks[i];
                if (t.StartsWith('#'))
                    throw new ContractError("CFD-LINT-REFUSED", $"{rel}: '#' directive '{t}' is refused.");
                if (t.StartsWith('"'))
                {
                    if (prev is "{" or ";" or "}")
                        throw new ContractError("CFD-LINT-REFUSED", $"{rel}: quoted keyword {t} is refused.");
                    string inner = t.Trim('"');
                    if (inner.StartsWith('/') || inner.StartsWith('~') || inner.Contains('$') || inner.Contains("..", StringComparison.Ordinal))
                        throw new ContractError("CFD-LINT-REFUSED", $"{rel}: unsafe string path {t}.");
                }
                else if (t is "$" or "~" or "/")
                {
                    throw new ContractError("CFD-LINT-REFUSED", $"{rel}: '{t}' outside a string is refused.");
                }
                else if (char.IsLetter(t[0]) || t[0] == '_')
                {
                    if (t.Contains("coded", StringComparison.OrdinalIgnoreCase))
                        throw new ContractError("CFD-LINT-REFUSED", $"{rel}: coded keyword '{t}' is refused.");
                    if (Regex.IsMatch(t, @"Libs(\W|$)", RegexOptions.CultureInvariant) ||
                        RefusedWords.Any(w => t.Contains(w, StringComparison.Ordinal)))
                        throw new ContractError("CFD-LINT-REFUSED", $"{rel}: refused keyword '{t}'.");
                    if (t == "type" && prev is "{" or ";" or "}")
                    {
                        string v = i + 1 < toks.Count ? toks[i + 1] : "";
                        if (!TypesAllowed.Contains(v))
                            throw new ContractError("CFD-LINT-REFUSED", $"{rel}: type '{v}' is outside TYPES_ALLOWED.");
                    }
                    else if (t == "libs" && prev is "{" or ";" or "}")
                    {
                        if (i + 1 >= toks.Count || toks[i + 1] != "(")
                            throw new ContractError("CFD-LINT-REFUSED", $"{rel}: libs not followed by '('.");
                        int j = i + 2;
                        int count = 0;
                        while (j < toks.Count && toks[j] != ")")
                        {
                            string lib = toks[j];
                            if (lib.StartsWith('"') || !LibsAllowed.Contains(lib))
                                throw new ContractError("CFD-LINT-REFUSED", $"{rel}: disallowed lib '{lib}'.");
                            count++;
                            j++;
                        }
                        if (count == 0 || j >= toks.Count)
                            throw new ContractError("CFD-LINT-REFUSED", $"{rel}: empty or unterminated libs list.");
                        i = j;
                    }
                    else if (t == "runTimeModifiable" && prev is "{" or ";" or "}")
                    {
                        string v = i + 1 < toks.Count ? toks[i + 1] : "";
                        if (v is not ("false" or "no" or "off"))
                            throw new ContractError("CFD-LINT-REFUSED", $"{rel}: runTimeModifiable must be false.");
                        if (rel == "system/controlDict") sawRunTimeModifiableFalse = true;
                    }
                }
                prev = toks[i];
            }
        }

        if (!sawRunTimeModifiableFalse)
            throw new ContractError("CFD-LINT-REFUSED", "system/controlDict: runTimeModifiable false is required.");
    }

    /// <summary>
    /// How often a time is written (FR-114): about a quarter of the run and never under 50, but always a divisor of the iteration cap,
    /// so the last iteration is a write time. simpleFoam does not write at endTime on its own, and a run capped between two write
    /// times left reconstructPar no time to find.
    /// </summary>
    internal static int WriteInterval(int maxIterations)
    {
        int target = Math.Max(50, maxIterations / 4);
        for (int interval = target; interval < maxIterations; interval++)
            if (maxIterations % interval == 0) return interval;
        return maxIterations;
    }

    private static string BuildControlDict(TypedCaseModel model, string startFrom, Vector3D liftDir, Vector3D dragDir, string solverFields)
    {
        int writeInterval = WriteInterval(model.MaxIterations);
        return
            Header("dictionary", "controlDict") +
            "application     simpleFoam;\n" +
            $"startFrom       {startFrom};\n" +
            "startTime       0;\n" +
            "stopAt          endTime;\n" +
            $"endTime         {model.MaxIterations.ToString(CultureInfo.InvariantCulture)};\n" +
            "deltaT          1;\n" +
            "writeControl    timeStep;\n" +
            $"writeInterval   {writeInterval.ToString(CultureInfo.InvariantCulture)};\n" +
            "purgeWrite      2;\n" +
            "writeFormat     ascii;\n" +
            "writePrecision  8;\n" +
            "writeCompression off;\n" +
            "timeFormat      general;\n" +
            "timePrecision   6;\n" +
            "runTimeModifiable false;\n\n" +
            "functions\n{\n" +
            "    forceCoeffs\n    {\n" +
            "        type            forceCoeffs;\n" +
            "        libs            (forces);\n" +
            "        writeControl    timeStep;\n" +
            "        writeInterval   1;\n" +
            "        patches         (wing);\n" +
            "        rho             rhoInf;\n" +
            $"        rhoInf          {F(model.Water.Rho)};\n" +
            "        CofR            (0 0 0);\n" +
            $"        liftDir         ({F(liftDir.X)} {F(liftDir.Y)} {F(liftDir.Z)});\n" +
            $"        dragDir         ({F(dragDir.X)} {F(dragDir.Y)} {F(dragDir.Z)});\n" +
            "        pitchAxis       (0 1 0);\n" +
            $"        magUInf         {F(model.Op.Speed)};\n" +
            $"        lRef            {F(model.Reference.CRef)};\n" +
            $"        Aref            {F(model.ForceReferenceArea)};\n" +
            "    }\n\n" +
            "    solverInfo\n    {\n" +
            "        type            solverInfo;\n" +
            "        libs            (utilityFunctionObjects);\n" +
            "        writeControl    timeStep;\n" +
            "        writeInterval   1;\n" +
            $"        fields          {solverFields};\n" +
            "    }\n\n" +
            "    yPlus\n    {\n" +
            "        type            yPlus;\n" +
            "        libs            (fieldFunctionObjects);\n" +
            "        writeControl    writeTime;\n" +
            "        patches         (wing);\n" +
            "    }\n\n" +
            "    wallShearStress\n    {\n" +
            "        type            wallShearStress;\n" +
            "        libs            (fieldFunctionObjects);\n" +
            "        writeControl    writeTime;\n" +
            "        patches         (wing);\n" +
            "    }\n\n" +
            "    wingSurface\n    {\n" +
            "        type            surfaces;\n" +
            "        libs            (sampling);\n" +
            "        writeControl    writeTime;\n" +
            "        surfaceFormat   raw;\n" +
            "        fields          (p wallShearStress);\n" +
            "        interpolationScheme cellPoint;\n" +
            "        surfaces\n        {\n" +
            "            wing\n            {\n" +
            "                type        patch;\n" +
            "                patches     (wing);\n" +
            "                interpolate true;\n" +
            "            }\n" +
            "        }\n" +
            "    }\n\n" +
            // FR-069: y+ per wall face with its area vector (v2512's yPlus.dat has no p95); the yPlus object above computes the field.
            "    wingYPlus\n    {\n" +
            "        type            surfaces;\n" +
            "        libs            (sampling);\n" +
            "        writeControl    writeTime;\n" +
            "        surfaceFormat   raw;\n" +
            "        fields          (yPlus);\n" +
            "        formatOptions\n        {\n" +
            "            raw { normal yes; }\n" +
            "        }\n" +
            "        surfaces\n        {\n" +
            "            wing\n            {\n" +
            "                type        patch;\n" +
            "                patches     (wing);\n" +
            "                interpolate false;\n" +
            "                triangulate false;\n" +
            "            }\n" +
            "        }\n" +
            "    }\n\n" +
            BuildStopRule(model, solverFields) +
            "}\n";
    }

    /// <summary>Every equation's initial residual must be below this for the solve to stop (it was SIMPLE's residualControl).</summary>
    public const double StopResidual = 1e-5;

    /// <summary>
    /// The Cl and Cd stop tolerance as a share of their half-band cap (FR-075). It was 0.5, the value at which a linear drift's
    /// half-band meets the cap: replayed on the three FR-074 histories, with the residual conditions, that stops with up to 1.5 Cl
    /// caps still to come. 0.025 is the loosest share tried at which the harvester's drift check accepts every one of them where
    /// the solve stops (Cl caps 1e-3 to 1e-4; at most 0.21 cap left). The cost at the default caps is 74, 45 and 0 % more
    /// iterations, coarse to fine. Those histories are one wing at one operating point; the harvester judges every run itself.
    /// </summary>
    public const double StopToleranceShare = 0.025;

    /// <summary>
    /// The solve's stop rule, derived from the convergence criterion the harvester applies (DR-F2-1): every equation's initial
    /// residual below <see cref="StopResidual"/> AND the Cl and Cd window means settled, all in one runTimeControl group
    /// (conditions sharing a groupID are ANDed in v2512's runTimeControl::execute). SIMPLE's residualControl alone stopped the
    /// 3D wing case at iteration 453 with residuals met and Cl still rising (half-band 0.00138 over the 200-iteration window,
    /// cap 0.001): the run ended CompletedResidualNotMet. The average condition holds |window mean - current| to its
    /// tolerance, <see cref="StopToleranceShare"/> of the cap. nIterStartUp holds the judgement until the four windows the
    /// harvester's drift check reads are full (v2512's exact window has no guard of its own; the default is 10).
    /// assume: Cl and Cd do not oscillate across the window once every residual is below 1e-5 (|mean - current| can be
    /// small at a zero crossing of an oscillation wider than the cap). Confirm: the harvester's verdict on the run this
    /// rule stops. If false: the harvester's drift check, which also reads one window back, is what refuses the run. It is not
    /// a proof: a force that overshoots and then relaxes over 1500 iterations or more can still pass up to 1.3 caps out.
    /// </summary>
    private static string BuildStopRule(TypedCaseModel model, string solverFields)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("    convergence\n    {\n")
          .Append("        type            runTimeControl;\n")
          .Append("        libs            (utilityFunctionObjects);\n")
          .Append("        satisfiedAction end;\n")
          .Append("        conditions\n        {\n");
        foreach (string field in solverFields.Trim('(', ')').Split(' ', StringSplitOptions.RemoveEmptyEntries))
            sb.Append($"            {field}Residual\n            {{\n")
              .Append("                type            equationInitialResidual;\n")
              .Append($"                fields          ({field});\n")
              .Append($"                value           {R(StopResidual)};\n")
              .Append("                mode            minimum;\n")
              .Append("                groupID         1;\n")
              .Append("            }\n");
        void Average(string coefficient, double cap) =>
            sb.Append($"            {coefficient}Settled\n            {{\n")
              .Append("                type            average;\n")
              .Append("                functionObject  forceCoeffs;\n")
              .Append($"                fields          ({coefficient});\n")
              .Append($"                tolerance       {R(StopToleranceShare * cap)};\n")
              .Append($"                window          {model.AveragingWindowIterations.ToString(CultureInfo.InvariantCulture)};\n")
              .Append("                windowType      exact;\n")
              .Append($"                nIterStartUp    {(CfdRunStateMachine.DriftWindows * model.AveragingWindowIterations).ToString(CultureInfo.InvariantCulture)};\n")
              .Append("                groupID         1;\n")
              .Append("            }\n");
        Average("Cl", model.ClHalfBandCap);
        Average("Cd", model.CdHalfBandCap);
        sb.Append("        }\n    }\n");
        return sb.ToString();
    }

    private static string BuildFvSchemes(TurbulenceModelKind turb, MeshGenerator mesher)
    {
        // The cap drops part of the correction where it exceeds the orthogonal part, so it depends on the solution. On a tapered wing the
        // pressure residual stalled at 1.4e-4 with it (run 76b94d00) and reached 4e-7 without it on the same mesh (run 44bd2d67;
        // docs/proof/fr077-speed-range). The closing-tip mesh was solved without it too (docs/proof/closing-tip-mesh/first-solve). The other meshers
        // keep the cap because they were not tried without it (FR-085).
        string correction = StructuredCase.Meshes(mesher) ? "corrected" : "limited corrected 0.5";
        string divTurb = turb == TurbulenceModelKind.KOmegaSst
            ? "    div(phi,k)          bounded Gauss upwind;\n    div(phi,omega)      bounded Gauss upwind;\n"
            : "    div(phi,nuTilda)    bounded Gauss upwind;\n";
        return
            Header("dictionary", "fvSchemes") +
            "ddtSchemes\n{\n    default             steadyState;\n}\n\n" +
            "gradSchemes\n{\n    default             Gauss linear;\n    grad(U)             cellLimited Gauss linear 1;\n}\n\n" +
            "divSchemes\n{\n    default             none;\n" +
            "    div(phi,U)          bounded Gauss linearUpwind grad(U);\n" +
            divTurb +
            "    div((nuEff*dev2(T(grad(U))))) Gauss linear;\n}\n\n" +
            "laplacianSchemes\n{\n    default             Gauss linear " + correction + ";\n}\n\n" +
            "interpolationSchemes\n{\n    default             linear;\n}\n\n" +
            "snGradSchemes\n{\n    default             " + correction + ";\n}\n\n" +
            "wallDist\n{\n    method              meshWave;\n}\n";
    }

    private static string BuildFvSolution(TurbulenceModelKind turb)
    {
        string turbSolvers = turb == TurbulenceModelKind.KOmegaSst
            ? "    k\n    {\n        solver          smoothSolver;\n        smoother        GaussSeidel;\n        tolerance       1e-07;\n        relTol          0.1;\n    }\n" +
              "    omega\n    {\n        solver          smoothSolver;\n        smoother        GaussSeidel;\n        tolerance       1e-07;\n        relTol          0.1;\n    }\n"
            : "    nuTilda\n    {\n        solver          smoothSolver;\n        smoother        GaussSeidel;\n        tolerance       1e-07;\n        relTol          0.1;\n    }\n";
        string turbRelax = turb == TurbulenceModelKind.KOmegaSst
            ? "        k               0.5;\n        omega           0.5;\n"
            : "        nuTilda         0.5;\n";
        return
            Header("dictionary", "fvSolution") +
            "solvers\n{\n" +
            "    p\n    {\n        solver          GAMG;\n        smoother        GaussSeidel;\n        tolerance       1e-07;\n        relTol          0.01;\n    }\n" +
            "    U\n    {\n        solver          smoothSolver;\n        smoother        GaussSeidel;\n        tolerance       1e-07;\n        relTol          0.1;\n    }\n" +
            turbSolvers +
            "}\n\n" +
            "SIMPLE\n{\n" +
            "    nNonOrthogonalCorrectors 2;\n" +
            "    consistent      yes;\n" +
            "}\n\n" +
            "relaxationFactors\n{\n" +
            "    fields\n    {\n        p               0.3;\n    }\n" +
            "    equations\n    {\n        U               0.7;\n" +
            turbRelax +
            "    }\n}\n";
    }

    private static string BuildBlockMeshDict(
        double xMin, double xMax, double yMin, double yMax, double zMin, double zMax, int nx, int ny, int nz) =>
        Header("dictionary", "blockMeshDict") +
        "scale   1;\n\n" +
        "vertices\n(\n" +
        $"    ({F(xMin)} {F(yMin)} {F(zMin)})\n" +
        $"    ({F(xMax)} {F(yMin)} {F(zMin)})\n" +
        $"    ({F(xMax)} {F(yMax)} {F(zMin)})\n" +
        $"    ({F(xMin)} {F(yMax)} {F(zMin)})\n" +
        $"    ({F(xMin)} {F(yMin)} {F(zMax)})\n" +
        $"    ({F(xMax)} {F(yMin)} {F(zMax)})\n" +
        $"    ({F(xMax)} {F(yMax)} {F(zMax)})\n" +
        $"    ({F(xMin)} {F(yMax)} {F(zMax)})\n" +
        ");\n\n" +
        "blocks\n(\n" +
        $"    hex (0 1 2 3 4 5 6 7) ({nx.ToString(CultureInfo.InvariantCulture)} {ny.ToString(CultureInfo.InvariantCulture)} {nz.ToString(CultureInfo.InvariantCulture)}) simpleGrading (1 1 1)\n" +
        ");\n\n" +
        "edges\n(\n);\n\n" +
        "boundary\n(\n" +
        "    farfield\n    {\n        type patch;\n        faces\n        (\n" +
        "            (0 4 7 3)\n            (2 6 5 1)\n            (3 7 6 2)\n            (0 3 2 1)\n            (4 5 6 7)\n" +
        "        );\n    }\n" +
        "    symmetry\n    {\n        type symmetryPlane;\n        faces\n        (\n" +
        "            (0 1 5 4)\n" +
        "        );\n    }\n" +
        ");\n";

    private static string BuildSnappyHexMeshDict(
        MeshSettings mesh, double domainMinX, double minX, double maxX, double maxY, double minZ, double maxZ)
    {
        int lvl = Math.Max(1, mesh.RefinementLevel);
        int lvlMax = lvl + 1;
        // The refinement box stays three levels coarser than the wing surface (a box at the surface level is ~10^6-10^7 cells).
        int boxLevel = Math.Max(1, lvl - 3);
        // locationInMesh: upstream of the refinement box, off the block-mesh faces by irrational-looking offsets (never on a face).
        double seedX = 0.5 * (domainMinX + minX) + 0.01371;
        double seedY = 0.53 * maxY + 0.01113;
        double seedZ = 0.01193;
        return
            Header("dictionary", "snappyHexMeshDict") +
            "castellatedMesh true;\n" +
            "snap            true;\n" +
            "addLayers       true;\n\n" +
            "geometry\n{\n" +
            // The STL is the product's own tessellation in millimetres (StlExport); the case is in metres.
            "    wing.stl\n    {\n        type triSurfaceMesh;\n        scale 0.001;\n        name wing;\n    }\n" +
            "    refinementBox\n    {\n        type box;\n" +
            $"        min ({F(minX)} 0 {F(minZ)});\n" +
            $"        max ({F(maxX)} {F(maxY)} {F(maxZ)});\n" +
            "    }\n}\n\n" +
            "castellatedMeshControls\n{\n" +
            "    maxLocalCells       2000000;\n" +
            "    maxGlobalCells      8000000;\n" +
            "    minRefinementCells  10;\n" +
            "    nCellsBetweenLevels 3;\n" +
            "    features ();\n" +
            "    refinementSurfaces\n    {\n" +
            $"        wing\n        {{\n            level ({lvl.ToString(CultureInfo.InvariantCulture)} {lvlMax.ToString(CultureInfo.InvariantCulture)});\n            patchInfo {{ type wall; }}\n        }}\n" +
            "    }\n" +
            "    resolveFeatureAngle 30;\n" +
            "    refinementRegions\n    {\n" +
            $"        refinementBox\n        {{\n            mode inside;\n            levels ((1e15 {boxLevel.ToString(CultureInfo.InvariantCulture)}));\n        }}\n" +
            "    }\n" +
            $"    locationInMesh ({F(seedX)} {F(seedY)} {F(seedZ)});\n" +
            "    allowFreeStandingZoneFaces true;\n" +
            "}\n\n" +
            "snapControls\n{\n" +
            "    nSmoothPatch    3;\n" +
            "    tolerance       2.0;\n" +
            "    nSolveIter      30;\n" +
            "    nRelaxIter      5;\n" +
            "}\n\n" +
            "addLayersControls\n{\n" +
            "    relativeSizes   false;\n" +
            "    layers\n    {\n" +
            $"        wing\n        {{\n            nSurfaceLayers {mesh.SurfaceLayers.ToString(CultureInfo.InvariantCulture)};\n        }}\n" +
            "    }\n" +
            $"    expansionRatio  {F(mesh.ExpansionRatio)};\n" +
            $"    firstLayerThickness {F(mesh.FirstLayerHeightMeters * 2.0)};\n" +
            $"    minThickness    {F(mesh.FirstLayerHeightMeters * 0.2)};\n" +
            "    nGrow           0;\n" +
            // 130 deg lets layers wrap the sharp trailing edge and the tip (60 deg collapsed them, .tmp-cfd hand runs).
            "    featureAngle    130;\n" +
            "    nRelaxIter      5;\n" +
            "    nRelaxedIter    20;\n" +
            "    nSmoothSurfaceNormals 1;\n" +
            "    nSmoothNormals  3;\n" +
            "    nSmoothThickness 10;\n" +
            "    maxFaceThicknessRatio 0.5;\n" +
            "    maxThicknessToMedialRatio 0.3;\n" +
            "    minMedialAxisAngle 90;\n" +
            "    nBufferCellsNoExtrude 0;\n" +
            "    nLayerIter      50;\n" +
            "}\n\n" +
            "meshQualityControls\n{\n" +
            "    maxNonOrtho         65;\n" +
            "    maxBoundarySkewness 15;\n" +
            "    maxInternalSkewness 4;\n" +
            "    maxConcave          80;\n" +
            "    minVol              1e-13;\n" +
            "    minTetQuality       1e-15;\n" +
            "    minArea             -1;\n" +
            "    minTwist            0.02;\n" +
            "    minDeterminant      0.001;\n" +
            "    minFaceWeight       0.05;\n" +
            "    minVolRatio         0.01;\n" +
            "    minTriangleTwist    -1;\n" +
            "    nSmoothScale        4;\n" +
            "    errorReduction      0.75;\n" +
            "    relaxed\n    {\n        maxNonOrtho     75;\n    }\n" +
            "}\n\n" +
            // Per-face layer fields for inspection; the gate measures layers from the mesh itself (PolyMeshProbe, Ruling 315).
            "writeFlags (layerFields);\n\n" +
            "mergeTolerance 1e-06;\n";
    }

    private static string BuildTransportProperties(double nu) =>
        Header("dictionary", "transportProperties") +
        "transportModel  Newtonian;\n" +
        $"nu              [0 2 -1 0 0 0 0] {F(nu)};\n";

    private static string BuildTurbulenceProperties(string rasModel) =>
        Header("dictionary", "turbulenceProperties") +
        "simulationType  RAS;\n\n" +
        "RAS\n{\n" +
        $"    RASModel        {rasModel};\n" +
        "    turbulence      on;\n" +
        "    printCoeffs     on;\n" +
        "}\n";

    private static string BuildVelocityField(Vector3D uInf)
    {
        string vec = $"({F(uInf.X)} {F(uInf.Y)} {F(uInf.Z)})";
        return
            Header("volVectorField", "U") +
            "dimensions      [0 1 -1 0 0 0 0];\n" +
            $"internalField   uniform {vec};\n\n" +
            "boundaryField\n{\n" +
            "    farfield\n    {\n        type            freestreamVelocity;\n" +
            $"        freestreamValue uniform {vec};\n    }}\n" +
            "    wing\n    {\n        type            noSlip;\n    }\n" +
            "    symmetry\n    {\n        type            symmetryPlane;\n    }\n" +
            "}\n";
    }

    private static string BuildPressureField() =>
        Header("volScalarField", "p") +
        "dimensions      [0 2 -2 0 0 0 0];\n" +
        "internalField   uniform 0;\n\n" +
        "boundaryField\n{\n" +
        "    farfield\n    {\n        type            freestreamPressure;\n        freestreamValue uniform 0;\n    }\n" +
        "    wing\n    {\n        type            zeroGradient;\n    }\n" +
        "    symmetry\n    {\n        type            symmetryPlane;\n    }\n" +
        "}\n";

    private const string SpaldingNutWallBody =
        "        type            nutUSpaldingWallFunction;\n" +
        "        maxIter         100;\n" +
        "        tolerance       1e-07;\n" +
        "        value           uniform 0;\n";

    private static string BuildNutField(WallTreatmentKind wallTreatment = WallTreatmentKind.WallResolved, bool includeTipCap = false)
    {
        if (wallTreatment != WallTreatmentKind.SpaldingAllYPlus)
        {
            return
                Header("volScalarField", "nut") +
                "dimensions      [0 2 -1 0 0 0 0];\n" +
                "internalField   uniform 0;\n\n" +
                "boundaryField\n{\n" +
                "    farfield\n    {\n        type            calculated;\n        value           uniform 0;\n    }\n" +
                "    wing\n    {\n        type            calculated;\n        value           uniform 0;\n    }\n" +
                "    symmetry\n    {\n        type            symmetryPlane;\n    }\n" +
                "}\n";
        }

        string tipCapBlock = includeTipCap ? "    tipCap\n    {\n" + SpaldingNutWallBody + "    }\n" : "";
        return
            Header("volScalarField", "nut") +
            "dimensions      [0 2 -1 0 0 0 0];\n" +
            "internalField   uniform 0;\n\n" +
            "boundaryField\n{\n" +
            "    farfield\n    {\n        type            calculated;\n        value           uniform 0;\n    }\n" +
            "    wing\n    {\n" + SpaldingNutWallBody + "    }\n" +
            tipCapBlock +
            "    symmetry\n    {\n        type            symmetryPlane;\n    }\n" +
            "}\n";
    }

    private static string BuildScalarTurbField(string name, string dims, double infVal, double wallValue) =>
        Header("volScalarField", name) +
        $"dimensions      {dims};\n" +
        $"internalField   uniform {F(infVal)};\n\n" +
        "boundaryField\n{\n" +
        "    farfield\n    {\n        type            inletOutlet;\n" +
        $"        inletValue      uniform {F(infVal)};\n" +
        $"        value           uniform {F(infVal)};\n    }}\n" +
        "    wing\n    {\n        type            fixedValue;\n" +
        $"        value           uniform {F(wallValue)};\n    }}\n" +
        "    symmetry\n    {\n        type            symmetryPlane;\n    }\n" +
        "}\n";

    private static string Header(string cls, string obj) =>
        "FoamFile\n{\n    version     2.0;\n    format      ascii;\n" +
        $"    class       {cls};\n    object      {obj};\n}}\n\n";

    private static string F(double value) => value.ToString("G17", CultureInfo.InvariantCulture);

    /// <summary>Shortest round-trip form, for criterion numbers a reader compares by eye (1E-05, not 1.0000000000000001E-05).</summary>
    private static string R(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}

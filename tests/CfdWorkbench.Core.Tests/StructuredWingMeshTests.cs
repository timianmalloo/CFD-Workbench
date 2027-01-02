using System.Runtime.InteropServices;
using System.Security.Cryptography;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// FR-057 (Ruling 327 D2): the product's structured 3D wing mesh, its case files and its parallel solve's launcher entry. The
/// quality check builds the example wing's mesh and measures it with OpenFOAM's own definitions (face and cell centres,
/// non-orthogonality, face-tet decomposition, aspect ratio, interpolation weight), so a regression fails here before checkMesh.
/// </summary>
internal static class StructuredWingMeshTests
{
    internal static void Run()
    {
        Check("StructuredCase_Dict_RoundTripsFirstLayerAndDomain_MissingValueRefused", DictRoundTrip);
        Check("OpenFoamEmitter_Structured_MeshDictAndDecomposePar_NoMesherDicts_LintClean", Emitter);
        Check("SolverLauncher_MpiRun_ThroughOpenFoamWrapper", Launcher);
        Check("StructuredWingMesh_Write_StopsInsideAFile_WhenCancelled", WriteCancelled);
        Check("StructuredWingMesh_CheckMeshLog_EveryFailedCheckKeepsItsName", FailedCheckNames);
        Check("StructuredWingMesh_PinInstrumentSelfTest_ContentHash_SeesOneMovedNode_NotItsLastDigit", ContentHashSensitivity);
        Check("StructuredWingMesh_PinRows_AreTheOnesSealedAtThisRevision", PinRowsSealed);
        Check("StructuredWingMesh_EverySettableOption_ReachesTheMesherAndTheMeshHash", SettableOptions);
        Check("StructuredWingMesh_Example_PassesCheckMeshGeometryLimits_OpenFoamDefinitions", () => Quality("example", null));
        Check("StructuredWingMeshRefined_1_15_PassesCheckMeshGeometryLimits", () => Quality("example refined 1.15", 1.15));
        Check("StructuredWingMeshRefined_1_3225_PassesCheckMeshGeometryLimits", () => Quality("example refined 1.3225", 1.3225));
        Check("StructuredWingMesh_SweptTaperedDihedral_PassesCheckMeshGeometryLimits", () => Quality("swept tapered dihedral", null, Wing(120, 72, 80, -24, 0.12)));
        Check("StructuredWingMesh_LongRoot_PassesCheckMeshGeometryLimits", () => Quality("long root", null, Wing(200, 100, 60, 0, 0.12)));
        Check("StructuredWingMesh_ThinSection_PassesCheckMeshGeometryLimits", () => Quality("thin section", null, Wing(150, 70, 40, -15, 0.09)));
        Check("StructuredWingMesh_ThinLayerAbove25Knots_PassesCheckMeshGeometryLimits", () => Quality("example thin", null, firstCell: Thin));
        Check("StructuredWingMesh_ThinLayerAbove25Knots_TaperedWing_PassesCheckMeshGeometryLimits", () => Quality("long root thin", null, Wing(200, 100, 60, 0, 0.12), Thin));
        Check("StructuredWingMesh_ThinnerLayerAbove30Knots_PassesCheckMeshGeometryLimits", () => Quality("example thinner", null, firstCell: StructuredWingMesh.ThinnerFirstLayerHeightMeters));
        Check("StructuredWingMesh_ThinnerLayerAbove30Knots_TaperedWing_PassesCheckMeshGeometryLimits", () => Quality("long root thinner", null, Wing(200, 100, 60, 0, 0.12), StructuredWingMesh.ThinnerFirstLayerHeightMeters));
        Check("WingShape_PlainTipIsOnTheDrawing_CapAndAdaptedTipAreNot", ShapeOfTheWall);
        Check("WingShape_AKnownMoveIsRead_EachWay", ShapeEachWay);
        Check("WingShape_TheFlatEndUnderACap_IsMeasuredFromTheWallToo", ShapeUnderACap);
        Check("WingShape_EveryPeakIsLookedInto_AndOverARegionsBorder", ShapeOfTwoPeaks);
        Check("WingShape_FourPeaksARegionGiveTheVerdictOfAll_AndAWallIsMeasuredOnce", ShapeOfAllPeaks);
        Check("WingShape_AConsentCoversOneWingAtOneDistance", ShapeConsent);
        Check("WingShape_TheWallIsThatOfTheMesh", ShapeWallIsTheMesh);
        Check("WingShape_SizesAndWords", ShapeRule);
        Check("StructuredWingMesh_ANumberThatIsNone_FailsTheMeshByName_NotByAThrow", NumberThatIsNone);
        if (MeshSurvey.Cells is { Length: > 0 } survey && !StructuredWingMeshDeterminantTests.Asked)
            Check("StructuredWingMesh_Survey_OptIn", () => Survey(survey, MeshSurvey.Wings, MeshSurvey.Seed));
        else Console.WriteLine("SKIP StructuredWingMesh_Survey_OptIn set CFDW_MESH_SURVEY to the first cells in um (mesh only, needs its own machine window)");
        StructuredWingMeshDeterminantTests.Run();
        Check("StructuredWingMesh_FirstLayerHeight_StandardTo25KnotsAt15C_ThinnerAbove", FirstLayerHeight);
        Check("StructuredWingMesh_DerivedSettings_Pinned_IdentityAt125AndAbove", DerivedSettings);
        Check("StructuredWingMesh_DerivedSettings_PoleFanArc_Pinned_IdentityAt125AndAbove", PoleFanArc);
        Check("StructuredWingMesh_ChordFractions_EveryRefinement_IncreasingZeroToOne", ChordFractionsAcrossRefinement);
        Check("StructuredWingMesh_BeyondStations_EveryRefinement_NoStepAboveTheMaximum", BeyondStationsAcrossRefinement);
        Check("StructuredWingMesh_RoundedTipWing_PassesCheckMeshGeometryLimits_PointTipStillRefused", RoundedTipWingAndPointRefusal);
        Check("StructuredWingMesh_NarrowTipOptions_IdentityAbove48Mm_BoundedTeAndCoreBelow", NarrowTipOptionsIdentityAndBounds);
        Check("StructuredWingMesh_HighTaperCornerRoundedTip_Foil1_PassesCheckMeshAndMeshGate", HighTaperCornerRoundedTipFoil1);
        Check("StructuredWingMesh_SculptedGullCornerTip_UserFoilR37_PassesCheckMeshAndMeshGate", SculptedGullCornerTipUserFoilR37);
        // The settings only the command line reaches, and an adapted tip at 26 to 30 knots: pinned, not held to the limits.
        Check("StructuredWingMesh_FirstCellOption_Under1_15um_Pinned", () => Pinned("example 1.00 um", StructuredWingMesh.Build(Example(), StructuredWingMesh.FinestFirstLayerHeightMeters, new DomainExtents())));
        Check("StructuredWingMesh_StudyOptions_Together_Pinned", () => Pinned("example study options", StructuredWingMesh.Build(Example(), 1.4e-6, new DomainExtents() with { VerticalChords = 24 }, StudyOptions)));
        Check("StructuredWingMesh_AdaptedTip_Refined1_15_Pinned", () => Pinned("FOILR37 refined 1.15", StructuredWingMesh.Build(System.Text.Encoding.UTF8.GetBytes(FoilR37PressureRecoveryGullSurfCarver), 1.4e-6, new DomainExtents(), new StructuredWingMesh.Options().Refined(1.15))));
        Check("StructuredWingMesh_AdaptedTip_ThinCell_Pinned", () => Pinned("FOILR37 thin", StructuredWingMesh.Build(System.Text.Encoding.UTF8.GetBytes(FoilR37PressureRecoveryGullSurfCarver), Thin, new DomainExtents())));
    }

    /// <summary>
    /// FR-355: a face with no area gives an interpolation weight of 0 / 0. The mesh then fails and says which measure and where;
    /// a survey of many wings goes on, and cancellation is still cancellation.
    /// </summary>
    private static void NumberThatIsNone()
    {
        var (failed, q, _, _) = Limits(TwoCells(collapsed: true), generatedWing: false);
        True(double.IsNaN(q.MinWeight), $"the weight of a face with no area is {q.MinWeight}");
        True(failed.Contains("MinWeight is not a number at face 0"), "the measure and its place are not named: " + string.Join("; ", failed));
        var sound = Limits(TwoCells(collapsed: false), generatedWing: false);
        True(!sound.Failed.Any(f => f.Contains("not a number")), "a sound mesh: " + string.Join("; ", sound.Failed));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try { StructuredMeshQuality.Measure(TwoCells(collapsed: true), cancelled.Token); }
        catch (OperationCanceledException) { return; }
        throw new InvalidOperationException("a cancelled measure went on");
    }

    /// <summary>Two unit cubes side by side. Collapsed: the four corners of the face between them are one point.</summary>
    internal static StructuredWingMeshData TwoCells(bool collapsed)
    {
        static int P(int i, int j, int k) => i + 3 * (j + 2 * k);
        var x = new double[12];
        var y = new double[12];
        var z = new double[12];
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 2; j++)
                for (int k = 0; k < 2; k++) (x[P(i, j, k)], y[P(i, j, k)], z[P(i, j, k)]) = (i, j, k);
        int[] between = [P(1, 0, 0), P(1, 1, 0), P(1, 1, 1), P(1, 0, 1)];
        var faces = new List<int[]> { between };
        var owner = new List<int> { 0 };
        for (int c = 0; c < 2; c++)
        {
            faces.Add([P(c, 0, 0), P(c + 1, 0, 0), P(c + 1, 0, 1), P(c, 0, 1)]);
            faces.Add([P(c, 1, 0), P(c, 1, 1), P(c + 1, 1, 1), P(c + 1, 1, 0)]);
            faces.Add([P(c, 0, 0), P(c, 1, 0), P(c + 1, 1, 0), P(c + 1, 0, 0)]);
            faces.Add([P(c, 0, 1), P(c + 1, 0, 1), P(c + 1, 1, 1), P(c, 1, 1)]);
            faces.Add(c == 0 ? [P(0, 0, 0), P(0, 0, 1), P(0, 1, 1), P(0, 1, 0)] : [P(2, 0, 0), P(2, 1, 0), P(2, 1, 1), P(2, 0, 1)]);
            owner.AddRange(Enumerable.Repeat(c, 5));
        }
        if (collapsed)
            foreach (int p in between) (x[p], y[p], z[p]) = (1, 0.5, 0.5);
        return new StructuredWingMeshData
        {
            X = x, Y = y, Z = z, FaceStart = [.. Enumerable.Range(0, faces.Count + 1).Select(f => 4 * f)], FaceNodes = [.. faces.SelectMany(f => f)],
            Owner = [.. owner], Neighbour = [1], Patches = [("wing", "wall", 1, 1), ("farfield", "patch", 2, faces.Count - 2)], Cells = 2,
            WingStations = 1, Stations = 1, WallNodesPerSection = 4, TipChordMeters = 1, CellColumn = [0, 0], RadialCells = 1, CoreColumnStart = 0, CoreCells = 0
        };
    }

    private static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{what}: expected {expected}; actual {actual}");
    }

    private static void True(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    private static TypedCaseModel Model() =>
        CfdRunModelTests.SampleCase() with
        {
            Mesh = new MeshSettings(FirstLayerHeightMeters: 1.4e-6, Mesher: MeshGenerator.Structured),
            Domain = new DomainExtents(11, 23, 6, 13)
        };

    private static void DictRoundTrip()
    {
        var model = Model();
        var (h, dom, options) = StructuredCase.ParseDict(StructuredCase.BuildDict(model));
        Equal(1.4e-6, h, "first-cell height");
        Equal(new DomainExtents(11, 23, 6, 13), dom, "domain");
        Equal(new StructuredWingMesh.Options(), options, "no study: the mesher's defaults");
        var study = model with { Mesh = model.EffectiveMesh with { Study = new StructuredGridStudy(20, 24, 1e-5, 65, 0.1) } };
        Equal(new StructuredWingMesh.Options { FarFieldCells = 20, CoreCells = 24, TipStationSpacingMeters = 1e-5, BeyondTipLayerAspect = 65, BeyondTipMaxSpacingMeters = 0.1 },
            StructuredCase.ParseDict(StructuredCase.BuildDict(study)).Options, "study options reach the mesher");
        var hashes = new[] { new StructuredGridStudy(), new(FarFieldCells: 20), new(CoreCells: 24), new(TipStationSpacingMeters: 1e-5),
                new(BeyondTipLayerAspect: 65), new(BeyondTipMaxSpacingMeters: 0.1) }
            .Select(g => (model with { Mesh = model.EffectiveMesh with { Study = g } }).ComputeMeshHash()).ToArray();
        Equal(model.ComputeMeshHash(), hashes[0], "an empty study is the product's mesh");
        Equal(6, hashes.Distinct().Count(), "each study value is part of the mesh hash");
        // FR-074: a refinement scales the whole option set and reaches the mesher scaled; beside another study value it is refused.
        var refined = model with { Mesh = model.EffectiveMesh with { Study = new StructuredGridStudy(Refinement: 1.15) } };
        var scaled = StructuredCase.ParseDict(StructuredCase.BuildDict(refined)).Options;
        Equal(new StructuredWingMesh.Options().Refined(1.15), scaled, "the refined options reach the mesher");
        True(scaled.Refinement == 1.15 && scaled.CoreCells == 16 && scaled.FarFieldCells == 21
            && Math.Abs(scaled.LayerGrowth - Math.Pow(1.18, 1 / 1.15)) < 1e-12 && Math.Abs(scaled.MaxSpacingChords - 0.015 / 1.15) < 1e-15,
            $"refinement scales counts, growths and spacings: {scaled}");
        True(refined.ComputeMeshHash() != model.ComputeMeshHash(), "the refinement is part of the mesh hash");
        try
        {
            (refined with { Mesh = refined.EffectiveMesh with { Study = new StructuredGridStudy(CoreCells: 22, Refinement: 1.15) } }).ValidateInputs();
            throw new InvalidOperationException("a refinement beside another study value was accepted");
        }
        catch (ContractError e) { Equal("CFD-CASE-STUDY", e.Code, "refinement stands alone"); }
        try
        {
            (study with { Mesh = study.EffectiveMesh with { Mesher = MeshGenerator.Gmsh } }).ValidateInputs();
            throw new InvalidOperationException("a study on another mesher was accepted");
        }
        catch (ContractError e) { Equal("CFD-CASE-STUDY", e.Code, "study on another mesher"); }
        string text = StructuredCase.BuildDict(model).Replace("verticalChords", "vertical", StringComparison.Ordinal);
        try
        {
            StructuredCase.ParseDict(text);
            throw new InvalidOperationException("a dictionary without verticalChords was read");
        }
        catch (ContractError e) { Equal("CFD-MESH-DICT", e.Code, "missing value code"); }
    }

    private static void Emitter()
    {
        var model = Model();
        var files = OpenFoamCaseEmitter.EmitCaseFiles(model);
        True(files.ContainsKey(StructuredCase.DictPath) && files.ContainsKey(StructuredCase.DecomposeParDictPath), "structured dictionaries emitted");
        foreach (string absent in new[] { "system/blockMeshDict", "system/snappyHexMeshDict", OpenFoamCaseEmitter.CfMeshDictPath, GmshCase.GeoPath })
            True(!files.ContainsKey(absent), $"{absent} not emitted");
        True(files[StructuredCase.DecomposeParDictPath].Contains("numberOfSubdomains 16;", StringComparison.Ordinal), "16 subdomains");
        True(files["0/U"].Contains("type            symmetryPlane;", StringComparison.Ordinal), "the root plane stays symmetryPlane (it is exact)");
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(files);
        var snappy = model with { Mesh = model.EffectiveMesh with { Mesher = MeshGenerator.SnappyHexMesh } };
        True(model.ComputeMeshHash() != snappy.ComputeMeshHash(), "the mesher is part of the mesh hash");
        // Runs with one mesh hash are compared sample by sample, so a changed mesher must change it (runs before FR-068 had none).
        True(model.ComputeMeshHash() != "417af2145f0429f018d8aedad0ebce1629ff71619c9685bddc84e656c3d4fd7e",
            "the structured mesher's revision is part of the mesh hash");
    }

    // FR-074: the fraction walk read past its table when the last target rounded one ulp above it (r = 1.1 threw
    // IndexOutOfRangeException); every refinement a study might use builds a strictly increasing set from 0 to 1.
    private static void ChordFractionsAcrossRefinement()
    {
        byte[] source = Example();
        var fine = Placement.PlacedSections(source, [0.0], Placement.ChordGrid(2001))[0];
        double chord = fine.Upper[^1].X - fine.Upper[0].X;
        for (int i = 0; i <= 40; i++)
        {
            double r = 1.0 + 0.01 * i;
            double[] xs = StructuredWingMesh.ChordFractions(fine, chord, new StructuredWingMesh.Options().Refined(r));
            True(xs[0] == 0 && xs[^1] == 1, $"r {r:0.00}: ends {xs[0]} {xs[^1]}");
            for (int k = 1; k < xs.Length; k++) True(xs[k] > xs[k - 1], $"r {r:0.00}: fraction {k} {xs[k]} not above {xs[k - 1]}");
        }
    }

    // FR-074: the remainder at the lateral far field was folded into the last step, up to 1.5 times the largest spacing
    // (0.146 m against 0.114 m at r = 1.32, the TE fan's core cells past aspect 1000); every step now stays within it.
    private static void BeyondStationsAcrossRefinement()
    {
        for (int i = 0; i <= 40; i++)
        {
            double r = 1.0 + 0.01 * i;
            var o = new StructuredWingMesh.Options().Refined(r);
            var y = StructuredWingMesh.BeyondStations(0.45, 3.15, 1.0e-5 / r, o);
            True(y[^1] == 3.15, $"r {r:0.00}: ends at {y[^1]}");
            double previous = 0.45;
            foreach (double v in y)
            {
                True(v > previous && v - previous <= o.BeyondTipMaxSpacingMeters * (1 + 1e-12),
                    $"r {r:0.00}: step {v - previous} at {v} against the maximum {o.BeyondTipMaxSpacingMeters}");
                previous = v;
            }
        }
    }

    private static void Launcher()
    {
        var cmd = SolverLauncherPolicy.BuildArgv(SetupOs.Windows, RouteCatalogue.WslDistroName, OpenFoamApp.MpiRun,
            ["--allow-run-as-root", "-np", "16", "simpleFoam", "-parallel"], "/home/cfdw");
        var args = cmd.Arguments.ToList();
        int at = args.IndexOf("/usr/bin/openfoam2512");
        True(at > 0 && args[at + 1] == "mpirun" && args[at + 2] == "--allow-run-as-root", $"mpirun through the wrapper: {string.Join(' ', args)}");
    }

    private static void RoundedTipWingAndPointRefusal()
    {
        byte[] roundedWing = FoilSource.PatchTipCap(Wing(150, 70, 40, -15, 0.11), "rounded", 1.0);
        Equal("rounded", Placement.TipOf(roundedWing).TipMode, "patched tip mode is rounded");
        Equal("open", Placement.TipOf(StructuredWingMesh.FlatTipLoftSource(roundedWing)).TipMode, "FlatTipLoftSource normalizes rounded to open");
        Quality("rounded tip wing", null, roundedWing);

        byte[] pointWing = System.Text.Encoding.UTF8.GetBytes(
            System.Text.Encoding.UTF8.GetString(roundedWing).Replace("tip rounded 1", "tip point", StringComparison.Ordinal).Replace("tip rounded 1.0", "tip point", StringComparison.Ordinal));
        bool refusedPoint = false;
        try
        {
            StructuredWingMesh.Build(pointWing, 1.4e-6, new DomainExtents(11, 23, 6, 13));
        }
        catch (ContractError)
        {
            refusedPoint = true;
        }
        True(refusedPoint, "tip point still refused");
    }

    private static void NarrowTipOptionsIdentityAndBounds()
    {
        var baseOpts = new StructuredWingMesh.Options();
        foreach (double tipChord in new[] { 0.048, 0.050, 0.070, 0.100, 0.120, 0.160 })
        {
            var o = baseOpts.ForWing(0.150, tipChord, 0.10);
            double tip = tipChord / StructuredWingMesh.Options.ReferenceChordMeters;
            double te = Math.Max(1.0, 1.0 / tip) * Math.Sqrt(0.10 / 0.12);
            double maxSp = baseOpts.MaxSpacingChords * Math.Min(1.0, Math.Min(0.12 / tipChord, 1.44 * 0.12 / 0.150));
            Equal(baseOpts.NoseSpacingChords, o.NoseSpacingChords, $"nose identity at {tipChord} m");
            Equal(baseOpts.TrailingEdgeSpacingChords * te, o.TrailingEdgeSpacingChords, $"TE spacing identity at {tipChord} m");
            Equal(baseOpts.TrailingEdgeFirstSpacingChords * te, o.TrailingEdgeFirstSpacingChords, $"TE first spacing identity at {tipChord} m");
            Equal(maxSp, o.MaxSpacingChords, $"max spacing identity at {tipChord} m");
            Equal(baseOpts.TipStationSpacingMeters, o.TipStationSpacingMeters, $"tip station identity at {tipChord} m");
            Equal(baseOpts.CoreCells, o.CoreCells, $"core cells identity at {tipChord} m");
            Equal(baseOpts.CapFineLayers, o.CapFineLayers, $"cap fine layers identity at {tipChord} m");
            Equal(baseOpts.CapFineGrowth, o.CapFineGrowth, $"cap fine growth identity at {tipChord} m");
            Equal(baseOpts.MorphSpanMeters, o.MorphSpanMeters, $"morph span identity at {tipChord} m");
            Equal(baseOpts.MorphEaseInMeters, o.MorphEaseInMeters, $"morph ease-in identity at {tipChord} m");
        }

        byte[] source = Example();
        var fine = Placement.PlacedSections(source, [0.0], Placement.ChordGrid(2001))[0];
        double rootChord = fine.Upper[^1].X - fine.Upper[0].X;
        foreach (double tipChord in new[] { 0.009, 0.011015, 0.018, 0.028, 0.040, 0.047 })
        {
            var o = baseOpts.ForWing(rootChord, tipChord, 0.085);
            True(o.TrailingEdgeSpacingChords < 0.75 * o.MaxSpacingChords, $"TE spacing {o.TrailingEdgeSpacingChords} < 0.75 * max {o.MaxSpacingChords} at {tipChord} m");
            True(o.TrailingEdgeFirstSpacingChords <= 0.40 * o.TrailingEdgeSpacingChords, $"TE first {o.TrailingEdgeFirstSpacingChords} preserves cluster at {tipChord} m");
            True(o.CoreCells is >= 6 and <= 16, $"adapted core cells {o.CoreCells} in [6, 16] at {tipChord} m");
            double[] xs = StructuredWingMesh.ChordFractions(fine, rootChord, o);
            True(xs[0] == 0.0 && xs[^1] == 1.0 && 1.0 - xs[^2] < 0.6 * o.MaxSpacingChords, $"TE cluster split active at {tipChord} m: last dx = {1.0 - xs[^2]}");
        }
    }

    /// <summary>
    /// Wave-7 T1 (MESH-NARROW-SWEPT-TIP): exact FoilDSL from foil-1.cfdw ("Elliptical Anhedral Wave Carver", run 34138da76768),
    /// 450 mm half-span, 150 mm root chord, 11.015 mm tip chord (7.34 % taper), 8.51 % tip thickness (0.937 mm), -33.2 mm anhedral,
    /// and CAD-sculpted outer planform corner rails (dX/dY = +3.17 on leading, -3.50 on trailing).
    /// </summary>
    private static void HighTaperCornerRoundedTipFoil1() =>
        VerifyAdaptedWingMeshAndGate("FOIL1", Foil1EllipticalAnhedralWaveCarver, new DomainExtents(11, 23, 6, 13));

    /// <summary>
    /// Wave-8B (MESH-SCULPTED-CORNER-QUAD-WARP): exact FoilDSL from user's foil.cfdw ("Pressure-Recovery Gull Surf Carver", r37,
    /// surfaceHash 71a45bea, run a1f675b9): 450 mm half-span, 115 mm root chord, corners { leading 0.00259 } combined with a
    /// CAD-sculpted trailing-edge Bezier turn (0.9978 -> 1.0 dropping 12.55 mm in 1 mm) and -35.42 mm gull anhedral, verified at
    /// both standard (1.40 um) and warm-water/high-speed thinner (1.15 um) first-layer heights.
    /// </summary>
    private static void SculptedGullCornerTipUserFoilR37()
    {
        var domain = new DomainExtents(12, 24, 6, 12);
        VerifyAdaptedWingMeshAndGate("FOILR37", FoilR37PressureRecoveryGullSurfCarver, domain, 1.4e-6);
        VerifyAdaptedWingMeshAndGate("FOILR37-115", FoilR37PressureRecoveryGullSurfCarver, domain, StructuredWingMesh.ThinnerFirstLayerHeightMeters);
    }

    private static void VerifyAdaptedWingMeshAndGate(string label, string foilDsl, DomainExtents domain, double firstCell = 1.4e-6)
    {
        byte[] source = System.Text.Encoding.UTF8.GetBytes(foilDsl);
        Equal(GeometryStatus.Certified, Geometry.Assess(FoilSource.Parse(source)).Status, $"{label} geometry certified");
        var mesh = StructuredWingMesh.Build(source, firstCell, domain);
        Pinned(label, mesh);
        var (failed, q, wing, layers) = Limits(mesh, generatedWing: true);
        True(layers is not null, "wall-layer probe measured wing patch");

        double dMinX = mesh.X.Min(), dMaxX = mesh.X.Aggregate(Math.Max);
        var (geometry, minX, maxX) = MeshedWing(mesh, wing, source);
        double areaDev = geometry.AreaDeviationFraction, boxDev = geometry.MaxAxisDeviationMeters;
        double rootChord = StructuredWingMesh.RootChordMeters(source);
        double largest = Placement.PlacedSections(source, [.. Enumerable.Range(0, 101).Select(i => i / 100.0)], [0.0, 1.0]).Select(s => s.Upper[^1].X - s.Upper[0].X).Aggregate(Math.Max);
        True(largest <= rootChord * (1 + 1e-9), $"{label}: the largest chord {largest:R} is at the root {rootChord:R} (Ruling 379)");
        int failedCheckMesh = (q.NonPositiveVolumes > 0 ? 1 : 0) + (q.FaceTetFailures > 0 ? 1 : 0)
            + (q.MaxAspectRatio <= 1000.0 ? 0 : 1) + (q.MaxNonOrthogonality <= 70.0 ? 0 : 1) + (q.MaxSkewness <= 4.0 ? 0 : 1);
        var metrics = new MeshMetrics(
            MinCellVolume: q.TripleVolumes.Min() / 3.0,
            InvalidFaces: q.FaceTetFailures,
            ZeroAreaFaces: 0,
            OpenCells: 0,
            FailedCheckMeshCount: failedCheckMesh,
            MaxNonOrthogonalityDeg: q.MaxNonOrthogonality,
            MaxInternalSkewness: q.MaxSkewness,
            MaxBoundarySkewness: q.MaxSkewness,
            MinCellDeterminantLayer: double.NaN,
            MinCellDeterminantCore: double.NaN,
            MinStructuredDeterminant: null,
            MeanStructuredDeterminant: null,
            UpstreamChords: (minX - dMinX) / rootChord,
            DownstreamChords: (dMaxX - maxX) / rootChord,
            LayerExpansionRatio: layers!.ExpansionRatioP95,
            LayerCoverage20PlusFraction: layers.AtLeast20Fraction,
            LayerCoverage10PlusFraction: layers.AtLeast10Fraction,
            RegionCoverage: layers.Regions,
            YPlusMin: null,
            YPlusP95: null,
            YPlusMax: null,
            WallFunctionLayerPoints: null,
            MinFaceWeight: q.MinWeight,
            FailedCheckNames: failedCheckMesh == 0 ? [] : ["High aspect ratio or geometry failure"],
            DeterminantSplitComputed: false,
            Geometry: geometry);
        var gate = MeshGateEvaluator.EvaluateMeshGate(metrics, new MeshGateOptions(WallTreatmentKind.WallResolved, FieldIsStationary: false));
        var tipRegion = layers.Regions.Single(r => r.Region == "tip");
        Console.WriteLine(label + "-DETAIL " + Detail(mesh, firstCell, q, wing, layers)
            + FormattableString.Invariant($" | wing20 {layers.AtLeast20Fraction:0.0000} wing10 {layers.AtLeast10Fraction:0.0000} tip20 {tipRegion.FractionAtLeast20:0.0000} tip10 {tipRegion.FractionAtLeast10:0.0000} | R5 areaDev {areaDev:P4} boxDev {boxDev * 1000:0.####} mm"));
        True(gate.Passed, "MeshGateEvaluator failed: " + string.Join("; ", gate.Failures.Select(f => f.Message)) + " | " + Detail(mesh, firstCell, q, wing, layers));
        True(failed.Count == 0, "Limits failed: " + string.Join("; ", failed));
        double maxNonOrthoCap = firstCell < StructuredWingMesh.ThinFirstLayerHeightMeters ? 69.5 : 68.5;
        True(q.NonPositiveVolumes == 0 && q.FaceTetFailures == 0, $"volumes {q.NonPositiveVolumes}, faceTets {q.FaceTetFailures}");
        True(q.MaxAspectRatio < 950.0, $"MaxAspectRatio {q.MaxAspectRatio:0.0} >= 950");
        True(q.MaxNonOrthogonality <= maxNonOrthoCap, $"MaxNonOrthogonality {q.MaxNonOrthogonality:0.00} > {maxNonOrthoCap:0.0}");
        True(q.MaxSkewness <= 3.95, $"MaxSkewness {q.MaxSkewness:0.000} > 3.95");
        True(q.MinWeight >= MeshGateEvaluator.MinFaceWeightLimit, $"MinWeight {q.MinWeight:0.0000} < {MeshGateEvaluator.MinFaceWeightLimit}");
        True(tipRegion.FractionAtLeast20 >= MeshGateEvaluator.MinLayer20CoverageFraction && tipRegion.FractionAtLeast10 >= MeshGateEvaluator.MinLayer10CoverageFraction,
            $"tip layers: 20+ {tipRegion.FractionAtLeast20:0.0000}, 10+ {tipRegion.FractionAtLeast10:0.0000}, min {tipRegion.MinLayers}");
    }

    /// <summary>R5 as the run measures it (ICfdRunSubstrate.Deviation): the meshed wing against the reference STL that the pipeline stages; and the wing's x extent (m).</summary>
    private static (WingGeometryDeviation Geometry, double MinX, double MaxX) MeshedWing(
        StructuredWingMeshData mesh, (string Name, string Type, int Start, int Count) wing, byte[] source)
    {
        var stl = CfMeshSurface.Geometry(StlExport.Build(StructuredWingMesh.FlatTipLoftSource(source), "foil", 1, StlScope.Half, StlExport.PrintMm).Bytes);
        double patchArea = 0;
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity, minZ = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity, maxZ = double.NegativeInfinity;
        for (int f = wing.Start; f < wing.Start + wing.Count; f++)
        {
            int s = mesh.FaceStart[f], e = mesh.FaceStart[f + 1], n = e - s;
            double cx = 0, cy = 0, cz = 0;
            for (int i = s; i < e; i++)
            {
                int p = mesh.FaceNodes[i];
                cx += mesh.X[p]; cy += mesh.Y[p]; cz += mesh.Z[p];
                minX = Math.Min(minX, mesh.X[p]); minY = Math.Min(minY, mesh.Y[p]); minZ = Math.Min(minZ, mesh.Z[p]);
                maxX = Math.Max(maxX, mesh.X[p]); maxY = Math.Max(maxY, mesh.Y[p]); maxZ = Math.Max(maxZ, mesh.Z[p]);
            }
            cx /= n; cy /= n; cz /= n;
            double sx = 0, sy = 0, sz = 0;
            for (int i = 0; i < n; i++)
            {
                int p = mesh.FaceNodes[s + i], r = mesh.FaceNodes[s + (i + 1) % n];
                double ex = mesh.X[r] - mesh.X[p], ey = mesh.Y[r] - mesh.Y[p], ez = mesh.Z[r] - mesh.Z[p];
                double gx = cx - mesh.X[p], gy = cy - mesh.Y[p], gz = cz - mesh.Z[p];
                sx += ey * gz - ez * gy; sy += ez * gx - ex * gz; sz += ex * gy - ey * gx;
            }
            patchArea += 0.5 * Math.Sqrt(sx * sx + sy * sy + sz * sz);
        }
        double areaDev = (patchArea - stl.HalfWettedAreaSquareMeters) / stl.HalfWettedAreaSquareMeters;
        double boxDev = new[]
        {
            Math.Abs(minX - stl.MinX), Math.Abs(minY - stl.MinY), Math.Abs(minZ - stl.MinZ),
            Math.Abs(maxX - stl.MaxX), Math.Abs(maxY - stl.MaxY), Math.Abs(maxZ - stl.MaxZ)
        }.Aggregate(Math.Max);
        return (new WingGeometryDeviation(patchArea, stl.HalfWettedAreaSquareMeters, areaDev, boxDev), minX, maxX);
    }

    private static byte[] R37() => System.Text.Encoding.UTF8.GetBytes(FoilR37PressureRecoveryGullSurfCarver);

    /// <summary>
    /// FR-200: the wall against the drawn wing. The flat-tip example is on it; a rounded cap is missing by its own height; and the adapted tip of
    /// r37 is off by millimetres, while R5 passes the same wing (<see cref="SculptedGullCornerTipUserFoilR37"/>): the gate cannot see it.
    /// The values pin what MeasureVersion 1 measures. Another number here is another version, or a moved wall and then another mesh revision.
    /// </summary>
    private static void ShapeOfTheWall()
    {
        var plain = WingShapeDeviation.Measure(Example(), 1.4e-6);
        True(!plain.TipAdapted && plain.CapRatio is null && WingShapeRule.Worst(plain)!.MaxMeters < 1e-5, $"the example's wall: {Shape(plain)}");
        var round = WingShapeDeviation.Measure(FoilSource.PatchTipCap(Wing(150, 70, 40, -15, 0.11), "rounded", 1.0), 1.4e-6);
        var cap = WingShapeRule.Worst(round)!;
        True(cap.Region == WingShapeDeviation.Cap && round.CapRatio == 1.0 && Math.Abs(cap.MaxMeters - 0.5 * 0.070 * 0.11) < 2e-5, $"a cap of 3.85 mm that is not meshed: {Shape(round)}");
        var r37 = WingShapeDeviation.Measure(R37(), 1.4e-6);
        True(r37.TipAdapted && WingShapeRule.Worst(r37)! is { Region: WingShapeDeviation.Nose } nose && Math.Abs(nose.MaxMeters - 4.2645e-3) < 1e-5, $"r37's adapted tip: {Shape(r37)}");
        True(WingShapeCopy.Line(r37) == "Solved on a squared tip, 4.3 mm from the design." && WingShapeCopy.Line(round) == "Solved with an open tip, 3.8 mm from the design.", $"{WingShapeCopy.Line(r37)} {WingShapeCopy.Line(round)}");
        True(plain.Regions.Concat(r37.Regions).All(r => r.Region != WingShapeDeviation.Cap), "an open tip has no cap region");
        // The thickest point (0.3308 of the chord) lies between two samples: with this ratio the cap is 3.000074 mm high, and the largest sample 2.999879 mm.
        var atLimit = WingShapeRule.Worst(WingShapeDeviation.Measure(FoilSource.PatchTipCap(Wing(150, 70, 40, -15, 0.11), "rounded", 0.77924), 1.4e-6))!;
        True(Math.Abs(atLimit.MaxMeters - 3.000074e-3) < 2e-8, $"the cap's height between the samples: {atLimit.MaxMeters * 1000:0.000000} mm");
        Console.WriteLine("SHAPE example " + Shape(plain) + " | rounded cap " + Shape(round) + " | r37 " + Shape(r37));
        foreach (string outline in FixtureWings) Console.WriteLine($"SHAPE {outline} " + Shape(WingShapeDeviation.Measure(FixtureWing(outline), 1.4e-6)));
        Equal(1, WingShapeDeviation.MeasureVersion, "the version the values above belong to");
    }

    /// <summary>
    /// The largest distance hides between two samples, beside a peak that the samples show larger: a wall with a 0.3 mm ridge on a sample, and a sharp
    /// one at the tip of 0.8 mm (0.4 mm to its nearest flank) at 4.85 % of the chord, where the next samples are at 4.59 % and, over the nose's border, at 5.01 %.
    /// </summary>
    private static void ShapeOfTwoPeaks()
    {
        byte[] source = Example();
        double half = Placement.TipOf(source).HalfSpanMeters;
        double[] chord = [.. Enumerable.Range(0, 2001).Select(i => i / 2000.0)];
        double[] etas = [.. Enumerable.Range(0, 41).Select(i => i / 40.0)];
        static double Ridge(double u, double at, double height, double width) => height * Math.Max(0, 1 - Math.Abs(u - at) / width);
        double sample = 0.5 * (1 - Math.Cos(Math.PI * 60 / 160));
        var wall = Placement.PlacedSections(source, etas, chord)
            .Select(s => s with { Upper = [.. s.Upper.Select((p, i) => p with { Z = p.Z + Ridge(chord[i], sample, 3e-4, 0.02) + Ridge(chord[i], 0.0485, 8e-4 * Math.Max(0, 10 * s.Eta - 9), 0.004) })] }).ToArray();
        var worst = WingShapeDeviation.Between(source, [.. etas.Select(e => e * half)], wall, false, fromWall: false).Regions.Single(r => r.Region == WingShapeDeviation.Nose);
        True(worst.MaxMeters > 3.8e-4 && Math.Abs(worst.ChordFraction - 0.049) < 1e-3,
            $"the sharp ridge: {worst.Region} {worst.MaxMeters * 1000:0.0000} mm at {worst.ChordFraction:0.0000} of the chord");
    }

    /// <summary>
    /// On the wings with the most to miss, every peak looked into gives the verdict and the distance that four a region give. And a wing whose fifth
    /// peak could still pass a size is looked into further: that is the bound of <see cref="WingShapeRule.CouldPass"/>.
    /// </summary>
    private static void ShapeOfAllPeaks()
    {
        foreach (var (name, source) in new[] { ("r37", R37()), ("Bell", FixtureWing("Bell")), ("LowSweepHighCamber", FixtureWing("LowSweepHighCamber")), ("closing-tip-C", FixtureWing("closing-tip-C")) })
        {
            var (y, sections, adapted) = StructuredWingMesh.Wall(source, 1.4e-6);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var four = WingShapeRule.Worst(WingShapeDeviation.Between(source, y, sections, adapted))!;
            double fourSeconds = clock.Elapsed.TotalSeconds;
            clock.Restart();
            var all = WingShapeRule.Worst(WingShapeDeviation.Between(source, y, sections, adapted, peaksInARegion: 400))!;
            double gain = four.MaxMeters - WingShapeRule.Worst(WingShapeDeviation.Between(source, y, sections, adapted, betweenSamples: false))!.MaxMeters;
            True(gain is >= 0 and < WingShapeDeviation.SamplingMarginMeters, $"{name}: looking between the samples adds {gain * 1000:0.00000} mm, the margin holds it");
            Console.WriteLine(FormattableString.Invariant($"PEAKS {name}: gain {gain * 1000:0.00000} mm, four {four.MaxMeters * 1000:0.00000} mm in {fourSeconds:0.0} s, all {all.MaxMeters * 1000:0.00000} mm in {clock.Elapsed.TotalSeconds:0.0} s"));
            True(Math.Abs(four.MaxMeters - all.MaxMeters) < 1e-7, $"{name}: four peaks a region give {four.MaxMeters * 1000:0.00000} mm, all give {all.MaxMeters * 1000:0.00000} mm");
        }
        Equal((true, false, false), (WingShapeRule.CouldPass(2.9e-3, 2.96e-3), WingShapeRule.CouldPass(2.9e-3, 2.94e-3), WingShapeRule.CouldPass(4e-3, 9e-3)), "only a peak that could pass a size matters");
        byte[] mine = FoilSource.PatchTipCap(Wing(150, 70, 40, -15, 0.11), "rounded", 0.5);
        int before = WingShapeDeviation.Measures;
        var asked = Enumerable.Range(0, 4).Select(_ => Task.Run(() => WingShapeDeviation.Measure(mine, 1.4e-6))).ToArray();
        Task.WaitAll(asked);
        Equal(before + 1, WingShapeDeviation.Measures, "four that ask at once get one measure");
    }

    private static void ShapeConsent()
    {
        const string Wing = "aaaa", Other = "bbbb";
        static CfdShapeDeviation Of(double mm) => new("structured", 5, true, null, [new CfdShapeRegion(WingShapeDeviation.Nose, mm / 1000, 0.1, 1, 0)], 1);
        var consent = SquaredTipConsent.Offer(Wing, Of(4.62))!;
        Equal(null, SquaredTipConsent.Offer(Wing, Of(2.9)), "nothing to agree to");
        Equal(null, WingShapeRule.SolveRefusal(Wing, Of(4.62), consent), "the wing and the distance that were shown");
        Equal(null, WingShapeRule.SolveRefusal(Wing, Of(4.55), new SquaredTipConsent(Wing, 4.6e-3)), "typed as it was shown");
        Equal(WingShapeCopy.Refusal(Of(4.62)), WingShapeRule.SolveRefusal(Wing, Of(4.62), null), "nobody asked");
        Equal("Not solved: you agreed to a squared tip 4.6 mm from your design, and the wing has changed since. Look at the wing again before you start.", WingShapeRule.SolveRefusal(Other, Of(4.62), consent), "another wing");
        Equal("Not solved: you agreed to a squared tip 4.6 mm from your design, and this mesh is 5.1 mm from it. Look at the wing again before you start.", WingShapeRule.SolveRefusal(Wing, Of(5.1), consent), "another distance");
        Equal("Not solved: you agreed to a squared tip 4.6 mm from your design, and the wing has changed since. Look at the wing again before you start.", WingShapeRule.SolveRefusal(Other, null, consent), "another wing that needs no asking");
        // A thinner first cell moves the wall by less than the consent allows.
        double[] walls = [.. new[] { 1.4e-6, 1.25e-6, 1.15e-6 }.Select(h => WingShapeRule.Worst(WingShapeDeviation.Measure(R37(), h))!.MaxMeters)];
        True(walls.Max() - walls.Min() < SquaredTipConsent.ToleranceMeters / 2, $"r37 at three first cells: {string.Join(", ", walls.Select(w => FormattableString.Invariant($"{w * 1000:0.0000} mm")))}");
    }

    /// <summary>A wall whose flat end alone stands 0.5 mm inside a drawn cap is seen from the wall too: under a cap 0.4 mm high the rim is on the drawing and the middle is not.</summary>
    private static void ShapeUnderACap()
    {
        byte[] source = FoilSource.PatchTipCap(Wing(150, 70, 40, -15, 0.11), "rounded", 0.25);
        var (y, sections, _) = StructuredWingMesh.Wall(source, 1.4e-6);
        double height = 0.25 * 0.5 * 0.070 * 0.11;
        // The drawn cap's own points taken away, what is left is what the wall's flat face sees: the cap's height above its middle.
        var seen = WingShapeDeviation.Between(source, y, sections, false, fromDrawing: false).Regions.Single(r => r.Region == WingShapeDeviation.Cap);
        True(Math.Abs(seen.MaxMeters - height) < 2e-5, $"the flat face under a cap {height * 1000:0.0000} mm high reads {seen.MaxMeters * 1000:0.0000} mm");
    }

    private static string Shape(CfdShapeDeviation shape) => string.Join(", ", shape.Regions.Select(r => FormattableString.Invariant($"{r.Region} {r.MaxMeters * 1000:0.0000} mm at {r.Eta:0.0000}/{r.ChordFraction:0.000}")));

    /// <summary>A wall cut 0.5 mm short is missed by the drawing's points only; one wall node 0.5 mm out is seen from the wall only.</summary>
    private static void ShapeEachWay()
    {
        byte[] source = Example();
        var (y, sections, _) = StructuredWingMesh.Wall(source, 1.4e-6);
        double half = y[^1];
        var cutY = y.Where(v => v < half - 5e-4).Append(half - 5e-4).ToList();
        var cut = Placement.PlacedSections(source, [.. cutY.Select(v => v / half)], [.. sections[0].Upper.Select(p => (p.X - sections[0].Upper[0].X) / (sections[0].Upper[^1].X - sections[0].Upper[0].X))]);
        double Worst(IReadOnlyList<double> at, IReadOnlyList<PlacedSection> wall) => WingShapeRule.Worst(WingShapeDeviation.Between(source, at, wall, false))!.MaxMeters;
        double shortBy = Worst(cutY, cut);
        True(Math.Abs(shortBy - 5e-4) < 5e-6, $"a wall 0.5 mm short reads {shortBy * 1000:0.0000} mm");
        var moved = sections.ToArray();
        int k = moved.Length / 2, i = moved[k].Upper.Count / 2;
        var upper = moved[k].Upper.ToArray();
        upper[i] = upper[i] with { Z = upper[i].Z + 5e-4 };
        moved[k] = moved[k] with { Upper = upper };
        double spike = Worst(y, moved);
        True(Math.Abs(spike - 5e-4) < 1e-5, $"one wall node 0.5 mm out reads {spike * 1000:0.0000} mm");
    }

    /// <summary>What is measured is what is meshed: every node of the wing patch below the tip plane is a point of the wall's section at its station,
    /// and every node in it lies in the flat face between the last section's two sides.</summary>
    private static void ShapeWallIsTheMesh()
    {
        foreach (var (name, source) in new[] { ("example", Example()), ("r37", R37()) })
        {
            var (y, sections, _) = StructuredWingMesh.Wall(source, 1.4e-6);
            var mesh = StructuredWingMesh.Build(source, 1.4e-6, new DomainExtents());
            var points = Enumerable.Range(0, y.Count).ToDictionary(k => y[k], k => sections[k].Upper.Concat(sections[k].Lower).ToArray());
            var wing = mesh.Patches.Single(p => p.Name == "wing");
            double worst = 0;
            foreach (int p in Enumerable.Range(mesh.FaceStart[wing.Start], mesh.FaceStart[wing.Start + wing.Count] - mesh.FaceStart[wing.Start]).Select(at => mesh.FaceNodes[at]).Distinct())
                if (mesh.Y[p] < y[^1]) worst = Math.Max(worst, points[mesh.Y[p]].Min(q => Math.Abs(q.X - mesh.X[p]) + Math.Abs(q.Z - mesh.Z[p])));
            var (above, below) = (sections[^1].Upper, sections[^1].Lower);
            double outside = 0;
            int inPlane = 0;
            foreach (int p in Enumerable.Range(mesh.FaceStart[wing.Start], mesh.FaceStart[wing.Start + wing.Count] - mesh.FaceStart[wing.Start]).Select(at => mesh.FaceNodes[at]).Distinct())
            {
                if (mesh.Y[p] < y[^1]) continue;
                inPlane++;
                static double At(IReadOnlyList<Point3> side, double x)
                {
                    int i = Math.Clamp(Enumerable.Range(1, side.Count - 1).FirstOrDefault(k => side[k].X >= x, side.Count - 1), 1, side.Count - 1);
                    return side[i - 1].Z + (side[i].Z - side[i - 1].Z) * Math.Clamp((x - side[i - 1].X) / (side[i].X - side[i - 1].X), 0, 1);
                }
                outside = Math.Max(outside, Math.Max(mesh.Y[p] - y[^1], Math.Max(Math.Max(above[0].X - mesh.X[p], mesh.X[p] - above[^1].X), Math.Max(mesh.Z[p] - At(above, mesh.X[p]), At(below, mesh.X[p]) - mesh.Z[p]))));
            }
            True(inPlane > 2 * above.Count && outside < 1e-9, $"{name}: {inPlane} nodes close the tip, the farthest {outside:R} m outside the wall's flat end");
            True(worst < 1e-9, $"{name}: a wall node of the mesh is {worst:R} m from the wall that is measured");
        }
        True(StructuredWingMesh.WallStandsFor(StructuredWingMesh.Revision, true) && StructuredWingMesh.WallStandsFor(StructuredWingMesh.Revision, false), "today's revision has today's wall");
        True(!StructuredWingMesh.WallStandsFor(4, true) && StructuredWingMesh.WallStandsFor(4, false) && !StructuredWingMesh.WallStandsFor(StructuredWingMesh.Revision + 1, false), "an adapted tip of revision 4, and a revision to come");
    }

    private static void ShapeRule()
    {
        static CfdShapeDeviation Of(double mm, string region = WingShapeDeviation.Nose, double? cap = null, string mesher = "structured") =>
            new(mesher, 5, true, cap, [new CfdShapeRegion(WingShapeDeviation.Inboard, 1e-7, 0, 0.5, 0.5), new CfdShapeRegion(region, mm / 1000, 0.1, 1, 0.01)], 1);
        foreach (var (mm, flagged, tip, asks) in new[] { (0.24, false, true, false), (0.26, true, true, false), (0.94, true, true, false), (0.96, true, false, false), (2.94, true, false, false), (2.96, true, false, true), (3.01, true, false, true) })
            Equal((flagged, tip, asks), (WingShapeRule.Flagged(Of(mm)), WingShapeRule.StatesTipQuantities(Of(mm)), WingShapeRule.NeedsAsking(Of(mm))), $"{mm} mm");
        Equal((false, false, false), (WingShapeRule.Flagged(null), WingShapeRule.StatesTipQuantities(null), WingShapeRule.NeedsAsking(null)), "not recorded");
        Equal(null, WingShapeCopy.Line(Of(0.24)), "no line");
        Equal("Solved on a squared tip, 10.4 mm from the design.", WingShapeCopy.Line(Of(10.4)), "a squared tip");
        Equal("Solved on a squared tip, 10.4 mm from the design (computed after the run).", WingShapeCopy.Line(Of(10.4), computedAfter: true), "derived");
        Equal("Solved with an open tip, 1.1 mm from the design.", WingShapeCopy.Line(Of(1.1, WingShapeDeviation.Cap)), "a missing cap");
        Equal("Solved on a shape 0.5 mm from the design.", WingShapeCopy.Line(Of(0.5, WingShapeDeviation.Inboard + "")), "not at the tip");
        Equal("Deviation from the design not recorded.", WingShapeCopy.Line(null), "unknown");
        string? Refusal(CfdShapeDeviation? a, CfdShapeDeviation? b) => WingShapeRule.ComparisonRefusal(("A", a), ("B", b));
        Equal(null, Refusal(Of(0.94), Of(0.2)), "both within 1 mm");
        Equal("Not compared: B was solved on a squared tip, 2.6 mm from the design.", Refusal(Of(0.2), Of(2.6)), "one over");
        Equal("Not compared: deviation from the design not recorded.", Refusal(Of(0.2), null), "one unknown");
        Equal("Not compared: the two runs were meshed by different meshers.", Refusal(Of(0.2), Of(0.2, mesher: "closing-tip")), "two meshers");
        const string Cap = WingShapeDeviation.Cap;
        Equal(null, Refusal(Of(1.1, Cap, 1), Of(1.4, Cap, 1)), "the same missing cap");
        Equal("Not compared: B was solved with an open tip, 3.9 mm from the design.", Refusal(Of(3.85, Cap, 1), Of(3.9, Cap, 1)), "the same missing cap over 3 mm");
        True(Refusal(Of(1.1, Cap, 1), Of(1.5, Cap, 1)) is not null && Refusal(Of(1.1, Cap, 1), Of(1.1, Cap, 0.5)) is not null && Refusal(Of(1.1, Cap, 1), Of(1.1)) is not null, "caps that differ");
        True(WingShapeCopy.Refusal(Of(10.4)).StartsWith("Not solved: the mesh would square off this tip, 10.4 mm from the design.", StringComparison.Ordinal), "the refusal");
    }

    private const string FoilR37PressureRecoveryGullSurfCarver = """
        foildsl "4.3"
        foil "Pressure-Recovery Gull Surf Carver" {
          units m
          half_span 0.450000000000000011102230246251565404236316680908203125 m
          evaluator "cfdw-cv" "2"
          symmetry mirror_y
          planform {
            leading cv { degree 3 knots [0, 0, 0, 0, 0.578125, 0.875, 0.984375, 1, 1, 1, 1] points [(0, 0), (0.1593691333333333570720924399211071431636810302734375, 0), (0.34652110000000002631992401802563108503818511962890625, 0.004971123515809062164139131567708318470977246761322021484375), (0.66467960000000003706333018271834589540958404541015625, 0.02178113705424374046959457018601824529469013214111328125), (0.870517299999999938364680929225869476795196533203125, 0.035985749978540891580447436126632965169847011566162109375), (0.9949911666666666487657266770838759839534759521484375, 0.05065966371072179452728079240841907449066638946533203125), (1, 0.058085628083618438821655871606708387844264507293701171875)] ids ["cv-0", "cv-1", "cv-2", "cv-3", "cv-4", "cv-5", "cv-6"] }
            trailing cv { degree 3 knots [0, 0, 0, 0, 0.578125, 0.875, 0.984375, 1, 1, 1, 1] points [(0, 0.11500000000000000499600361081320443190634250640869140625), (0.10625283333333333801729025935856043361127376556396484375, 0.11500000000000000499600361081320443190634250640869140625), (0.2619863000000000052835957831121049821376800537109375, 0.10717093673943416110017068376691895537078380584716796875), (0.62263239999999997476010094032972119748592376708984375, 0.0905726583838795951120204108519828878343105316162109375), (0.8439379000000000186076931640855036675930023193359375, 0.08596183990427801180356226495860028080642223358154296875), (0.99777777777777776346823657149798236787319183349609375, 0.0819319263374248818454503862085402943193912506103515625), (1, 0.06938393160665366765638140122973709367215633392333984375)] ids ["cv-0", "cv-1", "cv-2", "cv-3", "cv-4", "cv-5", "cv-6"] }
            corners { leading 0.00259 }
          }
          dihedral cv { degree 3 knots [0, 0, 0, 0, 0.3702623906705537759620483484468422830104827880859375, 0.6355685131195334403031438341713510453701019287109375, 0.81341107871720119693037531760637648403644561767578125, 0.92128279883381924975083165918476879596710205078125, 0.97667638483965013573850910688634030520915985107421875, 0.99708454810495628084510144617524929344654083251953125, 1, 1, 1, 1] points [(0, 0), (0.1234207968901845919873494494822807610034942626953125, 0), (0.32207966793002906769061155500821769237518310546875, -0.013031946254923397476854773913146345876157283782958984375), (0.6056717941690961115597247044206596910953521728515625, -0.0172860612755030319809268490871545509435236454010009765625), (0.7906819635568513859880113159306347370147705078125, -0.0136399220858271254253057946925764554180204868316650390625), (0.90817018746355682168314160662703216075897216796875, -0.0221475099489723582790734468517257482744753360748291015625), (0.958136377259475313650227690231986343860626220703125, -0.0288321319897886611804960210747594828717410564422607421875), (0.99125364431486884253530433852574788033962249755859375, -0.034536271735115357806034097620795364491641521453857421875), (0.9990281827016520566075996612198650836944580078125, -0.03531750017150576959057417525400524027645587921142578125), (1, -0.0354157680710782962751892455344204790890216827392578125)] ids ["cv-0", "cv-1", "cv-2", "cv-3", "cv-4", "cv-5", "cv-6", "cv-7", "cv-8", "cv-9"] }
          twist cv { degree 3 knots [0, 0, 0, 0, 0.3702623906705537759620483484468422830104827880859375, 0.6355685131195334403031438341713510453701019287109375, 0.81341107871720119693037531760637648403644561767578125, 0.92128279883381924975083165918476879596710205078125, 0.97667638483965013573850910688634030520915985107421875, 0.99708454810495628084510144617524929344654083251953125, 1, 1, 1, 1] points [(0, 0), (0.1234207968901845919873494494822807610034942626953125, 0), (0.335276967930029090592114471292006783187389373779296875, -0.03504702533419205845444110991593333892524242401123046875), (0.60641399416909613773185583340818993747234344482421875, -0.182159133927561722732235693911206908524036407470703125), (0.79008746355685133266888442449271678924560546875, -0.34704549141842966353266319856629706919193267822265625), (0.90379008746355682379913787372061051428318023681640625, -0.47552052349791795737843358438112773001194000244140625), (0.96501457725947525911891489158733747899532318115234375, -0.553062177668742993574824140523560345172882080078125), (0.99125364431486884253530433852574788033962249755859375, -0.58808634175839846758293560924357734620571136474609375), (0.9990281827016520566075996612198650836944580078125, -0.5986703605193681720919585131923668086528778076171875), (1, -0.59999999999999997779553950749686919152736663818359375)] ids ["cv-0", "cv-1", "cv-2", "cv-3", "cv-4", "cv-5", "cv-6", "cv-7", "cv-8", "cv-9"] }
          thickness cv { degree 3 knots [0, 0, 0, 0, 0.3702623906705537759620483484468422830104827880859375, 0.6355685131195334403031438341713510453701019287109375, 0.81341107871720119693037531760637648403644561767578125, 0.92128279883381924975083165918476879596710205078125, 0.97667638483965013573850910688634030520915985107421875, 0.99708454810495628084510144617524929344654083251953125, 1, 1, 1, 1] points [(0, 0.125), (0.1234207968901845919873494494822807610034942626953125, 0.125), (0.335276967930029090592114471292006783187389373779296875, 0.1137699631831869673259660658004577271640300750732421875), (0.60641399416909613773185583340818993747234344482421875, 0.1070409192995313840679472150441142730414867401123046875), (0.79008746355685133266888442449271678924560546875, 0.095434724202594356512463491526432335376739501953125), (0.90379008746355682379913787372061051428318023681640625, 0.08783018776374439118281856053727096877992153167724609375), (0.96501457725947525911891489158733747899532318115234375, 0.08553205653766567106988105706477654166519641876220703125), (0.99125364431486884253530433852574788033962249755859375, 0.08516408493087897213502657223216374404728412628173828125), (0.9990281827016520566075996612198650836944580078125, 0.08513879759801216973169601942572626285254955291748046875), (1, 0.08513847777121517912402026695417589507997035980224609375)] ids ["cv-0", "cv-1", "cv-2", "cv-3", "cv-4", "cv-5", "cv-6", "cv-7", "cv-8", "cv-9"] }
          profiles {
            profile "cfdw-glide-root-115" {
              upper cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.142857142857142849212692681248881854116916656494140625, 0.28571428571428569842538536249776370823383331298828125, 0.428571428571428547638078043746645562350749969482421875, 0.5714285714285713968507707249955274164676666259765625, 0.71428571428571430157461463750223629176616668701171875, 0.85714285714285709527615608749329112470149993896484375, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, 0.005581506201826632630746960472833961830474436283111572265625), (0.004081632653061223990620387525041223852895200252532958984375, 0.016736608411854210498592721023669582791626453399658203125), (0.022448979591836733249454738370332051999866962432861328125, 0.033491522252344696486403563540079630911350250244140625), (0.0714285714285714246063463406244409270584583282470703125, 0.0558929358985945368143433142904541455209255218505859375), (0.1734693877551020391170055745533318258821964263916015625, 0.0810537793752169333227897141114226542413234710693359375), (0.334976988823142696194423706401721574366092681884765625, 0.0932442550653409807370763928702217526733875274658203125), (0.56081525312294544516333871797542087733745574951171875, 0.09122287968441815386722026914867456071078777313232421875), (0.6965811965811965489336898826877586543560028076171875, 0.037639710716633793807783803231359343044459819793701171875), (0.82314266929651547233248720658593811094760894775390625, 0.02284681130834977091925708236885839141905307769775390625), (0.9428571428571428381104624349973164498805999755859375, 0.006976427376419540825336351730356909683905541896820068359375), (1, 0)] ids ["cv-0","cv-1","cv-2","cv-3","cv-4","cv-5","cv-6","cv-7","cv-8","cv-9","cv-10","cv-11"] }
              lower cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.142857142857142849212692681248881854116916656494140625, 0.28571428571428569842538536249776370823383331298828125, 0.428571428571428547638078043746645562350749969482421875, 0.5714285714285713968507707249955274164676666259765625, 0.71428571428571430157461463750223629176616668701171875, 0.85714285714285709527615608749329112470149993896484375, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, -0.003578421677153624004541487835240332060493528842926025390625), (0.004081632653061223990620387525041223852895200252532958984375, -0.0107441262387303303194041603774167015217244625091552734375), (0.022448979591836733249454738370332051999866962432861328125, -0.0211146431621446577231449026612608577124774456024169921875), (0.0714285714285714246063463406244409270584583282470703125, -0.032802098340774264728647580113829462788999080657958984375), (0.1734693877551020391170055745533318258821964263916015625, -0.038445539488952969187085528801617329008877277374267578125), (0.334976988823142696194423706401721574366092681884765625, -0.03238001314924392193272950635218876414000988006591796875), (0.56081525312294544516333871797542087733745574951171875, -0.0198882314266929649537729574149125255644321441650390625), (0.6965811965811965489336898826877586543560028076171875, -0.001506219657147250291784335018974161357618868350982666015625), (0.82314266929651547233248720658593811094760894775390625, 0.0011008750590050298857891508674811120727099478244781494140625), (0.9428571428571428381104624349973164498805999755859375, 0.0010219177340879022353181682092326809652149677276611328125), (1, 0)] ids ["cv-0","cv-1","cv-2","cv-3","cv-4","cv-5","cv-6","cv-7","cv-8","cv-9","cv-10","cv-11"] }
              closure closed
              provenance "gen:cfdw-surf-118 modified"
            }
            profile "cfdw-dw-105" {
              upper cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.1666666666666666574148081281236954964697360992431640625, 0.333333333333333314829616256247390992939472198486328125, 0.5, 0.66666666666666662965923251249478198587894439697265625, 0.83333333333333337034076748750521801412105560302734375, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, 0.0065178031588462061185484941461254493333399295806884765625), (0.00555555555555555490021557574209509766660630702972412109375, 0.0195128244216701031421568046653192141093313694000244140625), (0.03055555555555555802271783250034786760807037353515625, 0.039090369826981337386673232003886369056999683380126953125), (0.09722222222222220988641083749826066195964813232421875, 0.065275590899767810260101441599545069038867950439453125), (0.236111111111111104943205418749130330979824066162109375, 0.0914797616777604793991685028231586329638957977294921875), (0.430555555555555524716027093745651654899120330810546875, 0.09061749325665664767104345855841529555618762969970703125), (0.63055555555555542479595487748156301677227020263671875, 0.059829046950471698185225477573112584650516510009765625), (0.8055555555555555802271783250034786760807037353515625, 0.027891621607411633265716233154307701624929904937744140625), (0.9333333333333333481363069950020872056484222412109375, 0.00814039192200190393766678909059919533319771289825439453125), (1, 0)] ids ["cv-0","cv-1","cv-2","cv-3","cv-4","cv-5","cv-6","cv-7","cv-8","cv-9","cv-10"] }
              lower cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.1666666666666666574148081281236954964697360992431640625, 0.333333333333333314829616256247390992939472198486328125, 0.5, 0.66666666666666662965923251249478198587894439697265625, 0.83333333333333337034076748750521801412105560302734375, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, -0.00417940358691797075874063693845528177917003631591796875), (0.00555555555555555490021557574209509766660630702972412109375, -0.01252406370545275197947443501789166475646197795867919921875), (0.03055555555555555802271783250034786760807037353515625, -0.024501079238167432217121444182339473627507686614990234375), (0.09722222222222220988641083749826066195964813232421875, -0.0369544465558023504936357994665740989148616790771484375), (0.236111111111111104943205418749130330979824066162109375, -0.037687066959259045428876078176472219638526439666748046875), (0.430555555555555524716027093745651654899120330810546875, -0.0194232256265784268556284786200194503180682659149169921875), (0.63055555555555542479595487748156301677227020263671875, -0.0028448040720911124158709615272755399928428232669830322265625), (0.8055555555555555802271783250034786760807037353515625, 0.00097122160899800065968212603451092945761047303676605224609375), (0.9333333333333333481363069950020872056484222412109375, 0.00118031497165869102283775049500036402605473995208740234375), (1, 0)] ids ["cv-0","cv-1","cv-2","cv-3","cv-4","cv-5","cv-6","cv-7","cv-8","cv-9","cv-10"] }
              closure closed
              provenance "gen:cfdw-surf-118"
            }
            profile "cfdw-tip-ramp-084" {
              upper cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.1666666666666666574148081281236954964697360992431640625, 0.333333333333333314829616256247390992939472198486328125, 0.5, 0.66666666666666662965923251249478198587894439697265625, 0.83333333333333337034076748750521801412105560302734375, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, 0.004912093218712046925611414138757027103565633296966552734375), (0.00555555555555555490021557574209509766660630702972412109375, 0.01476054245111864393624756530698505230247974395751953125), (0.03055555555555555802271783250034786760807037353515625, 0.02988865047986645484545675799381569959223270416259765625), (0.09722222222222220988641083749826066195964813232421875, 0.05261871174107866921954013150752871297299861907958984375), (0.236111111111111104943205418749130330979824066162109375, 0.08153027094464783408600538905375287868082523345947265625), (0.430555555555555524716027093745651654899120330810546875, 0.08804099180893364129385503247249289415776729583740234375), (0.63055555555555542479595487748156301677227020263671875, 0.05148939113525861921427662082351162098348140716552734375), (0.8055555555555555802271783250034786760807037353515625, 0.0173748573171113827873224266795659787021577358245849609375), (0.9333333333333333481363069950020872056484222412109375, 0.004077075676807255522060557950680959038436412811279296875), (1, 0)] ids ["cv-0","cv-1","cv-2","cv-3","cv-4","cv-5","cv-6","cv-7","cv-8","cv-9","cv-10"] }
              lower cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.1666666666666666574148081281236954964697360992431640625, 0.333333333333333314829616256247390992939472198486328125, 0.5, 0.66666666666666662965923251249478198587894439697265625, 0.83333333333333337034076748750521801412105560302734375, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, -0.003576015817370097049643362652204814366996288299560546875), (0.00555555555555555490021557574209509766660630702972412109375, -0.0107668995737654794864202045800993801094591617584228515625), (0.03055555555555555802271783250034786760807037353515625, -0.0211400815643021967871195698762676329351961612701416015625), (0.09722222222222220988641083749826066195964813232421875, -0.033012437295055659103315548463797313161194324493408203125), (0.236111111111111104943205418749130330979824066162109375, -0.040777237490182034751473594269555178470909595489501953125), (0.430555555555555524716027093745651654899120330810546875, -0.038440827988363172884600515999409253709018230438232421875), (0.63055555555555542479595487748156301677227020263671875, -0.02354792686671262902375900694096344523131847381591796875), (0.8055555555555555802271783250034786760807037353515625, -0.01007811706559900988278144495779997669160366058349609375), (0.9333333333333333481363069950020872056484222412109375, -0.003003421144812533534473875107551066321320831775665283203125), (1, 0)] ids ["cv-0","cv-1","cv-2","cv-3","cv-4","cv-5","cv-6","cv-7","cv-8","cv-9","cv-10"] }
              closure closed
              provenance "gen:cfdw-glide-root-115"
            }
          }
          sections { at root profile "cfdw-glide-root-115" at 55% profile "cfdw-dw-105" at tip profile "cfdw-tip-ramp-084" }
          tip open
        }
        """;

    private const string Foil1EllipticalAnhedralWaveCarver = """
        foildsl "4.3"
        foil "Elliptical Anhedral Wave Carver" {
          units m
          half_span 0.45 m
          evaluator "cfdw-cv" "2"
          symmetry mirror_y
          planform {
            leading cv { degree 3 knots [0, 0, 0, 0, 0.578125, 0.875, 0.984375, 1, 1, 1, 1] points [(0, 0), (0.12687153333333334170873740731622092425823211669921875, 0), (0.380281700000000000283506551568279974162578582763671875, 0.01072598418435130075698769047676250920630991458892822265625), (0.71614299999999986301446597281028516590595245361328125, 0.0312023980703624859156519733005552552640438079833984375), (0.953125, 0.05801704962958846578668925531019340269267559051513671875), (0.99777777777777776346823657149798236787319183349609375, 0.07517745372515695356785414560363278724253177642822265625), (1, 0.0783463133090878394160228026521508581936359405517578125)] ids ["cv-0", "cv-1", "cv-2", "cv-3", "cv-4", "cv-5", "cv-6"] }
            trailing cv { degree 3 knots [0, 0, 0, 0, 0.578125, 0.875, 0.984375, 1, 1, 1, 1] points [(0, 0.1499999999999999944488848768742172978818416595458984375), (0.0685579333333333484912230915142572484910488128662109375, 0.1499999999999999944488848768742172978818416595458984375), (0.34199129999999999807158701514708809554576873779296875, 0.123701233162714918645264106089598499238491058349609375), (0.58225110000000002141717914128093980252742767333984375, 0.11006452020211170139685208368973690085113048553466796875), (0.822510799999999875353751122020184993743896484375, 0.101299192221667500035664488677866756916046142578125), (0.993695866666666649535955002647824585437774658203125, 0.09929085171495848072265033579242299310863018035888671875), (1, 0.08936130303951146658381077259036828763782978057861328125)] ids ["cv-0", "cv-1", "cv-2", "cv-3", "cv-4", "cv-5", "cv-6"] }
          }
          dihedral cv { degree 3 knots [0, 0, 0, 0, 0.3702623906705537759620483484468422830104827880859375, 0.6355685131195334403031438341713510453701019287109375, 0.81341107871720119693037531760637648403644561767578125, 0.92128279883381924975083165918476879596710205078125, 0.97667638483965013573850910688634030520915985107421875, 0.99708454810495628084510144617524929344654083251953125, 1, 1, 1, 1] points [(0, 0), (0.1234207968901845919873494494822807610034942626953125, 0), (0.335276967930029090592114471292006783187389373779296875, -0.00194015867686443232824344828912899174611084163188934326171875), (0.60641399416909613773185583340818993747234344482421875, -0.010084097605706728029151264536267262883484363555908203125), (0.79008746355685133266888442449271678924560546875, -0.0192119963112889202694333334875409491360187530517578125), (0.90379008746355682379913787372061051428318023681640625, -0.0263242104256855048716179368284429074265062808990478515625), (0.96501457725947525911891489158733747899532318115234375, -0.030616817621970847385082237224196433089673519134521484375), (0.99125364431486884253530433852574788033962249755859375, -0.03255571072946017441296362449065782129764556884765625), (0.9990281827016520566075996612198650836944580078125, -0.03314162852531822578416864644168526865541934967041015625), (1, -0.0332152356731674480716520747591857798397541046142578125)] ids ["cv-0", "cv-1", "cv-2", "cv-3", "cv-4", "cv-5", "cv-6", "cv-7", "cv-8", "cv-9"] }
          twist cv { degree 3 knots [0, 0, 0, 0, 0.3702623906705537759620483484468422830104827880859375, 0.6355685131195334403031438341713510453701019287109375, 0.81341107871720119693037531760637648403644561767578125, 0.92128279883381924975083165918476879596710205078125, 0.97667638483965013573850910688634030520915985107421875, 0.99708454810495628084510144617524929344654083251953125, 1, 1, 1, 1] points [(0, 0), (0.1234207968901845919873494494822807610034942626953125, 0), (0.335276967930029090592114471292006783187389373779296875, -0.05841170889032010204999778579804114997386932373046875), (0.60641399416909613773185583340818993747234344482421875, -0.3035985565459362600648773877765052020549774169921875), (0.79008746355685133266888442449271678924560546875, -0.57840915236404943922110533094382844865322113037109375), (0.90379008746355682379913787372061051428318023681640625, -0.792534205829863225289955153129994869232177734375), (0.96501457725947525911891489158733747899532318115234375, -0.9217702961145717299729085425497032701969146728515625), (0.99125364431486884253530433852574788033962249755859375, -0.9801439029306642236605284779216162860393524169921875), (0.9990281827016520566075996612198650836944580078125, -0.9977839341989469534865975219872780144214630126953125), (1, -1)] ids ["cv-0", "cv-1", "cv-2", "cv-3", "cv-4", "cv-5", "cv-6", "cv-7", "cv-8", "cv-9"] }
          thickness cv { degree 3 knots [0, 0, 0, 0, 0.3702623906705537759620483484468422830104827880859375, 0.6355685131195334403031438341713510453701019287109375, 0.81341107871720119693037531760637648403644561767578125, 0.92128279883381924975083165918476879596710205078125, 0.97667638483965013573850910688634030520915985107421875, 0.99708454810495628084510144617524929344654083251953125, 1, 1, 1, 1] points [(0, 0.117986468395476773451946428394876420497894287109375), (0.1234207968901845919873494494822807610034942626953125, 0.117986468395476773451946428394876420497894287109375), (0.335276967930029090592114471292006783187389373779296875, 0.10939490378841028317413730519547243602573871612548828125), (0.60641399416909613773185583340818993747234344482421875, 0.1041452148365131502583125211458536796271800994873046875), (0.79008746355685133266888442449271678924560546875, 0.0940734656093396015563712353468872606754302978515625), (0.90379008746355682379913787372061051428318023681640625, 0.08747431891558694883048730162045103497803211212158203125), (0.96501457725947525911891489158733747899532318115234375, 0.0854800218003928247156864017597399652004241943359375), (0.99125364431486884253530433852574788033962249755859375, 0.085160699428562802726361269378685392439365386962890625), (0.9990281827016520566075996612198650836944580078125, 0.085138755313964420423644696711562573909759521484375), (1, 0.08513847777121517912402026695417589507997035980224609375)] ids ["cv-0", "cv-1", "cv-2", "cv-3", "cv-4", "cv-5", "cv-6", "cv-7", "cv-8", "cv-9"] }
          profiles {
            profile "cfdw-surf-118" {
              upper cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.1666666666666666574148081281236954964697360992431640625, 0.333333333333333314829616256247390992939472198486328125, 0.5, 0.66666666666666662965923251249478198587894439697265625, 0.83333333333333337034076748750521801412105560302734375, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, 0.0065178031588462061185484941461254493333399295806884765625), (0.00555555555555555490021557574209509766660630702972412109375, 0.0195128244216701031421568046653192141093313694000244140625), (0.03055555555555555802271783250034786760807037353515625, 0.039090369826981337386673232003886369056999683380126953125), (0.09722222222222220988641083749826066195964813232421875, 0.065275590899767810260101441599545069038867950439453125), (0.236111111111111104943205418749130330979824066162109375, 0.0914797616777604793991685028231586329638957977294921875), (0.430555555555555524716027093745651654899120330810546875, 0.09061749325665664767104345855841529555618762969970703125), (0.63055555555555542479595487748156301677227020263671875, 0.059829046950471698185225477573112584650516510009765625), (0.8055555555555555802271783250034786760807037353515625, 0.027891621607411633265716233154307701624929904937744140625), (0.9333333333333333481363069950020872056484222412109375, 0.00814039192200190393766678909059919533319771289825439453125), (1, 0)] ids ["cv-0","cv-1","cv-2","cv-3","cv-4","cv-5","cv-6","cv-7","cv-8","cv-9","cv-10"] }
              lower cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.1666666666666666574148081281236954964697360992431640625, 0.333333333333333314829616256247390992939472198486328125, 0.5, 0.66666666666666662965923251249478198587894439697265625, 0.83333333333333337034076748750521801412105560302734375, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, -0.00417940358691797075874063693845528177917003631591796875), (0.00555555555555555490021557574209509766660630702972412109375, -0.01252406370545275197947443501789166475646197795867919921875), (0.03055555555555555802271783250034786760807037353515625, -0.024501079238167432217121444182339473627507686614990234375), (0.09722222222222220988641083749826066195964813232421875, -0.0369544465558023504936357994665740989148616790771484375), (0.236111111111111104943205418749130330979824066162109375, -0.037687066959259045428876078176472219638526439666748046875), (0.430555555555555524716027093745651654899120330810546875, -0.0194232256265784268556284786200194503180682659149169921875), (0.63055555555555542479595487748156301677227020263671875, -0.0028448040720911124158709615272755399928428232669830322265625), (0.8055555555555555802271783250034786760807037353515625, 0.00097122160899800065968212603451092945761047303676605224609375), (0.9333333333333333481363069950020872056484222412109375, 0.00118031497165869102283775049500036402605473995208740234375), (1, 0)] ids ["cv-0","cv-1","cv-2","cv-3","cv-4","cv-5","cv-6","cv-7","cv-8","cv-9","cv-10"] }
              closure closed
              provenance "gen:cfdw-surf-118"
            }
            profile "cfdw-dw-105" {
              upper cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.1666666666666666574148081281236954964697360992431640625, 0.333333333333333314829616256247390992939472198486328125, 0.5, 0.66666666666666662965923251249478198587894439697265625, 0.83333333333333337034076748750521801412105560302734375, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, 0.00645118842045455838374312662608645041473209857940673828125), (0.00555555555555555490021557574209509766660630702972412109375, 0.0196978670163355691624662568983694654889404773712158203125), (0.03055555555555555802271783250034786760807037353515625, 0.038286367650454351807542963115338352508842945098876953125), (0.0915805022156573056424377909934264607727527618408203125, 0.064139882422907523729094236841774545609951019287109375), (0.23732151649433774753816805969108827412128448486328125, 0.09211345039120655275866056399536319077014923095703125), (0.43279172821270306403818040053010918200016021728515625, 0.09018385720123385518309788722035591490566730499267578125), (0.63318562284588875144208941492252051830291748046875, 0.059416847687825090351676493582999682985246181488037109375), (0.80108321024126050158287171143456362187862396240234375, 0.02862317254328457238887750690992106683552265167236328125), (0.9333333333333333481363069950020872056484222412109375, 0.00812266978889231335003717759946084697730839252471923828125), (1, 0)] ids ["cv-0","cv-1","cv-2","cv-3","cv-4","cv-5","cv-6","cv-7","cv-8","cv-9","cv-10"] }
              lower cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.1666666666666666574148081281236954964697360992431640625, 0.333333333333333314829616256247390992939472198486328125, 0.5, 0.66666666666666662965923251249478198587894439697265625, 0.83333333333333337034076748750521801412105560302734375, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, -0.004124431987751126134356116637036393512971699237823486328125), (0.00555555555555555490021557574209509766660630702972412109375, -0.0126845114964633763621204565197331248782575130462646484375), (0.03055555555555555802271783250034786760807037353515625, -0.0238538786336686507716375871268610353581607341766357421875), (0.0915805022156573056424377909934264607727527618408203125, -0.03683347667791202206810652342028333805501461029052734375), (0.23732151649433774753816805969108827412128448486328125, -0.037960704412395816775838142120846896432340145111083984375), (0.43279172821270306403818040053010918200016021728515625, -0.0189031805702664264245971281752645154483616352081298828125), (0.63318562284588875144208941492252051830291748046875, -0.00298524075268648270142790579484426416456699371337890625), (0.80108321024126050158287171143456362187862396240234375, 0.00093169522874704991007022147897487229784019291400909423828125), (0.9333333333333333481363069950020872056484222412109375, 0.0011983520024786147202544572820670509827323257923126220703125), (1, 0)] ids ["cv-0","cv-1","cv-2","cv-3","cv-4","cv-5","cv-6","cv-7","cv-8","cv-9","cv-10"] }
              closure closed
              provenance "gen:cfdw-surf-118"
            }
            profile "cfdw-tip-ramp-084" {
              upper cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.1666666666666666574148081281236954964697360992431640625, 0.333333333333333314829616256247390992939472198486328125, 0.5, 0.66666666666666662965923251249478198587894439697265625, 0.83333333333333337034076748750521801412105560302734375, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, 0.003868956829530353046242563408441128558479249477386474609375), (0.00555555555555555490021557574209509766660630702972412109375, 0.01159498555256152467485275536773769999854266643524169921875), (0.03055555555555555802271783250034786760807037353515625, 0.023506013512819008692833477880412829108536243438720703125), (0.09722222222222220988641083749826066195964813232421875, 0.04116257890186568457746574267730466090142726898193359375), (0.236111111111111104943205418749130330979824066162109375, 0.060682592062999141102608291475917212665081024169921875), (0.430555555555555524716027093745651654899120330810546875, 0.060140301691080345902751247422202141024172306060791015625), (0.63055555555555542479595487748156301677227020263671875, 0.0348447547635970245050174298739875666797161102294921875), (0.8055555555555555802271783250034786760807037353515625, 0.01273371804662966517984745706826288369484245777130126953125), (0.9333333333333333481363069950020872056484222412109375, 0.0030068704210047124576743460266925467294640839099884033203125), (1, 0)] ids ["cv-0","cv-1","cv-2","cv-3","cv-4","cv-5","cv-6","cv-7","cv-8","cv-9","cv-10"] }
              lower cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.1666666666666666574148081281236954964697360992431640625, 0.333333333333333314829616256247390992939472198486328125, 0.5, 0.66666666666666662965923251249478198587894439697265625, 0.83333333333333337034076748750521801412105560302734375, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, -0.0028010047527929917386690927827430641627870500087738037109375), (0.00555555555555555490021557574209509766660630702972412109375, -0.008397767325333448107382849912028177641332149505615234375), (0.03055555555555555802271783250034786760807037353515625, -0.0165710049682209238641750204124036827124655246734619140625), (0.09722222222222220988641083749826066195964813232421875, -0.02602915794100603419369832636220962740480899810791015625), (0.236111111111111104943205418749130330979824066162109375, -0.0310468476583047048311669868780882097780704498291015625), (0.430555555555555524716027093745651654899120330810546875, -0.025200701688673714240263024066734942607581615447998046875), (0.63055555555555542479595487748156301677227020263671875, -0.01434361573484869804839814122487950953654944896697998046875), (0.8055555555555555802271783250034786760807037353515625, 0.00097122160899800065968212603451092945761047303676605224609375), (0.9333333333333333481363069950020872056484222412109375, -0.0019406577338946322773549635343215413740836083889007568359375), (1, 0)] ids ["cv-0","cv-1","cv-2","cv-3","cv-4","cv-5","cv-6","cv-7","cv-8","cv-9","cv-10"] }
              closure closed
              provenance "gen:cfdw-tip-ramp-084"
            }
          }
          sections { at root profile "cfdw-surf-118" at 55% profile "cfdw-dw-105" at tip profile "cfdw-tip-ramp-084" }
          tip open
        }
        """;

    /// <summary>The real faces file takes seconds to write, so a cancel is seen inside a file, not only between files.</summary>
    private static void WriteCancelled()
    {
        var mesh = new StructuredWingMeshData
        {
            X = new double[500_000], Y = new double[500_000], Z = new double[500_000], FaceStart = [0], FaceNodes = [], Owner = [], Neighbour = [],
            Patches = [], Cells = 0, WingStations = 0, Stations = 0, WallNodesPerSection = 0, TipChordMeters = 0,
            CellColumn = [], RadialCells = 0, CoreColumnStart = 0, CoreCells = 0
        };
        using var cancel = new CancellationTokenSource();
        var written = new StringWriter();
        bool stopped = false;
        try { StructuredWingMesh.Write(mesh, _ => { cancel.Cancel(); return written; }, cancel.Token); }
        catch (OperationCanceledException) { stopped = true; }
        True(stopped && written.GetStringBuilder().Length < 1_000_000, $"stopped {stopped} after {written.GetStringBuilder().Length} characters of about 4,000,000");
    }

    private static byte[] Example() => File.ReadAllBytes(Path.Combine(PlacementTests.RepoRoot(), "src", "CfdWorkbench.Desktop", "Assets", "example.foil"));

    /// <summary>
    /// The example wing with taper, sweep (the tip's leading edge aft of the root's), dihedral (its height) and one thickness (lengths in
    /// mm). The first two control points hold the root's value: the product refuses a wing with a kink there. Every mesh check ran on the example alone, a constant chord, and any tapered wing failed the gate: an 80 mm tip
    /// gave an aspect ratio of 2426 (found while closing FR-077).
    /// </summary>
    private static byte[] Wing(double root, double tip, double sweep, double dihedral, double thickness)
    {
        double[] eta = [0, 0.1, 0.3, 0.5, 0.7, 0.9, 1];
        static double Share(double e) => Math.Max(0, (e - 0.1) / 0.9);
        string Points(Func<double, double> v) => "points [" + string.Join(", ", eta.Select(e => FormattableString.Invariant($"({e:0.####}, {v(e):0.####})"))) + "]";
        string text = System.Text.Encoding.UTF8.GetString(Example());
        foreach (var (curve, value) in new (string, Func<double, double>)[]
            { ("leading cv", e => sweep * Share(e)), ("trailing cv", e => root + (sweep + tip - root) * Share(e)), ("dihedral cv", e => dihedral * Share(e)), ("thickness cv", _ => thickness) })
        {
            int at = text.IndexOf("points [", text.IndexOf(curve, StringComparison.Ordinal), StringComparison.Ordinal), end = text.IndexOf(']', at) + 1;
            text = text[..at] + Points(value) + text[end..];
        }
        return System.Text.Encoding.UTF8.GetBytes(text);
    }

    /// <summary>The ITTC viscosity of salt water (35 g/kg) at 15 and 20 C, as the product's water table gives it (m2/s).</summary>
    private const double SaltNu15 = 1.1892e-6, SaltNu20 = 1.0508e-6, SaltNu25 = 9.3713e-7, FreshNu25 = 8.9266e-7;

    /// <summary>The product's first-cell height at 30 knots in salt water at 15 C.</summary>
    private static readonly double Thin = StructuredWingMesh.FirstLayerHeightFor(30 * DisciplinePresets.KnotsToMps, SaltNu15);

    /// <summary>FR-077: the layer follows speed over viscosity, so warm water thins it at a speed cool water does not.</summary>
    private static void FirstLayerHeight()
    {
        static double At(double knots, double nu) => StructuredWingMesh.FirstLayerHeightFor(knots * DisciplinePresets.KnotsToMps, nu);
        foreach (double knots in new[] { 6.0, 8, 25 }) Equal(1.4e-6, At(knots, SaltNu15), $"{knots} knots at 15 C");
        foreach (double knots in new[] { 26.0, 30 }) Equal(1.25e-6, At(knots, SaltNu15), $"{knots} knots at 15 C");
        Equal(1.25e-6, At(25, SaltNu20), "25 knots at 20 C");
        // FR-082: above the thin cell's own checked point (30 knots in salt water at 15 C, and 0.1 %) the cell is thinner still, so
        // every case at or below it keeps its mesh (Ruling 347 item 9). Run def899b6's point (25 knots, 25 C salt) is above it.
        double thinMax = 30 * DisciplinePresets.KnotsToMps / SaltNu15 * 1.001;
        Equal(1.25e-6, StructuredWingMesh.FirstLayerHeightFor(thinMax, 1.0), "at the thin cell's checked point");
        Equal(StructuredWingMesh.ThinnerFirstLayerHeightMeters, StructuredWingMesh.FirstLayerHeightFor(thinMax * (1 + 1e-9), 1.0), "just above it");
        True(StructuredWingMesh.ThinnerFirstLayerHeightMeters < 1.25e-6, $"the thinner cell {StructuredWingMesh.ThinnerFirstLayerHeightMeters:R} is under the thin one");
        Equal(StructuredWingMesh.ThinnerFirstLayerHeightMeters, At(25, SaltNu25), "25 knots in 25 C salt");
        // Ruling 363 §2.3: operating-point sizing caps at ThinnerFirstLayerHeightMeters (1.15 um, for its survey coverage: <c>SurveyPasses</c>) paired with
        // SpaldingAllYPlus, while explicit 1.00 um mesher support (FinestFirstLayerHeightMeters) stays intact for direct mesher probes.
        Equal(StructuredWingMesh.ThinnerFirstLayerHeightMeters, At(30, SaltNu20), "30 knots in 20 C salt capped at 1.15 um");
        Equal(StructuredWingMesh.ThinnerFirstLayerHeightMeters, At(25, FreshNu25), "25 knots in 25 C fresh capped at 1.15 um");
        foreach (double alpha in new[] { -6.0, 0, 3, 6 })
            Equal(StructuredWingMesh.ThinnerFirstLayerHeightMeters, StructuredWingMesh.FirstLayerHeightFor(25 * DisciplinePresets.KnotsToMps, SaltNu25, alpha), $"R1-R4's point at {alpha} degrees");
        Equal(1.4e-6, StructuredWingMesh.FirstLayerHeightFor(25 * DisciplinePresets.KnotsToMps, SaltNu15, 6), "run e272b6f4's point (25 knots, 15 C, 6 degrees)");
        Equal(1.25e-6, StructuredWingMesh.FirstLayerHeightFor(30 * DisciplinePresets.KnotsToMps, SaltNu15, 6), "the Ruling 343 point (30 knots, 15 C, 6 degrees)");
        Equal(StructuredWingMesh.ThinnerFirstLayerHeightMeters, StructuredWingMesh.FirstLayerHeightFor(25 * DisciplinePresets.KnotsToMps, SaltNu25, 10), "R1's point at 10 degrees capped at 1.15 um");
        Equal(StructuredWingMesh.FirstLayerHeightFor(25 * DisciplinePresets.KnotsToMps, SaltNu25, -10), StructuredWingMesh.FirstLayerHeightFor(25 * DisciplinePresets.KnotsToMps, SaltNu25, 10), "-10 thins as +10");
        // The anchor: R1's p95 on 1.15 um at its own point.
        True(Math.Abs(StructuredWingMesh.ModelledP95(1.15e-6, 1.37239e7, 3) - 0.929) < 1e-12, "the model reads R1's 0.929 at R1");

        // Ruling 363 §2.4 & #92: RequiresSpaldingWallLaw preserves WallResolved (false) on all proven points including R1-R4,
        // and selects SpaldingAllYPlus (true) outside WallResolved's proven domain.
        foreach (double alpha in new[] { -6.0, -3.0, 0.0, 3.0, 6.0 })
            Equal(false, StructuredWingMesh.RequiresSpaldingWallLaw(25 * DisciplinePresets.KnotsToMps, SaltNu25, alpha), $"R1-R4 salt 25 C at {alpha} deg stays WallResolved");
        Equal(false, StructuredWingMesh.RequiresSpaldingWallLaw(10 * DisciplinePresets.KnotsToMps, SaltNu15, 8.0), "10 kn 8 deg 15 C salt (1.40 um) stays WallResolved");
        Equal(false, StructuredWingMesh.RequiresSpaldingWallLaw(25 * DisciplinePresets.KnotsToMps, SaltNu15, 6.0), "25 kn 6 deg 15 C salt stays WallResolved");
        Equal(false, StructuredWingMesh.RequiresSpaldingWallLaw(30 * DisciplinePresets.KnotsToMps, SaltNu15, 3.0), "30 kn 3 deg 15 C salt stays WallResolved");
        Equal(false, StructuredWingMesh.RequiresSpaldingWallLaw(28 * DisciplinePresets.KnotsToMps, SaltNu15, 6.0), "28 kn 6 deg 15 C salt (<= 1.22556e7) stays WallResolved");

        Equal(true, StructuredWingMesh.RequiresSpaldingWallLaw(30 * DisciplinePresets.KnotsToMps, SaltNu15, 6.0), "ee4eb867 (30 kn 6 deg 15 C salt) takes Spalding");
        Equal(true, StructuredWingMesh.RequiresSpaldingWallLaw(30 * DisciplinePresets.KnotsToMps, SaltNu15, -6.0), "-6 deg symmetric with +6 deg");
        Equal(true, StructuredWingMesh.RequiresSpaldingWallLaw(25 * DisciplinePresets.KnotsToMps, SaltNu15, 10.0), "a10k25 (25 kn 10 deg 15 C salt, h < 1.40 um) takes Spalding");
        Equal(true, StructuredWingMesh.RequiresSpaldingWallLaw(25 * DisciplinePresets.KnotsToMps, FreshNu25, 3.0), "25 kn 25 C fresh (X > ThinnerLayerMaxUnitReynolds) takes Spalding");
        Equal(true, StructuredWingMesh.RequiresSpaldingWallLaw(25 * DisciplinePresets.KnotsToMps, FreshNu25, 10.0), "t245_a10 corner takes Spalding");
        Equal(true, StructuredWingMesh.RequiresSpaldingWallLaw(25 * DisciplinePresets.KnotsToMps, FreshNu25, -4.0), "25 kn 25 C fresh -4 deg takes Spalding");
    }

    /// <summary>
    /// Every node moves one of these sums, whichever option or line of the mesher moved it (FR-070), for every mesh this harness builds:
    /// the runs FR-077, FR-084, FR-086 and Ruling 342's limit rest on these settings, so a mesher change leaves each one (Ruling 347
    /// item 9). The tolerance is for the last digits x64 and ARM64 may differ in; under it one node could still move 0.3 mm unseen, so each
    /// pin also holds a content hash, and the edge its coordinates are rounded at (<see cref="ContentHash"/>, FR-201).
    /// Renewed for revision 5: the counts and sums of the first eleven are revision 4's own, so no node of theirs moved.
    /// </summary>
    private static readonly Dictionary<string, (int Revision, int Points, int Faces, int Cells, double X, double Y, double Z, double Squares, double Edge, string Hash)> NodePins = new()
    {
        ["example"] = (5, 4921918, 14575000, 4826688, 984450.9428136193, 2088041.7365149448, 8500.940027037705, 3509658.8064340013, 0.0230082371563185, "9ae13d55a10c4936d1afb8e64020c03e83ceb039c98603b4f28d46095f45ab21"),
        ["example thin"] = (5, 5799086, 17179244, 5690234, 1117202.7259631015, 2564866.3505482366, 9904.764798939485, 4413535.361955348, 0.7532939357115538, "6fd2ce0825fe933cd8df9811aa5d797f4479620c023d0d4d60a675586b4a1ecb"),
        ["example refined 1.15"] = (5, 7673175, 22764029, 7545598, 1524947.716893911, 3317761.0704890303, 13282.768782666782, 5634226.42137048, 0.15385349079224397, "2b36d6df545cbd2b981db059aee9cbcdf1d1b59762ca4f8d15e59c65f03aabaa"),
        ["example refined 1.3225"] = (5, 11756252, 34929583, 11586863, 2293738.967874763, 5096076.491369819, 20454.878293491292, 8515138.8558862, 0.47560744112615794, "4983d85c0fa388dc50a1a685b4a7131beacd1ba5410ece2a672a10e2573713cc"),
        ["swept tapered dihedral"] = (5, 4971594, 14724550, 4876628, 1183826.4227440376, 2410746.9126109555, -73641.76898896629, 4492387.802264638, 0.02613026813196484, "1c11779b3f62835a5cefa33b0c2a1b8e3016234327d72c65f6bb6c3a32dfb831"),
        ["long root"] = (5, 5353730, 15856558, 5251568, 1707321.5875803514, 2396278.137695945, 8318.257264471802, 6656442.8144063745, 0.6559833613646333, "970b89f1ad8dc306dda56e0d0fe1d8d0e1ef5c2962160eb1bb29ef050524d6c2"),
        ["thin section"] = (5, 5027226, 14889739, 4931408, 1261173.454365087, 2424678.3860538807, -43968.870412138946, 5208064.205186044, 0.8373886596749571, "fb6e1c253e5b701b9eefc968f9e2ebfce2642fa872d581bfb42cf7f66f8615c4"),
        ["long root thin"] = (5, 6200657, 18370668, 6085165, 1929347.0962889926, 2718034.431302537, 9402.297369971926, 7482773.251818127, 0.46607165595833067, "c400e07bbce9f5061bdf9d5538578c51fcb1867921a6b400b81739e25153f74d"),
        // FR-082's thinner cell (1.15 um, option B with the pole fix), captured 2026-12-16 in the pole-fan probe window.
        ["example thinner"] = (5, 6396091, 18950791, 6277509, 1209047.6529907377, 2868457.8656845423, 10711.219781491469, 4984025.382432068, 0.439765033468575, "2a3737f8a895c9a948ef7fc7c5268d5ea9ab66a7def67009f881e7c0b55b614f"),
        ["long root thinner"] = (5, 6872390, 20363650, 6745794, 2096764.0138305153, 3052076.686309254, 11150.899981651477, 8323719.5524096135, 0.5091967028020008, "9ccedbbb306e1f4fd0355bdaa05739ec3655597393f50fbdedc193a1fec0b9bd"),
        ["rounded tip wing"] = (5, 5025240, 14884004, 4929533, 1265715.295598771, 2423738.6913494063, -43872.44096617262, 5227980.075605284, 0.6220106595746984, "83347aec9ba87c3035bc8b7030b4824126bbb4996e10797738aa3c8b7f55e8f5"),
        // The adapted tips (FR-201): no pin held one, so b821a87d moved their nodes at revision 4. First pinned at revision 5.
        ["FOIL1"] = (5, 5881051, 17428828, 5774063, 1370580.007119164, 3679892.6927190633, -118732.42420746027, 7916727.7084484715, 0.75603434282948, "dd3a0f6d6bb6ef616f7f09df35310a9ac29e87d2f547429e090e43b40fb3079a"),
        ["FOILR37"] = (5, 5880926, 17428327, 5773874, 1111983.7349542652, 3635154.808115013, -133579.47320196737, 6877879.786799765, 0.2512085451498933, "0bd1beba71da3b735b1abeb3da94c8acbff6ced1ff9af8517124b8cf3fd84235"),
        ["FOILR37-115"] = (5, 7721365, 22895453, 7587235, 1393663.5855677638, 4963156.870272297, -172525.62312767465, 9491954.1279272, 0.5564581030416775, "2f10e5ca1e7ad9c76ed6304d74cc1af8deb32d031c4d20cb33595ca70e85a754"),
        // Settings the command line reaches (--first-cell, the study options, --refine) and the thin cell on an adapted tip: identity only.
        ["example 1.00 um"] = (5, 7827982, 23202889, 7687622, 1418228.9613690875, 3629333.8919370156, 12883.781078071968, 6411651.14647177, 0.4415832974218574, "db8ac3f0d67dd90bcfebe3b3cceb6ba46aa3a8de7915695424382b257bf1fe5a"),
        ["example study options"] = (5, 5308820, 15726172, 5208830, 997905.563507331, 2500613.615737991, 9516.867975721652, 5274294.209770389, 0.8184711652652368, "bfd5db739190ad626cd097637c97c26d9cf24a1a39faa1539cec22c8e59fbdc6"),
        ["FOILR37 refined 1.15"] = (5, 8849687, 26268270, 8709486, 1661367.9813222743, 5134541.282993517, -198454.21211996567, 9429698.950677907, 0.6524530384122045, "3b8a79a09515485fa2f1b59c790ae6426436b554f96b9cd28c54e9191a3b335e"),
        ["FOILR37 thin"] = (5, 6855273, 20322990, 6734040, 1264226.0689564934, 4239515.731651367, -153809.26695248706, 8008325.032718129, 0.40713631928156246, "219a00438770f93dd1f1729fa8433fdad9254e3a120da9c845248d144d5ed8ac"),
    };

    /// <summary>
    /// The pin rows' own SHA-256 at each revision. A renewed row fails here until this is edited too. When a node moved, bump
    /// StructuredWingMesh.Revision and add its line; never edit a line because a mesh changed. Only a new pin, or a renewed rounding edge
    /// on an unmoved mesh, renews the present revision's line, and the commit says which.
    /// </summary>
    private static readonly Dictionary<int, string> PinSeals = new()
    {
        [5] = "7b587f32cbbd1ff0aa8fa25f3d0d71e1d787c54e921a9a074cd11a4be6babd1c",
    };

    private static void PinRowsSealed()
    {
        string rows = string.Join('\n', NodePins.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => FormattableString.Invariant(
            $"{p.Key}|{p.Value.Revision}|{p.Value.Points}|{p.Value.Faces}|{p.Value.Cells}|{p.Value.X:R}|{p.Value.Y:R}|{p.Value.Z:R}|{p.Value.Squares:R}|{p.Value.Edge:R}|{p.Value.Hash}")));
        string now = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rows)));
        True(PinSeals.GetValueOrDefault(StructuredWingMesh.Revision) == now,
            $"the pin rows are not the ones sealed at revision {StructuredWingMesh.Revision}. If a node moved, bump StructuredWingMesh.Revision and seal the new rows under it. Now: {now}");
    }

    /// <summary>The study options of FR-063 and FR-064 together (docs/proof/fr057-structured-wing): each one moves nodes.</summary>
    private static readonly StructuredWingMesh.Options StudyOptions = new()
    {
        FarFieldCells = 20, CoreCells = 22, TipStationSpacingMeters = 1e-5, BeyondTipLayerAspect = 65, BeyondTipMaxSpacingMeters = 0.1
    };

    /// <summary>Two cases whose meshes differ never share a mesh hash: every setting written for the mesher is in it. A setting added to either record is checked without an edit here.</summary>
    private static void SettableOptions()
    {
        var model = Model();
        string dict = StructuredCase.BuildDict(model), hash = model.ComputeMeshHash();
        void Changes(string what, TypedCaseModel changed)
        {
            True(StructuredCase.BuildDict(changed) != dict, $"{what} does not reach the mesher");
            True(changed.ComputeMeshHash() != hash, $"{what} moves nodes and keeps the mesh hash");
        }
        Changes("the first cell", model with { Mesh = model.EffectiveMesh with { FirstLayerHeightMeters = 1.41e-6 } });
        foreach (var option in typeof(DomainExtents).GetProperties())
        {
            var domain = model.EffectiveDomain with { };
            option.SetValue(domain, (double)option.GetValue(domain)! + 1);
            Changes(option.Name, model with { Domain = domain });
        }
        foreach (var option in typeof(StructuredGridStudy).GetProperties())
        {
            var study = new StructuredGridStudy();
            option.SetValue(study, option.PropertyType == typeof(int?) ? (object)21 : 1.1);
            Changes(option.Name, model with { Mesh = model.EffectiveMesh with { Study = study } });
        }
    }

    private static void Quality(string pin, double? refinement, byte[]? wingSource = null, double firstCell = 1.4e-6)
    {
        byte[] source = wingSource ?? Example();
        Equal(GeometryStatus.Certified, Geometry.Assess(FoilSource.Parse(source)).Status, "a wing the product accepts");
        var mesh = refinement is { } r
            ? StructuredWingMesh.Build(source, firstCell, new DomainExtents(), new StructuredWingMesh.Options().Refined(r))
            : StructuredWingMesh.Build(source, firstCell, new DomainExtents());
        Pinned(pin, mesh);
        Equal("wing:wall,symmetry:symmetryPlane,farfield:patch", string.Join(",", mesh.Patches.Select(p => p.Name + ":" + p.Type)), "patches");
        var (failed, q, wing, _) = Limits(mesh, generatedWing: wingSource is not null);
        True(failed.Count == 0, string.Join("; ", failed));
        TipEdgeFirstCell(mesh, wing.Start, wing.Count, q.TripleVolumes, firstCell, refinement ?? 1.0);
        int symmetry = mesh.Patches.Single(p => p.Name == "symmetry").Start;
        for (int f = symmetry; f < symmetry + mesh.Patches.Single(p => p.Name == "symmetry").Count; f++)
            for (int i = mesh.FaceStart[f]; i < mesh.FaceStart[f + 1]; i++)
                if (mesh.Y[mesh.FaceNodes[i]] != 0) throw new InvalidOperationException($"symmetry face {f} leaves y = 0");
    }

    /// <summary>The mesh is the one its pin holds at this revision: the counts, the sums, and the content hash.</summary>
    private static void Pinned(string pin, StructuredWingMeshData mesh)
    {
        var now = (StructuredWingMesh.Revision, mesh.Points, mesh.Faces, mesh.Cells, X: mesh.X.Sum(), Y: mesh.Y.Sum(), Z: mesh.Z.Sum(),
            Squares: mesh.X.Sum(v => v * v) + mesh.Y.Sum(v => v * v) + mesh.Z.Sum(v => v * v));
        InvalidOperationException Refused(string what)
        {
            double edge = WidestGapEdge(mesh);
            return new(FormattableString.Invariant($"{what} Now: {now}, edge {edge:R}, hash {ContentHash(mesh, edge).Hash}"));
        }
        if (!NodePins.TryGetValue(pin, out var held)) throw Refused($"no node pin for '{pin}' yet.");
        bool Same(double a, double b) => Math.Abs(a - b) <= 1e-10 * held.Squares;
        StructuredWingMeshDeterminantTests.Report(pin, mesh);
        var (hash, margin) = ContentHash(mesh, held.Edge);
        Console.WriteLine(FormattableString.Invariant($"MESH-PIN {pin}: revision {now.Revision}, points {now.Points}, faces {now.Faces}, cells {now.Cells}, hash {hash[..16]}, margin {margin:0.0E0} m"));
        if ((now.Revision, now.Points, now.Faces, now.Cells) != (held.Revision, held.Points, held.Faces, held.Cells) || !Same(now.X, held.X) || !Same(now.Y, held.Y)
            || !Same(now.Z, held.Z) || !Same(now.Squares, held.Squares) || hash != held.Hash)
            throw Refused($"the '{pin}' mesh is not its revision's: bump StructuredWingMesh.Revision, then renew the pin.");
        if (!(margin >= HashMargin))
            throw Refused(FormattableString.Invariant($"a '{pin}' coordinate is {margin:0.0E0} m from a rounding edge (at least {HashMargin:0E0} m): renew the pin's edge and hash."));
    }

    /// <summary>
    /// The content hash (FR-201) rounds each coordinate down to a step of 1 um. That is not small beside a wall cell. The first cell is
    /// twice the first-cell centre over the refinement (DerivedFor): 2.8 um as standard. At the tip's leading-edge corner the wing's is
    /// TipEdgeLayerFraction x TipCornerLayerFraction = 0.7 x 0.6 of it: 1.18 um as standard, 0.97 um at the 1.15 um centre, and 0.89 um at
    /// the 1.3225 refinement, the thinnest pinned and under one step. So the hash is sure to see one node moved by a whole step along an axis
    /// (any move of 1.73 um or more, whatever its direction); a shorter one shows only where it crosses a rounding edge.
    /// x64 and ARM64 differ by up to 1.1e-15 m in a coordinate (five fixtures, x64 emulated on ARM64, 2026-12-29; CI builds the pins on
    /// both, but four pins are new and have not run in CI (Ruling 409, D3): "example 1.00 um", "example study options", "FOILR37 refined 1.15"
    /// and "FOILR37 thin"), so a coordinate that close to a rounding edge would hash differently. Each pin therefore puts the edges in the widest gap its own coordinates leave (<see cref="WidestGapEdge"/>), and the
    /// check measures the distance to the nearest coordinate: at least <see cref="HashMargin"/>, 90 times that difference.
    /// </summary>
    private const double HashStepsPerMetre = 1e6, HashMargin = 1e-13;

    /// <summary>SHA-256 over the counts, the patches, the connectivity and the rounded coordinates; and the least distance (m) from a coordinate to a rounding edge.</summary>
    internal static (string Hash, double Margin) ContentHash(StructuredWingMeshData mesh, double edge)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(System.Text.Encoding.UTF8.GetBytes(FormattableString.Invariant($"{mesh.Points} {mesh.Faces} {mesh.Cells} ")
            + string.Join(' ', mesh.Patches.Select(p => FormattableString.Invariant($"{p.Name}:{p.Type}:{p.Start}:{p.Count}")))));
        foreach (int[] part in new[] { mesh.FaceStart, mesh.FaceNodes, mesh.Owner, mesh.Neighbour }) hash.AppendData(MemoryMarshal.AsBytes<int>(part));
        double nearest = 0.5;
        foreach (double[] axis in new[] { mesh.X, mesh.Y, mesh.Z })
        {
            var steps = new long[axis.Length];
            for (int i = 0; i < axis.Length; i++)
            {
                double at = axis[i] * HashStepsPerMetre - edge, step = Math.Floor(at);
                nearest = Math.Min(nearest, Math.Min(at - step, step + 1 - at));
                steps[i] = (long)step;
            }
            hash.AppendData(MemoryMarshal.AsBytes<long>(steps));
        }
        return (Convert.ToHexStringLower(hash.GetHashAndReset()), nearest / HashStepsPerMetre);
    }

    /// <summary>Where in a rounding step (0 to 1) the mesh's coordinates leave the widest gap: a new pin's edge.</summary>
    private static double WidestGapEdge(StructuredWingMeshData mesh)
    {
        double[] at = [.. mesh.X.Concat(mesh.Y).Concat(mesh.Z).Select(v => v * HashStepsPerMetre).Select(v => v - Math.Floor(v))];
        Array.Sort(at);
        double gap = at[0] + 1 - at[^1], from = at[^1];
        for (int i = 1; i < at.Length; i++) if (at[i] - at[i - 1] > gap) { gap = at[i] - at[i - 1]; from = at[i - 1]; }
        return (from + gap / 2) % 1;
    }

    private static void ContentHashSensitivity()
    {
        static StructuredWingMeshData Mesh(double x = 0.02, int node = 2, int wing = 1) => new()
        {
            X = [0.01, x, 0.03], Y = [0, 0, 0], Z = [0, 0.001, 0], FaceStart = [0, 3], FaceNodes = [0, 1, node], Owner = [0], Neighbour = [],
            Patches = [("wing", "wall", 0, wing)], Cells = 1, WingStations = 0, Stations = 0, WallNodesPerSection = 0, TipChordMeters = 0,
            CellColumn = [], RadialCells = 0, CoreColumnStart = 0, CoreCells = 0
        };
        double edge = WidestGapEdge(Mesh());
        string held = ContentHash(Mesh(), edge).Hash;
        Equal(held, ContentHash(Mesh(x: 0.02 + 1.1e-15), edge).Hash, "the last digit x64 and ARM64 differ in");
        foreach (var (what, moved) in new[] { ("a node moved by one step", Mesh(x: 0.02 + 1e-6)), ("a face with another node", Mesh(node: 0)), ("a patch with another count", Mesh(wing: 0)) })
            True(ContentHash(moved, edge).Hash != held, $"{what} keeps the content hash");
    }

    /// <summary>
    /// FR-216: a failed check whose line has neither "found", "detected" nor a comma lost its name. The lines are checkMesh's own
    /// (OpenFOAM ESI v2512, from the logs quoted in docs/proof).
    /// </summary>
    private static void FailedCheckNames()
    {
        const string log = """
                cells:            4826688
                Overall domain bounding box (-1.44 0 -1.4472) (3 3.15 1.44874)
             ***Boundary openness (-1.73031729945e-09 2.71195083544e-08 7.79212976446e-05) possible hole in boundary description.
             ***Open cells found, max cell openness: 1, number of open cells 318
                Min volume = 3.4e-16. Max volume = 0.01.
                Mesh non-orthogonality Max: 68.3 average: 9.3
             ***Number of non-orthogonality errors: 2.
             ***Error in face pyramids: 4 faces are incorrectly oriented.
                Max skewness = 3.67 OK.
             ***Error in face tets: 32 faces with low quality or negative volume decomposition tets.
             ***Cells with small determinant (< 0.001) found, number of cells: 7153
                Cell determinant (wellposedness) : minimum: 1.1e-5 average: 0.6
             ***Concave cells (using face planes) found, number of cells: 18757
            Failed 7 mesh checks.
            """;
        Equal("Boundary openness|Open cells|Number of non-orthogonality errors|Error in face pyramids|Error in face tets"
            + "|Cells with small determinant (< 0.001)|Concave cells (using face planes)",
            string.Join('|', OpenFoamMeshLog.ParseCheckMesh(log).FailedCheckNames!), "failed checks by name");
        // v2512 writes "number of open cells 21" (a stored log), other versions "number of cells: 21"; read as no open cell, the gate's own row passed.
        static string Stored(params string[] at) => File.ReadAllText(Path.Combine([PlacementTests.RepoRoot(), "docs", "proof", "spike-03", .. at, "log.checkMesh"]));
        string stored = Stored("receipts", "20261004T165903Z-spike03r3-m1a-ar8");
        Equal(21, OpenFoamMeshLog.ParseCheckMesh(stored).OpenCells, "open cells in the stored v2512 log");
        Equal(318, OpenFoamMeshLog.ParseCheckMesh(log.Replace("number of open cells 318", "number of cells: 318", StringComparison.Ordinal)).OpenCells, "open cells in the older wording");
        // No open cell, in both forms of the stored logs: checkMesh says so ("Max cell openness = ... OK."), or stops at the aspect ratio, which it tests after.
        Equal(0, OpenFoamMeshLog.ParseCheckMesh(Stored("tip-coupon", "receipts", "20261005T190104Z-spike03-s4-tipcoupon-v0")).OpenCells, "the stored log with an openness that is OK");
        Equal(0, OpenFoamMeshLog.ParseCheckMesh(Stored("tip-bl-route", "receipts", "20261005T233003Z-spike03-s6-w2a")).OpenCells, "the stored log with a high aspect ratio only");
        // Open cells whose count cannot be read: refused, never 0 and never a part of the number.
        foreach (string count in new[] { "", " 2.1e+1", " 21 of", " 99999999999" })
        {
            string read;
            try { read = OpenFoamMeshLog.ParseCheckMesh(stored.Replace("number of open cells 21", "number of open cells" + count, StringComparison.Ordinal)).OpenCells.ToString(System.Globalization.CultureInfo.InvariantCulture); }
            catch (ContractError e) when (e.Code == "CFD-CHECKMESH-UNREADABLE") { read = "refused"; }
            catch (OverflowException) { read = "an overflow"; }
            Equal("refused", read, $"an open-cells line that ends 'number of open cells{count}'");
        }
        // Every line of the kind must be read, and checkMesh writes one only where it found some.
        const string openLine = "number of open cells 21", pyramids = "***Error in face pyramids: 34 faces";
        Equal(34, OpenFoamMeshLog.ParseCheckMesh(stored).InvalidFaces, "face pyramids in the stored v2512 log");
        const string zeroLine = "\n ***Zero or negative face area detected.  Minimum area: 0\n  <<Writing 12 zero area faces to set zeroAreaFaces\n";
        Equal(0, OpenFoamMeshLog.ParseCheckMesh(stored).ZeroAreaFaces, "no zero-area face in the stored v2512 log");
        Equal(12, OpenFoamMeshLog.ParseCheckMesh(stored + zeroLine).ZeroAreaFaces, "zero-area faces as v2512's source writes them");
        string withoutOpen = System.Text.RegularExpressions.Regex.Replace(stored, @"[^\n]*\*\*\*Open cells[^\n]*\n", "");
        foreach (var (what, text) in new[]
        {
            ("a second open-cells line with no count", stored + "\n ***Open cells found, max cell openness: 1, number of open cells\n"),
            ("a first open-cells line with no count", " ***Open cells found, max cell openness: 1, number of open cells\n" + stored),
            ("an open-cells line that says 0", stored.Replace(openLine, "number of open cells 0", StringComparison.Ordinal)),
            ("an open-cells line in another case", stored.Replace("***Open cells found, max", "***Open Cells found; max", StringComparison.Ordinal)),
            ("non closed cells written to a set and no open-cells line", withoutOpen),
            // v2512 (primitiveMeshCheck.C:282, checkGeometry.C:662) gives the zero-area count in the line that names the set, never in the failure line.
            ("zero-area faces with no count", stored + "\n ***Zero or negative face area detected.  Minimum area: 0\n"),
            ("zero-area faces with a count of 0", stored + zeroLine.Replace("12", "0", StringComparison.Ordinal)),
            ("zero-area faces with a count over int", stored + zeroLine.Replace("12", "99999999999", StringComparison.Ordinal)),
            ("zero-area faces written to a set and no failure line", stored + "\n  <<Writing 12 zero area faces to set zeroAreaFaces\n"),
            ("a face-pyramid count that is a word", stored.Replace(pyramids, "***Error in face pyramids: some faces", StringComparison.Ordinal)),
            ("a face-pyramid count of 0", stored.Replace(pyramids, "***Error in face pyramids: 0 faces", StringComparison.Ordinal)),
            ("a face-pyramid count over int", stored.Replace(pyramids, "***Error in face pyramids: 99999999999 faces", StringComparison.Ordinal)),
            ("a verdict count over int", System.Text.RegularExpressions.Regex.Replace(stored, @"Failed \d+ mesh checks", "Failed 99999999999 mesh checks")),
            ("a cell count over long", System.Text.RegularExpressions.Regex.Replace(stored, @"(?m)^(\s*cells:\s+)\d+", "${1}99999999999999999999"))
        })
        {
            Equal(false, text == stored, what + ": the log was changed");
            string read;
            try { read = "open " + OpenFoamMeshLog.ParseCheckMesh(text).OpenCells + ", invalid " + OpenFoamMeshLog.ParseCheckMesh(text).InvalidFaces; }
            catch (ContractError e) when (e.Code == "CFD-CHECKMESH-UNREADABLE") { read = "refused"; }
            catch (OverflowException) { read = "an overflow"; }
            Equal("refused", read, what);
        }
    }

    /// <summary>Every limit the mesh fails, not only the first: checkMesh's, two tripwires, and R3 as the gate measures it.</summary>
    private static (List<string> Failed, StructuredMeshQuality Quality, (string Name, string Type, int Start, int Count) Wing, WallLayerReport? Layers) Limits(
        StructuredWingMeshData mesh, bool generatedWing)
    {
        var failed = new List<string>();
        void Limit(bool ok, string what) { if (!ok) failed.Add(what); }
        var q = StructuredMeshQuality.Measure(mesh, keepFields: true);
        failed.AddRange(q.NotNumbers);
        Limit(q.NonPositiveVolumes == 0, $"non-positive volumes {q.NonPositiveVolumes}");
        Limit(q.MaxNonOrthogonality <= 70, $"non-orthogonality max {q.MaxNonOrthogonality:0.00} (checkMesh limit 70)");
        Limit(q.FaceTetFailures == 0, $"face tets {q.FaceTetFailures}");
        Limit(q.MaxAspectRatio <= 1000, $"aspect ratio {q.MaxAspectRatio:0.0}");
        Limit(q.MinWeight >= 0.05, $"interpolation weight {q.MinWeight:0.0000}");
        // The far cells within 10 mm of the tip's plane are slabs 0.1 to 0.3 m wide and 0.02 to 2 mm thick. Run 47d0be24 slid 7.5 mm
        // over 8 mm of span there (58.3 degrees here): every limit above held, and the pressure residual stalled at 4e-5 in those
        // cells. 15 is a regression tripwire between that mesh and the good one (12.2), not a quality limit with a source.
        // A tapered wing's outer cells follow its chord and tilt more, 30.9 on the 200 to 100 mm wing.
        Limit(q.OuterTipTilt <= (generatedWing ? StructuredMeshQuality.OuterTiltWarningDegrees : 15), $"tripwire: outer cells near the tip tilt {q.OuterTipTilt:0.0} degrees between stations");
        // The same slide at the tip's leading-edge corner: carried through all the layers, the thinning there tilted cells 47 degrees on
        // the wing (50 past the tip) where the example had 3 (22), and no limit above saw it. 30 is a tripwire, as above.
        Limit(q.CornerTilt <= StructuredMeshQuality.CornerTiltWarningDegrees, $"tripwire: cells at the tip's leading-edge corner tilt {q.CornerTilt:0.0} degrees between stations");
        Limit(q.MaxSkewness <= MeshGateEvaluator.MaxInternalSkewnessLimit, $"internal skewness {q.MaxSkewness:0.00} (checkMesh limit 4)");

        // R3 as the gate measures it, with the gate's own probe: the live run's first structured mesh passed checkMesh and
        // failed here (p95 1.23; 274 tip and TE faces under 10 layers).
        var wing = mesh.Patches.Single(p => p.Name == "wing");
        var points = new (double X, double Y, double Z)[mesh.Points];
        for (int i = 0; i < mesh.Points; i++) points[i] = (mesh.X[i], mesh.Y[i], mesh.Z[i]);
        var faces = new int[mesh.Faces][];
        for (int f = 0; f < mesh.Faces; f++) faces[f] = mesh.FaceNodes[mesh.FaceStart[f]..mesh.FaceStart[f + 1]];
        var layers = PolyMeshProbe.MeasureWallLayers(points, faces, mesh.Owner, mesh.Neighbour, wing.Start, wing.Count);
        if (layers is null) { failed.Add("the probe did not measure the wing patch"); return (failed, q, wing, null); }
        Limit(layers.AtLeast10Fraction >= MeshGateEvaluator.MinLayer10CoverageFraction,
            $"wing faces with 10+ layers {layers.AtLeast10Fraction:0.00000} (min {layers.MinLayers})");
        Limit(layers.AtLeast20Fraction >= MeshGateEvaluator.MinLayer20CoverageFraction, $"wing faces with 20+ layers {layers.AtLeast20Fraction:0.0000}");
        Limit(layers.ExpansionRatioP95 <= MeshGateEvaluator.MaxLayerExpansionRatioLimit, $"layer expansion p95 {layers.ExpansionRatioP95:0.0000}");
        foreach (var region in layers.Regions)
            Limit(region.Faces > 0 && region.FractionAtLeast10 >= MeshGateEvaluator.MinLayer10CoverageFraction,
                $"region {region.Region}: {region.Faces} faces, {region.FractionAtLeast10:0.0000} with 10+ layers (min {region.MinLayers})");
        return (failed, q, wing, layers);
    }

    /// <summary>
    /// The FR-082 probe and the mesh survey (Ruling 349 b): mesh only, in-process, never in the default run (each mesh takes a minute
    /// or more and gigabytes; a solve on the machine allows nothing beside it, FR-073). <c>CFDW_MESH_SURVEY</c> names the first-cell
    /// centres in micrometres ("1.4,1.25,1.15"); <c>CFDW_MESH_SURVEY_WINGS</c> is "example,tapered" for the probe, names of <see cref="FixtureWings"/> or .foil paths, or a count of seeded
    /// random wings (default 32, seed <c>CFDW_MESH_SURVEY_SEED</c>, default 82). Random wings: root 100 to 200 mm, tip 50 to 120 mm and
    /// not above the root, sweep 0 to 80 mm, dihedral -25 to 0 mm, t/c 9 to 15 %, kept only when the product's geometry check certifies
    /// them. One SURVEY line per wing and cell with every failed limit and the build and measure times, then a count per cell. For the
    /// default 32 wings and seed the counts must be <see cref="SurveyPasses"/>: more or fewer wings through the gate is a changed mesher.
    /// </summary>
    // FR-082 option B, the lens's condition 4: (first cell, R, h1, beyond-tip quantum, cap corner fraction, far-step factor), from IEEE
    // doubles in the same operation order (.tmp-cfd/b-pins.py at the time), compared exactly; and j1 before its ceiling at R = 1, from
    // logarithms, within 1e-12 relative (x64 and ARM64 may differ in the last bits of a logarithm).
    // FR-160 adds the held h1 (the thinner cell's below 1.15 um, h1 itself at 1.15 um and above) and moves the 1.10 um cap corner fraction
    // to the held h1's: docs/proof/fr160-envelope/derived-pins.py gives the rows at 1.15, 1.10 and 1.00 um.
    private static readonly (double Cell, double R, double H1, double Quantum, double Cap, double Far, double Held)[] DerivedPins =
    [
        (1.4e-06, 1.0, 2.8e-06, 2.8e-06, 0.6, 1.0, 2.8e-06),
        (1.4e-06, 1.15, 2.434782608695652e-06, 2.434782608695652e-06, 0.6, 1.0, 2.434782608695652e-06),
        (1.25e-06, 1.0, 2.5e-06, 2.5e-06, 0.6, 1.0, 2.5e-06),
        (1.25e-06, 1.15, 2.173913043478261e-06, 2.173913043478261e-06, 0.6, 1.0, 2.173913043478261e-06),
        (1.24e-06, 1.0, 2.48e-06, 2.5e-06, 0.5952, 0.9919999999999999, 2.48e-06),
        (1.24e-06, 1.15, 2.156521739130435e-06, 2.173913043478261e-06, 0.5952, 0.9919999999999999, 2.156521739130435e-06),
        (1.15e-06, 1.0, 2.3e-06, 2.5e-06, 0.5519999999999999, 0.9199999999999999, 2.3e-06),
        (1.15e-06, 1.15, 2.0000000000000003e-06, 2.173913043478261e-06, 0.552, 0.9199999999999999, 2.0000000000000003e-06),
        (1.1e-06, 1.0, 2.2e-06, 2.5e-06, 0.5519999999999999, 0.88, 2.3e-06),
        (1.1e-06, 1.15, 1.9130434782608697e-06, 2.173913043478261e-06, 0.552, 0.88, 2.0000000000000003e-06),
        (1e-06, 1.0, 2e-06, 2.5e-06, 0.5519999999999999, 0.7999999999999999, 2.3e-06),
        (1e-06, 1.15, 1.7391304347826088e-06, 2.173913043478261e-06, 0.552, 0.7999999999999999, 2.0000000000000003e-06),
    ];

    private static readonly (double Cell, double LayerCount)[] LayerCountPins =
        [(1.4e-06, 39.7021740387399), (1.25e-06, 40.386879774078864), (1.24e-06, 40.43540829987484), (1.15e-06, 40.89065219240084), (1.1e-06, 41.15921947257113),
         (1e-06, 41.73506156031285)];

    // FR-082's pole fix on synthetic inputs (r 72 mm, half-perimeter 0.25 m; 90 pairs with the pole at 86 against the thin cell's 80
    // and 76): the LE arc is 16 degrees exactly at 1.25 um and above, and widens below to keep the thin layout's fan arc. The reference
    // is .tmp-cfd/pole-pin.py at the time, in IEEE doubles; Math.Pow may differ in its last bits across platforms, so 1e-9 relative.
    private static void PoleFanArc()
    {
        static string R(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        double r = 0.072, leArc = r * 16.0 * PlacementRule.RadiansPerDegree, half = 0.25, teArc = 0.1 * r;
        foreach (double cell in new[] { 1.4e-6, 1.25e-6 })
        {
            double same = StructuredWingMesh.PoleFanLeArc(cell, leArc, half, teArc, 90, 86, 80, 76);
            if (same != leArc) throw new InvalidOperationException($"identity at {R(cell)} m: LE arc {R(same)} against {R(leArc)}");
        }
        double widened = StructuredWingMesh.PoleFanLeArc(1.15e-6, leArc, half, teArc, 90, 86, 80, 76);
        const double Expected = 0.021127247867329817, Target = 0.028580948523120597;
        if (!(Math.Abs(widened - Expected) <= 1e-9 * Expected))
            throw new InvalidOperationException($"widened LE arc at 1.15 um: expected {R(Expected)} (1e-9 relative); actual {R(widened)}");
        double fan = half - StructuredWingMesh.ArcPositions(90, half, teArc, widened)[86];
        if (!(Math.Abs(fan - Target) <= 1e-9 * Target))
            throw new InvalidOperationException($"fan arc at 1.15 um: expected the thin layout's {R(Target)}; actual {R(fan)}");
    }

    private static void DerivedSettings()
    {
        static string R(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        foreach (var p in DerivedPins)
        {
            var o = p.R == 1.0 ? new StructuredWingMesh.Options() : new StructuredWingMesh.Options().Refined(p.R);
            var d = StructuredWingMesh.DerivedFor(p.Cell, o);
            string at = $"{R(p.Cell)} m at R {R(p.R)}";
            foreach (var (name, expected, actual) in new[] { ("h1", p.H1, d.H1), ("beyond-tip quantum", p.Quantum, d.BeyondTipQuantum),
                ("cap corner fraction", p.Cap, d.CapCornerFraction), ("far-step factor", p.Far, d.FarStepFactor), ("held h1", p.Held, d.HeldH1) })
                if (expected != actual) throw new InvalidOperationException($"{name} at {at}: expected {R(expected)}; actual {R(actual)}");
            // FR-160: at 1.15 um and above the held h1 is h1 itself, so the tip region and the cap corner keep every node.
            if (p.Cell >= StructuredWingMesh.ThinnerFirstLayerHeightMeters && d.HeldH1 != d.H1)
                throw new InvalidOperationException($"identity at {at}: FR-160 moved the held h1 at or above 1.15 um");
            // Identity at 1.25 um and above: the values the mesher used before option B, not only the pinned numbers.
            if (p.Cell >= StructuredWingMesh.ThinFirstLayerHeightMeters
                && (d.BeyondTipQuantum != 2.0 * p.Cell / o.Refinement || d.CapCornerFraction != o.TipCornerLayerFraction || d.FarStepFactor != 1.0))
                throw new InvalidOperationException($"identity at {at}: option B moved a setting at or above 1.25 um");
        }
        foreach (var (cell, count) in LayerCountPins)
        {
            double actual = StructuredWingMesh.DerivedFor(cell, new StructuredWingMesh.Options()).LayerCountExact;
            if (!(Math.Abs(actual - count) <= 1e-12 * count) || Math.Ceiling(actual) != Math.Ceiling(count))
                throw new InvalidOperationException($"j1 before its ceiling at {R(cell)} m: expected {R(count)} (1e-12 relative); actual {R(actual)}");
        }
    }

    /// <summary>The recipe's eight outlines as wings of the human's brief (docs/proof/mesh-fixture-wings/write-wings.cs wrote them): small rounded tips, which the random wings do not have.</summary>
    private static readonly string[] FixtureWings = ["Tapered", "Elliptical", "Bell", "ReflexHighAspect", "LowSweepHighCamber", "SweptInflectedSurf", "StraightMedian", "MoustacheSurf"];

    private static byte[] FixtureWing(string outline) => File.ReadAllBytes(Path.Combine(PlacementTests.RepoRoot(), "tests", "fixtures", "mesh-wings", outline + ".foil"));

    private static void Survey(string cells, string? wings, string? seed)
    {
        double[] firstCells = [.. cells.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture) * 1e-6)];
        var set = new List<(string Name, byte[] Source)>();
        if (wings is not null && !int.TryParse(wings, out _))
            foreach (string w in wings.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                set.Add((w, w switch
                {
                    "example" => Example(),
                    "tapered" => Wing(200, 100, 60, 0, 0.12),
                    _ when FixtureWings.Contains(w) => FixtureWing(w),
                    _ when w.EndsWith(".foil", StringComparison.Ordinal) => File.ReadAllBytes(w),
                    _ => throw new InvalidOperationException($"CFDW_MESH_SURVEY_WINGS: '{w}' is not example, tapered or one of {string.Join(", ", FixtureWings)}")
                }));
        else
        {
            int count = wings is null ? 32 : int.Parse(wings, System.Globalization.CultureInfo.InvariantCulture);
            var random = new Random(seed is null ? 82 : int.Parse(seed, System.Globalization.CultureInfo.InvariantCulture));
            double U(double lo, double hi, double step) => Math.Round((lo + (hi - lo) * random.NextDouble()) / step) * step;
            for (int tries = 0; set.Count < count && tries < 20 * count; tries++)
            {
                double root = U(100, 200, 0.1), tip = U(50, Math.Min(120, root), 0.1), sweep = U(0, 80, 0.1), dihedral = U(-25, 0, 0.1), tc = U(0.09, 0.15, 0.001);
                byte[] source = Wing(root, tip, sweep, dihedral, tc);
                string name = FormattableString.Invariant($"w{set.Count + 1:00} root {root:0.0} tip {tip:0.0} sweep {sweep:0.0} dihedral {dihedral:0.0} t/c {tc:0.000}");
                if (Geometry.Assess(FoilSource.Parse(source)).Status == GeometryStatus.Certified) set.Add((name, source));
                else Console.WriteLine($"SURVEY-REJECTED {name}: the product's geometry check does not certify it");
            }
        }
        var passed = new (int Limits, int All)[firstCells.Length];
        foreach (var (name, source) in set)
            for (int c = 0; c < firstCells.Length; c++)
            {
                string cell = FormattableString.Invariant($"{firstCells[c] * 1e6:0.###} um");
                var clock = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    var mesh = StructuredWingMesh.Build(source, firstCells[c], new DomainExtents());
                    double build = clock.Elapsed.TotalSeconds;
                    var (failed, q, wing, layers) = Limits(mesh, generatedWing: name != "example");
                    var r5 = MeshedWing(mesh, wing, source).Geometry;
                    if (!(Math.Abs(r5.AreaDeviationFraction) <= MeshGateEvaluator.MaxWingAreaDeviationFraction)) failed.Add($"R5 area {r5.AreaDeviationFraction:P3}");
                    if (!(r5.MaxAxisDeviationMeters <= MeshGateEvaluator.MaxWingBoxAxisDeviationMeters)) failed.Add($"R5 box {r5.MaxAxisDeviationMeters * 1000:0.###} mm");
                    if (failed.Count == 0) passed[c].All++;
                    if (failed.All(f => f.StartsWith("tripwire", StringComparison.Ordinal))) passed[c].Limits++;
                    Console.WriteLine(FormattableString.Invariant(
                        $"SURVEY {name} | cell {cell} | cells {mesh.Cells} | build {build:0.0} s, measure {clock.Elapsed.TotalSeconds - build:0.0} s | {(failed.Count == 0 ? "PASS" : "FAIL " + string.Join("; ", failed))}"));
                    Console.WriteLine("SURVEY-DETAIL " + name + " | cell " + cell + " | " + Detail(mesh, firstCells[c], q, wing, layers)
                        + FormattableString.Invariant($" | R5 area {r5.AreaDeviationFraction * 100:0.0000} %, box {r5.MaxAxisDeviationMeters * 1000:0.0000} mm"));
                }
                catch (ContractError e)
                {
                    Console.WriteLine($"SURVEY {name} | cell {cell} | refused by the mesher | FAIL {e.Code}: {e.Message}");
                }
            }
        for (int c = 0; c < firstCells.Length; c++)
            Console.WriteLine(FormattableString.Invariant($"SURVEY-COUNT cell {firstCells[c] * 1e6:0.###} um: {passed[c].Limits} of {set.Count} pass the mesh limits, {passed[c].All} the tripwires too"));
        if (wings is not (null or "32") || seed is not (null or "82")) return;
        string Counts(Func<int, (int, int)> of) => string.Join(", ", firstCells.Select((h, c) => FormattableString.Invariant($"{h * 1e6:0.###} um: {of(c)}")));
        Equal(Counts(c => SurveyPasses.GetValueOrDefault(Math.Round(firstCells[c] * 1e6, 3))), Counts(c => passed[c]), $"wings of {set.Count} that pass (the mesh limits, the tripwires too)");
    }

    /// <summary>
    /// How many of the survey's 32 wings (seed 82) pass, by first-cell centre in micrometres, at revision 5: the mesh limits alone, and with
    /// the two tripwires, which guard the shape of the mesh and are no quality limit.
    /// </summary>
    // The limits column at 1.25 and 1.15 um is counted from the survey log of 2026-12-30; its assertion has not run green. The reader of
    // record observed the actual counts equal to this table at all three first cells on 2026-12-30: an observation, not a run of the assertion.
    private static readonly Dictionary<double, (int Limits, int All)> SurveyPasses = new() { [1.4] = (28, 20), [1.25] = (22, 17), [1.15] = (20, 16) };

    /// <summary>
    /// FR-068: run 4a45403d's y+ peak (2.064, limit 2) sat on the wing's own last spanwise strips around the leading edge, not on
    /// the cap (1.501). The wall cell there is thinned; inboard and on the cap it keeps the case's first layer height.
    /// </summary>
    private static void TipEdgeFirstCell(StructuredWingMeshData mesh, int start, int count, double[] tripleVolumes, double firstCell, double refinement)
    {
        double h1 = 2 * firstCell / refinement;
        var (edge, cap, cornerEdge, cornerCap, edgeMax, inboardMin, capMax, cornerEdgeMax, cornerCapMax, _) = FirstCells(mesh, start, count, tripleVolumes);
        True(edge > 0 && cap > 0, $"tip edge faces {edge}, cap faces {cap}");
        True(edgeMax <= 0.75 * h1, $"first cell within 0.2 mm of the tip edge {edgeMax * 1e6:0.000} um (first layer {h1 * 1e6:0.0} um)");
        True(inboardMin >= 0.95 * h1, $"first cell inboard {inboardMin * 1e6:0.000} um");
        // Below 1.25 um the cap keeps the thin cell's series (FR-082 option B): its first cell is the beyond-tip quantum, not h1.
        double hCap = StructuredWingMesh.DerivedFor(firstCell, refinement == 1.0 ? new StructuredWingMesh.Options() : new StructuredWingMesh.Options().Refined(refinement)).BeyondTipQuantum;
        True(capMax <= 1.05 * hCap, $"first cell on the cap {capMax * 1e6:0.000} um (beyond-tip quantum {hCap * 1e6:0.0} um)");
        // FR-077: scaled to 25 knots, run 804cfd8e's y+ is over 2 on 28 faces around the tip's leading-edge corner and nowhere else.
        True(cornerEdge > 0 && cornerCap > 0, $"corner faces: wing {cornerEdge}, cap {cornerCap}");
        True(cornerEdgeMax <= 0.52 * h1, $"first cell at the tip's leading-edge corner {cornerEdgeMax * 1e6:0.000} um (first layer {h1 * 1e6:0.0} um)");
        True(cornerCapMax <= 0.72 * h1, $"first cell on the cap at the leading-edge corner {cornerCapMax * 1e6:0.000} um");
    }

    /// <summary>
    /// What the CFD lens asked the probe to record for each mesh (2026-12-16, condition 2): the checkMesh measures, the tripwires, the
    /// layer probe by region and its expansion, the layer growth at the 2 mm handover, the counts, and the written first-cell heights.
    /// </summary>
    private static string Detail(StructuredWingMeshData mesh, double firstCell, StructuredMeshQuality q, (string Name, string Type, int Start, int Count) wing, WallLayerReport? layers)
    {
        var o = new StructuredWingMesh.Options();
        double h1 = 2 * firstCell, length = Math.Max(new DomainExtents().UpstreamChords + 0.25, new DomainExtents().VerticalChords) * StructuredWingMesh.Options.ReferenceChordMeters;
        int j1 = (int)Math.Ceiling(Math.Log(o.LayerHandoverMeters / h1) / Math.Log(o.LayerGrowth));
        var d = StructuredWingMesh.Distribution(h1, length, j1, o.LayerGrowth, j1 + o.FarFieldCells);
        double handover = (d[j1 + 1] - d[j1]) / (d[j1] - d[j1 - 1]);
        var cells = FirstCells(mesh, wing.Start, wing.Count, q.TripleVolumes);
        string regions = layers is null ? "none" : string.Join(", ", layers.Regions.Select(r => FormattableString.Invariant($"{r.Region} {r.Faces} faces {r.FractionAtLeast10:0.0000} at 10+ (min {r.MinLayers})")));
        static string I(FormattableString f) => FormattableString.Invariant(f);
        return I($"aspect {q.MaxAspectRatio:0.0}, skewness {q.MaxSkewness:0.000}, non-orthogonality {q.MaxNonOrthogonality:0.00}, min weight {q.MinWeight:0.0000}, face tets {q.FaceTetFailures}, non-positive volumes {q.NonPositiveVolumes}")
            + FormattableString.Invariant($" | pole fan: arc {mesh.PoleFan.FanArc * 1000:0.###} mm, pole {mesh.PoleFan.PoleAngleDegrees:0.###} deg, lines {mesh.PoleFan.LinesIntoPole}, first seam gap {mesh.PoleFan.FirstSeamGap * 1000:0.####} mm, LE arc {mesh.PoleFan.LeArcDegrees:0.###} deg")
            + " | worst: " + Places(mesh, q)
            + I($" | tilt outer {q.OuterTipTilt:0.0}, corner {q.CornerTilt:0.0}")
            + I($" | layers: {regions}; expansion p95 {layers?.ExpansionRatioP95:0.0000}, max {layers?.ExpansionRatioMax:0.0000}; growth at the handover {handover:0.000} (layer {j1}, example's root chord)")
            + " | " + Sizes(mesh, q)
            + I($" | cells {mesh.Cells}, core cells per line {mesh.CoreCells}, radial cells {mesh.RadialCells}, wing stations {mesh.WingStations}, stations {mesh.Stations}")
            + I($" | first layer, um: median {cells.Median * 1e6:0.000}, tip edge max {cells.EdgeMax * 1e6:0.000}, cap max {cells.CapMax * 1e6:0.000}, corner wing max {cells.CornerEdgeMax * 1e6:0.000}, corner cap max {cells.CornerCapMax * 1e6:0.000}, inboard min {cells.InboardMin * 1e6:0.000}");
    }

    /// <summary>The written first-cell heights on the wing patch (cell volume over face area): counts and extremes by place, and the median.</summary>
    private static (int Edge, int Cap, int CornerEdge, int CornerCap, double EdgeMax, double InboardMin, double CapMax, double CornerEdgeMax, double CornerCapMax, double Median)
        FirstCells(StructuredWingMeshData mesh, int start, int count, double[] tripleVolumes)
    {
        double tip = 0, leX = double.MaxValue, leZ = 0;
        var heights = new double[count];
        for (int f = start; f < start + count; f++)
            for (int i = mesh.FaceStart[f]; i < mesh.FaceStart[f + 1]; i++) tip = Math.Max(tip, mesh.Y[mesh.FaceNodes[i]]);
        for (int f = start; f < start + count; f++)
            for (int i = mesh.FaceStart[f]; i < mesh.FaceStart[f + 1]; i++)
            {
                int p = mesh.FaceNodes[i];
                if (mesh.Y[p] == tip && mesh.X[p] < leX) { leX = mesh.X[p]; leZ = mesh.Z[p]; }
            }
        double edgeMax = 0, inboardMin = double.MaxValue, capMax = 0, cornerEdgeMax = 0, cornerCapMax = 0;
        int edge = 0, cap = 0, cornerEdge = 0, cornerCap = 0;
        for (int f = start; f < start + count; f++)
        {
            int s = mesh.FaceStart[f], n = mesh.FaceStart[f + 1] - s;
            double x = 0, y = 0, z = 0, yMin = double.MaxValue, ax = 0, ay = 0, az = 0;
            for (int i = 0; i < n; i++)
            {
                int p = mesh.FaceNodes[s + i], r = mesh.FaceNodes[s + (i + 1) % n];
                x += mesh.X[p] / n; y += mesh.Y[p] / n; z += mesh.Z[p] / n; yMin = Math.Min(yMin, mesh.Y[p]);
                ax += mesh.Y[p] * mesh.Z[r] - mesh.Z[p] * mesh.Y[r];
                ay += mesh.Z[p] * mesh.X[r] - mesh.X[p] * mesh.Z[r];
                az += mesh.X[p] * mesh.Y[r] - mesh.Y[p] * mesh.X[r];
            }
            double height = tripleVolumes[mesh.Owner[f]] / 3 / (0.5 * Math.Sqrt(ax * ax + ay * ay + az * az));
            bool corner = Math.Sqrt((x - leX) * (x - leX) + (z - leZ) * (z - leZ)) < 1.5e-3;
            heights[f - start] = height;
            if (corner && yMin == tip) { cornerCap++; cornerCapMax = Math.Max(cornerCapMax, height); }
            else if (corner && tip - y < 5e-5) { cornerEdge++; cornerEdgeMax = Math.Max(cornerEdgeMax, height); }
            if (yMin == tip) { cap++; capMax = Math.Max(capMax, height); }
            else if (tip - y < 2e-4) { edge++; edgeMax = Math.Max(edgeMax, height); }
            else if (tip - y > 0.02) inboardMin = Math.Min(inboardMin, height);
        }
        Array.Sort(heights);
        return (edge, cap, cornerEdge, cornerCap, edgeMax, inboardMin, capMax, cornerEdgeMax, cornerCapMax, heights[count / 2]);
    }

    /// <summary>
    /// What a change of the spacing can worsen without a limit of the gate seeing it (the CFD lens, 2026-12-31): the largest ratio of volumes across a face,
    /// in the C-grid, in the core, across their joint and between stations; the smallest volume of each block; the cells of each; and a hash of every node.
    /// </summary>
    private static string Sizes(StructuredWingMeshData m, StructuredMeshQuality q)
    {
        double[] ratio = new double[4], least = [double.MaxValue, double.MaxValue];
        int[] cells = new int[2];
        int Block(int cell) => m.CellColumn[cell] >= m.CoreColumnStart ? 1 : 0;
        for (int c = 0; c < m.Cells; c++) { cells[Block(c)]++; least[Block(c)] = Math.Min(least[Block(c)], q.TripleVolumes[c] / 3); }
        for (int f = 0; f < m.Neighbour.Length; f++)
        {
            int a = m.Owner[f], b = m.Neighbour[f], kind = m.CellColumn[a] == m.CellColumn[b] ? 3 : Block(a) != Block(b) ? 2 : Block(a);
            double r = q.TripleVolumes[a] / q.TripleVolumes[b];
            ratio[kind] = Math.Max(ratio[kind], Math.Max(r, 1 / r));
        }
        using var sha = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        foreach (double[] axis in new[] { m.X, m.Y, m.Z }) sha.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(axis.AsSpan()));
        return FormattableString.Invariant($"largest volume ratio C {ratio[0]:0.00}, core {ratio[1]:0.00}, joint {ratio[2]:0.00}, stations {ratio[3]:0.00}; smallest volume C {least[0]:0.00e+0}, core {least[1]:0.00e+0} m3; cells C {cells[0]}, core {cells[1]}; nodes {Convert.ToHexStringLower(sha.GetHashAndReset())[..12]}");
    }

    /// <summary>
    /// Where each worst value sits, for a mesher change aimed at it: the block, the column's indices, mm from the tip's leading edge in x and z
    /// and past the tip in y; then the sizes in um of the cell on each side of the face, in x (chordwise), y (the station step) and z (thickness
    /// for a cap or core cell; a C cell's thickness is along its wall normal), and the wall cell's height under a C column at the tip's station.
    /// </summary>
    private static string Places(StructuredWingMeshData m, StructuredMeshQuality q)
    {
        var (fc, cc) = (q.FaceCentres, q.CellCentres);
        int radial = Math.Max(1, m.RadialCells);
        string Column(int cell) => m.CellColumn[cell] is var column && column >= m.CoreColumnStart
            ? FormattableString.Invariant($"core line {(column - m.CoreColumnStart) / Math.Max(1, m.CoreCells)}, cell {(column - m.CoreColumnStart) % Math.Max(1, m.CoreCells)}")
            : FormattableString.Invariant($"C tau {column / radial}, j {column % radial}");
        var sought = new Dictionary<int, double[]>();
        (string What, double[] Centre, int A, int B)[] rows =
        [
            ("aspect", cc[(3 * q.AspectCell)..(3 * q.AspectCell + 3)], q.AspectCell, -1), Face("non-orthogonality", q.Faces.NonOrthogonality), Face("skewness", q.Faces.Skewness),
            Face("min weight", q.Faces.Weight), Face("outer tilt", q.Faces.OuterTilt), Face("corner tilt", q.Faces.CornerTilt)
        ];
        (string, double[], int, int) Face(string what, int f) => (what, fc[(3 * f)..(3 * f + 3)], m.Owner[f], f < m.Neighbour.Length ? m.Neighbour[f] : -1);
        foreach (var (_, _, a, b) in rows)
            foreach (int cell in new[] { a, b }.Where(c => c >= 0))
                sought[cell] = [double.MaxValue, double.MaxValue, double.MaxValue, double.MinValue, double.MinValue, double.MinValue];
        for (int f = 0; f < m.Faces; f++)
            for (int side = 0; side < (f < m.Neighbour.Length ? 2 : 1); side++)
                if (sought.TryGetValue(side == 0 ? m.Owner[f] : m.Neighbour[f], out var box))
                    for (int i = m.FaceStart[f]; i < m.FaceStart[f + 1]; i++)
                    {
                        double[] at = [m.X[m.FaceNodes[i]], m.Y[m.FaceNodes[i]], m.Z[m.FaceNodes[i]]];
                        for (int d = 0; d < 3; d++) { box[d] = Math.Min(box[d], at[d]); box[3 + d] = Math.Max(box[3 + d], at[d]); }
                    }
        var wing = m.Patches.Single(p => p.Name == "wing");
        // The wall cell of a C column in the last strip before the tip: its volume over its wall face.
        string WallHeight(int cell)
        {
            if (cell < 0 || m.CellColumn[cell] >= m.CoreColumnStart) return "none";
            int column = m.CellColumn[cell] / radial * radial, at = -1;
            for (int f = wing.Start; f < wing.Start + wing.Count; f++)
                if (m.CellColumn[m.Owner[f]] == column && (at < 0 || fc[3 * f + 1] > fc[3 * at + 1])) at = f;
            if (at < 0) return "none";
            int s = m.FaceStart[at], n = m.FaceStart[at + 1] - s;
            double ax = 0, ay = 0, az = 0;
            for (int i = 0; i < n; i++)
            {
                int a = m.FaceNodes[s + i], b = m.FaceNodes[s + (i + 1) % n];
                ax += m.Y[a] * m.Z[b] - m.Z[a] * m.Y[b]; ay += m.Z[a] * m.X[b] - m.X[a] * m.Z[b]; az += m.X[a] * m.Y[b] - m.Y[a] * m.X[b];
            }
            return FormattableString.Invariant($"{q.TripleVolumes[m.Owner[at]] / 3 / (0.5 * Math.Sqrt(ax * ax + ay * ay + az * az)) * 1e6:0.###} um");
        }
        string Size(int cell) => cell < 0 ? "boundary" : sought[cell] is var b
            ? FormattableString.Invariant($"{Column(cell)}: {(b[3] - b[0]) * 1e6:G5} x {(b[4] - b[1]) * 1e6:G5} x {(b[5] - b[2]) * 1e6:G5}") : "";
        return string.Join("; ", rows.Select(r => FormattableString.Invariant(
            $"{r.What} at x {(r.Centre[0] - q.Tip.LeX) * 1000:0.###}, y {(r.Centre[1] - q.Tip.Y) * 1000:0.####}, z {(r.Centre[2] - q.Tip.LeZ) * 1000:0.###} mm [{Size(r.A)} | {Size(r.B)} um; wall {WallHeight(r.A)}]")));
    }
}

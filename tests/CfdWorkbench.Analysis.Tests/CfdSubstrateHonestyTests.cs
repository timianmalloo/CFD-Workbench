using System.Diagnostics;
using System.Globalization;
using System.Text;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Tests.Shared;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// W6a substrate honesty (plan next-waves-windows-guided-openfoam, C row exit item 2; Test Architect G1, G4):
/// the pipeline stages the product's own wing STL, the mesh step runs snappyHexMesh and parses checkMesh into
/// <see cref="MeshMetrics"/>, peak RSS is read inside the distro, a non-OpenFOAM backend is refused, and the live
/// checks (CFDW_LIVE_WSL_SMOKE=1, Windows) observe cancel, tree-kill escalation and orphans with their own
/// <c>ps -eo pid,args</c>, independent of <see cref="LocalCfdRunSubstrate.ScanOrphansAsync"/>.
/// </summary>
internal static class CfdSubstrateHonestyTests
{
    // "Face interpolation weight : minimum: 0.036274011" in checkMesh-wing-snappy-v2512.log.
    private const double FixtureFaceWeight = 0.036274011;
    /// <summary>Stubbed runs: the name the setup imports. Live checks use <see cref="LiveDistro"/>.</summary>
    private const string Distro = RouteCatalogue.WslDistroName;

    /// <summary>The distro the product's run picks on this computer (Ruling 339): -arm64 on the developer laptop.</summary>
    private static string LiveDistro => CfdSubstrateQualification.SetupDistro(new SetupFactStore());

    internal static void Run()
    {
        Check("CfdSubstrate_Pipeline_StagesWingStlFromProductTessellation", StagesWingStl);
        Check("CfdSubstrate_MeshStep_RunsSnappyAndParsesCheckMeshMetrics", MeshStepParsesMetrics);
        Check("CfdSubstrate_Scan_NeverCleanWhenItDoesNotKnow", ScanNeverCleanWhenItDoesNotKnow);
        Check("CfdSubstrate_CartesianMesh_LostOutput_Fails", CartesianMeshLostOutput);
        Check("CfdSubstrate_DomainRows_InRootChords_SweptPasses_ShortDomainFails", DomainRowsInRootChords);
        Check("CfdSubstrate_DomainRows_SectionCase_InItsOwnChord", DomainRowsSection);
        Check("CfdSubstrate_MeshStep_CfMesh_FeatureEdgesThenCartesianMeshThenCheckMesh", MeshStepCfMesh);
        Check("CfdSubstrate_MeshStep_CfMesh_TerminatedAtExitZero_IsAFailedMesh", MeshStepCfMeshTerminated);
        Check("CfdSubstrate_MeshStep_Gmsh_GmshThenGmshToFoamThenPatchTypesThenCheckMesh", MeshStepGmsh);
        Check("CfdSubstrate_MeshStep_Structured_NoMesherApp_UnstagedFoilFailsWithoutCheckMesh", MeshStepStructuredUnstaged);
        Check("CfdSubstrate_MeshStep_Structured_CancelWhileBuilding_IsACancelledStep", MeshStepStructuredCancelled);
        Check("CfdSubstrate_Solve_Structured_DecomposeThenMpirunSixteenThenReconstruct", SolveStructuredParallel);
        Check("CfdSubstrate_Pipeline_Section2D_StagesProductDatAndSectionSurface", StagesSection);
        Check("CfdSubstrate_MeshStep_Section2D_BlockMeshOnlyThenCheckMesh", MeshStepSection);
        Check("CfdRunRecord_Section2D_NamesTheSection_3DRecordHasNoSectionKey", RecordNamesSection);
        Check("CfdSubstrate_PeakRss_ReadInsideDistro_NotRecordedWhenAbsent", PeakRssInsideDistro);
        Check("CfdSubstrate_RefusesNonOpenFoamBackend_TypedCode", RefusesNonOpenFoamBackend);
        Check("CfdSubstrate_UnnamedDistro_IsTheNameTheSetupImports", UnnamedDistroIsTheSetupName);

        bool live = OperatingSystem.IsWindows() &&
            string.Equals(Environment.GetEnvironmentVariable("CFDW_LIVE_WSL_SMOKE"), "1", StringComparison.Ordinal);
        if (live)
        {
            Check("CfdSubstrate_Live_OrphanScanAndTreeKillEscalation", LiveOrphanScanAndTreeKill);
            Check("CfdSubstrate_Live_CancelDuringSimpleFoam_IndependentObserver", LiveCancelDuringSimpleFoam);
        }
        else
        {
            Console.WriteLine("SKIP CfdSubstrate_Live_OrphanScanAndTreeKillEscalation live-wsl-only (set CFDW_LIVE_WSL_SMOKE=1)");
            Console.WriteLine("SKIP CfdSubstrate_Live_CancelDuringSimpleFoam_IndependentObserver live-wsl-only (set CFDW_LIVE_WSL_SMOKE=1)");
        }
        if (OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("CFDW_LIVE_WSL_CLOSING_TIP") == "1")
            Check("CfdSubstrate_Live_ClosingTip_MeshStepAndGate_NoSolve", LiveClosingTipMesh);
        else Console.WriteLine("SKIP CfdSubstrate_Live_ClosingTip_MeshStepAndGate_NoSolve live-wsl-only (set CFDW_LIVE_WSL_CLOSING_TIP=1)");
    }

    /// <summary>
    /// The live proof of slice 3 (FR-376), for a lease window: the product makes the closing-tip mesh of the wing that was solved first, checkMesh reads it
    /// in the distro and the unchanged gate judges it. Nothing is solved: the step is refused here. The five files are the solved ones, hash for hash, on ARM64.
    /// </summary>
    private static void LiveClosingTipMesh()
    {
        string root = Environment.GetEnvironmentVariable("CFDW_CLOSING_TIP_ROOT") is { Length: > 0 } folder ? Directory.CreateDirectory(folder).FullName : NewRoot("live-closing");
        byte[] foil = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(CfdRunPipelineTests.FamilyWing("closing-sheared-ellipse")).Replace("foil \"Sheared ellipse\"", "foil \"SweptInflectedSurf spike\"", StringComparison.Ordinal));
        var (session, made) = CfdRunPipelineTests.ClosingTip(foil);
        using var _ = session;
        var model = made with { Domain = new DomainExtents(12, 24, 6, 12.25) };   // the domain of the solved case
        var local = new MeshOnly(new LocalCfdRunSubstrate(root, hostOs: SetupOs.Windows, activationPathOrDistro: LiveDistro));
        var outcome = new CfdCasePipelineService(session, local) { MesherNamed = true }.ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
        var run = outcome.Run;
        Console.WriteLine($"LIVE-CLOSING-TIP {run.CurrentState} {run.Events[^1].Code}: {run.Events[^1].Reason}");
        Console.WriteLine($"LIVE-CLOSING-TIP gate {System.Text.Json.JsonSerializer.Serialize(run.MeshGate)}");
        Console.WriteLine($"LIVE-CLOSING-TIP cells {run.Resources.Cells}, lean {run.CellLean}, distance {WingShapeRule.Worst(run.ShapeDeviation)?.MaxMeters * 1000:0.0000} mm, mesh step {run.Resources.WallMs / 1000:0.0} s");
        Equal(true, local.SolveRefused && run.MeshGate is { Passed: true }, "the gate passed it, and the run ended where the solve would start");
        Equal(6_692_612L, run.Resources.Cells, "cells that checkMesh counted");
        string poly = Path.Combine(local.CaseDirectory!, "constant", "polyMesh");
        var solved = File.ReadAllLines(Path.Combine(StripFixtureTests.RepoRoot(), "docs", "proof", "closing-tip-mesh", "first-solve", "sha256.txt")).Select(l => l.Split("  ")).Where(l => l[1].StartsWith("constant/polyMesh/", StringComparison.Ordinal)).ToArray();
        Equal(5, solved.Length, "files of the solved mesh");
        foreach (string[] file in solved)
        {
            using var stream = File.OpenRead(Path.Combine(poly, file[1].Split('/')[^1]));
            bool same = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(stream)) == file[0];
            Console.WriteLine($"LIVE-CLOSING-TIP {file[1]} {(same ? "is the solved file" : "DIFFERS")}");
            Equal(true, same || System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture != System.Runtime.InteropServices.Architecture.Arm64, file[1]);
        }
    }

    /// <summary>The product's substrate without a solver: everything goes through but the solve, which ends at once.</summary>
    private sealed class MeshOnly(LocalCfdRunSubstrate local) : ICfdRunSubstrate
    {
        private readonly ICfdRunSubstrate inner = local;

        public bool SolveRefused { get; private set; }
        public string? CaseDirectory { get; private set; }

        public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, CancellationToken ct) => inner.StageCaseAsync(model, files, ct);
        public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, IReadOnlyDictionary<string, byte[]> binaryFiles, CancellationToken ct) => inner.StageCaseAsync(model, files, binaryFiles, ct);
        public Task<int?> ReadCoreCountAsync(CancellationToken ct) => inner.ReadCoreCountAsync(ct);
        public Task<SubstrateProcessResult> ExecuteStepAsync(SubstrateStepRequest request, CancellationToken ct)
        {
            CaseDirectory = request.CaseDirectory;
            if (request.Step is SubstrateStepKind.Mesh or SubstrateStepKind.CheckMesh) return inner.ExecuteStepAsync(request, ct);
            SolveRefused = true;
            return Task.FromResult(new SubstrateProcessResult(1, "", "", false, false, 0, FailureReason: "This proof solves nothing."));
        }
        public Task<SubstrateCancelResult> CancelRunAsync(string runKey, TimeSpan boundedWait, CancellationToken ct) => inner.CancelRunAsync(runKey, boundedWait, ct);
        public Task<OrphanScanResult> ScanOrphansAsync(string runKey, CancellationToken ct) => inner.ScanOrphansAsync(runKey, ct);
        public Task<OrphanScanResult> ScanEndedRunAsync(string runKey, CancellationToken ct) => inner.ScanEndedRunAsync(runKey, ct);
        public string? DistroName => inner.DistroName;
        public string? RunsRoot => inner.RunsRoot;
    }

    private static void StagesWingStl()
    {
        string root = NewRoot("stl");
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session);
            var substrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true);
            new CfdCasePipelineService(session, substrate).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();

            string staged = Path.Combine(substrate.LastCaseDirectory!, "constant", "triSurface", "wing.stl");
            Equal(true, File.Exists(staged), "constant/triSurface/wing.stl staged by the pipeline");

            // The independent oracle: the product's own half-wing tessellation of the accepted revision.
            var snapshot = session.Snapshot();
            string name = session.InspectAccepted().Authored.Name ?? "foil";
            int revision = session.RevisionOf(snapshot.AcceptedId).Ordinal;
            byte[] expected = StlExport.Build(snapshot.Source, name, revision, StlScope.Half, StlExport.PrintMm).Bytes;
            Equal(Identity.Blake3(expected), Identity.Blake3(File.ReadAllBytes(staged)), "wing.stl BLAKE3");
        }
        finally { DeleteRoot(root); }
    }

    private static void MeshStepParsesMetrics()
    {
        string root = NewRoot("mesh");
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session);
            string checkMeshLog = File.ReadAllText(Path.Combine(StripFixtureTests.RepoRoot(), "tests", "CfdWorkbench.Analysis.Tests",
                "Fixtures", "cfd", "checkMesh-wing-snappy-v2512.log"));
            var seen = new List<ProcessRunRequest>();
            var runner = new ScriptedRunner(req =>
            {
                seen.Add(req);
                bool isCheckMesh = req.Arguments.Contains("checkMesh");
                return new ProcessRunResult(0, isCheckMesh ? checkMeshLog : "Disallowing\nEnd\n",
                    "\tMaximum resident set size (kbytes): 1000\n", false, false, 5);
            });
            var substrate = new LocalCfdRunSubstrate(root, runner, SetupOs.Windows, Distro);
            var stage = substrate.StageCaseAsync(model, OpenFoamCaseEmitter.EmitCaseFiles(model), CancellationToken.None).GetAwaiter().GetResult();

            var res = substrate.ExecuteStepAsync(new SubstrateStepRequest(model.ComputeCaseKey(), stage.CaseDirectory, stage.HomeDirectory,
                CfdBackendKind.OpenFoamEsi, SubstrateStepKind.Mesh, RootChordMeters: 0.12), CancellationToken.None).GetAwaiter().GetResult();

            string[] apps = [.. seen.Select(r => new[] { "blockMesh", "snappyHexMesh", "checkMesh" }.FirstOrDefault(a => r.Arguments.Contains(a)) ?? "?")];
            Equal("blockMesh,snappyHexMesh,checkMesh", string.Join(",", apps), "mesh step apps in order");
            // Every child runs in the run directory with an absolute -case (never the caller's working directory).
            string wslCase = SolverLauncherPolicy.ToWslPath(stage.CaseDirectory);
            foreach (var r in seen)
            {
                Equal(stage.CaseDirectory, r.WorkingDirectory, "child working directory");
                int at = r.Arguments.ToList().IndexOf("-case");
                Equal(true, at >= 0 && r.Arguments[at + 1] == wslCase, "absolute -case");
            }

            var m = res.ObservedMeshMetrics;
            Equal(true, m is not null, "ObservedMeshMetrics parsed from the checkMesh log");
            Equal(55.951698, m!.MaxNonOrthogonalityDeg);
            Equal(2.5234226, m.MaxInternalSkewness);
            Equal(2.5479143e-11, m.MinCellVolume);
            Equal(3, m.FailedCheckMeshCount);
            Equal(true, Math.Abs(m.MinFaceWeight - FixtureFaceWeight) < 1e-12, $"face weight parsed: {m.MinFaceWeight}");
            // Ruling 315: no polyMesh in this scripted case, so layers, ratio, regions and the determinant split are
            // unmeasured and fail closed; the determinant fields are never the one checkMesh minimum.
            Equal(true, double.IsNaN(m.MinCellDeterminantLayer) && double.IsNaN(m.MinCellDeterminantCore), "determinant split not computed");
            Equal(false, m.DeterminantSplitComputed);
            Equal(true, double.IsNaN(m.LayerCoverage20PlusFraction) && double.IsNaN(m.LayerExpansionRatio), "layers unmeasured");
            Equal(0, m.RegionCoverage.Count, "no region measured");
            Equal(true, m.Geometry is null, "no STL in the scripted case: geometry unmeasured");
            Equal(3, m.FailedCheckNames?.Count ?? -1, "failed checks by name");
            Equal("Cells with small determinant (< 0.001)", m.FailedCheckNames![0]);
            Equal(false, MeshGateEvaluator.EvaluateMeshGate(m, new MeshGateOptions()).Passed, "unmeasured layers fail the gate");
            string[] checkArgs = [.. seen.Single(r => r.Arguments.Contains("checkMesh")).Arguments];
            Equal(true, checkArgs.Contains("-writeFields") && checkArgs.Contains("(cellDeterminant)"), "checkMesh writes the determinant field");
            // The fixture's boxes: domain x -1.44..3, wing patch x -2.44e-19..0.11877258; the wing's root chord is 0.12 m, so
            // upstream = 1.44 / 0.12 = 12.000 and downstream = (3 - 0.11877258) / 0.12 = 24.010 root chords (Ruling 379).
            Equal(true, Math.Abs(m.UpstreamChords - 12.0) < 0.005, $"upstream chords measured from the mesh: {m.UpstreamChords}");
            Equal(true, Math.Abs(m.DownstreamChords - 24.010) < 0.005, $"downstream chords measured from the mesh: {m.DownstreamChords}");
        }
        finally { DeleteRoot(root); }
    }

    /// <summary>The gate's two domain rows for a domain and a wing patch box, and what the patch box's X extent gave as the chord before Ruling 379.</summary>
    private static (double Up, double Down, double UpBefore, double DownBefore, List<MeshGateFailure> Failures) DomainRows(
        string fixture, (double Min, double Max) domain, (double Min, double Max) wing, double? chord)
    {
        var summary = new CheckMeshSummary(1, 1e-12, 40, 1, 0.5, 0, 0, 0, 0, (domain.Min, 0, -1, domain.Max, 1, 1), (wing.Min, 0, -0.01, wing.Max, 0.4, 0.01));
        var metrics = LocalCfdRunSubstrate.BuildMetrics(summary, null, null, chord);
        var failures = MeshGateEvaluator.EvaluateMeshGate(metrics, new MeshGateOptions(WallTreatmentKind.WallResolved)).Failures
            .Where(f => f.Measure is "UpstreamChords" or "DownstreamChords").ToList();
        double extent = wing.Max - wing.Min;
        var rows = (metrics.UpstreamChords, metrics.DownstreamChords, (wing.Min - domain.Min) / extent, (domain.Max - wing.Max) / extent, failures);
        Console.WriteLine(FormattableString.Invariant(
            $"DOMAIN_ROWS {fixture}: before {rows.Item3:R} / {rows.Item4:R}, after {rows.UpstreamChords:R} / {rows.DownstreamChords:R}, failed rows {failures.Count}"));
        return rows;
    }

    /// <summary>
    /// FR-202 (Rulings 375 and 379): the domain rows are the mesh's X gaps in root chords, the chord the mesher sizes the domain by. Sweep
    /// moves a section aft and makes no chord longer, so the swept wing's 12 and 24 chord domain passes; a domain short in root chords
    /// fails, even one long enough in mean chords.
    /// </summary>
    private static void DomainRowsInRootChords()
    {
        const double tolerance = 1e-6;   // chords; the wall nodes and the root chord come from one placement
        static ((double, double) Domain, (double Min, double Max) Wing) Boxes(byte[] source, DomainExtents extents)
        {
            var mesh = StructuredWingMesh.Build(source, 1.4e-6, extents);
            var wing = mesh.Patches.Single(p => p.Name == "wing");
            var x = mesh.FaceNodes[mesh.FaceStart[wing.Start]..mesh.FaceStart[wing.Start + wing.Count]].Select(node => mesh.X[node]).ToArray();
            return ((mesh.X.Min(), mesh.X.Max()), (x.Min(), x.Max()));
        }
        static double RootIsLargest(byte[] source)
        {
            double root = StructuredWingMesh.RootChordMeters(source);
            double largest = Placement.PlacedSections(source, [.. Enumerable.Range(0, 101).Select(i => i / 100.0)], [0.0, 1.0]).Select(s => s.Upper[^1].X - s.Upper[0].X).Aggregate(Math.Max);
            Equal(true, largest <= root * (1 + 1e-9), $"the largest chord {largest:R} is the root's {root:R}");
            return root;
        }

        // (i) The swept fixture: its X extent is 1.267 root chords.
        byte[] swept = Wing(120, 72, 80, -24, 0.12);
        double chord = RootIsLargest(swept);
        var (domain, wing) = Boxes(swept, new DomainExtents());
        var rows = DomainRows("swept 120/72 sweep 80", domain, wing, chord);
        Equal(0, rows.Failures.Count, "the swept wing's domain rows pass: " + string.Join("; ", rows.Failures.Select(f => f.Message)));
        Equal(true, Math.Abs(rows.Up - 12) <= tolerance && Math.Abs(rows.Down - 24) <= tolerance, $"12 and 24 root chords: {rows.Up:R}, {rows.Down:R}");

        // (ii) The gate keeps its teeth: just short on either side fails with the value and the limit.
        var shortUp = DomainRows("swept, 9.9 upstream", (wing.Min - 9.9 * chord, wing.Max + 24 * chord), wing, chord).Failures;
        Equal(true, shortUp is [{ Measure: "UpstreamChords", Threshold: MeshGateEvaluator.MinUpstreamChordsLimit } up] && Math.Abs(up.Observed - 9.9) < 1e-9, "9.9 upstream fails alone");
        var shortDown = DomainRows("swept, 19.9 downstream", (wing.Min - 12 * chord, wing.Max + 19.9 * chord), wing, chord).Failures;
        Equal(true, shortDown is [{ Measure: "DownstreamChords", Threshold: MeshGateEvaluator.MinDownstreamChordsLimit } down] && Math.Abs(down.Observed - 19.9) < 1e-9, "19.9 downstream fails alone");

        // (iii) The unswept reference wing.
        byte[] example = Example();
        chord = RootIsLargest(example);
        (domain, wing) = Boxes(example, new DomainExtents());
        rows = DomainRows("example (unswept)", domain, wing, chord);
        Equal(0, rows.Failures.Count, "the reference wing's domain rows pass");

        // (iv) Tapered: 9.5 root chords upstream are more than 10 mean chords, and fail.
        byte[] tapered = Wing(200, 100, 60, 0, 0.12);
        chord = RootIsLargest(tapered);
        (domain, wing) = Boxes(tapered, new DomainExtents(UpstreamChords: 9.5, VerticalChords: 9));
        double inMeanChords = (wing.Min - domain.Item1) / ReferenceQuantities.From(tapered).CRef;
        rows = DomainRows(FormattableString.Invariant($"tapered 200/100, {inMeanChords:0.000} mean chords upstream"), domain, wing, chord);
        Equal(true, inMeanChords >= 10, $"at least 10 mean chords upstream: {inMeanChords:R}");
        Equal(true, rows.Failures is [{ Measure: "UpstreamChords" }] && Math.Abs(rows.Up - 9.5) <= tolerance, $"9.5 root chords upstream fail: {rows.Up:R}");

        // (vi) G-09 (Ruling 383): a wing that is widest off its root. The gate takes the largest section chord, so a domain of 12 root chords
        // is 9.6 of a chord 1.25 times the root's, and fails; at 1.1 times it is 10.9, and passes.
        foreach (var (ratio, upstream, passes) in new[] { (1.25, 9.6, false), (1.1, 10.909, true) })
        {
            byte[] wide = WidestOffTheRoot(ratio);
            using var session = new AuthoringSession();
            session.Open(wide, Guid.NewGuid().ToString("D"), false);   // FoilDSL admits it
            chord = ChordHandedToTheMeshStep(session);
            (domain, wing) = Boxes(wide, new DomainExtents());
            rows = DomainRows(FormattableString.Invariant($"widest at {ratio} root chords"), domain, wing, chord);
            Equal(true, Math.Abs(rows.Up - upstream) < 0.01, $"{ratio}: upstream in largest chords, expected {upstream}: {rows.Up:R}");
            Equal(passes, rows.Failures.All(f => f.Measure != "UpstreamChords"), $"{ratio}: the upstream row");
            if (!passes)
                Equal(true, rows.Failures.Single(f => f.Measure == "UpstreamChords") is { Threshold: MeshGateEvaluator.MinUpstreamChordsLimit } f && f.Observed == rows.Up, "the row holds the value and the limit");
        }
        // The reference wings are widest at the root, so their rows keep every digit.
        foreach (byte[] reference in new[] { Example(), Wing(200, 100, 60, 0, 0.12), Wing(120, 72, 80, -24, 0.12) })
        {
            using var session = new AuthoringSession();
            session.Open(reference, Guid.NewGuid().ToString("D"), false);
            Equal(StructuredWingMesh.RootChordMeters(reference), ChordHandedToTheMeshStep(session), "a wing that is widest at its root");
        }

        // No chord, no measure: the gate refuses both rows.
        foreach (double? none in new double?[] { null, 0, -1, double.NaN, double.PositiveInfinity })
            Equal(2, DomainRows($"chord {none?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "absent"}", domain, wing, none).Failures.Count, "no usable chord refuses both rows");
    }

    /// <summary>FR-202 (v): a section case's rows are in that section's chord, which the pipeline hands to the mesh step; a wing's is its largest.</summary>
    private static void DomainRowsSection()
    {
        string root = NewRoot("section-rows");
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = SectionModel(session) with { Domain = CfdCaseModels.SectionDomain };
            var section = model.Section!;
            var substrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true);
            new CfdCasePipelineService(session, substrate).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
            Equal<double?>(section.ChordMeters, substrate.MeshRootChordMeters, "the section's chord reaches the mesh step");

            string dict = SectionCase.BuildBlockMeshDict(model);
            string vertices = dict[(dict.IndexOf("vertices", StringComparison.Ordinal))..dict.IndexOf("blocks", StringComparison.Ordinal)];
            double[] x = [.. System.Text.RegularExpressions.Regex.Matches(vertices, @"\((\S+) \S+ \S+\)").Select(v => double.Parse(v.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))];
            var loop = section.Loop();
            var rows = DomainRows("section (root)", (x.Min(), x.Max()), (loop.Min(p => p.X), loop.Max(p => p.X)), section.ChordMeters);
            Equal(0, rows.Failures.Count, "the section's domain rows pass");
            Equal(true, Math.Abs(rows.Up - rows.UpBefore) < 1e-9 && Math.Abs(rows.Down - rows.DownBefore) < 1e-9, "a section's patch extent is its chord: no change");

            var wing = CfdRunPipelineTests.BuildSampleModel(session);
            new CfdCasePipelineService(session, substrate).ExecuteAsync(wing, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
            Equal<double?>(StructuredWingMesh.LargestChordMeters(session.Snapshot().Source), substrate.MeshRootChordMeters, "a wing's largest chord reaches the mesh step");
        }
        finally { DeleteRoot(root); }
    }

    /// <summary>The chord the pipeline gives the mesh step of a wing run of the open foil.</summary>
    private static double ChordHandedToTheMeshStep(AuthoringSession session)
    {
        string root = NewRoot("chord");
        try
        {
            var substrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true);
            new CfdCasePipelineService(session, substrate).ExecuteAsync(CfdRunPipelineTests.BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
            return substrate.MeshRootChordMeters!.Value;
        }
        finally { DeleteRoot(root); }
    }

    /// <summary>The example wing, 120 mm at the root, with a trailing edge that makes its largest section chord <paramref name="ratio"/> times the root's.</summary>
    private static byte[] WidestOffTheRoot(double ratio)
    {
        static byte[] Bulged(double millimetres) => Wing(120, 120, 0, 0, 0.12, e => 120 + (e is > 0.2 and < 0.8 ? millimetres : 0));   // level at the root, as FoilDSL asks
        static double Largest(byte[] source) => 1000 * Placement.PlacedSections(source, [.. Enumerable.Range(0, 4001).Select(i => i / 4000.0)], [0.0, 1.0]).Select(s => s.Upper[^1].X - s.Upper[0].X).Aggregate(Math.Max);
        double low = 0, high = 200;   // the largest chord grows with the bulge
        for (int i = 0; i < 40; i++)
        {
            double middle = 0.5 * (low + high);
            if (Largest(Bulged(middle)) < 120 * ratio) low = middle; else high = middle;
        }
        return Bulged(high);
    }

    private static byte[] Example() => File.ReadAllBytes(Path.Combine(StripFixtureTests.RepoRoot(), "src", "CfdWorkbench.Desktop", "Assets", "example.foil"));

    /// <summary>The example wing with another planform (mm), as StructuredWingMeshTests.Wing makes it for the mesher's own checks.</summary>
    private static byte[] Wing(double root, double tip, double sweep, double dihedral, double thickness, Func<double, double>? trailing = null)
    {
        double[] eta = [0, 0.1, 0.3, 0.5, 0.7, 0.9, 1];
        static double Share(double e) => Math.Max(0, (e - 0.1) / 0.9);
        string Points(Func<double, double> v) => "points [" + string.Join(", ", eta.Select(e => FormattableString.Invariant($"({e:0.####}, {v(e):0.####})"))) + "]";
        string text = System.Text.Encoding.UTF8.GetString(Example());
        foreach (var (curve, value) in new (string, Func<double, double>)[]
            { ("leading cv", e => sweep * Share(e)), ("trailing cv", trailing ?? (e => root + (sweep + tip - root) * Share(e))), ("dihedral cv", e => dihedral * Share(e)), ("thickness cv", _ => thickness) })
        {
            int at = text.IndexOf("points [", text.IndexOf(curve, StringComparison.Ordinal), StringComparison.Ordinal), end = text.IndexOf(']', at) + 1;
            text = text[..at] + Points(value) + text[end..];
        }
        return System.Text.Encoding.UTF8.GetBytes(text);
    }

    /// <summary>
    /// The scan before every claim that a run's work is over. It leaves out only a signal call of its own, by its whole command line, and it is
    /// clean only when it saw the list to its end: the list runs from the highest process id to process 1. Lines as the qualified distro printed
    /// them on 2026-12-30.
    /// </summary>
    private static void ScanNeverCleanWhenItDoesNotKnow()
    {
        string root = NewRoot("scan");
        const string key = "k-scan";
        try
        {
            string list = "";
            ProcessRunRequest? asked = null;
            var substrate = new LocalCfdRunSubstrate(root, new ScriptedRunner(r => { asked = r; return new ProcessRunResult(0, list, "", false, false, 5); }), SetupOs.Windows, Distro);
            string Scan(string text)
            {
                list = text;
                var scan = substrate.ScanOrphansAsync(key, CancellationToken.None).GetAwaiter().GetResult();
                return scan.ScanFailed ? "failed" : scan.Clean ? "clean" : string.Join(' ', scan.SurvivingPids);
            }
            const string head = "    PID COMMAND\n    518 /usr/bin/ps -ww -eo pid,args --sort=-pid\n    517 /init\n", tail = "      2 /init\n      1 /sbin/init\n";
            Equal("clean", Scan(head + tail), "a whole list without the run");
            Equal("--sort=-pid", asked!.Arguments[^1], "the list ends with process 1");
            Equal("412", Scan(head + "    412 simpleFoam -parallel -case /mnt/c/pkill/runs/" + key + "\n" + tail), "a solver under a folder named pkill");
            Equal("412", Scan(head + "    412 /usr/bin/time -v simpleFoam -case /mnt/c/runs/" + key + " /usr/bin/pkill\n" + tail), "a solver with our signal's name in its arguments");
            foreach (string signal in new[] { "TERM", "KILL" })
                Equal("clean", Scan(head + "    411 /usr/bin/pkill -" + signal + " -f -- " + key + "\n" + tail), "our own signal call that has not ended");
            Equal("411", Scan(head + "    411 /usr/bin/pkill -TERM -f -- " + key + "-other\n" + tail), "a signal call that is not ours");
            foreach (var (what, text) in new[]
            {
                ("an output that was lost", ""), ("the header alone", "    PID COMMAND\n"), ("a list that was cut", head + "    300 /usr/lib/systemd/systemd-udevd\n"),
                ("a list cut inside its last line", (head + tail).TrimEnd()), ("a list that goes on after process 1", head + tail + "    600 sleep 5\n"),
                ("another text", "wsl: Failed to start\n1\n")
            })
                Equal("failed", Scan(text), what);
        }
        finally { DeleteRoot(root); }
    }

    /// <summary>cartesianMesh says in its output that it stopped early, and still exits 0; an output that was lost cannot say so.</summary>
    private static void CartesianMeshLostOutput()
    {
        string root = NewRoot("cfmesh-lost");
        try
        {
            string caseDir = Path.Combine(root, "case");
            Directory.CreateDirectory(Path.Combine(caseDir, "system"));
            File.WriteAllText(Path.Combine(caseDir, "system", "meshDict"), "");
            var seen = new List<string>();
            var runner = new ScriptedRunner(r =>
            {
                seen.Add(string.Join(' ', r.Arguments));
                return new ProcessRunResult(0, seen[^1].Contains("cartesianMesh", StringComparison.Ordinal) ? "" : "Disallowing\nEnd\n", "", false, false, 5);
            });
            var step = new LocalCfdRunSubstrate(root, runner, SetupOs.Windows, Distro).ExecuteStepAsync(
                new SubstrateStepRequest("k-lost", caseDir, Path.Combine(caseDir, ".home"), CfdBackendKind.OpenFoamEsi, SubstrateStepKind.Mesh), CancellationToken.None).GetAwaiter().GetResult();
            Equal("The output of cartesianMesh was not captured, so nothing says that its mesh is whole.", step.FailureReason);
            Equal(false, seen.Any(c => c.Contains("checkMesh", StringComparison.Ordinal)), "the mesh is not checked further");
        }
        finally { DeleteRoot(root); }
    }

    private static void PeakRssInsideDistro()
    {
        string root = NewRoot("rss");
        try
        {
            string stderr = "";
            var seen = new List<ProcessRunRequest>();
            var runner = new ScriptedRunner(req => { seen.Add(req); return new ProcessRunResult(0, "Disallowing\nEnd\n", stderr, false, false, 5); });
            var substrate = new LocalCfdRunSubstrate(root, runner, SetupOs.Windows, Distro);
            string caseDir = Path.Combine(root, "case");
            Directory.CreateDirectory(caseDir);
            var req = new SubstrateStepRequest("k-rss", caseDir, Path.Combine(caseDir, ".home"), CfdBackendKind.OpenFoamEsi, SubstrateStepKind.Solve);

            stderr = "\tCommand being timed: \"simpleFoam\"\n\tMaximum resident set size (kbytes): 2048\n";
            var measured = substrate.ExecuteStepAsync(req, CancellationToken.None).GetAwaiter().GetResult();
            Equal(true, seen[^1].Arguments.Contains("/usr/bin/time"), "GNU time runs inside the distro");
            Equal(true, measured.PeakRssBytes == 2_097_152L, "peak RSS from the distro's ru_maxrss");

            stderr = "";
            var missing = substrate.ExecuteStepAsync(req, CancellationToken.None).GetAwaiter().GetResult();
            object? boxed = missing.PeakRssBytes;
            Equal(true, boxed is null, "a failed measurement is not recorded, never 0");
        }
        finally { DeleteRoot(root); }
    }

    private static void RefusesNonOpenFoamBackend()
    {
        string root = NewRoot("su2");
        try
        {
            bool ran = false;
            var runner = new ScriptedRunner(_ => { ran = true; return new ProcessRunResult(0, "", "", false, false, 1); });
            var substrate = new LocalCfdRunSubstrate(root, runner, SetupOs.Windows, Distro);
            string caseDir = Path.Combine(root, "case");
            Directory.CreateDirectory(caseDir);
            File.WriteAllText(Path.Combine(caseDir, "cfdw-case.json"), "{\"Backend\":\"Su2\",\"Route\":\"structured\"}\n");
            foreach (var step in new[] { SubstrateStepKind.Mesh, SubstrateStepKind.CheckMesh, SubstrateStepKind.Solve, SubstrateStepKind.SampleFlow })
            {
                string? code = null;
                try
                {
                    substrate.ExecuteStepAsync(new SubstrateStepRequest("k-su2", caseDir, Path.Combine(caseDir, ".home"), CfdBackendKind.Su2,
                        step), CancellationToken.None).GetAwaiter().GetResult();
                }
                catch (ContractError e) { code = e.Code; }
                Equal("CFD-BACKEND-UNSUPPORTED", code);
            }
            Equal(false, ran, "no process starts for a refused backend");
        }
        finally { DeleteRoot(root); }
    }

    private static void UnnamedDistroIsTheSetupName()
    {
        string root = NewRoot("distro");
        try
        {
            var seen = new List<ProcessRunRequest>();
            var runner = new ScriptedRunner(req => { seen.Add(req); return new ProcessRunResult(0, "Disallowing\nEnd\n", "", false, false, 1); });
            var substrate = new LocalCfdRunSubstrate(root, runner, SetupOs.Windows);
            string caseDir = Path.Combine(root, "case");
            Directory.CreateDirectory(caseDir);
            substrate.ExecuteStepAsync(new SubstrateStepRequest("k-d", caseDir, Path.Combine(caseDir, ".home"), CfdBackendKind.OpenFoamEsi,
                SubstrateStepKind.Solve), CancellationToken.None).GetAwaiter().GetResult();
            var args = seen[^1].Arguments.ToList();
            Equal(RouteCatalogue.WslDistroName, args[args.IndexOf("-d") + 1], "an unnamed distro is the one the setup imports");
        }
        finally { DeleteRoot(root); }
    }

    private static void LiveOrphanScanAndTreeKill()
    {
        string root = NewRoot("live-kill");
        var planted = new List<Process>();
        try
        {
            var substrate = new LocalCfdRunSubstrate(root, hostOs: SetupOs.Windows, activationPathOrDistro: LiveDistro);

            // 1. A process that ignores SIGTERM: the orphan scan finds it, and cancel must escalate to SIGKILL.
            string stubborn = "cfdwlive" + Guid.NewGuid().ToString("N")[..12];
            planted.Add(Plant(stubborn, ignoreTerm: true));
            Equal(true, WaitFor(() => ObservePids(stubborn).Count >= 1, 20), "positive control: the observer sees the planted process");
            var scan = substrate.ScanOrphansAsync(stubborn, CancellationToken.None).GetAwaiter().GetResult();
            Equal(true, scan.SurvivingPids.Count >= 1, "ScanOrphansAsync finds the planted orphan");
            var stubbornCancel = substrate.CancelRunAsync(stubborn, TimeSpan.FromSeconds(2), CancellationToken.None).GetAwaiter().GetResult();
            Equal(true, stubbornCancel.SubstrateKillSent, "SIGTERM sent");
            Equal(true, stubbornCancel.TreeKillEscalated, "SIGTERM ignored -> escalated to SIGKILL");
            Equal(true, WaitFor(() => ObservePids(stubborn).Count == 0, 10), "observer sees 0 after cancel");
            Equal(true, stubbornCancel.OrphanScan.Clean, "the substrate's own scan agrees");

            // 2. A process that exits on SIGTERM: no escalation.
            string polite = "cfdwlive" + Guid.NewGuid().ToString("N")[..12];
            planted.Add(Plant(polite, ignoreTerm: false));
            Equal(true, WaitFor(() => ObservePids(polite).Count >= 1, 20), "positive control: polite process seen");
            var politeCancel = substrate.CancelRunAsync(polite, TimeSpan.FromSeconds(2), CancellationToken.None).GetAwaiter().GetResult();
            Equal(true, politeCancel.SubstrateKillSent, "SIGTERM sent");
            Equal(false, politeCancel.TreeKillEscalated, "SIGTERM honoured -> no escalation");
            Equal(true, WaitFor(() => ObservePids(polite).Count == 0, 10), "observer sees 0 after cancel");
            Console.WriteLine($"LIVE_TREEKILL_PASS stubborn_escalated={stubbornCancel.TreeKillEscalated} polite_escalated={politeCancel.TreeKillEscalated}");
        }
        finally
        {
            foreach (var p in planted) { try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } p.Dispose(); }
            DeleteRoot(root);
        }
    }

    private static void LiveCancelDuringSimpleFoam()
    {
        string root = NewRoot("live-cancel");
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            // A coarse mesh: the point is a real simpleFoam process to cancel, not a good mesh.
            var model = CfdRunPipelineTests.BuildSampleModel(session) with { Mesh = new MeshSettings(SurfaceLayers: 1, RefinementLevel: 2), MaxIterations = 5000 };
            var substrate = new LocalCfdRunSubstrate(root, hostOs: SetupOs.Windows, activationPathOrDistro: LiveDistro);
            var stage = substrate.StageCaseAsync(model, OpenFoamCaseEmitter.EmitCaseFiles(model), CancellationToken.None).GetAwaiter().GetResult();
            var snapshot = session.Snapshot();
            byte[] stl = StlExport.Build(snapshot.Source, "foil", 1, StlScope.Half, StlExport.DraftMm).Bytes;
            string tri = Path.Combine(stage.CaseDirectory, "constant", "triSurface");
            if (!File.Exists(Path.Combine(tri, "wing.stl")))
            {
                Directory.CreateDirectory(tri);
                File.WriteAllBytes(Path.Combine(tri, "wing.stl"), stl);
            }
            string runKey = model.ComputeCaseKey();
            var mesh = substrate.ExecuteStepAsync(new SubstrateStepRequest(runKey, stage.CaseDirectory, stage.HomeDirectory, CfdBackendKind.OpenFoamEsi,
                SubstrateStepKind.Mesh, Timeout: TimeSpan.FromMinutes(10)), CancellationToken.None).GetAwaiter().GetResult();
            Equal(0, mesh.ExitCode, "coarse mesh step");

            using var cts = new CancellationTokenSource();
            var solve = substrate.ExecuteStepAsync(new SubstrateStepRequest(runKey, stage.CaseDirectory, stage.HomeDirectory, CfdBackendKind.OpenFoamEsi,
                SubstrateStepKind.Solve, Timeout: TimeSpan.FromMinutes(10)), cts.Token);
            bool sawSolver = WaitFor(() => ObservePids(runKey).Any(l => l.Contains("simpleFoam", StringComparison.Ordinal)), 120);
            int before = ObservePids(runKey).Count(l => l.Contains("simpleFoam", StringComparison.Ordinal));
            cts.Cancel();
            var solveResult = solve.GetAwaiter().GetResult();
            var cancel = substrate.CancelRunAsync(runKey, TimeSpan.FromSeconds(5), CancellationToken.None).GetAwaiter().GetResult();
            bool none = WaitFor(() => !ObservePids(runKey).Any(l => l.Contains("simpleFoam", StringComparison.Ordinal)), 15);
            Equal(true, sawSolver && before >= 1, "positive control: >= 1 simpleFoam pid before cancel");
            Equal(true, solveResult.Cancelled, "the solve step reports Cancelled");
            Equal(true, none, "observer sees 0 simpleFoam pids after cancel");
            Equal(true, cancel.OrphanScan.Clean, "the substrate's own scan agrees");
            Console.WriteLine($"LIVE_CANCEL_PASS simpleFoam_before={before} escalated={cancel.TreeKillEscalated} wait_ms={cancel.WaitDurationMs}");
        }
        finally { DeleteRoot(root); }
    }

    /// <summary>The independent observer: <c>ps -eo pid,args</c> in the distro, filtered here by the run key.</summary>
    internal static List<string> ObservePids(string runKey)
    {
        var psi = new ProcessStartInfo("wsl.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string a in new[] { "-d", LiveDistro, "-u", "root", "-e", "ps", "-eo", "pid,args" }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        string text = p.StandardOutput.ReadToEnd();
        p.WaitForExit(15_000);
        return [.. text.Split('\n').Where(l => l.Contains(runKey, StringComparison.Ordinal) && !l.Contains(" ps -eo", StringComparison.Ordinal))];
    }

    private static Process Plant(string runKey, bool ignoreTerm)
    {
        string body = ignoreTerm ? "trap '' TERM; while :; do sleep 1; done" : "while :; do sleep 1; done";
        var psi = new ProcessStartInfo("wsl.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string a in new[] { "-d", LiveDistro, "-u", "root", "-e", "/bin/sh", "-c", body, runKey }) psi.ArgumentList.Add(a);
        return Process.Start(psi)!;
    }

    private static bool WaitFor(Func<bool> condition, int seconds)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(seconds))
        {
            if (condition()) return true;
            Thread.Sleep(500);
        }
        return condition();
    }

    private static void MeshStepCfMeshTerminated()
    {
        // Run 43f3fa05: cartesianMesh printed "Meshing process terminated!", wrote an intermediate mesh and exited 0.
        string root = NewRoot("cfterm");
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var sample = CfdRunPipelineTests.BuildSampleModel(session);
            var model = sample with { Mesh = sample.EffectiveMesh with { Mesher = MeshGenerator.CfMesh } };
            var seen = new List<ProcessRunRequest>();
            var runner = new ScriptedRunner(req =>
            {
                seen.Add(req);
                string stdout = req.Arguments.Contains("cartesianMesh")
                    ? "Disallowing\n--> FOAM Warning : \n    Meshing process terminated!\nEnd\n"
                    : "Disallowing\nEnd\n";
                return new ProcessRunResult(0, stdout, "\tMaximum resident set size (kbytes): 1000\n", false, false, 5);
            });
            var substrate = new LocalCfdRunSubstrate(root, runner, SetupOs.Windows, Distro);
            var stage = substrate.StageCaseAsync(model, OpenFoamCaseEmitter.EmitCaseFiles(model), CancellationToken.None).GetAwaiter().GetResult();
            var r = substrate.ExecuteStepAsync(new SubstrateStepRequest(model.ComputeCaseKey(), stage.CaseDirectory, stage.HomeDirectory,
                CfdBackendKind.OpenFoamEsi, SubstrateStepKind.Mesh), CancellationToken.None).GetAwaiter().GetResult();
            Equal(true, r.FailureReason?.Contains("terminated", StringComparison.Ordinal) == true, $"terminated meshing is a failure: {r.FailureReason}");
            Equal(false, seen.Any(q => q.Arguments.Contains("checkMesh")), "no checkMesh on an intermediate mesh");
        }
        finally { DeleteRoot(root); }
    }

    private static void MeshStepGmsh()
    {
        string root = NewRoot("gmsh");
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var sample = CfdRunPipelineTests.BuildSampleModel(session);
            var model = sample with { Mesh = sample.EffectiveMesh with { Mesher = MeshGenerator.Gmsh } };
            var seen = new List<ProcessRunRequest>();
            const string boundary =
                "3\n(\n    farfield\n    {\n        type            patch;\n        nFaces          1;\n        startFace       0;\n    }\n" +
                "    symmetry\n    {\n        type            patch;\n        nFaces          1;\n        startFace       1;\n    }\n" +
                "    wing\n    {\n        type            patch;\n        nFaces          1;\n        startFace       2;\n    }\n)\n";
            var runner = new ScriptedRunner(req =>
            {
                seen.Add(req);
                if (req.Arguments.Contains("gmshToFoam"))
                {
                    // The real gmshToFoam writes the polyMesh into the case it is given.
                    Directory.CreateDirectory(Path.Combine(req.WorkingDirectory, "constant", "polyMesh"));
                    File.WriteAllText(Path.Combine(req.WorkingDirectory, "constant", "polyMesh", "boundary"), boundary);
                }
                return new ProcessRunResult(0, "Disallowing\nEnd\n", "\tMaximum resident set size (kbytes): 1000\n", false, false, 5);
            });
            var substrate = new LocalCfdRunSubstrate(root, runner, SetupOs.Windows, Distro);
            var stage = substrate.StageCaseAsync(model, OpenFoamCaseEmitter.EmitCaseFiles(model), CancellationToken.None).GetAwaiter().GetResult();
            substrate.ExecuteStepAsync(new SubstrateStepRequest(model.ComputeCaseKey(), stage.CaseDirectory, stage.HomeDirectory,
                CfdBackendKind.OpenFoamEsi, SubstrateStepKind.Mesh), CancellationToken.None).GetAwaiter().GetResult();
            string[] names = ["gmshToFoam", "/usr/bin/gmsh", "checkMesh", "blockMesh", "snappyHexMesh", "cartesianMesh"];
            string[] apps = [.. seen.Select(r => names.FirstOrDefault(a => r.Arguments.Contains(a)) ?? "?")];
            Equal("/usr/bin/gmsh,gmshToFoam,checkMesh", string.Join(",", apps), "Gmsh step apps in order");
            string[] g = [.. seen[0].Arguments];
            Equal(false, g.Contains("-case") || g.Contains("/usr/bin/openfoam2512"), "gmsh: no -case and no OpenFOAM wrapper");
            Equal(true, g.Any(a => a.EndsWith("/constant/triSurface/wing.geo", StringComparison.Ordinal)) &&
                g.Any(a => a.EndsWith("/constant/wing.msh", StringComparison.Ordinal)) && g.Contains("msh22"), "gmsh meshes the staged .geo to MSH 2.2");
            string written = File.ReadAllText(Path.Combine(stage.CaseDirectory, "constant", "polyMesh", "boundary"));
            Equal(true, written.Contains("type            wall;", StringComparison.Ordinal) && written.Contains("type            symmetry;", StringComparison.Ordinal),
                "the patch types are set before checkMesh");
        }
        finally { DeleteRoot(root); }
    }

    private static TypedCaseModel StructuredModel(AuthoringSession session) =>
        CfdRunPipelineTests.BuildSampleModel(session) with { Mesh = CfdCaseModels.StructuredMesh };

    private static void MeshStepStructuredUnstaged()
    {
        // FR-057: the structured route runs no mesher app; without the staged .foil the step fails by name and never checks a mesh.
        string root = NewRoot("structm");
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = StructuredModel(session);
            var seen = new List<ProcessRunRequest>();
            var runner = new ScriptedRunner(req => { seen.Add(req); return new ProcessRunResult(0, "End\n", "", false, false, 5); });
            var substrate = new LocalCfdRunSubstrate(root, runner, SetupOs.Windows, Distro);
            var stage = substrate.StageCaseAsync(model, OpenFoamCaseEmitter.EmitCaseFiles(model), CancellationToken.None).GetAwaiter().GetResult();
            var r = substrate.ExecuteStepAsync(new SubstrateStepRequest(model.ComputeCaseKey(), stage.CaseDirectory, stage.HomeDirectory,
                CfdBackendKind.OpenFoamEsi, SubstrateStepKind.Mesh), CancellationToken.None).GetAwaiter().GetResult();
            Equal(true, r.ExitCode != 0 && r.FailureReason?.Contains(StructuredCase.FoilPath, StringComparison.Ordinal) == true,
                $"an unstaged .foil fails the step by name: {r.FailureReason}");
            Equal(0, seen.Count, "no app ran (no mesher app, no checkMesh)");
        }
        finally { DeleteRoot(root); }
    }

    /// <summary>The mesh is built in this process, so a cancel ends it by exception; the step reports it as a killed app's is reported,
    /// or the pipeline would end the run with no record.</summary>
    private static void MeshStepStructuredCancelled()
    {
        string root = NewRoot("structc");
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = StructuredModel(session);
            int ran = 0;
            var substrate = new LocalCfdRunSubstrate(root, new ScriptedRunner(_ => { ran++; return new ProcessRunResult(0, "End\n", "", false, false, 5); }), SetupOs.Windows, Distro);
            var stage = substrate.StageCaseAsync(model, OpenFoamCaseEmitter.EmitCaseFiles(model),
                new Dictionary<string, byte[]>(StringComparer.Ordinal) { [StructuredCase.FoilPath] = session.Snapshot().Source }, CancellationToken.None).GetAwaiter().GetResult();
            using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
            var r = substrate.ExecuteStepAsync(new SubstrateStepRequest(model.ComputeCaseKey(), stage.CaseDirectory, stage.HomeDirectory,
                CfdBackendKind.OpenFoamEsi, SubstrateStepKind.Mesh), cancel.Token).GetAwaiter().GetResult();
            Equal(true, r.Cancelled && r.ExitCode != 0, $"cancelled {r.Cancelled}, exit {r.ExitCode}");
            Equal(0, ran, "checkMesh did not run on a half-built mesh");
            Equal(true, r.DurationMs < 5000, $"the build stops inside the Cancel limit ({r.DurationMs} ms)");
        }
        finally { DeleteRoot(root); }
    }

    private static void SolveStructuredParallel()
    {
        string root = NewRoot("structs");
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = StructuredModel(session);
            var seen = new List<ProcessRunRequest>();
            var runner = new ScriptedRunner(req =>
            {
                seen.Add(req);
                return new ProcessRunResult(0, "Disallowing\nEnd\n", "\tMaximum resident set size (kbytes): 1000\n", false, false, 5);
            });
            var substrate = new LocalCfdRunSubstrate(root, runner, SetupOs.Windows, Distro);
            var stage = substrate.StageCaseAsync(model, OpenFoamCaseEmitter.EmitCaseFiles(model), CancellationToken.None).GetAwaiter().GetResult();
            var r = substrate.ExecuteStepAsync(new SubstrateStepRequest(model.ComputeCaseKey(), stage.CaseDirectory, stage.HomeDirectory,
                CfdBackendKind.OpenFoamEsi, SubstrateStepKind.Solve), CancellationToken.None).GetAwaiter().GetResult();
            string[] names = ["decomposePar", "mpirun", "reconstructPar", "simpleFoam"];
            string[] apps = [.. seen.Select(q => names.FirstOrDefault(a => q.Arguments.Contains(a)) ?? "?")];
            Equal("decomposePar,mpirun,reconstructPar", string.Join(",", apps), "parallel solve apps in order");
            var mpi = seen[1].Arguments.ToList();
            int at = mpi.IndexOf("mpirun");
            Equal("--allow-run-as-root,-np,16,simpleFoam,-parallel,-case", string.Join(",", mpi.Skip(at + 1).Take(6)), "mpirun argv");
            Equal(true, seen[0].Arguments.Contains("-force") && seen[2].Arguments.Contains("-latestTime"), "decompose -force, reconstruct -latestTime");
            Equal(16, r.Ranks, "ranks recorded");
            Equal(StructuredCase.SolveTimeout, seen[1].Timeout, "the parallel solve's cap");
        }
        finally { DeleteRoot(root); }
    }

    /// <summary>The 2D-section model of the open design's root station (Ruling 317), built the way the CLI builds it.</summary>
    internal static TypedCaseModel SectionModel(AuthoringSession session)
    {
        var (section, _) = CfdCasePipelineService.BuildSection(session, 0);
        var sample = CfdRunPipelineTests.BuildSampleModel(session);
        return sample with
        {
            Section = section,
            Reference = new RunReference(section.ChordMeters * section.DepthMeters, section.DepthMeters, section.ChordMeters, "frame origin", "body"),
            Bounds = new WingBounds(0.0, section.ChordMeters, 0.0, section.DepthMeters, -0.02, 0.02),
            Mesh = sample.EffectiveMesh with { Mesher = MeshGenerator.SectionCGrid, FirstLayerHeightMeters = 2.5e-6 }
        };
    }

    private static void StagesSection()
    {
        string root = NewRoot("section");
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = SectionModel(session);
            var substrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true);
            new CfdCasePipelineService(session, substrate).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();

            // The independent oracle: the product's own .dat of the accepted revision at the root, as Export writes it.
            var snapshot = session.Snapshot();
            var inspection = session.InspectAccepted();
            double eta = inspection.Authored.Assignments[0].Eta;
            byte[] expected = DatExport.Build(snapshot.Source, inspection.Authored.Name ?? "foil", 0, StationNames.Of(0, eta),
                DatShape.AtStation, DatOrder.Selig, 201, session.RevisionOf(snapshot.AcceptedId).Ordinal).Bytes;
            string dat = Path.Combine(substrate.LastCaseDirectory!, "constant", "section.dat");
            Equal(true, File.Exists(dat), "constant/section.dat staged by the pipeline");
            Equal(Identity.Blake3(expected), Identity.Blake3(File.ReadAllBytes(dat)), "section.dat BLAKE3 = the Export .dat");
            Equal(Identity.Blake3(expected), model.Section!.DatBlake3, "the model names the same .dat");

            // The R5 reference is the section's ribbon, not the 3D half wing.
            byte[] wing = File.ReadAllBytes(Path.Combine(substrate.LastCaseDirectory!, "constant", "triSurface", "wing.stl"));
            Equal(Identity.Blake3(SectionCase.BuildRibbonStl(model.Section)), Identity.Blake3(wing), "wing.stl is the section ribbon");

            // A section from another revision is refused before staging.
            var stale = model with { Section = model.Section with { DatBlake3 = new string('0', 64) } };
            var outcome = new CfdCasePipelineService(session, substrate).ExecuteAsync(stale, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
            Equal("CFD-SECTION-MISMATCH", outcome.Run.Events[^1].Code, "a stale section is refused, typed");
        }
        finally { DeleteRoot(root); }
    }

    /// <summary>Ruling 317: the run record says it is a 2D section case (station, chord, depth, .dat); a 3D record is unchanged.</summary>
    private static void RecordNamesSection()
    {
        string root = NewRoot("section-record");
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = SectionModel(session);
            var substrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true);
            var run = new CfdCasePipelineService(session, substrate).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            Equal(model.Section!.Summary, run.Section, "the record names the 2D section");
            Equal(true, CfdRunRecords.VerifyRun(run), "the sealed record verifies with the section");
            Equal(true, session.ReadCfdLedger().Runs.Any(r => r.Run.Section == model.Section.Summary), "the persisted record keeps the section");

            var wing = CfdRunPipelineTests.BuildSampleModel(session);
            var wingRun = new CfdCasePipelineService(session, substrate).ExecuteAsync(wing, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            Equal<CfdSectionSummary?>(null, wingRun.Section, "a 3D record has no section");
            string json = System.Text.Json.JsonSerializer.Serialize(wingRun, new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase });
            Equal(false, json.Contains("\"section\"", StringComparison.Ordinal), "a 3D record writes no section key (older content hashes hold)");
        }
        finally { DeleteRoot(root); }
    }

    private static void MeshStepSection()
    {
        string root = NewRoot("section-mesh");
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = SectionModel(session);
            var seen = new List<ProcessRunRequest>();
            var runner = new ScriptedRunner(req =>
            {
                seen.Add(req);
                return new ProcessRunResult(0, "End\n", "\tMaximum resident set size (kbytes): 1000\n", false, false, 5);
            });
            var substrate = new LocalCfdRunSubstrate(root, runner, SetupOs.Windows, Distro);
            var stage = substrate.StageCaseAsync(model, OpenFoamCaseEmitter.EmitCaseFiles(model), CancellationToken.None).GetAwaiter().GetResult();
            substrate.ExecuteStepAsync(new SubstrateStepRequest(model.ComputeCaseKey(), stage.CaseDirectory, stage.HomeDirectory,
                CfdBackendKind.OpenFoamEsi, SubstrateStepKind.Mesh), CancellationToken.None).GetAwaiter().GetResult();
            string[] names = ["gmshToFoam", "/usr/bin/gmsh", "checkMesh", "blockMesh", "snappyHexMesh", "cartesianMesh"];
            string[] apps = [.. seen.Select(r => names.FirstOrDefault(a => r.Arguments.Contains(a)) ?? "?")];
            Equal("blockMesh,checkMesh", string.Join(",", apps), "2D section mesh step apps in order");
        }
        finally { DeleteRoot(root); }
    }

    private static void MeshStepCfMesh()
    {
        string root = NewRoot("cfmesh");
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var sample = CfdRunPipelineTests.BuildSampleModel(session);
            var model = sample with { Mesh = sample.EffectiveMesh with { Mesher = MeshGenerator.CfMesh } };
            var seen = new List<ProcessRunRequest>();
            var runner = new ScriptedRunner(req =>
            {
                seen.Add(req);
                return new ProcessRunResult(0, "Disallowing\nEnd\n", "\tMaximum resident set size (kbytes): 1000\n", false, false, 5);
            });
            var substrate = new LocalCfdRunSubstrate(root, runner, SetupOs.Windows, Distro);
            var stage = substrate.StageCaseAsync(model, OpenFoamCaseEmitter.EmitCaseFiles(model), CancellationToken.None).GetAwaiter().GetResult();
            substrate.ExecuteStepAsync(new SubstrateStepRequest(model.ComputeCaseKey(), stage.CaseDirectory, stage.HomeDirectory,
                CfdBackendKind.OpenFoamEsi, SubstrateStepKind.Mesh), CancellationToken.None).GetAwaiter().GetResult();
            string[] names = ["surfaceFeatureEdges", "cartesianMesh", "checkMesh", "blockMesh", "snappyHexMesh"];
            string[] apps = [.. seen.Select(r => names.FirstOrDefault(a => r.Arguments.Contains(a)) ?? "?")];
            Equal("surfaceFeatureEdges,cartesianMesh,checkMesh", string.Join(",", apps), "cfMesh step apps in order");
            string[] fe = [.. seen[0].Arguments];
            int at = Array.IndexOf(fe, "surfaceFeatureEdges");
            Equal("-angle,30,constant/triSurface/domain.stl,constant/triSurface/domain.fms", string.Join(",", fe.Skip(at + 1).Take(4)),
                "feature edges kept from the domain surface");
        }
        finally { DeleteRoot(root); }
    }

    private static string NewRoot(string tag) =>
        Path.Combine(StripFixtureTests.RepoRoot(), ".tmp-cfd", "tests", tag + "-" + Guid.NewGuid().ToString("N")[..8]);

    private static void DeleteRoot(string root)
    {
        try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private sealed class ScriptedRunner(Func<ProcessRunRequest, ProcessRunResult> handler) : IProcessRunner
    {
        public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken) => Task.FromResult(handler(request));
    }
}

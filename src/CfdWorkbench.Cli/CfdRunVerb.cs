using System.Globalization;
using System.Text;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Cli;

/// <summary>
/// <c>cfd-workbench cfd-run emit|status|harvest --json</c> (docs/design/cfd-run-pipeline.md §7.3, CLI-01).
/// Zero-PII JSON output with exact Core runKey/caseModelHash/meshHash/Converged-label parity.
/// </summary>
internal static class CfdRunVerb
{
    internal const string Usage =
        "Usage: cfd-workbench cfd-run emit <example|path.foil|path.cfdw.json> --backend openfoam|su2 --out <dir> [--section root|tip|N] [--alpha <deg>] [--speed <m/s>] [--json]\n" +
        "       cfd-workbench cfd-run status <path.cfdw.json> [--json]\n" +
        "       cfd-workbench cfd-run harvest <path.cfdw.json> --case <dir> --run-id <uuid> [--backend openfoam|su2] [--alpha <deg>] [--speed <m/s>] [--json]\n" +
        "       cfd-workbench cfd-run run <example|path.foil|path.cfdw.json> --out <path.cfdw.json> --runs <dir> [--distro <name>] [--mesher gmsh|cfmesh|snappy] [--section root|tip|N] [--alpha <deg>] [--speed <m/s>] [--json]\n" +
        "         --section: the 2D-section case (Ruling 317) of that station: the product .dat extruded one cell deep, a C-grid; labelled a 2D section case, never the wing\n" +
        "         run: the product pipeline (CfdCasePipelineService + LocalCfdRunSubstrate) in the WSL2 distro (default " + LocalCfdRunSubstrate.DefaultDistro + "); the run record is saved in --out";

    public static async Task<int> RunAsync(string[] args, TextWriter output, CancellationToken cancellation)
    {
        if (args.Length < 3)
        {
            await output.WriteLineAsync(Usage);
            return 2;
        }

        string sub = args[1];
        string input = args[2];
        if (sub is not ("emit" or "status" or "harvest" or "run"))
        {
            await output.WriteLineAsync(Usage);
            return 2;
        }

        string backendName = "openfoam";
        string? outDir = null;
        string? caseDir = null;
        string? runId = null;
        string? runsRoot = null;
        string? distro = null;
        string mesherName = "gmsh";
        string? sectionName = null;
        double alphaDeg = 3.0;
        double speedMs = 7.0;

        for (int i = 3; i < args.Length; i++)
        {
            if (args[i] == "--json") continue;
            if (i + 1 >= args.Length) { await output.WriteLineAsync(Usage); return 2; }
            switch (args[i])
            {
                case "--backend": backendName = args[++i].ToLowerInvariant(); break;
                case "--out": outDir = args[++i]; break;
                case "--case": caseDir = args[++i]; break;
                case "--run-id": runId = args[++i]; break;
                case "--runs": runsRoot = args[++i]; break;
                case "--distro": distro = args[++i]; break;
                case "--mesher": mesherName = args[++i].ToLowerInvariant(); break;
                case "--section": sectionName = args[++i]; break;
                case "--alpha":
                    if (!double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out alphaDeg))
                    { await output.WriteLineAsync("{\"code\":\"CFD-CASE-NONFINITE\"}"); return 2; }
                    break;
                case "--speed":
                    if (!double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out speedMs))
                    { await output.WriteLineAsync("{\"code\":\"CFD-CASE-NONFINITE\"}"); return 2; }
                    break;
                default:
                    await output.WriteLineAsync(Usage);
                    return 2;
            }
        }

        MeshGenerator? mesher = mesherName switch { "gmsh" => MeshGenerator.Gmsh, "cfmesh" => MeshGenerator.CfMesh, "snappy" => MeshGenerator.SnappyHexMesh, _ => null };
        if (mesher is null)
        {
            await output.WriteLineAsync("{\"code\":\"CFD-MESHER-UNKNOWN\"}");
            return 2;
        }

        if (backendName is not ("openfoam" or "su2"))
        {
            await output.WriteLineAsync("{\"code\":\"CFD-BACKEND-UNKNOWN\"}");
            return 2;
        }

        try
        {
            cancellation.ThrowIfCancellationRequested();
            if (sub == "status")
                return await StatusAsync(input, output, cancellation);

            var backend = backendName == "su2" ? CfdBackendKind.Su2 : CfdBackendKind.OpenFoamEsi;
            if (sub == "run")
            {
                if (string.IsNullOrWhiteSpace(outDir) || string.IsNullOrWhiteSpace(runsRoot)) { await output.WriteLineAsync(Usage); return 2; }
                return await RunPipelineAsync(input, backend, outDir, runsRoot, distro, mesher.Value, sectionName, alphaDeg, speedMs, output, cancellation);
            }
            if (sub == "emit")
            {
                if (string.IsNullOrWhiteSpace(outDir)) { await output.WriteLineAsync(Usage); return 2; }
                return await EmitAsync(input, backend, outDir, sectionName, alphaDeg, speedMs, output, cancellation);
            }

            if (string.IsNullOrWhiteSpace(caseDir) || string.IsNullOrWhiteSpace(runId))
            {
                await output.WriteLineAsync(Usage);
                return 2;
            }
            return await HarvestAsync(input, backend, caseDir, runId, alphaDeg, speedMs, output, cancellation);
        }
        catch (OperationCanceledException) { await output.WriteLineAsync("{\"code\":\"DOC-CANCELLED\"}"); return 130; }
        catch (ContractError error)
        {
            await Cli.WriteAsync(output, new { code = error.Code, reason = error.Reason });
            return Cli.ExitForCode(error.Code);
        }
        catch (IOException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}"); return 5; }
        catch (UnauthorizedAccessException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}"); return 5; }
    }

    private static async Task<int> EmitAsync(
        string input,
        CfdBackendKind backend,
        string outDir,
        string? sectionName,
        double alphaDeg,
        double speedMs,
        TextWriter output,
        CancellationToken cancellation)
    {
        using var session = await Cli.OpenAsync(input, cancellation);
        var model = sectionName is null ? BuildModelFromSession(session, backend, alphaDeg, speedMs) : BuildSectionModel(session, sectionName, alphaDeg, speedMs);
        var files = backend == CfdBackendKind.OpenFoamEsi
            ? OpenFoamCaseEmitter.EmitCaseFiles(model)
            : Su2CaseEmitter.EmitConfigFiles(model);

        Directory.CreateDirectory(outDir);
        foreach (var (rel, content) in files)
        {
            string full = Path.Combine(outDir, rel.Replace('/', Path.DirectorySeparatorChar));
            string? parent = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            await File.WriteAllTextAsync(full, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellation);
        }

        await Cli.WriteAsync(output, new
        {
            schemaVersion = 1,
            backend = model.BackendPin.Backend,
            version = model.BackendPin.Version,
            runKey = model.ComputeCaseKey(),
            caseModelHash = model.ComputeCaseModelHash(),
            meshHash = model.ComputeMeshHash(),
            filesEmitted = files.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray()
        });
        return 0;
    }

    private static async Task<int> StatusAsync(string input, TextWriter output, CancellationToken cancellation)
    {
        if (!input.EndsWith(".cfdw.json", StringComparison.OrdinalIgnoreCase))
        {
            await output.WriteLineAsync("{\"code\":\"DOC-TYPE\"}");
            return 2;
        }
        using var session = await Cli.OpenAsync(input, cancellation);
        var ledger = session.ReadCfdLedger();
        var views = CfdRunProjection.ProjectLedger(ledger);
        await Cli.WriteAsync(output, new
        {
            schemaVersion = 1,
            runs = views.Select(v => new
            {
                runId = v.RunId,
                runKey = v.RunKey,
                meshHash = v.MeshHash,
                state = v.State.ToString(),
                stateDisplay = v.StateDisplay,
                integrity = v.Integrity.ToString(),
                convergedLabel = v.ConvergedLabel,
                meshGatePassed = v.MeshGatePassed,
                meshGateIsScreenOnly = v.MeshGateIsScreenOnly,
                residualSummary = v.ResidualSummary,
                backend = v.BackendLabel,
                canResume = v.CanResume
            }).ToArray(),
            fieldEvidenceCount = ledger.FieldEvidence.Count,
            candidateCount = ledger.Candidates.Count
        });
        return 0;
    }

    private static async Task<int> HarvestAsync(
        string input,
        CfdBackendKind backend,
        string caseDir,
        string runId,
        double alphaDeg,
        double speedMs,
        TextWriter output,
        CancellationToken cancellation)
    {
        using var session = await Cli.OpenAsync(input, cancellation);
        var model = BuildModelFromSession(session, backend, alphaDeg, speedMs);
        string meshHash = model.ComputeMeshHash();
        string runKey = model.ComputeCaseKey();
        string caseModelHash = model.ComputeCaseModelHash();

        var harvested = backend == CfdBackendKind.OpenFoamEsi
            ? CfdOutputHarvester.HarvestOpenFoam(caseDir, runId, meshHash, model)
            : CfdOutputHarvester.HarvestSu2(caseDir, runId, meshHash, model);

        var terminalState = harvested.ResidualSummary.CriterionMet
            ? CfdRunState.Completed
            : CfdRunState.CompletedResidualNotMet;
        string? convergedLabel = CfdRunStateMachine.FormatConvergedLabel(harvested.ResidualSummary, outputsComplete: true);

        await Cli.WriteAsync(output, new
        {
            schemaVersion = 1,
            runId,
            runKey,
            caseModelHash,
            meshHash,
            state = terminalState.ToString(),
            finalTimeDirectory = harvested.FinalTimeDirectory,
            filesParsed = harvested.FilesParsed,
            hasWallShearStress = harvested.HasWallShearStress,
            yPlusP95 = harvested.YPlusP95,
            yPlusMax = harvested.YPlusMax,
            residualSummary = harvested.ResidualSummary,
            convergedLabel,
            evidenceCount = harvested.FieldEvidence.Count
        });
        return 0;
    }

    private static TypedCaseModel BuildModelFromSession(
        AuthoringSession session,
        CfdBackendKind backend,
        double alphaDeg,
        double speedMs)
    {
        var snapshot = session.Snapshot();
        var parsed = FoilSource.Parse(snapshot.Source);
        var profiles = parsed.Authored().Assignments.Select(a => a.ProfileIdentity).ToArray();
        string evaluator = Evaluator.IdFor(snapshot.Source);
        var inputs = new RunInputs(snapshot.AcceptedId, snapshot.SurfaceHash, profiles, evaluator, "rule-a/1");
        var reference = new ProductWingMethod().Reference(snapshot.Source);
        double halfSpan = reference.BRef * 0.5;
        double rootChord = reference.CRef;
        var bounds = new WingBounds(0.0, rootChord, 0.0, halfSpan, -0.05 * rootChord, 0.05 * rootChord);
        var water = WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg);
        var op = OperatingPoints.Custom(speedMs, alphaDeg, hRef: 0.5);
        var pin = backend == CfdBackendKind.OpenFoamEsi
            ? new CfdBackendPin("openfoam-esi", "v2512", "wsl2", "_bd2b6720-20260127", new string('0', 64), true)
            : new CfdBackendPin("su2", "v8.5.0", "win-native", "su2-8.5.0", new string('0', 64), true);

        return new TypedCaseModel(inputs, reference, bounds, water, op, pin);
    }

    /// <summary>
    /// The valid-case mesh (Ruling 315 route e): cfMesh cartesianMesh, far-field cells 0.05 m halved 5 times on the wing
    /// (1.56 mm, about 77 cells per chord at c = 0.12 m), 20 boundary layers at 1.18 with a first-cell centre of 2.5 um
    /// (the first layer is capped at twice that) for wall-resolved y+ below 1.
    /// </summary>
    internal static readonly MeshSettings ValidCaseMesh = new(SurfaceLayers: 20, ExpansionRatio: 1.18,
        FirstLayerHeightMeters: 2.5e-6, BaseCellSizeMeters: 0.05, RefinementLevel: 5, Mesher: MeshGenerator.Gmsh);

    /// <summary>The run's case: the emit model with the wing bounds read from the STL the pipeline stages, and the valid-case mesh.</summary>
    private static (TypedCaseModel Model, StlExportResult Stl) BuildRunModel(AuthoringSession session, double alphaDeg, double speedMs, MeshGenerator mesher)
    {
        var stl = CfdCasePipelineService.BuildWingStl(session);
        var c = StlExport.Check(stl.Bytes);
        var bounds = new WingBounds(c.MinXMm / 1000.0, c.MaxXMm / 1000.0, c.MinYMm / 1000.0, c.MaxYMm / 1000.0, c.MinZMm / 1000.0, c.MaxZMm / 1000.0);
        var model = BuildModelFromSession(session, CfdBackendKind.OpenFoamEsi, alphaDeg, speedMs) with { Bounds = bounds, Mesh = ValidCaseMesh with { Mesher = mesher } };
        return (model, stl);
    }

    /// <summary>
    /// The 2D-section case (Ruling 317): the station's .dat section (CfdCasePipelineService.BuildSection), its own reference
    /// (Aref = chord x depth, lRef = chord), bounds from the section, the valid-case layers (first cell centre 2.5 um) on the
    /// C-grid, and up to <see cref="SectionMaxIterations"/> SIMPLE iterations (residualControl 1e-5 stops it earlier).
    /// </summary>
    private static TypedCaseModel BuildSectionModel(AuthoringSession session, string stationName, double alphaDeg, double speedMs)
    {
        var etas = session.InspectAccepted().Authored.Assignments.Select(a => a.Eta).ToArray();
        int station = StationNames.Resolve(stationName, etas)
            ?? throw new ContractError("CFD-CASE-SECTION", $"--section {stationName} is not a station of this foil; the stations are {string.Join(", ", StationNames.Choices(etas))}.");
        var (section, _) = CfdCasePipelineService.BuildSection(session, station);
        var wing = BuildModelFromSession(session, CfdBackendKind.OpenFoamEsi, alphaDeg, speedMs);
        double c = section.ChordMeters, d = section.DepthMeters;
        return wing with
        {
            Section = section,
            Reference = new RunReference(c * d, d, c, wing.Reference.MomentDatum, wing.Reference.Axes),
            Bounds = new WingBounds(0.0, c, 0.0, d, section.Lower.Min(p => p.Y) * c, section.Upper.Max(p => p.Y) * c),
            Mesh = SectionMesh,
            Domain = SectionDomain,
            MaxIterations = SectionMaxIterations
        };
    }

    /// <summary>The 2D case's iteration cap: endTime. 'Converged' needs SIMPLE's residualControl to stop it before this.</summary>
    internal const int SectionMaxIterations = 6000;

    /// <summary>
    /// The 2D case's mesh as built (CFD lens, pre-run review): the C-grid's wall-normal growth (SectionCase.NormalGrowth), and a
    /// first-cell centre of 1.4 um (first layer 2.8 um) so y+ max stays below 1 (run ee51b577 at 1.75 um measured 1.155; the harvester
    /// takes p95 from the max when yPlus.dat has no p95 column). 20 layers is the R3 count the gate measures.
    /// </summary>
    internal static readonly MeshSettings SectionMesh = new(SurfaceLayers: 20, ExpansionRatio: SectionCase.NormalGrowth,
        FirstLayerHeightMeters: 1.4e-6, BaseCellSizeMeters: 0.05, RefinementLevel: 0, Mesher: MeshGenerator.SectionCGrid);

    /// <summary>The 2D far field (CFD lens M1): a C of 50 chords, so the freestream far-field lift bias (about c / 2R) is near 1 %, not 4 % at 12 c.</summary>
    internal static readonly DomainExtents SectionDomain = new(UpstreamChords: 50.0, DownstreamChords: 24.0, VerticalChords: 50.0);

    private static async Task<int> RunPipelineAsync(
        string input,
        CfdBackendKind backend,
        string outPath,
        string runsRoot,
        string? distro,
        MeshGenerator mesher,
        string? sectionName,
        double alphaDeg,
        double speedMs,
        TextWriter output,
        CancellationToken cancellation)
    {
        using var session = await Cli.OpenAsync(input, cancellation);
        var (model, stl) = sectionName is null ? BuildRunModel(session, alphaDeg, speedMs, mesher) : (BuildSectionModel(session, sectionName, alphaDeg, speedMs), (StlExportResult?)null);
        var capability = backend == CfdBackendKind.OpenFoamEsi ? BackendCapability.OpenFoamEsiV2512 : BackendCapability.Su2V850;
        var substrate = new LocalCfdRunSubstrate(Path.GetFullPath(runsRoot), activationPathOrDistro: distro ?? LocalCfdRunSubstrate.DefaultDistro);
        var outcome = await new CfdCasePipelineService(session, substrate).ExecuteAsync(model, capability, ct: cancellation);

        string fullOut = Path.GetFullPath(outPath);
        byte[] image = session.SaveImage();
        using (var store = new ProjectStore(session))
        {
            string? expectedSha = File.Exists(fullOut) ? (await store.ReadAsync(fullOut, cancellation)).DiskSha256 : null;
            var save = await store.SaveAsync(fullOut, new SaveRequest(image, expectedSha, Guid.NewGuid().ToString("D")), cancellation);
            if (save.Code != "OK") throw new ContractError(save.Code, "could not write output project");
            session.AcknowledgeSaved(image);
        }

        var run = outcome.Run;
        var last = run.Events[^1];
        string caseDir = Path.Combine(Path.GetFullPath(runsRoot), "runs", run.RunKey);
        string stagedStl = Path.Combine(caseDir, "constant", "triSurface", "wing.stl");
        await Cli.WriteAsync(output, new
        {
            schemaVersion = 1,
            runId = run.RunId,
            runKey = run.RunKey,
            distro = distro ?? LocalCfdRunSubstrate.DefaultDistro,
            state = run.CurrentState.ToString(),
            lastEvent = new { state = last.State.ToString(), code = last.Code, reason = last.Reason },
            caseKind = model.Section is null ? "3D wing (half model)" : SectionCase.Label,
            section = model.Section is { } sc ? new
            {
                sc.Station, sc.Eta, sc.ChordMeters, sc.DepthMeters, sc.TwistDegrees, sc.DatBlake3,
                stagedDatBlake3 = File.Exists(Path.Combine(caseDir, "constant", "section.dat")) ? Identity.Blake3(await UserFile.ReadAllBytesAsync(Path.Combine(caseDir, "constant", "section.dat"), cancellation)) : null,
                perimeterM = sc.PerimeterMeters,
                ribbonBlake3 = Identity.Blake3(SectionCase.BuildRibbonStl(sc)),
                stagedRibbonBlake3 = File.Exists(stagedStl) ? Identity.Blake3(await UserFile.ReadAllBytesAsync(stagedStl, cancellation)) : null
            } : null,
            stl = stl is null ? null : new
            {
                pipelineBlake3 = Identity.Blake3(stl.Bytes),
                stagedBlake3 = File.Exists(stagedStl) ? Identity.Blake3(await UserFile.ReadAllBytesAsync(stagedStl, cancellation)) : null,
                stl.Triangles,
                halfWettedAreaM2 = CfMeshSurface.Geometry(stl.Bytes).HalfWettedAreaSquareMeters
            },
            reference = new { aref = model.ForceReferenceArea, lref = model.Reference.CRef, sref = model.Reference.SRef },
            meshGate = run.MeshGate is { } g ? new
            {
                passed = g.Passed,
                branch = g.Branch,
                isScreenOnly = g.IsScreenOnly,
                maxNonOrthogonalityDeg = g.MaxNonOrthogonalityDeg,
                maxSkewness = g.MaxInternalSkewness,
                minCellVolume = g.MinCellVolume,
                minFaceWeight = g.MinFaceWeight,
                failedCheckNames = g.FailedCheckNames,
                determinantSplit = g.DeterminantSplitComputed ? "computed" : "not computed",
                minCellDeterminantLayer = g.MinCellDeterminantLayer,
                minCellDeterminantCore = g.MinCellDeterminantCore,
                regions = g.RegionCoverage,
                geometry = g.Geometry,
                layerCoverage20Plus = g.LayerCoverage20PlusFraction,
                layerCoverage10Plus = g.LayerCoverage10PlusFraction,
                failures = g.Failures.Select(f => new { f.Measure, f.Observed, f.Threshold, f.Message }).ToArray()
            } : null,
            meshObserved = outcome.MeshStep is { } ms ? new
            {
                cells = ms.CheckMesh?.Cells,
                failedChecks = ms.CheckMesh?.FailedChecks,
                wingPatchAreaM2 = ms.WingPatchAreaSquareMeters,
                wingLayerFaces = ms.WingLayers?.Faces,
                wingMeanLayers = ms.WingLayers?.MeanLayers,
                wingMinLayers = ms.WingLayers?.MinLayers,
                expansionRatioP95 = ms.WingLayers?.ExpansionRatioP95,
                expansionRatioMax = ms.WingLayers?.ExpansionRatioMax,
                firstLayerHeightMedianM = ms.WingLayers?.FirstLayerHeightMedian,
                firstLayerHeightMaxM = ms.WingLayers?.FirstLayerHeightMax,
                layerFractionBelowDet = ms.WingLayers?.LayerFractionBelowDeterminantLimit,
                coreFractionBelowDet = ms.WingLayers?.CoreFractionBelowDeterminantLimit,
                meshPeakRssBytes = ms.PeakRssBytes,
                meshWallMs = ms.DurationMs
            } : null,
            resources = run.Resources,
            residualSummary = run.ResidualSummary,
            convergedLabel = outcome.ConvergedLabel,
            savedTo = fullOut
        });
        return run.CurrentState == CfdRunState.Completed ? 0 : 6;
    }
}

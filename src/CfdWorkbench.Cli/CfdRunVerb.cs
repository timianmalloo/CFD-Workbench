using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Cli;

/// <summary>
/// <c>cfd-workbench cfd-run emit|status|harvest|run|interrupted --json</c> (docs/design/cfd-run-pipeline.md §7.3, CLI-01).
/// Zero-PII JSON output with exact Core runKey/caseModelHash/meshHash/Converged-label parity.
/// </summary>
internal static class CfdRunVerb
{
    internal const string Usage =
        "Usage: cfd-workbench cfd-run emit <example|path.foil|path.cfdw> --backend openfoam|su2 --out <dir> [--mesher structured|gmsh|cfmesh|snappy] [--section root|tip|N] [--alpha <deg>] [--speed <m/s>] [--water salt|fresh] [--water-temp <C>] [--beyond-checked-limit] [--wall-treatment wall-resolved|spalding] [--json]\n" +
        "       cfd-workbench cfd-run status <path.cfdw> [--json]\n" +
        "       cfd-workbench cfd-run harvest <path.cfdw> --case <dir> --run-id <uuid> [--backend openfoam|su2] [--mesher structured|gmsh|cfmesh|snappy] [--alpha <deg>] [--speed <m/s>] [--water salt|fresh] [--water-temp <C>] [--json]\n" +
        "       cfd-workbench cfd-run run <example|path.foil|path.cfdw> --out <path.cfdw> --runs <dir> [--distro <name>] [--mesher structured|gmsh|cfmesh|snappy] [--section root|tip|N] [--alpha <deg>] [--speed <m/s>] [--water salt|fresh] [--water-temp <C>] [--wall-treatment wall-resolved|spalding] [--json]\n" +
        "       cfd-workbench cfd-run interrupted --runs <dir> [--close <run-id> | --delete <run-id or folder name>] [--json]\n" +
        "         interrupted: lists every run under the folder whose end nothing confirms, and every run log that cannot be used. --close acknowledges one run; --delete removes its case folder with the results in it. Both look for a live process of the run first, and change nothing when there is one or when they cannot tell\n" +
        "         emit and run: [--first-cell <height>] sets the first cell centre distance from the wall (metres, or suffix m, um or µm, range 0.5 to 100 um). Requires --experiment [<label>] or --beyond-checked-limit. The optional label appears in the JSON receipt.\n" +
        "         --water, --water-temp override the project water. Missing values default to salt water at 15 C. Temperatures outside the ITTC table (0 to 50 C) are refused as ANA-INPUT-WATER.\n" +
        "         --mesher: the 3D wing's mesh, the product's own structured mesh unless stated; harvest takes the --mesher the case was emitted with, and refuses a folder that holds another case; a folder that emit did not write has no identity record, and harvest then prints no hashes\n" +
        "         --section: the 2D-section case (Ruling 317) of that station: the product .dat extruded one cell deep, a C-grid; labelled a 2D section case, never the wing\n" +
        "         run: [--squared-tip <mm>] solves a wing whose tip the mesh squares off by over 3 mm, by the distance that the refusal named; without it such a wing is refused as CFD-TIP-SQUARED. The result is for the squared shape and says so\n" +
        "         grid study (run, on the structured mesh only): [--vertical-chords <n>] [--far-cells <n>] [--core-cells <n>] [--tip-spacing <m>] [--beyond-tip-aspect <n>] [--beyond-tip-step <m>] | [--refine <r>]; each is part of the mesh hash\n" +
        "         [--cl-band <v>] [--cd-band <v>]: the Cl and Cd half-band caps the stop rule and the criterion use (defaults 1e-3, 2e-4)\n" +
        "         [--max-iterations <n>]: the SIMPLE iteration limit (default 2000); a run that reaches it is never labelled Converged\n" +
        "         run: the product pipeline (CfdCasePipelineService + LocalCfdRunSubstrate) in the WSL2 distro (default: the first of " + RouteCatalogue.WslDistroName + ", then " + RouteCatalogue.LegacyArm64WslDistroName + " that Solver setup's survey lists as WSL 2); the run record is saved in --out\n" +
        "         --runs <dir>: the folder you name keeps every run; no run is trimmed there (retention applies only under the product runs root, which `studio cmd \"/solve confirm\"` uses)\n" +
        "         refused before anything is staged: a 3D wing --speed too fast for the mesh in the stated water (CFD-SETUP-SPEED), and a --runs folder with a character OpenFOAM cannot read, such as a quote (CFD-SETUP-RUNS-FOLDER)\n" +
        "         [--beyond-checked-limit]: run a 3D wing past the speed limit, to re-measure it; the run record and the result say it ran beyond the checked limit";

    public static async Task<int> RunAsync(string[] args, TextWriter output, CancellationToken cancellation)
    {
        if (args.Length < 3)
        {
            await output.WriteLineAsync(Usage);
            return 2;
        }

        string sub = args[1];
        if (sub == "interrupted") return await InterruptedAsync(args[2..], output, cancellation);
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
        string? mesherName = null;
        string? sectionName = null;
        double alphaDeg = 3.0;
        double speedMs = 7.0;
        double? verticalChords = null;
        StructuredGridStudy? study = null;
        double? clBand = null, cdBand = null;
        int? maxIterations = null;
        double? waterTempC = null;
        bool? freshWater = null;
        bool beyondLimit = false;
        double? squaredTip = null;
        bool experiment = false;
        string? experimentLabel = null;
        double? firstCellMeters = null;
        string? wallTreatmentName = null;

        for (int i = 3; i < args.Length; i++)
        {
            if (args[i] == "--json") continue;
            if (args[i] == RunSetupRefusals.BeyondLimitFlag && sub is "run" or "emit") { beyondLimit = true; continue; }
            if (args[i] == "--experiment" && sub is "run" or "emit")
            {
                experiment = true;
                if (i + 1 < args.Length && !args[i + 1].StartsWith('-')) experimentLabel = args[++i];
                continue;
            }
            if (args[i] == "--first-cell" && sub is "run" or "emit")
            {
                if (i + 1 >= args.Length || FirstCellMeters(args[++i]) is not { } height)
                {
                    await Cli.WriteAsync(output, new { code = "CFD-FIRST-CELL-INVALID", reason = "Enter a first cell height from 0.5 to 100 um, in metres or with the um suffix." });
                    return 2;
                }
                firstCellMeters = height;
                continue;
            }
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
                case WingShapeRule.AcceptedFlag when sub == "run" && Positive(args[i + 1]) is { } mm: squaredTip = mm; i++; break;
                case "--wall-treatment": wallTreatmentName = args[++i].ToLowerInvariant(); break;
                case "--water" when args[i + 1] is "salt" or "fresh": freshWater = args[++i] == "fresh"; break;
                case "--water-temp" when double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double celsius): waterTempC = celsius; i++; break;
                case "--alpha":
                    if (!double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out alphaDeg))
                    { await output.WriteLineAsync("{\"code\":\"CFD-CASE-NONFINITE\"}"); return 2; }
                    break;
                case "--speed":
                    if (!double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out speedMs))
                    { await output.WriteLineAsync("{\"code\":\"CFD-CASE-NONFINITE\"}"); return 2; }
                    break;
                case "--vertical-chords" when Positive(args[i + 1]) is { } n: verticalChords = n; i++; break;
                case "--far-cells" when Count(args[i + 1]) is { } n: study = (study ?? new()) with { FarFieldCells = n }; i++; break;
                case "--core-cells" when Count(args[i + 1]) is { } n: study = (study ?? new()) with { CoreCells = n }; i++; break;
                case "--tip-spacing" when Positive(args[i + 1]) is { } n: study = (study ?? new()) with { TipStationSpacingMeters = n }; i++; break;
                case "--beyond-tip-aspect" when Positive(args[i + 1]) is { } n: study = (study ?? new()) with { BeyondTipLayerAspect = n }; i++; break;
                case "--refine" when Positive(args[i + 1]) is { } n: study = (study ?? new()) with { Refinement = n }; i++; break;
                case "--cl-band" when Positive(args[i + 1]) is { } n: clBand = n; i++; break;
                case "--cd-band" when Positive(args[i + 1]) is { } n: cdBand = n; i++; break;
                case "--max-iterations" when Count(args[i + 1]) is { } n: maxIterations = n; i++; break;
                case "--beyond-tip-step" when Positive(args[i + 1]) is { } n: study = (study ?? new()) with { BeyondTipMaxSpacingMeters = n }; i++; break;
                default:
                    await output.WriteLineAsync(Usage);
                    return 2;
            }
        }
        // M3 (FR-377): both solvers default to the product's structured wing mesh; SU2 does not start yet, so a grid study there stays refused.
        mesherName ??= "structured";
        if (firstCellMeters is not null && !experiment && !beyondLimit)
        {
            await Cli.WriteAsync(output, new { code = "CFD-FIRST-CELL-OVERRIDE", reason = "Use --experiment or --beyond-checked-limit with --first-cell." });
            return 2;
        }
        if ((clBand is not null || cdBand is not null || maxIterations is not null) && sub != "run")
        {
            await output.WriteLineAsync(Usage);
            return 2;
        }
        if (wallTreatmentName is not null && sub is not ("emit" or "run"))
        {
            await output.WriteLineAsync(Usage);
            return 2;
        }
        WallTreatmentKind? wallTreatmentOverride = null;
        if (wallTreatmentName is not null)
        {
            wallTreatmentOverride = wallTreatmentName switch
            {
                "wall-resolved" => WallTreatmentKind.WallResolved,
                "spalding" => WallTreatmentKind.SpaldingAllYPlus,
                _ => null
            };
            if (wallTreatmentOverride is null)
            {
                await output.WriteLineAsync("{\"code\":\"CFD-UNSUPPORTED-BC\"}");
                return 2;
            }
        }
        if ((verticalChords is not null || study is not null) && (sub != "run" || backendName != "openfoam" || mesherName != "structured" || sectionName is not null))
        {
            await output.WriteLineAsync("{\"code\":\"CFD-CASE-STUDY\"}");
            return 2;
        }

        MeshGenerator? mesher = mesherName switch { "gmsh" => MeshGenerator.Gmsh, "cfmesh" => MeshGenerator.CfMesh, "snappy" => MeshGenerator.SnappyHexMesh, "structured" => MeshGenerator.Structured, _ => null };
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
            var overrides = new CaseOverrides(beyondLimit || experiment, experimentLabel, wallTreatmentOverride, firstCellMeters);
            if (sub is "run" or "emit" && string.IsNullOrWhiteSpace(outDir) ||
                sub == "run" && string.IsNullOrWhiteSpace(runsRoot) ||
                sub == "harvest" && (string.IsNullOrWhiteSpace(caseDir) || string.IsNullOrWhiteSpace(runId)))
            {
                await output.WriteLineAsync(Usage);
                return 2;
            }
            if (backend == CfdBackendKind.Su2 && sectionName is not null)
                throw new ContractError("CFD-BACKEND-UNSUPPORTED", Su2SectionRefused);
            if (backend == CfdBackendKind.Su2 && mesher.Value != MeshGenerator.Structured)
                throw new ContractError("CFD-MESHER-UNSUPPORTED", string.Format(CultureInfo.InvariantCulture, Su2MesherRefused, mesherName));
            if (sub is ("emit" or "run") && backend == CfdBackendKind.OpenFoamEsi && sectionName is null && mesher.Value != MeshGenerator.Structured && !experiment)
                throw new ContractError("CFD-MESHER-EXPERIMENT",
                    string.Format(CultureInfo.InvariantCulture, WingMesherRequiresExperiment, CfdCaseModels.WingMesherDisplayName(mesher.Value)));
            if (sub == "run" && RunSetupRefusals.CheckRunsFolder(runsRoot!, RunsFolderChoice.CfdRunCommand) is { } badFolder)
                throw new ContractError(badFolder.Code, badFolder.Message);
            using var session = await Cli.OpenAsync(input, cancellation);
            var project = OperatingPoints.ProjectWater(session);
            var conditions = new WaterChoice(
                freshWater is { } fresh ? (fresh ? 0 : OperatingPoints.SaltSalinityGPerKg) : project.SalinityGPerKg ?? OperatingPoints.SaltSalinityGPerKg,
                waterTempC ?? project.TemperatureC ?? OperatingPoints.DefaultTemperatureC,
                freshWater.HasValue ? "flag" : project.SalinityGPerKg.HasValue ? "project" : "default",
                waterTempC.HasValue ? "flag" : project.TemperatureC.HasValue ? "project" : "default");
            if (sub == "run")
            {
                // Check the effective 3D water before building or staging the mesh.
                if (sectionName is null && !beyondLimit && RunSetupRefusals.SpeedRefusal(speedMs, WaterTable.At(conditions.TemperatureC, conditions.SalinityGPerKg), SpeedUnit.MetresPerSecond, alphaDeg) is { } tooWarm)
                    throw new ContractError(RunSetupRefusals.SpeedCode, tooWarm);
                return await RunPipelineAsync(session, backend, outDir!, runsRoot!, distro, mesher.Value, sectionName, alphaDeg, speedMs, conditions, verticalChords, study, clBand, cdBand, maxIterations, output, cancellation, beyondLimit, overrides, squaredTip);
            }
            if (sub == "emit")
                return await EmitAsync(session, backend, outDir!, mesher.Value, sectionName, alphaDeg, speedMs, conditions, overrides, output, cancellation);
            return await HarvestAsync(session, backend, mesher.Value, caseDir!, runId!, alphaDeg, speedMs, conditions, output, cancellation);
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

    private static double? FirstCellMeters(string text)
    {
        bool micrometres = text.EndsWith("um", StringComparison.Ordinal) || text.EndsWith("µm", StringComparison.Ordinal);
        string number = micrometres ? text[..^2] : text.EndsWith('m') ? text[..^1] : text;
        // Convert units before rounding to double. Otherwise 0.8um and 8e-7m get different mesh hashes.
        if (!decimal.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal value)) return null;
        decimal metres = micrometres ? value / 1_000_000m : value;
        return metres is >= 0.5e-6m and <= 1.0e-4m ? (double)metres : null;
    }

    private readonly record struct CaseOverrides(bool Enabled, string? ExperimentLabel, WallTreatmentKind? WallTreatment, double? FirstCellMeters)
    {
        public TypedCaseModel Apply(TypedCaseModel model)
        {
            if (FirstCellMeters is { } height)
                model = model with { Mesh = model.EffectiveMesh with { FirstLayerHeightMeters = height } };
            if (WallTreatment is not { } wt) return model;
            if (wt != model.WallTreatment && !Enabled)
                throw new ContractError("CFD-WALL-TREATMENT-OVERRIDE",
                    "Forcing a non-default wall treatment requires --beyond-checked-limit or --experiment.");
            return model with { WallTreatment = wt };
        }
    }

    /// <summary>S-03a (Ruling 400): the SU2 emitter writes a wing case only.</summary>
    private const string Su2SectionRefused = "SU2 has no 2D section case here. Emit the section with --backend openfoam, or the wing with --backend su2."; // COPY-2009

    /// <summary>FR-246 (W9 M3 slice 1): an unstructured mesher on a 3D wing requires explicit --experiment.</summary>
    private const string WingMesherRequiresExperiment =
        "{0} is not the mesh route for a 3D wing; the wing uses the structured mesh. Nothing was written. Remove --mesher to use the structured mesh, or add --experiment to try {0} as an experiment."; // COPY-2077

    /// <summary>FR-290 (W9 M3 slice 1): SU2 accepts only the structured wing mesh route.</summary>
    private const string Su2MesherRefused =
        "SU2 does not support --mesher {0}; an SU2 wing uses the structured mesh only. Nothing was written. Omit --mesher or use --mesher structured."; // COPY-2080

    /// <summary>The folder, then what a step wrote in it.</summary>
    private const string EmitOverResults =
        "The folder {0} holds the results of a run ({1}), and a new case beside them would take them for its own. Nothing was written. Name a new folder with --out."; // COPY-2041

    /// <summary>The first thing in the folder that a mesh or a solve wrote, or null. Emit writes none of them.</summary>
    private static string? ResultIn(string folder) => !Directory.Exists(folder) ? null : Directory.EnumerateFileSystemEntries(folder).Select(e => Path.GetFileName(e)!).Order(StringComparer.Ordinal)
        .FirstOrDefault(name => name == "postProcessing" || name.StartsWith("processor", StringComparison.Ordinal) || name.StartsWith("log.", StringComparison.Ordinal)
            || name is CfdRunLog.FileName or "history.csv" or "surface_flow.csv" or "restart_flow.dat"
            || double.TryParse(name, NumberStyles.Float, CultureInfo.InvariantCulture, out double time) && time > 0)
        ?? (Directory.Exists(Path.Combine(folder, "constant", "polyMesh")) ? "constant/polyMesh" : null);

    private static async Task<int> EmitAsync(
        AuthoringSession session,
        CfdBackendKind backend,
        string outDir,
        MeshGenerator mesher,
        string? sectionName,
        double alphaDeg,
        double speedMs,
        WaterChoice water,
        CaseOverrides overrides,
        TextWriter output,
        CancellationToken cancellation)
    {
        if (backend == CfdBackendKind.Su2 && sectionName is not null) throw new ContractError("CFD-BACKEND-UNSUPPORTED", Su2SectionRefused);
        var model = sectionName is not null
            ? BuildSectionModel(session, sectionName, alphaDeg, speedMs, water)
            : BuildModelFromSession(session, backend, mesher, alphaDeg, speedMs, water);
        model = overrides.Apply(model);
        var files = backend == CfdBackendKind.OpenFoamEsi
            ? OpenFoamCaseEmitter.EmitCaseFiles(model)
            : Su2CaseEmitter.EmitConfigFiles(model);

        if (ResultIn(outDir) is { } result) throw new ContractError("CFD-EMIT-RESULTS", string.Format(CultureInfo.InvariantCulture, EmitOverResults, Path.GetFullPath(outDir), result));
        string? warning = sectionName is null ? CfdCaseModels.WingMesherExperimentWarning(mesher) : null;
        if (warning is not null) await Console.Error.WriteLineAsync(warning);
        Directory.CreateDirectory(outDir);
        foreach (var (rel, content) in files)
        {
            string full = Path.Combine(outDir, rel.Replace('/', Path.DirectorySeparatorChar));
            string? parent = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            await File.WriteAllTextAsync(full, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellation);
        }
        await File.WriteAllTextAsync(Path.Combine(outDir, CaseRecordFile), CaseIdentity.Of(backend, model).Text(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellation);

        await Cli.WriteAsync(output, new
        {
            schemaVersion = 1,
            backend = model.BackendPin.Backend,
            route = RouteLabel(model.EffectiveMesh.Mesher),
            model.Water, water.SalinitySource, water.TemperatureSource,
            version = model.BackendPin.Version,
            runKey = model.ComputeCaseKey(),
            caseModelHash = model.ComputeCaseModelHash(),
            meshHash = model.ComputeMeshHash(),
            model.EffectiveMesh.FirstLayerHeightMeters,
            overrides.ExperimentLabel,
            warning,
            filesEmitted = files.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray()
        });
        return 0;
    }

    private static async Task<int> StatusAsync(string input, TextWriter output, CancellationToken cancellation)
    {
        if (!NativeProject.IsProjectPath(input))
        {
            await output.WriteLineAsync("{\"code\":\"DOC-TYPE\"}");
            return 2;
        }
        using var session = await Cli.OpenAsync(input, cancellation);
        var ledger = session.ReadCfdLedger();
        var views = CfdRunProjection.ProjectLedger(ledger, session);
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
                shape = v.ShapeLine,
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

    /// <summary>The run logs under a runs folder (FR-197): the list, and the two acts of the person. An act that is refused exits 2 and changes nothing.</summary>
    private static async Task<int> InterruptedAsync(string[] options, TextWriter output, CancellationToken cancellation)
    {
        string? runs = null, close = null, delete = null;
        for (int i = 0; i < options.Length; i++)
        {
            if (options[i] == "--json") continue;
            if (i + 1 >= options.Length || options[i + 1].StartsWith("--", StringComparison.Ordinal)) { await output.WriteLineAsync(Usage); return 2; }
            switch (options[i])
            {
                case "--runs": runs = options[++i]; break;
                case "--close": close = options[++i]; break;
                case "--delete": delete = options[++i]; break;
                default: await output.WriteLineAsync(Usage); return 2;
            }
        }
        if (string.IsNullOrWhiteSpace(runs) || (close is not null && delete is not null)) { await output.WriteLineAsync(Usage); return 2; }
        string root = Path.GetFullPath(runs);
        try
        {
            var scan = CfdRunRecovery.DistroScan(root);
            if ((close ?? delete) is { } target)
            {
                if (delete is not null) await Console.Error.WriteLineAsync("This removes the case folder and the results in it.");   // COPY-2031
                string? refused = close is not null
                    ? await CfdRunRecovery.CloseAsync(root, close, scan, ct: cancellation)
                    : await CfdRunRecovery.DeleteAsync(root, target, scan, cancellation);
                await Cli.WriteAsync(output, refused is null
                    ? new { schemaVersion = 1, code = "OK", act = close is not null ? "closed" : "deleted", target, reason = (string?)null }
                    : new { schemaVersion = 1, code = CfdRunRecovery.RefusedCode, act = "none", target, reason = (string?)refused });
                return refused is null ? 0 : 2;
            }
            var found = await CfdRunRecovery.RecoverInterruptedRunsAsync(root, scan, cancellation);
            await Cli.WriteAsync(output, new
            {
                schemaVersion = 1,
                runs = found.Select(f => new
                {
                    folder = f.CaseDirectory,
                    state = f.State.ToString(),
                    runId = f.Run?.RunId,
                    startedAtUtc = f.Run?.StartedAtUtc,
                    designName = f.Run?.DesignName,
                    distro = f.Run?.Distro,
                    unconfirmedStep = f.Run?.UnconfirmedStep,
                    liveProcesses = f.Scan is { ScanFailed: false } s ? s.SurvivingPids.Count : (int?)null,
                    text = f.Text
                }).ToArray()
            });
            return 0;
        }
        catch (OperationCanceledException) { await output.WriteLineAsync("{\"code\":\"DOC-CANCELLED\"}"); return 130; }
        catch (IOException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}"); return 5; }
        catch (UnauthorizedAccessException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}"); return 5; }
    }

    private static async Task<int> HarvestAsync(
        AuthoringSession session,
        CfdBackendKind backend,
        MeshGenerator mesher,
        string caseDir,
        string runId,
        double alphaDeg,
        double speedMs,
        WaterChoice water,
        TextWriter output,
        CancellationToken cancellation)
    {
        var model = BuildModelFromSession(session, backend, mesher, alphaDeg, speedMs, water);
        (model, var identity) = await FolderCaseAsync(session, backend, caseDir, model, cancellation);
        string meshHash = model.ComputeMeshHash();

        // The product solves a case with a decomposeParDict under mpirun, and a log has the name of its program. One solved by hand can have the other.
        string logPath = Path.Combine(caseDir, "log.mpirun");
        if (!File.Exists(logPath) || !File.Exists(Path.Combine(caseDir, StructuredCase.DecomposeParDictPath))) logPath = Path.Combine(caseDir, "log.simpleFoam");
        string? solverLog = File.Exists(logPath) ? await ReadTextAsync(logPath, cancellation) : null;
        var harvested = backend == CfdBackendKind.OpenFoamEsi
            ? CfdOutputHarvester.HarvestOpenFoam(caseDir, runId, meshHash, model, solverLog)
            : CfdOutputHarvester.HarvestSu2(caseDir, runId, meshHash, model);

        var terminalState = harvested.ResidualSummary.CriterionMet
            ? CfdRunState.Completed
            : CfdRunState.CompletedResidualNotMet;
        // A harvest reads outputs only; no mesh gate was measured, so it never carries the Converged label (run cfd-run run).
        string? convergedLabel = CfdRunStateMachine.FormatConvergedLabel(harvested.ResidualSummary, outputsComplete: true, meshGate: null);

        await Cli.WriteAsync(output, new
        {
            schemaVersion = 1,
            runId,
            identity = identity is null ? "not recorded" : "recorded",
            model.Water, water.SalinitySource, water.TemperatureSource,
            identity?.RunKey,
            identity?.CaseModelHash,
            identity?.MeshHash,
            wallTreatment = identity?.WallTreatment.ToString(),
            identity?.FirstLayerHeightMeters,
            state = terminalState.ToString(),
            criterionShortfall = CfdRunStateMachine.CriterionShortfall(harvested.ResidualSummary, harvested.SolverLogReadTo),
            finalTimeDirectory = harvested.FinalTimeDirectory,
            filesParsed = harvested.FilesParsed,
            hasWallShearStress = harvested.HasWallShearStress,
            yPlusP95 = harvested.YPlusP95,
            yPlusP95Basis = harvested.YPlusP95Basis,
            yPlusMax = harvested.YPlusMax,
            residualSummary = harvested.ResidualSummary,
            convergedLabel,
            evidenceCount = harvested.FieldEvidence.Count
        });
        return 0;
    }

    /// <summary>The identity record emit leaves in a case folder; not a case file, so not in <c>cfdw-manifest.json</c>.</summary>
    internal const string CaseRecordFile = "cfdw-case.json";

    /// <summary>The route label written in <c>cfdw-case.json</c>; passive metadata only, never used to select or start an executable.</summary>
    private static string RouteLabel(MeshGenerator mesher) => mesher switch
    {
        MeshGenerator.Structured => "structured",
        MeshGenerator.Gmsh => "gmsh",
        MeshGenerator.CfMesh => "cfmesh",
        MeshGenerator.SnappyHexMesh => "snappy",
        MeshGenerator.SectionCGrid => "section-cgrid",
        _ => mesher.ToString().ToLowerInvariant()
    };

    /// <summary>What an emitted folder holds: its hashes, and the settings that name a difference between two cases (FR-231).
    /// <paramref name="Route"/> is a passive label only (Security condition): nothing may be started because of it.</summary>
    private sealed record CaseIdentity(
        string Backend, string Mesher, int MesherRevision, string SurfaceHash, double AlphaDeg, double SpeedMetersPerSecond, double TemperatureC,
        double SalinityGPerKg, WallTreatmentKind WallTreatment, double FirstLayerHeightMeters, string CaseModelHash, string MeshHash, string RunKey,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Route = null)
    {
        private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, NewLine = "\n", Converters = { new JsonStringEnumConverter() } };

        public static CaseIdentity Of(CfdBackendKind backend, TypedCaseModel model) => new(
            backend.ToString(), model.EffectiveMesh.Mesher.ToString(), TypedCaseModel.MesherRevision(model.EffectiveMesh.Mesher),
            model.Inputs.SurfaceHash, model.Op.AlphaDeg, model.Op.Speed, model.Water.TemperatureC, model.Water.SalinityGPerKg, model.WallTreatment,
            model.EffectiveMesh.FirstLayerHeightMeters, model.ComputeCaseModelHash(), model.ComputeMeshHash(), model.ComputeCaseKey(),
            RouteLabel(model.EffectiveMesh.Mesher));

        public static CaseIdentity LegacySu2Of(TypedCaseModel model) => new(
            CfdBackendKind.Su2.ToString(), "none", TypedCaseModel.MesherRevision(model.EffectiveMesh.Mesher),
            model.Inputs.SurfaceHash, model.Op.AlphaDeg, model.Op.Speed, model.Water.TemperatureC, model.Water.SalinityGPerKg, model.WallTreatment,
            model.EffectiveMesh.FirstLayerHeightMeters, model.ComputeCaseModelHash(), model.ComputeMeshHash(), model.ComputeCaseKey(),
            Route: null);

        public string Text() => JsonSerializer.Serialize(this, Json);

        /// <summary>Null when the text is not a whole record.</summary>
        public static CaseIdentity? Parse(string text)
        {
            try { return JsonSerializer.Deserialize<CaseIdentity>(text, Json) is { RunKey: not null, MeshHash: not null, CaseModelHash: not null } read ? read : null; }
            catch (JsonException) { return null; }
        }

        /// <summary>What differs between this folder's case and the one the options describe, in words; empty when they are one case.</summary>
        public IReadOnlyList<string> DifferencesFrom(CaseIdentity options)
        {
            var differences = new List<string>();
            void Differs<T>(string what, T folder, T now)
            {
                if (!EqualityComparer<T>.Default.Equals(folder, now)) differences.Add(string.Create(CultureInfo.InvariantCulture, $"{what} ({folder} in the folder, {now} here)"));
            }
            if (SurfaceHash != options.SurfaceHash) differences.Add("the design");
            Differs("the backend", Backend, options.Backend);
            Differs("the mesher", Mesher, options.Mesher);
            if (Route is not null && options.Route is not null) Differs("the route", Route, options.Route);
            if (Mesher == options.Mesher) Differs("the mesher's revision", MesherRevision, options.MesherRevision);
            Differs("the angle in degrees", AlphaDeg, options.AlphaDeg);
            Differs("the speed in m/s", SpeedMetersPerSecond, options.SpeedMetersPerSecond);
            Differs("the water temperature in C", TemperatureC, options.TemperatureC);
            Differs("the water salinity in g/kg", SalinityGPerKg, options.SalinityGPerKg);
            if (differences.Count == 0 && (CaseModelHash, MeshHash, RunKey) != (options.CaseModelHash, options.MeshHash, options.RunKey))
                differences.Add("a setting that this program version writes differently");
            return differences;
        }
    }

    /// <summary>
    /// The folder's own identity, and the model it describes (FR-231). With a record: what harvest has no option for (first cell, wall
    /// treatment) comes from it, and any other difference from the options is refused by name. Without one, as in a folder that a run wrote, the
    /// identity is null. On both paths the folder's mesh files, and on OpenFOAM the wall treatment in its <c>0/nut</c>, must be the model's.
    /// </summary>
    private static async Task<(TypedCaseModel Model, CaseIdentity? Identity)> FolderCaseAsync(AuthoringSession session, CfdBackendKind backend, string caseDir, TypedCaseModel model, CancellationToken cancellation)
    {
        if (!Directory.Exists(caseDir)) throw new ContractError("CFD-HARVEST-CASE", HarvestCaseFolderMissing);
        CaseIdentity? identity = null;
        string record = Path.Combine(caseDir, CaseRecordFile);
        if (File.Exists(record))
        {
            identity = CaseIdentity.Parse(await ReadTextAsync(record, cancellation)) ?? throw Mismatch(CaseRecordFile);
            bool legacySu2 = backend == CfdBackendKind.Su2 && identity is { Route: null, Mesher: "none" };
            var basis = legacySu2 ? CfdCaseModels.Wing(session, backend, model.Op, model.Water) : model;
            model = basis with { WallTreatment = identity.WallTreatment, Mesh = basis.EffectiveMesh with { FirstLayerHeightMeters = identity.FirstLayerHeightMeters } };
            var differences = identity.DifferencesFrom(legacySu2 ? CaseIdentity.LegacySu2Of(model) : CaseIdentity.Of(backend, model));
            if (differences.Count > 0)
                throw Differs(string.Join(", ", differences));
        }
        // The field the solver read decides: a record copied from a sibling with another wall treatment agrees with every option and every mesh file.
        if (backend == CfdBackendKind.OpenFoamEsi)
        {
            string nut = Path.Combine(caseDir, "0", "nut");
            var solved = (File.Exists(nut) ? WallTreatmentOf(await ReadTextAsync(nut, cancellation)) : null) ?? throw Mismatch("0/nut");
            if (solved != model.WallTreatment)
                throw Differs(identity is null
                    ? $"the wall treatment ({solved} in 0/nut, {model.WallTreatment} here)"
                    : $"the wall treatment ({identity.WallTreatment} in {CaseRecordFile}, {solved} in 0/nut)");
        }
        var files = backend == CfdBackendKind.OpenFoamEsi ? OpenFoamCaseEmitter.EmitCaseFiles(model) : Su2CaseEmitter.EmitConfigFiles(model);
        foreach (var (rel, content) in files)
        {
            if (rel is not ("cfdw-manifest.json" or GmshCase.GeoPath) && !rel.EndsWith("MeshDict", StringComparison.OrdinalIgnoreCase)) continue;
            string path = Path.Combine(caseDir, rel.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path) || await ReadTextAsync(path, cancellation) != content) throw Mismatch(rel);
        }
        return (model, identity);

        static ContractError Differs(string what) => new("CFD-HARVEST-CASE", string.Format(CultureInfo.InvariantCulture, HarvestCaseDiffers, what));
        static ContractError Mismatch(string file) => new("CFD-HARVEST-CASE", string.Format(CultureInfo.InvariantCulture, HarvestCaseMismatch, file));
    }

    /// <summary>
    /// The wall treatment of a <c>0/nut</c> field: the type of its one <c>wing</c> patch and of its <c>tipCap</c> patch, where it has one, as
    /// <see cref="OpenFoamCaseEmitter"/> writes them. Null for any other type, where the two differ, and where a patch or its type stands twice
    /// or the wing is missing.
    /// </summary>
    private static WallTreatmentKind? WallTreatmentOf(string nut)
    {
        var walls = Regex.Matches(Regex.Replace(nut, @"/\*.*?\*/|//[^\n]*", "", RegexOptions.Singleline), @"(?<![\w""])(wing|tipCap)\s*\{([^{}]*)\}");
        if (walls.Count(w => w.Groups[1].Value == "wing") != 1 || walls.Count > 2 || walls.Select(w => w.Groups[1].Value).Distinct().Count() != walls.Count) return null;
        var treatments = walls.Select(w => Regex.Matches(w.Groups[2].Value, @"(?<!\w)type\s+(\w+)\s*;") is [var type] ? type.Groups[1].Value : null)
            .Select(type => type switch
            {
                "calculated" => WallTreatmentKind.WallResolved,
                "nutUSpaldingWallFunction" => WallTreatmentKind.SpaldingAllYPlus,
                _ => (WallTreatmentKind?)null
            }).Distinct().ToArray();
        return treatments is [var one] ? one : null;
    }

    private static async Task<string> ReadTextAsync(string path, CancellationToken cancellation)
    {
        using var reader = new StreamReader(UserFile.OpenRead(path));
        return await reader.ReadToEndAsync(cancellation);
    }

    private const string HarvestCaseMismatch =
        "The case folder is not the case these options describe: {0} is missing or different. Use the design, --mesher, --speed and water that the case was emitted with. If they still do not match, emit the case again and solve it."; // COPY-2051

    private const string HarvestCaseDiffers =
        "The case folder holds another case than these options describe. Different: {0}. Use the design and the options that the case was emitted with, or emit the case again and solve it."; // COPY-2052

    private const string HarvestCaseFolderMissing =
        "The case folder does not exist. Check the --case path, or emit the case first."; // COPY-2053

    /// <summary>The water a run states: its salinity (salt or fresh) and temperature, which <see cref="WaterTable"/> looks up and refuses out of range.</summary>
    internal readonly record struct WaterChoice(double SalinityGPerKg, double TemperatureC,
        string SalinitySource = "flag", string TemperatureSource = "flag");

    /// <summary>The CLI's operating point and water: sea water at the product default temperature unless stated, h_ref 0.5 m.</summary>
    private static (OperatingPoint Op, WaterRecord Water) Conditions(double alphaDeg, double speedMs, WaterChoice water) =>
        (OperatingPoints.Custom(speedMs, alphaDeg, hRef: 0.5), WaterTable.At(water.TemperatureC, water.SalinityGPerKg));

    /// <summary>The 3D wing case emit writes and harvest reads back: the structured wing run on both OpenFOAM and SU2, or an explicit OpenFOAM experiment mesh.</summary>
    private static TypedCaseModel BuildModelFromSession(
        AuthoringSession session,
        CfdBackendKind backend,
        MeshGenerator mesher,
        double alphaDeg,
        double speedMs,
        WaterChoice choice) =>
        BuildRunModel(session, backend, alphaDeg, speedMs, mesher, choice).Model;

    internal static readonly MeshSettings ValidCaseMesh = CfdCaseModels.UnstructuredWingMesh(MeshGenerator.Gmsh);

    private static double? Positive(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) && v > 0 ? v : null;

    private static int? Count(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int v) && v > 0 ? v : null;

    /// <summary>The run's case (<see cref="CfdCaseModels.WingRun"/>) on the named mesher's mesh, and the STL it stages.</summary>
    internal static (TypedCaseModel Model, StlExportResult Stl) BuildRunModel(AuthoringSession session, double alphaDeg, double speedMs, MeshGenerator mesher, WaterChoice choice)
    {
        var (model, stl) = BuildRunModel(session, CfdBackendKind.OpenFoamEsi, alphaDeg, speedMs, mesher, choice);
        return (model, stl!);
    }

    internal static (TypedCaseModel Model, StlExportResult? Stl) BuildRunModel(AuthoringSession session, CfdBackendKind backend, double alphaDeg, double speedMs, MeshGenerator mesher, WaterChoice choice)
    {
        var stl = backend == CfdBackendKind.OpenFoamEsi
            ? (mesher == MeshGenerator.Structured
                ? CfdCasePipelineService.BuildStructuredReferenceWingStl(session)
                : CfdCasePipelineService.BuildWingStl(session))
            : null;
        var (op, water) = Conditions(alphaDeg, speedMs, choice);
        return (CfdCaseModels.WingRun(session, op, water, mesher == MeshGenerator.Structured ? null : CfdCaseModels.UnstructuredWingMesh(mesher), backend), stl);
    }

    /// <summary>The 2D-section case (Ruling 317) of the named station, built by <see cref="CfdCaseModels.Section"/>.</summary>
    private static TypedCaseModel BuildSectionModel(AuthoringSession session, string stationName, double alphaDeg, double speedMs, WaterChoice choice)
    {
        var etas = session.InspectAccepted().Authored.Assignments.Select(a => a.Eta).ToArray();
        int station = StationNames.Resolve(stationName, etas)
            ?? throw new ContractError("CFD-CASE-SECTION", $"--section {stationName} is not a station of this foil; the stations are {string.Join(", ", StationNames.Choices(etas))}.");
        var (op, water) = Conditions(alphaDeg, speedMs, choice);
        return CfdCaseModels.Section(session, station, op, water);
    }

    private static async Task<int> RunPipelineAsync(
        AuthoringSession session,
        CfdBackendKind backend,
        string outPath,
        string runsRoot,
        string? distro,
        MeshGenerator mesher,
        string? sectionName,
        double alphaDeg,
        double speedMs,
        WaterChoice water,
        double? verticalChords,
        StructuredGridStudy? study,
        double? clBand,
        double? cdBand,
        int? maxIterations,
        TextWriter output,
        CancellationToken cancellation,
        bool beyondLimit,
        CaseOverrides overrides,
        double? squaredTip)
    {
        string? warning = sectionName is null && backend == CfdBackendKind.OpenFoamEsi ? CfdCaseModels.WingMesherExperimentWarning(mesher) : null;
        if (warning is not null) await Console.Error.WriteLineAsync(warning);
        var (model, stl) = sectionName is null ? BuildRunModel(session, backend, alphaDeg, speedMs, mesher, water) : (BuildSectionModel(session, sectionName, alphaDeg, speedMs, water), (StlExportResult?)null);
        model = overrides.Apply(model);
        if (study is not null) model = model with { Mesh = model.EffectiveMesh with { Study = study } };
        if (verticalChords is { } vertical) model = model with { Domain = model.EffectiveDomain with { VerticalChords = vertical } };
        if (clBand is { } cl) model = model with { ClHalfBandCap = cl };
        if (cdBand is { } cd) model = model with { CdHalfBandCap = cd };
        if (maxIterations is { } limit) model = model with { MaxIterations = limit };
        var capability = backend == CfdBackendKind.OpenFoamEsi ? BackendCapability.OpenFoamEsiV2512 : BackendCapability.Su2V850;
        string runDistro = distro ?? CfdSubstrateQualification.SetupDistro(new SetupFactStore());
        var substrate = new LocalCfdRunSubstrate(Path.GetFullPath(runsRoot), activationPathOrDistro: runDistro);
        // Ruling 345 item 2: a run started past the speed limit with the override says so in its record and beside its result.
        var startNote = beyondLimit && sectionName is null ? RunSetupRefusals.BeyondLimitNote(speedMs, model.Water, alphaDeg) : null;
        var outcome = await new CfdCasePipelineService(session, substrate).ExecuteAsync(model, capability, startNote: startNote, ct: cancellation, 
            squaredTip: squaredTip is { } mm ? new SquaredTipConsent(session.Snapshot().SurfaceHash, mm / 1000) : null);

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
            model.Water, water.SalinitySource, water.TemperatureSource,
            runKey = run.RunKey,
            run.CaseModelHash,
            run.MeshHash,
            model.EffectiveMesh.FirstLayerHeightMeters,
            overrides.ExperimentLabel,
            warning,
            distro = runDistro,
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
            shape = CfdRunShape.Applies(run) ? WingShapeCopy.Line(run.ShapeDeviation) : null,
            shapeDeviation = run.ShapeDeviation,
            beyondCheckedLimit = run.Events[0].Code == RunSetupRefusals.BeyondLimitCode ? run.Events[0].Reason : null,
            savedTo = fullOut
        });
        return run.CurrentState == CfdRunState.Completed ? 0 : 6;
    }
}

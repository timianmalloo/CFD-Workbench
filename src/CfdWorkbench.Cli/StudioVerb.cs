using System.Diagnostics;
using System.Globalization;
using System.Text;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Cli;

/// <summary>
/// Walking-skeleton CLI verb for CFD Studio v2 (<c>cfd-workbench studio cmd|parse-foilreq|compile-simreq|inspect|audit</c>).
/// Operates 100% offline over pure <c>CfdWorkbench.Core.Studio</c> contracts, <see cref="AuthoringSession"/>, and <see cref="ProjectStore"/>.
/// </summary>
public static class StudioVerb
{
    public const string Usage =
        "Usage: cfd-workbench studio cmd <new|example|path.foil|path.cfdw> --exec \"<slash-cmd>\" [--out <path.cfdw>] [--json]\n" +
        "       cfd-workbench studio parse-foilreq <path.foilreq> [--json]\n" +
        "       cfd-workbench studio compile-simreq <example|path.foil|path.cfdw> --simreq <path.simreq> [--emit-dir <dir>] [--json]\n" +
        "       cfd-workbench studio inspect <path.cfdw> [--json]\n" +
        "       cfd-workbench studio audit [<path.cfdw> | --log <audit.jsonl>] [--tail <N>] [--area <area>] [--action <action>] [--outcome <outcome>] [--error <code>] [--contains <text>] [--session <id>] [--include-disk] [--json]";

    public static async Task<int> RunAsync(string[] args, TextWriter output, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);

        if (args.Length < 2)
        {
            await output.WriteLineAsync(Usage).ConfigureAwait(false);
            return 2;
        }

        string sub = args[1];
        if (sub == "audit")
            return await RunAuditAsync(args, output, cancellation).ConfigureAwait(false);

        if (args.Length < 3)
        {
            await output.WriteLineAsync(Usage).ConfigureAwait(false);
            return 2;
        }

        return sub switch
        {
            "cmd" => await RunCommandAsync(args, output, cancellation).ConfigureAwait(false),
            "parse-foilreq" => await RunParseFoilReqAsync(args, output, cancellation).ConfigureAwait(false),
            "compile-simreq" => await RunCompileSimReqAsync(args, output, cancellation).ConfigureAwait(false),
            "inspect" => await RunInspectAsync(args, output, cancellation).ConfigureAwait(false),
            _ => await FailUsageAsync(output).ConfigureAwait(false)
        };
    }

    private static async Task<int> FailUsageAsync(TextWriter output)
    {
        await output.WriteLineAsync(Usage).ConfigureAwait(false);
        return 2;
    }

    private static async Task<int> RunCommandAsync(string[] args, TextWriter output, CancellationToken cancellation)
    {
        string input = args[2];
        string? execCmd = null;
        string? outPath = null;
        bool json = false;

        for (int i = 3; i < args.Length; i++)
        {
            if (args[i] == "--json") { json = true; continue; }
            if (i + 1 >= args.Length) return await FailUsageAsync(output).ConfigureAwait(false);
            switch (args[i])
            {
                case "--exec": execCmd = args[++i]; break;
                case "--out": outPath = args[++i]; break;
                default: return await FailUsageAsync(output).ConfigureAwait(false);
            }
        }

        if (string.IsNullOrWhiteSpace(execCmd))
            return await FailUsageAsync(output).ConfigureAwait(false);

        var batchLines = StudioSlashCommandParser.SplitBatchCommands(execCmd);
        if (batchLines.Count == 0)
        {
            if (json) await Cli.WriteAsync(output, new { schemaVersion = 1, succeeded = false, code = StudioSlashCommandParser.SyntaxErrorCode, message = "Command is empty." }).ConfigureAwait(false);
            else await output.WriteLineAsync("Command is empty.").ConfigureAwait(false);
            return 2;
        }

        if (batchLines.Count == 1)
        {
            var singleParsed = StudioSolveConsole.Parse(batchLines[0], out _);
            if (!singleParsed.IsValid || singleParsed.Command is null)
            {
                if (json) await Cli.WriteAsync(output, new { schemaVersion = 1, succeeded = false, code = singleParsed.ErrorCode, message = singleParsed.ErrorMessage }).ConfigureAwait(false);
                else await output.WriteLineAsync(singleParsed.ErrorMessage ?? "Invalid slash command.").ConfigureAwait(false);
                return 2;
            }
        }

        var timer = Stopwatch.StartNew();
        try
        {
            cancellation.ThrowIfCancellationRequested();
            using var session = input == "new"
                ? new AuthoringSession()
                : await Cli.OpenAsync(input, cancellation).ConfigureAwait(false);

            bool isBatch = batchLines.Count > 1;
            var stepResults = new List<object>(batchLines.Count);
            var plainReceipts = new List<string>(batchLines.Count);
            bool anyMutated = false;
            StudioCommandOutcome? lastOutcome = null;
            var solveConsole = new StudioSolveConsole();
            var solveReports = new List<object>();
            string? retentionNote = null, assumedNote = null;
            bool solveFell = false;
            string? surfaceHash = null;
            string? acceptedId = null;

            for (int stepIdx = 0; stepIdx < batchLines.Count; stepIdx++)
            {
                cancellation.ThrowIfCancellationRequested();
                string rawCmd = batchLines[stepIdx];
                var stepClock = Stopwatch.StartNew();
                var parsedCmd = StudioSolveConsole.Parse(rawCmd, out var solveOptions);
                if (!parsedCmd.IsValid || parsedCmd.Command is null)
                {
                    stepClock.Stop();
                    string errMsg = parsedCmd.ErrorMessage ?? "Invalid slash command.";
                    stepResults.Add(new
                    {
                        index = stepIdx,
                        command = rawCmd,
                        succeeded = false,
                        commandKind = "syntax",
                        receipt = errMsg,
                        refusalCode = parsedCmd.ErrorCode
                    });
                    if (json)
                    {
                        if (isBatch)
                        {
                            await Cli.WriteAsync(output, new
                            {
                                schemaVersion = 1,
                                succeeded = false,
                                batch = true,
                                code = parsedCmd.ErrorCode,
                                message = errMsg,
                                commandKind = "syntax",
                                receipt = errMsg,
                                refusalCode = parsedCmd.ErrorCode,
                                failedIndex = stepIdx,
                                executedCount = stepResults.Count,
                                totalCount = batchLines.Count,
                                results = stepResults
                            }).ConfigureAwait(false);
                        }
                        else
                        {
                            await Cli.WriteAsync(output, new { schemaVersion = 1, succeeded = false, code = parsedCmd.ErrorCode, message = errMsg }).ConfigureAwait(false);
                        }
                    }
                    else
                    {
                        foreach (string line in plainReceipts)
                            await output.WriteLineAsync(line).ConfigureAwait(false);
                        await output.WriteLineAsync(errMsg).ConfigureAwait(false);
                    }
                    return 2;
                }

                StudioCommandOutcome outcome;
                if (parsedCmd.Command is StudioSlashCommand.Solve solveCommand)
                {
                    // /solve is the plan Studio builds, run by the runner Studio uses (StudioSolveConsole); the executor only parses it.
                    var solved = await solveConsole.RunAsync(session, solveCommand, solveOptions, output, print: !json, cancellation).ConfigureAwait(false);
                    outcome = solved.Outcome;
                    if (solved.Report is not null) solveReports.Add(solved.Report);
                    retentionNote ??= solved.RetentionNote;
                    assumedNote = solved.Assumed ?? assumedNote;
                    solveFell |= !solved.AllConverged && outcome.Succeeded;
                }
                else outcome = StudioEditExecutor.ExecuteCommand(session, parsedCmd.Command);
                stepClock.Stop();
                lastOutcome = outcome;

                if (!outcome.Succeeded)
                {
                    session.RecordStudio(new StudioTelemetry("studio.command", outcome.RefusalCode ?? "REFUSED", stepClock.Elapsed.TotalMilliseconds, outcome.CommandKind, Code: outcome.RefusalCode));
                    stepResults.Add(new
                    {
                        index = stepIdx,
                        command = rawCmd,
                        succeeded = false,
                        mutatedGeometry = false,
                        commandKind = outcome.CommandKind,
                        receipt = outcome.ReceiptLine,
                        refusalCode = outcome.RefusalCode,
                        repairCommand = outcome.RepairCommand,
                        repairLabel = outcome.RepairLabel
                    });
                    if (json)
                    {
                        if (isBatch)
                        {
                            await Cli.WriteAsync(output, new
                            {
                                schemaVersion = 1,
                                succeeded = false,
                                batch = true,
                                commandKind = outcome.CommandKind,
                                receipt = outcome.ReceiptLine,
                                refusalCode = outcome.RefusalCode,
                                repairCommand = outcome.RepairCommand,
                                repairLabel = outcome.RepairLabel,
                                failedIndex = stepIdx,
                                executedCount = stepResults.Count,
                                totalCount = batchLines.Count,
                                results = stepResults
                            }).ConfigureAwait(false);
                        }
                        else
                        {
                            await Cli.WriteAsync(output, new
                            {
                                schemaVersion = 1,
                                succeeded = false,
                                commandKind = outcome.CommandKind,
                                receipt = outcome.ReceiptLine,
                                refusalCode = outcome.RefusalCode,
                                repairCommand = outcome.RepairCommand,
                                repairLabel = outcome.RepairLabel
                            }).ConfigureAwait(false);
                        }
                    }
                    else
                    {
                        foreach (string line in plainReceipts)
                            await output.WriteLineAsync(line).ConfigureAwait(false);
                        await output.WriteLineAsync(outcome.ReceiptLine).ConfigureAwait(false);
                        if (outcome.RepairCommand is not null)
                            await output.WriteLineAsync($"Repair: {outcome.RepairCommand}").ConfigureAwait(false);
                    }
                    return 2;
                }

                anyMutated |= outcome.MutatedGeometry;
                plainReceipts.Add(outcome.ReceiptLine);

                // Persist turn + P2 proof gate into Envelope.Studio when a foil is open.
                string? stepSurfaceHash = null;
                string? stepAcceptedId = null;
                if (session.CurrentAcceptedId is not null)
                {
                    var snap = session.Snapshot();
                    stepSurfaceHash = snap.SurfaceHash;
                    stepAcceptedId = snap.AcceptedId;
                    surfaceHash = snap.SurfaceHash;
                    acceptedId = snap.AcceptedId;
                    var existing = session.ReadStudioSession();
                    var now = DateTimeOffset.UtcNow;
                    var turn = StudioRecords.CreateTurn(
                        kind: "slash-command",
                        body: rawCmd,
                        acceptedId: snap.AcceptedId,
                        surfaceHash: snap.SurfaceHash,
                        receiptSummary: outcome.ReceiptLine,
                        wallTimeMs: stepClock.Elapsed.TotalMilliseconds);

                    var facts = existing?.ProofFacts.ToList() ?? [];
                    if (outcome.MutatedGeometry)
                    {
                        // Item 29: the console does not size the wing, so its edit leaves P2 clarifying (or refused), never met.
                        var (p2, p2Summary) = StudioGateRules.P2(
                            session.InspectAccepted().Geometry.Status == GeometryStatus.Certified, sizingRan: false);
                        facts.Add(new StudioProofGateFact(
                            Guid.NewGuid().ToString("D"),
                            StudioProofGateIds.P2,
                            p2,
                            now,
                            p2Summary,
                            AcceptedId: snap.AcceptedId,
                            SurfaceHash: snap.SurfaceHash));
                    }

                    var nextStudio = StudioRecords.FinalizeSession(new StudioSessionRecord(
                        SessionId: existing?.SessionId ?? Guid.NewGuid().ToString("D"),
                        Title: existing?.Title ?? "CFD Studio Session",
                        CreatedUtc: existing?.CreatedUtc ?? now,
                        FoilReqs: existing?.FoilReqs ?? [],
                        SimReqs: existing?.SimReqs ?? [],
                        Turns: [.. (existing?.Turns ?? []), turn],
                        ProofFacts: facts,
                        ContentHash: "",
                        Decisions: existing?.Decisions,
                        AuditEntries: existing?.AuditEntries));

                    session.RecordStudioSession(nextStudio);
                    session.RecordStudio(new StudioTelemetry("studio.command", "OK", stepClock.Elapsed.TotalMilliseconds, outcome.CommandKind, SurfaceHash12: snap.SurfaceHash[..12]));
                }

                stepResults.Add(new
                {
                    index = stepIdx,
                    command = rawCmd,
                    succeeded = true,
                    mutatedGeometry = outcome.MutatedGeometry,
                    commandKind = outcome.CommandKind,
                    receipt = outcome.ReceiptLine,
                    acceptedId = stepAcceptedId,
                    surfaceHash = stepSurfaceHash,
                    requestedLens = outcome.RequestedLens,
                    requestedSliceEta = outcome.RequestedSliceEta,
                    requestedFlowField = outcome.RequestedFlowField
                });
            }

            timer.Stop();

            if (outPath is not null && session.CurrentAcceptedId is not null)
            {
                string fullOut = Path.GetFullPath(outPath);
                byte[] image = session.SaveImage();
                using var store = new ProjectStore(session);
                string? expectedSha = File.Exists(fullOut) ? (await store.ReadAsync(fullOut, cancellation).ConfigureAwait(false)).DiskSha256 : null;
                var save = await store.SaveAsync(fullOut, new SaveRequest(image, expectedSha, Guid.NewGuid().ToString("D")), cancellation).ConfigureAwait(false);
                if (save.Code != "OK") throw new ContractError(save.Code, "could not write output project");
                session.AcknowledgeSaved(image);
            }

            var finalOutcome = lastOutcome!;
            if (json)
            {
                if (isBatch)
                {
                    await Cli.WriteAsync(output, new
                    {
                        schemaVersion = 1,
                        succeeded = true,
                        batch = true,
                        mutatedGeometry = anyMutated,
                        commandKind = finalOutcome.CommandKind,
                        receipt = finalOutcome.ReceiptLine,
                        acceptedId,
                        surfaceHash,
                        requestedLens = finalOutcome.RequestedLens,
                        requestedSliceEta = finalOutcome.RequestedSliceEta,
                        requestedFlowField = finalOutcome.RequestedFlowField,
                        solve = solveReports.Count == 0 ? null : solveReports,
                        retentionNote,
                        assumed = assumedNote,
                        executedCount = stepResults.Count,
                        totalCount = batchLines.Count,
                        results = stepResults
                    }).ConfigureAwait(false);
                }
                else
                {
                    await Cli.WriteAsync(output, new
                    {
                        schemaVersion = 1,
                        succeeded = true,
                        mutatedGeometry = finalOutcome.MutatedGeometry,
                        commandKind = finalOutcome.CommandKind,
                        receipt = finalOutcome.ReceiptLine,
                        acceptedId,
                        surfaceHash,
                        requestedLens = finalOutcome.RequestedLens,
                        requestedSliceEta = finalOutcome.RequestedSliceEta,
                        requestedFlowField = finalOutcome.RequestedFlowField,
                        solve = solveReports.Count == 0 ? null : solveReports,
                        retentionNote,
                        assumed = assumedNote
                    }).ConfigureAwait(false);
                }
            }
            else
            {
                foreach (string line in plainReceipts)
                    await output.WriteLineAsync(line).ConfigureAwait(false);
            }

            // A solve in which a point did not converge ends as `cfd-run run` does for a run that did not complete (exit 6).
            return solveFell ? 6 : 0;
        }
        catch (OperationCanceledException) { await output.WriteLineAsync("{\"code\":\"DOC-CANCELLED\"}").ConfigureAwait(false); return 130; }
        catch (ContractError error)
        {
            if (json) await Cli.WriteAsync(output, new { schemaVersion = 1, code = error.Code, reason = error.Reason }).ConfigureAwait(false);
            else await output.WriteLineAsync($"Error {error.Code}: {error.Reason ?? error.Message}").ConfigureAwait(false);
            return Cli.ExitForCode(error.Code);
        }
        catch (IOException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}").ConfigureAwait(false); return 5; }
        catch (UnauthorizedAccessException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}").ConfigureAwait(false); return 5; }
    }

    private static async Task<int> RunParseFoilReqAsync(string[] args, TextWriter output, CancellationToken cancellation)
    {
        string path = args[2];
        bool json = args.Skip(3).Contains("--json", StringComparer.Ordinal);
        try
        {
            cancellation.ThrowIfCancellationRequested();
            string text = await ReadTextBoundedAsync(path, 131_072, cancellation).ConfigureAwait(false);
            var parsed = FoilReq2Parser.Parse(text);
            if (!parsed.IsValid || parsed.Document is null)
            {
                if (json) await Cli.WriteAsync(output, new { schemaVersion = 1, valid = false, code = parsed.ErrorCode, message = parsed.ErrorMessage }).ConfigureAwait(false);
                else await output.WriteLineAsync(parsed.ErrorMessage ?? "Parse failed.").ConfigureAwait(false);
                return 2;
            }

            var val = FoilReq2Validator.Validate(parsed.Document);
            string hash = FoilReq2Serializer.ComputeContentHash(parsed.Document);
            if (json)
            {
                await Cli.WriteAsync(output, new
                {
                    schemaVersion = 1,
                    valid = val.IsValid,
                    version = parsed.Document.Version,
                    contentHash = hash,
                    hasStiffness = parsed.Document.Stiffness is not null,
                    cavitationSigmaAtCeiling = val.CavitationSigmaAtCeiling,
                    estimatedTipDeflectionPercentSemispan = val.EstimatedTipDeflectionPercentSemispan,
                    findings = val.Findings
                }).ConfigureAwait(false);
            }
            else
            {
                await output.WriteLineAsync($"FoilReq {parsed.Document.Version}: {(val.IsValid ? "valid" : "invalid")} ({val.Findings.Count} finding(s), hash {hash[..12]}).").ConfigureAwait(false);
            }

            return val.IsValid ? 0 : 2;
        }
        catch (OperationCanceledException) { await output.WriteLineAsync("{\"code\":\"DOC-CANCELLED\"}").ConfigureAwait(false); return 130; }
        catch (ContractError error)
        {
            if (json) await Cli.WriteAsync(output, new { schemaVersion = 1, valid = false, code = error.Code, reason = error.Reason }).ConfigureAwait(false);
            else await output.WriteLineAsync($"Error {error.Code}: {error.Reason ?? error.Message}").ConfigureAwait(false);
            return Cli.ExitForCode(error.Code);
        }
        catch (IOException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}").ConfigureAwait(false); return 5; }
        catch (UnauthorizedAccessException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}").ConfigureAwait(false); return 5; }
    }

    private static async Task<int> RunCompileSimReqAsync(string[] args, TextWriter output, CancellationToken cancellation)
    {
        string input = args[2];
        string? simReqPath = null;
        string? emitDir = null;
        bool json = false;

        for (int i = 3; i < args.Length; i++)
        {
            if (args[i] == "--json") { json = true; continue; }
            if (i + 1 >= args.Length) return await FailUsageAsync(output).ConfigureAwait(false);
            switch (args[i])
            {
                case "--simreq": simReqPath = args[++i]; break;
                case "--emit-dir": emitDir = args[++i]; break;
                default: return await FailUsageAsync(output).ConfigureAwait(false);
            }
        }

        if (string.IsNullOrWhiteSpace(simReqPath))
            return await FailUsageAsync(output).ConfigureAwait(false);

        try
        {
            cancellation.ThrowIfCancellationRequested();
            string text = await ReadTextBoundedAsync(simReqPath, 65_536, cancellation).ConfigureAwait(false);
            var parsed = SimReqParser.Parse(text);
            if (!parsed.IsValid || parsed.Document is null)
            {
                if (json) await Cli.WriteAsync(output, new { schemaVersion = 1, valid = false, code = parsed.ErrorCode, message = parsed.ErrorMessage }).ConfigureAwait(false);
                else await output.WriteLineAsync(parsed.ErrorMessage ?? "SimReq parse failed.").ConfigureAwait(false);
                return 2;
            }

            using var session = await Cli.OpenAsync(input, cancellation).ConfigureAwait(false);
            StudioSolvePlan plan;
            try { plan = StudioSolvePlan.From(session, parsed.Document); }
            catch (ContractError refusal)
            {
                if (json) await Cli.WriteAsync(output, new { schemaVersion = 1, valid = false, code = refusal.Code, message = refusal.Reason }).ConfigureAwait(false);
                else await output.WriteLineAsync(refusal.Reason ?? refusal.Code).ConfigureAwait(false);
                return 2;
            }

            var caseSummaries = new List<object>(plan.Points.Count);
            foreach (var point in plan.Points)
            {
                var c = plan.Model(session, point);
                string scenarioId = point.ScenarioId;
                var files = OpenFoamCaseEmitter.EmitCaseFiles(c);
                OpenFoamCaseEmitter.ValidateNoUnsafeTokens(files);

                if (emitDir is not null)
                {
                    string scenarioDir = Path.Combine(Path.GetFullPath(emitDir), scenarioId);
                    foreach (var (rel, content) in files)
                    {
                        string dest = Path.Combine(scenarioDir, rel.Replace('/', Path.DirectorySeparatorChar));
                        string? parent = Path.GetDirectoryName(dest);
                        if (parent is not null) Directory.CreateDirectory(parent);
                        await File.WriteAllTextAsync(dest, content, new UTF8Encoding(false), cancellation).ConfigureAwait(false);
                    }
                }

                caseSummaries.Add(new
                {
                    scenarioId,
                    caseKey = c.ComputeCaseKey(),
                    meshHash = c.ComputeMeshHash(),
                    caseModelHash = c.ComputeCaseModelHash(),
                    alphaDeg = c.Op.AlphaDeg,
                    fileCount = files.Count
                });
            }

            if (json)
            {
                await Cli.WriteAsync(output, new
                {
                    schemaVersion = 1,
                    valid = true,
                    m4LintPassed = true,
                    simReqHash = SimReqSerializer.ComputeContentHash(parsed.Document),
                    cases = caseSummaries
                }).ConfigureAwait(false);
            }
            else
            {
                await output.WriteLineAsync($"SimReq 1.0 compiled {plan.Points.Count} OpenFOAM case(s); security lint passed.").ConfigureAwait(false);
            }

            return 0;
        }
        catch (OperationCanceledException) { await output.WriteLineAsync("{\"code\":\"DOC-CANCELLED\"}").ConfigureAwait(false); return 130; }
        catch (ContractError error)
        {
            if (json) await Cli.WriteAsync(output, new { schemaVersion = 1, code = error.Code, reason = error.Reason }).ConfigureAwait(false);
            else await output.WriteLineAsync($"Error {error.Code}: {error.Reason ?? error.Message}").ConfigureAwait(false);
            return Cli.ExitForCode(error.Code);
        }
        catch (IOException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}").ConfigureAwait(false); return 5; }
        catch (UnauthorizedAccessException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}").ConfigureAwait(false); return 5; }
    }

    private static async Task<int> RunInspectAsync(string[] args, TextWriter output, CancellationToken cancellation)
    {
        string path = args[2];
        bool json = args.Skip(3).Contains("--json", StringComparer.Ordinal);
        if (!NativeProject.IsProjectPath(path))
        {
            if (json) await Cli.WriteAsync(output, new { schemaVersion = 1, code = "DOC-TYPE" }).ConfigureAwait(false);
            else await output.WriteLineAsync("Error DOC-TYPE: studio inspect requires a .cfdw or .cfdw.json project file.").ConfigureAwait(false);
            return 2;
        }

        try
        {
            cancellation.ThrowIfCancellationRequested();
            using var session = await Cli.OpenAsync(path, cancellation).ConfigureAwait(false);
            var studio = session.ReadStudioSession();
            var snap = session.Snapshot();
            var est = WingEstimates.From(snap.Source, "accepted", 0);
            var revLabel = session.RevisionOf(snap.AcceptedId);

            if (studio is null)
            {
                if (json) await Cli.WriteAsync(output, new { schemaVersion = 1, hasStudio = false, valid = true }).ConfigureAwait(false);
                else await output.WriteLineAsync("Studio: none attached to this project.").ConfigureAwait(false);
                return 0;
            }

            bool valid = StudioRecords.VerifySessionHash(studio);
            bool hasCertifiedGeometry = session.InspectAccepted().Geometry.Status == GeometryStatus.Certified;
            var proof = StudioProofLedger.EvaluateGates(studio, snap.SurfaceHash, hasCertifiedGeometry);

            FoilReq2Document? latestFoilReq = null;
            if (studio.FoilReqs.Count > 0)
                latestFoilReq = FoilReq2Parser.Parse(StudioRecords.JoinChunks(studio.FoilReqs[^1].DslLines)).Document;

            var narrative = StudioNarrativeBuilder.BuildNarrative(new StudioNarrativeInput(
                FoilReq: latestFoilReq,
                RevisionLabel: $"r{revLabel.Ordinal}",
                SpanMeters: est.SpanMeters,
                AreaSquareMeters: est.AreaSquareMeters,
                AspectRatio: est.AspectRatio));

            var decisions = studio.Decisions ?? [];
            var latestDecision = decisions.Count > 0 ? decisions[^1] : null;
            var auditEntries = studio.AuditEntries ?? [];

            if (json)
            {
                await Cli.WriteAsync(output, new
                {
                    schemaVersion = 1,
                    hasStudio = true,
                    valid,
                    sessionId = studio.SessionId,
                    title = studio.Title,
                    contentHash = studio.ContentHash,
                    foilReqCount = studio.FoilReqs.Count,
                    simReqCount = studio.SimReqs.Count,
                    turnCount = StudioRecords.Transcript(studio).Count(),
                    proofFactCount = studio.ProofFacts.Count,
                    decisionCount = decisions.Count,
                    latestDecision = latestDecision is null ? null : new
                    {
                        decisionId = latestDecision.DecisionId,
                        utcTimestamp = latestDecision.UtcTimestamp,
                        decisionKind = latestDecision.DecisionKind,
                        outcome = latestDecision.Outcome,
                        selectedCandidateSlug = latestDecision.SelectedCandidateSlug,
                        selectedArchetype = latestDecision.SelectedArchetype,
                        feasibleCount = latestDecision.FeasibleCount,
                        evaluatedCount = latestDecision.EvaluatedCount,
                        standingVetoes = latestDecision.StandingVetoes ?? [],
                        appliedRepairs = latestDecision.AppliedRepairs ?? []
                    },
                    auditEntryCount = auditEntries.Count,
                    proof,
                    narrative
                }).ConfigureAwait(false);
            }
            else
            {
                await output.WriteLineAsync($"Studio ({studio.Title}): {(valid ? "valid" : "invalid")} · {proof.Headline}").ConfigureAwait(false);
                if (decisions.Count > 0 || auditEntries.Count > 0)
                {
                    var parts = new List<string>(2);
                    if (decisions.Count > 0 && latestDecision is not null)
                    {
                        string cand = string.IsNullOrWhiteSpace(latestDecision.SelectedCandidateSlug) ? "" : $" · candidate {latestDecision.SelectedCandidateSlug}";
                        int vetoes = latestDecision.StandingVetoes?.Count ?? 0;
                        int repairs = latestDecision.AppliedRepairs?.Count ?? 0;
                        parts.Add($"Decisions: {decisions.Count} (latest: {latestDecision.DecisionKind} -> {latestDecision.Outcome}{cand}, {vetoes} veto(es), {repairs} repair(s))");
                    }
                    if (auditEntries.Count > 0)
                        parts.Add($"Audit entries: {auditEntries.Count}");
                    await output.WriteLineAsync(string.Join(" · ", parts)).ConfigureAwait(false);
                }
                await output.WriteLineAsync(narrative.FullPlainText).ConfigureAwait(false);
            }

            return valid ? 0 : 3;
        }
        catch (OperationCanceledException) { await output.WriteLineAsync("{\"code\":\"DOC-CANCELLED\"}").ConfigureAwait(false); return 130; }
        catch (ContractError error)
        {
            if (json) await Cli.WriteAsync(output, new { schemaVersion = 1, code = error.Code, reason = error.Reason }).ConfigureAwait(false);
            else await output.WriteLineAsync($"Error {error.Code}: {error.Reason ?? error.Message}").ConfigureAwait(false);
            return Cli.ExitForCode(error.Code);
        }
        catch (IOException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}").ConfigureAwait(false); return 5; }
        catch (UnauthorizedAccessException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}").ConfigureAwait(false); return 5; }
    }

    private static async Task<int> RunAuditAsync(string[] args, TextWriter output, CancellationToken cancellation)
    {
        bool json = args.Skip(2).Contains("--json", StringComparer.Ordinal);
        string? projectPath = null;
        string? logPath = null;
        string? sessionId = null;
        string? projectId = null;
        string? area = null;
        string? action = null;
        string? outcome = null;
        string? errorCode = null;
        string? containsText = null;
        int? tailCount = null;
        bool includeDisk = false;

        for (int i = 2; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg == "--json") { json = true; continue; }
            if (arg == "--include-disk") { includeDisk = true; continue; }
            if (arg is "--help" or "-h") return await FailUsageAsync(output).ConfigureAwait(false);
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (projectPath is not null)
                    return await FailUsageAsync(output).ConfigureAwait(false);
                projectPath = arg;
                continue;
            }
            if (i + 1 >= args.Length) return await FailUsageAsync(output).ConfigureAwait(false);
            string value = args[++i];
            switch (arg)
            {
                case "--log": logPath = value; break;
                case "--session": sessionId = value; break;
                case "--project": projectId = value; break;
                case "--area": area = value; break;
                case "--action": action = value; break;
                case "--outcome": outcome = value; break;
                case "--error": errorCode = value; break;
                case "--contains": containsText = value; break;
                case "--tail":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedTail) || parsedTail <= 0)
                    {
                        if (json) await Cli.WriteAsync(output, new { schemaVersion = 1, code = "STUDIO-AUDIT-USAGE", reason = "--tail must be a positive integer." }).ConfigureAwait(false);
                        else await output.WriteLineAsync("Error STUDIO-AUDIT-USAGE: --tail must be a positive integer.").ConfigureAwait(false);
                        return 2;
                    }
                    tailCount = parsedTail;
                    break;
                default:
                    return await FailUsageAsync(output).ConfigureAwait(false);
            }
        }

        if (projectPath is not null && !NativeProject.IsProjectPath(projectPath))
        {
            if (json) await Cli.WriteAsync(output, new { schemaVersion = 1, code = "DOC-TYPE" }).ConfigureAwait(false);
            else await output.WriteLineAsync("Error DOC-TYPE: studio audit requires a .cfdw or .cfdw.json project file.").ConfigureAwait(false);
            return 2;
        }

        var query = new WorkbenchAuditQuery(
            SessionId: sessionId,
            ProjectId: projectId,
            Area: area,
            Action: action,
            Outcome: outcome,
            ErrorCode: errorCode,
            ContainsText: containsText,
            TailCount: tailCount);

        try
        {
            cancellation.ThrowIfCancellationRequested();
            IReadOnlyList<WorkbenchAuditEntry> entries;
            string sourcePath;
            string sourceLabel;

            if (projectPath is not null)
            {
                using var session = await Cli.OpenAsync(projectPath, cancellation).ConfigureAwait(false);
                var embedded = session.ReadStudioSession()?.AuditEntries ?? [];
                var combined = new List<WorkbenchAuditEntry>(embedded.Count);
                var seenIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var entry in embedded)
                {
                    var clean = WorkbenchAuditLogStore.ScrubEntry(entry);
                    if (seenIds.Add(clean.EventId))
                        combined.Add(clean);
                }

                sourcePath = Path.GetFullPath(projectPath);
                sourceLabel = Path.GetFileName(projectPath);

                if (includeDisk)
                {
                    var diskStore = new WorkbenchAuditLogStore(logPath);
                    foreach (var diskEntry in diskStore.Query(null))
                    {
                        var clean = WorkbenchAuditLogStore.ScrubEntry(diskEntry);
                        if (seenIds.Add(clean.EventId))
                            combined.Add(clean);
                    }
                    combined.Sort((a, b) =>
                    {
                        int cmp = a.TimestampUtc.CompareTo(b.TimestampUtc);
                        return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
                    });
                    sourceLabel = $"{Path.GetFileName(projectPath)} + disk log";
                }

                entries = WorkbenchAuditLogStore.FilterEntries(combined, query);
            }
            else
            {
                var diskStore = new WorkbenchAuditLogStore(logPath);
                sourcePath = diskStore.ResolvedPath;
                sourceLabel = WorkbenchAuditLogStore.ScrubSensitiveText(sourcePath);
                entries = diskStore.Query(query)
                    .Select(WorkbenchAuditLogStore.ScrubEntry)
                    .ToArray();
            }

            if (json)
                await output.WriteLineAsync(WorkbenchAuditLogStore.SerializeJsonReport(entries, sourcePath)).ConfigureAwait(false);
            else
                await output.WriteLineAsync(WorkbenchAuditLogStore.FormatHumanReport(entries, sourceLabel)).ConfigureAwait(false);
            return 0;
        }
        catch (OperationCanceledException) { await output.WriteLineAsync("{\"code\":\"DOC-CANCELLED\"}").ConfigureAwait(false); return 130; }
        catch (ContractError error)
        {
            if (json) await Cli.WriteAsync(output, new { schemaVersion = 1, code = error.Code, reason = error.Reason }).ConfigureAwait(false);
            else await output.WriteLineAsync($"Error {error.Code}: {error.Reason ?? error.Message}").ConfigureAwait(false);
            return Cli.ExitForCode(error.Code);
        }
        catch (IOException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}").ConfigureAwait(false); return 5; }
        catch (UnauthorizedAccessException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}").ConfigureAwait(false); return 5; }
    }

    private static async Task<string> ReadTextBoundedAsync(string path, int maxBytes, CancellationToken cancellation)
    {
        await using var stream = UserFile.OpenRead(path, FileOptions.Asynchronous | FileOptions.SequentialScan, bufferSize: 4096);
        if (stream.Length > maxBytes) throw new ContractError("DSL-LIMIT");
        var buffer = new byte[maxBytes + 1];
        int used = 0;
        while (used < buffer.Length)
        {
            int count = await stream.ReadAsync(buffer.AsMemory(used), cancellation).ConfigureAwait(false);
            if (count == 0) return Encoding.UTF8.GetString(buffer, 0, used);
            used += count;
        }
        throw new ContractError("DSL-LIMIT");
    }
}

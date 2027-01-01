using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Optimization;
using CfdWorkbench.Core;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Cli;

/// <summary>
/// <c>optimize preview|run &lt;example|path.foil|path.cfdw&gt; [--spec &lt;json&gt;] [--out &lt;path.cfdw&gt;]</c>
/// and <c>inspect &lt;path.cfdw&gt; --optimizations</c> (docs/design/local-optimization.md §3, CLI-01).
/// Shares exact <see cref="OptimizationValidator"/>, <see cref="OptimizationService"/>, and <see cref="OptimizationProjection"/>
/// code with the Desktop GUI.
/// </summary>
internal static class OptimizeVerb
{
    private sealed record CliOptimizeSpec(
        string Name,
        string Tier,
        double? TemperatureC,
        double? SalinityGPerKg,
        int MaxEvaluations,
        double WallBudgetSeconds,
        int Seed,
        bool UnfreezeThickness,
        bool IncludeRootBendingProxy,
        IReadOnlyList<OptimizationOperatingPoint>? Points,
        bool RootBendingStated = false,
        double? MaxTipDeflectionPercentSemispan = null);

    internal static async Task<int> RunOptimizeAsync(string[] args, TextWriter output, AnalysisHost? analysis, CancellationToken cancellation)
    {
        if (args.Length < 3 || args[1] is not ("preview" or "run") || args[2].StartsWith("--", StringComparison.Ordinal))
        {
            await PrintUsageAsync(output);
            return 2;
        }
        bool isRun = args[1] == "run";
        string input = args[2];
        string? specJson = null;
        string? outPath = null;

        for (int i = 3; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length) { await PrintUsageAsync(output); return 2; }
            switch (args[i])
            {
                case "--spec": specJson = args[i + 1]; break;
                case "--out" when isRun: outPath = args[i + 1]; break;
                default: await PrintUsageAsync(output); return 2;
            }
        }

        try
        {
            cancellation.ThrowIfCancellationRequested();
            if (analysis is null) throw new ContractError("ANA-METHOD-UNAVAILABLE", "no wing method is installed in this build");
            var spec = ParseSpec(specJson);
            using var session = await Cli.OpenAsync(input, cancellation);
            var (defaultPoints, goalRef, inherited) = OptimizationValidator.BuildDefaultOperatingPoints(session);
            var water = analysis.Water(spec.TemperatureC ?? inherited.TemperatureC, spec.SalinityGPerKg ?? inherited.SalinityGPerKg);
            var project = OperatingPoints.ProjectWater(session);
            var waterSource = new
            {
                temperature = spec.TemperatureC.HasValue ? "spec" : project.TemperatureC.HasValue ? "project" : "default",
                salinity = spec.SalinityGPerKg.HasValue ? "spec" : project.SalinityGPerKg.HasValue ? "project" : "default"
            };
            var points = spec.Points ?? defaultPoints;
            var objectives = OptimizationValidator.BuildDefaultObjectives(points);
            var constraints = OptimizationValidator.BuildDefaultConstraints(spec.IncludeRootBendingProxy, spec.RootBendingStated);
            var vars = OptimizationValidator.BuildDefaultVariables(session.Snapshot().Source);
            if (spec.UnfreezeThickness)
            {
                vars = vars.Select(v => v.Channel == "thickness" ? v with { Frozen = false } : v).ToArray();
            }

            var req = new OptimizationDraftRequest(
                Name: spec.Name,
                Tier: spec.Tier,
                Water: water,
                OperatingPoints: points,
                Objectives: objectives,
                Constraints: constraints,
                Variables: vars,
                RobustnessRule: "nominal",
                MaxEvaluations: spec.MaxEvaluations,
                WallBudgetSeconds: spec.WallBudgetSeconds,
                Seed: spec.Seed,
                GoalStateRef: spec.Points is null ? goalRef : null,
                MaxTipDeflectionPercentSemispan: spec.MaxTipDeflectionPercentSemispan);

            var preview = OptimizationValidator.BuildPreview(session, analysis.Method, req);
            if (!preview.CanQueue || preview.Definition is null)
            {
                await Cli.WriteAsync(output, new
                {
                    schemaVersion = 1,
                    canQueue = false,
                    code = preview.RefusalCode,
                    reason = preview.RefusalMessage
                });
                return 2;
            }

            if (!isRun)
            {
                await Cli.WriteAsync(output, new
                {
                    schemaVersion = 1,
                    canQueue = true,
                    water, waterSource,
                    definitionHash = OptimizationRecords.DefinitionHash(preview.Definition),
                    tier = preview.Definition.Tier,
                    operatingPoints = preview.OperatingPointCount,
                    freeVariables = preview.FreeVariableCount,
                    pointsPerFreeVariable = preview.PointsPerFreeVariable,
                    maxEvaluations = preview.MaxEvaluations,
                    advisoryCode = preview.AdvisoryCode,
                    advisoryMessage = preview.AdvisoryMessage,
                    tierEnvelope = preview.TierEnvelopeNote,
                    cavitationNote = preview.CavitationNote
                });
                return 0;
            }

            var svc = new OptimizationService(session, analysis.Method);
            var queued = svc.Queue(preview, spec.Name);
            var outcome = await svc.RunAsync(queued.Id, cancellation);
            var pareto = OptimizationProjection.BuildPareto(outcome.Experiment);

            if (outPath is not null)
            {
                string fullOut = Path.GetFullPath(outPath);
                byte[] image = session.SaveImage();
                using var store = new ProjectStore(session);
                string? expectedSha = null;
                if (File.Exists(fullOut))
                    expectedSha = (await store.ReadAsync(fullOut, cancellation)).DiskSha256;
                var save = await store.SaveAsync(fullOut, new SaveRequest(image, expectedSha, Guid.NewGuid().ToString("D")), cancellation);
                if (save.Code != "OK") throw new ContractError(save.Code, "could not write output project");
                session.AcknowledgeSaved(image);
            }

            await Cli.WriteAsync(output, new
            {
                schemaVersion = 1,
                experimentId = outcome.Experiment.Id,
                water, waterSource,
                definitionHash = outcome.Experiment.DefinitionHash,
                tier = outcome.Experiment.Definition.Tier,
                terminationReason = outcome.TerminationReason,
                evaluationsRun = outcome.EvaluationsRun,
                feasibleCount = outcome.FeasibleCount,
                notJudged = OptimizationCopy.RecordStatement(outcome.Experiment, session.AcceptedSourceOf),
                stiffnessRule = StiffnessRuleOf(outcome.Experiment),
                stiffnessRefusals = StiffnessScreen.Count(outcome.Experiment),
                candidateCount = outcome.CandidateCount,
                candidates = outcome.Experiment.Candidates.Select(c => new
                {
                    candidateId = c.CandidateId,
                    evaluationIndex = c.EvaluationIndex,
                    ladderRung = c.LadderRung,
                    surfaceHash = c.SurfaceHash,
                    objectiveScalar = c.ObjectiveScalar,
                    minCriticalSpeedMps = c.MinCriticalSpeedMps,
                    maxCavitationArea = c.MaxCavitationArea,
                    baselineDeltaPercent = c.BaselineObjectiveDeltaPercent,
                    provenance = c.ProvenanceSummary
                }),
                paretoCount = pareto.Frontier.Count
            });
            return 0;
        }
        catch (ContractError ex)
        {
            await Cli.WriteAsync(output, new { schemaVersion = 1, code = ex.Code, reason = ex.Reason ?? ex.Message });
            return Cli.ExitForCode(ex.Code);
        }
    }

    internal static async Task<int> InspectOptimizationsAsync(string input, TextWriter output, CancellationToken cancellation)
    {
        try
        {
            cancellation.ThrowIfCancellationRequested();
            if (!NativeProject.IsProjectPath(input))
            {
                await output.WriteLineAsync("{\"code\":\"DOC-TYPE\"}");
                return 2;
            }
            using var session = await Cli.OpenAsync(input, cancellation);
            var stored = session.ReadOptimizations();
            await Cli.WriteAsync(output, new
            {
                schemaVersion = 1,
                optimizationCount = stored.Count,
                optimizations = stored.Select(item => new
                {
                    id = item.Experiment.Id,
                    name = item.Experiment.Name,
                    version = item.Experiment.Version,
                    integrity = item.Integrity.ToString(),
                    definitionHash = item.Experiment.DefinitionHash,
                    tier = item.Experiment.Definition.Tier,
                    evaluations = item.Experiment.Evaluations.Count,
                    candidates = item.Experiment.Candidates.Count,
                    stiffnessRule = StiffnessRuleOf(item.Experiment),
                    stiffnessRefusals = StiffnessScreen.Count(item.Experiment),
                    statement = OptimizationCopy.RecordStatement(item.Experiment, session.AcceptedSourceOf)
                })
            });
            return 0;
        }
        catch (OperationCanceledException)
        {
            await output.WriteLineAsync("{\"code\":\"DOC-CANCELLED\"}");
            return 130;
        }
        catch (ContractError ex)
        {
            await Cli.WriteAsync(output, new { schemaVersion = 1, code = ex.Code, reason = ex.Reason ?? ex.Message });
            return Cli.ExitForCode(ex.Code);
        }
    }

    /// <summary>The rule as the record stores it. A rule that is only inferred from an older record's codes reads "not-recorded".</summary>
    private static object StiffnessRuleOf(OptimizationExperiment record)
    {
        var reading = StiffnessScreen.Read(record);
        return new
        {
            rule = reading.Stored?.Rule ?? (reading.State == StiffnessScreenState.NotNeeded ? "none" : "not-recorded"),
            maxTipDeflectionPercentSemispan = reading.Stored?.MaxTipDeflectionPercentSemispan
        };
    }

    private static CliOptimizeSpec ParseSpec(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new CliOptimizeSpec(
                Name: "CLI multipoint optimization",
                Tier: SweepRecords.TierEstimator,
                TemperatureC: null,
                SalinityGPerKg: null,
                MaxEvaluations: 12,
                WallBudgetSeconds: 60.0,
                Seed: 42,
                UnfreezeThickness: false,
                IncludeRootBendingProxy: OptimizationValidator.RootBendingLimitByDefault,
                Points: null);
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string name = root.TryGetProperty("name", out var nEl) && nEl.ValueKind == JsonValueKind.String ? nEl.GetString()! : "CLI multipoint optimization";
            string tier = root.TryGetProperty("tier", out var tEl) && tEl.ValueKind == JsonValueKind.String ? tEl.GetString()! : SweepRecords.TierEstimator;
            double? temp = root.TryGetProperty("temperatureC", out var tc) ? tc.GetDouble() : null;
            double? sal = root.TryGetProperty("salinityGPerKg", out var sc) ? sc.GetDouble() : null;
            int maxEvals = root.TryGetProperty("maxEvaluations", out var me) ? me.GetInt32() : 12;
            double wall = root.TryGetProperty("wallBudgetSeconds", out var wb) ? wb.GetDouble() : 60.0;
            int seed = root.TryGetProperty("seed", out var sd) ? sd.GetInt32() : 42;
            bool unfreeze = root.TryGetProperty("unfreezeThickness", out var ut) && ut.GetBoolean();
            bool proxy = root.TryGetProperty("includeRootBendingProxy", out var rp) ? rp.GetBoolean() : OptimizationValidator.RootBendingLimitByDefault;
            // Ruling 334 T3-4: a bending limit written into the spec is one the designer stated; left out, it is the default.
            bool proxyStated = rp.ValueKind == JsonValueKind.True;
            double? tipLimit = root.TryGetProperty("maxTipDeflectionPercentSemispan", out var td) ? td.GetDouble() : null;

            List<OptimizationOperatingPoint>? pts = null;
            if (root.TryGetProperty("points", out var ptsEl) && ptsEl.ValueKind == JsonValueKind.Array)
            {
                pts = [];
                int i = 0;
                foreach (var p in ptsEl.EnumerateArray())
                {
                    i++;
                    string id = p.TryGetProperty("id", out var pid) ? pid.GetString()! : $"P{i}";
                    string label = p.TryGetProperty("label", out var pl) ? pl.GetString()! : id;
                    double speed = p.GetProperty("speedMs").GetDouble();
                    double load = p.GetProperty("requiredLoadN").GetDouble();
                    double? hRef = p.TryGetProperty("hRef", out var hEl)
                        ? (hEl.ValueKind == JsonValueKind.Null ? null : hEl.GetDouble())
                        : 0.5;
                    double pAtm = p.TryGetProperty("pAtm", out var paEl) ? paEl.GetDouble() : 101325.0;
                    pts.Add(new OptimizationOperatingPoint(id, label, speed, hRef, "root LE", pAtm, load));
                }
            }

            return new CliOptimizeSpec(name, tier, temp, sal, maxEvals, wall, seed, unfreeze, proxy, pts, proxyStated, tipLimit);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw new ContractError("OPT-SPEC-JSON", $"Invalid --spec JSON: {ex.Message}");
        }
    }

    private static Task PrintUsageAsync(TextWriter output) =>
        output.WriteLineAsync("Usage: cfd-workbench optimize preview|run <example|path.foil|path.cfdw> [--spec <json>] [--out <path.cfdw>]");
}

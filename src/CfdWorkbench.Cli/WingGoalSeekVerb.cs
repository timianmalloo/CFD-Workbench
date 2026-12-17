using System.Globalization;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Persistence;
using CfdWorkbench.Persistence.Assistant;

namespace CfdWorkbench.Cli;

/// <summary>
/// <c>cfd-workbench wing brief|strategize|goal-seek|explain</c> (<c>FR-148..152</c>, <c>B1</c>).
/// </summary>
internal static class WingGoalSeekVerb
{
    internal const int MaxJsonBytes = 4_194_304;
    private static readonly JsonSerializerOptions PrettyJson = new(JsonSerializerDefaults.Web) { WriteIndented = true, NewLine = "\n" };
    private static readonly JsonDocumentOptions StrictJsonOptions = new()
    {
        MaxDepth = 16,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false
    };

    public static async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        AnalysisHost? analysis = null,
        CancellationToken cancellation = default)
    {
        if (args.Length < 2)
        {
            await WriteUsageAsync(output);
            return 2;
        }

        string sub = args[1];
        if (sub is "--help" or "-h")
        {
            await WriteUsageAsync(output);
            return 2;
        }

        try
        {
            cancellation.ThrowIfCancellationRequested();
            return sub switch
            {
                "brief" => await RunBriefAsync(args, output, cancellation),
                "strategize" => await RunStrategizeAsync(args, output, cancellation),
                "goal-seek" => await RunGoalSeekAsync(args, output, analysis, cancellation),
                "explain" => await RunExplainAsync(args, output, cancellation),
                _ => await WriteUnknownSubcommandAsync(output)
            };
        }
        catch (OperationCanceledException)
        {
            await output.WriteLineAsync("{\"code\":\"DOC-CANCELLED\"}");
            return 130;
        }
        catch (ContractError error)
        {
            await Cli.WriteAsync(output, new { schemaVersion = 1, code = error.Code, reason = error.Reason });
            return Cli.ExitForCode(error.Code);
        }
        catch (IOException)
        {
            await output.WriteLineAsync("{\"code\":\"DOC-IO\",\"reason\":\"File I/O failed.\"}");
            return 5;
        }
        catch (UnauthorizedAccessException)
        {
            await output.WriteLineAsync("{\"code\":\"DOC-IO\",\"reason\":\"File access was refused.\"}");
            return 5;
        }
    }

    private static async Task<int> WriteUnknownSubcommandAsync(TextWriter output)
    {
        await WriteUsageAsync(output);
        return 2;
    }

    private static async Task WriteUsageAsync(TextWriter output)
    {
        string[] lines =
        [
            "Usage: cfd-workbench wing <subcommand> [options]",
            "  brief      --discipline <id> (--load-n <N> | --mass-kg <kg> [--kit-kg <kg>]) --speeds-kn <v1,v2[,v3]>",
            "             [--depth-m <h>] [--max-span-m <b>] [--area-cm2 <s>] [--fuselage-mm <L>] [--te-floor-mm <t>]",
            "             [--allow-thin-te <reason>] [--taper <r>] [--out <brief.json>] [--json]",
            "  strategize (--brief <brief.json> | <brief flags>) [--candidates 2..4] [--stations 3|4] [--seed <k>]",
            "             [--byok --prompt <text> [--confirm-payload-sha256 <hex>] [--store <dir>]] [--out <file>] [--out-dir <dir>] [--json]",
            "  goal-seek  (--strategy <strategy.json> | --brief <brief.json> | <brief flags>) [--candidates 2..4] [--max-evals <n>]",
            "             [--wall-budget-s <sec>] [--seed <k>] [--unfreeze-thickness --max-deflection-pct <p> [--laminate <id>]]",
            "             [--out <report.json>] [--out-dir <dir>] [--json]",
            "  explain    <report-or-strategy.json> [--candidate <slug>] [--json]",
            "Exit codes: 0 success, 2 invalid input/refusal, 4 geometry/budget limit, 5 file I/O (DOC-IO), 130 cancelled."
        ];
        foreach (string line in lines)
            await output.WriteLineAsync(line);
    }

    private sealed class BriefFlagAccumulator
    {
        public string? Discipline;
        public double? LoadN;
        public double? MassKg;
        public double? KitKg;
        public double? DepthM;
        public double? MaxSpanM;
        public double? AreaCm2;
        public double? FuselageMm;
        public double TeFloorMm = 0.50;
        public bool AllowThinTe;
        public string? ThinTeReason;
        public double? Taper;
        public string? SpeedsRaw;
        public bool HasAnyFlag;

        public bool TryConsume(string flag, string[] args, ref int index)
        {
            switch (flag)
            {
                case "--discipline": Discipline = NextArg(args, ref index, flag); HasAnyFlag = true; return true;
                case "--load-n": LoadN = ParseDoubleArg(NextArg(args, ref index, flag), flag); HasAnyFlag = true; return true;
                case "--mass-kg": MassKg = ParseDoubleArg(NextArg(args, ref index, flag), flag); HasAnyFlag = true; return true;
                case "--kit-kg": KitKg = ParseDoubleArg(NextArg(args, ref index, flag), flag); HasAnyFlag = true; return true;
                case "--speeds-kn": SpeedsRaw = NextArg(args, ref index, flag); HasAnyFlag = true; return true;
                case "--depth-m": DepthM = ParseDoubleArg(NextArg(args, ref index, flag), flag); HasAnyFlag = true; return true;
                case "--max-span-m": MaxSpanM = ParseDoubleArg(NextArg(args, ref index, flag), flag); HasAnyFlag = true; return true;
                case "--area-cm2": AreaCm2 = ParseDoubleArg(NextArg(args, ref index, flag), flag); HasAnyFlag = true; return true;
                case "--fuselage-mm": FuselageMm = ParseDoubleArg(NextArg(args, ref index, flag), flag); HasAnyFlag = true; return true;
                case "--te-floor-mm": TeFloorMm = ParseDoubleArg(NextArg(args, ref index, flag), flag); HasAnyFlag = true; return true;
                case "--allow-thin-te": AllowThinTe = true; ThinTeReason = NextArg(args, ref index, flag); HasAnyFlag = true; return true;
                case "--taper": Taper = ParseDoubleArg(NextArg(args, ref index, flag), flag); HasAnyFlag = true; return true;
                default: return false;
            }
        }

        public WingDesignBrief CompileBrief()
        {
            if (string.IsNullOrWhiteSpace(Discipline))
                throw new ContractError("WING-BRIEF-INVALID", "Option --discipline <id> is required.");
            if (string.IsNullOrWhiteSpace(SpeedsRaw))
                throw new ContractError("WING-BRIEF-INVALID", "Option --speeds-kn <v1,v2[,v3]> is required.");

            var speeds = ParseSpeedList(SpeedsRaw);
            double? targetAreaM2 = AreaCm2.HasValue ? AreaCm2.Value / 10_000.0 : null;

            return WingBriefCompiler.Compile(new WingBriefRequest(
                Discipline: Discipline,
                LoadN: LoadN,
                MassKg: MassKg,
                KitKg: KitKg,
                SpeedsKn: speeds,
                DepthM: DepthM,
                MaxSpanM: MaxSpanM,
                TargetAreaM2: targetAreaM2,
                FuselageMm: FuselageMm,
                TeFloorMm: TeFloorMm,
                AllowThinTeOverride: AllowThinTe,
                ThinTeOverrideReason: ThinTeReason,
                Taper: Taper));
        }
    }

    private static async Task<int> RunBriefAsync(string[] args, TextWriter output, CancellationToken cancellation)
    {
        bool asJson = false;
        string? outPath = null;
        var flags = new BriefFlagAccumulator();

        for (int i = 2; i < args.Length; i++)
        {
            string flag = args[i];
            if (flag == "--json") { asJson = true; continue; }
            if (flag == "--out") { outPath = NextArg(args, ref i, flag); continue; }
            if (flags.TryConsume(flag, args, ref i)) continue;
            throw new ContractError("WING-BRIEF-INVALID", $"Unknown option '{flag}'.");
        }

        var brief = flags.CompileBrief();
        string serialized = JsonSerializer.Serialize(brief, PrettyJson);
        if (!string.IsNullOrWhiteSpace(outPath))
            await WriteAtomicUtf8Async(outPath, serialized, cancellation);

        if (asJson)
            await output.WriteLineAsync(serialized);
        else
            await WriteHumanBriefAsync(output, brief);

        return 0;
    }

    private static async Task<int> RunStrategizeAsync(string[] args, TextWriter output, CancellationToken cancellation)
    {
        bool asJson = false;
        string? briefPath = null;
        int candidates = 3;
        int stations = 3;
        int seed = 42;
        bool byok = false;
        string? prompt = null;
        string? confirmSha = null;
        string? storeDir = null;
        string? outPath = null;
        string? outDir = null;
        var briefFlags = new BriefFlagAccumulator();

        for (int i = 2; i < args.Length; i++)
        {
            string flag = args[i];
            switch (flag)
            {
                case "--json": asJson = true; break;
                case "--brief": briefPath = NextArg(args, ref i, flag); break;
                case "--candidates": candidates = ParseIntArg(NextArg(args, ref i, flag), flag, 2, 4, "WING-STRATEGY-INVALID"); break;
                case "--stations": stations = ParseIntArg(NextArg(args, ref i, flag), flag, 3, 4, "WING-STRATEGY-INVALID"); break;
                case "--seed": seed = ParseIntArg(NextArg(args, ref i, flag), flag, int.MinValue, int.MaxValue, "WING-STRATEGY-INVALID"); break;
                case "--byok": byok = true; break;
                case "--prompt": prompt = NextArg(args, ref i, flag); break;
                case "--confirm-payload-sha256": confirmSha = NextArg(args, ref i, flag); break;
                case "--store": storeDir = NextArg(args, ref i, flag); break;
                case "--out": outPath = NextArg(args, ref i, flag); break;
                case "--out-dir": outDir = NextArg(args, ref i, flag); break;
                default:
                    if (!briefFlags.TryConsume(flag, args, ref i))
                        throw new ContractError("WING-STRATEGY-INVALID", $"Unknown option '{flag}'.");
                    break;
            }
        }

        var brief = await ResolveBriefAsync(briefPath, briefFlags, cancellation);
        var offlineStrategist = new OfflineWingStrategist(new CatalogEnvelopeEvaluator());

        if (byok)
        {
            if (string.IsNullOrWhiteSpace(prompt))
                throw new ContractError("WING-BYOK-INVALID", "Option --prompt <text> is required when --byok is enabled.");

            string resolvedStore = string.IsNullOrWhiteSpace(storeDir) ? DefaultAssistantStoreDirectory() : storeDir;
            var credentials = new OsCredentialStore();
            var settingsStore = new AssistantSettingsStore(resolvedStore);
            using var transport = new ByokLlmTransport();
            var service = new AssistantService(credentials, settingsStore, transport, KnowledgeRetriever.LoadEmbedded());

            int telemetryCount = 0;
            service.TelemetryEmitted += _ => Interlocked.Increment(ref telemetryCount);

            var status = await service.GetStatusAsync(cancellation);
            var keyRes = credentials.ReadKey(status.Settings.ProviderKind);
            var redaction = new RedactionContext(
                ActiveApiKey: keyRes.Succeeded ? keyRes.Secret : null,
                AdditionalSecrets: [],
                DrcAttributions: [],
                KnownUserNames: BuildKnownTokens(Environment.UserName),
                KnownHostNames: BuildKnownTokens(Environment.MachineName));

            var byokStrategist = new ByokWingStrategist(service, offlineStrategist);

            if (string.IsNullOrWhiteSpace(confirmSha))
            {
                var preview = await byokStrategist.PreparePreviewAsync(brief, prompt, redaction, cancellation);
                var previewPayload = new
                {
                    schemaVersion = WingReportModels.CurrentSchemaVersion,
                    artifactKind = "wing-strategy-byok-preview",
                    previewOnly = true,
                    allowed = preview.Allowed,
                    blockCode = preview.BlockCode,
                    message = preview.Message,
                    endpointOrigin = preview.Prepared.EndpointOrigin,
                    modelId = preview.Prepared.ResolvedModelId,
                    payloadSha256 = preview.Prepared.Payload.PayloadSha256,
                    promptUtf8Bytes = preview.Prepared.Payload.PromptUtf8Bytes,
                    maxPromptUtf8Bytes = PromptRedactor.MaxPromptUtf8Bytes,
                    canonicalWirePreview = preview.Prepared.Payload.CanonicalWirePreview,
                    telemetryEvents = telemetryCount
                };
                string previewJson = JsonSerializer.Serialize(previewPayload, PrettyJson);
                if (asJson)
                    await output.WriteLineAsync(previewJson);
                else
                {
                    await output.WriteLineAsync($"BYOK AI-04 Preview (zero network calls) | PayloadSha256: {preview.Prepared.Payload.PayloadSha256}");
                    if (!preview.Allowed)
                        await output.WriteLineAsync($"Gate status: {preview.BlockCode} — {preview.Message}");
                    await output.WriteLineAsync("Pass --confirm-payload-sha256 <hex> to send.");
                }
                return 0;
            }

            var byokReport = await byokStrategist.StrategizeAsync(brief, prompt, confirmSha, candidates, stations, seed, redaction, cancellation);
            await WriteStrategyOutputsAsync(byokReport, outPath, outDir, cancellation);
            if (asJson)
                await output.WriteLineAsync(JsonSerializer.Serialize(byokReport, PrettyJson));
            else
                await WriteHumanStrategyAsync(output, byokReport);
            return 0;
        }

        var report = offlineStrategist.Strategize(brief, candidates, stations, seed, cancellation);
        await WriteStrategyOutputsAsync(report, outPath, outDir, cancellation);

        if (asJson)
            await output.WriteLineAsync(JsonSerializer.Serialize(report, PrettyJson));
        else
            await WriteHumanStrategyAsync(output, report);

        return 0;
    }

    private static async Task<int> RunGoalSeekAsync(string[] args, TextWriter output, AnalysisHost? analysis, CancellationToken cancellation)
    {
        bool asJson = false;
        string? strategyPath = null;
        string? briefPath = null;
        int candidates = 3;
        int stations = 3;
        int maxEvals = 8;
        int wallBudgetS = 300;
        int seed = 42;
        bool unfreezeThickness = false;
        double? maxDeflectionPct = null;
        string laminateId = "ud-sm-carbon-135";
        string? outPath = null;
        string? outDir = null;
        var briefFlags = new BriefFlagAccumulator();

        for (int i = 2; i < args.Length; i++)
        {
            string flag = args[i];
            switch (flag)
            {
                case "--json": asJson = true; break;
                case "--strategy": strategyPath = NextArg(args, ref i, flag); break;
                case "--brief": briefPath = NextArg(args, ref i, flag); break;
                case "--candidates": candidates = ParseIntArg(NextArg(args, ref i, flag), flag, 2, 4, "WING-GOALSEEK-INVALID"); break;
                case "--stations": stations = ParseIntArg(NextArg(args, ref i, flag), flag, 3, 4, "WING-GOALSEEK-INVALID"); break;
                case "--max-evals": maxEvals = ParseIntArg(NextArg(args, ref i, flag), flag, 1, 500, "WING-GOALSEEK-INVALID"); break;
                case "--wall-budget-s": wallBudgetS = ParseIntArg(NextArg(args, ref i, flag), flag, 1, 3600, "WING-GOALSEEK-INVALID"); break;
                case "--seed": seed = ParseIntArg(NextArg(args, ref i, flag), flag, int.MinValue, int.MaxValue, "WING-GOALSEEK-INVALID"); break;
                case "--unfreeze-thickness": unfreezeThickness = true; break;
                case "--max-deflection-pct": maxDeflectionPct = ParseDoubleArg(NextArg(args, ref i, flag), flag); break;
                case "--laminate": laminateId = NextArg(args, ref i, flag); break;
                case "--out": outPath = NextArg(args, ref i, flag); break;
                case "--out-dir": outDir = NextArg(args, ref i, flag); break;
                default:
                    if (!briefFlags.TryConsume(flag, args, ref i))
                        throw new ContractError("WING-GOALSEEK-INVALID", $"Unknown option '{flag}'.");
                    break;
            }
        }

        WingStrategyReport strategy;
        if (!string.IsNullOrWhiteSpace(strategyPath))
        {
            if (!string.IsNullOrWhiteSpace(briefPath) || briefFlags.HasAnyFlag)
                throw new ContractError("WING-GOALSEEK-INVALID", "Specify either --strategy or --brief/brief flags, not both.");
            strategy = await ReadAndVerifyStrategyAsync(strategyPath, cancellation);
        }
        else
        {
            var brief = await ResolveBriefAsync(briefPath, briefFlags, cancellation);
            var strategist = new OfflineWingStrategist(new CatalogEnvelopeEvaluator());
            strategy = strategist.Strategize(brief, candidates, stations, seed, cancellation);
        }

        _ = analysis;
        var seeker = new MultiFidelityGoalSeeker();
        var req = new WingGoalSeekRequest(
            Brief: strategy.Brief,
            Strategy: strategy,
            MaxEvalsPerArchetype: maxEvals,
            WallBudgetSeconds: wallBudgetS,
            Seed: seed,
            UnfreezeThickness: unfreezeThickness,
            MaxDeflectionPercentSpan: maxDeflectionPct,
            LaminateId: laminateId);

        var report = await Task.Run(() => seeker.Run(req, cancellation), cancellation);
        string serialized = JsonSerializer.Serialize(report, PrettyJson);

        if (!string.IsNullOrWhiteSpace(outPath))
            await WriteAtomicUtf8Async(outPath, serialized, cancellation);

        if (!string.IsNullOrWhiteSpace(outDir))
        {
            await WriteFoilArtifactsAsync(
                outDir,
                report.Candidates
                    .Where(c => c.Feasible)
                    .Select(c => (c.CandidateSlug, c.FoilDslBase64Chunks, c.SourceBlake3, c.SurfaceHash)),
                cancellation);
        }

        if (asJson)
            await output.WriteLineAsync(serialized);
        else
            await WriteHumanGoalSeekAsync(output, report);

        return 0;
    }

    private static async Task<int> RunExplainAsync(string[] args, TextWriter output, CancellationToken cancellation)
    {
        if (args.Length < 3 || args[2].StartsWith("--", StringComparison.Ordinal))
            throw new ContractError("WING-ARTIFACT-INVALID", "Usage: cfd-workbench wing explain <report-or-strategy.json> [--candidate <slug>] [--json]");

        string path = args[2];
        bool asJson = false;
        string? candidateSlug = null;

        for (int i = 3; i < args.Length; i++)
        {
            string flag = args[i];
            switch (flag)
            {
                case "--json": asJson = true; break;
                case "--candidate": candidateSlug = NextArg(args, ref i, flag); break;
                default: throw new ContractError("WING-ARTIFACT-INVALID", $"Unknown option '{flag}'.");
            }
        }

        using var doc = await ReadBoundedJsonAsync(path, cancellation);
        var root = doc.RootElement;
        if (!root.TryGetProperty("schemaVersion", out var svEl) || svEl.ValueKind != JsonValueKind.Number || svEl.GetInt32() != WingReportModels.CurrentSchemaVersion)
            throw new ContractError("WING-ARTIFACT-INVALID", "Artifact schemaVersion must be 1.");
        if (!root.TryGetProperty("artifactKind", out var kindEl) || kindEl.ValueKind != JsonValueKind.String)
            throw new ContractError("WING-ARTIFACT-INVALID", "Artifact must declare artifactKind.");

        string kind = kindEl.GetString() ?? "";
        string rawText = root.GetRawText();

        if (kind == WingReportModels.StrategyArtifactKind)
        {
            var strategy = DeserializeStrict<WingStrategyReport>(rawText);
            foreach (var c in strategy.Candidates)
                _ = WingReportModels.VerifyAndDecodeFoilDsl(c.FoilDslBase64Chunks, c.SourceBlake3, c.SurfaceHash);

            var filtered = FilterCandidates(strategy.Candidates, c => c.CandidateSlug, candidateSlug);
            var explanation = new
            {
                schemaVersion = WingReportModels.CurrentSchemaVersion,
                artifactKind = "wing-explain",
                sourceArtifactKind = strategy.ArtifactKind,
                strategistTier = strategy.StrategistTier,
                strategistMode = strategy.StrategistMode,
                fallbackDisclosed = strategy.FallbackDisclosed,
                fallbackReason = strategy.FallbackReason,
                rulebookVersion = strategy.RulebookVersion,
                candidates = filtered.Select(c => new
                {
                    c.CandidateSlug,
                    c.ArchetypeTitle,
                    c.DesignSummary,
                    stations = c.Stations.Select(s => new { s.StationLabel, s.ProfileId, s.ThicknessRatio }),
                    c.PlanformOutline,
                    c.ArchFamily,
                    c.ArchAngleDeg,
                    c.SweepQuarterChordDeg,
                    c.WashoutDeg,
                    c.ManufacturingProvenance,
                    c.SourceBlake3,
                    c.SurfaceHash,
                    principles = c.RuleCitations.Select(r => new { r.RuleId, r.Title, confidence = r.Confidence.ToString(), r.Rationale })
                }),
                nextVerificationSteps = new[]
                {
                    "Run Tier-2 goal-seeking via cfd-workbench wing goal-seek --strategy <file.json>.",
                    "Confirm 3D RANS verification before physical fabrication."
                }
            };

            if (asJson)
                await output.WriteLineAsync(JsonSerializer.Serialize(explanation, PrettyJson));
            else
                await WriteHumanExplainStrategyAsync(output, strategy, filtered);
            return 0;
        }

        if (kind == WingReportModels.GoalSeekArtifactKind)
        {
            var report = DeserializeStrict<WingGoalSeekReport>(rawText);
            foreach (var c in report.Candidates)
                _ = WingReportModels.VerifyAndDecodeFoilDsl(c.FoilDslBase64Chunks, c.SourceBlake3, c.SurfaceHash);

            var filtered = FilterCandidates(report.Candidates, c => c.CandidateSlug, candidateSlug);
            var explanation = new
            {
                schemaVersion = WingReportModels.CurrentSchemaVersion,
                artifactKind = "wing-explain",
                sourceArtifactKind = report.ArtifactKind,
                verificationStatus = report.VerificationStatus,
                seed = report.Seed,
                evaluationsRun = report.EvaluationsRun,
                feasibleCount = report.FeasibleCount,
                rulebookVersion = report.RulebookVersion,
                candidates = filtered.Select(c => new
                {
                    c.ParetoRank,
                    c.Feasible,
                    c.RefusalCode,
                    c.RefusalReason,
                    c.CandidateSlug,
                    c.ArchetypeTitle,
                    stations = c.Stations.Select(s => new { s.StationLabel, s.ProfileId, s.ThicknessRatio }),
                    c.PlanformOutline,
                    c.ArchFamily,
                    c.WeightedDragN,
                    c.WeightedDragNcrit2N,
                    c.WeightedDragNcrit4N,
                    c.EffectiveDragWithTrimN,
                    c.CriticalCavitationSpeedKn,
                    c.MaxDeflectionPercentSpan,
                    tier1Screens = c.Tier1Screens,
                    proxies = c.Proxies,
                    guardVerdict = c.GuardVerdict,
                    c.SourceBlake3,
                    c.SurfaceHash,
                    principles = c.RuleCitations.Select(r => new { r.RuleId, r.Title, confidence = r.Confidence.ToString(), r.Rationale })
                }),
                proxyDisclaimer = "Roll damping, roll-sideslip, bank submergence, suction-peak air dam, and fuselage trim are low-order Tier-2 screening proxies (Tier2UnverifiedFor3dRans).",
                nextVerificationSteps = new[]
                {
                    "Export .foil candidate and run 3D RANS verification at takeoff, cruise, and top-end operating points.",
                    "Verify two-phase free-surface ventilation and composite ply layup deflection independently."
                }
            };

            if (asJson)
                await output.WriteLineAsync(JsonSerializer.Serialize(explanation, PrettyJson));
            else
                await WriteHumanExplainGoalSeekAsync(output, report, filtered);
            return 0;
        }

        throw new ContractError("WING-ARTIFACT-INVALID", $"Unsupported artifactKind '{kind}'.");
    }

    private static async Task<WingDesignBrief> ResolveBriefAsync(
        string? briefPath,
        BriefFlagAccumulator briefFlags,
        CancellationToken cancellation)
    {
        if (!string.IsNullOrWhiteSpace(briefPath))
        {
            if (briefFlags.HasAnyFlag)
                throw new ContractError("WING-BRIEF-INVALID", "Specify either --brief <file.json> or brief flags, not both.");
            using var doc = await ReadBoundedJsonAsync(briefPath, cancellation);
            var root = doc.RootElement;
            if (!root.TryGetProperty("schemaVersion", out var sv) || sv.ValueKind != JsonValueKind.Number || sv.GetInt32() != WingReportModels.CurrentSchemaVersion ||
                !root.TryGetProperty("artifactKind", out var ak) || ak.GetString() != WingReportModels.BriefArtifactKind)
            {
                throw new ContractError("WING-ARTIFACT-INVALID", "Input file is not a valid v1 wing-brief artifact.");
            }
            return DeserializeStrict<WingDesignBrief>(root.GetRawText());
        }

        return briefFlags.CompileBrief();
    }

    private static async Task<WingStrategyReport> ReadAndVerifyStrategyAsync(string path, CancellationToken cancellation)
    {
        using var doc = await ReadBoundedJsonAsync(path, cancellation);
        var root = doc.RootElement;
        if (!root.TryGetProperty("schemaVersion", out var sv) || sv.ValueKind != JsonValueKind.Number || sv.GetInt32() != WingReportModels.CurrentSchemaVersion ||
            !root.TryGetProperty("artifactKind", out var ak) || ak.GetString() != WingReportModels.StrategyArtifactKind)
        {
            throw new ContractError("WING-ARTIFACT-INVALID", "Input file is not a valid v1 wing-strategy artifact.");
        }
        var report = DeserializeStrict<WingStrategyReport>(root.GetRawText());
        foreach (var c in report.Candidates)
            _ = WingReportModels.VerifyAndDecodeFoilDsl(c.FoilDslBase64Chunks, c.SourceBlake3, c.SurfaceHash);
        return report;
    }

    private static T DeserializeStrict<T>(string rawJson)
    {
        try
        {
            var value = JsonSerializer.Deserialize<T>(rawJson, PrettyJson);
            return value ?? throw new ContractError("WING-ARTIFACT-INVALID", "JSON artifact deserialized to null.");
        }
        catch (JsonException)
        {
            throw new ContractError("WING-ARTIFACT-INVALID", "Artifact failed strict schema deserialization.");
        }
    }

    private static IReadOnlyList<T> FilterCandidates<T>(IReadOnlyList<T> items, Func<T, string> slugOf, string? filterSlug)
    {
        if (string.IsNullOrWhiteSpace(filterSlug)) return items;
        var matched = items.Where(x => string.Equals(slugOf(x), filterSlug.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matched.Length == 0)
            throw new ContractError("WING-ARTIFACT-INVALID", $"Candidate '{filterSlug}' was not found in artifact.");
        return matched;
    }

    private static async Task WriteStrategyOutputsAsync(
        WingStrategyReport report,
        string? outPath,
        string? outDir,
        CancellationToken cancellation)
    {
        if (!string.IsNullOrWhiteSpace(outPath))
            await WriteAtomicUtf8Async(outPath, JsonSerializer.Serialize(report, PrettyJson), cancellation);

        if (!string.IsNullOrWhiteSpace(outDir))
        {
            await WriteFoilArtifactsAsync(
                outDir,
                report.Candidates.Select(c => (c.CandidateSlug, c.FoilDslBase64Chunks, c.SourceBlake3, c.SurfaceHash)),
                cancellation);
        }
    }

    private static async Task WriteFoilArtifactsAsync(
        string outDir,
        IEnumerable<(string Slug, IReadOnlyList<string> Chunks, string SourceBlake3, string SurfaceHash)> items,
        CancellationToken cancellation)
    {
        string fullDir;
        try { fullDir = Path.GetFullPath(outDir); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ContractError("DOC-IO", "Output directory path is invalid.");
        }

        if (HasReparsePointInPath(fullDir))
            throw new ContractError("DOC-IO", "Symbolic links and reparse points are refused.");
        if (!Directory.Exists(fullDir))
            Directory.CreateDirectory(fullDir);

        string dirPrefix = fullDir.EndsWith(Path.DirectorySeparatorChar)
            ? fullDir
            : fullDir + Path.DirectorySeparatorChar;

        foreach (var item in items)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!WingReportModels.IsValidSlug(item.Slug))
                throw new ContractError("WING-ARTIFACT-INVALID", $"Invalid candidate slug '{item.Slug}'.");

            string targetPath = Path.GetFullPath(Path.Combine(fullDir, item.Slug + ".foil"));
            if (!targetPath.StartsWith(dirPrefix, StringComparison.OrdinalIgnoreCase))
                throw new ContractError("DOC-IO", "Resolved output path escaped target directory.");

            var (bytes, _) = WingReportModels.VerifyAndDecodeFoilDsl(item.Chunks, item.SourceBlake3, item.SurfaceHash);
            await WriteAtomicUtf8Async(targetPath, Encoding.UTF8.GetString(bytes), cancellation);
        }
    }

    private static async Task WriteHumanBriefAsync(TextWriter output, WingDesignBrief brief)
    {
        await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
            $"WING BRIEF | {brief.Discipline} | ITTC 15 C Seawater | Load {brief.LoadN:0.0} N | Depth {brief.DepthM:0.00} m"));
        await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
            $"Planform: span {brief.MaxSpanM:0.00} m, area {brief.TargetAreaM2 * 1e4:0} cm2, AR {brief.AspectRatio:0.00}, c_root {brief.EstimatedRootChordM * 1e3:0.0} mm, c_tip {brief.EstimatedTipChordM * 1e3:0.0} mm"));
        await output.WriteLineAsync($"Fuselage trim: {brief.FuselageTrimProvenance} | TE floor: {brief.TeFloorMm:0.00} mm");
        await output.WriteLineAsync("  Speed (kn) |   q (Pa) |  sigma | CL_req | Re_root (1e5) | Re_tip (1e5) | Admitted Bounds");
        foreach (var t in brief.OperatingTargets)
        {
            string status = t.InsideAdmittedReBracket ? "inside admitted bounds" : string.Join(", ", t.Warnings);
            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
                $"  {t.SpeedKn,10:0.0} | {t.DynamicPressurePa,8:0} | {t.CavitationNumberSigma,6:0.00} | {t.RequiredCl,6:0.000} | {t.EstimatedReRoot / 1e5,13:0.00} | {t.EstimatedReTip / 1e5,12:0.00} | {status}"));
        }
        foreach (var w in brief.Warnings)
            await output.WriteLineAsync($"Warning [{w.Code}]: {w.Message}");
    }

    private static async Task WriteHumanStrategyAsync(TextWriter output, WingStrategyReport report)
    {
        await output.WriteLineAsync($"WING STRATEGY | {report.Brief.Discipline} | Mode: {report.StrategistMode} ({report.StrategistTier}) | Seed: {report.Seed}");
        if (report.FallbackDisclosed)
            await output.WriteLineAsync($"Offline fallback disclosed: {report.FallbackReason}");
        foreach (var c in report.Candidates)
        {
            string stations = string.Join(" / ", c.Stations.Select(s => $"{s.StationLabel}:{s.ProfileId}"));
            await output.WriteLineAsync($"  [{c.CandidateSlug}] {c.ArchetypeTitle} | {c.PlanformOutline} / {c.ArchFamily} ({c.ArchAngleDeg:0.#} deg) | {stations}");
            await output.WriteLineAsync($"    Summary: {c.DesignSummary}");
        }
    }

    private static async Task WriteHumanGoalSeekAsync(TextWriter output, WingGoalSeekReport report)
    {
        await output.WriteLineAsync($"WING GOAL-SEEK | {report.Brief.Discipline} | ITTC 15 C Seawater | Seed: {report.Seed} | Status: {report.VerificationStatus}");
        await output.WriteLineAsync("Rank | Archetype            | Sections (R/M/T)               | DragN [N2..N4]   | V_crit | Guard");
        foreach (var c in report.Candidates)
        {
            string rankStr = c.ParetoRank.HasValue ? $"#{c.ParetoRank.Value}" : "--";
            string secStr = string.Join("/", c.Stations.Select(s => s.ProfileId));
            string dragStr = c.Feasible
                ? string.Create(CultureInfo.InvariantCulture, $"{c.WeightedDragN:0.00} [{c.WeightedDragNcrit2N:0.00}..{c.WeightedDragNcrit4N:0.00}]")
                : (c.RefusalCode ?? "INFEASIBLE");
            string vcStr = c.CriticalCavitationSpeedKn.HasValue
                ? string.Create(CultureInfo.InvariantCulture, $"{c.CriticalCavitationSpeedKn.Value:0.0}kn")
                : "--";
            string gdStr = c.Feasible && c.GuardVerdict.Passed ? "OK" : "FAIL";
            await output.WriteLineAsync($"{rankStr,4} | {c.ArchetypeTitle,-20} | {secStr,-30} | {dragStr,-16} | {vcStr,6} | {gdStr}");
        }
        await output.WriteLineAsync("Note: Low-order Tier-2 screening output (Tier2UnverifiedFor3dRans) — 3D RANS verification required.");
    }

    private static async Task WriteHumanExplainStrategyAsync(TextWriter output, WingStrategyReport strategy, IReadOnlyList<WingStrategyCandidateRecord> candidates)
    {
        await output.WriteLineAsync($"EXPLAIN WING STRATEGY | {strategy.Brief.Discipline} | Mode: {strategy.StrategistMode} | Rulebook: {strategy.RulebookVersion}");
        foreach (var c in candidates)
        {
            await output.WriteLineAsync($"Candidate: {c.ArchetypeTitle} ({c.CandidateSlug})");
            await output.WriteLineAsync($"  Stations: {string.Join(", ", c.Stations.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.StationLabel}={s.ProfileId} ({s.ThicknessRatio * 100:0.0}%)")))}");
            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
                $"  Geometry: {c.PlanformOutline}, {c.ArchFamily} {c.ArchAngleDeg:0.#} deg, sweep {c.SweepQuarterChordDeg:0.#} deg, washout {c.WashoutDeg:0.#} deg, TE {c.TeThicknessMm:0.00} mm ({c.ManufacturingProvenance})"));
            await output.WriteLineAsync($"  Rationale: {c.DesignSummary}");
            foreach (var r in c.RuleCitations)
                await output.WriteLineAsync($"  Principle: {r.Title} [{r.Confidence}] — {r.Rationale}");
        }
        await output.WriteLineAsync("Next step: run cfd-workbench wing goal-seek and verify leading candidates with 3D RANS.");
    }

    private static async Task WriteHumanExplainGoalSeekAsync(TextWriter output, WingGoalSeekReport report, IReadOnlyList<WingGoalSeekCandidateResult> candidates)
    {
        await output.WriteLineAsync($"EXPLAIN WING GOAL-SEEK | {report.Brief.Discipline} | Status: {report.VerificationStatus} | Evaluations: {report.EvaluationsRun}");
        foreach (var c in candidates)
        {
            string rankLabel = c.ParetoRank.HasValue ? $"Pareto #{c.ParetoRank.Value}" : (c.Feasible ? "Dominated" : $"Infeasible ({c.RefusalCode})");
            await output.WriteLineAsync($"Candidate: {c.ArchetypeTitle} ({c.CandidateSlug}) [{rankLabel}]");
            await output.WriteLineAsync($"  Stations: {string.Join(", ", c.Stations.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.StationLabel}={s.ProfileId} ({s.ThicknessRatio * 100:0.0}%)")))}");
            if (c.Feasible)
            {
                await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
                    $"  DragN: {c.WeightedDragN:0.00} N [Ncrit=2: {c.WeightedDragNcrit2N:0.00} N .. Ncrit=4: {c.WeightedDragNcrit4N:0.00} N], effective with trim: {c.EffectiveDragWithTrimN:0.00} N ({c.Proxies.FuselageTrimProvenance})"));
                await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
                    $"  Tier-2 Screening Proxies ({c.Proxies.ScreeningTag}): C_lp={c.Proxies.RollDampingClp:0.000}, C_lbeta={c.Proxies.RollSideslipClBeta:0.000}, h_tip(25deg)/c={c.Proxies.TipSubmergence25DegOverChord:0.00}, max(-Cp_min)={c.Proxies.MaxSuctionNegCpAlpha0To6:0.00}, Cl_tip(V_max)={c.Proxies.OuterPanelClAtVMax:0.000}"));
            }
            else
            {
                await output.WriteLineAsync($"  Refusal: {c.RefusalCode} — {c.RefusalReason}");
            }
            foreach (var r in c.RuleCitations)
                await output.WriteLineAsync($"  Principle: {r.Title} [{r.Confidence}] — {r.Rationale}");
        }
        await output.WriteLineAsync("Disclaimer: Tier-2 screening proxies are single-phase estimates (Tier2UnverifiedFor3dRans); 3D RANS verification is required.");
    }

    private static string DefaultAssistantStoreDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CfdWorkbench", "assistant");

    private static IReadOnlyList<string> BuildKnownTokens(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return [];
        var tokens = new List<string>();
        string trimmed = raw.Trim();
        tokens.Add(trimmed);
        foreach (string part in trimmed.Split([' ', '.', '_', '-', '\\', '/'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Length >= 3 && !tokens.Contains(part, StringComparer.OrdinalIgnoreCase))
                tokens.Add(part);
        }
        return tokens;
    }

    private static string NextArg(string[] args, ref int index, string flag)
    {
        if (index + 1 >= args.Length)
            throw new ContractError("WING-BRIEF-INVALID", $"Option '{flag}' requires a value.");
        return args[++index];
    }

    private static double ParseDoubleArg(string raw, string flag)
    {
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value))
            throw new ContractError("WING-BRIEF-INVALID", $"Option '{flag}' must be a finite number.");
        return value;
    }

    private static int ParseIntArg(string raw, string flag, int min, int max, string errorCode)
    {
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) || value < min || value > max)
            throw new ContractError(errorCode, $"Option '{flag}' must be an integer in [{min}, {max}].");
        return value;
    }

    private static double[] ParseSpeedList(string raw)
    {
        string[] parts = raw.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts.Any(p => p.Length == 0))
            throw new ContractError("WING-BRIEF-INVALID", "Option --speeds-kn must be a comma-separated list of speeds.");
        var result = new double[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v))
                throw new ContractError("WING-BRIEF-INVALID", "Option --speeds-kn contains a non-numeric speed.");
            result[i] = v;
        }
        return result;
    }

    internal static async Task<JsonDocument> ReadBoundedJsonAsync(string path, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(path))
            throw new ContractError("DOC-IO", "Input file path cannot be empty.");

        string fullPath;
        try { fullPath = Path.GetFullPath(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ContractError("DOC-IO", "Input file path is invalid.");
        }

        if (HasReparsePointInPath(fullPath))
            throw new ContractError("DOC-IO", "Symbolic links and reparse points are refused.");

        byte[] bytes;
        try
        {
            await using var stream = UserFile.OpenRead(fullPath, FileOptions.Asynchronous | FileOptions.SequentialScan, bufferSize: 8192);
            if (stream.CanSeek && stream.Length > MaxJsonBytes)
                throw new ContractError("DOC-IO", "Input JSON exceeds the 4 MiB limit.");

            var buffer = new byte[MaxJsonBytes + 1];
            int used = 0;
            while (used < buffer.Length)
            {
                int read = await stream.ReadAsync(buffer.AsMemory(used), cancellation);
                if (read == 0) break;
                used += read;
            }
            if (used > MaxJsonBytes)
                throw new ContractError("DOC-IO", "Input JSON exceeds the 4 MiB limit.");
            bytes = buffer.AsSpan(0, used).ToArray();
        }
        catch (ContractError)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new ContractError("DOC-IO", "Failed to read JSON input file.");
        }

        return ParseStrictJsonDocument(bytes);
    }

    internal static JsonDocument ParseStrictJsonDocument(byte[] utf8)
    {
        if (utf8.Length >= 3 && utf8[0] == 0xEF && utf8[1] == 0xBB && utf8[2] == 0xBF)
            utf8 = utf8.AsSpan(3).ToArray();

        var readerOptions = new JsonReaderOptions
        {
            MaxDepth = StrictJsonOptions.MaxDepth,
            CommentHandling = StrictJsonOptions.CommentHandling,
            AllowTrailingCommas = StrictJsonOptions.AllowTrailingCommas
        };

        var stack = new Stack<HashSet<string>>();
        try
        {
            var reader = new Utf8JsonReader(utf8, readerOptions);
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject:
                        stack.Push(new HashSet<string>(StringComparer.Ordinal));
                        break;
                    case JsonTokenType.EndObject:
                        if (stack.Count > 0) stack.Pop();
                        break;
                    case JsonTokenType.PropertyName:
                        string name = reader.GetString() ?? "";
                        if (stack.Count > 0 && !stack.Peek().Add(name))
                            throw new ContractError("WING-ARTIFACT-INVALID", "Duplicate JSON keys are refused.");
                        break;
                }
            }
            return JsonDocument.Parse(utf8, StrictJsonOptions);
        }
        catch (ContractError)
        {
            throw;
        }
        catch (JsonException)
        {
            throw new ContractError("WING-ARTIFACT-INVALID", "JSON input failed strict schema parsing.");
        }
    }

    internal static async Task WriteAtomicUtf8Async(string path, string utf8Text, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(path))
            throw new ContractError("DOC-IO", "Output file path cannot be empty.");

        string fullPath;
        try { fullPath = Path.GetFullPath(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ContractError("DOC-IO", "Output file path is invalid.");
        }

        if (HasReparsePointInPath(fullPath))
            throw new ContractError("DOC-IO", "Symbolic links and reparse points are refused.");

        string? folder = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            throw new ContractError("DOC-IO", "Output directory does not exist.");

        byte[] bytes = Encoding.UTF8.GetBytes(utf8Text);
        string temp = Path.Combine(folder, ".cfdw-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool tempCreated = false;
        try
        {
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                tempCreated = true;
                await stream.WriteAsync(bytes, cancellation);
                stream.Flush(flushToDisk: true);
            }
            cancellation.ThrowIfCancellationRequested();
            File.Move(temp, fullPath, overwrite: true);
        }
        catch (OperationCanceledException)
        {
            CleanupTemp(temp, tempCreated);
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            CleanupTemp(temp, tempCreated);
            throw new ContractError("DOC-IO", "Atomic file write failed.");
        }
        catch
        {
            CleanupTemp(temp, tempCreated);
            throw;
        }
    }

    private static void CleanupTemp(string temp, bool tempCreated)
    {
        if (!tempCreated) return;
        try { File.Delete(temp); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    internal static bool HasReparsePointInPath(string fullPath)
    {
        string? root = Path.GetPathRoot(fullPath);
        string? cur = fullPath;
        while (!string.IsNullOrEmpty(cur) && !string.Equals(cur, root, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                if (new FileInfo(cur).LinkTarget is not null || new DirectoryInfo(cur).LinkTarget is not null)
                    return true;
                if ((File.Exists(cur) || Directory.Exists(cur)) &&
                    (File.GetAttributes(cur) & FileAttributes.ReparsePoint) != 0)
                    return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return true;
            }
            cur = Path.GetDirectoryName(cur);
        }
        return false;
    }
}

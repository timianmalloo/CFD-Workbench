using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Persistence;
using CfdWorkbench.Persistence.Assistant;

namespace CfdWorkbench.Cli;

/// <summary>
/// <c>cfd-workbench wing brief|strategize|goal-seek|council|explain</c> (<c>FR-148..152</c>, <c>FR-194</c>).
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
        CancellationToken cancellation = default,
        IMultiModelRigorCouncil? council = null,
        ICredentialStore? credentials = null,
        TextWriter? progress = null,
        TextReader? commands = null)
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
                "council" => await RunCouncilAsync(args, output, council, credentials, progress ?? Console.Error, commands, cancellation),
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
            return error.Code == "ASSISTANT-IO" ? 5 : Cli.ExitForCode(error.Code);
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
            "             [--water salt|fresh] [--water-temp <C>] (defaults: salt water at 15 C)",
            "             [--allow-thin-te <reason>] [--taper <r>] [--prompt <text>] [--out <brief.json>] [--json]",
            "  strategize (--brief <brief.json> | <brief flags>) [--candidates 2..4] [--stations 3|4] [--seed <k>]",
            "             [--byok --prompt <text> [--confirm-payload-sha256 <hex>] [--store <dir>]] [--out <file>] [--out-dir <dir>] [--json]",
            "  goal-seek  (--strategy <strategy.json> | --brief <brief.json> | <brief flags>) [--candidates 2..4] [--max-evals <n>]",
            "             [--wall-budget-s <sec>] [--seed <k>] [--unfreeze-thickness --max-deflection-pct <p> [--laminate <id>]]",
            "             [--out <report.json>] [--out-dir <dir>] [--json]",
            "             With --prompt, the rider, speeds and sizes in your words count unless a flag gives them, and a wing that misses one is still offered.",
            "  council    (--brief <brief.json> | --preset <id> | <brief flags>) [--prompt <text>] [--seats <kinds>] [--coordinator <kind>]",
            "             [--seed <k>] [--confirm-packet-blake3 <hex>] [--store <dir>] [--out <file.json>] [--out-dir <dir>] [--json]",
            "             [--stop-at-dollars <n>] (never more than this for one council) [--stop-at-total-dollars <n>] (for all runs together)",
            "             While it runs, type skip <number> and Enter to drop one model. Progress goes to the error stream,",
            "             and each stage is saved beside --out, in --out-dir, or in the assistant folder.",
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
        public string? RawUserPrompt;
        public string? WaterKind;
        public double? TemperatureC;
        private string? convertedFrom;
        private string? unownedTemperature;
        private string? assumedCelsius;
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
                case "--water":
                    WaterKind = NextArg(args, ref index, flag).Trim().ToLowerInvariant();
                    if (WaterKind is not ("fresh" or "salt"))
                        throw new ContractError("WING-BRIEF-INVALID", "Use --water salt or --water fresh. Brackish water is unsupported.");
                    HasAnyFlag = true;
                    return true;
                case "--water-temp":
                    double value = ParseDoubleArg(NextArg(args, ref index, flag), flag);
                    if (TemperatureC != null && TemperatureC != value)
                        throw new ContractError("WING-BRIEF-INVALID", "Conflicting water temperatures. Write one, for example --water-temp 18.");
                    TemperatureC = value;
                    HasAnyFlag = true;
                    return true;
                case "--max-span-m": MaxSpanM = ParseDoubleArg(NextArg(args, ref index, flag), flag); HasAnyFlag = true; return true;
                case "--area-cm2": AreaCm2 = ParseDoubleArg(NextArg(args, ref index, flag), flag); HasAnyFlag = true; return true;
                case "--fuselage-mm": FuselageMm = ParseDoubleArg(NextArg(args, ref index, flag), flag); HasAnyFlag = true; return true;
                case "--te-floor-mm": TeFloorMm = ParseDoubleArg(NextArg(args, ref index, flag), flag); HasAnyFlag = true; return true;
                case "--allow-thin-te": AllowThinTe = true; ThinTeReason = NextArg(args, ref index, flag); HasAnyFlag = true; return true;
                case "--taper": Taper = ParseDoubleArg(NextArg(args, ref index, flag), flag); HasAnyFlag = true; return true;
                case "--prompt": RawUserPrompt = NextArg(args, ref index, flag); return true;
                default: return false;
            }
        }

        /// <summary>
        /// The rider, the speeds, the sizes and the corners that the words state, by the one reader of the Studio. A flag replaces the value that it names.
        /// </summary>
        public void ReadWords()
        {
            if (string.IsNullOrWhiteSpace(RawUserPrompt)) return;
            var read = StudioBriefExtractor.ExtractFromPlainText(RawUserPrompt);
            if (read.Unreadable is { } line) throw new ContractError("WING-BRIEF-INVALID", line);
            var document = read.Document;
            static bool Strict(FoilReqConstraint limit) => limit.Tag.Rationale == StudioBriefExtractor.StrictLimit;
            limits = read.Request?.Limits.Where(l => !(MaxSpanM is not null && l.Kind is WingLimitKind.Span or WingLimitKind.AspectRatio) &&
                !(AreaCm2 is not null && l.Kind is WingLimitKind.Area or WingLimitKind.AspectRatio) && !(Taper is not null && l.Kind is WingLimitKind.TipChord or WingLimitKind.TipChordRatio)).ToArray() ?? [];
            rounding = read.Request?.Rounding;
            if (LoadN is null && MassKg is null && document.Rider.Find("mass") is { Tag.Kind: "@stated" } rider && rider.Quantity.TryToKg(out double kg)) MassKg = kg;
            // A strict limit leaves its own value out, so the plan stays inside it.
            if (MaxSpanM is null && document.FindConstraint("max_span") is { Tag.Kind: "@stated", Quantity: { } span } spanLimit && span.TryToMeters(out double metres))
                MaxSpanM = metres - (Strict(spanLimit) ? 0.001 : 0);
            if (AreaCm2 is null && document.FindConstraint("target_area") is { Tag.Kind: "@stated" or "@inferred", Quantity: { Unit: "cm2" } area } areaLimit)
                AreaCm2 = area.Value + (Strict(areaLimit) ? areaLimit.Comparator == "<=" ? -1 : 1 : 0);
            if (Taper is null && document.FindConstraint("taper") is { Quantity: { } taper } taperLimit) Taper = taper.Value - (Strict(taperLimit) ? 0.001 : 0);
            if (SpeedsRaw is null)
            {
                speeds = [.. WingRequestSpeeds.Of(read.Request)];
                SpeedsRaw = string.Join(',', speeds.Select(s => s.SpeedKn.ToString("R", CultureInfo.InvariantCulture)));
                range = read.Request?.SpeedRange;
            }
        }
        private IReadOnlyList<WingLimit>? limits;
        private WingRoundingRequest? rounding;
        private IReadOnlyList<WingRequestSpeed>? speeds;
        private WingSpeedRange? range;

        /// <summary>
        /// A stored brief with what its words state beside the stored sizes and speeds: the limits, the corners, and whose the speeds are. A brief does not
        /// write them, and without them its wings had other sizes than those of the same words. Where a stored value is not the one of the words, a flag
        /// had replaced it, and the words say nothing about it.
        /// </summary>
        public static WingDesignBrief WithItsWords(WingDesignBrief stored)
        {
            var words = new BriefFlagAccumulator { RawUserPrompt = stored.RawUserPrompt };
            // The words were read when the brief was made. Where this build cannot read them, the stored sizes stand alone.
            try { words.ReadWords(); }
            catch (ContractError) { return stored with { StatedLimits = [] }; }
            bool Replaced(double? said, double value) => said is { } own && Math.Abs(own / value - 1) > 1e-9;
            bool span = Replaced(words.MaxSpanM, stored.MaxSpanM), area = Replaced(words.AreaCm2 / 1e4, stored.TargetAreaM2), taper = Replaced(words.Taper, stored.EstimatedTaper);
            var speeds = words.speeds is { } read && read.Select(s => s.SpeedKn).Order().SequenceEqual(stored.OperatingTargets.Select(t => t.SpeedKn).Order()) ? read : null;
            return stored with
            {
                StatedLimits = (words.limits ?? []).Where(l => !(span && l.Kind is WingLimitKind.Span or WingLimitKind.AspectRatio) &&
                    !(area && l.Kind is WingLimitKind.Area or WingLimitKind.AspectRatio) && !(taper && l.Kind is WingLimitKind.TipChord or WingLimitKind.TipChordRatio)).ToArray(),
                StatedRounding = words.rounding,
                StatedSpeedRangeKn = speeds is null ? null : words.range,
                StatedSpeedsKn = speeds?.Where(s => s.Stated).Select(s => s.SpeedKn).ToArray(),
                RequiredSpeedsKn = speeds?.Where(s => s.Required).Select(s => s.SpeedKn).ToArray()
            };
        }

        public void ReadWater(string? prompt, WingDesignBrief? saved = null)
        {
            if (saved != null)
            {
                var water = saved.Water;
                if (water is null || water != WaterTable.At(water.TemperatureC, water.SalinityGPerKg))
                    throw new ContractError("WING-ARTIFACT-INVALID", "The saved water does not match the ITTC table. Compile the brief again.");
                // The stored prompt is historical context. Only a new prompt can conflict with the saved record.
                if (prompt is null) return;
            }
            var (kind, degrees, original) = StudioBriefExtractor.ReadWingWater(prompt ?? "", out var words, out assumedCelsius);
            unownedTemperature = words.Unowned;
            convertedFrom = original;
            if (TemperatureC is < 0 or > 50)
                throw new ContractError("WING-BRIEF-INVALID", "State one water temperature from 0 to 50 °C.");
            if (kind != null && WaterKind != null && kind != WaterKind)
                throw new ContractError("WING-BRIEF-INVALID", $"Conflicting water kinds '{words.Kind}' and '--water {WaterKind}'. Write either fresh water or salt water.");
            if (degrees != null && TemperatureC != null && degrees != TemperatureC)
                throw new ContractError("WING-BRIEF-INVALID", FormattableString.Invariant(
                    $"Conflicting water temperatures '{words.Temperature}' and '--water-temp {TemperatureC}'. Write one temperature."));
            WaterKind ??= kind;
            TemperatureC ??= degrees;
            if (saved != null)
            {
                bool kindConflict = WaterKind != null && (WaterKind == "fresh") != (saved.Water.SalinityGPerKg == 0);
                if (kindConflict || TemperatureC != null && TemperatureC != saved.Water.TemperatureC)
                    throw new ContractError("WING-BRIEF-INVALID",
                        $"The prompt '{(kindConflict ? words.Kind : words.Temperature)}' and saved water disagree. Compile a new brief with the stated water.");
            }
        }

        public async Task WriteTemperatureNoticeAsync(TextWriter output, bool json)
        {
            var writer = json ? Console.Error : output;
            if (assumedCelsius != null)
                await writer.WriteLineAsync($"I read '{assumedCelsius}' as Celsius because no scale was given.");
            if (unownedTemperature != null)
                await writer.WriteLineAsync($"Possible temperature not used for water: '{unownedTemperature}'. Write 'water at 18 C' to state it.");
        }

        public WingDesignBrief CompileBrief()
        {
            if (string.IsNullOrWhiteSpace(Discipline))
                throw new ContractError("WING-BRIEF-INVALID", "Option --discipline <id> is required.");
            if (string.IsNullOrWhiteSpace(SpeedsRaw))
                throw new ContractError("WING-BRIEF-INVALID", "Option --speeds-kn <v1,v2[,v3]> is required.");

            var targets = ParseSpeedList(SpeedsRaw);
            double? targetAreaM2 = AreaCm2.HasValue ? AreaCm2.Value / 10_000.0 : null;

            return WingBriefCompiler.Compile(new WingBriefRequest(
                Discipline: Discipline,
                LoadN: LoadN,
                MassKg: MassKg,
                KitKg: KitKg,
                SpeedsKn: targets,
                DepthM: DepthM,
                MaxSpanM: MaxSpanM,
                TargetAreaM2: targetAreaM2,
                FuselageMm: FuselageMm,
                TeFloorMm: TeFloorMm,
                AllowThinTeOverride: AllowThinTe,
                ThinTeOverrideReason: ThinTeReason,
                Taper: Taper,
                RawUserPrompt: RawUserPrompt,
                Water: WaterTable.At(TemperatureC ?? OperatingPoints.DefaultTemperatureC,
                    WaterKind == "fresh" ? 0 : OperatingPoints.SaltSalinityGPerKg))
                { StatedLimits = limits ?? [], StatedRounding = rounding, StatedSpeedRangeKn = range,
                    StatedSpeedsKn = speeds?.Where(s => s.Stated).Select(s => s.SpeedKn).ToArray(), RequiredSpeedsKn = speeds?.Where(s => s.Required).Select(s => s.SpeedKn).ToArray() }) with
            {
                WaterKindDefaulted = WaterKind is null,
                WaterTemperatureDefaulted = TemperatureC is null,
                WaterTemperatureConvertedFrom = convertedFrom
            };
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

        flags.ReadWords();
        flags.ReadWater(flags.RawUserPrompt);
        var brief = flags.CompileBrief();
        await flags.WriteTemperatureNoticeAsync(output, asJson);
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

        var brief = await ResolveBriefAsync(briefPath, briefFlags, cancellation, prompt);
        await briefFlags.WriteTemperatureNoticeAsync(output, asJson);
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
                    brief.Water,
                    previewOnly = true,
                    allowed = preview.Allowed,
                    blockCode = preview.BlockCode,
                    message = preview.Message,
                    endpointOrigin = preview.Prepared.EndpointOrigin,
                    modelId = preview.Prepared.ResolvedModelId,
                    payloadSha256 = preview.Prepared.Payload.PayloadSha256,
                    promptUtf8Bytes = preview.Prepared.Payload.PromptUtf8Bytes,
                    canonicalWirePreview = preview.Prepared.Payload.CanonicalWirePreview,
                    telemetryEvents = telemetryCount
                };
                string previewJson = JsonSerializer.Serialize(previewPayload, PrettyJson);
                if (asJson)
                    await output.WriteLineAsync(previewJson);
                else
                {
                    await output.WriteLineAsync($"BYOK AI-04 Preview (zero network calls) | PayloadSha256: {preview.Prepared.Payload.PayloadSha256}");
                    await output.WriteLineAsync(WaterText(brief));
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
            briefFlags.ReadWater(briefFlags.RawUserPrompt, strategy.Brief);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(briefPath)) briefFlags.ReadWords();
            var brief = await ResolveBriefAsync(briefPath, briefFlags, cancellation);
            var strategist = new OfflineWingStrategist(new CatalogEnvelopeEvaluator());
            strategy = strategist.Strategize(brief, candidates, stations, seed, cancellation);
        }

        await briefFlags.WriteTemperatureNoticeAsync(output, asJson);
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
            LaminateId: laminateId)
        {
            // A person who gives words gets the wing of the words as in the Studio, with what it cannot do named. Flags alone are screened as before.
            OfferWithUnmetSpeed = !string.IsNullOrWhiteSpace(strategy.Brief.RawUserPrompt)
        };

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

    private static async Task<int> RunCouncilAsync(string[] args, TextWriter output,
        IMultiModelRigorCouncil? council, ICredentialStore? credentials, TextWriter progress, TextReader? commands, CancellationToken ct)
    {
        if (AssistantVerb.ContainsApiKeyArg(args))
            throw new ContractError(AssistantVerb.KeyArgvCode, "Use the OS credential manager.");

        string? briefPath = null, preset = null, seatList = null, coordinator = null, confirm = null;
        string? storeDir = null, outPath = null, outDir = null;
        bool json = false, structuredOnly = false;
        decimal? stopAt = null, stopAtTotal = null;
        int seed = 42;
        var flags = new BriefFlagAccumulator();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i++)
        {
            string flag = args[i];
            if (!seen.Add(flag)) throw new ContractError("WING-COUNCIL-USAGE", "Duplicate option.");
            switch (flag)
            {
                case "--json": json = true; break;
                case "--structured-only": structuredOnly = true; break;
                case "--brief": briefPath = NextArg(args, ref i, flag); break;
                case "--preset": preset = NextArg(args, ref i, flag); break;
                case "--seats": seatList = NextArg(args, ref i, flag); break;
                case "--coordinator": coordinator = NextArg(args, ref i, flag); break;
                case "--seed": seed = ParseIntArg(NextArg(args, ref i, flag), flag, int.MinValue, int.MaxValue, "WING-BRIEF-INVALID"); break;
                case "--confirm-packet-blake3": confirm = NextArg(args, ref i, flag); break;
                case "--stop-at-dollars":
                case "--stop-at-total-dollars":
                    decimal most = decimal.TryParse(NextArg(args, ref i, flag), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal typed) && typed > 0
                        ? typed : throw new ContractError("WING-COUNCIL-USAGE", $"{flag} takes a number above 0, such as 25.");
                    if (flag == "--stop-at-dollars") stopAt = most;
                    else stopAtTotal = most;
                    break;
                case "--store": storeDir = NextArg(args, ref i, flag); break;
                case "--out": outPath = NextArg(args, ref i, flag); break;
                case "--out-dir": outDir = NextArg(args, ref i, flag); break;
                default:
                    if (!flags.TryConsume(flag, args, ref i)) throw new ContractError("WING-COUNCIL-USAGE", "Unknown option.");
                    break;
            }
        }
        bool speedsOfPreset = preset != null && flags.SpeedsRaw is null;
        if (preset != null)
        {
            if (briefPath != null || flags.Discipline != null)
                throw new ContractError("WING-BRIEF-INVALID", "Choose one of --preset, --discipline or --brief.");
            flags.Discipline = preset;
            var defaults = DisciplinePresets.ResolvePurpose(preset).Preset;
            flags.SpeedsRaw ??= FormattableString.Invariant($"{defaults.CruiseMinKnots},{defaults.CruiseMaxKnots}");
        }
        var brief = await ResolveBriefAsync(briefPath, flags, ct);
        // The speeds of a preset are nobody's words, so nothing says "you state" of them.
        if (speedsOfPreset) brief = brief with { StatedSpeedsKn = [] };
        await flags.WriteTemperatureNoticeAsync(output, json);
        var store = new AssistantSettingsStore(CouncilPath(storeDir ?? AssistantVerb.DefaultStoreDirectory()));
        if (HasReparsePointInPath(store.AssistantDirectory))
            throw new ContractError("DOC-IO", "Linked assistant directories are refused.");
        var loaded = await store.LoadSettingsAsync(ct);
        if (loaded.NeverWrite) throw new ContractError(loaded.Codes.FirstOrDefault() ?? "ASSISTANT-SETTINGS");
        var settings = loaded.Settings;
        var roster = seatList?.Split(',').Select(AssistantVerb.ParseProvider).ToArray() ?? settings.CouncilRoster;
        var leader = coordinator == null ? settings.CoordinatorProvider : AssistantVerb.ParseProvider(coordinator);
        if (roster.Count is < 2 or > 4 || roster.Distinct().Count() != roster.Count ||
            leader == null || !roster.Contains(leader.Value))
            throw new ContractError("WING-COUNCIL-ROSTER-INVALID", "Select two to four distinct seats and a coordinator among them.");

        var credStore = credentials ?? new OsCredentialStore();
        var seats = new List<CouncilSeatSpec>();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        foreach (var kind in roster)
        {
            if (!credStore.HasKey(kind)) continue;
            int used = await store.CountOrRefuseAsync(kind, today, ct);
            try { seats.Add(CouncilSeatSpec.Resolve(settings, kind, used)); }
            catch (ContractError) { continue; }
        }
        if (seats.Count < 2)
            throw new ContractError("WING-COUNCIL-BELOW-QUORUM", "At least two enabled, evaluated frontier providers with saved keys are required.");
        var effectiveLeader = seats.Any(s => s.ProviderKind == leader.Value) ? leader.Value : seats[0].ProviderKind;

        using var transport = council == null ? new ByokLlmTransport() : null;
        council ??= ResolveCouncil(new AssistantService(credStore, store, transport!), store);
        var consent = await council.PreviewAsync(brief, seats, effectiveLeader, seed, CouncilModes.For(brief, structuredOnly), ct);
        if (stopAtTotal is { } total)
        {
            decimal left = total - consent.Earlier.Total;
            if (left <= 0)
                throw new ContractError("WING-COUNCIL-STOP-TOO-LOW", $"Earlier runs used {CouncilModelTable.Dollars(consent.Earlier.Total)} of {CouncilModelTable.Dollars(total)}. Nothing is left for another.");
            stopAt = Math.Min(stopAt ?? left, left);
        }
        consent = consent with { StopAtDollars = stopAt, StopAtTotalDollars = stopAtTotal };
        if (CouncilModelTable.StopProblem(consent, Encoding.UTF8.GetByteCount(consent.Packet.CanonicalText)) is { } problem)
            throw new ContractError(problem.Code, problem.Reason);
        if (consent.Packet.PacketBlake3.Length != 64 || !consent.Packet.PacketBlake3.All(Uri.IsHexDigit))
            throw new ContractError("WING-COUNCIL-STALE-PACKET", "Invalid preview packet hash.");
        if (confirm == null)
        {
            BindPreview(store, consent, today, consume: false);
            await WriteConsentAsync(output, consent, brief, json);
            return 0;
        }
        if (confirm != consent.Packet.PacketBlake3)
            throw new ContractError("WING-COUNCIL-STALE-PACKET", "Packet hash differs. Preview again.");
        if (outPath != null)
        {
            var (fullPath, _) = ValidateOutputPath(outPath);
            if (fullPath.StartsWith(store.AssistantDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new ContractError("DOC-IO", "Export outside the private assistant directory.");
        }
        if (outDir != null && (HasReparsePointInPath(CouncilPath(outDir)) || File.Exists(outDir)))
            throw new ContractError("DOC-IO", "Unsafe output directory.");

        ct.ThrowIfCancellationRequested();
        BindPreview(store, consent, today, consume: true);
        string stages = outPath != null ? Path.ChangeExtension(CouncilPath(outPath), null) + ".stage-"
            : Path.Combine(outDir != null ? CouncilPath(outDir) : Path.Combine(store.AssistantDirectory, "council-runs",
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)), "council.stage-");
        var report = await WatchAsync(council, consent with { Accepted = true },
            new CouncilConsole(progress, council as ISkippableRigorCouncil, consent, stage => stages + stage + ".json"), commands, ct);
        // The engine seals completed facts even on cancellation. Finish exporting that evidence.
        byte[] bytes = report.ToJsonBytes();
        if (bytes.Length > MaxJsonBytes) throw new ContractError("DOC-IO", "Report exceeds the 4 MiB limit.");
        string wire = Encoding.UTF8.GetString(bytes);
        if (outPath != null) await WriteAtomicUtf8Async(outPath, wire, CancellationToken.None);
        if (outDir != null)
            await WriteFoilArtifactsAsync(outDir, report.Candidates.Select(c =>
                (c.Slug ?? throw new ContractError("WING-ARTIFACT-INVALID"), c.FoilDslBase64Chunks, c.SourceBlake3, c.SurfaceHash)), CancellationToken.None);
        if (json) await output.WriteLineAsync(wire);
        else
        {
            await output.WriteLineAsync(WaterText(brief));
            await ExplainCouncilAsync(output, report, null, false, brief.RawUserPrompt);
        }
        return Field(report.Facts.LastOrDefault(f => f.Kind == "terminal"), "outcome") switch
        {
            "Cancelled" or "cancelled" => 130,
            "StoppedByRefusal" or "refused" or "SourceFailed" or "SourcePartial" => 2,
            _ => 0
        };
    }

    private static readonly TimeSpan WaitingLineEvery = TimeSpan.FromSeconds(15);

    private static async Task<WingCouncilReport> WatchAsync(IMultiModelRigorCouncil council, CouncilBatchConsent accepted,
        CouncilConsole console, TextReader? commands, CancellationToken ct)
    {
        // A blocked console read ends with the process. Nothing waits for it.
        if (council is ISkippableRigorCouncil) _ = Task.Run(() => console.Listen(commands ?? Console.In), CancellationToken.None);
        await using var ticks = new Timer(_ => console.Tick(), null, WaitingLineEvery, WaitingLineEvery);
        return await council.RunAsync(accepted, console, ct);
    }

    private static string CouncilPath(string path)
    {
        try { return Path.GetFullPath(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ContractError("DOC-IO", "Invalid council path.");
        }
    }

    // The Analysis engine ships independently. Match its required services by type and
    // leave optional measurement and policy dependencies at their declared defaults.
    private static IMultiModelRigorCouncil ResolveCouncil(AssistantService service, AssistantSettingsStore store)
    {
        var type = typeof(OfflineWingStrategist).Assembly.GetType("CfdWorkbench.Analysis.WingDesign.MultiModelRigorCouncil");
        if (type != null && typeof(IMultiModelRigorCouncil).IsAssignableFrom(type))
        {
            foreach (var ctor in type.GetConstructors())
            {
                var parameters = ctor.GetParameters();
                if (parameters.Length < 2 || parameters[0].ParameterType != typeof(AssistantService) ||
                    !parameters[1].ParameterType.IsInstanceOfType(store) ||
                    parameters.Skip(2).Any(p => !p.HasDefaultValue && p.ParameterType != typeof(CatalogEnvelopeEvaluator))) continue;
                object?[] values = [service, store, .. parameters.Skip(2).Select(p =>
                    p.ParameterType == typeof(CatalogEnvelopeEvaluator) ? new CatalogEnvelopeEvaluator() : p.DefaultValue)];
                try { return (IMultiModelRigorCouncil)ctor.Invoke(values); }
                catch (TargetInvocationException) { break; }
            }
        }
        throw new ContractError("WING-COUNCIL-UNAVAILABLE", "This build has no compatible council engine.");
    }

    // One outstanding preview per store. Packet identity alone does not cover changes
    // to the coordinator, origin, receipt, caps or templates. Store only the two digests.
    private static void BindPreview(AssistantSettingsStore store, CouncilBatchConsent consent, DateOnly day, bool consume)
    {
        string path = Path.Combine(store.AssistantDirectory, "council-preview.sha256");
        if (HasReparsePointInPath(path)) throw new ContractError("DOC-IO", "Linked preview files are refused.");
        var terms = new
        {
            day, consent.Packet.PacketBlake3, consent.Packet.BriefBlake3, consent.Packet.Seed,
            consent.Seats, consent.CoordinatorProvider, consent.MaxLogicalCalls, consent.MaxPhysicalRequests, consent.Mode, consent.StopAtDollars, consent.StopAtTotalDollars,
            templates = consent.TemplateVersions.OrderBy(t => t.Key, StringComparer.Ordinal)
        };
        byte[] packet = Convert.FromHexString(consent.Packet.PacketBlake3);
        byte[] fingerprint = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(terms));
        const string mismatch = "WING-COUNCIL-CONSENT-MISMATCH";
        if (consume && !File.Exists(path)) throw new ContractError(mismatch, "Preview first.");
        using var file = new FileStream(path, consume ? FileMode.Open : FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        bool matches = false, conflict = false;
        if (file.Length == packet.Length + fingerprint.Length)
        {
            Span<byte> pending = stackalloc byte[packet.Length + fingerprint.Length];
            file.ReadExactly(pending);
            bool samePacket = pending[..packet.Length].SequenceEqual(packet);
            matches = samePacket && pending[packet.Length..].SequenceEqual(fingerprint);
            conflict = samePacket && !matches;
        }
        // A hash shared by two different previews cannot select which terms the user saw.
        // Invalidate both under the same lock before returning the refusal.
        file.SetLength(0);
        if (!consume && !conflict)
        {
            file.Write(packet);
            file.Write(fingerprint);
        }
        file.Flush(flushToDisk: true);
        if (conflict || (consume && !matches))
            throw new ContractError(mismatch, "No unique matching consent. Preview again.");
    }

    // Prefix every line and escape terminal controls so quotations cannot impersonate an application result.
    private static string Quote(string value) => string.Join("\n", value.ReplaceLineEndings("\n").Split('\n')
        .Select(line => "> " + new string(line.Select(c => char.IsControl(c) ? ' ' : c).ToArray())));

    private static async Task WriteConsentAsync(TextWriter output, CouncilBatchConsent consent, WingDesignBrief brief, bool json)
    {
        string? typed = brief.RawUserPrompt;
        string? words = CouncilDesignReview.OutgoingWords(consent);
        bool edited = words != null && words != typed;
        IReadOnlyList<string> disclosures = CouncilDesignReview.ShapeNotHeld(brief, consent.Mode) is { } shape
            ? [CouncilDesignReview.ShapeNotHeldLine(shape) + " wing strategize and then wing goal-seek give you your shape, without a model.", .. CouncilDesignReview.Disclosures(consent)]
            : CouncilDesignReview.Disclosures(consent);
        if (WingHeightRequest.ReadingOf(words ?? typed) is { } heights) disclosures = [heights, .. disclosures];
        int packetUtf8Bytes = Encoding.UTF8.GetByteCount(consent.Packet.CanonicalText);
        var costs = CouncilModelTable.Estimate(consent, packetUtf8Bytes);
        var costLines = CouncilDesignReview.CostLines(consent);
        var seats = consent.Seats.Select(s => new
        {
            providerKind = s.ProviderKind.ToString(), s.EndpointOrigin, frontierModelId = s.ModelId.Value,
            evalThresholdsVersion = AssistantEvalSuite.EvalThresholdsVersion, s.ReceiptId, s.EvaluatedAtUtc, s.DailyRequestCap, s.DailyUsedUtc,
            dailyHeadroom = Math.Max(0, s.DailyRequestCap - s.DailyUsedUtc),
            outputTokensPerReply = s.PerRequestMaxTokens == CouncilModelTable.NotSent ? (int?)null : s.PerRequestMaxTokens,
            cost = costs.First(c => c.ProviderKind == s.ProviderKind)
        }).ToArray();
        if (json)
        {
            await Cli.WriteAsync(output, new
            {
                schemaVersion = 1, consentRequired = true, consent.ConsentId, consent.Packet.PacketBlake3, consent.Packet.Seed,
                brief.Water, brief.WaterKindDefaulted, brief.WaterTemperatureDefaulted,
                mode = consent.Mode.Wire(), outgoingWords = words, privacyEditsApplied = edited, disclosures, packetUtf8Bytes, seats, coordinatorProvider = consent.CoordinatorProvider.ToString(), consent.TemplateVersions,
                consent.LikelyCalls, consent.MaxLogicalCalls, consent.MaxPhysicalRequests, pricesReadOn = CouncilModelTable.ReadOn,
                consent.StopAtDollars, costLines
            });
            return;
        }
        foreach (string line in costLines) await output.WriteLineAsync(line);
        if (consent.StopAtDollars == null) await output.WriteLineAsync("To set a money stop, preview again with --stop-at-dollars <n>.");
        await output.WriteLineAsync($"Council preview · coordinator {consent.CoordinatorProvider} · seed {consent.Packet.Seed}");
        await output.WriteLineAsync(WaterText(brief));
        await output.WriteLineAsync(CouncilDesignReview.ModeLine(consent.Mode, typed));
        if (words != null)
        {
            await output.WriteLineAsync(edited ? "Privacy edits applied. Review your outgoing words." : "Your words to each model");
            await output.WriteLineAsync(Quote(words));
        }
        foreach (string line in disclosures) await output.WriteLineAsync(line);
        foreach (var s in seats)
            await output.WriteLineAsync($"{s.providerKind} · {s.EndpointOrigin} · {s.frontierModelId} · eval v{AssistantEvalSuite.EvalThresholdsVersion} {s.EvaluatedAtUtc:O} · UTC {s.DailyUsedUtc}/{s.DailyRequestCap} ({s.dailyHeadroom} left) · {(s.outputTokensPerReply is { } most ? string.Create(CultureInfo.InvariantCulture, $"up to {most:N0} output tokens a reply, thinking included") : "no output limit is sent")} · {CouncilModelTable.Text(s.cost)}");
        await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
            $"The design packet is {packetUtf8Bytes:N0} bytes. Later stages also send the designs, findings and results of earlier stages, so their requests are larger. The app sets no size limit."));
        await output.WriteLineAsync("Templates: " + string.Join(", ", consent.TemplateVersions.Select(t => $"{t.Key} {t.Value}")));
        await output.WriteLineAsync($"No requests sent. Confirm with --confirm-packet-blake3 {consent.Packet.PacketBlake3}" +
            (consent.StopAtDollars is { } stop ? string.Create(CultureInfo.InvariantCulture, $" --stop-at-dollars {stop}") : "") +
            (consent.StopAtTotalDollars is { } all ? string.Create(CultureInfo.InvariantCulture, $" --stop-at-total-dollars {all}") : ""));
    }

    private static string? Field(CouncilFact? fact, string key) =>
        fact != null && fact.Data.ValueKind == JsonValueKind.Object && fact.Data.TryGetProperty(key, out var value)
            && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? Number(CouncilFact fact, string key) =>
        fact.Data.ValueKind == JsonValueKind.Object && fact.Data.TryGetProperty(key, out var value)
            && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : null;

    private static async Task ExplainCouncilAsync(TextWriter output, WingCouncilReport report, string? slug, bool json, string? words = null)
    {
        var terminal = report.Facts.LastOrDefault(f => f.Kind == "terminal");
        string? pick = Field(terminal, "pick"), runnerUp = Field(terminal, "runnerUp");
        string? outcome = Field(terminal, "outcome"), stopCode = Field(terminal, "stopCode");
        var seats = report.Seats.ToDictionary(s => s.SeatId);
        var candidates = FilterCandidates(report.Candidates, c => c.Slug ?? c.CandidateId, slug)
            .Select(c => new
            {
                key = $"g{c.Generation}:{c.CandidateId}", c.Slug, c.ParentId, c.Authors,
                providers = c.Authors.Select(id => seats[id].ProviderKind).ToArray(), c.SourceBlake3, c.SurfaceHash
            }).ToArray();
        var stages = report.Facts.Select(f => f.Stage).Distinct().ToArray();
        var modelAnswers = CouncilDesignReview.Read(report);
        var decisions = report.Facts.Where(f => f.Kind is "finding" or "adjudication" or "repair" or "repair-check"
            or "repair-none" or "repair-failed" or "repair-conflict" or "lean-skip" or "disposition" or "provider-size-refusal").ToArray();
        if (json)
        {
            await Cli.WriteAsync(output, new
            {
                schemaVersion = 1, artifactKind = "wing-explain", sourceArtifactKind = report.ArtifactKind,
                report.RunId, report.PacketBlake3, report.Seed, report.Seats, candidates, stages, decisions,
                modelAnswers, events = CouncilDesignReview.Events(report), mode = report.RecordedMode()?.Wire() ?? "not recorded",
                outcome, stopCode, pick, runnerUp, verificationStatus = WingReportModels.Unverified3dRansStatus
            });
            return;
        }
        if (string.Equals(outcome, "Converged", StringComparison.OrdinalIgnoreCase)) outcome = "completed";
        await output.WriteLineAsync($"Council · {outcome ?? "outcome not recorded"} {stopCode}");
        await output.WriteLineAsync(CouncilDesignReview.ModeText(report.RecordedMode()));
        if (CouncilDesignReview.StatusText(report) is { } status) await output.WriteLineAsync(status);
        foreach (string line in CouncilDesignReview.Events(report)) await output.WriteLineAsync(line);
        if (CouncilModelTable.MeasuredText(report.Facts) is { } measured) await output.WriteLineAsync(measured);
        foreach (var seat in report.Seats)
            await output.WriteLineAsync($"{seat.SeatId} · {seat.ProviderKind} · {seat.ModelId}{(seat.Coordinator ? " (coordinator)" : "")}");
        foreach (var c in candidates)
            await output.WriteLineAsync($"{c.key} ({c.Slug}) by {string.Join(", ", c.providers)}");
        foreach (var wing in report.Candidates.Where(c => candidates.Any(shown => shown.SourceBlake3 == c.SourceBlake3)))
            if (WingHeightCheck.Line(words, WingReportModels.DecodeChunks(wing.FoilDslBase64Chunks)) is { } heights) await output.WriteLineAsync($"{wing.Slug}: {heights}");
        string[] names = ["open", "collaborate", "disconfirm", "converge"];
        for (int i = 0; i < names.Length; i++)
        {
            string stage = names[i];
            string state = stage == "collaborate" && decisions.Any(d => d.Kind == "lean-skip") ? "skipped" :
                stages.Contains(stage) ? "recorded" : "not recorded";
            await output.WriteLineAsync($"Stage {i + 1} · {stage} · {state}");
        }
        foreach (var f in decisions)
        {
            string? detail = f.Kind switch
            {
                "finding" => $"Finding {Field(f, "finding")} · {Field(f, "candidate")} · {Field(f, "effective")} · {Field(f, "dimension")}",
                "adjudication" => $"Veto {Field(f, "finding")} · {Field(f, "verdict")} {Field(f, "refusal")}",
                "repair" => $"Repair {Field(f, "candidate")} → {Field(f, "child")} {Field(f, "op")}",
                "repair-check" => $"Repair check {Field(f, "finding")} · {Field(f, "child")} · {Field(f, "verdict")}",
                "repair-none" or "repair-failed" or "repair-conflict" => $"Repair {Field(f, "candidate")} · {f.Kind} {Field(f, "code")}",
                "provider-size-refusal" => string.Create(CultureInfo.InvariantCulture,
                    $"{Field(f, "provider")} refused the request as too large for {Field(f, "modelId")} (HTTP {Number(f, "httpStatus")?.ToString(CultureInfo.InvariantCulture) ?? "Not recorded"}) at stage {f.Stage}. ") +
                    (Number(f, "promptUtf8Bytes") is { } size ? string.Create(CultureInfo.InvariantCulture, $"The prompt was {size:N0} bytes.") : "Prompt size: Not recorded."),
                "disposition" when Field(f, "disposition") == "ruled-out" => $"Ruled out · {Field(f, "candidate")}",
                _ => null
            };
            if (detail != null) await output.WriteLineAsync(detail);
        }
        foreach (var response in modelAnswers)
        {
            await output.WriteLineAsync($"Model answer · {response.Stage} · {response.Provider} · {response.Model}");
            await output.WriteLineAsync(Quote(response.Answer));
            if (response.FoilDsl.Length > 0) await output.WriteLineAsync(Quote(response.FoilDsl));
            await output.WriteLineAsync("Workbench assessment · " + response.AssessmentText);
            if (response.FoilDsl.Length > 0 && WingHeightCheck.Line(words, Encoding.UTF8.GetBytes(response.FoilDsl)) is { } heights) await output.WriteLineAsync(heights);
        }
        await output.WriteLineAsync($"Council pick: {pick ?? "none"} · Runner-up: {runnerUp ?? "none"}");
        await output.WriteLineAsync($"{WingReportModels.Unverified3dRansStatus} · Screening only. No 3D RANS verification.");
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
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out var svEl) || svEl.ValueKind != JsonValueKind.Number || !svEl.TryGetInt32(out int version) ||
            version != WingReportModels.CurrentSchemaVersion && !(version is WingReportModels.UnmetSpeedSchemaVersion or WingReportModels.TipStripsSchemaVersion && root.TryGetProperty("artifactKind", out var of) && of.ValueKind == JsonValueKind.String && of.GetString() == WingReportModels.GoalSeekArtifactKind))
            throw new ContractError("WING-ARTIFACT-INVALID", "Artifact schemaVersion must be 1, 2 for a goal-seek report with an unmet speed or a missing drag, or 3 for one with tip strips that are not judged.");
        if (!root.TryGetProperty("artifactKind", out var kindEl) || kindEl.ValueKind != JsonValueKind.String)
            throw new ContractError("WING-ARTIFACT-INVALID", "Artifact must declare artifactKind.");

        string kind = kindEl.GetString() ?? "";
        string rawText = root.GetRawText();

        if (kind == "wing-council")
        {
            var report = WingCouncilReport.Read(Encoding.UTF8.GetBytes(rawText));
            await ExplainCouncilAsync(output, report, candidateSlug, asJson);
            return 0;
        }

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
                strategy.Brief.Water, strategy.Brief.WaterKindDefaulted, strategy.Brief.WaterTemperatureDefaulted,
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
            var report = WingShapeSteps.Judged(DeserializeStrict<WingGoalSeekReport>(rawText));
            foreach (var c in report.Candidates)
                _ = WingReportModels.VerifyAndDecodeFoilDsl(c.FoilDslBase64Chunks, c.SourceBlake3, c.SurfaceHash);

            var filtered = FilterCandidates(report.Candidates, c => c.CandidateSlug, candidateSlug);
            var explanation = new
            {
                schemaVersion = WingReportModels.CurrentSchemaVersion,
                artifactKind = "wing-explain",
                sourceArtifactKind = report.ArtifactKind,
                verificationStatus = report.VerificationStatus,
                report.Brief.Water, report.Brief.WaterKindDefaulted, report.Brief.WaterTemperatureDefaulted,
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
                    speedNotes = c.SpeedNotes?.Select(n => UnmetLine(n, c.DragSpeedsKn)),
                    tipStrips = c.TipStrips is { } tips ? TipLine(tips) : null,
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
        CancellationToken cancellation, string? strategyPrompt = null)
    {
        if (!string.IsNullOrWhiteSpace(briefPath))
        {
            if (briefFlags.HasAnyFlag)
                throw new ContractError("WING-BRIEF-INVALID", "Specify either --brief <file.json> or brief flags, not both.");
            using var doc = await ReadBoundedJsonAsync(briefPath, cancellation);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out var sv) || sv.ValueKind != JsonValueKind.Number || !sv.TryGetInt32(out int version) || version != WingReportModels.CurrentSchemaVersion ||
                !root.TryGetProperty("artifactKind", out var ak) || ak.ValueKind != JsonValueKind.String || ak.GetString() != WingReportModels.BriefArtifactKind)
            {
                throw new ContractError("WING-ARTIFACT-INVALID", "Input file is not a valid v1 wing-brief artifact.");
            }
            var loadedBrief = DeserializeStrict<WingDesignBrief>(root.GetRawText());
            briefFlags.ReadWater(strategyPrompt ?? briefFlags.RawUserPrompt, loadedBrief);
            return BriefFlagAccumulator.WithItsWords(!string.IsNullOrWhiteSpace(briefFlags.RawUserPrompt)
                ? loadedBrief with { RawUserPrompt = briefFlags.RawUserPrompt }
                : loadedBrief);
        }

        briefFlags.ReadWater(strategyPrompt ?? briefFlags.RawUserPrompt);
        return briefFlags.CompileBrief();
    }

    private static async Task<WingStrategyReport> ReadAndVerifyStrategyAsync(string path, CancellationToken cancellation)
    {
        using var doc = await ReadBoundedJsonAsync(path, cancellation);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out var sv) || sv.ValueKind != JsonValueKind.Number || !sv.TryGetInt32(out int version) || version != WingReportModels.CurrentSchemaVersion ||
            !root.TryGetProperty("artifactKind", out var ak) || ak.ValueKind != JsonValueKind.String || ak.GetString() != WingReportModels.StrategyArtifactKind)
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

    private static string WaterText(WingDesignBrief brief)
    {
        string defaults = (brief.WaterKindDefaulted, brief.WaterTemperatureDefaulted) switch
        {
            (true, true) => " (default)",
            (true, false) => " (default kind)",
            (false, true) => " (default temperature)",
            (false, false) => "",
            _ => " (not recorded whether you stated it)"
        };
        string conversion = brief.WaterTemperatureConvertedFrom is { } original &&
            System.Text.RegularExpressions.Regex.IsMatch(original, @"\A[0-9]+(?:\.[0-9]+)? [FK]\z") ? $" (converted from {original})" : "";
        return FormattableString.Invariant($"ITTC {(brief.Water.SalinityGPerKg == 0 ? "fresh" : "salt")} water at {brief.Water.TemperatureC:R} C{conversion}{defaults}");
    }

    private static async Task WriteHumanBriefAsync(TextWriter output, WingDesignBrief brief)
    {
        await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
            $"WING BRIEF | {brief.Discipline} | {WaterText(brief)} | Load {brief.LoadN:0.0} N | Depth {brief.DepthM:0.00} m"));
        await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
            $"Planform: span {brief.MaxSpanM:0.00} m, area {brief.TargetAreaM2 * 1e4:0} cm2, AR {brief.AspectRatio:0.00}, c_root {brief.EstimatedRootChordM * 1e3:0.0} mm, c_tip {brief.EstimatedTipChordM * 1e3:0.0} mm"));
        if (WingHeightRequest.ReadingOf(brief.RawUserPrompt) is { } heights) await output.WriteLineAsync(heights);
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
        await output.WriteLineAsync($"WING STRATEGY | {report.Brief.Discipline} | {WaterText(report.Brief)} | Mode: {report.StrategistMode} ({report.StrategistTier}) | Seed: {report.Seed}");
        if (report.FallbackDisclosed)
            await output.WriteLineAsync($"Offline fallback disclosed: {report.FallbackReason}");
        if (WingHeightRequest.ReadingOf(report.Brief.RawUserPrompt) is { } heights) await output.WriteLineAsync(heights);
        foreach (var c in report.Candidates)
        {
            string stations = string.Join(" / ", c.Stations.Select(s => $"{s.StationLabel}:{s.ProfileId}"));
            await output.WriteLineAsync($"  [{c.CandidateSlug}] {c.ArchetypeTitle} | {c.PlanformOutline} / {WingReportModels.ArchName(c.ArchFamily)} ({c.ArchAngleDeg:0.#} deg) | {stations}");
            await output.WriteLineAsync($"    Summary: {c.DesignSummary}");
        }
    }

    private static async Task WriteHumanGoalSeekAsync(TextWriter output, WingGoalSeekReport report)
    {
        await output.WriteLineAsync($"WING GOAL-SEEK | {report.Brief.Discipline} | {WaterText(report.Brief)} | Seed: {report.Seed} | Status: {report.VerificationStatus}");
        if (WingHeightRequest.ReadingOf(report.Brief.RawUserPrompt) is { } heights) await output.WriteLineAsync(heights);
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
        foreach (var c in report.Candidates)
        {
            await output.WriteLineAsync($"{c.ArchetypeTitle} ({c.CandidateSlug}){(c is { Feasible: true, TakesPartInTheOrder: false } ? ", not ranked" : "")}");
            await WriteWingLinesAsync(output, c, report.Brief.StatedLimits, report.Brief.RawUserPrompt);
        }
        await output.WriteLineAsync("Each wing is a recipe for your brief, measured. Workbench did not search for a better one.");
        await output.WriteLineAsync("Note: Low-order Tier-2 screening output (Tier2UnverifiedFor3dRans) — 3D RANS verification required.");
    }

    private static async Task WriteHumanExplainStrategyAsync(TextWriter output, WingStrategyReport strategy, IReadOnlyList<WingStrategyCandidateRecord> candidates)
    {
        await output.WriteLineAsync($"EXPLAIN WING STRATEGY | {strategy.Brief.Discipline} | {WaterText(strategy.Brief)} | Mode: {strategy.StrategistMode} | Rulebook: {strategy.RulebookVersion}");
        foreach (var c in candidates)
        {
            await output.WriteLineAsync($"Candidate: {c.ArchetypeTitle} ({c.CandidateSlug})");
            await output.WriteLineAsync($"  Stations: {string.Join(", ", c.Stations.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.StationLabel}={s.ProfileId} ({s.ThicknessRatio * 100:0.0}%)")))}");
            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
                $"  Geometry: {c.PlanformOutline}, {WingReportModels.ArchName(c.ArchFamily)} {c.ArchAngleDeg:0.#} deg, sweep {c.SweepQuarterChordDeg:0.#} deg, washout {c.WashoutDeg:0.#} deg ({c.ManufacturingProvenance})"));
            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"  Trailing edge: drawn sharp; {c.TeThicknessMm:0.00} mm is declared, not modelled."));
            await output.WriteLineAsync($"  Rationale: {c.DesignSummary}");
            foreach (var r in c.RuleCitations)
                await output.WriteLineAsync($"  Principle: {r.Title} [{r.Confidence}] — {r.Rationale}");
        }
        await output.WriteLineAsync("Next step: run cfd-workbench wing goal-seek and verify leading candidates with 3D RANS.");
    }

    /// <summary>What the Studio says of the same speed (COPY-2334 to COPY-2336).</summary>
    private static string UnmetLine(WingSpeedNote note, IReadOnlyList<double>? dragSpeeds) => note.State switch
    {
        WingSpeedState.NotMet => string.Create(CultureInfo.InvariantCulture, $"The stated {note.SpeedKn:0.##} kn is not met: it needs a lift coefficient of {note.NeededCl:0.00}, and this wing gives {note.GivenCl:0.00} at 10 degrees."),
        WingSpeedState.LowestSteady => string.Create(CultureInfo.InvariantCulture, $"The lift method trims this wing from {note.SpeedKn:0.##} kn, at 10 degrees. Stall is not modelled; the real lowest speed may be higher.") + (note.BeyondMethod ? " The pressure screen is not passed there. The wing is beyond the lift method, so it is a screen, not a prediction." : ""),
        WingSpeedState.Added => string.Create(CultureInfo.InvariantCulture, $"{note.SpeedKn:0.##} kn is added by Workbench."),
        WingSpeedState.NoDragBelowData => string.Create(CultureInfo.InvariantCulture, $"No drag at {note.SpeedKn:0.##} kn: the outer {100 * note.SlowTip!.SpanShare:0.#} % of the half span is below Reynolds 50,000 there, where the checked section data begins.") + (note.SlowTip.LiftStands ? string.Create(CultureInfo.InvariantCulture, $" At {note.SpeedKn:0.##} kn the lift method counts the tip's lift in full. Below Reynolds 50,000 a real tip may lift less and stall early.") : $" The lowest speed is not assessed: {note.SlowTip.WhyNotAssessed}."),
        WingSpeedState.NoDragBeyondMethod => string.Create(CultureInfo.InvariantCulture, $"Drag at {note.SpeedKn:0.##} kn is not assessed: part of the wing is beyond the lift method at this speed."),
        _ => string.Create(CultureInfo.InvariantCulture, $"No drag at {note.SpeedKn:0.##} kn: the wing passes Reynolds 1,000,000 there, where the checked section data ends. The mean drag is over {string.Join(" and ", (dragSpeeds ?? []).Select(v => v.ToString("0.##", CultureInfo.InvariantCulture)))} kn.")
    };

    /// <summary>What the Studio says of the same strips (COPY-2470).</summary>
    private static string TipLine(WingTipStrips tips) => string.Create(CultureInfo.InvariantCulture, $"Drag computed, tip strips not judged: {tips.Count} strips, {100 * tips.SpanShare:0.0} % of the span and {100 * tips.AreaShare:0.0} % of the area, are swept past 30 degrees. They hold up to {100 * tips.ProfileDragShare:0.0} % of the profile drag. Their lift and drag are in the totals as computed. A difference smaller than their drag decides nothing.");

    /// <summary>What a wing is and what it cannot do: its built size, each stated size that it misses, its gull, its speeds and its tip.</summary>
    private static async Task WriteWingLinesAsync(TextWriter output, WingGoalSeekCandidateResult c, IReadOnlyList<WingLimit>? limits, string? words)
    {
        foreach (string line in ShapeLines(c, words)) await output.WriteLineAsync("  " + line);
        foreach (var note in c.SpeedNotes ?? []) await output.WriteLineAsync("  " + UnmetLine(note, c.DragSpeedsKn));
        if (c.NoDragAtLowestStatedKn is { } lowest) await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"  Not ranked: no drag at {lowest:0.##} kn, the lowest speed you state."));
        if (c.LowestSpeed is { } own && c.SpeedNotes?.Any(n => n.SlowTip is { LiftStands: false }) != true)
        {
            await output.WriteLineAsync("  " + StudioVerdictWords.LowestSpeed(own.SpeedKn, new(own.LoadN, false)));
            if (c.SpeedNotes?.FirstOrDefault(n => n.State == WingSpeedState.LowestSteady) is { } added && WingLowestSpeed.BetweenWords(added.SpeedKn, own) is { } between) await output.WriteLineAsync("  " + between);
            if (WingLowestSpeed.TightWords(own, limits) is { } tight) await output.WriteLineAsync("  " + tight);
        }
        if (c.TipStrips is { } tips) await output.WriteLineAsync("  " + TipLine(tips));
    }

    private static IEnumerable<string> ShapeLines(WingGoalSeekCandidateResult c, string? words)
    {
        if (c.PlanformOutline == PlanformOutline.ShearedEllipse || c.ArchFamily is ArchFamily.CrestedGull or ArchFamily.StatedHeights) yield return "Your words chose this shape." + (c.TipStrips is null ? "" : " Not ranked: the drag of its very tip cannot be judged.");
        byte[] source = Convert.FromBase64String(string.Concat(c.FoilDslBase64Chunks));
        var size = WingEstimates.From(source, "recipe", 0);
        yield return string.Create(CultureInfo.InvariantCulture, $"Area {size.AreaSquareMeters * 1e4:0} cm2, span {size.OverallSpanMeters * 1000:0} mm, aspect ratio {size.AspectRatio:0.00}, root chord {size.RootChordMeters * 1000:0.0} mm, tip chord {size.TipChordBeforeRoundingMeters * 1000:0.0} mm ({100 * size.TipChordBeforeRoundingMeters / size.RootChordMeters:0.0} %)");
        if (WingArch.Of(source).Words(500 * size.SpanMeters) is { } height) yield return height;
        if (WingHeightCheck.Line(words, source) is { } asked) yield return asked;
        if (TipCornerState.Of(source) is { } corners && (corners.LeadingRadiusMeters > 0 || corners.TrailingRadiusMeters > 0))
            yield return string.Create(CultureInfo.InvariantCulture, $"Tip corners rounded by {1000 * (corners.LeadingRadiusMeters ?? 0):0.0} mm at the leading edge and {1000 * (corners.TrailingRadiusMeters ?? 0):0.0} mm at the trailing edge.");
        foreach (var way in c.GaveWay ?? [])
        {
            string relation = way.Relation switch { WingLimitRelation.Below => "under ", WingLimitRelation.AtMost => "at most ", WingLimitRelation.Above => "above ", WingLimitRelation.AtLeast => "at least ", _ => "about " };
            var (name, unit) = way.Kind switch { WingLimitKind.Span => ("span", " mm"), WingLimitKind.Area => ("area", " cm2"), WingLimitKind.RootChord => ("root chord", " mm"), WingLimitKind.TipChord => ("tip chord", " mm"),
                WingLimitKind.TipChordRatio => ("tip chord over root chord", " %"), _ => ("aspect ratio", "") };
            yield return string.Create(CultureInfo.InvariantCulture, $"{(way.Relation == WingLimitRelation.About || way.Wish ? "Gave way" : "Outside your constraints")}: {name} {way.Actual:0.##}{unit}, you asked for {relation}{way.Stated:0.##}{unit}.");
        }
    }

    private static async Task WriteHumanExplainGoalSeekAsync(TextWriter output, WingGoalSeekReport report, IReadOnlyList<WingGoalSeekCandidateResult> candidates)
    {
        await output.WriteLineAsync($"EXPLAIN WING GOAL-SEEK | {report.Brief.Discipline} | {WaterText(report.Brief)} | Status: {report.VerificationStatus} | Evaluations: {report.EvaluationsRun}");
        foreach (var c in candidates)
        {
            string rankLabel = c.ParetoRank.HasValue ? $"Pareto #{c.ParetoRank.Value}" : (c is { Feasible: true, TakesPartInTheOrder: false } ? "Not ranked" : c.RankedByEarlierRule ? "Ordered by the earlier rule" : c.Feasible ? "Dominated" : $"Infeasible ({c.RefusalCode})");
            await output.WriteLineAsync($"Candidate: {c.ArchetypeTitle} ({c.CandidateSlug}) [{rankLabel}]");
            await WriteWingLinesAsync(output, c, report.Brief.StatedLimits, report.Brief.RawUserPrompt);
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

    private static (string Path, string Folder) ValidateOutputPath(string path)
    {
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

        if (Directory.Exists(fullPath)) throw new ContractError("DOC-IO", "Expected an output file.");
        return (fullPath, folder);
    }

    internal static async Task WriteAtomicUtf8Async(string path, string utf8Text, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        var (fullPath, folder) = ValidateOutputPath(path);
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

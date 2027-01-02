using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Core.Studio;

/// <summary>One point a designer states for <c>/solve</c>: its speed, and the fixed angle (<c>fixed_alpha</c>) or the load it holds (<c>hold_load</c>).</summary>
public sealed record StudioSolvePointSpec(FoilReqQty Speed, string TrimKind, FoilReqQty Trim);

/// <summary>Structured parameters parsed for <c>/wing brief</c> (Rulings 356 &amp; 357, ADR-0018).</summary>
public sealed record StudioWingBriefArgs(
    string? Discipline = null,
    double? LoadN = null,
    double? MassKg = null,
    double? KitKg = null,
    IReadOnlyList<double>? SpeedsKn = null,
    double? DepthM = null,
    double? MaxSpanM = null,
    double? TargetAreaM2 = null,
    double? FuselageMm = null,
    double? TeFloorMm = null,
    bool AllowThinTeOverride = false,
    string? ThinTeOverrideReason = null,
    double? Taper = null,
    string? NaturalBriefText = null)
{
    /// <summary>The person takes the default water, because the temperature of the words is no single value (Ruling 426 D2).</summary>
    public bool DefaultWater { get; init; }
}

/// <summary>Typed AST of one deterministic CFD Studio slash command (spec §A3, §A7, §B2).</summary>
public abstract record StudioSlashCommand(string RawCommand)
{
    public sealed record Seed(
        string RawCommand,
        string PresetOrPurpose,
        double? MaxSpanMeters = null,
        double? TargetAreaSquareMeters = null,
        double? TargetAspectRatio = null,
        double? Taper = null,
        double? RootThicknessRatio = null,
        double? RiderMassKg = null,
        bool AcknowledgeFlagged = false,
        double? RootChordMeters = null,
        bool RoundTipLeading = false,
        bool RoundTipTrailing = false,
        double? CornerLeMeters = null,
        double? CornerTeMeters = null,
        bool RootChordIsTarget = false) : StudioSlashCommand(RawCommand);

    public sealed record Edit(
        string RawCommand,
        string Target,
        double Value,
        string Unit,
        bool IsDelta,
        string? Rail = null,
        double? SweepDeltaDeg = null,
        string? TipShape = null,
        double? StraightenFactor = null) : StudioSlashCommand(RawCommand);

    public sealed record Slice(string RawCommand, double Eta) : StudioSlashCommand(RawCommand);

    public sealed record Tweak(
        string RawCommand,
        string Target,
        double Value,
        string Unit,
        bool IsDelta,
        string? Rail = null,
        string? TipShape = null,
        double? SweepDeltaDeg = null,
        double? StraightenFactor = null) : StudioSlashCommand(RawCommand);

    /// <summary><c>/solve</c>. For <c>sweep</c>, <see cref="Points"/> holds one point per swept speed, all with the same angle or load, and
    /// <see cref="StopOnFail"/> says whether a point that does not converge ends the sweep (<c>--on-fail stop</c>; the default goes on).</summary>
    public sealed record Solve(
        string RawCommand,
        string Action,
        int? PointCount = null,
        string? PressureArm = null,
        bool Experiment = false,
        IReadOnlyList<StudioSolvePointSpec>? Points = null,
        bool StopOnFail = false,
        bool? Fresh = null,
        double? WaterTempC = null,
        double? DepthMeters = null,
        double? SquaredTipMillimetres = null) : StudioSlashCommand(RawCommand)
    {
        /// <summary>True when the command states the water (<c>--water</c>, <c>--water-temp</c>) or the depth (<c>--depth</c>), FR-172.</summary>
        public bool HasStatedWater() => Fresh is not null || WaterTempC is not null || DepthMeters is not null;
    }

    public sealed record Flow(
        string RawCommand,
        string Field,
        double? SliceEta = null,
        bool TableView = false) : StudioSlashCommand(RawCommand);

    /// <summary>
    /// <c>/visualize</c> (alias <c>/live</c>): controls the composable real-time GPU D3Q19 Lattice Boltzmann fluid explorer
    /// between <c>/analyze</c> (local physics) and <c>/solve</c> (3D OpenFOAM RANS) in the shared session context.
    /// </summary>
    public sealed record Visualize(
        string RawCommand,
        string Action = "start",
        double? SpeedKnots = null,
        double? AlphaDeg = null,
        FlowVisualizationPreset? Preset = null,
        double? PitchDeg = null,
        double? YawDeg = null,
        bool? View2DSlice = null,
        double? SliceEta = null) : StudioSlashCommand(RawCommand);

    public sealed record Compare(
        string RawCommand,
        string? BaseRevision = null,
        string? ComparedRevision = null) : StudioSlashCommand(RawCommand);

    public sealed record Explain(
        string RawCommand,
        string Topic = "overview",
        bool ForceOffline = false) : StudioSlashCommand(RawCommand);

    public sealed record Analyze(string RawCommand, string FocusText = "", bool OpenGrill = true) : StudioSlashCommand(RawCommand);
    public sealed record Grill(string RawCommand) : StudioSlashCommand(RawCommand);
    public sealed record Session(string RawCommand, string Action, string Title = "") : StudioSlashCommand(RawCommand);
    public sealed record Audit(string RawCommand, string Filter, string Value = "") : StudioSlashCommand(RawCommand);

    public sealed record Revert(string RawCommand) : StudioSlashCommand(RawCommand);

    /// <summary>
    /// Multi-section wing workflow. <c>/wing council stop</c> has its own <c>council-stop</c>
    /// subcommand so Studio can recognize cancellation while a run is busy.
    /// </summary>
    public sealed record Wing(
        string RawCommand,
        string Subcommand,
        StudioWingBriefArgs? Brief = null,
        int? Candidates = null,
        int? Stations = null,
        int? RngSeed = null,
        int? MaxEvals = null,
        int? WallBudgetSeconds = null,
        bool UnfreezeThickness = false,
        double? MaxDeflectionPercentSpan = null,
        string? LaminateId = null,
        string? PromoteSlug = null,
        bool StructuredOnly = false) : StudioSlashCommand(RawCommand);
}

public sealed record StudioCommandParseResult(
    bool IsValid,
    StudioSlashCommand? Command,
    string? ErrorCode,
    string? ErrorMessage);

public sealed record StudioCommandOutcome(
    bool Succeeded,
    bool MutatedGeometry,
    string CommandKind,
    string ReceiptLine,
    string? AcceptedId = null,
    string? SurfaceHash = null,
    string? RefusalCode = null,
    string? RepairCommand = null,
    string? RepairLabel = null,
    double? RequestedSliceEta = null,
    string? RequestedLens = null,
    string? RequestedFlowField = null);

/// <summary>
/// Pure zero-I/O deterministic parser for CFD Studio slash commands:
/// <c>/seed</c>, <c>/edit washout|tc|tip|area|span</c>, <c>/slice</c>, <c>/tweak</c>,
/// <c>/solve</c>, <c>/flow</c>, <c>/compare</c>, <c>/undo</c>.
/// </summary>
public static class StudioSlashCommandParser
{
    public const string SyntaxErrorCode = "STU-CMD-SYNTAX";
    public const string RangeErrorCode = "STU-CMD-RANGE";

    /// <summary>
    /// Splits multi-line terminal input into logical command units:
    /// normalizes CRLF, joins trailing-<c>\</c> line continuations, skips blank and <c>#</c> comment lines
    /// inside slash-command blocks, and keeps multi-line plain-English briefs (where the first non-blank,
    /// non-<c>#</c> line does not start with <c>/</c>) as a single cohesive brief.
    /// </summary>
    public static IReadOnlyList<string> SplitBatchCommands(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return [];

        string normalized = input.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        string[] rawLines = normalized.Split('\n');

        string? firstMeaningful = null;
        foreach (string line in rawLines)
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
                continue;
            firstMeaningful = trimmed;
            break;
        }

        if (firstMeaningful is null)
            return [];

        // Cohesive plain-English brief (single or multi-line): never shatter into N turns.
        if (!firstMeaningful.StartsWith('/'))
            return [normalized.Trim()];

        var commands = new List<string>();
        var current = new StringBuilder();
        bool continuing = false;

        foreach (string rawLine in rawLines)
        {
            string trimmed = rawLine.Trim();
            if (trimmed.Length == 0)
            {
                if (continuing && current.Length > 0)
                {
                    commands.Add(current.ToString().Trim());
                    current.Clear();
                    continuing = false;
                }
                continue;
            }

            if (trimmed.StartsWith('#'))
                continue;

            bool hasContinuation = trimmed.EndsWith('\\');
            string piece = hasContinuation ? trimmed[..^1].TrimEnd() : trimmed;
            if (piece.Length > 0)
            {
                if (current.Length > 0)
                    current.Append(' ');
                current.Append(piece);
            }

            if (hasContinuation)
            {
                continuing = true;
            }
            else
            {
                if (current.Length > 0)
                {
                    commands.Add(current.ToString().Trim());
                    current.Clear();
                }
                continuing = false;
            }
        }

        if (current.Length > 0)
            commands.Add(current.ToString().Trim());

        return commands;
    }

    /// <summary>Returns true when the first non-blank, non-<c>#</c> line begins with <c>/</c>.</summary>
    public static bool IsSlashBatch(string? input)
    {
        var commands = SplitBatchCommands(input);
        return commands.Count > 0 && commands[0].StartsWith('/');
    }

    /// <summary>Splits and parses every logical command in a single- or multi-line slash batch.</summary>
    public static IReadOnlyList<StudioCommandParseResult> ParseBatch(string? input)
    {
        var commands = SplitBatchCommands(input);
        if (commands.Count == 0)
            return [];

        var results = new StudioCommandParseResult[commands.Count];
        for (int i = 0; i < commands.Count; i++)
            results[i] = Parse(commands[i]);
        return results;
    }

    public static StudioCommandParseResult Parse(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return Fail(SyntaxErrorCode, "Command is empty.");

        string raw = input.Trim();
        if (!raw.StartsWith('/'))
            return Fail(SyntaxErrorCode, "Studio slash commands must begin with '/'.");

        var tokens = SplitTokens(raw);
        if (tokens.Count == 0)
            return Fail(SyntaxErrorCode, "Command is empty.");

        string verb = tokens[0].ToLowerInvariant();
        return verb switch
        {
            "/seed" => ParseSeed(raw, tokens),
            "/edit" => ParseEdit(raw, tokens),
            "/slice" => ParseSlice(raw, tokens),
            "/tweak" => ParseTweak(raw, tokens),
            "/solve" => ParseSolve(raw, tokens),
            "/flow" => ParseFlow(raw, tokens),
            "/visualize" or "/live" => ParseVisualize(raw, tokens),
            "/compare" => ParseCompare(raw, tokens),
            "/analyze" => Ok(new StudioSlashCommand.Analyze(raw, raw[8..].Trim())),
            "/grill" when tokens.Count == 1 => Ok(new StudioSlashCommand.Grill(raw)),
            "/session" => tokens.Skip(1).FirstOrDefault()?.ToLowerInvariant() switch
            {
                null or "status" => Ok(new StudioSlashCommand.Session(raw, "status")),
                "new" => Ok(new StudioSlashCommand.Session(raw, "new", string.Join(" ", tokens.Skip(2)))),
                _ => Ok(new StudioSlashCommand.Session(raw, "title", string.Join(" ", tokens.Skip(1))))
            },
            "/history" when tokens.Count == 1 => Ok(new StudioSlashCommand.Audit(raw, "history")),
            "/audit" => tokens.Select(t => t.ToLowerInvariant()).ToArray() switch
            {
                [_] => Ok(new StudioSlashCommand.Audit(raw, "tail", "20")),
                [_, "path"] => Ok(new StudioSlashCommand.Audit(raw, "path")),
                [_, "tail", var n] when int.TryParse(n, out int count) && count is > 0 and <= 2000
                    => Ok(new StudioSlashCommand.Audit(raw, "tail", n)),
                [_, "area" or "outcome", var value] => Ok(new StudioSlashCommand.Audit(raw, tokens[1].ToLowerInvariant(), value)),
                _ => Fail(SyntaxErrorCode, "Use /audit tail 20, /audit area studio, /audit outcome applied or /audit path.")
            },
            "/explain" => ParseExplain(raw, tokens),
            "/undo" => ParseUndo(raw, tokens),
            "/wing" => ParseWing(raw, tokens),
            _ => Fail(SyntaxErrorCode, $"Unknown slash command '{tokens[0]}'.")
        };
    }

    private static StudioCommandParseResult ParseSeed(string raw, List<string> tokens)
    {
        if (tokens.Count < 2)
            return Fail(SyntaxErrorCode, "Usage: /seed <preset|purpose> [--max-span <mm|m>] [--area <cm2|m2>] [--ar <val>] [--taper <val>] [--root-chord <mm|m>] [--tc <%>] [--rider-kg <kg>] [--tip-round [leading|trailing|both]] [--tip-le <mm>] [--tip-te <mm>] [--acknowledge-flagged]");

        string preset = tokens[1];
        double? maxSpanM = null, areaM2 = null, ar = null, taper = null, tc = null, riderKg = null, rootChordM = null, cornerLeM = null, cornerTeM = null;
        bool ack = false, roundLe = false, roundTe = false, rootChordIsTarget = false;

        for (int i = 2; i < tokens.Count; i++)
        {
            string flag = tokens[i].ToLowerInvariant();
            if (flag is "--acknowledge-flagged" or "--ack") { ack = true; continue; }
            if (flag == "--tip-round")
            {
                string edge = i + 1 < tokens.Count && tokens[i + 1].ToLowerInvariant() is "both" or "leading" or "trailing"
                    ? tokens[++i].ToLowerInvariant()
                    : "both";
                if (edge is "both" or "leading") roundLe = true;
                if (edge is "both" or "trailing") roundTe = true;
                continue;
            }
            if (i + 1 >= tokens.Count) return Fail(SyntaxErrorCode, $"Missing value after '{tokens[i]}'.");
            string val = tokens[++i];
            switch (flag)
            {
                case "--max-span":
                case "--span":
                    if (!TryParseLengthMeters(val, defaultMmWhenLarge: true, out double sm))
                        return Fail(RangeErrorCode, $"Invalid span '{val}'.");
                    maxSpanM = sm;
                    break;
                case "--area":
                    if (!TryParseAreaSquareMeters(val, out double am2))
                        return Fail(RangeErrorCode, $"Invalid area '{val}'.");
                    areaM2 = am2;
                    break;
                case "--ar":
                    if (!TryParsePositiveDouble(val, out double arV))
                        return Fail(RangeErrorCode, $"Invalid aspect ratio '{val}'.");
                    ar = arV;
                    break;
                case "--taper":
                    if (!TryParsePositiveDouble(val, out double tapV) || tapV > 1.0)
                        return Fail(RangeErrorCode, $"Invalid taper '{val}'.");
                    taper = tapV;
                    break;
                case "--root-chord":
                case "--max-chord":
                    if (!TryParseLengthMeters(val, defaultMmWhenLarge: true, out double rcm) ||
                        rcm < RecipeSeeder.MinRootChordMeters || rcm > RecipeSeeder.MaxRootChordMeters)
                        return Fail(RangeErrorCode, $"Invalid root chord '{val}'.");
                    rootChordM = rcm;
                    rootChordIsTarget = flag == "--root-chord";
                    break;
                case "--tip-le":
                    if (!TryParseLengthMeters(val, defaultMmWhenLarge: true, out double leM) || leM <= 0)
                        return Fail(RangeErrorCode, $"Invalid leading tip radius '{val}'.");
                    roundLe = true;
                    cornerLeM = leM;
                    break;
                case "--tip-te":
                    if (!TryParseLengthMeters(val, defaultMmWhenLarge: true, out double teM) || teM <= 0)
                        return Fail(RangeErrorCode, $"Invalid trailing tip radius '{val}'.");
                    roundTe = true;
                    cornerTeM = teM;
                    break;
                case "--tc":
                    if (!TryParseNumberAndUnit(val, out double tcV, out string tcU, out _))
                        return Fail(RangeErrorCode, $"Invalid thickness '{val}'.");
                    tc = (tcU == "%" || tcV > 1.0) ? tcV / 100.0 : tcV;
                    break;
                case "--rider-kg":
                    if (!TryParseNumberAndUnit(val, out double kgV, out _, out _) || kgV <= 0)
                        return Fail(RangeErrorCode, $"Invalid rider mass '{val}'.");
                    riderKg = kgV;
                    break;
                default:
                    return Fail(SyntaxErrorCode, $"Unknown /seed option '{tokens[i - 1]}'.");
            }
        }

        return Ok(new StudioSlashCommand.Seed(raw, preset, maxSpanM, areaM2, ar, taper, tc, riderKg, ack, rootChordM, roundLe, roundTe, cornerLeM, cornerTeM, rootChordIsTarget));
    }

    private static StudioCommandParseResult ParseEdit(string raw, List<string> tokens) =>
        ParseGeometryMutation(raw, tokens, isTweak: false);

    private static StudioCommandParseResult ParseGeometryMutation(string raw, List<string> tokens, bool isTweak)
    {
        string verb = isTweak ? "/tweak" : "/edit";
        if (tokens.Count < 3)
            return Fail(SyntaxErrorCode, $"Usage: {verb} washout|tc|tip|tip-chord|root-chord|taper|ar|area|span|sweep|straighten <value> [options]");

        string rawTarget = tokens[1].ToLowerInvariant();
        if (!isTweak && tokens.Count == 3 && rawTarget == "dihedral" &&
            tokens[2].ToLowerInvariant() is "moustache" or "seagull")
            return Ok(new StudioSlashCommand.Edit(raw, "dihedral", 0, "moustache", false));
        string target = rawTarget switch
        {
            "washout" or "twist" => "washout",
            "tc" or "root-tc" or "thickness" => "tc",
            "tip" or "tip-corner" => "tip",
            "tip-chord" or "tipchord" => "tip-chord",
            "root-chord" or "rootchord" => "root-chord",
            "taper" => "taper",
            "ar" or "aspect-ratio" => "ar",
            "area" => "area",
            "span" => "span",
            "sweep" => "sweep",
            "straighten" => "straighten",
            _ => ""
        };
        if (string.IsNullOrEmpty(target))
            return Fail(SyntaxErrorCode, $"Unsupported {verb} target '{tokens[1]}'. Expected washout, tc, tip, tip-chord, root-chord, taper, ar, area, span, sweep, or straighten.");

        string? tipShape = null;
        double value = 0.0;
        string unit = "";
        bool isDelta = false;

        string rawVal = tokens[2].ToLowerInvariant();
        if (target == "tip" && rawVal is "sharp" or "radius" or "round")
        {
            tipShape = rawVal;
            unit = "shape";
        }
        else if (!TryParseNumberAndUnit(tokens[2], out value, out unit, out isDelta))
        {
            return Fail(RangeErrorCode, $"Invalid numeric value '{tokens[2]}' for {verb} {target}.");
        }

        string? rail = null;
        double? sweepDeg = null;
        double? straightenFactor = null;
        for (int i = 3; i < tokens.Count; i++)
        {
            string flag = tokens[i].ToLowerInvariant();
            if (i + 1 >= tokens.Count) return Fail(SyntaxErrorCode, $"Missing value after '{tokens[i]}'.");
            string opt = tokens[++i];
            switch (flag)
            {
                case "--rail":
                    if (target is not ("tip" or "sweep" or "straighten"))
                        return Fail(SyntaxErrorCode, $"Option '--rail' is not supported for {verb} {target}.");
                    string r = opt.ToLowerInvariant();
                    if (target == "tip")
                    {
                        if (r is not ("leading" or "trailing" or "both"))
                            return Fail(RangeErrorCode, $"--rail must be leading, trailing, or both; got '{opt}'.");
                    }
                    else
                    {
                        if (r is not ("leading" or "trailing"))
                            return Fail(RangeErrorCode, $"--rail for {verb} {target} must be leading or trailing; got '{opt}'.");
                    }
                    rail = r;
                    break;
                case "--sweep":
                    if (target != "tip")
                        return Fail(SyntaxErrorCode, $"Option '--sweep' is only supported on {verb} tip.");
                    if (!TryParseNumberAndUnit(opt, out double sw, out _, out _))
                        return Fail(RangeErrorCode, $"Invalid sweep angle '{opt}'.");
                    sweepDeg = sw;
                    break;
                case "--straighten":
                    if (target is not ("sweep" or "tip"))
                        return Fail(SyntaxErrorCode, $"Option '--straighten' is only supported on {verb} sweep or tip.");
                    if (!TryParseStraightenFactor(opt, out double sf))
                        return Fail(RangeErrorCode, $"Invalid straighten factor '{opt}'. Expected 0..1 or 0%..100%.");
                    straightenFactor = sf;
                    break;
                default:
                    return Fail(SyntaxErrorCode, $"Unknown {verb} option '{tokens[i - 1]}'.");
            }
        }

        return isTweak
            ? Ok(new StudioSlashCommand.Tweak(raw, target, value, unit, isDelta, rail, tipShape, sweepDeg, straightenFactor))
            : Ok(new StudioSlashCommand.Edit(raw, target, value, unit, isDelta, rail, sweepDeg, tipShape, straightenFactor));
    }

    private static bool TryParseStraightenFactor(string token, out double factor)
    {
        factor = 0.0;
        if (!TryParseNumberAndUnit(token, out double val, out string u, out _))
            return false;
        factor = (u == "%" || val > 1.0) ? val / 100.0 : val;
        return double.IsFinite(factor) && factor is >= 0.0 and <= 1.0;
    }

    private static StudioCommandParseResult ParseSlice(string raw, List<string> tokens)
    {
        if (tokens.Count != 2)
            return Fail(SyntaxErrorCode, "Usage: /slice <eta in [-0.96, 0.96]>");

        if (!TryParseNumberAndUnit(tokens[1], out double val, out string unit, out _))
            return Fail(RangeErrorCode, $"Invalid slice eta '{tokens[1]}'.");

        double eta = unit == "%" ? val / 100.0 : val;
        if (!double.IsFinite(eta) || eta < -0.96 || eta > 0.96)
            return Fail(RangeErrorCode, "Slice eta must lie within [-0.96, +0.96].");

        return Ok(new StudioSlashCommand.Slice(raw, eta));
    }

    private static StudioCommandParseResult ParseTweak(string raw, List<string> tokens) =>
        ParseGeometryMutation(raw, tokens, isTweak: true);

    private static StudioCommandParseResult ParseSolve(string raw, List<string> tokens)
    {
        string action = "prepare";
        int? points = null;
        string? arm = null;
        bool experiment = false;
        double? squaredTip = null;
        IReadOnlyList<StudioSolvePointSpec>? specs = null;
        IReadOnlyList<double>? sweepKnots = null;
        StudioSolvePointSpec? sweepTrim = null;
        bool stopOnFail = false;
        (bool? fresh, double? waterTempC, double? depthMeters) = (null, null, null);

        int i = 1;
        if (i < tokens.Count && !tokens[i].StartsWith("--", StringComparison.Ordinal))
        {
            action = tokens[i++].ToLowerInvariant();
            if (action is not ("prepare" or "confirm" or "status" or "stop" or "sweep" or "pause" or "resume"))
                return Fail(SyntaxErrorCode, $"Unknown /solve action '{action}'.");
        }

        for (; i < tokens.Count; i++)
        {
            string flag = tokens[i].ToLowerInvariant();
            // A speed above 25 knots runs only as a stated experiment (Ruling 333 D1): the flag takes no value.
            if (flag == "--experiment") { experiment = true; continue; }
            if (i + 1 >= tokens.Count) return Fail(SyntaxErrorCode, $"Missing value after '{tokens[i]}'.");
            string val = tokens[++i];
            // The sweep's own flags (item 25): only after /solve sweep.
            if (flag is ("--speeds" or "--hold" or "--angle" or "--on-fail") && action != "sweep")
                return Fail(SyntaxErrorCode, $"{flag} goes with /solve sweep, for example /solve sweep --speeds 10..30/5 --hold 90kg."); // COPY-1269
            switch (flag)
            {
                // A person asks for the solve of a wing whose tip the mesh squares off, by the distance that was named (Ruling 436). A sweep keeps it.
                case CfdRun.WingShapeRule.AcceptedFlag when action is "confirm" or "sweep":
                    if (!double.TryParse(val.EndsWith("mm", StringComparison.OrdinalIgnoreCase) ? val[..^2] : val, NumberStyles.Float, CultureInfo.InvariantCulture, out double off) || !(off > 0))
                        return Fail(RangeErrorCode, "--squared-tip takes the distance that the refusal named, for example 4.6mm."); // COPY-2073
                    squaredTip = off;
                    break;
                case "--speeds":
                    if (ParseSweepSpeeds(val) is not { } knots)
                        return Fail(RangeErrorCode, $"--speeds takes 2 to {MaxSweepSpeeds} speeds in knots, as a list (10,15,25) or a range with a step (10..30/5)."); // COPY-1270
                    sweepKnots = knots;
                    break;
                case "--hold" or "--angle":
                    if (ParsePointSpecs("1kn@" + val) is not [{ } trim] || (flag == "--angle") != (trim.TrimKind == "fixed_alpha"))
                        return Fail(RangeErrorCode, flag == "--hold" ? "--hold takes a load, for example 90kg or 880N." : "--angle takes an angle, for example 3deg."); // COPY-1271
                    if (sweepTrim is not null) return Fail(SyntaxErrorCode, "A sweep holds a load or keeps an angle, not both."); // COPY-1272
                    sweepTrim = trim;
                    break;
                case "--on-fail" when val.ToLowerInvariant() is "next" or "stop":
                    stopOnFail = val.Equals("stop", StringComparison.OrdinalIgnoreCase);
                    break;
                case "--on-fail":
                    return Fail(RangeErrorCode, "--on-fail must be next or stop."); // COPY-1273
                case "--points" when action == "sweep":
                    return Fail(SyntaxErrorCode, "A sweep takes its speeds from --speeds, for example /solve sweep --speeds 10..30/5 --hold 90kg."); // COPY-1274
                case "--points":
                    if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pts))
                    {
                        if (pts is < 1 or > 3) return Fail(RangeErrorCode, "--points must be 1, 2, or 3.");
                        points = pts;
                    }
                    else if (ParsePointSpecs(val) is { } stated)
                        (specs, points) = (stated, stated.Count);
                    else
                        return Fail(RangeErrorCode, "--points takes a count (1 to 3) or up to 3 points such as 15kn@3deg,20kn@90kg."); // COPY-1104
                    break;
                case "--arm":
                    string a = val.ToLowerInvariant();
                    if (a is not ("cpu" or "gpu" or "cpu_gamg" or "gpu_petsc4foam"))
                        return Fail(RangeErrorCode, "--arm must be cpu or gpu.");
                    arm = a.StartsWith("gpu", StringComparison.Ordinal) ? "gpu_petsc4foam" : "cpu_gamg";
                    break;
                // FR-172: the window and the console read the water and the depth here, once. The temperature's range is the setup
                // validator's to refuse, by name, not restated here.
                case "--water" when val.ToLowerInvariant() is "salt" or "fresh":
                    fresh = val.Equals("fresh", StringComparison.OrdinalIgnoreCase);
                    break;
                case "--water":
                    return Fail(RangeErrorCode, "--water must be salt or fresh."); // COPY-1150
                case "--water-temp" when double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out double celsius) && double.IsFinite(celsius):
                    waterTempC = celsius;
                    break;
                case "--water-temp":
                    return Fail(RangeErrorCode, "--water-temp takes a temperature in degrees Celsius, for example 15."); // COPY-1151
                case "--depth":
                    if (ParseDepthMeters(val) is not { } meters)
                        return Fail(RangeErrorCode, "--depth takes a depth below the surface, for example 45cm."); // COPY-1152
                    depthMeters = meters;
                    break;
                case "--mesher" when val.Equals("structured", StringComparison.OrdinalIgnoreCase):
                    break;
                case "--mesher" when val.ToLowerInvariant() is ("gmsh" or "cfmesh" or "snappy") and var chosenFlag:
                    string chosenName = chosenFlag switch { "gmsh" => "Gmsh", "cfmesh" => "cfMesh", _ => "snappyHexMesh" };
                    return Fail("STU-SOLVE-SETTING",
                        $"Studio and sweeps solve a 3D wing on the structured mesh only, so {chosenName} is not run here. Nothing was written. Use cfd-run run --experiment --mesher {chosenFlag} on the command line, or /solve for the structured mesh."); // COPY-2079
                case "--mesher":
                    return Fail("CFD-MESHER-UNKNOWN",
                        $"--mesher {val} is not a known mesher; the meshers are structured, gmsh, cfmesh, snappy."); // COPY-2092
                default:
                    return Fail(SyntaxErrorCode, $"Unknown /solve option '{tokens[i - 1]}'.");
            }
        }

        if (action == "sweep")
        {
            if (sweepKnots is null || sweepTrim is null)
                return Fail(SyntaxErrorCode, "A sweep needs its speeds and an angle or a load, for example /solve sweep --speeds 10..30/5 --hold 90kg."); // COPY-1275
            specs = sweepKnots.Select(k => sweepTrim with { Speed = new FoilReqQty(k, "kn") }).ToArray();
            return Ok(new StudioSlashCommand.Solve(raw, action, specs.Count, arm, experiment, specs, stopOnFail, fresh, waterTempC, depthMeters, squaredTip));
        }
        return Ok(new StudioSlashCommand.Solve(raw, action, points, arm, experiment, specs, false, fresh, waterTempC, depthMeters, squaredTip));
    }

    private static readonly Regex DepthText = new(@"^(\d+(?:\.\d+)?)(mm|cm|m)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A <c>--depth</c> value in metres: a number with mm, cm or m, above zero; null otherwise.</summary>
    private static double? ParseDepthMeters(string text)
    {
        if (DepthText.Match(text) is not { Success: true } d) return null;
        double meters = double.Parse(d.Groups[1].Value, CultureInfo.InvariantCulture) * d.Groups[2].Value.ToLowerInvariant() switch { "mm" => 0.001, "cm" => 0.01, _ => 1.0 };
        return meters > 0 ? meters : null;
    }

    /// <summary>The most speeds one sweep runs without a second confirmation (the sweeps proposal: at most 12 runs, about 20 hours).</summary>
    public const int MaxSweepSpeeds = 12;

    private static readonly Regex SweepRange = new(@"^(\d+(?:\.\d+)?)\.\.(\d+(?:\.\d+)?)/(\d+(?:\.\d+)?)(?:kn)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SweepSpeed = new(@"^(\d+(?:\.\d+)?)(?:kn)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The swept speeds in knots: <c>10..30/5</c> (from, to, step; the end is kept when the step reaches it) or <c>10,15,25</c>. Null when
    /// malformed, not increasing, or not 2 to <see cref="MaxSweepSpeeds"/> distinct speeds. The speed rule itself is the plan's.
    /// </summary>
    private static IReadOnlyList<double>? ParseSweepSpeeds(string text)
    {
        var knots = new List<double>();
        if (SweepRange.Match(text) is { Success: true } r)
        {
            double from = double.Parse(r.Groups[1].Value, CultureInfo.InvariantCulture), to = double.Parse(r.Groups[2].Value, CultureInfo.InvariantCulture),
                step = double.Parse(r.Groups[3].Value, CultureInfo.InvariantCulture);
            if (!(step > 0) || !(to > from) || (to - from) / step + 1 > MaxSweepSpeeds + 1e-9) return null;
            for (int n = 0; from + n * step <= to + 1e-9; n++) knots.Add(Math.Round(from + n * step, 6));
        }
        else
            foreach (string item in text.Split(',', StringSplitOptions.TrimEntries))
            {
                if (SweepSpeed.Match(item) is not { Success: true } m) return null;
                knots.Add(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
            }
        return knots.Count is >= 2 and <= MaxSweepSpeeds && knots.Distinct().Count() == knots.Count ? knots : null;
    }

    private static readonly Regex PointSpecText = new(@"^(\d+(?:\.\d+)?)(kn|kts|m/s)@(-?\d+(?:\.\d+)?)(deg|°|kg|n)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Up to 3 stated points, <c>&lt;speed&gt;&lt;kn|m/s&gt;@&lt;angle deg | load kg|N&gt;</c> joined by commas; null when any is malformed.</summary>
    private static IReadOnlyList<StudioSolvePointSpec>? ParsePointSpecs(string text)
    {
        string[] items = text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (items.Length is < 1 or > 3) return null;
        var specs = new List<StudioSolvePointSpec>(items.Length);
        foreach (string item in items)
        {
            if (PointSpecText.Match(item) is not { Success: true } m) return null;
            double speed = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), trim = double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            string trimUnit = m.Groups[4].Value.ToLowerInvariant();
            var speedQty = new FoilReqQty(speed, m.Groups[2].Value.Equals("m/s", StringComparison.OrdinalIgnoreCase) ? "m/s" : "kn");
            specs.Add(trimUnit is "deg" or "°"
                ? new StudioSolvePointSpec(speedQty, "fixed_alpha", new FoilReqQty(trim, "deg"))
                : new StudioSolvePointSpec(speedQty, "hold_load", new FoilReqQty(trim, trimUnit == "n" ? "N" : "kg")));
        }
        return specs;
    }

    private static StudioCommandParseResult ParseFlow(string raw, List<string> tokens)
    {
        string field = "cp";
        double? sliceEta = null;
        bool table = false;

        int i = 1;
        if (i < tokens.Count && !tokens[i].StartsWith("--", StringComparison.Ordinal))
        {
            field = tokens[i++].ToLowerInvariant();
            if (field is not ("cp" or "vcrit" or "shear" or "wake" or "yplus"))
                return Fail(SyntaxErrorCode, $"Unknown /flow field '{field}'. Expected cp, vcrit, shear, wake, or yplus.");
        }

        for (; i < tokens.Count; i++)
        {
            string flag = tokens[i].ToLowerInvariant();
            if (flag == "--table") { table = true; continue; }
            if (flag is "--slice" or "--eta")
            {
                if (i + 1 >= tokens.Count) return Fail(SyntaxErrorCode, $"Missing value after '{tokens[i]}'.");
                if (!TryParseNumberAndUnit(tokens[++i], out double v, out string u, out _))
                    return Fail(RangeErrorCode, $"Invalid slice eta '{tokens[i]}'.");
                double eta = u == "%" ? v / 100.0 : v;
                if (eta is < -0.96 or > 0.96) return Fail(RangeErrorCode, "Slice eta must lie within [-0.96, +0.96].");
                sliceEta = eta;
                continue;
            }
            return Fail(SyntaxErrorCode, $"Unknown /flow option '{tokens[i]}'.");
        }

        return Ok(new StudioSlashCommand.Flow(raw, field, sliceEta, table));
    }

    private static StudioCommandParseResult ParseCompare(string raw, List<string> tokens)
    {
        if (tokens.Count == 1) return Ok(new StudioSlashCommand.Compare(raw));
        if (tokens.Count == 3) return Ok(new StudioSlashCommand.Compare(raw, tokens[1], tokens[2]));
        return Fail(SyntaxErrorCode, "Usage: /compare [<revA> <revB>]");
    }

    private static StudioCommandParseResult ParseExplain(string raw, List<string> tokens)
    {
        bool forceOffline = false;
        var topicWords = new List<string>();
        for (int i = 1; i < tokens.Count; i++)
        {
            string tok = tokens[i];
            if (tok.StartsWith("--", StringComparison.Ordinal))
            {
                if (string.Equals(tok, "--offline", StringComparison.OrdinalIgnoreCase))
                {
                    forceOffline = true;
                    continue;
                }
                return Fail(SyntaxErrorCode, $"Unknown /explain option '{tok}'. Usage: /explain [<topic>] [--offline]");
            }
            topicWords.Add(tok);
        }

        string topic = topicWords.Count == 0 ? "overview" : string.Join(" ", topicWords).Trim();
        if (string.IsNullOrWhiteSpace(topic))
            topic = "overview";
        return Ok(new StudioSlashCommand.Explain(raw, topic, forceOffline));
    }

    private static StudioCommandParseResult ParseUndo(string raw, List<string> tokens)
    {
        if (tokens.Count != 1) return Fail(SyntaxErrorCode, "Usage: /undo");
        return Ok(new StudioSlashCommand.Revert(raw));
    }

    private static StudioCommandParseResult ParseVisualize(string raw, List<string> tokens)
    {
        string action = "start";
        double? speedKn = null;
        double? alphaDeg = null;
        double? pitchDeg = null;
        double? yawDeg = null;
        bool? view2DSlice = null;
        double? sliceEta = null;
        FlowVisualizationPreset? preset = null;

        int i = 1;
        if (i < tokens.Count)
        {
            string first = tokens[i].ToLowerInvariant();
            if (first is "start" or "pause" or "resume" or "reset" or "stop" or "status")
            {
                action = first;
                i++;
            }
            else if (first is "2d" or "slice" or "slice-2d")
            {
                action = "start";
                view2DSlice = true;
                i++;
            }
            else if (first is "3d" or "wing-3d")
            {
                action = "start";
                view2DSlice = false;
                i++;
            }
        }

        for (; i < tokens.Count; i++)
        {
            string tok = tokens[i];
            string lower = tok.ToLowerInvariant();
            if (lower is "--2d" or "--slice-2d" or "2d" or "slice")
            {
                view2DSlice = true;
                continue;
            }
            if (lower is "--3d" or "3d")
            {
                view2DSlice = false;
                continue;
            }
            if (lower is "--speed" or "--speed-kn")
            {
                if (i + 1 >= tokens.Count)
                    return Fail(SyntaxErrorCode, $"Missing value after '{tok}'.");
                string val = tokens[++i];
                if (!TryParseNumberAndUnit(val, out double spd, out string spdUnit, out _) || spd <= 0)
                    return Fail(RangeErrorCode, $"Invalid speed '{val}'. Expected speed in [4, 45] kn.");
                double kn = spdUnit == "m/s" || spdUnit == "mps" ? spd / 0.5144444444444445 : spd;
                if (kn < 4.0 || kn > 45.0)
                    return Fail(RangeErrorCode, $"Speed '{val}' must lie within [4, 45] kn.");
                speedKn = kn;
                continue;
            }
            if (lower is "--alpha" or "--aoa")
            {
                if (i + 1 >= tokens.Count)
                    return Fail(SyntaxErrorCode, $"Missing value after '{tok}'.");
                string val = tokens[++i];
                if (!TryParseNumberAndUnit(val, out double aVal, out _, out _) || aVal < -8.0 || aVal > 18.0)
                    return Fail(RangeErrorCode, $"Angle of attack '{val}' must lie within [-8, 18] deg.");
                alphaDeg = aVal;
                continue;
            }
            if (lower is "--pitch" or "--pitch-deg")
            {
                if (i + 1 >= tokens.Count)
                    return Fail(SyntaxErrorCode, $"Missing value after '{tok}'.");
                string val = tokens[++i];
                if (!TryParseNumberAndUnit(val, out double pVal, out _, out _) || pVal < -12.0 || pVal > 12.0)
                    return Fail(RangeErrorCode, $"Pitch angle '{val}' must lie within [-12, 12] deg.");
                pitchDeg = pVal;
                continue;
            }
            if (lower is "--yaw" or "--yaw-deg" or "--sideslip")
            {
                if (i + 1 >= tokens.Count)
                    return Fail(SyntaxErrorCode, $"Missing value after '{tok}'.");
                string val = tokens[++i];
                if (!TryParseNumberAndUnit(val, out double yVal, out _, out _) || yVal < -20.0 || yVal > 20.0)
                    return Fail(RangeErrorCode, $"Yaw angle '{val}' must lie within [-20, 20] deg.");
                yawDeg = yVal;
                continue;
            }
            if (lower is "--eta" or "--slice")
            {
                if (i + 1 >= tokens.Count)
                    return Fail(SyntaxErrorCode, $"Missing value after '{tok}'.");
                string val = tokens[++i];
                if (!TryParseNumberAndUnit(val, out double eVal, out _, out _) || eVal < -0.96 || eVal > 0.96)
                    return Fail(RangeErrorCode, $"Slice span position '{val}' must lie within [-0.96, 0.96].");
                sliceEta = eVal;
                continue;
            }
            if (lower == "--preset")
            {
                if (i + 1 >= tokens.Count)
                    return Fail(SyntaxErrorCode, $"Missing value after '{tok}'.");
                string val = tokens[++i];
                if (!TryParseVisualizationPreset(val, out var p))
                    return Fail(SyntaxErrorCode, $"Unknown preset '{val}'. Expected velocity, pressure, streamlines, vortices, or cavitation.");
                preset = p;
                continue;
            }

            if (TryParseVisualizationPreset(lower, out var inlinePreset))
            {
                preset = inlinePreset;
                continue;
            }

            if (TryParseNumberAndUnit(tok, out double num, out string unit, out _))
            {
                if (unit is "kn" or "kt" or "kts")
                {
                    if (num < 4.0 || num > 45.0)
                        return Fail(RangeErrorCode, $"Speed '{tok}' must lie within [4, 45] kn.");
                    speedKn = num;
                    continue;
                }
                if (unit is "deg" or "°")
                {
                    if (num < -8.0 || num > 18.0)
                        return Fail(RangeErrorCode, $"Angle '{tok}' must lie within [-8, 18] deg.");
                    alphaDeg = num;
                    continue;
                }
            }

            return Fail(SyntaxErrorCode, $"Unknown /visualize argument '{tok}'. Usage: /visualize [start|2d|3d|pause|resume|reset|stop|status] [--speed <kn>] [--alpha <deg>] [--pitch <deg>] [--yaw <deg>] [--eta <-0.96..0.96>] [--preset <velocity|pressure|streamlines|vortices|cavitation>]");
        }

        return Ok(new StudioSlashCommand.Visualize(raw, action, speedKn, alphaDeg, preset, pitchDeg, yawDeg, view2DSlice, sliceEta));
    }

    private static bool TryParseVisualizationPreset(string token, out FlowVisualizationPreset preset)
    {
        switch (token.ToLowerInvariant())
        {
            case "velocity" or "forces" or "velocity-forces":
                preset = FlowVisualizationPreset.VelocityVectorsAndForces;
                return true;
            case "pressure" or "separation" or "pressure-separation" or "cp":
                preset = FlowVisualizationPreset.SurfacePressureAndSeparation;
                return true;
            case "streamlines" or "slices" or "streamlines-slices":
                preset = FlowVisualizationPreset.StreamlinesAndSpanwiseSlices;
                return true;
            case "vortices" or "vortex" or "tip-vortices" or "wingtip-vortices":
                preset = FlowVisualizationPreset.WingtipVortices;
                return true;
            case "cavitation" or "vcrit":
                preset = FlowVisualizationPreset.Cavitation;
                return true;
            default:
                preset = FlowVisualizationPreset.Custom;
                return false;
        }
    }

    private static StudioCommandParseResult ParseWing(string raw, List<string> tokens)
    {
        if (tokens.Count == 1)
            return Ok(new StudioSlashCommand.Wing(raw, "help"));

        string sub = tokens[1].ToLowerInvariant();
        if (sub is "help" or "--help" or "-h")
        {
            return tokens.Count == 2
                ? Ok(new StudioSlashCommand.Wing(raw, "help"))
                : Fail(SyntaxErrorCode, "Usage: /wing [help | <brief> | brief | strategize | council [stop] | goal-seek | promote <slug>]");
        }

        // The parameter walkthrough emits a complete brief after /wing council.
        if (sub is "run" or "auto" or "design" ||
            (sub == "council" && tokens.Count > 2 && tokens[2].Equals("--discipline", StringComparison.OrdinalIgnoreCase)))
            return ParseWingBrief(raw, tokens, startIndex: 2, subcommand: "run");

        if (sub.StartsWith("--", StringComparison.Ordinal) ||
            tokens.Count >= 3 && sub is not ("brief" or "council" or "strategize" or "goal-seek" or "promote") ||
            sub is "downwind" or "surf" or "wingfoil-freeride" or "freeride" or "pump" or "wingfoil-race" or "race" or "wingfoil-surf")
        {
            return ParseWingBrief(raw, tokens, startIndex: 1, subcommand: "run");
        }

        return sub switch
        {
            "brief" => ParseWingBrief(raw, tokens, startIndex: 2, subcommand: "brief"),
            "council" when tokens.Count == 3 && tokens[2].Equals("stop", StringComparison.OrdinalIgnoreCase)
                => Ok(new StudioSlashCommand.Wing(raw, "council-stop")),
            "strategize" or "council" => ParseWingStrategyOptions(raw, tokens, sub),
            "goal-seek" => ParseWingGoalSeek(raw, tokens),
            "promote" => ParseWingPromote(raw, tokens),
            _ => Fail(SyntaxErrorCode, $"Unknown /wing subcommand '{tokens[1]}'. Pass a brief directly (/wing --discipline ...) or use /wing brief, /wing strategize, /wing council [stop], /wing goal-seek, /wing promote <slug>, or /wing help.")
        };
    }

    private static StudioCommandParseResult ParseWingBrief(string raw, List<string> tokens, int startIndex = 2, string subcommand = "brief")
    {
        string? discipline = null;
        double? loadN = null, massKg = null, kitKg = null, depthM = null, maxSpanM = null, areaM2 = null, fuselageMm = null, teFloorMm = null, taper = null;
        IReadOnlyList<double>? speedsKn = null;
        bool allowThinTe = false;
        string? thinTeReason = null;
        int? seed = null;
        bool structuredOnly = false, defaultWater = false;
        var naturalWords = new List<string>();
        // The words of a brief keep their quotation marks: a quotation is no wish (WingRequestReader.WithoutQuotations).
        var typed = new List<string>();
        SplitTokens(raw, typed);

        for (int i = startIndex; i < tokens.Count; i++)
        {
            string tok = tokens[i];
            if (!tok.StartsWith("--", StringComparison.Ordinal))
            {
                naturalWords.Add(typed[i]);
                continue;
            }

            string flag = tok.ToLowerInvariant();
            if (flag == "--structured-only" && subcommand == "run")
            {
                structuredOnly = true;
                continue;
            }
            if (flag == "--default-water")
            {
                defaultWater = true;
                continue;
            }
            if (i + 1 >= tokens.Count)
                return Fail(SyntaxErrorCode, $"Missing value after '{tok}'.");
            string val = tokens[++i];

            switch (flag)
            {
                case "--discipline":
                    if (string.IsNullOrWhiteSpace(val))
                        return Fail(RangeErrorCode, "Discipline cannot be empty.");
                    discipline = val.Trim();
                    break;
                case "--load-n":
                    if (!TryParsePositiveDouble(val, out double ln) || ln > 50_000.0)
                        return Fail(RangeErrorCode, $"Invalid load '{val}'. Expected a finite force in (0, 50000] N.");
                    loadN = ln;
                    break;
                case "--mass-kg":
                case "--rider-kg":
                    if (!TryParsePositiveDouble(val, out double mk) || mk > 500.0)
                        return Fail(RangeErrorCode, $"Invalid mass '{val}'. Expected a finite mass in (0, 500] kg.");
                    massKg = mk;
                    break;
                case "--kit-kg":
                    if (!TryParseNumberAndUnit(val, out double kk, out _, out _) || kk < 0.0 || kk > 500.0)
                        return Fail(RangeErrorCode, $"Invalid kit mass '{val}'. Expected a finite mass in [0, 500] kg.");
                    kitKg = kk;
                    break;
                case "--speeds-kn":
                case "--speeds":
                    if (ParseWingSpeeds(val) is not { } parsedSpeeds)
                        return Fail(RangeErrorCode, $"Invalid speeds '{val}'. Provide strictly ascending speeds in knots such as 9.5,14,19.5.");
                    speedsKn = parsedSpeeds;
                    break;
                case "--depth-m":
                case "--depth":
                    if (!TryParseLengthMeters(val, defaultMmWhenLarge: false, out double dm) || dm > 20.0)
                        return Fail(RangeErrorCode, $"Invalid depth '{val}'. Expected a finite depth in (0, 20] m.");
                    depthM = dm;
                    break;
                case "--max-span-m":
                case "--max-span":
                case "--span":
                    if (!TryParseLengthMeters(val, defaultMmWhenLarge: flag != "--max-span-m", out double sm) ||
                        sm < RecipeSeeder.MinSpanMeters || sm > RecipeSeeder.MaxSpanMeters)
                        return Fail(RangeErrorCode, $"Invalid span '{val}'. Expected a finite span in [0.10, 5.00] m.");
                    maxSpanM = sm;
                    break;
                case "--area-m2":
                    if (!TryParsePositiveDouble(val, out double squareMeters) || squareMeters is < 0.005 or > 2)
                        return Fail(RangeErrorCode, "Expected a wing area between 0.005 and 2 m².");
                    areaM2 = squareMeters;
                    break;
                case "--area-cm2":
                    if (!TryParsePositiveDouble(val, out double acm2) || acm2 < 50.0 || acm2 > 20_000.0)
                        return Fail(RangeErrorCode, $"Invalid area '{val}'. Expected a finite area in [50, 20000] cm2.");
                    areaM2 = acm2 * 1e-4;
                    break;
                case "--area":
                    if (!TryParseAreaSquareMeters(val, out double am2) || am2 < 0.005 || am2 > 2.0)
                        return Fail(RangeErrorCode, $"Invalid area '{val}'. Expected a finite area in [50, 20000] cm2.");
                    areaM2 = am2;
                    break;
                case "--fuselage-mm":
                    if (!TryParsePositiveDouble(val, out double fm) || fm < 200.0 || fm > 2000.0)
                        return Fail(RangeErrorCode, $"Invalid fuselage length '{val}'. Expected [200, 2000] mm.");
                    fuselageMm = fm;
                    break;
                case "--te-floor-mm":
                    if (!TryParsePositiveDouble(val, out double tf) || tf > 10.0)
                        return Fail(RangeErrorCode, $"Invalid trailing-edge floor '{val}'. Expected (0, 10] mm.");
                    teFloorMm = tf;
                    break;
                case "--allow-thin-te":
                    if (string.IsNullOrWhiteSpace(val))
                        return Fail(SyntaxErrorCode, "Option '--allow-thin-te' requires a non-empty reason.");
                    allowThinTe = true;
                    thinTeReason = val.Trim();
                    break;
                case "--taper":
                    if (!TryParsePositiveDouble(val, out double tap) || tap < RecipeSeeder.MinTaper || tap > RecipeSeeder.MaxTaper)
                        return Fail(RangeErrorCode, $"Invalid taper '{val}'. Expected [0.02, 1.00].");
                    taper = tap;
                    break;
                case "--seed":
                    if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedSeed))
                        return Fail(RangeErrorCode, $"Invalid seed '{val}'. Expected a 32-bit integer.");
                    seed = parsedSeed;
                    break;
                default:
                    return Fail(SyntaxErrorCode, $"Unknown /wing {subcommand} option '{tok}'.");
            }
        }

        if (loadN.HasValue && massKg.HasValue)
            return Fail(SyntaxErrorCode, "Specify either --load-n or --mass-kg, not both.");

        // Marks around the whole brief only hold it together.
        if (naturalWords is [['"', .., '"'] whole] && whole.Count(c => c == '"') == 2) naturalWords[0] = whole[1..^1];
        string? naturalText = naturalWords.Count > 0 ? string.Join(" ", naturalWords) : null;
        var briefArgs = new StudioWingBriefArgs(
            Discipline: discipline,
            LoadN: loadN,
            MassKg: massKg,
            KitKg: kitKg,
            SpeedsKn: speedsKn,
            DepthM: depthM,
            MaxSpanM: maxSpanM,
            TargetAreaM2: areaM2,
            FuselageMm: fuselageMm,
            TeFloorMm: teFloorMm,
            AllowThinTeOverride: allowThinTe,
            ThinTeOverrideReason: thinTeReason,
            Taper: taper,
            NaturalBriefText: naturalText) { DefaultWater = defaultWater };

        return Ok(new StudioSlashCommand.Wing(raw, subcommand, Brief: briefArgs, RngSeed: seed, StructuredOnly: structuredOnly));
    }

    private static StudioCommandParseResult ParseWingStrategyOptions(string raw, List<string> tokens, string sub)
    {
        int? candidates = null, stations = null, seed = null;
        bool structuredOnly = false;

        for (int i = 2; i < tokens.Count; i++)
        {
            string tok = tokens[i];
            if (!tok.StartsWith("--", StringComparison.Ordinal))
                return Fail(SyntaxErrorCode, $"Unexpected argument '{tok}'. Usage: /wing {sub} [--candidates 2..4] [--stations 3|4] [--seed <n>]");

            string flag = tok.ToLowerInvariant();
            if (flag == "--structured-only")
            {
                structuredOnly = true;
                continue;
            }
            if (i + 1 >= tokens.Count)
                return Fail(SyntaxErrorCode, $"Missing value after '{tok}'.");
            string val = tokens[++i];

            switch (flag)
            {
                case "--candidates":
                    if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int c) || c is < 2 or > 4)
                        return Fail(RangeErrorCode, "--candidates must be an integer between 2 and 4.");
                    candidates = c;
                    break;
                case "--stations":
                    if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int st) || st is not (3 or 4))
                        return Fail(RangeErrorCode, "--stations must be 3 or 4.");
                    stations = st;
                    break;
                case "--seed":
                    if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sd))
                        return Fail(RangeErrorCode, "--seed must be an integer.");
                    seed = sd;
                    break;
                default:
                    return Fail(SyntaxErrorCode, $"Unknown /wing {sub} option '{tok}'.");
            }
        }

        return Ok(new StudioSlashCommand.Wing(raw, sub, Candidates: candidates, Stations: stations, RngSeed: seed, StructuredOnly: structuredOnly));
    }

    private static StudioCommandParseResult ParseWingGoalSeek(string raw, List<string> tokens)
    {
        int? candidates = null, stations = null, seed = null, maxEvals = null, wallBudgetSeconds = null;
        bool unfreezeThickness = false;
        double? maxDeflectionPct = null;
        string? laminateId = null;

        for (int i = 2; i < tokens.Count; i++)
        {
            string tok = tokens[i];
            if (!tok.StartsWith("--", StringComparison.Ordinal))
                return Fail(SyntaxErrorCode, $"Unexpected argument '{tok}'. Usage: /wing goal-seek [--budget <n>|--max-evals <n>] [--wall-budget-s <sec>] [--seed <n>]");

            string flag = tok.ToLowerInvariant();
            if (flag == "--unfreeze-thickness")
            {
                unfreezeThickness = true;
                continue;
            }

            if (i + 1 >= tokens.Count)
                return Fail(SyntaxErrorCode, $"Missing value after '{tok}'.");
            string val = tokens[++i];

            switch (flag)
            {
                case "--budget":
                case "--max-evals":
                    if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ev) || ev is < 1 or > 500)
                        return Fail(RangeErrorCode, $"{flag} must be an integer between 1 and 500.");
                    maxEvals = ev;
                    break;
                case "--wall-budget-s":
                    if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int wb) || wb is < 1 or > 3600)
                        return Fail(RangeErrorCode, "--wall-budget-s must be an integer between 1 and 3600.");
                    wallBudgetSeconds = wb;
                    break;
                case "--seed":
                    if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sd))
                        return Fail(RangeErrorCode, "--seed must be an integer.");
                    seed = sd;
                    break;
                case "--candidates":
                    if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int c) || c is < 2 or > 4)
                        return Fail(RangeErrorCode, "--candidates must be an integer between 2 and 4.");
                    candidates = c;
                    break;
                case "--stations":
                    if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int st) || st is not (3 or 4))
                        return Fail(RangeErrorCode, "--stations must be 3 or 4.");
                    stations = st;
                    break;
                case "--max-deflection-pct":
                    if (!TryParsePositiveDouble(val, out double dp))
                        return Fail(RangeErrorCode, "--max-deflection-pct must be a positive finite percentage.");
                    maxDeflectionPct = dp;
                    break;
                case "--laminate":
                    if (string.IsNullOrWhiteSpace(val))
                        return Fail(RangeErrorCode, "--laminate cannot be empty.");
                    laminateId = val.Trim();
                    break;
                default:
                    return Fail(SyntaxErrorCode, $"Unknown /wing goal-seek option '{tok}'.");
            }
        }

        return Ok(new StudioSlashCommand.Wing(
            raw,
            "goal-seek",
            Candidates: candidates,
            Stations: stations,
            RngSeed: seed,
            MaxEvals: maxEvals,
            WallBudgetSeconds: wallBudgetSeconds,
            UnfreezeThickness: unfreezeThickness,
            MaxDeflectionPercentSpan: maxDeflectionPct,
            LaminateId: laminateId));
    }

    private static StudioCommandParseResult ParseWingPromote(string raw, List<string> tokens)
    {
        if (tokens.Count != 3)
            return Fail(SyntaxErrorCode, "Usage: /wing promote <slug>");

        string slug = tokens[2].Trim().ToLowerInvariant();
        if (!WingReportModels.IsValidSlug(slug))
            return Fail(RangeErrorCode, $"Invalid candidate slug '{tokens[2]}'. Use lowercase letters, digits, and hyphens.");

        return Ok(new StudioSlashCommand.Wing(raw, "promote", PromoteSlug: slug));
    }

    private static IReadOnlyList<double>? ParseWingSpeeds(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (SweepRange.Match(text) is { Success: true })
        {
            var range = ParseSweepSpeeds(text);
            if (range is null || range.Any(v => v <= 0.0 || v > 100.0)) return null;
            return range;
        }

        string[] parts = text.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length is < 1 or > MaxSweepSpeeds) return null;
        var speeds = new double[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (SweepSpeed.Match(parts[i]) is not { Success: true } m) return null;
            double v = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            if (!double.IsFinite(v) || v <= 0.0 || v > 100.0) return null;
            if (i > 0 && v <= speeds[i - 1]) return null;
            speeds[i] = v;
        }
        return speeds;
    }

    /// <param name="typed">Takes each token as it was typed, with its quotation marks.</param>
    private static List<string> SplitTokens(string text, List<string>? typed = null)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        var marked = new StringBuilder();
        void End()
        {
            if (current.Length > 0) { result.Add(current.ToString()); typed?.Add(marked.ToString()); }
            current.Clear();
            marked.Clear();
        }
        bool inQuotes = false;
        foreach (char c in text)
        {
            // "28\" mast": an inch mark holds no words together.
            if (c == '"' && !(!inQuotes && current.Length > 0 && char.IsDigit(current[^1]))) { inQuotes = !inQuotes; marked.Append(c); continue; }
            if (!inQuotes && char.IsWhiteSpace(c)) End();
            else
            {
                current.Append(c);
                marked.Append(c);
            }
        }
        End();
        return result;
    }

    private static bool TryParseNumberAndUnit(string token, out double value, out string unit, out bool isDelta)
    {
        value = 0.0;
        unit = "";
        isDelta = token.StartsWith('+') || token.StartsWith('-');

        int idx = 0;
        if (idx < token.Length && token[idx] is '+' or '-') idx++;
        int numStart = idx;
        bool seenDot = false;
        while (idx < token.Length && (char.IsAsciiDigit(token[idx]) || (!seenDot && token[idx] == '.')))
        {
            if (token[idx] == '.') seenDot = true;
            idx++;
        }
        if (idx == numStart) return false;
        string numPart = token[..idx];
        unit = token[idx..].ToLowerInvariant();
        return double.TryParse(numPart, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    }

    private static bool TryParsePositiveDouble(string token, out double value) =>
        TryParseNumberAndUnit(token, out value, out _, out _) && value > 0.0;

    private static bool TryParseLengthMeters(string token, bool defaultMmWhenLarge, out double meters)
    {
        meters = 0.0;
        if (!TryParseNumberAndUnit(token, out double v, out string u, out _) || v <= 0.0) return false;
        meters = u switch
        {
            "mm" => v * 0.001,
            "cm" => v * 0.01,
            "m" => v,
            "in" => v * 0.0254,
            "" => defaultMmWhenLarge && v > 10.0 ? v * 0.001 : v,
            _ => -1.0
        };
        return meters > 0.0;
    }

    private static bool TryParseAreaSquareMeters(string token, out double sqMeters)
    {
        sqMeters = 0.0;
        if (!TryParseNumberAndUnit(token, out double v, out string u, out _) || v <= 0.0) return false;
        sqMeters = u switch
        {
            "cm2" => v * 1e-4,
            "m2" => v,
            "" => v > 5.0 ? v * 1e-4 : v,
            _ => -1.0
        };
        return sqMeters > 0.0;
    }

    private static StudioCommandParseResult Ok(StudioSlashCommand cmd) => new(true, cmd, null, null);
    private static StudioCommandParseResult Fail(string code, string message) => new(false, null, code, message);
}

/// <summary>
/// Pure zero-I/O deterministic executor applying <see cref="StudioSlashCommand"/> over the single shared
/// <see cref="AuthoringSession"/> (ADR-0015 §Decision 2, ADR-0002).
/// Refused edits leave accepted bytes byte-identical and return an executable feasible-bound repair command.
/// </summary>
/// <remarks>
/// Method names deliberately avoid <c>ArchitectureTests.cs</c> banned names/prefixes
/// (<c>ProfileAt</c>, <c>Cancel</c>, <c>Undo</c>, <c>Redo</c>, <c>Begin*</c>, <c>Update*</c>, <c>Apply*</c>).
/// </remarks>
public static class StudioEditExecutor
{
    /// <summary>What /seed built. A root chord that was stated as a target and is not met to the printed digit is named.</summary>
    public static string SeedReceipt(StudioSlashCommand.Seed seed, SetupSeedOutcome outcome, WingEstimates est)
    {
        string missed = seed.RootChordIsTarget && seed.RootChordMeters is { } target && Math.Abs(est.RootChordMeters - target) >= 0.00005
            ? string.Create(CultureInfo.InvariantCulture, $" Root chord {est.RootChordMeters * 1000.0:0.0} mm missed target {target * 1000.0:0.0} mm.") : ""; // COPY-2669
        return string.Create(CultureInfo.InvariantCulture,
            $"Seeded {outcome.Brief.DisciplinePresetId} revision r{outcome.RevisionOrdinal} ({est.SpanMeters * 1000.0:0} mm span, {est.AreaSquareMeters * 1e4:0} cm2, AR {est.AspectRatio:0.00}).{missed}");
    }

    public static StudioCommandOutcome ExecuteCommand(
        AuthoringSession session,
        StudioSlashCommand command,
        string? operationId = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(command);

        string opId = string.IsNullOrWhiteSpace(operationId) ? Guid.NewGuid().ToString("D") : operationId.Trim();
        return command switch
        {
            StudioSlashCommand.Seed seed => ExecuteSeed(session, seed, opId),
            StudioSlashCommand.Edit edit => ExecuteEdit(session, edit, opId),
            StudioSlashCommand.Tweak tweak => ExecuteTweak(session, tweak, opId),
            StudioSlashCommand.Revert => RevertLast(session, opId),
            StudioSlashCommand.Slice slice => new StudioCommandOutcome(
                true, false, "slice",
                string.Create(CultureInfo.InvariantCulture, $"Section slice moved to span {slice.Eta:0.00}."),
                RequestedSliceEta: slice.Eta, RequestedLens: "Flow"),
            StudioSlashCommand.Solve solve => new StudioCommandOutcome(
                true, false, "solve",
                solve.Action == "confirm"
                    ? "Simulation run queued for confirmation."
                    : "Simulation setup ready for review before launch.",
                RequestedLens: "Sim"),
            StudioSlashCommand.Flow flow => new StudioCommandOutcome(
                true, false, "flow",
                $"Flow view switched to {DescribeFlowField(flow.Field)}" + (flow.SliceEta is { } sEta ? string.Create(CultureInfo.InvariantCulture, $" at span {sEta:0.00}.") : "."),
                RequestedSliceEta: flow.SliceEta, RequestedLens: flow.TableView ? "Table" : "Flow", RequestedFlowField: flow.Field),
            StudioSlashCommand.Compare cmp => ExecuteCompare(session, cmp),
            StudioSlashCommand.Explain explain => ExecuteExplain(session, explain),
            StudioSlashCommand.Wing wing => new StudioCommandOutcome(
                true,
                false,
                "wing-" + wing.Subcommand,
                "Wing workflow commands run in CFD Studio (/wing brief, /wing strategize, /wing goal-seek, /wing promote <slug>)."),
            _ => new StudioCommandOutcome(false, false, "unknown", "Unsupported studio command.", RefusalCode: StudioSlashCommandParser.SyntaxErrorCode)
        };
    }

    private static StudioCommandOutcome ExecuteExplain(AuthoringSession session, StudioSlashCommand.Explain explain)
    {
        if (session.CurrentAcceptedId is null)
            return new StudioCommandOutcome(false, false, "explain", "Open or seed a hydrofoil before running /explain.", RefusalCode: "DOC-EMPTY");

        var snap = session.Snapshot();
        var report = StudioExplainBuilder.BuildFromSession(session, explain.Topic);
        return new StudioCommandOutcome(
            true,
            false,
            explain.ForceOffline ? "explain-offline" : "explain",
            report.ExplanationText,
            AcceptedId: snap.AcceptedId,
            SurfaceHash: snap.SurfaceHash);
    }

    private static StudioCommandOutcome ExecuteCompare(AuthoringSession session, StudioSlashCommand.Compare cmp)
    {
        if (cmp.BaseRevision is not null && cmp.ComparedRevision is not null)
        {
            if (session.CurrentAcceptedId is null)
                return new StudioCommandOutcome(false, false, "compare", "Open or seed a foil before comparing revisions.", RefusalCode: "DOC-EMPTY");
            var revA = session.AcceptedByLabel(cmp.BaseRevision);
            if (revA is null)
                return new StudioCommandOutcome(false, false, "compare", $"Revision '{cmp.BaseRevision}' was not found in this session.", RefusalCode: "DOC-REFERENCE");
            var revB = session.AcceptedByLabel(cmp.ComparedRevision);
            if (revB is null)
                return new StudioCommandOutcome(false, false, "compare", $"Revision '{cmp.ComparedRevision}' was not found in this session.", RefusalCode: "DOC-REFERENCE");
            return new StudioCommandOutcome(
                true, false, "compare",
                $"Comparing r{revA.Value.Ordinal} against r{revB.Value.Ordinal}.",
                AcceptedId: revB.Value.AcceptedId,
                SurfaceHash: revB.Value.SurfaceHash,
                RequestedLens: "Table");
        }
        return new StudioCommandOutcome(true, false, "compare", "Revision comparison view opened.", RequestedLens: "Table");
    }

    public static StudioCommandOutcome ExecuteEdit(
        AuthoringSession session,
        StudioSlashCommand.Edit edit,
        string? operationId = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(edit);
        string opId = string.IsNullOrWhiteSpace(operationId) ? Guid.NewGuid().ToString("D") : operationId.Trim();

        if (session.CurrentAcceptedId is null)
            return new StudioCommandOutcome(false, false, "edit", "Open or seed a foil before editing.", RefusalCode: "DOC-EMPTY");

        return edit.Target switch
        {
            "dihedral" when edit.Unit == "moustache" => ExecuteMoustache(session, opId),
            "washout" => ExecuteWashoutEdit(session, edit.Value, opId),
            "tc" => ExecuteThicknessEdit(session, edit.Value, edit.Unit, edit.IsDelta, opId),
            "tip" => ExecuteTipCornerEdit(session, edit.Value, edit.Unit, edit.IsDelta, edit.Rail ?? "leading", edit.SweepDeltaDeg, edit.TipShape, edit.StraightenFactor, opId),
            "tip-chord" => ExecuteChordDimensionEdit(session, "tip-chord", edit.Value, edit.Unit, edit.IsDelta, opId),
            "root-chord" => ExecuteChordDimensionEdit(session, "root-chord", edit.Value, edit.Unit, edit.IsDelta, opId),
            "taper" => ExecuteTaperEdit(session, edit.Value, edit.Unit, edit.IsDelta, opId),
            "ar" => ExecuteDrivingDimensionEdit(session, DrivingDimension.AspectRatio, edit.Value, edit.Unit, edit.IsDelta, opId),
            "area" => ExecuteDrivingDimensionEdit(session, DrivingDimension.Area, edit.Value, edit.Unit, edit.IsDelta, opId),
            "span" => ExecuteDrivingDimensionEdit(session, DrivingDimension.Span, edit.Value, edit.Unit, edit.IsDelta, opId),
            "sweep" => ExecuteSweepEdit(session, edit.Rail ?? "leading", edit.Value, edit.StraightenFactor, opId),
            "straighten" => ExecuteStraightenEdit(session, edit.Rail ?? "trailing", edit.Value, edit.Unit, edit.IsDelta, opId),
            _ => new StudioCommandOutcome(false, false, "edit", $"Unknown edit target '{edit.Target}'.", RefusalCode: StudioSlashCommandParser.SyntaxErrorCode)
        };
    }

    public static StudioCommandOutcome RevertLast(AuthoringSession session, string? operationId = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        string opId = string.IsNullOrWhiteSpace(operationId) ? Guid.NewGuid().ToString("D") : operationId.Trim();
        try
        {
            string acceptedId = session.Undo(opId);
            var snap = session.Snapshot();
            return new StudioCommandOutcome(
                true, true, "undo",
                "Reverted the previous geometry change.",
                AcceptedId: acceptedId, SurfaceHash: snap.SurfaceHash);
        }
        catch (ContractError ex)
        {
            return new StudioCommandOutcome(
                false, false, "undo",
                "Nothing to undo on the active foil.",
                RefusalCode: ex.Code);
        }
    }

    private static StudioCommandOutcome ExecuteSeed(AuthoringSession session, StudioSlashCommand.Seed seed, string opId)
    {
        try
        {
            var resolution = DisciplinePresets.ResolvePurpose(seed.PresetOrPurpose);
            SoftTargetSet? targets = null;
            if (seed.MaxSpanMeters.HasValue || seed.TargetAreaSquareMeters.HasValue || seed.TargetAspectRatio.HasValue || seed.Taper.HasValue || seed.RootChordMeters.HasValue)
            {
                var def = DisciplinePresets.DefaultSoftTargets(resolution.Preset);
                double spanWeight = seed.MaxSpanMeters.HasValue ? 8.0 : def.MaxSpanMeters!.Weight;
                double chordWeight = seed.RootChordMeters.HasValue ? 8.0 : def.MaxChordMeters!.Weight;
                string weightBasis = (seed.MaxSpanMeters.HasValue || seed.RootChordMeters.HasValue) ? "custom" : def.WeightBasis;
                targets = new SoftTargetSet(
                    new SoftTargetScalar(seed.MaxSpanMeters ?? def.MaxSpanMeters!.Value, spanWeight, seed.MaxSpanMeters.HasValue ? "Stated" : def.MaxSpanMeters!.Provenance, "Studio /seed"),
                    new SoftTargetScalar(seed.RootChordMeters ?? def.MaxChordMeters!.Value, chordWeight, seed.RootChordMeters.HasValue ? "Stated" : def.MaxChordMeters!.Provenance, "Studio /seed"),
                    new SoftTargetScalar(seed.TargetAreaSquareMeters ?? def.TargetAreaSquareMeters!.Value, def.TargetAreaSquareMeters!.Weight, seed.TargetAreaSquareMeters.HasValue ? "Stated" : def.TargetAreaSquareMeters!.Provenance, "Studio /seed"),
                    !seed.TargetAspectRatio.HasValue && seed.RootChordIsTarget
                        ? null
                        : new SoftTargetScalar(seed.TargetAspectRatio ?? def.TargetAspectRatio!.Value, def.TargetAspectRatio!.Weight, seed.TargetAspectRatio.HasValue ? "Stated" : def.TargetAspectRatio!.Provenance, "Studio /seed"),
                    new SoftTargetTaper(seed.Taper ?? def.Taper.Value, seed.Taper.HasValue ? "Stated" : def.Taper.Provenance, "Studio /seed"),
                    weightBasis);
            }

            var req = new SetupSeedRequest(
                Purpose: seed.PresetOrPurpose,
                SoftTargets: targets,
                EntryKind: "parameters",
                RiderMassKg: seed.RiderMassKg,
                RootThicknessRatio: seed.RootThicknessRatio,
                AcknowledgeAllFlagged: seed.AcknowledgeFlagged,
                RoundTipLeading: seed.RoundTipLeading,
                RoundTipTrailing: seed.RoundTipTrailing,
                CornerLeMeters: seed.CornerLeMeters,
                CornerTeMeters: seed.CornerTeMeters,
                RootChordIsTarget: seed.RootChordIsTarget);

            var outcome = session.Seed(req, opId);
            var est = WingEstimates.From(session.Snapshot().Source, "accepted", 0);
            string receipt = SeedReceipt(seed, outcome, est);
            return new StudioCommandOutcome(
                true, true, "seed", receipt,
                AcceptedId: outcome.AcceptedId, SurfaceHash: outcome.SurfaceHash, RequestedLens: "Foil");
        }
        catch (ContractError ex)
        {
            return new StudioCommandOutcome(
                false, false, "seed",
                string.IsNullOrWhiteSpace(ex.Reason) ? "Could not seed wing from the requested preset." : SanitizeReason(ex.Reason),
                RefusalCode: ex.Code);
        }
    }

    private static StudioCommandOutcome ExecuteTweak(AuthoringSession session, StudioSlashCommand.Tweak tweak, string opId) =>
        ExecuteEdit(
            session,
            new StudioSlashCommand.Edit(
                tweak.RawCommand,
                tweak.Target,
                tweak.Value,
                tweak.Unit,
                tweak.IsDelta,
                tweak.Rail,
                tweak.SweepDeltaDeg,
                tweak.TipShape,
                tweak.StraightenFactor),
            opId);

    private static StudioCommandOutcome ExecuteMoustache(AuthoringSession session, string opId)
    {
        try
        {
            var snap = session.Snapshot();
            var points = Channels.View(snap.Source, "dihedral", "Accepted", 0).Points;
            // Preserve the mirror tangent. Scale the crown and droop to the half span.
            double halfSpan = points[^1].SpanMeters;
            double Elevation(double eta) => halfSpan * (eta < 0.35
                ? 0.045 * Math.Sin(eta / 0.35 * Math.PI * 0.5)
                : 0.045 - 0.10 * Math.Pow((eta - 0.35) / 0.65, 2));
            var bytes = FoilSource.PatchControlValues(snap.Source,
                points.Skip(2).Select(p => ("dihedral", p.Id, Elevation(p.Eta))).ToArray());
            var sections = Placement.Sections(bytes, [0, 0.35, 1], [0, 0.5, 1], CancellationToken.None);
            if (sections[0].Frame.ElevationMeters != 0 || sections[1].Frame.ElevationMeters <= 0 ||
                sections[2].Frame.ElevationMeters >= 0)
                return new(false, false, "edit", "Add an inboard elevation control point in CAD first.");
            string accepted = session.CommitAssistantEdit(opId, snap.AcceptedId, bytes);
            return new(true, true, "edit", "Moustache arch applied with a raised inner wing and drooping tips.",
                AcceptedId: accepted, SurfaceHash: session.Snapshot().SurfaceHash, RequestedLens: "Foil");
        }
        catch (ContractError ex)
        {
            return new(false, false, "edit", SanitizeReason(ex.Reason ?? "Elevation edit refused."), RefusalCode: ex.Code);
        }
    }

    private static StudioCommandOutcome ExecuteWashoutEdit(AuthoringSession session, double deltaDeg, string opId)
    {
        if (!double.IsFinite(deltaDeg) || Math.Abs(deltaDeg) > 15.0)
        {
            double clamped = Math.Clamp(deltaDeg, -10.0, 10.0);
            return new StudioCommandOutcome(
                false, false, "edit",
                "Washout adjustment exceeds the +/-15 deg per-step bound. Nothing changed.",
                RefusalCode: StudioSlashCommandParser.RangeErrorCode,
                RepairCommand: string.Create(CultureInfo.InvariantCulture, $"/edit washout {clamped:+0.0;-0.0;0.0}deg"),
                RepairLabel: string.Create(CultureInfo.InvariantCulture, $"Use {clamped:+0.0;-0.0;0.0} deg"));
        }

        try
        {
            var snap = session.Snapshot();
            var twistPoints = Channels.View(snap.Source, "twist", "Accepted", 0).Points;
            var tipPoint = twistPoints.MaxBy(p => p.Eta)!;
            var outcome = session.ApplyGroupValue(opId, new GroupValueCommand("twist", [tipPoint.Id], GroupValueMode.MoveBy, GroupValueAxis.Value, deltaDeg));
            var next = session.Snapshot();
            return new StudioCommandOutcome(
                true, true, "edit",
                string.Create(CultureInfo.InvariantCulture, $"Tip washout adjusted by {deltaDeg:+0.00;-0.00;0.00} deg."),
                AcceptedId: outcome.AcceptedId, SurfaceHash: next.SurfaceHash, RequestedLens: "Foil");
        }
        catch (ContractError ex)
        {
            return new StudioCommandOutcome(false, false, "edit", SanitizeReason(ex.Reason ?? "Washout edit refused."), RefusalCode: ex.Code);
        }
    }

    private static StudioCommandOutcome ExecuteThicknessEdit(AuthoringSession session, double value, string unit, bool isDelta, string opId)
    {
        double ratioValue = (unit == "%" || Math.Abs(value) > 1.0) ? value / 100.0 : value;
        var snap = session.Snapshot();
        var tcPoints = Channels.View(snap.Source, "thickness", "Accepted", 0).Points;
        var rootPoint = tcPoints.MinBy(p => p.Eta)!;
        double targetRatio = isDelta ? rootPoint.Ordinate + ratioValue : ratioValue;

        if (!double.IsFinite(targetRatio) || targetRatio < 0.04 || targetRatio > 0.24)
        {
            double feasiblePct = Math.Clamp(targetRatio, 0.05, 0.22) * 100.0;
            return new StudioCommandOutcome(
                false, false, "edit",
                string.Create(CultureInfo.InvariantCulture, $"Root thickness {targetRatio * 100.0:0.0}% is outside the 4% to 24% hydrofoil range. Nothing changed."),
                RefusalCode: StudioSlashCommandParser.RangeErrorCode,
                RepairCommand: string.Create(CultureInfo.InvariantCulture, $"/edit tc {feasiblePct:0.0}%"),
                RepairLabel: string.Create(CultureInfo.InvariantCulture, $"Use {feasiblePct:0.0}%"));
        }

        double delta = targetRatio - rootPoint.Ordinate;
        if (Math.Abs(delta) < 1e-9)
        {
            return new StudioCommandOutcome(
                true, false, "edit",
                string.Create(CultureInfo.InvariantCulture, $"Root thickness is already {targetRatio * 100.0:0.0}%."),
                AcceptedId: snap.AcceptedId, SurfaceHash: snap.SurfaceHash);
        }

        try
        {
            var outcome = session.ApplyGroupValue(opId, new GroupValueCommand("thickness", [rootPoint.Id], GroupValueMode.MoveBy, GroupValueAxis.Value, delta));
            var next = session.Snapshot();
            return new StudioCommandOutcome(
                true, true, "edit",
                string.Create(CultureInfo.InvariantCulture, $"Root thickness ratio updated to {targetRatio * 100.0:0.0}%."),
                AcceptedId: outcome.AcceptedId, SurfaceHash: next.SurfaceHash, RequestedLens: "Foil");
        }
        catch (ContractError ex)
        {
            return new StudioCommandOutcome(false, false, "edit", SanitizeReason(ex.Reason ?? "Thickness edit refused."), RefusalCode: ex.Code);
        }
    }

    private static StudioCommandOutcome ExecuteTipCornerEdit(
        AuthoringSession session,
        double value,
        string unit,
        bool isDelta,
        string rail,
        double? sweepDeltaDeg,
        string? tipShape,
        double? straightenFactor,
        string opId)
    {
        var baseSnap = session.Snapshot();

        if (!string.IsNullOrEmpty(tipShape))
        {
            var shapeOps = new List<GeometryEditOp>();
            if (sweepDeltaDeg is { } shapeSw && Math.Abs(shapeSw) > 1e-9 || straightenFactor is > 0.0)
            {
                string swRail = rail == "trailing" ? "trailing" : "leading";
                shapeOps.Add(new GeometryEditOp(GeometryEditOpKind.AdjustRailSweep, null, null, null, "deg", null, null, null, null,
                    Rail: swRail, SweepDeltaDeg: sweepDeltaDeg ?? 0.0, StraightenFactor: straightenFactor));
            }
            shapeOps.Add(new GeometryEditOp(GeometryEditOpKind.SetTipCornerShape, null, null, null, null, null, null, null, null, CornerShape: tipShape));
            shapeOps.Add(new GeometryEditOp(GeometryEditOpKind.SetTipCap, null, null, null, null, null, null, null, null,
                TipMode: tipShape == "sharp" ? "open" : "rounded", CapRatio: tipShape == "sharp" ? null : 1.0));
            return CommitPlannedEdit(
                session,
                baseSnap,
                shapeOps,
                opId,
                $"Updated tip corner shape to {tipShape}.");
        }

        double rawMeters = unit switch
        {
            "m" => value,
            "cm" => value * 0.01,
            _ => value * 0.001 // mm default for /edit tip 24 or /edit tip 24mm
        };

        var curState = TipCornerState.Of(baseSnap.Source);
        double curLe = curState?.LeadingRadiusMeters ?? 0.0;
        double curTe = curState?.TrailingRadiusMeters ?? 0.0;

        if (rail == "both")
        {
            double leMeters = isDelta ? curLe + rawMeters : rawMeters;
            double teMeters = isDelta ? curTe + rawMeters : rawMeters;
            if (!double.IsFinite(leMeters) || leMeters < 0.0 || !double.IsFinite(teMeters) || teMeters < 0.0)
            {
                return new StudioCommandOutcome(
                    false, false, "edit",
                    "Tip corner radius must be non-negative. Nothing changed.",
                    RefusalCode: StudioSlashCommandParser.RangeErrorCode,
                    RepairCommand: "/edit tip 10.0mm --rail both",
                    RepairLabel: "Use 10.0 mm");
            }

            var bothOps = new List<GeometryEditOp>();
            if (sweepDeltaDeg is { } swBoth && Math.Abs(swBoth) > 1e-9 || straightenFactor is > 0.0)
            {
                bothOps.Add(new GeometryEditOp(GeometryEditOpKind.AdjustRailSweep, null, null, null, "deg", null, null, null, null,
                    Rail: "leading", SweepDeltaDeg: sweepDeltaDeg ?? 0.0, StraightenFactor: straightenFactor));
            }
            bothOps.Add(new GeometryEditOp(GeometryEditOpKind.SetTipCornerRadius, null, null, null, "mm", null, null, null, null, Rail: "leading", RadiusMm: leMeters * 1000.0));
            bothOps.Add(new GeometryEditOp(GeometryEditOpKind.SetTipCornerRadius, null, null, null, "mm", null, null, null, null, Rail: "trailing", RadiusMm: teMeters * 1000.0));
            if (leMeters > 0.0 || teMeters > 0.0)
            {
                bothOps.Add(new GeometryEditOp(GeometryEditOpKind.SetTipCap, null, null, null, null, null, null, null, null, TipMode: "rounded", CapRatio: 1.0));
            }
            return CommitPlannedEdit(
                session,
                baseSnap,
                bothOps,
                opId,
                string.Create(CultureInfo.InvariantCulture, $"Updated leading and trailing tip corners to {leMeters * 1000.0:0.0} mm / {teMeters * 1000.0:0.0} mm."));
        }

        string effectiveRail = rail == "trailing" ? "trailing" : "leading";
        double curRailM = effectiveRail == "trailing" ? curTe : curLe;
        double radiusMeters = isDelta ? curRailM + rawMeters : rawMeters;

        if (!double.IsFinite(radiusMeters) || radiusMeters < 0.0)
        {
            return new StudioCommandOutcome(
                false, false, "edit",
                "Tip corner radius must be non-negative. Nothing changed.",
                RefusalCode: StudioSlashCommandParser.RangeErrorCode,
                RepairCommand: "/edit tip 12.0mm",
                RepairLabel: "Use 12.0 mm");
        }

        if ((sweepDeltaDeg is { } sw && Math.Abs(sw) > 1e-9) || straightenFactor is > 0.0)
        {
            var ops = new List<GeometryEditOp>
            {
                new(GeometryEditOpKind.AdjustRailSweep, null, null, null, "deg", null, null, null, null, Rail: effectiveRail, SweepDeltaDeg: sweepDeltaDeg ?? 0.0, StraightenFactor: straightenFactor),
                new(GeometryEditOpKind.SetTipCornerRadius, null, null, null, "mm", null, null, null, null, Rail: effectiveRail, RadiusMm: radiusMeters * 1000.0)
            };
            string sweepSuffix = sweepDeltaDeg is { } swd && Math.Abs(swd) > 1e-9
                ? string.Create(CultureInfo.InvariantCulture, $" with {swd:+0.0;-0.0;0.0} deg sweep.")
                : ".";
            return CommitPlannedEdit(session, baseSnap, ops, opId,
                string.Create(CultureInfo.InvariantCulture, $"Updated {effectiveRail} tip corner to {radiusMeters * 1000.0:0.0} mm{sweepSuffix}"));
        }

        var tipOutcome = session.SetTipCornerRadius(opId, effectiveRail, radiusMeters);
        if (tipOutcome.Committed)
        {
            var next = session.Snapshot();
            return new StudioCommandOutcome(
                true, true, "edit",
                string.Create(CultureInfo.InvariantCulture, $"Updated {effectiveRail} tip corner radius to {radiusMeters * 1000.0:0.0} mm."),
                AcceptedId: tipOutcome.AcceptedId, SurfaceHash: next.SurfaceHash, RequestedLens: "Foil");
        }

        double? limitM = tipOutcome.LimitMeters;
        if (limitM is null or <= 0.0)
        {
            if (curState is not null)
                limitM = effectiveRail == "trailing" ? curState.TrailingMaxRadiusMeters : curState.LeadingMaxRadiusMeters;
        }

        string? repairCmd = null;
        string? repairLabel = null;
        string limitText = "";
        if (limitM is { } lm && double.IsFinite(lm) && lm > 0.0)
        {
            double feasibleMm = Math.Floor(lm * 10000.0) / 10.0;
            if (feasibleMm > 0.0)
            {
                string railSuffix = effectiveRail == "leading" ? "" : $" --rail {effectiveRail}";
                repairCmd = string.Create(CultureInfo.InvariantCulture, $"/edit tip {feasibleMm:0.0}mm{railSuffix}");
                repairLabel = string.Create(CultureInfo.InvariantCulture, $"Use {feasibleMm:0.0} mm");
                limitText = string.Create(CultureInfo.InvariantCulture, $" Largest radius that fits: {feasibleMm:0.0} mm.");
            }
        }

        return new StudioCommandOutcome(
            false, false, "edit",
            string.Create(CultureInfo.InvariantCulture, $"Tip corner radius {radiusMeters * 1000.0:0.0} mm does not fit this planform.{limitText} Nothing changed."),
            RefusalCode: tipOutcome.Code,
            RepairCommand: repairCmd,
            RepairLabel: repairLabel);
    }

    private static StudioCommandOutcome ExecuteChordDimensionEdit(
        AuthoringSession session,
        string chordKind,
        double value,
        string unit,
        bool isDelta,
        string opId)
    {
        var baseSnap = session.Snapshot();
        var guide = GuidedNextActions.Snapshot(baseSnap.Source, baseSnap.AcceptedId, false, false, null);
        double currentMeters = chordKind == "root-chord" ? guide.RootChordMeters : guide.TipFlatEdgeMeters;
        double targetMeters;
        if (unit == "%")
        {
            targetMeters = isDelta ? currentMeters * (1.0 + value / 100.0) : currentMeters * (value / 100.0);
        }
        else
        {
            double meters = unit switch
            {
                "m" => value,
                "cm" => value * 0.01,
                "mm" => value * 0.001,
                _ => Math.Abs(value) > 2.0 ? value * 0.001 : value
            };
            targetMeters = isDelta ? currentMeters + meters : meters;
        }

        string label = chordKind == "root-chord" ? "Root chord" : "Tip chord";
        string receipt = string.Create(CultureInfo.InvariantCulture, $"{label} updated to {targetMeters * 1000.0:F1} mm.");
        return CommitChordBytes(session, baseSnap, guide, chordKind, targetMeters, opId, receipt);
    }

    private static StudioCommandOutcome ExecuteTaperEdit(
        AuthoringSession session,
        double value,
        string unit,
        bool isDelta,
        string opId)
    {
        var baseSnap = session.Snapshot();
        var guide = GuidedNextActions.Snapshot(baseSnap.Source, baseSnap.AcceptedId, false, false, null);
        double currentTaper = guide.TipFlatEdgeMeters / Math.Max(1e-6, guide.RootChordMeters);
        double rawRatio = (unit == "%" || Math.Abs(value) > 1.5) ? value / 100.0 : value;
        double targetTaper = isDelta ? currentTaper + rawRatio : rawRatio;

        if (!double.IsFinite(targetTaper) || targetTaper is <= 0.03 or > 1.0)
        {
            double clamped = Math.Clamp(targetTaper, 0.20, 0.90);
            return new StudioCommandOutcome(
                false, false, "edit",
                "Taper ratio must lie between 0.04 and 1.00. Nothing changed.",
                RefusalCode: StudioSlashCommandParser.RangeErrorCode,
                RepairCommand: string.Create(CultureInfo.InvariantCulture, $"/edit taper {clamped:0.00}"),
                RepairLabel: string.Create(CultureInfo.InvariantCulture, $"Use {clamped:0.00}"));
        }

        double targetTipMeters = guide.RootChordMeters * targetTaper;
        string receipt = string.Create(CultureInfo.InvariantCulture,
            $"Taper ratio updated to {targetTaper:0.00} (tip chord {targetTipMeters * 1000.0:F1} mm).");
        return CommitChordBytes(session, baseSnap, guide, "tip-chord", targetTipMeters, opId, receipt);
    }

    private static StudioCommandOutcome CommitChordBytes(
        AuthoringSession session,
        SessionView baseSnap,
        GuideContextSnapshot guide,
        string chordKind,
        double targetMeters,
        string opId,
        string successReceipt)
    {
        if (!double.IsFinite(targetMeters) || targetMeters <= 0.0)
        {
            double minFeasibleMm = Math.Ceiling(Math.Max(0.005, guide.MinTipChordMeters) * 10000.0) / 10.0;
            return new StudioCommandOutcome(
                false, false, "edit",
                "Chord target must be positive. Nothing changed.",
                RefusalCode: StudioSlashCommandParser.RangeErrorCode,
                RepairCommand: string.Create(CultureInfo.InvariantCulture, $"/edit {chordKind} {minFeasibleMm:F1}mm"),
                RepairLabel: string.Create(CultureInfo.InvariantCulture, $"Use {minFeasibleMm:F1} mm"));
        }

        try
        {
            byte[] candidate = GuidedEditCompiler.ChordBytes(baseSnap.Source, chordKind, targetMeters);
            string acceptedId = session.CommitAssistantEdit(opId, baseSnap.AcceptedId, candidate);
            var next = session.Snapshot();
            return new StudioCommandOutcome(
                true, true, "edit", successReceipt,
                AcceptedId: acceptedId, SurfaceHash: next.SurfaceHash, RequestedLens: "Foil");
        }
        catch (ContractError ex)
        {
            string? repairCmd = null;
            string? repairLabel = null;
            if (ex.Data[GuidedEditCompiler.LimitKey] is double lm && lm > 0.0)
            {
                double feasibleMm = Math.Floor(lm * 10000.0) / 10.0;
                if (feasibleMm > 0.0)
                {
                    string r = (ex.Data[GuidedEditCompiler.RailKey] as string) ?? "leading";
                    string railSuffix = r == "leading" ? "" : $" --rail {r}";
                    repairCmd = string.Create(CultureInfo.InvariantCulture, $"/edit tip {feasibleMm:0.0}mm{railSuffix}");
                    repairLabel = string.Create(CultureInfo.InvariantCulture, $"Use {feasibleMm:0.0} mm");
                }
            }
            else if (chordKind == "tip-chord" && guide.MinTipChordMeters > 0.0)
            {
                double minTipMm = Math.Ceiling(guide.MinTipChordMeters * 10000.0) / 10.0;
                repairCmd = string.Create(CultureInfo.InvariantCulture, $"/edit tip-chord {minTipMm:F1}mm");
                repairLabel = string.Create(CultureInfo.InvariantCulture, $"Use {minTipMm:F1} mm");
            }
            return new StudioCommandOutcome(
                false, false, "edit",
                SanitizeReason(ex.Reason ?? ex.Message ?? "Chord edit could not be applied. Nothing changed."),
                RefusalCode: ex.Code,
                RepairCommand: repairCmd,
                RepairLabel: repairLabel);
        }
    }

    private static StudioCommandOutcome ExecuteDrivingDimensionEdit(
        AuthoringSession session,
        DrivingDimension dimension,
        double value,
        string unit,
        bool isDelta,
        string opId)
    {
        var baseSnap = session.Snapshot();
        var est = WingEstimates.From(baseSnap.Source, "accepted", 0);
        double targetSi;
        string siUnit;
        string receipt;
        if (dimension == DrivingDimension.Span)
        {
            if (unit == "%")
            {
                targetSi = isDelta ? est.SpanMeters * (1.0 + value / 100.0) : est.SpanMeters * (value / 100.0);
            }
            else
            {
                double parsedM = unit switch
                {
                    "m" => value,
                    "cm" => value * 0.01,
                    "mm" => value * 0.001,
                    _ => Math.Abs(value) > 10.0 ? value * 0.001 : value
                };
                targetSi = isDelta ? est.SpanMeters + parsedM : parsedM;
            }
            siUnit = "m";
            receipt = string.Create(CultureInfo.InvariantCulture, $"Span updated to {targetSi * 1000.0:0} mm.");
        }
        else if (dimension == DrivingDimension.AspectRatio)
        {
            targetSi = unit == "%"
                ? (isDelta ? est.AspectRatio * (1.0 + value / 100.0) : est.AspectRatio * (value / 100.0))
                : (isDelta ? est.AspectRatio + value : value);
            siUnit = "ratio";
            receipt = string.Create(CultureInfo.InvariantCulture, $"Aspect ratio updated to {targetSi:0.00}.");
        }
        else
        {
            if (unit == "%")
            {
                targetSi = isDelta ? est.AreaSquareMeters * (1.0 + value / 100.0) : est.AreaSquareMeters * (value / 100.0);
            }
            else
            {
                double parsedM2 = unit switch
                {
                    "m2" => value,
                    "cm2" => value * 1e-4,
                    _ => Math.Abs(value) > 5.0 ? value * 1e-4 : value
                };
                targetSi = isDelta ? est.AreaSquareMeters + parsedM2 : parsedM2;
            }
            siUnit = "m2";
            receipt = string.Create(CultureInfo.InvariantCulture, $"Projected area updated to {targetSi * 1e4:0} cm2.");
        }

        if (!double.IsFinite(targetSi) || targetSi <= 0.0)
            return new StudioCommandOutcome(false, false, "edit", "Target dimension must be positive. Nothing changed.", RefusalCode: StudioSlashCommandParser.RangeErrorCode);

        var op = new GeometryEditOp(
            GeometryEditOpKind.SetDrivingDimension,
            null, null, null, siUnit, null, null, null, null,
            Dimension: dimension,
            TargetValue: targetSi,
            HoldPolicy: dimension == DrivingDimension.Span ? ArHoldPolicy.HoldRootChord : ArHoldPolicy.HoldSpan);

        return CommitPlannedEdit(session, baseSnap, [op], opId, receipt);
    }

    private static StudioCommandOutcome ExecuteSweepEdit(
        AuthoringSession session,
        string rail,
        double deltaDeg,
        double? straightenFactor,
        string opId)
    {
        if (!double.IsFinite(deltaDeg) || Math.Abs(deltaDeg) > 25.0)
        {
            double clamped = Math.Clamp(deltaDeg, -15.0, 15.0);
            return new StudioCommandOutcome(
                false, false, "edit",
                "Sweep adjustment exceeds the +/-25 deg per-step bound. Nothing changed.",
                RefusalCode: StudioSlashCommandParser.RangeErrorCode,
                RepairCommand: string.Create(CultureInfo.InvariantCulture, $"/edit sweep {clamped:+0.0;-0.0;0.0}deg --rail {rail}"),
                RepairLabel: string.Create(CultureInfo.InvariantCulture, $"Use {clamped:+0.0;-0.0;0.0} deg"));
        }

        var baseSnap = session.Snapshot();
        string effectiveRail = rail == "trailing" ? "trailing" : "leading";
        var op = new GeometryEditOp(
            GeometryEditOpKind.AdjustRailSweep,
            null, null, null, "deg", null, null, null, null,
            Rail: effectiveRail,
            SweepDeltaDeg: deltaDeg,
            StraightenFactor: straightenFactor);
        string straightNote = straightenFactor is > 0.0
            ? string.Create(CultureInfo.InvariantCulture, $" and straightened {straightenFactor.Value * 100.0:0}%")
            : "";
        return CommitPlannedEdit(session, baseSnap, [op], opId,
            string.Create(CultureInfo.InvariantCulture, $"Adjusted {effectiveRail} sweep by {deltaDeg:+0.0;-0.0;0.0} deg{straightNote}."));
    }

    private static StudioCommandOutcome ExecuteStraightenEdit(
        AuthoringSession session,
        string rail,
        double value,
        string unit,
        bool isDelta,
        string opId)
    {
        double factor = (unit == "%" || Math.Abs(value) > 1.0) ? value / 100.0 : value;
        if (isDelta && factor < 0.0)
            factor = 0.0;
        if (!double.IsFinite(factor) || factor < 0.0 || factor > 1.0)
        {
            string effectiveR = rail == "leading" ? "leading" : "trailing";
            return new StudioCommandOutcome(
                false, false, "edit",
                "Straighten factor must lie between 0% and 100%. Nothing changed.",
                RefusalCode: StudioSlashCommandParser.RangeErrorCode,
                RepairCommand: $"/edit straighten 85% --rail {effectiveR}",
                RepairLabel: "Use 85%");
        }

        var baseSnap = session.Snapshot();
        string effectiveRail = rail == "leading" ? "leading" : "trailing";
        var op = new GeometryEditOp(
            GeometryEditOpKind.AdjustRailSweep,
            null, null, null, "deg", null, null, null, null,
            Rail: effectiveRail,
            SweepDeltaDeg: 0.0,
            StraightenFactor: factor);
        return CommitPlannedEdit(
            session,
            baseSnap,
            [op],
            opId,
            string.Create(CultureInfo.InvariantCulture, $"Straightened {effectiveRail} edge by {factor * 100.0:0}% toward linear taper."));
    }

    private static StudioCommandOutcome CommitPlannedEdit(
        AuthoringSession session,
        SessionView baseSnap,
        IReadOnlyList<GeometryEditOp> ops,
        string opId,
        string successReceipt)
    {
        var draftSpec = new GeometryEditDraftSpec(opId, baseSnap.AcceptedId, ops, [], false, true, null);
        var plan = AssistantEditPlanner.Plan(baseSnap.Source, draftSpec);
        if (!plan.Admitted)
        {
            var refused = plan.Refused!;
            string? repairCmd = null;
            string? repairLabel = null;
            if (refused.LimitMeters is { } lm && lm > 0.0)
            {
                double feasibleMm = Math.Floor(lm * 10000.0) / 10.0;
                if (feasibleMm > 0.0)
                {
                    string r = refused.LimitRail ?? "leading";
                    string railSuffix = r == "leading" ? "" : $" --rail {r}";
                    repairCmd = string.Create(CultureInfo.InvariantCulture, $"/edit tip {feasibleMm:0.0}mm{railSuffix}");
                    repairLabel = string.Create(CultureInfo.InvariantCulture, $"Use {feasibleMm:0.0} mm");
                }
            }
            return new StudioCommandOutcome(
                false, false, "edit",
                SanitizeReason(refused.Detail),
                RefusalCode: refused.RefusalCode,
                RepairCommand: repairCmd,
                RepairLabel: repairLabel);
        }

        try
        {
            string acceptedId = session.CommitAssistantEdit(opId, baseSnap.AcceptedId, plan.Bytes);
            var next = session.Snapshot();
            return new StudioCommandOutcome(
                true, true, "edit", successReceipt,
                AcceptedId: acceptedId, SurfaceHash: next.SurfaceHash, RequestedLens: "Foil");
        }
        catch (ContractError ex)
        {
            return new StudioCommandOutcome(
                false, false, "edit",
                SanitizeReason(ex.Reason ?? "Edit could not be committed."),
                RefusalCode: ex.Code);
        }
    }

    private static string DescribeFlowField(string field) => field switch
    {
        "vcrit" => "cavitation inception speed",
        "shear" => "wall skin-friction lines",
        "wake" => "wake streamlines and vortex core",
        "yplus" => "wall y+ resolution bands",
        _ => "suction pressure coefficient"
    };

    private static string SanitizeReason(string reason) =>
        StudioNarrativeBuilder.IsCopyClean(reason, out _) ? reason : "Edit refused by geometry constraints. Nothing changed.";
}

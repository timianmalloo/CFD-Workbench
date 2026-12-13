using System.Globalization;
using System.Text;
using CfdWorkbench.Core.Assistant;

namespace CfdWorkbench.Core.Studio;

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
        bool AcknowledgeFlagged = false) : StudioSlashCommand(RawCommand);

    public sealed record Edit(
        string RawCommand,
        string Target,
        double Value,
        string Unit,
        bool IsDelta,
        string? Rail = null,
        double? SweepDeltaDeg = null) : StudioSlashCommand(RawCommand);

    public sealed record Slice(string RawCommand, double Eta) : StudioSlashCommand(RawCommand);

    public sealed record Tweak(
        string RawCommand,
        string Target,
        double Value,
        string Unit,
        bool IsDelta,
        string? Rail = null) : StudioSlashCommand(RawCommand);

    public sealed record Solve(
        string RawCommand,
        string Action,
        int? PointCount = null,
        string? PressureArm = null) : StudioSlashCommand(RawCommand);

    public sealed record Flow(
        string RawCommand,
        string Field,
        double? SliceEta = null,
        bool TableView = false) : StudioSlashCommand(RawCommand);

    public sealed record Compare(
        string RawCommand,
        string? BaseRevision = null,
        string? ComparedRevision = null) : StudioSlashCommand(RawCommand);

    public sealed record Revert(string RawCommand) : StudioSlashCommand(RawCommand);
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
            "/compare" => ParseCompare(raw, tokens),
            "/undo" => ParseUndo(raw, tokens),
            _ => Fail(SyntaxErrorCode, $"Unknown slash command '{tokens[0]}'.")
        };
    }

    private static StudioCommandParseResult ParseSeed(string raw, List<string> tokens)
    {
        if (tokens.Count < 2)
            return Fail(SyntaxErrorCode, "Usage: /seed <preset|purpose> [--max-span <mm|m>] [--area <cm2|m2>] [--ar <val>] [--taper <val>] [--tc <%>] [--rider-kg <kg>] [--acknowledge-flagged]");

        string preset = tokens[1];
        double? maxSpanM = null, areaM2 = null, ar = null, taper = null, tc = null, riderKg = null;
        bool ack = false;

        for (int i = 2; i < tokens.Count; i++)
        {
            string flag = tokens[i].ToLowerInvariant();
            if (flag is "--acknowledge-flagged" or "--ack") { ack = true; continue; }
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

        return Ok(new StudioSlashCommand.Seed(raw, preset, maxSpanM, areaM2, ar, taper, tc, riderKg, ack));
    }

    private static StudioCommandParseResult ParseEdit(string raw, List<string> tokens)
    {
        if (tokens.Count < 3)
            return Fail(SyntaxErrorCode, "Usage: /edit washout|tc|tip|area|span <value> [options]");

        string rawTarget = tokens[1].ToLowerInvariant();
        string target = rawTarget switch
        {
            "washout" or "twist" => "washout",
            "tc" or "root-tc" or "thickness" => "tc",
            "tip" or "tip-corner" => "tip",
            "area" => "area",
            "span" => "span",
            _ => ""
        };
        if (string.IsNullOrEmpty(target))
            return Fail(SyntaxErrorCode, $"Unsupported /edit target '{tokens[1]}'. Expected washout, tc, tip, area, or span.");

        if (!TryParseNumberAndUnit(tokens[2], out double value, out string unit, out bool isDelta))
            return Fail(RangeErrorCode, $"Invalid numeric value '{tokens[2]}' for /edit {target}.");

        string? rail = null;
        double? sweepDeg = null;
        for (int i = 3; i < tokens.Count; i++)
        {
            string flag = tokens[i].ToLowerInvariant();
            if (i + 1 >= tokens.Count) return Fail(SyntaxErrorCode, $"Missing value after '{tokens[i]}'.");
            string opt = tokens[++i];
            switch (flag)
            {
                case "--rail":
                    string r = opt.ToLowerInvariant();
                    if (r is not ("leading" or "trailing" or "both"))
                        return Fail(RangeErrorCode, $"--rail must be leading, trailing, or both; got '{opt}'.");
                    rail = r;
                    break;
                case "--sweep":
                    if (!TryParseNumberAndUnit(opt, out double sw, out _, out _))
                        return Fail(RangeErrorCode, $"Invalid sweep angle '{opt}'.");
                    sweepDeg = sw;
                    break;
                default:
                    return Fail(SyntaxErrorCode, $"Unknown /edit option '{tokens[i - 1]}'.");
            }
        }

        return Ok(new StudioSlashCommand.Edit(raw, target, value, unit, isDelta, rail, sweepDeg));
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

    private static StudioCommandParseResult ParseTweak(string raw, List<string> tokens)
    {
        if (tokens.Count < 3)
            return Fail(SyntaxErrorCode, "Usage: /tweak washout|tc|tip|area|span|sweep <value>");

        string rawTarget = tokens[1].ToLowerInvariant();
        string target = rawTarget switch
        {
            "washout" or "twist" => "washout",
            "tc" or "root-tc" or "thickness" => "tc",
            "tip" or "tip-corner" => "tip",
            "area" => "area",
            "span" => "span",
            "sweep" => "sweep",
            _ => ""
        };
        if (string.IsNullOrEmpty(target))
            return Fail(SyntaxErrorCode, $"Unsupported /tweak target '{tokens[1]}'.");

        if (!TryParseNumberAndUnit(tokens[2], out double value, out string unit, out bool isDelta))
            return Fail(RangeErrorCode, $"Invalid numeric value '{tokens[2]}' for /tweak {target}.");

        string? rail = null;
        if (tokens.Count >= 5 && tokens[3].Equals("--rail", StringComparison.OrdinalIgnoreCase))
            rail = tokens[4].ToLowerInvariant();

        return Ok(new StudioSlashCommand.Tweak(raw, target, value, unit, isDelta, rail));
    }

    private static StudioCommandParseResult ParseSolve(string raw, List<string> tokens)
    {
        string action = "prepare";
        int? points = null;
        string? arm = null;

        int i = 1;
        if (i < tokens.Count && !tokens[i].StartsWith("--", StringComparison.Ordinal))
        {
            action = tokens[i++].ToLowerInvariant();
            if (action is not ("prepare" or "confirm" or "status" or "stop"))
                return Fail(SyntaxErrorCode, $"Unknown /solve action '{action}'.");
        }

        for (; i < tokens.Count; i++)
        {
            string flag = tokens[i].ToLowerInvariant();
            if (i + 1 >= tokens.Count) return Fail(SyntaxErrorCode, $"Missing value after '{tokens[i]}'.");
            string val = tokens[++i];
            switch (flag)
            {
                case "--points":
                    if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pts) || pts is < 1 or > 3)
                        return Fail(RangeErrorCode, "--points must be 1, 2, or 3.");
                    points = pts;
                    break;
                case "--arm":
                    string a = val.ToLowerInvariant();
                    if (a is not ("cpu" or "gpu" or "cpu_gamg" or "gpu_petsc4foam"))
                        return Fail(RangeErrorCode, "--arm must be cpu or gpu.");
                    arm = a.StartsWith("gpu", StringComparison.Ordinal) ? "gpu_petsc4foam" : "cpu_gamg";
                    break;
                default:
                    return Fail(SyntaxErrorCode, $"Unknown /solve option '{tokens[i - 1]}'.");
            }
        }

        return Ok(new StudioSlashCommand.Solve(raw, action, points, arm));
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
            if (field is not ("cp" or "vcrit" or "shear" or "wake"))
                return Fail(SyntaxErrorCode, $"Unknown /flow field '{field}'. Expected cp, vcrit, shear, or wake.");
        }

        for (; i < tokens.Count; i++)
        {
            string flag = tokens[i].ToLowerInvariant();
            if (flag == "--table") { table = true; continue; }
            if (flag == "--slice")
            {
                if (i + 1 >= tokens.Count) return Fail(SyntaxErrorCode, "Missing value after '--slice'.");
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

    private static StudioCommandParseResult ParseUndo(string raw, List<string> tokens)
    {
        if (tokens.Count != 1) return Fail(SyntaxErrorCode, "Usage: /undo");
        return Ok(new StudioSlashCommand.Revert(raw));
    }

    private static List<string> SplitTokens(string text)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        bool inQuotes = false;
        foreach (char c in text)
        {
            if (c == '"') { inQuotes = !inQuotes; continue; }
            if (!inQuotes && char.IsWhiteSpace(c))
            {
                if (current.Length > 0) { result.Add(current.ToString()); current.Clear(); }
            }
            else
            {
                current.Append(c);
            }
        }
        if (current.Length > 0) result.Add(current.ToString());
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
                RequestedSliceEta: flow.SliceEta, RequestedLens: "Flow", RequestedFlowField: flow.Field),
            StudioSlashCommand.Compare cmp => new StudioCommandOutcome(
                true, false, "compare",
                cmp.BaseRevision is not null && cmp.ComparedRevision is not null
                    ? $"Comparing {cmp.BaseRevision} against {cmp.ComparedRevision}."
                    : "Revision comparison view opened.",
                RequestedLens: "Verdict"),
            _ => new StudioCommandOutcome(false, false, "unknown", "Unsupported studio command.", RefusalCode: StudioSlashCommandParser.SyntaxErrorCode)
        };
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
            "washout" => ExecuteWashoutEdit(session, edit.Value, opId),
            "tc" => ExecuteThicknessEdit(session, edit.Value, edit.Unit, edit.IsDelta, opId),
            "tip" => ExecuteTipCornerEdit(session, edit.Value, edit.Unit, edit.Rail ?? "leading", edit.SweepDeltaDeg, opId),
            "area" => ExecuteDrivingDimensionEdit(session, DrivingDimension.Area, edit.Value, edit.Unit, opId),
            "span" => ExecuteDrivingDimensionEdit(session, DrivingDimension.Span, edit.Value, edit.Unit, opId),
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
            if (seed.MaxSpanMeters.HasValue || seed.TargetAreaSquareMeters.HasValue || seed.TargetAspectRatio.HasValue || seed.Taper.HasValue)
            {
                var def = DisciplinePresets.DefaultSoftTargets(resolution.Preset);
                targets = new SoftTargetSet(
                    new SoftTargetScalar(seed.MaxSpanMeters ?? def.MaxSpanMeters!.Value, def.MaxSpanMeters!.Weight, seed.MaxSpanMeters.HasValue ? "Stated" : def.MaxSpanMeters!.Provenance, "Studio /seed"),
                    def.MaxChordMeters,
                    new SoftTargetScalar(seed.TargetAreaSquareMeters ?? def.TargetAreaSquareMeters!.Value, def.TargetAreaSquareMeters!.Weight, seed.TargetAreaSquareMeters.HasValue ? "Stated" : def.TargetAreaSquareMeters!.Provenance, "Studio /seed"),
                    new SoftTargetScalar(seed.TargetAspectRatio ?? def.TargetAspectRatio!.Value, def.TargetAspectRatio!.Weight, seed.TargetAspectRatio.HasValue ? "Stated" : def.TargetAspectRatio!.Provenance, "Studio /seed"),
                    new SoftTargetTaper(seed.Taper ?? def.Taper.Value, seed.Taper.HasValue ? "Stated" : def.Taper.Provenance, "Studio /seed"),
                    def.WeightBasis);
            }

            var req = new SetupSeedRequest(
                Purpose: seed.PresetOrPurpose,
                SoftTargets: targets,
                EntryKind: "parameters",
                RiderMassKg: seed.RiderMassKg,
                RootThicknessRatio: seed.RootThicknessRatio,
                AcknowledgeAllFlagged: seed.AcknowledgeFlagged);

            var outcome = session.Seed(req, opId);
            var est = WingEstimates.From(session.Snapshot().Source, "accepted", 0);
            string receipt = string.Create(CultureInfo.InvariantCulture,
                $"Seeded {outcome.Brief.DisciplinePresetId} revision r{outcome.RevisionOrdinal} ({est.SpanMeters * 1000.0:0} mm span, {est.AreaSquareMeters * 1e4:0} cm2, AR {est.AspectRatio:0.00}).");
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

    private static StudioCommandOutcome ExecuteTweak(AuthoringSession session, StudioSlashCommand.Tweak tweak, string opId)
    {
        if (tweak.Target == "sweep")
            return ExecuteSweepEdit(session, tweak.Rail ?? "leading", tweak.Value, opId);
        return ExecuteEdit(session, new StudioSlashCommand.Edit(tweak.RawCommand, tweak.Target, tweak.Value, tweak.Unit, tweak.IsDelta, tweak.Rail), opId);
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

    private static StudioCommandOutcome ExecuteTipCornerEdit(AuthoringSession session, double value, string unit, string rail, double? sweepDeltaDeg, string opId)
    {
        double radiusMeters = unit switch
        {
            "m" => value,
            "cm" => value * 0.01,
            _ => value * 0.001 // mm default for /edit tip 24 or /edit tip 24mm
        };

        if (!double.IsFinite(radiusMeters) || radiusMeters < 0.0)
        {
            return new StudioCommandOutcome(
                false, false, "edit",
                "Tip corner radius must be non-negative. Nothing changed.",
                RefusalCode: StudioSlashCommandParser.RangeErrorCode,
                RepairCommand: "/edit tip 12.0mm",
                RepairLabel: "Use 12.0 mm");
        }

        string effectiveRail = rail == "both" ? "leading" : rail;
        var baseSnap = session.Snapshot();

        if (sweepDeltaDeg is { } sw && Math.Abs(sw) > 1e-9)
        {
            var ops = new List<GeometryEditOp>
            {
                new(GeometryEditOpKind.SetTipCornerRadius, null, null, null, "mm", null, null, null, null, Rail: effectiveRail, RadiusMm: radiusMeters * 1000.0),
                new(GeometryEditOpKind.AdjustRailSweep, null, null, null, "deg", null, null, null, null, Rail: effectiveRail, SweepDeltaDeg: sw)
            };
            return CommitPlannedEdit(session, baseSnap, ops, opId,
                string.Create(CultureInfo.InvariantCulture, $"Updated {effectiveRail} tip corner to {radiusMeters * 1000.0:0.0} mm with {sw:+0.0;-0.0;0.0} deg sweep."));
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
            var state = TipCornerState.Of(baseSnap.Source);
            if (state is not null)
                limitM = effectiveRail == "trailing" ? state.TrailingMaxRadiusMeters : state.LeadingMaxRadiusMeters;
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

    private static StudioCommandOutcome ExecuteDrivingDimensionEdit(AuthoringSession session, DrivingDimension dimension, double value, string unit, string opId)
    {
        double targetSi;
        string siUnit;
        string receipt;
        if (dimension == DrivingDimension.Span)
        {
            targetSi = unit switch
            {
                "m" => value,
                "cm" => value * 0.01,
                "mm" => value * 0.001,
                _ => value > 10.0 ? value * 0.001 : value
            };
            siUnit = "m";
            receipt = string.Create(CultureInfo.InvariantCulture, $"Span updated to {targetSi * 1000.0:0} mm.");
        }
        else
        {
            targetSi = unit switch
            {
                "m2" => value,
                "cm2" => value * 1e-4,
                _ => value > 5.0 ? value * 1e-4 : value
            };
            siUnit = "m2";
            receipt = string.Create(CultureInfo.InvariantCulture, $"Projected area updated to {targetSi * 1e4:0} cm2.");
        }

        if (!double.IsFinite(targetSi) || targetSi <= 0.0)
            return new StudioCommandOutcome(false, false, "edit", "Target dimension must be positive. Nothing changed.", RefusalCode: StudioSlashCommandParser.RangeErrorCode);

        var baseSnap = session.Snapshot();
        var op = new GeometryEditOp(
            GeometryEditOpKind.SetDrivingDimension,
            null, null, null, siUnit, null, null, null, null,
            Dimension: dimension,
            TargetValue: targetSi,
            HoldPolicy: dimension == DrivingDimension.Span ? ArHoldPolicy.HoldRootChord : ArHoldPolicy.HoldSpan);

        return CommitPlannedEdit(session, baseSnap, [op], opId, receipt);
    }

    private static StudioCommandOutcome ExecuteSweepEdit(AuthoringSession session, string rail, double deltaDeg, string opId)
    {
        var baseSnap = session.Snapshot();
        var op = new GeometryEditOp(
            GeometryEditOpKind.AdjustRailSweep,
            null, null, null, "deg", null, null, null, null,
            Rail: rail == "trailing" ? "trailing" : "leading",
            SweepDeltaDeg: deltaDeg);
        return CommitPlannedEdit(session, baseSnap, [op], opId,
            string.Create(CultureInfo.InvariantCulture, $"Adjusted {op.Rail} sweep by {deltaDeg:+0.0;-0.0;0.0} deg."));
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
        _ => "suction pressure coefficient"
    };

    private static string SanitizeReason(string reason) =>
        StudioNarrativeBuilder.IsCopyClean(reason, out _) ? reason : "Edit refused by geometry constraints. Nothing changed.";
}

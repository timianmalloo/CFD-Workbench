using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Notebook;

namespace CfdWorkbench.Core.Studio;

public sealed record SimReqTarget(string Revision, string SurfaceHash);

public sealed record SimReqScenarioPoint(
    string Id,
    string Intent,
    FoilReqQty Speed,
    FoilReqTag SpeedTag,
    string TrimKind,
    FoilReqQty TrimValue,
    FoilReqTag TrimTag,
    FoilReqQty? DepthRef,
    bool DepthExplicitUnknown,
    FoilReqTag DepthTag);

public sealed record SimReqPhysics(
    string Regime,
    string WaterKind,
    FoilReqQty WaterTemp,
    string CavitationMode);

public sealed record SimReqVerification(
    string Mesher,
    FoilReqTag MesherTag,
    string Density,
    FoilReqTag DensityTag,
    double YPlusP95Max,
    double ClHalfBand,
    double CdHalfBand,
    int MaxIterations);

public sealed record SimReqExecution(
    string PressureArm,
    FoilReqTag PressureArmTag,
    int InSituInterval,
    double EstWallMinutes);

/// <summary>Immutable AST for <c>SimReq 1.0</c> (spec §A5).</summary>
public sealed record SimReqDocument(
    string Version,
    SimReqTarget Target,
    IReadOnlyList<SimReqScenarioPoint> Scenarios,
    SimReqPhysics Physics,
    SimReqVerification Verification,
    SimReqExecution Execution)
{
    public const string CurrentVersion = "1.0";
    public const string SteadyRansKOmegaSst = "steady_rans_kOmegaSST";
    public const string SinglePhaseCpScreen = "single_phase_cp_screen";

    public static readonly IReadOnlySet<string> AllowedWaterKinds = new HashSet<string>(StringComparer.Ordinal)
    {
        "ittc_seawater", "ittc_freshwater"
    };

    public static readonly IReadOnlySet<string> AllowedMeshers = new HashSet<string>(StringComparer.Ordinal)
    {
        "structured", "gmsh", "snappy"
    };

    public static readonly IReadOnlySet<string> AllowedDensities = new HashSet<string>(StringComparer.Ordinal)
    {
        "screening", "standard", "fine"
    };

    public static readonly IReadOnlySet<string> AllowedPressureArms = new HashSet<string>(StringComparer.Ordinal)
    {
        "cpu_gamg", "gpu_petsc4foam"
    };
}

public sealed record SimReqParseResult(
    bool IsValid,
    SimReqDocument? Document,
    string? ErrorCode,
    string? ErrorMessage,
    int? Line = null,
    int? Column = null);

public sealed record SimReqFinding(string Code, string Severity, string FieldPath, string Message);

public sealed record SimReqValidationResult(bool IsValid, bool HasBlockingError, IReadOnlyList<SimReqFinding> Findings);

public sealed record SimReqCompileResult(
    bool Succeeded,
    IReadOnlyList<TypedCaseModel> Cases,
    IReadOnlyList<string> ScenarioIds,
    string? ErrorCode,
    string? ErrorMessage);

/// <summary>
/// Strict recursive-descent parser for <c>SimReq 1.0</c> matching <c>docs/specs/cli-centric-cfd-studio.md §A5</c>.
/// Pure zero-I/O Core.
/// </summary>
public static class SimReqParser
{
    public const string SyntaxErrorCode = "STU-SIMREQ-SYNTAX";
    private const int MaxInputBytes = 65_536;

    private static readonly Regex IdentRegex = new(@"\A[a-zA-Z][a-zA-Z0-9_]*\z", RegexOptions.CultureInvariant);
    private static readonly Regex NumberRegex = new(@"\A-?[0-9]+(\.[0-9]+)?\z", RegexOptions.CultureInvariant);

    public static SimReqParseResult Parse(string? dslText)
    {
        if (string.IsNullOrWhiteSpace(dslText))
            return Fail("SimReq source is empty.", 1, 1);

        if (Encoding.UTF8.GetByteCount(dslText) > MaxInputBytes)
            return Fail($"SimReq source exceeds {MaxInputBytes} UTF-8 bytes.", 1, 1);

        try
        {
            var tokens = Tokenize(dslText);
            var reader = new TokenReader(tokens);
            var doc = ParseDocument(reader);
            return new SimReqParseResult(true, doc, null, null);
        }
        catch (ParseFailure ex)
        {
            return Fail(ex.Message, ex.Line, ex.Column);
        }
    }

    private static SimReqParseResult Fail(string message, int line, int col) =>
        new(false, null, SyntaxErrorCode, $"{SyntaxErrorCode} (line {line}, col {col}): {message}", line, col);

    private static SimReqDocument ParseDocument(TokenReader r)
    {
        r.ExpectWord("simreq");
        var verTok = r.ExpectString();
        if (verTok.Value != SimReqDocument.CurrentVersion)
            throw r.Error($"Unsupported SimReq version '{verTok.Value}'; expected \"{SimReqDocument.CurrentVersion}\".", verTok);
        r.ExpectSymbol("{");

        r.ExpectWord("target");
        var target = ParseTargetBlock(r);

        r.ExpectWord("scenarios");
        var scenarios = ParseScenariosBlock(r);

        r.ExpectWord("physics");
        var physics = ParsePhysicsBlock(r);

        r.ExpectWord("verification");
        var verification = ParseVerificationBlock(r);

        r.ExpectWord("execution");
        var execution = ParseExecutionBlock(r);

        r.ExpectSymbol("}");
        if (!r.IsEof)
            throw r.Error($"Unexpected trailing token '{r.Current.Value}'.", r.Current);

        return new SimReqDocument(SimReqDocument.CurrentVersion, target, scenarios, physics, verification, execution);
    }

    private static SimReqTarget ParseTargetBlock(TokenReader r)
    {
        r.ExpectSymbol("{");
        r.ExpectWord("revision");
        r.ExpectSymbol(":");
        var revTok = r.ExpectWordToken();
        if (!IdentRegex.IsMatch(revTok.Value))
            throw r.Error($"Invalid target.revision identifier '{revTok.Value}'.", revTok);
        r.ExpectSymbol(";");

        r.ExpectWord("surface_hash");
        r.ExpectSymbol(":");
        var hashTok = r.ExpectString();
        r.ExpectSymbol(";");
        r.ExpectSymbol("}");
        return new SimReqTarget(revTok.Value, hashTok.Value);
    }

    private static List<SimReqScenarioPoint> ParseScenariosBlock(TokenReader r)
    {
        var openTok = r.Current;
        r.ExpectSymbol("{");
        var points = new List<SimReqScenarioPoint>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        while (!r.MatchSymbol("}"))
        {
            if (r.IsEof) throw r.Error("Unexpected end of file inside 'scenarios' block.");
            r.ExpectWord("point");
            var idTok = r.ExpectWordToken();
            if (!IdentRegex.IsMatch(idTok.Value))
                throw r.Error($"Invalid scenario point identifier '{idTok.Value}'.", idTok);
            if (!seenIds.Add(idTok.Value))
                throw r.Error($"Duplicate scenario point '{idTok.Value}'.", idTok);
            if (points.Count >= 3)
                throw r.Error("scenarios block allows at most 3 scenario points.", idTok);

            r.ExpectSymbol("{");
            r.ExpectWord("intent");
            r.ExpectSymbol(":");
            var intentTok = r.ExpectString();
            r.ExpectSymbol(";");

            r.ExpectWord("speed");
            r.ExpectSymbol(":");
            var speedQty = ParseQty(r);
            var speedTag = ParseTag(r);
            r.ExpectSymbol(";");

            r.ExpectWord("trim");
            r.ExpectSymbol(":");
            var trimKindTok = r.ExpectWordToken();
            if (trimKindTok.Value is not ("hold_load" or "fixed_alpha"))
                throw r.Error($"trim must be 'hold_load(...)' or 'fixed_alpha(...)', got '{trimKindTok.Value}'.", trimKindTok);
            r.ExpectSymbol("(");
            var trimQty = ParseQty(r);
            r.ExpectSymbol(")");
            var trimTag = ParseTag(r);
            r.ExpectSymbol(";");

            r.ExpectWord("depth_ref");
            r.ExpectSymbol(":");
            FoilReqQty? depthQty = null;
            bool depthUnknown = false;
            if (r.MatchSymbol("?"))
                depthUnknown = true;
            else
                depthQty = ParseQty(r);
            var depthTag = ParseTag(r);
            r.ExpectSymbol(";");
            r.ExpectSymbol("}");

            points.Add(new SimReqScenarioPoint(
                idTok.Value, intentTok.Value, speedQty, speedTag,
                trimKindTok.Value, trimQty, trimTag, depthQty, depthUnknown, depthTag));
        }

        if (points.Count is < 1 or > 3)
            throw r.Error("scenarios block requires 1 to 3 scenario points.", openTok);
        return points;
    }

    private static SimReqPhysics ParsePhysicsBlock(TokenReader r)
    {
        r.ExpectSymbol("{");
        r.ExpectWord("regime");
        r.ExpectSymbol(":");
        var regimeTok = r.ExpectWordToken();
        if (regimeTok.Value != SimReqDocument.SteadyRansKOmegaSst)
            throw r.Error($"Unsupported physics.regime '{regimeTok.Value}'; expected '{SimReqDocument.SteadyRansKOmegaSst}'.", regimeTok);
        r.ExpectSymbol(";");

        r.ExpectWord("water");
        r.ExpectSymbol(":");
        var waterTok = r.ExpectWordToken();
        if (!SimReqDocument.AllowedWaterKinds.Contains(waterTok.Value))
            throw r.Error($"Unknown physics.water '{waterTok.Value}'.", waterTok);
        r.ExpectSymbol("(");
        var tempQty = ParseQty(r);
        r.ExpectSymbol(")");
        r.ExpectSymbol(";");

        r.ExpectWord("cavitation_mode");
        r.ExpectSymbol(":");
        var cavTok = r.ExpectWordToken();
        if (cavTok.Value != SimReqDocument.SinglePhaseCpScreen)
            throw r.Error($"Unsupported cavitation_mode '{cavTok.Value}'; expected '{SimReqDocument.SinglePhaseCpScreen}'.", cavTok);
        r.ExpectSymbol(";");
        r.ExpectSymbol("}");
        return new SimReqPhysics(regimeTok.Value, waterTok.Value, tempQty, cavTok.Value);
    }

    private static SimReqVerification ParseVerificationBlock(TokenReader r)
    {
        r.ExpectSymbol("{");
        r.ExpectWord("mesher");
        r.ExpectSymbol(":");
        var mesherTok = r.ExpectWordToken();
        if (!SimReqDocument.AllowedMeshers.Contains(mesherTok.Value))
            throw r.Error($"Unknown verification.mesher '{mesherTok.Value}'.", mesherTok);
        var mesherTag = ParseTag(r);
        r.ExpectSymbol(";");

        r.ExpectWord("density");
        r.ExpectSymbol(":");
        var densityTok = r.ExpectWordToken();
        if (!SimReqDocument.AllowedDensities.Contains(densityTok.Value))
            throw r.Error($"Unknown verification.density '{densityTok.Value}'.", densityTok);
        var densityTag = ParseTag(r);
        r.ExpectSymbol(";");

        r.ExpectWord("yplus_p95_max");
        r.ExpectSymbol(":");
        double yplusMax = ParseDouble(r);
        r.ExpectSymbol(";");

        r.ExpectWord("cl_half_band");
        r.ExpectSymbol(":");
        double clBand = ParseDouble(r);
        r.ExpectSymbol(";");

        r.ExpectWord("cd_half_band");
        r.ExpectSymbol(":");
        double cdBand = ParseDouble(r);
        r.ExpectSymbol(";");

        r.ExpectWord("max_iterations");
        r.ExpectSymbol(":");
        int maxIter = ParseInt(r);
        r.ExpectSymbol(";");
        r.ExpectSymbol("}");

        return new SimReqVerification(mesherTok.Value, mesherTag, densityTok.Value, densityTag, yplusMax, clBand, cdBand, maxIter);
    }

    private static SimReqExecution ParseExecutionBlock(TokenReader r)
    {
        r.ExpectSymbol("{");
        r.ExpectWord("pressure_arm");
        r.ExpectSymbol(":");
        var armTok = r.ExpectWordToken();
        if (!SimReqDocument.AllowedPressureArms.Contains(armTok.Value))
            throw r.Error($"Unknown execution.pressure_arm '{armTok.Value}'.", armTok);
        var armTag = ParseTag(r);
        r.ExpectSymbol(";");

        r.ExpectWord("in_situ_interval");
        r.ExpectSymbol(":");
        int interval = ParseInt(r);
        r.ExpectSymbol(";");

        r.ExpectWord("est_wall_minutes");
        r.ExpectSymbol(":");
        double wallMinutes = ParseDouble(r);
        r.ExpectSymbol(";");
        r.ExpectSymbol("}");

        return new SimReqExecution(armTok.Value, armTag, interval, wallMinutes);
    }

    private static double ParseDouble(TokenReader r)
    {
        var tok = r.ExpectNumber();
        if (!double.TryParse(tok.Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v))
            throw r.Error($"Invalid number '{tok.Value}'.", tok);
        return v;
    }

    private static int ParseInt(TokenReader r)
    {
        var tok = r.ExpectNumber();
        if (!int.TryParse(tok.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
            throw r.Error($"Expected integer, got '{tok.Value}'.", tok);
        return v;
    }

    private static FoilReqQty ParseQty(TokenReader r)
    {
        double val = ParseDouble(r);
        string? unit = null;
        if (!r.IsEof && r.Current.Kind is TokKind.Word or TokKind.Symbol)
        {
            if (r.Current.Value == "%") { unit = "%"; r.Advance(); }
            else if (r.Current.Kind == TokKind.Word && FoilReqDocument.AllowedUnits.Contains(r.Current.Value))
            {
                unit = r.Current.Value;
                r.Advance();
            }
        }
        return new FoilReqQty(val, unit);
    }

    private static FoilReqTag ParseTag(TokenReader r)
    {
        var tagTok = r.ExpectTagToken();
        if (!FoilReqDocument.AllowedTags.Contains(tagTok.Value))
            throw r.Error($"Unknown tag '{tagTok.Value}'.", tagTok);
        string? rationale = null;
        if (r.MatchSymbol("("))
        {
            rationale = r.ExpectString().Value;
            r.ExpectSymbol(")");
        }
        return new FoilReqTag(tagTok.Value, rationale);
    }

    private enum TokKind { Word, Number, String, Tag, Symbol, Eof }
    private readonly record struct Token(TokKind Kind, string Value, int Line, int Column);
    private sealed class ParseFailure(string message, int line, int column) : Exception(message)
    {
        public int Line { get; } = line;
        public int Column { get; } = column;
    }

    private static List<Token> Tokenize(string src)
    {
        var list = new List<Token>();
        int i = 0, line = 1, col = 1;
        while (i < src.Length)
        {
            char c = src[i];
            if (c is ' ' or '\t' or '\r') { i++; col++; continue; }
            if (c == '\n') { i++; line++; col = 1; continue; }
            if (c == '/' && i + 1 < src.Length && src[i + 1] == '/')
            {
                while (i < src.Length && src[i] != '\n') { i++; col++; }
                continue;
            }
            int sl = line, sc = col;
            if (c == '"')
            {
                i++; col++;
                var sb = new StringBuilder();
                bool closed = false;
                while (i < src.Length)
                {
                    char ch = src[i++]; col++;
                    if (ch == '"') { closed = true; break; }
                    if (ch is '\n' or '\r') throw new ParseFailure("Unterminated string literal.", sl, sc);
                    if (ch == '\\')
                    {
                        if (i >= src.Length) throw new ParseFailure("Unterminated escape.", line, col);
                        char esc = src[i++]; col++;
                        sb.Append(esc switch { '"' => '"', '\\' => '\\', 'n' => '\n', 't' => '\t', _ => esc });
                    }
                    else sb.Append(ch);
                }
                if (!closed) throw new ParseFailure("Unterminated string literal.", sl, sc);
                list.Add(new Token(TokKind.String, sb.ToString(), sl, sc));
                continue;
            }
            if (c == '@')
            {
                int start = i; i++; col++;
                while (i < src.Length && (char.IsAsciiLetterLower(src[i]) || char.IsAsciiDigit(src[i]) || src[i] == '_')) { i++; col++; }
                string tagVal = src[start..i];
                if (tagVal.Length < 2) throw new ParseFailure("Empty '@' tag.", sl, sc);
                list.Add(new Token(TokKind.Tag, tagVal, sl, sc));
                continue;
            }
            if (c is '{' or '}' or '(' or ')' or ':' or ';' or '?' or '%')
            {
                list.Add(new Token(TokKind.Symbol, c.ToString(), sl, sc));
                i++; col++;
                continue;
            }
            if (char.IsAsciiDigit(c) || (c == '-' && i + 1 < src.Length && char.IsAsciiDigit(src[i + 1])))
            {
                int start = i;
                if (c == '-') { i++; col++; }
                while (i < src.Length && char.IsAsciiDigit(src[i])) { i++; col++; }
                if (i < src.Length && src[i] == '.' && i + 1 < src.Length && char.IsAsciiDigit(src[i + 1]))
                {
                    i++; col++;
                    while (i < src.Length && char.IsAsciiDigit(src[i])) { i++; col++; }
                }
                string numStr = src[start..i];
                if (!NumberRegex.IsMatch(numStr)) throw new ParseFailure($"Malformed number '{numStr}'.", sl, sc);
                list.Add(new Token(TokKind.Number, numStr, sl, sc));
                continue;
            }
            if (char.IsAsciiLetter(c))
            {
                int start = i;
                while (i < src.Length && (char.IsAsciiLetterOrDigit(src[i]) || src[i] is '_' or '-' or '/')) { i++; col++; }
                list.Add(new Token(TokKind.Word, src[start..i], sl, sc));
                continue;
            }
            throw new ParseFailure($"Unexpected character '{c}'.", sl, sc);
        }
        list.Add(new Token(TokKind.Eof, "", line, col));
        return list;
    }

    private sealed class TokenReader(List<Token> tokens)
    {
        private int pos;
        public Token Current => pos < tokens.Count ? tokens[pos] : tokens[^1];
        public bool IsEof => Current.Kind == TokKind.Eof;
        public void Advance() { if (pos < tokens.Count - 1) pos++; }
        public bool MatchSymbol(string sym)
        {
            if (Current.Kind == TokKind.Symbol && Current.Value == sym) { Advance(); return true; }
            return false;
        }
        public void ExpectSymbol(string sym) { if (!MatchSymbol(sym)) throw Error($"Expected '{sym}', got '{Current.Value}'.", Current); }
        public void ExpectWord(string word)
        {
            var tok = Current;
            if (tok.Kind != TokKind.Word || tok.Value != word) throw Error($"Expected '{word}', got '{tok.Value}'.", tok);
            Advance();
        }
        public Token ExpectWordToken()
        {
            var tok = Current;
            if (tok.Kind != TokKind.Word) throw Error($"Expected identifier, got '{tok.Value}'.", tok);
            Advance();
            return tok;
        }
        public Token ExpectString()
        {
            var tok = Current;
            if (tok.Kind != TokKind.String) throw Error($"Expected string literal, got '{tok.Value}'.", tok);
            Advance();
            return tok;
        }
        public Token ExpectNumber()
        {
            var tok = Current;
            if (tok.Kind != TokKind.Number) throw Error($"Expected number, got '{tok.Value}'.", tok);
            Advance();
            return tok;
        }
        public Token ExpectTagToken()
        {
            var tok = Current;
            if (tok.Kind != TokKind.Tag) throw Error($"Expected @tag, got '{tok.Value}'.", tok);
            Advance();
            return tok;
        }
        public ParseFailure Error(string msg, Token? tok = null)
        {
            var t = tok ?? Current;
            return new ParseFailure(msg, t.Line, t.Column);
        }
    }
}

/// <summary>Canonical deterministic serializer and <c>BLAKE3(JCS)</c> hasher for <see cref="SimReqDocument"/>.</summary>
public static class SimReqSerializer
{
    public static string Format(SimReqDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var sb = new StringBuilder(1024);
        sb.Append("simreq ").Append(FoilReqSerializer.QuoteString(doc.Version)).Append(" {\n");

        sb.Append("  target {\n");
        sb.Append("    revision: ").Append(doc.Target.Revision).Append(";\n");
        sb.Append("    surface_hash: ").Append(FoilReqSerializer.QuoteString(doc.Target.SurfaceHash)).Append(";\n");
        sb.Append("  }\n");

        sb.Append("  scenarios {\n");
        foreach (var pt in doc.Scenarios)
        {
            sb.Append("    point ").Append(pt.Id).Append(" {\n");
            sb.Append("      intent: ").Append(FoilReqSerializer.QuoteString(pt.Intent)).Append(";\n");
            sb.Append("      speed: ").Append(pt.Speed.Format()).Append(' ').Append(pt.SpeedTag.Format()).Append(";\n");
            sb.Append("      trim: ").Append(pt.TrimKind).Append('(').Append(pt.TrimValue.Format()).Append(") ").Append(pt.TrimTag.Format()).Append(";\n");
            sb.Append("      depth_ref: ").Append(pt.DepthExplicitUnknown || pt.DepthRef is null ? "?" : pt.DepthRef.Format())
              .Append(' ').Append(pt.DepthTag.Format()).Append(";\n");
            sb.Append("    }\n");
        }
        sb.Append("  }\n");

        sb.Append("  physics {\n");
        sb.Append("    regime: ").Append(doc.Physics.Regime).Append(";\n");
        sb.Append("    water: ").Append(doc.Physics.WaterKind).Append('(').Append(doc.Physics.WaterTemp.Format()).Append(");\n");
        sb.Append("    cavitation_mode: ").Append(doc.Physics.CavitationMode).Append(";\n");
        sb.Append("  }\n");

        sb.Append("  verification {\n");
        sb.Append("    mesher: ").Append(doc.Verification.Mesher).Append(' ').Append(doc.Verification.MesherTag.Format()).Append(";\n");
        sb.Append("    density: ").Append(doc.Verification.Density).Append(' ').Append(doc.Verification.DensityTag.Format()).Append(";\n");
        sb.Append("    yplus_p95_max: ").Append(doc.Verification.YPlusP95Max.ToString("0.######", CultureInfo.InvariantCulture)).Append(";\n");
        sb.Append("    cl_half_band: ").Append(doc.Verification.ClHalfBand.ToString("0.######", CultureInfo.InvariantCulture)).Append(";\n");
        sb.Append("    cd_half_band: ").Append(doc.Verification.CdHalfBand.ToString("0.######", CultureInfo.InvariantCulture)).Append(";\n");
        sb.Append("    max_iterations: ").Append(doc.Verification.MaxIterations.ToString(CultureInfo.InvariantCulture)).Append(";\n");
        sb.Append("  }\n");

        sb.Append("  execution {\n");
        sb.Append("    pressure_arm: ").Append(doc.Execution.PressureArm).Append(' ').Append(doc.Execution.PressureArmTag.Format()).Append(";\n");
        sb.Append("    in_situ_interval: ").Append(doc.Execution.InSituInterval.ToString(CultureInfo.InvariantCulture)).Append(";\n");
        sb.Append("    est_wall_minutes: ").Append(doc.Execution.EstWallMinutes.ToString("0.######", CultureInfo.InvariantCulture)).Append(";\n");
        sb.Append("  }\n");

        sb.Append("}\n");
        return sb.ToString();
    }

    public static string ComputeContentHash(SimReqDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var payload = new Dictionary<string, object?>
        {
            ["version"] = doc.Version,
            ["dsl"] = Format(doc)
        };
        return Identity.Blake3(Encoding.UTF8.GetBytes(Jcs.Write(payload)));
    }
}

/// <summary>Deterministic Tier-0 validator for <see cref="SimReqDocument"/>.</summary>
public static class SimReqValidator
{
    public const string StaleSurfaceCode = "STU-SIMREQ-STALE";
    public const string BoundsErrorCode = "STU-SIMREQ-BOUNDS";
    public const string UnsafeTokenCode = "STU-SIMREQ-UNSAFE";

    private static readonly Regex Hex64 = new(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant);
    private static readonly Regex UnsafeDictRegex = new(
        @"(?i)(?:#include|#codeStream|#calc|#eval|systemCall|codedFixedValue|foamExec)",
        RegexOptions.CultureInvariant);

    public static SimReqValidationResult Validate(SimReqDocument doc, string? expectedSurfaceHash = null)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var findings = new List<SimReqFinding>();
        bool blocking = false;

        if (!Hex64.IsMatch(doc.Target.SurfaceHash))
        {
            blocking = true;
            findings.Add(new(BoundsErrorCode, "error", "target.surface_hash", "target.surface_hash must be a 64-character lowercase BLAKE3 hex digest."));
        }
        else if (expectedSurfaceHash is not null && !string.Equals(doc.Target.SurfaceHash, expectedSurfaceHash, StringComparison.Ordinal))
        {
            blocking = true;
            findings.Add(new(StaleSurfaceCode, "error", "target.surface_hash", "SimReq target surface_hash does not match the current accepted foil revision."));
        }

        if (doc.Scenarios.Count is < 1 or > 3)
        {
            blocking = true;
            findings.Add(new(BoundsErrorCode, "error", "scenarios", "SimReq must declare 1 to 3 scenario points."));
        }

        foreach (var pt in doc.Scenarios)
        {
            if (UnsafeDictRegex.IsMatch(pt.Intent))
            {
                blocking = true;
                findings.Add(new(UnsafeTokenCode, "error", $"scenarios.{pt.Id}.intent", "Unsafe OpenFOAM directive token detected in scenario intent."));
            }

            if (!pt.Speed.TryToMps(out double speedMps) || speedMps < 1.0 || speedMps > 35.0)
            {
                blocking = true;
                findings.Add(new(BoundsErrorCode, "error", $"scenarios.{pt.Id}.speed", "Scenario speed must be in [1.0, 35.0] m/s (~2-68 kn)."));
            }

            if (pt.TrimKind == "hold_load")
            {
                double loadN = pt.TrimValue.Unit == "N" ? pt.TrimValue.Value : (pt.TrimValue.TryToKg(out double kg) ? kg * GoalStateVersion.StandardGravity : -1.0);
                if (!double.IsFinite(loadN) || loadN <= 0.0 || loadN > 5000.0)
                {
                    blocking = true;
                    findings.Add(new(BoundsErrorCode, "error", $"scenarios.{pt.Id}.trim", "hold_load must be positive in (0, 5000] N."));
                }
            }
            else if (pt.TrimKind == "fixed_alpha")
            {
                if (pt.TrimValue.Unit != "deg" || !double.IsFinite(pt.TrimValue.Value) || pt.TrimValue.Value < -15.0 || pt.TrimValue.Value > 25.0)
                {
                    blocking = true;
                    findings.Add(new(BoundsErrorCode, "error", $"scenarios.{pt.Id}.trim", "fixed_alpha must be in [-15, 25] deg."));
                }
            }

            if (!pt.DepthExplicitUnknown && pt.DepthRef is { } dq)
            {
                if (!dq.TryToMeters(out double dm) || dm <= 0.0 || dm > 10.0)
                {
                    blocking = true;
                    findings.Add(new(BoundsErrorCode, "error", $"scenarios.{pt.Id}.depth_ref", "depth_ref must be in (0, 10] m."));
                }
            }
        }

        if (!doc.Physics.WaterTemp.TryToCelsius(out double tempC) || tempC < 0.0 || tempC > 50.0)
        {
            blocking = true;
            findings.Add(new(BoundsErrorCode, "error", "physics.water", "Water temperature must be in [0, 50] C."));
        }

        if (!double.IsFinite(doc.Verification.YPlusP95Max) || doc.Verification.YPlusP95Max <= 0.0 || doc.Verification.YPlusP95Max > 5.0)
        {
            blocking = true;
            findings.Add(new(BoundsErrorCode, "error", "verification.yplus_p95_max", "yplus_p95_max must be in (0, 5.0]."));
        }

        if (!double.IsFinite(doc.Verification.ClHalfBand) || doc.Verification.ClHalfBand <= 0.0 ||
            !double.IsFinite(doc.Verification.CdHalfBand) || doc.Verification.CdHalfBand <= 0.0)
        {
            blocking = true;
            findings.Add(new(BoundsErrorCode, "error", "verification", "cl_half_band and cd_half_band must be positive."));
        }

        if (doc.Verification.MaxIterations is < 100 or > 20_000)
        {
            blocking = true;
            findings.Add(new(BoundsErrorCode, "error", "verification.max_iterations", "max_iterations must be in [100, 20000]."));
        }

        if (doc.Execution.InSituInterval is < 50 or > 1000)
        {
            blocking = true;
            findings.Add(new(BoundsErrorCode, "error", "execution.in_situ_interval", "in_situ_interval must be in [50, 1000] iterations."));
        }

        if (!double.IsFinite(doc.Execution.EstWallMinutes) || doc.Execution.EstWallMinutes <= 0.0)
        {
            blocking = true;
            findings.Add(new(BoundsErrorCode, "error", "execution.est_wall_minutes", "est_wall_minutes must be positive."));
        }

        return new SimReqValidationResult(!blocking, blocking, findings);
    }
}

/// <summary>
/// Pure zero-I/O deterministic compiler translating a validated <see cref="SimReqDocument"/> into M4-linted
/// <see cref="TypedCaseModel"/> instances ready for <see cref="OpenFoamCaseEmitter"/> (spec §A5, ADR-0016).
/// </summary>
public static class SimReqCompiler
{
    public static readonly CfdBackendPin DefaultOpenFoamPin =
        new("openfoam-esi", "v2512", "wsl2", "_bd2b6720-20260127", new string('0', 64), true);

    public static SimReqCompileResult Compile(
        SimReqDocument doc,
        byte[] acceptedSourceBytes,
        string acceptedId,
        CfdBackendPin? backendPin = null)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(acceptedSourceBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(acceptedId);

        var parsed = FoilSource.Parse(acceptedSourceBytes);
        if (!parsed.IsParsed || parsed.SurfaceHash is null)
            return new SimReqCompileResult(false, [], [], "DSL-INVALID", "Accepted FoilDSL source did not parse.");

        var validation = SimReqValidator.Validate(doc, parsed.SurfaceHash);
        if (validation.HasBlockingError)
        {
            var first = validation.Findings.First(f => f.Severity == "error");
            return new SimReqCompileResult(false, [], [], first.Code, first.Message);
        }

        var authored = parsed.Authored();
        string[] profileHashes = authored.Assignments.Select(a => a.ProfileIdentity).ToArray();
        string evaluator = Evaluator.IdFor(parsed);
        var inputs = new RunInputs(acceptedId, parsed.SurfaceHash, profileHashes, evaluator, "rule-a/1");

        var est = WingEstimates.From(acceptedSourceBytes, "accepted", 0);
        var reference = new RunReference(est.AreaSquareMeters, est.SpanMeters, est.RootChordMeters, "frame origin", "body; wind for lift/drag");
        double halfSpan = est.SpanMeters * 0.5;
        var bounds = new WingBounds(0.0, est.RootChordMeters, 0.0, halfSpan, -0.05 * est.RootChordMeters, 0.05 * est.RootChordMeters);

        doc.Physics.WaterTemp.TryToCelsius(out double tempC);
        bool isSalt = doc.Physics.WaterKind == "ittc_seawater";
        WaterRecord baseWater = isSalt ? DisciplinePresets.DefaultSaltWater15C : DisciplinePresets.DefaultFreshWater15C;
        double rho = FoilReqValidator.ComputeWaterDensity(isSalt ? "salt" : "fresh", tempC);
        var water = baseWater with { TemperatureC = tempC, Rho = rho };

        var mesher = doc.Verification.Mesher switch
        {
            "structured" => MeshGenerator.Structured,
            "gmsh" => MeshGenerator.Gmsh,
            _ => MeshGenerator.SnappyHexMesh
        };

        var mesh = BuildMeshSettings(mesher, doc.Verification.Density);
        var pin = backendPin ?? DefaultOpenFoamPin;
        var cases = new List<TypedCaseModel>(doc.Scenarios.Count);
        var ids = new List<string>(doc.Scenarios.Count);

        foreach (var pt in doc.Scenarios)
        {
            pt.Speed.TryToMps(out double speedMps);
            double? hRef = pt.DepthExplicitUnknown || pt.DepthRef is null ? null : (pt.DepthRef.TryToMeters(out double dm) ? dm : null);

            double alphaDeg;
            double? loadN = null;
            if (pt.TrimKind == "fixed_alpha")
            {
                alphaDeg = pt.TrimValue.Value;
            }
            else
            {
                loadN = pt.TrimValue.Unit == "N" ? pt.TrimValue.Value : pt.TrimValue.Value * GoalStateVersion.StandardGravity;
                // Deterministic lifting-line initial trim angle estimate for constant-load point.
                double clTarget = loadN.Value / (0.5 * water.Rho * speedMps * speedMps * est.AreaSquareMeters);
                double ar = Math.Max(2.0, est.AspectRatio);
                double clAlphaRad = 2.0 * Math.PI * ar / (ar + 2.0);
                alphaDeg = Math.Clamp((clTarget / clAlphaRad) / PlacementRule.RadiansPerDegree, -4.0, 12.0);
            }

            var op = new OperatingPoint(speedMps, DisciplinePresets.StandardAtmospherePa, hRef, DisciplinePresets.RootLeadingEdgeDatum, alphaDeg, loadN);
            var model = new TypedCaseModel(
                Inputs: inputs,
                Reference: reference,
                Bounds: bounds,
                Water: water,
                Op: op,
                BackendPin: pin,
                TurbulenceModel: TurbulenceModelKind.KOmegaSst,
                WallTreatment: WallTreatmentKind.WallResolved,
                Mesh: mesh,
                MaxIterations: doc.Verification.MaxIterations,
                ClHalfBandCap: doc.Verification.ClHalfBand,
                CdHalfBandCap: doc.Verification.CdHalfBand,
                InSituSurfaceWriteInterval: doc.Execution.InSituInterval);

            // Deterministic M4 security pre-flight at compile time (ADR-0014 / ADR-0016).
            var emitted = OpenFoamCaseEmitter.EmitCaseFiles(model);
            OpenFoamCaseEmitter.ValidateNoUnsafeTokens(emitted);

            cases.Add(model);
            ids.Add(pt.Id);
        }

        return new SimReqCompileResult(true, cases, ids, null, null);
    }

    private static MeshSettings BuildMeshSettings(MeshGenerator mesher, string density)
    {
        if (mesher == MeshGenerator.Structured)
        {
            double growth = new StructuredWingMesh.Options().LayerGrowth;
            StructuredGridStudy? study = density switch
            {
                "screening" => new StructuredGridStudy(Refinement: 0.75),
                "fine" => new StructuredGridStudy(Refinement: 1.25),
                _ => null
            };
            return new MeshSettings(
                SurfaceLayers: 20,
                ExpansionRatio: growth,
                FirstLayerHeightMeters: 1.4e-6,
                BaseCellSizeMeters: 0.05,
                RefinementLevel: 0,
                Mesher: MeshGenerator.Structured,
                Study: study);
        }

        return density switch
        {
            "screening" => new MeshSettings(SurfaceLayers: 16, ExpansionRatio: 1.20, FirstLayerHeightMeters: 2.0e-6, BaseCellSizeMeters: 0.06, RefinementLevel: 2, Mesher: mesher),
            "fine" => new MeshSettings(SurfaceLayers: 24, ExpansionRatio: 1.15, FirstLayerHeightMeters: 1.0e-6, BaseCellSizeMeters: 0.04, RefinementLevel: 4, Mesher: mesher),
            _ => new MeshSettings(SurfaceLayers: 20, ExpansionRatio: 1.18, FirstLayerHeightMeters: 1.4e-6, BaseCellSizeMeters: 0.05, RefinementLevel: 3, Mesher: mesher)
        };
    }
}

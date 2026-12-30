using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core.Notebook;

namespace CfdWorkbench.Core.Studio;

/// <summary>
/// <c>StiffnessBlock</c> of <c>FoilReq 2.0</c> (spec §A5, ADR-0017 §Decision 2).
/// Every block MUST declare <c>scope: "sizing-only-not-structural-signoff";</c>.
/// </summary>
public sealed record FoilReqStiffnessBlock(
    string Construction,
    FoilReqTag ConstructionTag,
    string Laminate,
    FoilReqTag LaminateTag,
    FoilReqQty? FiberBiasDeg = null,
    FoilReqTag? FiberBiasTag = null,
    FoilReqQty? SkinThickness = null,
    FoilReqTag? SkinThicknessTag = null,
    FoilReqConstraint? MaxTipDeflection = null,
    FoilReqConstraint? MaxTipTwist = null,
    double? LoadFactor = null,
    FoilReqTag? LoadFactorTag = null,
    string Scope = FoilReq2Document.SizingOnlyScope);

/// <summary>
/// Immutable AST for <c>FoilReq 2.0</c> (superset of <c>FoilReq 1.0</c>, adding optional <see cref="Stiffness"/>).
/// </summary>
public sealed record FoilReq2Document(
    string Version,
    FoilReqBrief Brief,
    FoilReqRider Rider,
    FoilReqWater Water,
    IReadOnlyList<FoilReqConstraint> Envelope,
    FoilReqStiffnessBlock? Stiffness,
    IReadOnlyList<FoilReqReference> References,
    IReadOnlyList<FoilReqObjective> Objectives,
    IReadOnlyList<FoilReqManeuver> Maneuvers,
    IReadOnlyList<FoilReqOpenQuestion> OpenQuestions)
{
    public const string CurrentVersion = "2.0";
    public const string LegacyVersion = "1.0";
    public const string SizingOnlyScope = StiffnessScope.SizingOnly;

    public static readonly IReadOnlySet<string> AllowedConstructions = new HashSet<string>(StringComparer.Ordinal)
    {
        StiffnessConstructions.MonolithicSpar, StiffnessConstructions.SkinOverCore
    };

    public static readonly IReadOnlySet<string> AllowedLaminates =
        new HashSet<string>(StiffnessLaminates.All.Select(p => p.Id), StringComparer.Ordinal);

    public FoilReqConstraint? FindConstraint(string key) =>
        Envelope.FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.Ordinal));

    public FoilReqObjective? FindObjective(string key) =>
        Objectives.FirstOrDefault(o => string.Equals(o.Key, key, StringComparison.Ordinal));

    /// <summary>Projects the base <c>FoilReq 1.0</c> blocks so existing <see cref="FoilReqValidator"/> rules run without duplication.</summary>
    public FoilReqDocument ToFoilReq1Document() => new(
        FoilReqDocument.CurrentVersion,
        Brief,
        Rider,
        Water,
        Envelope.Where(c => c.Key != "taper").ToArray(),
        References,
        Objectives,
        Maneuvers,
        OpenQuestions);
}

public sealed record FoilReq2ParseResult(
    bool IsValid,
    FoilReq2Document? Document,
    string? ErrorCode,
    string? ErrorMessage,
    int? Line = null,
    int? Column = null);

/// <summary>
/// Strict recursive-descent parser for <c>FoilReq 2.0</c> (backward-compatible with <c>FoilReq 1.0</c>)
/// implementing the closed EBNF grammar in <c>docs/specs/cli-centric-cfd-studio.md §A5</c> and <c>ADR-0017 §Decision 2</c>.
/// Pure zero-I/O Core.
/// </summary>
public static class FoilReq2Parser
{
    public const string SyntaxErrorCode = "STU-FOILREQ-SYNTAX";
    public const string ScopeErrorCode = "STU-STIFFNESS-SCOPE";
    private const int MaxInputBytes = 131_072;

    private static readonly Regex IdentRegex = new(@"\A[a-z][a-z0-9_]*\z", RegexOptions.CultureInvariant);
    private static readonly Regex TraitRegex = new(@"\A[a-z][a-z0-9-]*\z", RegexOptions.CultureInvariant);
    private static readonly Regex NumberRegex = new(@"\A-?[0-9]+(\.[0-9]+)?\z", RegexOptions.CultureInvariant);

    public static FoilReq2ParseResult Parse(string? dslText)
    {
        if (string.IsNullOrWhiteSpace(dslText))
            return Fail(SyntaxErrorCode, "FoilReq source is empty.", 1, 1);

        if (Encoding.UTF8.GetByteCount(dslText) > MaxInputBytes)
            return Fail(SyntaxErrorCode, $"FoilReq source exceeds {MaxInputBytes} UTF-8 bytes.", 1, 1);

        try
        {
            var tokens = Tokenize(dslText);
            var reader = new TokenReader(tokens);
            var doc = ParseDocument(reader);
            return new FoilReq2ParseResult(true, doc, null, null);
        }
        catch (ParseFailure ex)
        {
            return Fail(ex.ErrorCode, ex.Message, ex.Line, ex.Column);
        }
    }

    private static FoilReq2ParseResult Fail(string code, string message, int line, int col) =>
        new(false, null, code, $"{code} (line {line}, col {col}): {message}", line, col);

    private static FoilReq2Document ParseDocument(TokenReader r)
    {
        r.ExpectWord("foilreq");
        var verTok = r.ExpectString();
        if (verTok.Value is not (FoilReq2Document.LegacyVersion or FoilReq2Document.CurrentVersion))
            throw r.Error($"Unsupported FoilReq version '{verTok.Value}'; expected \"1.0\" or \"2.0\".", verTok);
        string version = verTok.Value;
        r.ExpectSymbol("{");

        FoilReqBrief? brief = null;
        FoilReqRider? rider = null;
        FoilReqWater? water = null;
        var envelope = new List<FoilReqConstraint>();
        FoilReqStiffnessBlock? stiffness = null;
        var references = new List<FoilReqReference>();
        var objectives = new List<FoilReqObjective>();
        var maneuvers = new List<FoilReqManeuver>();
        var openQuestions = new List<FoilReqOpenQuestion>();

        int blockCount = 0;
        while (!r.MatchSymbol("}"))
        {
            if (r.IsEof)
                throw r.Error("Unexpected end of file before closing '}' of foilreq block.");
            var blockKw = r.ExpectWordToken();
            blockCount++;
            switch (blockKw.Value)
            {
                case "brief":
                    if (brief is not null) throw r.Error("Duplicate 'brief' block.", blockKw);
                    brief = ParseBriefBlock(r);
                    break;
                case "rider":
                    if (rider is not null) throw r.Error("Duplicate 'rider' block.", blockKw);
                    rider = ParseRiderBlock(r);
                    break;
                case "water":
                    if (water is not null) throw r.Error("Duplicate 'water' block.", blockKw);
                    water = ParseWaterBlock(r);
                    break;
                case "envelope":
                    envelope.AddRange(ParseEnvelopeBlock(r));
                    break;
                case "stiffness":
                    if (version == FoilReq2Document.LegacyVersion)
                        throw r.Error("'stiffness' block requires foilreq \"2.0\".", blockKw);
                    if (stiffness is not null) throw r.Error("Duplicate 'stiffness' block.", blockKw);
                    stiffness = ParseStiffnessBlock(r);
                    break;
                case "reference":
                    references.Add(ParseReferenceBlock(r));
                    break;
                case "objectives":
                    objectives.AddRange(ParseObjectivesBlock(r));
                    break;
                case "maneuvers":
                    maneuvers.AddRange(ParseManeuversBlock(r));
                    break;
                case "open_questions":
                    openQuestions.AddRange(ParseOpenQuestionsBlock(r));
                    break;
                default:
                    throw r.Error($"Unknown FoilReq block '{blockKw.Value}'.", blockKw);
            }
        }

        if (blockCount == 0)
            throw r.Error("FoilReq document requires at least one block.");
        if (!r.IsEof)
            throw r.Error($"Unexpected trailing token '{r.Current.Value}'.", r.Current);
        if (brief is null)
            throw r.Error("FoilReq document requires a 'brief' block.");
        if (rider is null)
            throw r.Error("FoilReq document requires a 'rider' block.");
        if (water is null)
            throw r.Error("FoilReq document requires a 'water' block.");

        return new FoilReq2Document(
            version,
            brief,
            rider,
            water,
            envelope,
            stiffness,
            references,
            objectives,
            maneuvers,
            openQuestions);
    }

    private static FoilReqStiffnessBlock ParseStiffnessBlock(TokenReader r)
    {
        var openTok = r.Current;
        r.ExpectSymbol("{");
        string? construction = null;
        FoilReqTag? constructionTag = null;
        string? laminate = null;
        FoilReqTag? laminateTag = null;
        FoilReqQty? fiberBias = null;
        FoilReqTag? fiberBiasTag = null;
        FoilReqQty? skinThickness = null;
        FoilReqTag? skinThicknessTag = null;
        FoilReqConstraint? maxTipDeflection = null;
        FoilReqConstraint? maxTipTwist = null;
        double? loadFactor = null;
        FoilReqTag? loadFactorTag = null;
        string? scope = null;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (!r.MatchSymbol("}"))
        {
            if (r.IsEof)
                throw r.Error("Unexpected end of file inside 'stiffness' block.");
            var keyTok = r.ExpectWordToken();
            if (!seen.Add(keyTok.Value))
                throw r.Error($"Duplicate stiffness field '{keyTok.Value}'.", keyTok);
            r.ExpectSymbol(":");

            switch (keyTok.Value)
            {
                case "construction":
                    var cTok = r.ExpectWordToken();
                    if (!FoilReq2Document.AllowedConstructions.Contains(cTok.Value))
                        throw r.Error($"Unknown stiffness.construction '{cTok.Value}'.", cTok);
                    construction = cTok.Value;
                    constructionTag = ParseTag(r);
                    r.ExpectSymbol(";");
                    break;
                case "laminate":
                    var lTok = r.ExpectWordToken();
                    if (!FoilReq2Document.AllowedLaminates.Contains(lTok.Value))
                        throw r.Error($"Unknown stiffness.laminate '{lTok.Value}'.", lTok);
                    laminate = lTok.Value;
                    laminateTag = ParseTag(r);
                    r.ExpectSymbol(";");
                    break;
                case "fiber_bias_deg":
                    fiberBias = ParseQty(r);
                    fiberBiasTag = ParseTag(r);
                    r.ExpectSymbol(";");
                    break;
                case "skin_thickness":
                    skinThickness = ParseQty(r);
                    skinThicknessTag = ParseTag(r);
                    r.ExpectSymbol(";");
                    break;
                case "max_tip_deflection":
                {
                    string comp = ParseComparator(r);
                    var qty = ParseQty(r);
                    var prio = TryParsePriority(r);
                    var tag = ParseTag(r);
                    r.ExpectSymbol(";");
                    maxTipDeflection = new FoilReqConstraint("max_tip_deflection", comp, qty, false, prio, tag);
                    break;
                }
                case "max_tip_twist":
                {
                    string comp = ParseComparator(r);
                    var qty = ParseQty(r);
                    var prio = TryParsePriority(r);
                    var tag = ParseTag(r);
                    r.ExpectSymbol(";");
                    maxTipTwist = new FoilReqConstraint("max_tip_twist", comp, qty, false, prio, tag);
                    break;
                }
                case "load_factor":
                {
                    var numTok = r.ExpectNumber();
                    if (!double.TryParse(numTok.Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double lf) || !double.IsFinite(lf))
                        throw r.Error($"Invalid load_factor '{numTok.Value}'.", numTok);
                    loadFactor = lf;
                    loadFactorTag = ParseTag(r);
                    r.ExpectSymbol(";");
                    break;
                }
                case "scope":
                {
                    var sTok = r.ExpectString();
                    if (!string.Equals(sTok.Value, FoilReq2Document.SizingOnlyScope, StringComparison.Ordinal))
                        throw r.Error($"stiffness.scope must be \"{FoilReq2Document.SizingOnlyScope}\".", sTok, ScopeErrorCode);
                    scope = sTok.Value;
                    r.ExpectSymbol(";");
                    break;
                }
                default:
                    throw r.Error($"Unknown stiffness field '{keyTok.Value}'.", keyTok);
            }
        }

        if (construction is null || constructionTag is null)
            throw r.Error("stiffness block requires 'construction'.", openTok);
        if (laminate is null || laminateTag is null)
            throw r.Error("stiffness block requires 'laminate'.", openTok);
        if (scope is null)
            throw r.Error($"stiffness block requires scope: \"{FoilReq2Document.SizingOnlyScope}\";.", openTok, ScopeErrorCode);

        return new FoilReqStiffnessBlock(
            construction,
            constructionTag,
            laminate,
            laminateTag,
            fiberBias,
            fiberBiasTag,
            skinThickness,
            skinThicknessTag,
            maxTipDeflection,
            maxTipTwist,
            loadFactor,
            loadFactorTag,
            scope);
    }

    private static FoilReqBrief ParseBriefBlock(TokenReader r)
    {
        r.ExpectSymbol("{");
        r.ExpectWord("discipline");
        r.ExpectSymbol(":");
        var discTok = r.ExpectWordToken();
        if (!FoilReqDocument.AllowedDisciplines.Contains(discTok.Value))
            throw r.Error($"Unknown discipline '{discTok.Value}'.", discTok);
        r.ExpectSymbol(";");

        r.ExpectWord("skill");
        r.ExpectSymbol(":");
        var skillTok = r.ExpectWordToken();
        if (!FoilReqDocument.AllowedSkills.Contains(skillTok.Value))
            throw r.Error($"Unknown skill '{skillTok.Value}'.", skillTok);
        r.ExpectSymbol(";");
        r.ExpectSymbol("}");
        return new FoilReqBrief(discTok.Value, skillTok.Value);
    }

    private static FoilReqRider ParseRiderBlock(TokenReader r)
    {
        r.ExpectSymbol("{");
        var fields = new List<FoilReqRiderField>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (!r.MatchSymbol("}"))
        {
            var keyTok = r.ExpectWordToken();
            if (!FoilReqDocument.AllowedRiderFields.Contains(keyTok.Value))
                throw r.Error($"Unknown rider field '{keyTok.Value}'.", keyTok);
            if (!seen.Add(keyTok.Value))
                throw r.Error($"Duplicate rider field '{keyTok.Value}'.", keyTok);
            r.ExpectSymbol(":");
            var qty = ParseQty(r);
            var tag = ParseTag(r);
            r.ExpectSymbol(";");
            fields.Add(new FoilReqRiderField(keyTok.Value, qty, tag));
        }
        if (fields.Count == 0)
            throw r.Error("rider block requires at least one field.");
        return new FoilReqRider(fields);
    }

    private static FoilReqWater ParseWaterBlock(TokenReader r)
    {
        r.ExpectSymbol("{");
        string? kind = null;
        FoilReqTag? kindTag = null;
        FoilReqQty? temp = null;
        FoilReqTag? tempTag = null;
        FoilReqQty? depthRef = null;
        FoilReqTag? depthTag = null;
        bool depthUnknown = false;
        FoilReqQty? pAtm = null;
        FoilReqTag? pAtmTag = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        while (!r.MatchSymbol("}"))
        {
            var keyTok = r.ExpectWordToken();
            if (!seen.Add(keyTok.Value))
                throw r.Error($"Duplicate water field '{keyTok.Value}'.", keyTok);
            r.ExpectSymbol(":");
            switch (keyTok.Value)
            {
                case "kind":
                    var wKind = r.ExpectWordToken();
                    if (wKind.Value is not ("salt" or "fresh"))
                        throw r.Error($"water.kind must be 'salt' or 'fresh', got '{wKind.Value}'.", wKind);
                    kind = wKind.Value;
                    kindTag = ParseTag(r);
                    r.ExpectSymbol(";");
                    break;
                case "temp":
                    temp = ParseQty(r);
                    tempTag = ParseTag(r);
                    r.ExpectSymbol(";");
                    break;
                case "depth_ref":
                    if (r.MatchSymbol("?"))
                    {
                        depthUnknown = true;
                        depthRef = null;
                    }
                    else
                    {
                        depthRef = ParseQty(r);
                    }
                    depthTag = ParseTag(r);
                    r.ExpectSymbol(";");
                    break;
                case "p_atm":
                    pAtm = ParseQty(r);
                    pAtmTag = ParseTag(r);
                    r.ExpectSymbol(";");
                    break;
                default:
                    throw r.Error($"Unknown water field '{keyTok.Value}'.", keyTok);
            }
        }

        if (kind is null || kindTag is null)
            throw r.Error("water block requires 'kind'.");
        if (temp is null || tempTag is null)
            throw r.Error("water block requires 'temp'.");

        return new FoilReqWater(kind, kindTag, temp, tempTag, depthRef, depthTag, depthUnknown, pAtm, pAtmTag);
    }

    private static List<FoilReqConstraint> ParseEnvelopeBlock(TokenReader r)
    {
        r.ExpectSymbol("{");
        var list = new List<FoilReqConstraint>();
        while (!r.MatchSymbol("}"))
        {
            var keyTok = r.ExpectWordToken();
            if (keyTok.Value != "taper" && !FoilReqDocument.AllowedConstraintKeys.Contains(keyTok.Value))
                throw r.Error($"Unknown envelope constraint key '{keyTok.Value}'.", keyTok);
            r.ExpectSymbol(":");
            string comp = ParseComparator(r);
            FoilReqQty? qty = null;
            bool isUnknown = false;
            if (r.MatchSymbol("?"))
                isUnknown = true;
            else
                qty = ParseQty(r);
            if (keyTok.Value == "taper" && qty != null &&
                (qty.Unit != null || qty.Value is < RecipeSeeder.MinTaper or > RecipeSeeder.MaxTaper))
                throw r.Error("Taper must be a dimensionless tip-to-root ratio between 0.02 and 1.", keyTok);
            var priority = TryParsePriority(r);
            var tag = ParseTag(r);
            r.ExpectSymbol(";");
            list.Add(new FoilReqConstraint(keyTok.Value, comp, qty, isUnknown, priority, tag));
        }
        if (list.Count == 0)
            throw r.Error("envelope block requires at least one constraint line.");
        return list;
    }

    private static FoilReqReference ParseReferenceBlock(TokenReader r)
    {
        var nameTok = r.ExpectString();
        r.ExpectSymbol("{");

        r.ExpectWord("traits");
        r.ExpectSymbol(":");
        r.ExpectSymbol("[");
        var traits = new List<string>();
        var firstTrait = r.ExpectWordToken();
        if (!TraitRegex.IsMatch(firstTrait.Value))
            throw r.Error($"Invalid trait identifier '{firstTrait.Value}'.", firstTrait);
        traits.Add(firstTrait.Value);
        while (r.MatchSymbol(","))
        {
            var nextTrait = r.ExpectWordToken();
            if (!TraitRegex.IsMatch(nextTrait.Value))
                throw r.Error($"Invalid trait identifier '{nextTrait.Value}'.", nextTrait);
            traits.Add(nextTrait.Value);
        }
        r.ExpectSymbol("]");
        r.ExpectSymbol(";");

        r.ExpectWord("policy");
        r.ExpectSymbol(":");
        var policyTok = r.ExpectString();
        if (policyTok.Value != FoilReqDocument.ConceptualReferencePolicy)
            throw r.Error($"reference.policy must be \"{FoilReqDocument.ConceptualReferencePolicy}\".", policyTok);
        r.ExpectSymbol(";");

        r.ExpectWord("confidence");
        r.ExpectSymbol(":");
        var confTok = r.ExpectWordToken();
        if (confTok.Value is not ("Inferred" or "Flagged"))
            throw r.Error($"reference.confidence must be 'Inferred' or 'Flagged', got '{confTok.Value}'.", confTok);
        r.ExpectSymbol(";");
        r.ExpectSymbol("}");

        return new FoilReqReference(nameTok.Value, traits, policyTok.Value, confTok.Value);
    }

    private static List<FoilReqObjective> ParseObjectivesBlock(TokenReader r)
    {
        r.ExpectSymbol("{");
        var list = new List<FoilReqObjective>();
        while (!r.MatchSymbol("}"))
        {
            var keyTok = r.ExpectWordToken();
            if (!IdentRegex.IsMatch(keyTok.Value))
                throw r.Error($"Invalid objective identifier '{keyTok.Value}'.", keyTok);
            r.ExpectSymbol(":");

            string? comp = null;
            FoilReqQty? qty = null;
            FoilReqPriority? valuePriority = null;
            bool isUnknown = false;

            if (r.IsComparator())
            {
                comp = ParseComparator(r);
                qty = ParseQty(r);
            }
            else if (r.MatchSymbol("?"))
            {
                isUnknown = true;
            }
            else if (TryParsePriority(r) is { } vp)
            {
                valuePriority = vp;
            }
            else
            {
                throw r.Error($"Expected comparator + quantity, priority, or '?' in objective '{keyTok.Value}'.", r.Current);
            }

            var extraPriority = TryParsePriority(r);
            var tag = ParseTag(r);
            r.ExpectSymbol(";");
            list.Add(new FoilReqObjective(keyTok.Value, comp, qty, valuePriority, isUnknown, extraPriority, tag));
        }
        if (list.Count == 0)
            throw r.Error("objectives block requires at least one line.");
        return list;
    }

    private static List<FoilReqManeuver> ParseManeuversBlock(TokenReader r)
    {
        r.ExpectSymbol("{");
        var list = new List<FoilReqManeuver>();
        while (!r.MatchSymbol("}"))
        {
            var keyTok = r.ExpectWordToken();
            if (!IdentRegex.IsMatch(keyTok.Value))
                throw r.Error($"Invalid maneuver identifier '{keyTok.Value}'.", keyTok);
            r.ExpectSymbol(":");
            var descTok = r.ExpectString();
            var prio = TryParsePriority(r) ?? throw r.Error($"Maneuver '{keyTok.Value}' requires a priority.", r.Current);
            var tag = ParseTag(r);
            r.ExpectSymbol(";");
            list.Add(new FoilReqManeuver(keyTok.Value, descTok.Value, prio, tag));
        }
        if (list.Count == 0)
            throw r.Error("maneuvers block requires at least one line.");
        return list;
    }

    private static List<FoilReqOpenQuestion> ParseOpenQuestionsBlock(TokenReader r)
    {
        r.ExpectSymbol("{");
        var list = new List<FoilReqOpenQuestion>();
        while (!r.MatchSymbol("}"))
        {
            var idTok = r.ExpectWordToken();
            if (!IdentRegex.IsMatch(idTok.Value))
                throw r.Error($"Invalid open_question identifier '{idTok.Value}'.", idTok);
            r.ExpectSymbol(":");
            var promptTok = r.ExpectString();
            var stateTok = r.ExpectTagToken();
            if (!FoilReqDocument.AllowedQuestionStates.Contains(stateTok.Value))
                throw r.Error($"Question state must be @open, @resolved, or @skipped; got '{stateTok.Value}'.", stateTok);
            r.ExpectSymbol(";");
            list.Add(new FoilReqOpenQuestion(idTok.Value, promptTok.Value, stateTok.Value));
        }
        return list;
    }

    private static string ParseComparator(TokenReader r)
    {
        var tok = r.Current;
        if (tok.Kind == TokKind.Symbol && tok.Value is "<=" or ">=" or "~" or "=")
        {
            r.Advance();
            return tok.Value;
        }
        throw r.Error($"Expected comparator (<=, >=, ~, =), got '{tok.Value}'.", tok);
    }

    private static FoilReqQty ParseQty(TokenReader r)
    {
        var numTok = r.ExpectNumber();
        if (!double.TryParse(numTok.Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double val) ||
            !double.IsFinite(val))
        {
            throw r.Error($"Invalid numeric literal '{numTok.Value}'.", numTok);
        }

        string? unit = null;
        if (!r.IsEof && r.Current.Kind is TokKind.Word or TokKind.Symbol)
        {
            if (r.Current.Value == "%")
            {
                unit = "%";
                r.Advance();
            }
            else if (r.Current.Kind == TokKind.Word && FoilReqDocument.AllowedUnits.Contains(r.Current.Value))
            {
                unit = r.Current.Value;
                r.Advance();
            }
        }
        return new FoilReqQty(val, unit);
    }

    private static FoilReqPriority? TryParsePriority(TokenReader r)
    {
        if (r.IsEof || r.Current.Kind != TokKind.Word) return null;
        string w = r.Current.Value;
        if (w is "hard" or "high" or "medium" or "low")
        {
            r.Advance();
            return new FoilReqPriority(w);
        }
        if (w == "soft")
        {
            r.Advance();
            r.ExpectSymbol("(");
            var numTok = r.ExpectNumber();
            if (!double.TryParse(numTok.Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double weight) ||
                !double.IsFinite(weight) || weight < 0.0 || weight > 1.0)
            {
                throw r.Error($"soft(...) weight must be finite in [0.0, 1.0], got '{numTok.Value}'.", numTok);
            }
            r.ExpectSymbol(")");
            return new FoilReqPriority("soft", weight);
        }
        return null;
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

    private sealed class ParseFailure(string message, int line, int column, string errorCode = SyntaxErrorCode) : Exception(message)
    {
        public int Line { get; } = line;
        public int Column { get; } = column;
        public string ErrorCode { get; } = errorCode;
    }

    private static List<Token> Tokenize(string src)
    {
        var list = new List<Token>();
        int i = 0;
        int line = 1;
        int col = 1;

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

            int startLine = line;
            int startCol = col;

            if (c == '"')
            {
                i++; col++;
                var sb = new StringBuilder();
                bool closed = false;
                while (i < src.Length)
                {
                    char ch = src[i++];
                    col++;
                    if (ch == '"') { closed = true; break; }
                    if (ch is '\n' or '\r')
                        throw new ParseFailure("Unterminated string literal.", startLine, startCol);
                    if (ch == '\\')
                    {
                        if (i >= src.Length)
                            throw new ParseFailure("Unterminated escape in string literal.", line, col);
                        char esc = src[i++];
                        col++;
                        sb.Append(esc switch { '"' => '"', '\\' => '\\', 'n' => '\n', 't' => '\t', _ => esc });
                    }
                    else
                    {
                        sb.Append(ch);
                    }
                }
                if (!closed) throw new ParseFailure("Unterminated string literal.", startLine, startCol);
                list.Add(new Token(TokKind.String, sb.ToString(), startLine, startCol));
                continue;
            }

            if (c == '@')
            {
                int start = i;
                i++; col++;
                while (i < src.Length && (char.IsAsciiLetterLower(src[i]) || char.IsAsciiDigit(src[i]) || src[i] == '_'))
                {
                    i++; col++;
                }
                string tagVal = src[start..i];
                if (tagVal.Length < 2) throw new ParseFailure("Empty '@' tag.", startLine, startCol);
                list.Add(new Token(TokKind.Tag, tagVal, startLine, startCol));
                continue;
            }

            if ((c == '<' || c == '>') && i + 1 < src.Length && src[i + 1] == '=')
            {
                list.Add(new Token(TokKind.Symbol, src.Substring(i, 2), startLine, startCol));
                i += 2; col += 2;
                continue;
            }

            if (c is '{' or '}' or '[' or ']' or '(' or ')' or ':' or ';' or ',' or '?' or '~' or '=' or '%')
            {
                list.Add(new Token(TokKind.Symbol, c.ToString(), startLine, startCol));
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
                if (!NumberRegex.IsMatch(numStr))
                    throw new ParseFailure($"Malformed number '{numStr}'.", startLine, startCol);
                list.Add(new Token(TokKind.Number, numStr, startLine, startCol));
                continue;
            }

            if (char.IsAsciiLetter(c))
            {
                int start = i;
                while (i < src.Length && (char.IsAsciiLetterOrDigit(src[i]) || src[i] is '_' or '-' or '/'))
                {
                    i++; col++;
                }
                list.Add(new Token(TokKind.Word, src[start..i], startLine, startCol));
                continue;
            }

            throw new ParseFailure($"Unexpected character '{c}'.", startLine, startCol);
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

        public bool IsComparator() => Current.Kind == TokKind.Symbol && Current.Value is "<=" or ">=" or "~" or "=";

        public void ExpectSymbol(string sym)
        {
            if (!MatchSymbol(sym)) throw Error($"Expected '{sym}', got '{Current.Value}'.", Current);
        }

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

        public ParseFailure Error(string msg, Token? tok = null, string code = SyntaxErrorCode)
        {
            var t = tok ?? Current;
            return new ParseFailure(msg, t.Line, t.Column, code);
        }
    }
}

/// <summary>Canonical deterministic formatter and <c>BLAKE3(JCS)</c> hasher for <see cref="FoilReq2Document"/>.</summary>
public static class FoilReq2Serializer
{
    public static string Format(FoilReq2Document doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var sb = new StringBuilder(1024);
        sb.Append("foilreq ").Append(FoilReqSerializer.QuoteString(doc.Version)).Append(" {\n");

        sb.Append("  brief {\n");
        sb.Append("    discipline: ").Append(doc.Brief.Discipline).Append(";\n");
        sb.Append("    skill: ").Append(doc.Brief.Skill).Append(";\n");
        sb.Append("  }\n");

        sb.Append("  rider {\n");
        foreach (var field in doc.Rider.Fields)
            sb.Append("    ").Append(field.Key).Append(": ").Append(field.Quantity.Format()).Append(' ').Append(field.Tag.Format()).Append(";\n");
        sb.Append("  }\n");

        sb.Append("  water {\n");
        sb.Append("    kind: ").Append(doc.Water.Kind).Append(' ').Append(doc.Water.KindTag.Format()).Append(";\n");
        sb.Append("    temp: ").Append(WaterTemperatureText.ForDocument(doc.Water.Temp)).Append(' ').Append(doc.Water.TempTag.Format()).Append(";\n");
        if (doc.Water.DepthExplicitUnknown)
        {
            var dTag = doc.Water.DepthRefTag ?? new FoilReqTag("@unknown");
            sb.Append("    depth_ref: ? ").Append(dTag.Format()).Append(";\n");
        }
        else if (doc.Water.DepthRef is { } dr)
        {
            var dTag = doc.Water.DepthRefTag ?? new FoilReqTag("@defaulted");
            sb.Append("    depth_ref: ").Append(dr.Format()).Append(' ').Append(dTag.Format()).Append(";\n");
        }
        if (doc.Water.PAtm is { } patm)
        {
            var pTag = doc.Water.PAtmTag ?? new FoilReqTag("@defaulted");
            sb.Append("    p_atm: ").Append(patm.Format()).Append(' ').Append(pTag.Format()).Append(";\n");
        }
        sb.Append("  }\n");

        if (doc.Envelope.Count > 0)
        {
            sb.Append("  envelope {\n");
            foreach (var c in doc.Envelope)
            {
                sb.Append("    ").Append(c.Key).Append(": ").Append(c.Comparator).Append(' ');
                sb.Append(c.IsUnknown || c.Quantity is null ? "?" : c.Quantity.Format());
                if (c.Priority is { } prio) sb.Append(' ').Append(prio.Format());
                sb.Append(' ').Append(c.Tag.Format()).Append(";\n");
            }
            sb.Append("  }\n");
        }

        if (doc.Stiffness is { } s)
        {
            sb.Append("  stiffness {\n");
            sb.Append("    construction: ").Append(s.Construction).Append(' ').Append(s.ConstructionTag.Format()).Append(";\n");
            sb.Append("    laminate: ").Append(s.Laminate).Append(' ').Append(s.LaminateTag.Format()).Append(";\n");
            if (s.FiberBiasDeg is { } fb)
                sb.Append("    fiber_bias_deg: ").Append(fb.Format()).Append(' ').Append((s.FiberBiasTag ?? new FoilReqTag("@defaulted")).Format()).Append(";\n");
            if (s.SkinThickness is { } st)
                sb.Append("    skin_thickness: ").Append(st.Format()).Append(' ').Append((s.SkinThicknessTag ?? new FoilReqTag("@stated")).Format()).Append(";\n");
            if (s.MaxTipDeflection is { } md)
            {
                sb.Append("    max_tip_deflection: ").Append(md.Comparator).Append(' ').Append(md.Quantity!.Format());
                if (md.Priority is { } p) sb.Append(' ').Append(p.Format());
                sb.Append(' ').Append(md.Tag.Format()).Append(";\n");
            }
            if (s.MaxTipTwist is { } mt)
            {
                sb.Append("    max_tip_twist: ").Append(mt.Comparator).Append(' ').Append(mt.Quantity!.Format());
                if (mt.Priority is { } p) sb.Append(' ').Append(p.Format());
                sb.Append(' ').Append(mt.Tag.Format()).Append(";\n");
            }
            if (s.LoadFactor is { } lf)
            {
                sb.Append("    load_factor: ").Append(lf.ToString("0.######", CultureInfo.InvariantCulture))
                  .Append(' ').Append((s.LoadFactorTag ?? new FoilReqTag("@defaulted")).Format()).Append(";\n");
            }
            sb.Append("    scope: ").Append(FoilReqSerializer.QuoteString(s.Scope)).Append(";\n");
            sb.Append("  }\n");
        }

        foreach (var r in doc.References)
        {
            sb.Append("  reference ").Append(FoilReqSerializer.QuoteString(r.Name)).Append(" {\n");
            sb.Append("    traits: [").Append(string.Join(", ", r.Traits)).Append("];\n");
            sb.Append("    policy: ").Append(FoilReqSerializer.QuoteString(r.Policy)).Append(";\n");
            sb.Append("    confidence: ").Append(r.Confidence).Append(";\n");
            sb.Append("  }\n");
        }

        if (doc.Objectives.Count > 0)
        {
            sb.Append("  objectives {\n");
            foreach (var o in doc.Objectives)
            {
                sb.Append("    ").Append(o.Key).Append(": ");
                if (o.Comparator is not null && o.Quantity is not null)
                    sb.Append(o.Comparator).Append(' ').Append(o.Quantity.Format());
                else if (o.IsUnknown)
                    sb.Append('?');
                else if (o.ValuePriority is not null)
                    sb.Append(o.ValuePriority.Format());
                if (o.Priority is { } prio) sb.Append(' ').Append(prio.Format());
                sb.Append(' ').Append(o.Tag.Format()).Append(";\n");
            }
            sb.Append("  }\n");
        }

        if (doc.Maneuvers.Count > 0)
        {
            sb.Append("  maneuvers {\n");
            foreach (var m in doc.Maneuvers)
            {
                sb.Append("    ").Append(m.Key).Append(": ")
                  .Append(FoilReqSerializer.QuoteString(m.Description)).Append(' ')
                  .Append(m.Priority.Format()).Append(' ')
                  .Append(m.Tag.Format()).Append(";\n");
            }
            sb.Append("  }\n");
        }

        if (doc.OpenQuestions.Count > 0)
        {
            sb.Append("  open_questions {\n");
            foreach (var q in doc.OpenQuestions)
            {
                sb.Append("    ").Append(q.Id).Append(": ")
                  .Append(FoilReqSerializer.QuoteString(q.Prompt)).Append(' ')
                  .Append(q.State).Append(";\n");
            }
            sb.Append("  }\n");
        }

        sb.Append("}\n");
        return sb.ToString();
    }

    public static string ComputeContentHash(FoilReq2Document doc)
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

public sealed record FoilReq2ValidationResult(
    bool IsValid,
    bool HasBlockingError,
    IReadOnlyList<FoilReqFinding> Findings,
    FoilReqValidationResult BaseValidation,
    double? CavitationSigmaAtCeiling,
    double? EstimatedTipDeflectionPercentSemispan);

/// <summary>
/// Deterministic Tier-0 validator for <see cref="FoilReq2Document"/>: delegates base checks to <see cref="FoilReqValidator"/>,
/// enforces <c>ADR-0017</c> sizing-only scope and <c>skin_over_core</c> bounds, and flags physical tension between
/// thin-section cavitation ceilings and laminate bending deflection.
/// </summary>
public static class FoilReq2Validator
{
    public const string StiffnessTensionCode = "STU-STIFFNESS-TENSION";
    public const string StiffnessScopeCode = "STU-STIFFNESS-SCOPE";
    public const string StiffnessBoundsCode = "STU-FOILREQ-BOUNDS";
    public const string StiffnessLaminateCode = "STIFFNESS-LAMINATE";

    public static FoilReq2ValidationResult Validate(FoilReq2Document doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var baseVal = FoilReqValidator.Validate(doc.ToFoilReq1Document());
        var findings = new List<FoilReqFinding>(baseVal.Findings);
        bool blocking = baseVal.HasBlockingError;

        double? cavSigma = ComputeCavitationSigma(doc, baseVal.WaterDensityKgPerM3);
        double? estTipDeflectionPct = null;

        if (doc.Stiffness is { } s)
        {
            if (!string.Equals(s.Scope, StiffnessScope.SizingOnly, StringComparison.Ordinal))
            {
                blocking = true;
                findings.Add(new FoilReqFinding(
                    StiffnessScopeCode,
                    "error",
                    "stiffness.scope",
                    $"Stiffness block requires scope \"{StiffnessScope.SizingOnly}\"."));
            }

            LaminatePreset? laminatePreset = StiffnessLaminates.All.FirstOrDefault(
                p => string.Equals(p.Id, s.Laminate, StringComparison.Ordinal));
            if (laminatePreset is null)
            {
                blocking = true;
                findings.Add(new FoilReqFinding(
                    StiffnessLaminateCode,
                    "error",
                    "stiffness.laminate",
                    $"Unknown laminate preset '{s.Laminate}'."));
            }

            if (s.Construction == StiffnessConstructions.SkinOverCore)
            {
                if (s.SkinThickness is null || !s.SkinThickness.TryToMeters(out double tMeters) || tMeters < 0.0003 || tMeters > 0.015)
                {
                    blocking = true;
                    findings.Add(new FoilReqFinding(
                        StiffnessBoundsCode,
                        "error",
                        "stiffness.skin_thickness",
                        "skin_over_core construction requires skin_thickness in [0.3 mm, 15 mm]."));
                }
            }

            if (s.FiberBiasDeg is { } fb && (!double.IsFinite(fb.Value) || fb.Value < -45.0 || fb.Value > 45.0))
            {
                blocking = true;
                findings.Add(new FoilReqFinding(
                    StiffnessBoundsCode,
                    "error",
                    "stiffness.fiber_bias_deg",
                    "fiber_bias_deg must lie within [-45, +45] deg."));
            }

            if (s.LoadFactor is { } lf && (!double.IsFinite(lf) || lf <= 0.0 || lf > 10.0))
            {
                blocking = true;
                findings.Add(new FoilReqFinding(
                    StiffnessBoundsCode,
                    "error",
                    "stiffness.load_factor",
                    "load_factor must be in (0, 10]."));
            }

            if (laminatePreset is not null)
            {
                estTipDeflectionPct = EstimateScreeningDeflectionPercent(doc, baseVal, s, laminatePreset.YoungModulusPa);
                double limitPct = ResolveDeflectionLimitPercent(s);

                if (estTipDeflectionPct is { } defPct && defPct > limitPct)
                {
                    string cavPart = cavSigma is { } sig
                        ? string.Create(CultureInfo.InvariantCulture, $" while the cavitation ceiling yields sigma = {sig:0.000}")
                        : "";
                    findings.Add(new FoilReqFinding(
                        StiffnessTensionCode,
                        "warning",
                        "stiffness",
                        string.Create(CultureInfo.InvariantCulture,
                            $"Stiffness tension (sizing estimate only, not structural sign-off): estimated tip deflection is {defPct:0.00}% of semispan against a {limitPct:0.0}% target{cavPart}. Consider higher-modulus UD carbon or thicker root t/c."),
                        SuggestedValue: "ud-sm-carbon-135 with 11.2% root t/c",
                        ComputedValue: defPct));
                }
            }
        }

        return new FoilReq2ValidationResult(
            IsValid: !blocking,
            HasBlockingError: blocking,
            Findings: findings,
            BaseValidation: baseVal,
            CavitationSigmaAtCeiling: cavSigma,
            EstimatedTipDeflectionPercentSemispan: estTipDeflectionPct);
    }

    private static double? ComputeCavitationSigma(FoilReq2Document doc, double rho)
    {
        var cavObj = doc.FindObjective("cavitation_ceiling") ?? doc.FindObjective("max_speed");
        if (cavObj?.Quantity is null || !cavObj.Quantity.TryToMps(out double vMps) || vMps <= 1.0)
            return null;

        double pAtm = doc.Water.PAtm is { } pQty && pQty.TryToPa(out double pa) ? pa : DisciplinePresets.StandardAtmospherePa;
        double hRef = doc.Water.DepthRef is { } dQty && dQty.TryToMeters(out double dm) ? dm : 0.45;
        double pv = string.Equals(doc.Water.Kind, "salt", StringComparison.OrdinalIgnoreCase)
            ? DisciplinePresets.DefaultSaltWater15C.Pv
            : DisciplinePresets.DefaultFreshWater15C.Pv;
        double q = 0.5 * rho * vMps * vMps;
        return (pAtm + rho * GoalStateVersion.StandardGravity * hRef - pv) / q;
    }

    // Closed-form elliptic-load cantilever screening estimate matching KB 12 / spec §A3 order-of-magnitude check.
    // Returns null whenever max_span, implied area, or root_tc is not explicitly stated (no silent geometry fallbacks, NG1/spec §A5).
    private static double? EstimateScreeningDeflectionPercent(FoilReq2Document doc, FoilReqValidationResult baseVal, FoilReqStiffnessBlock s, double youngModulusPa)
    {
        if (baseVal.ImpliedLoadNewtons is not { } loadN || loadN <= 0.0) return null;
        if (doc.FindConstraint("max_span") is not { IsUnknown: false, Quantity: { } sq } || !sq.TryToMeters(out double spanM) || spanM <= 0.3)
            return null;
        if (baseVal.ImpliedAreaSquareMeters is not { } areaM2 || areaM2 <= 0.0)
            return null;
        if (doc.FindConstraint("root_tc") is not { IsUnknown: false, Quantity: { } tcq } || tcq.Value <= 0.0)
            return null;

        double halfSpan = 0.5 * spanM;
        double meanChord = areaM2 / spanM;
        // assume: root chord is ~1.25x mean chord for a typical tapered hydrofoil before FoilDSL synthesis; confirm: Tier-1 StiffnessSizingEngine.Evaluate on the synthesized FoilDSL 4.3 loft at P2; if false: P1 screening over- or under-estimates root EI for strongly non-tapered planforms, never affects P2 beam results.
        double rootChord = meanChord * 1.25;

        double rootTc = tcq.Unit == "%" ? tcq.Value / 100.0 : tcq.Value;
        double tMax = rootChord * rootTc;

        // Verified KB 12 §3 / line 188 closed-polygon inertia factor for a 10% NACA airfoil section (I_xx = 0.0394 * c * t^3).
        double iRoot = 0.0394 * rootChord * tMax * tMax * tMax;
        if (s.Construction == StiffnessConstructions.SkinOverCore && s.SkinThickness is { } skq && skq.TryToMeters(out double skM))
        {
            double innerT = Math.Max(0.0, tMax - 2.0 * skM);
            iRoot = Math.Max(1e-12, iRoot - 0.0394 * rootChord * innerT * innerT * innerT);
        }

        // assume: tapered-wing effective bending rigidity over the semispan is ~0.55 * EI_root; confirm: 20-element variable-section StiffnessSizingEngine.Evaluate at P2; if false: P1 warning threshold shifts slightly for extreme taper ratios, P2 exact integration remains authoritative.
        double eiEff = youngModulusPa * iRoot * 0.55;
        if (eiEff <= 0.0) return null;

        double loadFactor = s.LoadFactor ?? 1.0;
        double halfLoad = 0.5 * loadN * loadFactor;
        // assume: cantilever tip deflection under elliptic/tapered span load scales as 0.145 * F_half * L^3 / EI_eff (between uniform 0.125 and triangular 0.200); confirm: StiffnessSizingEngine.Evaluate elliptic-load FEM integration at P2; if false: P1 screening percentage deviates slightly from P2 FEM value, never alters P2 or structural disclosures.
        double wTipMeters = 0.145 * halfLoad * halfSpan * halfSpan * halfSpan / eiEff;
        return (wTipMeters / halfSpan) * 100.0;
    }

    private static double ResolveDeflectionLimitPercent(FoilReqStiffnessBlock s)
    {
        if (s.MaxTipDeflection?.Quantity is { } q && q.Unit == "%" && q.Value > 0)
            return q.Value;
        return 2.5;
    }
}

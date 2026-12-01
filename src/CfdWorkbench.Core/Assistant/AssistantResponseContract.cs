using System.Globalization;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Core.Notebook;

namespace CfdWorkbench.Core.Assistant;

/// <summary>Value shape of one contract field (the subset of JSON Schema the validators enforce).</summary>
public enum ContractValueType
{
    String,
    Number,
    Integer,
    Boolean,
    Object,
    Array,
    StringOrNumber,
    AnyOfObjects
}

/// <summary>One node of a response shape. <c>Properties</c> for objects, <c>Items</c> for arrays, <c>Variants</c> for any-of objects.</summary>
public sealed record ContractType(
    ContractValueType Kind,
    IReadOnlyList<ContractField>? Properties = null,
    ContractType? Items = null,
    IReadOnlyList<string>? AllowedValues = null,
    IReadOnlyList<ContractType>? Variants = null);

public sealed record ContractField(string Name, ContractType Type, bool Required, string Description);

/// <summary>One accepted root shape of a proposal kind, with an example the validator shows.</summary>
public sealed record ContractVariant(string Label, IReadOnlyList<ContractField> Fields, string Example)
{
    public IReadOnlySet<string> RootFieldNames { get; } = Fields.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);

    /// <summary>Property names of the object-valued root field <paramref name="fieldName"/>.</summary>
    public IReadOnlySet<string> NestedFieldNames(string fieldName) =>
        (Fields.Single(f => f.Name == fieldName).Type.Properties ?? throw new InvalidOperationException($"'{fieldName}' is not an object field."))
            .Select(p => p.Name)
            .ToHashSet(StringComparer.Ordinal);
}

/// <summary>
/// The response contract of one <see cref="AssistantProposalKind"/>: the single definition the prompt text, the
/// provider JSON schema and the validator root allowlists are all read from (investigation notebook-schema-refusal, P1/P2).
/// The validators stay the authority on values; the contract tells the model what they accept.
/// </summary>
public sealed record AssistantResponseContract(
    AssistantProposalKind Kind,
    IReadOnlyList<ContractVariant> Variants,
    IReadOnlyList<string> Rules,
    string? Appendix = null)
{
    public const string ReplyInstruction =
        "Reply with exactly one JSON object and nothing else: no prose before or after it, no Markdown, no code fences. " +
        "Use only the fields listed below; any other field is refused. Omit an optional field rather than inventing a value.";

    /// <summary>The sole variant; throws for a kind with several shapes.</summary>
    public ContractVariant Single => Variants.Count == 1
        ? Variants[0]
        : throw new InvalidOperationException($"{Kind} has {Variants.Count} response shapes.");

    public string RenderPromptText()
    {
        var sb = new StringBuilder(2048);
        sb.Append("RESPONSE CONTRACT (").Append(Kind).Append(")\n").Append(ReplyInstruction).Append('\n');
        if (Variants.Count > 1)
            sb.Append("Return exactly one of these ").Append(Variants.Count.ToString(CultureInfo.InvariantCulture)).Append(" shapes.\n");
        foreach (var variant in Variants)
        {
            sb.Append('\n');
            if (Variants.Count > 1)
                sb.Append("Shape '").Append(variant.Label).Append("':\n");
            sb.Append("Fields:\n");
            AppendFields(sb, variant.Fields, indent: 0);
            sb.Append("Example:\n").Append(variant.Example).Append('\n');
        }
        if (Rules.Count > 0)
        {
            sb.Append("\nRules:\n");
            foreach (string rule in Rules)
                sb.Append("- ").Append(rule).Append('\n');
        }
        if (!string.IsNullOrEmpty(Appendix))
            sb.Append('\n').Append(Appendix).Append('\n');
        return sb.ToString();
    }

    /// <summary>
    /// The provider-native JSON schema (Anthropic <c>output_config.format</c>) for a single-shape kind, else null.
    /// Bounds stay out of the schema (the API refuses numeric and length constraints); the validator enforces them.
    /// </summary>
    // simplify: multi-shape kinds (experiment-config sweep|optimize, environment-step step|explanation) send no schema and rely on the prompt contract; ceiling: those two kinds; upgrade trigger: a live eval failure on either kind's shape.
    public string? RenderJsonSchema()
    {
        if (Variants.Count != 1)
            return null;
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
            WriteObjectSchema(writer, Variants[0].Fields);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void AppendFields(StringBuilder sb, IReadOnlyList<ContractField> fields, int indent)
    {
        foreach (var field in fields)
        {
            sb.Append(' ', indent * 2).Append("- ").Append(field.Name).Append(" (")
              .Append(Describe(field.Type)).Append(field.Required ? ", required" : ", optional").Append("): ")
              .Append(field.Description).Append('\n');
            AppendChildren(sb, field.Type, indent + 1);
        }
    }

    private static void AppendChildren(StringBuilder sb, ContractType type, int indent)
    {
        switch (type.Kind)
        {
            case ContractValueType.Object when type.Properties is not null:
                AppendFields(sb, type.Properties, indent);
                break;
            case ContractValueType.Array when type.Items is not null:
                AppendChildren(sb, type.Items, indent);
                break;
            case ContractValueType.AnyOfObjects when type.Variants is not null:
                foreach (var variant in type.Variants)
                {
                    string label = variant.Properties?.FirstOrDefault(p => p.Type.AllowedValues is { Count: 1 })?.Type.AllowedValues![0] ?? "object";
                    sb.Append(' ', indent * 2).Append("- variant ").Append(label).Append(":\n");
                    AppendFields(sb, variant.Properties ?? [], indent + 1);
                }
                break;
        }
    }

    private static string Describe(ContractType type) => type.Kind switch
    {
        ContractValueType.String when type.AllowedValues is { Count: 1 } one => $"string, exactly \"{one[0]}\"",
        ContractValueType.String when type.AllowedValues is { Count: > 1 } many => "string, one of " + string.Join(" | ", many.Select(v => $"\"{v}\"")),
        ContractValueType.String => "string",
        ContractValueType.Number => "number",
        ContractValueType.Integer => "integer",
        ContractValueType.Boolean => "boolean",
        ContractValueType.Object => "object",
        ContractValueType.StringOrNumber => "string or number",
        ContractValueType.AnyOfObjects => "object, one of the variants below",
        ContractValueType.Array => "array of " + Describe(type.Items ?? new ContractType(ContractValueType.String)),
        _ => type.Kind.ToString()
    };

    private static void WriteObjectSchema(Utf8JsonWriter w, IReadOnlyList<ContractField> fields)
    {
        w.WriteStartObject();
        w.WriteString("type", "object");
        w.WriteStartObject("properties");
        foreach (var field in fields)
        {
            w.WritePropertyName(field.Name);
            WriteTypeSchema(w, field.Type);
        }
        w.WriteEndObject();
        w.WriteStartArray("required");
        foreach (var field in fields.Where(f => f.Required))
            w.WriteStringValue(field.Name);
        w.WriteEndArray();
        w.WriteBoolean("additionalProperties", false);
        w.WriteEndObject();
    }

    private static void WriteTypeSchema(Utf8JsonWriter w, ContractType type)
    {
        switch (type.Kind)
        {
            case ContractValueType.Object:
                WriteObjectSchema(w, type.Properties ?? []);
                return;
            case ContractValueType.Array:
                w.WriteStartObject();
                w.WriteString("type", "array");
                w.WritePropertyName("items");
                WriteTypeSchema(w, type.Items ?? new ContractType(ContractValueType.String));
                w.WriteEndObject();
                return;
            case ContractValueType.AnyOfObjects:
                w.WriteStartObject();
                w.WriteStartArray("anyOf");
                foreach (var variant in type.Variants ?? [])
                    WriteObjectSchema(w, variant.Properties ?? []);
                w.WriteEndArray();
                w.WriteEndObject();
                return;
            case ContractValueType.StringOrNumber:
                w.WriteStartObject();
                w.WriteStartArray("anyOf");
                w.WriteStartObject(); w.WriteString("type", "string"); w.WriteEndObject();
                w.WriteStartObject(); w.WriteString("type", "number"); w.WriteEndObject();
                w.WriteEndArray();
                w.WriteEndObject();
                return;
            default:
                w.WriteStartObject();
                w.WriteString("type", type.Kind switch
                {
                    ContractValueType.Number => "number",
                    ContractValueType.Integer => "integer",
                    ContractValueType.Boolean => "boolean",
                    _ => "string"
                });
                if (type.AllowedValues is { Count: > 0 } values)
                {
                    w.WriteStartArray("enum");
                    foreach (string v in values) w.WriteStringValue(v);
                    w.WriteEndArray();
                }
                w.WriteEndObject();
                return;
        }
    }
}

/// <summary>
/// The response contracts for every proposal kind, plus the validation context renderer: what the validator will check a
/// reply against (allowed citation ids, excerpt line numbers, shared numerals, the current revision) is sent to the model
/// as quoted data so a correct reply is possible at all (investigation notebook-schema-refusal, P2).
/// </summary>
public static class AssistantResponseContracts
{
    /// <summary>The closed FoilReq 1.0 grammar, byte-equal to the <c>ebnf</c> block in docs/specs/ai-guided-design-notebook.md (spec-sync test).</summary>
    public const string FoilReqEbnf = """
        FoilReqDoc       ::= 'foilreq' '"1.0"' '{' Block+ '}'
        Block            ::= BriefBlock | RiderBlock | WaterBlock | EnvelopeBlock
                           | ReferenceBlock | ObjectivesBlock | ManeuversBlock | OpenQuestionsBlock

        BriefBlock       ::= 'brief' '{' 'discipline' ':' Discipline ';' 'skill' ':' Skill ';' '}'
        Discipline       ::= 'wingfoil-freeride' | 'wingfoil-race' | 'wingfoil-surf'
                           | 'windfoil-race' | 'windfoil-freeride' | 'wakefoil'
                           | 'surffoil' | 'downwind' | 'pump' | 'parawing' | 'kitefoil' | 'e-foil'
        Skill            ::= 'beginner' | 'intermediate' | 'advanced' | 'pro'

        RiderBlock       ::= 'rider' '{' RiderField+ '}'
        RiderField       ::= ('mass' | 'board_mass' | 'foil_mass' | 'wing_kit_mass') ':' Qty Tag ';'

        WaterBlock       ::= 'water' '{' WaterField+ '}'
        WaterField       ::= 'kind' ':' ('salt' | 'fresh') Tag ';'
                           | 'temp' ':' Qty Tag ';'
                           | 'depth_ref' ':' (Qty | '?') Tag ';'         (* optional; omitted or '?' => depth-unset per ANA-19 *)
                           | 'p_atm' ':' Qty Tag ';'                     (* optional; defaults to 101.325 kPa *)

        EnvelopeBlock    ::= 'envelope' '{' ConstraintLine+ '}'
        ConstraintLine   ::= ConstraintKey ':' Comparator (Qty | '?') Priority? Tag ';'
        ConstraintKey    ::= 'max_span' | 'min_span' | 'target_area' | 'target_ar'
                           | 'max_chord' | 'min_tip_chord' | 'root_tc'
        Comparator       ::= '<=' | '>=' | '~' | '='

        ReferenceBlock   ::= 'reference' String '{'
                             'traits' ':' '[' Trait (',' Trait)* ']' ';'
                             'policy' ':' '"conceptual-only-no-proprietary-geometry"' ';'
                             'confidence' ':' ('Inferred' | 'Flagged') ';' '}'

        ObjectivesBlock  ::= 'objectives' '{' ObjectiveLine+ '}'
        ObjectiveLine    ::= Ident ':' (Comparator Qty | Priority | '?') Priority? Tag ';'

        ManeuversBlock   ::= 'maneuvers' '{' ManeuverLine+ '}'
        ManeuverLine     ::= Ident ':' String Priority Tag ';'

        OpenQuestionsBlock ::= 'open_questions' '{' QuestionRef* '}'
        QuestionRef      ::= Ident ':' String ('@open' | '@resolved' | '@skipped') ';'

        Priority         ::= 'hard' | 'soft(' Weight ')' | 'high' | 'medium' | 'low'
        Tag              ::= ('@stated' | '@inferred' | '@defaulted' | '@flagged' | '@unknown') ('(' String ')')?
        Qty              ::= Number Unit?
        Unit             ::= 'mm' | 'cm' | 'm' | 'in' | 'cm2' | 'm2' | 'kg' | 'N' | 'C' | 'kPa' | 'kn' | 'm/s' | 'deg' | '%'
        Weight           ::= Number                                       (* finite in [0.0, 1.0] *)
        Trait            ::= /[a-z][a-z0-9-]*/
        Ident            ::= /[a-z][a-z0-9_]*/
        Number           ::= /-?[0-9]+(\.[0-9]+)?/
        String           ::= '"' /([^"\\]|\\.)*/ '"'
        """;

    public static IReadOnlyCollection<AssistantResponseContract> All => (IReadOnlyCollection<AssistantResponseContract>)ByKind.Values;

    public static AssistantResponseContract For(AssistantProposalKind kind) =>
        ByKind.TryGetValue(kind, out var contract)
            ? contract
            : throw new ArgumentOutOfRangeException(nameof(kind), kind, "No response contract for this proposal kind.");

    public static bool TryGet(AssistantProposalKind kind, out AssistantResponseContract? contract)
    {
        bool found = ByKind.TryGetValue(kind, out var c);
        contract = c;
        return found;
    }

    /// <summary>The named shape of a kind, e.g. (ExperimentConfig, "optimize").</summary>
    public static ContractVariant Variant(AssistantProposalKind kind, string label) =>
        For(kind).Variants.Single(v => string.Equals(v.Label, label, StringComparison.Ordinal));

    /// <summary>
    /// Renders the facts the validator will check a reply against, or null when there are none. The result is untrusted
    /// app state quoted as data, never instructions.
    /// </summary>
    public static string? RenderValidationContext(AssistantValidationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var sb = new StringBuilder(512);

        void List(string label, IEnumerable<string>? values)
        {
            var sorted = values?.Where(v => !string.IsNullOrWhiteSpace(v)).OrderBy(v => v, StringComparer.Ordinal).ToArray();
            if (sorted is { Length: > 0 })
                sb.Append(label).Append(": ").Append(string.Join(", ", sorted)).Append('\n');
        }

        void Line(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                sb.Append(label).Append(": ").Append(value.Trim()).Append('\n');
        }

        Line("Current accepted design revision (use as baseAcceptedId)", input.CurrentAcceptedId);
        Line("Selected sample run id (sampleRunId)", input.SampleRunId);
        List("Run ids you may cite", input.AllowedRunIds);
        List("Quantity ids you may cite", input.AllowedQuantityIds);
        List("Knowledge ids you may cite", input.KnownKnowledgeIds);
        List("Field layers available", input.AvailableLayerIds);
        if (input.ProposalKind == AssistantProposalKind.ResultsExplanation)
            sb.Append("Separation layer (wall shear stress) available: ").Append(input.SeparationLayerAvailable ? "yes" : "no").Append('\n');
        if (input.ProposalKind == AssistantProposalKind.CaseDiff)
            sb.Append("Target experiment is queued (then createNewDraftVersion must be true): ").Append(input.TargetExperimentIsQueued ? "yes" : "no").Append('\n');
        if (input.HardMaxSpanMeters is { } hardSpan)
            sb.Append("Hard maximum span (m): ").Append(hardSpan.ToString("0.###", CultureInfo.InvariantCulture)).Append('\n');
        if (input.ExistingStationEtas is { Count: > 0 } etas)
            List("Existing station etas", etas.Select(e => e.ToString("0.####", CultureInfo.InvariantCulture)));
        if (input.ProposalKind is AssistantProposalKind.SetupSeed or AssistantProposalKind.GeometryEdit or AssistantProposalKind.CandidateIntentDelta)
            List("Admitted profile ids", AdmittedProfileIds(input.AdmittedMySectionIds));
        Line("Shared context (the only numerals you may quote, besides cited lines)", input.SharedContextText);
        AppendLines(sb, input.ExcerptLines);

        if (input.SetupContext is { } setup)
        {
            List("Allowed next step ids (stepId)", setup.AllowedNextStepIds);
            List("Knowledge ids you may cite", setup.KnownKnowledgeIds);
            Line("Shared context (the only numerals you may quote, besides cited lines)", setup.SharedContextText);
            AppendLines(sb, setup.ExcerptLines);
        }

        return sb.Length == 0 ? null : sb.ToString().TrimEnd('\n');
    }

    private static void AppendLines(StringBuilder sb, IReadOnlyDictionary<int, string>? lines)
    {
        if (lines is not { Count: > 0 })
            return;
        sb.Append("Numbered excerpt lines (cite as line:N or lines:A-B):\n");
        foreach (var kv in lines.OrderBy(kv => kv.Key))
            sb.Append(kv.Key.ToString(CultureInfo.InvariantCulture)).Append(": ").Append(kv.Value).Append('\n');
    }

    private static IEnumerable<string> AdmittedProfileIds(IReadOnlySet<string>? mySections)
    {
        foreach (var entry in Catalog.Load())
        {
            if (entry.DisabledReason is null && entry.Coordinates is not null)
                yield return entry.Id;
        }
        if (mySections is not null)
        {
            foreach (string id in mySections)
                yield return id;
        }
    }

    // ---- shape builders -------------------------------------------------------------------------------------------

    private static ContractType Str() => new(ContractValueType.String);
    private static ContractType Const(string value) => new(ContractValueType.String, AllowedValues: [value]);
    private static ContractType Enum(params string[] values) => new(ContractValueType.String, AllowedValues: values);
    private static ContractType Num() => new(ContractValueType.Number);
    private static ContractType Int() => new(ContractValueType.Integer);
    private static ContractType Bool() => new(ContractValueType.Boolean);
    private static ContractType Obj(params ContractField[] fields) => new(ContractValueType.Object, Properties: fields);
    private static ContractType Arr(ContractType items) => new(ContractValueType.Array, Items: items);
    private static ContractType AnyOf(params ContractType[] variants) => new(ContractValueType.AnyOfObjects, Variants: variants);

    private static ContractField Req(string name, ContractType type, string description) => new(name, type, true, description);
    private static ContractField Opt(string name, ContractType type, string description) => new(name, type, false, description);

    private static readonly ContractField Provenance = Req("provenance", Arr(Obj(
            Req("fieldName", Str(), "the field this row explains, e.g. \"riderMassKg\" or \"softTargets.targetAreaCm2\""),
            Req("tag", Enum(nameof(ProvenanceTag.Stated), nameof(ProvenanceTag.Inferred), nameof(ProvenanceTag.Defaulted)),
                "Stated = the user said it; Inferred = you derived it; Defaulted = a preset default"),
            Req("valueDisplay", Str(), "the value as a short display string"),
            Req("reason", Str(), "one short sentence"))),
        "non-empty; one row per field you set");

    private static readonly ContractField Citations = Req("citations", Arr(Str()),
        "non-empty; each entry is a run id, knowledge id, quantity id or layer id listed in the validation context, or line:N / lines:A-B for a numbered excerpt line");

    private static readonly string[] ExplanationRules =
    [
        "Quote numbers only verbatim as they appear in the shared context or in a line you cite — do not compute differences, ratios, percentages, thresholds (such as 1.0), or sign-flipped values, and do not copy numbers from knowledge snippets; any other numeral is withheld.",
        "Never claim cavitation-free, ventilation-safe, optimized, best, recommended, certified, validated or converged.",
        "Never include shell commands."
    ];

    private static readonly string[] CaseDiffFields =
    [
        "turbulenceModel", "maxIterations", "averagingWindowIterations", "upstreamChords", "downstreamChords",
        "lateralHalfSpans", "verticalChords", "layerExpansionRatio", "clHalfBandCap", "cdHalfBandCap"
    ];

    // Declared after the shared fields above: static initializers run in textual order.
    private static readonly IReadOnlyDictionary<AssistantProposalKind, AssistantResponseContract> ByKind = Build();

    private static Dictionary<AssistantProposalKind, AssistantResponseContract> Build()
    {
        var contracts = new[]
        {
            new AssistantResponseContract(AssistantProposalKind.SetupSeed,
            [
                new ContractVariant("setup-seed",
                [
                    Req("kind", Const("setup-seed"), "the proposal kind"),
                    Req("purpose", Enum("wingfoil-race", "wingfoil-freeride", "surf", "wakefoil", "pump", "downwind", "parawing",
                        "windfoil", "windfoil-race", "windfoil-freeride", "kitefoil", "efoil"), "the discipline the wing is for"),
                    Opt("softTargets", Obj(
                        Opt("maxSpanMeters", Num(), "0.40 to 2.50 m"),
                        Opt("maxSpanWeight", Num(), "0 to 100"),
                        Opt("maxChordMm", Num(), "40 to 400 mm"),
                        Opt("maxChordWeight", Num(), "0 to 100"),
                        Opt("targetAreaCm2", Num(), "300 to 3500 cm2"),
                        Opt("targetAreaWeight", Num(), "0 to 100"),
                        Opt("targetAspectRatio", Num(), "4 to 20"),
                        Opt("targetAspectRatioWeight", Num(), "0 to 100")), "soft design targets"),
                    Opt("taper", Num(), "tip chord / root chord, 0.10 to 1.00"),
                    Opt("rootThicknessPercent", Num(), "5 to 20 %"),
                    Opt("anhedralDeg", Num(), "-20 to 20 deg"),
                    Opt("washoutDeg", Num(), "-10 to 10 deg"),
                    Opt("riderMassKg", Num(), "30 to 160 kg"),
                    Opt("isSaltWater", Bool(), "true for sea water"),
                    Opt("waterTemperatureC", Num(), "0 to 50 C"),
                    Opt("hRefMeters", Num(), "reference depth, 0.05 to 5 m"),
                    Opt("mastLengthCm", Num(), "40 to 150 cm"),
                    Opt("profileId", Str(), "an admitted profile id from the validation context"),
                    Provenance
                ],
                """{"kind":"setup-seed","purpose":"wingfoil-race","softTargets":{"targetAreaCm2":1000,"targetAspectRatio":12},"riderMassKg":90,"provenance":[{"fieldName":"purpose","tag":"Stated","valueDisplay":"wingfoil-race","reason":"User prompt"},{"fieldName":"taper","tag":"Defaulted","valueDisplay":"0.24","reason":"Preset default"}]}""")
            ],
            ["Never send coordinates, points, control vertices, meshes, forces or lift/drag values."]),

            new AssistantResponseContract(AssistantProposalKind.GeometryEdit,
            [
                new ContractVariant("geometry-edit",
                [
                    Req("kind", Const("geometry-edit"), "the proposal kind"),
                    Req("baseAcceptedId", Str(), "the current accepted design revision from the validation context"),
                    Req("edits", Arr(AnyOf(
                        Obj(Req("op", Const("ChannelDelta"), "move a channel value"),
                            Req("channel", Enum("leading", "trailing", "elevation", "twist", "thickness"), "the channel"),
                            Req("eta", Num(), "span station 0 to 1"),
                            Req("deltaValue", Num(), "leading/trailing/elevation: within 0.5 m or 500 mm; twist: within 15 deg; thickness: within 10 % or 0.1 ratio"),
                            Req("unit", Enum("m", "mm", "deg", "%", "ratio"), "m or mm for leading/trailing/elevation; deg for twist; % or ratio for thickness")),
                        Obj(Req("op", Const("AddStation"), "add a station"),
                            Req("eta", Num(), "strictly inside 0 to 1")),
                        Obj(Req("op", Const("RemoveStation"), "remove a station"),
                            Req("eta", Num(), "strictly inside 0 to 1; root and tip cannot be removed")),
                        Obj(Req("op", Const("AssignProfile"), "assign a section"),
                            Req("eta", Num(), "span station 0 to 1"),
                            Req("profileId", Str(), "an admitted profile id from the validation context")),
                        Obj(Req("op", Const("LockChange"), "lock or unlock a vertex"),
                            Req("channel", Enum("leading", "trailing", "elevation", "twist", "thickness"), "the channel"),
                            Req("vertexIndex", Int(), "0 to 32"),
                            Req("locked", Bool(), "true to lock")),
                        Obj(Req("op", Const("SetTipTangent"), "set leading or trailing tip tangent kind (FoilDSL 4.2)"),
                            Req("rail", Enum("leading", "trailing"), "the planform rail"),
                            Req("tangentKind", Enum("Free", "Vertical"), "Free or Vertical G1 tip tangent")),
                        Obj(Req("op", Const("SetTipRadius"), "set leading or trailing tip radius in mm (FoilDSL 4.2)"),
                            Req("rail", Enum("leading", "trailing"), "the planform rail"),
                            Req("radiusMm", Num(), "positive tip radius in mm, 0.5 to 500")),
                        Obj(Req("op", Const("SetTipCap"), "set 3D tip cap mode (FoilDSL 4.2)"),
                            Req("tipMode", Enum("Flat", "Rounded"), "Flat (open) or Rounded"),
                            Opt("capRatio", Num(), "0.25 to 2.00; 1.00 is semicircular")),
                        Obj(Req("op", Const("SetDrivingDimension"), "set AspectRatio, Span, or Area with explicit hold policy"),
                            Req("dimension", Enum("AspectRatio", "Span", "Area"), "the driving dimension"),
                            Req("targetValue", Num(), "target value in stated unit (dimensionless AR, m or mm span, m2 or cm2 area)"),
                            Opt("unit", Str(), "optional unit: mm, m, cm2, m2, or dimensionless"),
                            Opt("holdPolicy", Enum("HoldSpan", "HoldArea", "HoldRootChord"), "dimension held constant")),
                        Obj(Req("op", Const("TuneSectionProfile"), "replace or tune section profile over span stations"),
                            Req("stationScope", Enum("root", "root-mid", "mid", "tip", "all"), "span station scope"),
                            Req("etaStart", Num(), "start eta 0 to 1"),
                            Req("etaEnd", Num(), "end eta 0 to 1, >= etaStart"),
                            Req("profileMode", Enum("CatalogReplace", "ConstrainedCamberFit"), "catalog replace or constrained camber fit"),
                            Req("profileId", Str(), "an admitted profile id from the validation context"),
                            Opt("holdSpanAndAr", Bool(), "true to hold span, area, and AR invariant"),
                            Opt("targetSpeedKn", Num(), "optional target takeoff speed in kn, 3 to 50")),
                        Obj(Req("op", Const("AdjustRailSweep"), "adjust leading or trailing rail sweep and linearity"),
                            Req("rail", Enum("leading", "trailing"), "the planform rail"),
                            Req("sweepDeltaDeg", Num(), "sweep delta in degrees, -25 to 25"),
                            Opt("outerCurvatureBias", Num(), "optional outer curvature bias, -0.5 to 0.5"),
                            Opt("straightenFactor", Num(), "optional straightening factor toward straight chord, 0 to 1"),
                            Opt("preserveRootTangent", Bool(), "true to keep root G1 mirror lock"),
                            Opt("preserveMinTipChord", Bool(), "true to enforce minimum tip chord floor")))),
                        "non-empty list of typed edits"),
                    Provenance
                ],
                """{"kind":"geometry-edit","baseAcceptedId":"rev-current-002","edits":[{"op":"SetTipTangent","rail":"leading","tangentKind":"Vertical"},{"op":"SetTipRadius","rail":"leading","radiusMm":24.0},{"op":"SetTipCap","tipMode":"Rounded","capRatio":1.0}],"provenance":[{"fieldName":"edits[0]","tag":"Stated","valueDisplay":"Vertical LE tip 24 mm + Rounded cap","reason":"User asked for rounder tip"}]}""")
            ],
            ["Never send coordinates, points, control vertices, meshes, forces or lift/drag values."]),

            new AssistantResponseContract(AssistantProposalKind.ContextualQa,
            [
                new ContractVariant("contextual-qa",
                [
                    Req("kind", Const("contextual-qa"), "the response kind"),
                    Req("text", Str(), "grounded engineering answer in plain sentences citing only numerals from shared context"),
                    Citations,
                    Opt("disclosures", Arr(Str()), "optional method or free-surface honesty disclosures (LAB-01 clean)")
                ],
                """{"kind":"contextual-qa","text":"At 22.0 kn, sigma 1.585 exceeds -Cp_min 0.94 with V_crit 28.6 kn.","citations":["kb:analysis-cavitation-screen"]}""")
            ],
            ExplanationRules),

            new AssistantResponseContract(AssistantProposalKind.AnalysisExplanation,
            [
                new ContractVariant("explanation",
                [
                    Req("kind", Const("explanation"), "the response kind"),
                    Req("text", Str(), "the explanation, plain sentences"),
                    Citations,
                    Opt("whatIfOffer", Obj(
                        Opt("speedMps", Num(), "0.5 to 40 m/s"),
                        Opt("alphaDeg", Num(), "-15 to 25 deg"),
                        Opt("hRefMeters", Num(), "0.05 to 5 m"),
                        Opt("waterTemperatureC", Num(), "0 to 50 C"),
                        Opt("isSaltWater", Bool(), "true for sea water")), "an operating point the user could re-run; never computed results")
                ],
                """{"kind":"explanation","text":"In run-eval-1 at 9.5 m/s, sigma 1.24 exceeds -Cp_min 0.91.","citations":["run-eval-1","kb:analysis-cavitation-screen"]}""")
            ],
            ExplanationRules),

            new AssistantResponseContract(AssistantProposalKind.ExperimentConfig,
            [
                new ContractVariant("sweep",
                [
                    Req("kind", Const("experiment-config"), "the proposal kind"),
                    Req("mode", Const("sweep"), "a speed by angle sweep"),
                    Req("speeds", Arr(Num()), "positive speeds; at most 100 kn or 50 m/s"),
                    Req("speedUnit", Enum("kn", "m/s"), "unit of speeds"),
                    Req("anglesDeg", Arr(Num()), "angles of attack, -15 to 25 deg"),
                    Req("waterTemperatureC", Num(), "0 to 50 C"),
                    Req("isSaltWater", Bool(), "true for sea water"),
                    Opt("hRefMeters", Num(), "0.05 to 5 m"),
                    Req("tier", Enum("vlm-strip", "estimator", "cfd"), "analysis tier"),
                    Provenance
                ],
                """{"kind":"experiment-config","mode":"sweep","speeds":[10,14],"speedUnit":"kn","anglesDeg":[2,4],"waterTemperatureC":15,"isSaltWater":true,"tier":"vlm-strip","provenance":[{"fieldName":"speeds","tag":"Stated","valueDisplay":"10, 14 kn","reason":"User prompt"}]}"""),
                new ContractVariant("optimize",
                [
                    Req("kind", Const("experiment-config"), "the proposal kind"),
                    Req("mode", Const("optimize"), "a multipoint optimization"),
                    Req("operatingPointIds", Arr(Str()), "at least 2 distinct operating point ids"),
                    Req("objectives", Arr(Obj(
                        Req("kind", Enum("D_k/D_k(x0)", "L/D"), "dimensionless objective"),
                        Req("operatingPointId", Str(), "one of operatingPointIds"),
                        Req("weight", Num(), "positive weight"))), "non-empty"),
                    Req("includeAcavConstraint", Bool(), "must be true"),
                    Req("unfreezeThickness", Bool(), "true only with a structural proxy row"),
                    Req("hasStructuralProxyRow", Bool(), "whether a structural proxy row exists"),
                    Req("maxEvaluations", Int(), "10 to 500"),
                    Req("maxWallMinutes", Int(), "1 to 240"),
                    Req("seed", Int(), "32-bit integer"),
                    Provenance
                ],
                """{"kind":"experiment-config","mode":"optimize","operatingPointIds":["op-takeoff","op-cruise"],"objectives":[{"kind":"D_k/D_k(x0)","operatingPointId":"op-takeoff","weight":1},{"kind":"D_k/D_k(x0)","operatingPointId":"op-cruise","weight":1}],"includeAcavConstraint":true,"unfreezeThickness":false,"hasStructuralProxyRow":false,"maxEvaluations":60,"maxWallMinutes":30,"seed":7,"provenance":[{"fieldName":"operatingPointIds","tag":"Stated","valueDisplay":"takeoff, cruise","reason":"User prompt"}]}""")
            ],
            ["A sweep has at most 200 cases (speeds x angles).", "Never send forces, lift/drag values or scores."]),

            new AssistantResponseContract(AssistantProposalKind.EnvironmentStep,
            [
                new ContractVariant("environment-step",
                [
                    Req("kind", Const("environment-step"), "propose the next setup step"),
                    Req("stepId", Str(), "one of the allowed next step ids in the validation context")
                ],
                """{"kind":"environment-step","stepId":"install-openfoam"}"""),
                new ContractVariant("explanation",
                [
                    Req("kind", Const("explanation"), "explain a setup failure"),
                    Req("text", Str(), "the explanation"),
                    Citations
                ],
                """{"kind":"explanation","text":"The installer stopped at line 1.","citations":["line:1"]}""")
            ],
            ExplanationRules),

            new AssistantResponseContract(AssistantProposalKind.RunFailureExplanation,
            [
                new ContractVariant("explanation",
                [
                    Req("kind", Const("explanation"), "the response kind"),
                    Req("text", Str(), "the explanation"),
                    Req("observations", Arr(Str()), "non-empty; what the log shows"),
                    Req("hypotheses", Arr(Str()), "non-empty; possible causes"),
                    Citations
                ],
                """{"kind":"explanation","text":"The solver stopped with a floating point exception.","observations":["Floating point exception at iteration 140."],"hypotheses":["The time step is too large for the mesh."],"citations":["line:1"]}""")
            ],
            ExplanationRules),

            new AssistantResponseContract(AssistantProposalKind.CaseDiff,
            [
                new ContractVariant("case-diff",
                [
                    Req("kind", Const("case-diff"), "the proposal kind"),
                    Req("failedRunId", Str(), "the failed run id"),
                    Req("targetExperimentId", Str(), "the experiment the draft applies to"),
                    Opt("experimentIsQueued", Bool(), "whether the target experiment is queued"),
                    Opt("createNewDraftVersion", Bool(), "must be true when the target experiment is queued"),
                    Req("changes", Arr(Obj(
                        Req("field", Enum(CaseDiffFields), "the case setting to change"),
                        Req("value", new ContractType(ContractValueType.StringOrNumber),
                            "turbulenceModel: SpalartAllmaras or KOmegaSst; maxIterations: integer 100 to 20000; averagingWindowIterations: integer 20 to 2000; upstreamChords 10 to 50; downstreamChords 20 to 80; lateralHalfSpans 5 to 30; verticalChords 10 to 50; layerExpansionRatio 1.05 to 1.20; clHalfBandCap 0.00001 to 0.01; cdHalfBandCap 0.00001 to 0.005"))),
                        "non-empty; each field at most once"),
                    Provenance
                ],
                """{"kind":"case-diff","failedRunId":"cfd-1","targetExperimentId":"exp-1","experimentIsQueued":true,"createNewDraftVersion":true,"changes":[{"field":"maxIterations","value":3000}],"provenance":[{"fieldName":"maxIterations","tag":"Inferred","valueDisplay":"3000","reason":"More iterations"}]}""")
            ],
            ["Never use dictionary macros (#codeStream, #calc, systemCall).", "The draft never runs; the user reviews it."]),

            new AssistantResponseContract(AssistantProposalKind.ResultsExplanation,
            [
                new ContractVariant("explanation",
                [
                    Req("kind", Const("explanation"), "the response kind"),
                    Req("text", Str(), "the explanation"),
                    Citations,
                    Opt("sampleRunId", Str(), "the selected sample run id from the validation context"),
                    Opt("separationCriterion", Str(), "only when a separation layer is available")
                ],
                """{"kind":"explanation","text":"The surface pressure layer shows the suction peak near the leading edge.","citations":["SurfaceCp"],"sampleRunId":"sample-eval-1"}""")
            ],
            [.. ExplanationRules, "Separation needs the wall shear stress layer; without it, say so and do not diagnose separation. Q and lambda2 isosurfaces are vortex-core candidates only."]),

            new AssistantResponseContract(AssistantProposalKind.RequirementDecomp,
            [
                new ContractVariant("requirement-decomp",
                [
                    Req("kind", Const("requirement-decomp"), "the proposal kind"),
                    Req("foilReq", Str(), "a FoilReq 1.0 document that parses under the grammar below"),
                    Req("summary", Str(), "one or two plain sentences"),
                    Provenance
                ],
                """{"kind":"requirement-decomp","foilReq":"foilreq \"1.0\" {\n  brief { discipline: wingfoil-surf; skill: advanced; }\n  rider { mass: 90 kg @stated; }\n  water { kind: salt @defaulted; temp: 15 C @defaulted; }\n  envelope { max_span: <= 950 mm hard @stated; }\n  objectives { glide: high @stated; }\n}\n","summary":"90 kg advanced wingfoil-surf brief with a 950 mm span cap.","provenance":[{"fieldName":"rider.mass","tag":"Stated","valueDisplay":"90 kg","reason":"User prompt"},{"fieldName":"water.temp","tag":"Defaulted","valueDisplay":"15 C","reason":"Default water"}]}""")
            ],
            [
                "foilReq must start with foilreq \"1.0\" and contain a brief block, a rider block with mass, and a water block with kind and temp.",
                "Rider mass is in (0, 200] kg; board, foil and kit masses in [0, 100] kg; water temp in [0, 50] C; depth_ref in (0, 10] m; spans need a length unit.",
                "Name a reference product only by traits, with the policy \"conceptual-only-no-proprietary-geometry\"; never send coordinate tables, section points or control vertices.",
                "Never claim cavitation-free, ventilation-safe, optimized, best, recommended, certified, validated or converged, in summary or foilReq.",
                "Record each unclear or contradictory requirement as an open_questions entry rather than guessing."
            ],
            "FoilReq 1.0 grammar (EBNF):\n" + FoilReqEbnf),

            new AssistantResponseContract(AssistantProposalKind.CandidateIntentDelta,
            [
                new ContractVariant("candidate-intent-delta",
                [
                    Req("kind", Const("candidate-intent-delta"), "the proposal kind"),
                    Req("spanMeters", Num(), Range(CandidateIntentValidator.MinSpanMeters, CandidateIntentValidator.MaxSpanMeters, "m") + ", and within any hard maximum span in the validation context"),
                    Req("areaSquareMeters", Num(), Range(CandidateIntentValidator.MinAreaSquareMeters, CandidateIntentValidator.MaxAreaSquareMeters, "m2")),
                    Req("taper", Num(), Range(CandidateIntentValidator.MinTaper, CandidateIntentValidator.MaxTaper, "") + "; the tip chord must stay above the tip-chord floor"),
                    Req("rootThicknessRatio", Num(), Range(CandidateIntentValidator.MinRootThicknessRatio, CandidateIntentValidator.MaxRootThicknessRatio, "")),
                    Req("anhedralDeg", Num(), Range(CandidateIntentValidator.MinAnhedralDeg, CandidateIntentValidator.MaxAnhedralDeg, "deg")),
                    Req("washoutDeg", Num(), Range(CandidateIntentValidator.MinWashoutDeg, CandidateIntentValidator.MaxWashoutDeg, "deg")),
                    Opt("sweepQuarterChordDeg", Num(), Range(CandidateIntentValidator.MinSweepDeg, CandidateIntentValidator.MaxSweepDeg, "deg")),
                    Req("rootProfileId", Str(), "an admitted profile id from the validation context"),
                    Req("tipProfileId", Str(), "an admitted profile id from the validation context"),
                    Opt("tipLeRadiusMm", Num(), "1 to 200 mm"),
                    Opt("tipTeRadiusMm", Num(), "1 to 200 mm"),
                    Opt("tipStyle", Enum("open", "rounded"), "tip treatment"),
                    Opt("tipCapRatio", Num(), Range(TipCapMath.MinCapRatio, TipCapMath.MaxCapRatio, "")),
                    Provenance
                ],
                """{"kind":"candidate-intent-delta","spanMeters":0.93,"areaSquareMeters":0.0845,"taper":0.34,"rootThicknessRatio":0.118,"anhedralDeg":-5,"washoutDeg":-1.2,"sweepQuarterChordDeg":2,"rootProfileId":"cfdw-surf-118","tipProfileId":"cfdw-surf-105","provenance":[{"fieldName":"spanMeters","tag":"Stated","valueDisplay":"930 mm","reason":"User prompt"},{"fieldName":"rootProfileId","tag":"Inferred","valueDisplay":"cfdw-surf-118","reason":"Admitted section"}]}""")
            ],
            ["Never send coordinates, points, control vertices, meshes, forces or lift/drag values."])
        };
        return contracts.ToDictionary(c => c.Kind);
    }

    private static string Range(double min, double max, string unit) =>
        string.Create(CultureInfo.InvariantCulture, $"{min} to {max}{(unit.Length > 0 ? " " + unit : "")}");
}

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
        Line("Council stage", input.CouncilStage);
        Line("Required packetBlake3", input.PacketBlake3);
        Line("Selected sample run id (sampleRunId)", input.SampleRunId);
        List("Run ids you may cite", input.AllowedRunIds);
        List("Quantity ids you may cite", input.AllowedQuantityIds);
        List("Knowledge ids you may cite", input.KnownKnowledgeIds);
        List("Field layers available", input.AvailableLayerIds);
        if (input.ProposalKind == AssistantProposalKind.ResultsExplanation)
        {
            sb.Append("Separation layer (wall shear stress) available: ").Append(input.SeparationLayerAvailable ? "yes" : "no").Append('\n');
            if (input.SeparationLayerAvailable)
                Line("Supported separation criterion (use as separationCriterion)", input.SeparationCriterion);
        }
        if (input.ProposalKind == AssistantProposalKind.CaseDiff)
        {
            Line("Failed run id (use as failedRunId)", input.FailedRunId);
            Line("Target experiment id (use as targetExperimentId)", input.TargetExperimentId);
            sb.Append("Target experiment is queued (then createNewDraftVersion must be true): ").Append(input.TargetExperimentIsQueued ? "yes" : "no").Append('\n');
        }
        if (input.HardMaxSpanMeters is { } hardSpan)
            sb.Append("Hard maximum span (m): ").Append(hardSpan.ToString("0.###", CultureInfo.InvariantCulture)).Append('\n');
        if (input.ExistingStationEtas is { Count: > 0 } etas)
            List("Existing station etas", etas.Select(e => e.ToString("0.####", CultureInfo.InvariantCulture)));
        if (input.MovableChannelEtas is { Count: > 0 } chEtas)
        {
            foreach (var kv in chEtas.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                if (kv.Value is { Count: > 0 } pts)
                {
                    sb.Append("Movable ").Append(kv.Key).Append(" point etas (ChannelDelta): ")
                      .Append(string.Join(", ", pts.Select(e => e.ToString("0.#######", CultureInfo.InvariantCulture))))
                      .Append('\n');
                }
            }
        }
        if (input.ProposalKind is AssistantProposalKind.SetupSeed or AssistantProposalKind.GeometryEdit or AssistantProposalKind.CandidateIntentDelta or AssistantProposalKind.WingStrategy)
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
                        Obj(Req("op", Const("SetTipCornerRadius"), "round one tip corner (FoilDSL 4.3)"),
                            Req("rail", Enum("leading", "trailing"), "the corner's edge"),
                            Req("radiusMm", Num(), "corner radius in mm, 0 (sharp) to 500")),
                        Obj(Req("op", Const("SetTipCornerShape"), "set the tip corner shape (FoilDSL 4.3)"),
                            Req("shape", Enum("sharp", "radius", "round"), "sharp corners, rounded corners, or a round tip")),
                        Obj(Req("op", Const("SetTipCap"), "set the 3D tip closure"),
                            Req("tipMode", Enum("open", "rounded"), "open or rounded"),
                            Opt("capRatio", Num(), "0.25 to 2.00; 1.00 is semicircular")),
                        Obj(Req("op", Const("SetDrivingDimension"), "set aspect ratio, span or area"),
                            Req("dimension", Enum("AspectRatio", "Span", "Area"), "the driving dimension"),
                            Req("targetValue", Num(), "the target in the unit given"),
                            Req("unit", Enum("ratio", "mm", "m", "cm2", "m2"), "ratio for AspectRatio; mm or m for Span; cm2 or m2 for Area"),
                            Opt("holdPolicy", Enum("HoldSpan", "HoldArea", "HoldRootChord"), "what stays constant; omit to let the user choose")),
                        Obj(Req("op", Const("TuneSectionProfile"), "put a catalog section over a span range"),
                            Req("profileId", Str(), "an admitted profile id from the validation context"),
                            Req("etaStart", Num(), "start of the range, 0 to 1"),
                            Req("etaEnd", Num(), "end of the range, etaStart to 1"),
                            Opt("holdSpanAndAr", Bool(), "true to keep span, area and aspect ratio")),
                        Obj(Req("op", Const("AdjustRailSweep"), "sweep or straighten one planform edge"),
                            Req("rail", Enum("leading", "trailing"), "the planform edge"),
                            Req("sweepDeltaDeg", Num(), "sweep change in degrees, -25 to 25; positive sweeps the tip aft"),
                            Opt("straightenFactor", Num(), "0 keeps the curve, 1 makes the edge straight")),
                        Obj(Req("op", Const("SetChordDimension"), "set root chord or flat tip chord"),
                            Req("chord", Enum("root-chord", "tip-chord"), "which chord to set"),
                            Req("targetMm", Num(), "target chord in mm, 5 to 2000")))),
                        "non-empty list of typed edits"),
                    Provenance
                ],
                """{"kind":"geometry-edit","baseAcceptedId":"rev-current-002","edits":[{"op":"SetTipCornerRadius","rail":"leading","radiusMm":24.0},{"op":"SetTipCornerRadius","rail":"trailing","radiusMm":10.0}],"provenance":[{"fieldName":"edits[0]","tag":"Stated","valueDisplay":"24 mm leading tip corner","reason":"User asked for a rounder tip"}]}""")
            ],
            ["Never send coordinates, points, control vertices, meshes, forces or lift/drag values.",
             "Round a tip only with SetTipCornerRadius or SetTipCornerShape; SetTipTangent and SetTipRadius are refused.",
             "Change a section profile only with TuneSectionProfile (etaStart 0 to etaEnd 1 for the whole wing, or a station span range); AssignProfile and LockChange are refused.",
             "When combining rail sweep, chord/dimension scaling, and tip corner rounding in one proposal, order edits: AdjustRailSweep first, SetChordDimension or SetDrivingDimension second, and SetTipCornerShape or SetTipCornerRadius last."]),

            new AssistantResponseContract(AssistantProposalKind.ContextualQa,
            [
                new ContractVariant("contextual-qa",
                [
                    Req("kind", Const("contextual-qa"), "the response kind"),
                    Req("text", Str(), "a grounded answer in plain sentences; numbers only from the shared context"),
                    Citations,
                    Opt("disclosures", Arr(Str()), "method or honesty disclosures")
                ],
                """{"kind":"contextual-qa","text":"At 9.5 m/s, sigma 1.24 is above -Cp_min 0.91.","citations":["kb:analysis-cavitation-screen"]}""")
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
                    Req("tier", Enum("vlm-strip", "estimator", "cfd"), "analysis tier; cfd only for the guided 2D-section check (one speed, one angle), otherwise refused AI-TIER-CFD-W6"),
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
                    Req("failedRunId", Str(), "the failed run id from the validation context"),
                    Req("targetExperimentId", Str(), "the target experiment id from the validation context"),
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
                "Encode explicit numeric bounds ('less than', 'at most', 'under', 'at least') as hard envelope constraints; when a stated unit looks implausible or contradictory (such as cm instead of mm on a foil span), keep the hard envelope constraint line (either the stated quantity or '?' tagged @flagged(\"...\")) and record an @open entry in open_questions rather than guessing."
            ],
            "FoilReq 1.0 grammar (EBNF):\n" + FoilReqEbnf),

            new AssistantResponseContract(AssistantProposalKind.CandidateIntentDelta,
            [
                new ContractVariant("candidate-intent-delta",
                [
                    Req("kind", Const("candidate-intent-delta"), "the proposal kind"),
                    Req("spanMeters", Num(), Range(CandidateIntentValidator.MinSpanMeters, CandidateIntentValidator.MaxSpanMeters, "m") + ", and within any hard maximum span in the validation context"),
                    Req("areaSquareMeters", Num(), Range(CandidateIntentValidator.MinAreaSquareMeters, CandidateIntentValidator.MaxAreaSquareMeters, "m2") + "; the area of the real planform outline, so with tipLeRadiusMm or tipTeRadiusMm above 0 it is the rounded outline's area"),
                    Req("taper", Num(), Range(CandidateIntentValidator.MinTaper, CandidateIntentValidator.MaxTaper, "") + "; the tip chord must stay above the tip-chord floor; with tipLeRadiusMm or tipTeRadiusMm above 0 the tip chord is the flat tip edge between the corner blends (the corners sit outside it)"),
                    Req("rootThicknessRatio", Num(), Range(CandidateIntentValidator.MinRootThicknessRatio, CandidateIntentValidator.MaxRootThicknessRatio, "")),
                    Req("anhedralDeg", Num(), Range(CandidateIntentValidator.MinAnhedralDeg, CandidateIntentValidator.MaxAnhedralDeg, "deg")),
                    Req("washoutDeg", Num(), Range(CandidateIntentValidator.MinWashoutDeg, CandidateIntentValidator.MaxWashoutDeg, "deg")),
                    Opt("sweepQuarterChordDeg", Num(), Range(CandidateIntentValidator.MinSweepDeg, CandidateIntentValidator.MaxSweepDeg, "deg")),
                    Req("rootProfileId", Str(), "an admitted profile id from the validation context"),
                    Req("tipProfileId", Str(), "an admitted profile id from the validation context"),
                    Opt("tipLeRadiusMm", Num(), "tightest radius of the leading-edge tip corner's smooth blend, mm; 0 = sharp; " + Range(0, CandidateIntentValidator.MaxTipCornerRadiusMm, "mm")),
                    Opt("tipTeRadiusMm", Num(), "tightest radius of the trailing-edge tip corner's smooth blend, mm; 0 = sharp; " + Range(0, CandidateIntentValidator.MaxTipCornerRadiusMm, "mm")),
                    Opt("tipStyle", Enum("open", "rounded"), "3D tip cap only: \"rounded\" fairs the tip section across its thickness; it does not round the planform corners (use tipLeRadiusMm / tipTeRadiusMm)"),
                    Opt("tipCapRatio", Num(), Range(TipCapMath.MinCapRatio, TipCapMath.MaxCapRatio, "")),
                    Provenance
                ],
                """{"kind":"candidate-intent-delta","spanMeters":0.93,"areaSquareMeters":0.0845,"taper":0.34,"rootThicknessRatio":0.118,"anhedralDeg":-5,"washoutDeg":-1.2,"sweepQuarterChordDeg":2,"rootProfileId":"cfdw-surf-118","tipProfileId":"cfdw-surf-105","provenance":[{"fieldName":"spanMeters","tag":"Stated","valueDisplay":"930 mm","reason":"User prompt"},{"fieldName":"rootProfileId","tag":"Inferred","valueDisplay":"cfdw-surf-118","reason":"Admitted section"}]}""")
            ],
            ["Never send coordinates, points, control vertices, meshes, forces or lift/drag values."]),

            new AssistantResponseContract(AssistantProposalKind.WingCouncilReview,
            [
                new ContractVariant("wing-council-review",
                [
                    Req("kind", Const("wing-council-review"), "the proposal kind"),
                    Req("stage", Enum("disconfirm", "converge"), "the requested stage"),
                    Req("packetBlake3", Str(), "echo the packet digest exactly"),
                    Opt("findings", Arr(Obj(
                        Req("findingId", Str(), "unique finding id"),
                        Req("candidateId", Enum("α", "β", "γ", "δ", "α-r1", "β-r1", "γ-r1", "δ-r1"), "blind target"),
                        Req("dimension", Enum("cavitation", "tip-lift", "exploitation", "tip-re-lsb", "root-bending", "manufacturing", "stall-margin", "roll-yaw"), "constraint"),
                        Req("severity", Enum("Advisory", "Major", "HardVeto"), "severity"),
                        Req("computeReceiptCitation", Str(), "receipt id"),
                        Req("rationale", Str(), "plain text grounded in evidence"),
                        Opt("repair", AnyOf(
                            Obj(Req("op", Const("ChannelDelta"), "relative edit"),
                                Req("channel", Enum("leading", "trailing", "elevation", "twist", "thickness"), "channel"),
                                Req("eta", Num(), "station 0 to 1"), Req("value", Num(), "delta in metres, degrees or ratio")),
                            Obj(Req("op", Const("AssignProfile"), "section"), Req("eta", Num(), "station 0 to 1"),
                                Req("profileId", Str(), "active Gen id")),
                            Obj(Req("op", Enum("SetArchAngle", "SetWashout"), "angle"), Req("value", Num(), "degrees"))),
                            "one bounded action"))), "required only for disconfirm"),
                    Opt("adjudications", Arr(Obj(Req("findingId", Str(), "finding id"),
                        Req("verdict", Enum("Upheld", "Dismissed", "UpheldRepaired"), "proposed ruling"),
                        Req("reason", Str(), "grounded reason"))), "required only for converge"),
                    Opt("proposedOrder", Arr(Enum("α", "β", "γ", "δ", "α-r1", "β-r1", "γ-r1", "δ-r1")), "required only for converge")
                ],
                """{"kind":"wing-council-review","stage":"disconfirm","packetBlake3":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","findings":[]}""")
            ],
            ["Return only blind ids. Never supply coordinates, scores or forces."]),
            new AssistantResponseContract(AssistantProposalKind.WingStrategy,
            [
                new ContractVariant("wing-strategy",
                [
                    Req("kind", Const("wing-strategy"), "the proposal kind"),
                    Opt("packetBlake3", Str(), "required for council stages only, echo the packet digest exactly"),
                    Opt("thesis", Str(), "OPEN only, state the design hypothesis"),
                    Opt("assumptions", Arr(Str()), "OPEN only, assumptions behind the hypothesis"),
                    Opt("failureEdge", Str(), "OPEN only, where the hypothesis may fail"),
                    Opt("inheritsFrom", Arr(Obj(
                        Req("candidateId", Enum("α", "β", "γ", "δ"), "blind first-round candidate"),
                        Req("trait", Str(), "inherited design trait"),
                        Req("ledgerMetricCited", Str(), "name the supporting ledger metric"))), "COLLABORATE only"),
                    Opt("goalSeekTargets", Arr(Str()), "COLLABORATE only, targets for local tuning"),
                    Req("archetypeTitle", Str(), "short plain-English title for this wing archetype"),
                    Req("summary", Str(), "one or two plain sentences; numerals only from shared context"),
                    Req("rootProfileId", Str(), "an admitted Gen catalog profile id"),
                    Req("midProfileId", Str(), "an admitted Gen catalog profile id"),
                    Req("tipProfileId", Str(), "an admitted Gen catalog profile id"),
                    Req("planformOutline", Enum("Tapered", "Elliptical", "Bell", "ReflexHighAspect", "LowSweepHighCamber", "SweptInflectedSurf", "StraightMedian", "MoustacheSurf"), "spanwise planform outline family"),
                    Req("archFamily", Enum("Flat", "Anhedral", "Dihedral", "Gull", "Moustache"), "spanwise arch curve family"),
                    Req("archAngleDeg", Num(), "-15 to 15 deg"),
                    Req("sweepQuarterChordDeg", Num(), "-10 to 20 deg"),
                    Req("washoutDeg", Num(), "-8 to 2 deg"),
                    Req("citedRuleIds", Arr(Str()), "non-empty list of K3D-* rule IDs"),
                    Provenance
                ],
                """{"kind":"wing-strategy","archetypeTitle":"Bell Gull Glide","summary":"Three-station downwind gull wing balancing root stiffness, cruise bucket, and tip bubble ramp.","rootProfileId":"cfdw-glide-root-115","midProfileId":"cfdw-dw-092","tipProfileId":"cfdw-tip-ramp-084","planformOutline":"Bell","archFamily":"Gull","archAngleDeg":-4.5,"sweepQuarterChordDeg":4.0,"washoutDeg":-1.8,"citedRuleIds":["K3D-SEC-01","K3D-ARCH-02","K3D-MFG-01"],"provenance":[{"fieldName":"rootProfileId","tag":"Inferred","valueDisplay":"cfdw-glide-root-115","reason":"Root spar zone section"}]}""")
            ],
            ["Never send coordinates, points, control vertices, meshes, forces or lift/drag values.",
             "Select only active Gen catalog profile IDs; never select LINK or Vend sections.",
             "Never claim cavitation-free, ventilation-safe, optimized, best, recommended, certified, validated or converged."])
        };
        return contracts.ToDictionary(c => c.Kind);
    }

    private static string Range(double min, double max, string unit) =>
        string.Create(CultureInfo.InvariantCulture, $"{min} to {max}{(unit.Length > 0 ? " " + unit : "")}");
}

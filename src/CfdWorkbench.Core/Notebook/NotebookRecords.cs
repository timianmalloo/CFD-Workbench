using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace CfdWorkbench.Core.Notebook;

/// <summary>Type-2 immutable <c>FoilReq 1.0</c> snapshot stored as <c>&lt;= 1,024 B</c> UTF-8 chunked lines.</summary>
public sealed record RequirementSpecVersion(
    string ReqVersionId,
    string OrdinalLabel,
    string? ParentReqVersionId,
    DateTimeOffset CreatedUtc,
    IReadOnlyList<string> DslLines,
    string ContentHash);

/// <summary>Append-only notebook turn fact stored as <c>&lt;= 1,024 B</c> UTF-8 chunked lines.</summary>
public sealed record NotebookTurnRecord(
    string TurnId,
    DateTimeOffset UtcTimestamp,
    string Kind,
    string? ReqVersionId,
    string? CandidateId,
    IReadOnlyList<string> BodyLines,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? WallTimeMs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ErrorCode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? RepairAttempt = null);

/// <summary>
/// Self-contained local solver operating-point summary stored inside <see cref="CandidateIterationRecord"/>
/// — never writes dangling unaccepted runs into <c>Envelope.Analysis</c> (preserves <c>RunRecord.CheckRow</c>).
/// </summary>
public sealed record CandidateOperatingPointSummary(
    string OpId,
    double SpeedKn,
    double AlphaDeg,
    double Cl,
    [property: JsonPropertyName("cd")] double StoredCd,
    [property: JsonPropertyName("wingOnlyLd")] double? StoredWingOnlyLd,
    [property: JsonPropertyName("ncrit2Ld")] double? StoredNcrit2Ld,
    [property: JsonPropertyName("ncrit4Ld")] double? StoredNcrit4Ld,
    double ReMac,
    double? CpMin,
    double? Sigma,
    double? CavMargin,
    double? VCritKn,
    double? GoverningEta,
    double? HOverCRoot,
    double? FrH,
    bool DepthUnset,
    string MethodVersion,
    string? UnavailableReason,
    double SolverWallMs)
{
    /// <summary>True when nobody stated this operating point's speed and Workbench supplied it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SpeedAssumed { get; init; }

    /// <summary>
    /// In <see cref="MethodVersion"/> since the drag holds the induced part. The points before it summed the strips' forces along the
    /// chord and took 0 for the induced drag, so their L/D reads up to three times too high.
    /// </summary>
    public const string TrefftzDragMark = "+TrefftzDrag";
    public const string InducedDragLeftOut = "Not assessed: it left out the induced drag"; // COPY-2480

    [JsonIgnore] public bool LeftOutInducedDrag => StoredCd > 0 && !MethodVersion.Contains(TrefftzDragMark, StringComparison.Ordinal);

    /// <summary>The drag to read: 0 when there is none, with <see cref="DragReason"/>.</summary>
    [JsonIgnore] public double Cd => LeftOutInducedDrag ? 0.0 : StoredCd;
    [JsonIgnore] public double? WingOnlyLd => LeftOutInducedDrag ? null : StoredWingOnlyLd;
    [JsonIgnore] public double? Ncrit2Ld => LeftOutInducedDrag ? null : StoredNcrit2Ld;
    [JsonIgnore] public double? Ncrit4Ld => LeftOutInducedDrag ? null : StoredNcrit4Ld;

    /// <summary>Why the point has no drag and no L/D, or null when it has them.</summary>
    [JsonIgnore] public string? DragReason => UnavailableReason ?? (LeftOutInducedDrag ? InducedDragLeftOut : StoredCd > 0 ? null : RequirementScorecard.DragNotAssessed);
}

/// <summary>
/// Type-2 immutable 3D candidate iteration (<c>v1..vn</c>). Unaccepted <c>FoilDSL</c> bytes are NOT stored
/// (derive-don't-store DM7) — deterministically rebuilt from <c>(RecipeSeederVersion, Delta)</c> and verified on reopen.
/// </summary>
public sealed record CandidateIterationRecord(
    string CandidateId,
    int Ordinal,
    string ReqVersionId,
    CandidateIntentDelta Delta,
    string RecipeSeederVersion,
    string SurfaceHash,
    string GeometryStatus,
    string? RefusalCode,
    IReadOnlyList<CandidateOperatingPointSummary> OperatingPoints,
    int RepairAttemptIndex,
    DateTimeOffset CreatedUtc,
    string ContentHash);

/// <summary>Append-only fact recording a user-confirmed transfer of a Certified candidate into Area 2 CAD.</summary>
public sealed record CadHandoffRecord(
    string HandoffId,
    string CandidateId,
    string SurfaceHash,
    string SeededBriefId,
    string SeededGoalStateId,
    string SeededAcceptedId,
    DateTimeOffset HandedOffUtc);

/// <summary>
/// Aggregate root for <c>Envelope.Notebook</c> (0..1 per <c>.cfdw.json</c> project in v1).
/// </summary>
// simplify: 0..1 NotebookSessionRecord per .cfdw.json project in v1; ceiling: 1 session, <= 200 turns, <= 50 candidates; upgrade trigger: when users request parallel multi-brief notebooks inside one project.
public sealed record NotebookSessionRecord(
    string SessionId,
    string Title,
    DateTimeOffset CreatedUtc,
    IReadOnlyList<RequirementSpecVersion> Requirements,
    IReadOnlyList<NotebookTurnRecord> Turns,
    IReadOnlyList<CandidateIterationRecord> Candidates,
    IReadOnlyList<CadHandoffRecord> Handoffs,
    string ContentHash);

/// <summary>Zero-PII structured telemetry fields for <c>notebook.*</c> events on <see cref="AuthoringSession"/>.</summary>
public sealed record NotebookTelemetry(
    string EventKind,
    bool? HasExisting = null,
    bool? HasKey = null,
    bool? EvalPassed = null,
    string? ModelId = null,
    int? PayloadBytes = null,
    bool? Valid = null,
    bool? UnitFlagged = null,
    bool? PhysicsTension = null,
    string? GrillAction = null,
    int? OpenCount = null,
    bool? MarkedStale = null,
    int? CandidateOrdinal = null,
    string? GeometryStatus = null,
    double? SolverWallMs = null,
    int? OpCount = null,
    int? RepairAttempt = null,
    int? RevisionOrdinal = null,
    string? Code = null);

/// <summary>Result of <see cref="AuthoringSession.HandoffNotebookCandidate"/>.</summary>
public sealed record CadHandoffOutcome(
    CadHandoffRecord Handoff,
    SetupSeedOutcome SeedOutcome);

/// <summary>
/// Pure Core helpers for <see cref="NotebookSessionRecord"/>: <c>&lt;= 1,024 B</c> UTF-8 line-array chunking
/// (respecting <c>NativeProject</c>'s <c>4,096 B</c>/line cap even under heavy JSON escaping), BLAKE3(JCS) content hashing,
/// deterministic candidate <c>FoilDSL</c> rebuild (<c>MaterializeCandidateDsl</c>), and <c>NativeProject.Check</c> store validation.
/// </summary>
public static class NotebookRecords
{
    public const int MaxRawChunkUtf8Bytes = 1_024;
    private const int MaxJsonEncodedChunkBytes = 3_400;
    public const int MaxTurns = 200;
    public const int MaxCandidates = 50;

    private static readonly JsonSerializerOptions HashJsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly Regex Hex64 = new(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant);

    /// <summary>
    /// Splits arbitrary text into rune-safe UTF-8 chunks where every chunk is <c>&lt;= 1,024</c> raw UTF-8 bytes
    /// AND <c>&lt;= 3,400</c> JSON-escaped bytes, guaranteeing every serialized JSON line in <c>.cfdw.json</c> stays
    /// strictly <c>&lt;= 3,800 B</c> (well below <c>NativeProject</c>'s <c>4,096 B</c> per-line cap).
    /// </summary>
    public static string[] ChunkText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return [];
        var chunks = new List<string>();
        var current = new StringBuilder();
        int rawBytes = 0;
        int escapedBytes = 0;

        foreach (Rune rune in text.EnumerateRunes())
        {
            int rBytes = rune.Utf8SequenceLength;
            int eBytes = EstimateJsonEscapedBytes(rune);

            if (current.Length > 0 && (rawBytes + rBytes > MaxRawChunkUtf8Bytes || escapedBytes + eBytes > MaxJsonEncodedChunkBytes))
            {
                chunks.Add(current.ToString());
                current.Clear();
                rawBytes = 0;
                escapedBytes = 0;
            }

            current.Append(rune);
            rawBytes += rBytes;
            escapedBytes += eBytes;
        }

        if (current.Length > 0)
            chunks.Add(current.ToString());

        return chunks.ToArray();
    }

    public static string JoinChunks(IReadOnlyList<string>? chunks) =>
        chunks is null || chunks.Count == 0 ? "" : string.Concat(chunks);

    public static RequirementSpecVersion CreateRequirementVersion(
        FoilReqDocument doc,
        string ordinalLabel,
        string? parentReqVersionId = null,
        string? reqVersionId = null,
        DateTimeOffset? createdUtc = null)
    {
        ArgumentNullException.ThrowIfNull(doc);
        string id = string.IsNullOrWhiteSpace(reqVersionId) ? Guid.NewGuid().ToString("D") : reqVersionId.Trim();
        string dsl = FoilReqSerializer.Format(doc);
        string hash = FoilReqSerializer.ComputeContentHash(doc);
        return new RequirementSpecVersion(
            ReqVersionId: id,
            OrdinalLabel: ordinalLabel,
            ParentReqVersionId: parentReqVersionId,
            CreatedUtc: (createdUtc ?? DateTimeOffset.UtcNow).ToUniversalTime(),
            DslLines: ChunkText(dsl),
            ContentHash: hash);
    }

    public static CandidateIterationRecord CreateCandidateRecord(
        int ordinal,
        string reqVersionId,
        CandidateIntentDelta delta,
        string surfaceHash,
        string geometryStatus,
        string? refusalCode,
        IReadOnlyList<CandidateOperatingPointSummary> operatingPoints,
        int repairAttemptIndex = 0,
        string? candidateId = null,
        DateTimeOffset? createdUtc = null)
    {
        ArgumentNullException.ThrowIfNull(delta);
        string id = string.IsNullOrWhiteSpace(candidateId) ? $"v{ordinal.ToString(CultureInfo.InvariantCulture)}" : candidateId.Trim();
        var draft = new CandidateIterationRecord(
            CandidateId: id,
            Ordinal: ordinal,
            ReqVersionId: reqVersionId,
            Delta: delta,
            RecipeSeederVersion: RecipeSeeder.SolverVersion,
            SurfaceHash: surfaceHash,
            GeometryStatus: geometryStatus,
            RefusalCode: refusalCode,
            OperatingPoints: operatingPoints.ToArray(),
            RepairAttemptIndex: repairAttemptIndex,
            CreatedUtc: (createdUtc ?? DateTimeOffset.UtcNow).ToUniversalTime(),
            ContentHash: "");
        return draft with { ContentHash = CandidateContentHash(draft) };
    }

    public static NotebookSessionRecord FinalizeSession(NotebookSessionRecord draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return draft with { ContentHash = SessionContentHash(draft) };
    }

    public const string AnswerFromLeftOutDrag = "Not shown: this answer used a lift-to-drag ratio that left out the induced drag"; // COPY-2481

    /// <summary>The words of a stored turn. An answer that a model wrote from a candidate's old L/D is not repeated.</summary>
    public static string ShownBody(NotebookSessionRecord session, NotebookTurnRecord turn)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(turn);
        return turn.Kind == "ai-translation" && session.Candidates.Any(c => c.CandidateId == turn.CandidateId && c.OperatingPoints.Any(o => o.LeftOutInducedDrag))
            ? AnswerFromLeftOutDrag : JoinChunks(turn.BodyLines);
    }

    public static string CandidateContentHash(CandidateIterationRecord candidate) =>
        Blake3Jcs(Canonical(JsonSerializer.SerializeToElement(candidate, HashJsonOptions), drop: "contentHash"));

    public static string SessionContentHash(NotebookSessionRecord session) =>
        Blake3Jcs(Canonical(JsonSerializer.SerializeToElement(session, HashJsonOptions), drop: "contentHash"));

    public static bool VerifyCandidateHash(CandidateIterationRecord candidate)
    {
        try { return candidate.ContentHash == CandidateContentHash(candidate); }
        catch (ContractError) { return false; }
    }

    public static bool VerifySessionHash(NotebookSessionRecord session)
    {
        try { return session.ContentHash == SessionContentHash(session); }
        catch (ContractError) { return false; }
    }

    /// <summary>Fixed root-chord steps that bring a rounded candidate's outline area to its target (Ruling 284).</summary>
    private const int AreaSteps = 6;

    /// <summary>The rounded outline's area meets the target within this fraction of it.</summary>
    internal const double AreaTolerance = 1e-9;

    /// <summary>
    /// Deterministically regenerates candidate <c>FoilDSL</c> UTF-8 bytes from <paramref name="delta"/> using
    /// two-profile <see cref="RecipeSeeder.EmitFoilDsl"/> (bundled GEN catalog OR embedded <c>My sections</c> coordinate snapshot).
    /// Guarantees <c>SurfaceHash_Rebuilt == SurfaceHash_Recorded</c> across machines without duplicating unaccepted DSL in <c>.cfdw.json</c>.
    /// </summary>
    public static byte[] MaterializeCandidateDsl(CandidateIntentDelta delta, string foilName = "Notebook Candidate")
    {
        ArgumentNullException.ThrowIfNull(delta);
        var catalog = new Lazy<IReadOnlyList<CatalogEntry>>(Catalog.Load);
        (string rootDat, string rootProv) = ResolveProfileDat(delta.RootProfileId, delta.CustomRootProfileSnapshotLines, catalog);
        (string tipDat, string tipProv) = ResolveProfileDat(delta.TipProfileId, delta.CustomTipProfileSnapshotLines, catalog);

        // One candidate planform at root chord `root`: the recipe seed, then (Ruling 282) the corner chord solved so the flat
        // tip edge is root × taper. Fit is judged on the solved planform; a seed the radii cannot round at all is refused
        // with its largest radius.
        SourceParse Build(double root)
        {
            var recipe = new RecipeRecord(
                SolverVersion: RecipeSeeder.SolverVersion,
                PlanformFamily: RecipeSeeder.PlanformFamily,
                SpanMeters: delta.SpanMeters,
                RootChordMeters: root,
                TipChordMeters: root * delta.Taper,
                Taper: delta.Taper,
                SweepQuarterChordDeg: delta.SweepQuarterChordDeg,
                AnhedralDeg: delta.AnhedralDeg,
                WashoutDeg: delta.WashoutDeg,
                RootThicknessRatio: delta.RootThicknessRatio,
                ProfileId: delta.RootProfileId,
                ProfileOrigin: delta.CustomRootProfileSnapshotLines is { Count: > 0 } ? "my:" + delta.RootProfileId : "gen:" + delta.RootProfileId,
                PreferredProfileId: delta.RootProfileId,
                FallbackReason: null,
                ConflictNotice: null,
                Deviations: []);
            byte[] raw = RecipeSeeder.EmitFoilDsl(
                recipe: recipe,
                rootId: delta.RootProfileId,
                rootDatText: rootDat,
                tipId: delta.TipProfileId,
                tipDatText: tipDat,
                foilName: foilName,
                rootProvenance: rootProv,
                tipProvenance: tipProv,
                tipStyle: delta.TipStyle,
                tipCapRatio: delta.TipCapRatio,
                cornerLeMeters: delta.TipLeRadiusMm / 1000.0,
                cornerTeMeters: delta.TipTeRadiusMm / 1000.0);
            RebuildWork.Current.Builds++;
            RebuildWork.Current.Parses++;
            var parsed = FoilSource.Parse(raw);
            if (!parsed.IsParsed)
                throw new ContractError(parsed.Diagnostics.FirstOrDefault()?.Code ?? "DSL-SYNTAX");
            if (parsed.Definition!.Corners.IsSharp) return parsed;
            try { return ChordDimension.WithFlatTipChord(parsed, root * delta.Taper); }
            catch (ContractError error) when (error.Code == TipCornerMath.BoundsCode)
            {
                RequireCornersFit(parsed.Definition!);
                throw;
            }
        }

        var built = Build(delta.RootChordMeters);
        // Ruling 284: with rounded corners the target area is the rounded outline's. The corners take a nearly fixed area
        // off, so area is close to affine in the root chord: the first step scales the root by target / area, then secant
        // steps follow that line. A fixed step count keeps it deterministic, and an area that has not settled is refused,
        // never accepted approximately.
        if (!built.Definition!.Corners.IsSharp)
        {
            double target = delta.AreaSquareMeters, root = delta.RootChordMeters;
            RebuildWork.Current.AreaEstimates++;
            double area = WingEstimates.From(built.Source, "notebook", 0).AreaSquareMeters, priorRoot = double.NaN, priorArea = double.NaN;
            for (int step = 0; Math.Abs(area - target) > AreaTolerance * target; step++)
            {
                double next = step == 0 ? root * target / area : root + (target - area) * (root - priorRoot) / (area - priorArea);
                if (step == AreaSteps || !(area > 0) || !double.IsFinite(next) || !(next > 0))
                    throw new ContractError("DSL-NOT-ASSESSED", "This candidate's area could not be reached with these tip corner radii.");
                (priorRoot, priorArea, root) = (root, area, next);
                built = Build(root);
                RebuildWork.Current.AreaEstimates++;
                area = WingEstimates.From(built.Source, "notebook", 0).AreaSquareMeters;
            }
            // Only the planform kept is assessed; the intermediate ones exist to find its root chord.
            ChordDimension.RequireCertified(built);
        }
        RequireCornersFit(built.Definition!);
        return FoilSource.MaterializeIds(built);
    }

    /// <summary>
    /// The store check rebuilds every certified candidate on each Notebook read, save and project open, and a rounded
    /// candidate's rebuild runs the area and flat-edge solves. The rebuild is a pure function of the delta's content, so it
    /// is memoised by the content hash, computed here and never read from the delta's own <c>DeltaHash</c> field.
    /// </summary>
    // simplify: an unbounded-key memo cleared wholesale at RebuildMemoCap entries; upgrade to an LRU if a session ever holds
    // more distinct candidates than the cap, which would make every read rebuild again.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string?> RebuildMemo = new(StringComparer.Ordinal);
    private const int RebuildMemoCap = 1024;

    internal static string? RebuiltSurfaceHash(CandidateIntentDelta delta)
    {
        string key = CandidateIntentDelta.ComputeDeltaHash(delta);
        if (RebuildMemo.TryGetValue(key, out string? known)) return known;
        string? hash;
        try { hash = FoilSource.Parse(MaterializeCandidateDsl(delta)).SurfaceHash; }
        catch (ContractError error) when (error.Code == TipCornerMath.BoundsCode) { hash = null; }
        if (RebuildMemo.Count >= RebuildMemoCap) RebuildMemo.Clear();
        RebuildMemo[key] = hash;
        return hash;
    }

    /// <summary>
    /// A candidate recorded before the corner radii reached the FoilDSL (investigation rounded-tip-not-applied, root cause 1)
    /// was certified on the sharp outline. It still verifies against that outline, so a project saved then keeps opening.
    /// </summary>
    private static bool RecordedBeforeCorners(CandidateIterationRecord candidate) =>
        (candidate.Delta.TipLeRadiusMm is not null || candidate.Delta.TipTeRadiusMm is not null)
        && RebuiltSurfaceHash(candidate.Delta with { TipLeRadiusMm = null, TipTeRadiusMm = null }) == candidate.SurfaceHash;

    /// <summary>
    /// Spec rounded-wing-tips A4.4: a candidate whose corner radii do not fit its planform is refused with the largest
    /// radius that fits, never clamped. The LE corner is judged alone first, then the TE corner beside it, so the named
    /// maximum is the one the user can act on.
    /// </summary>
    private static void RequireCornersFit(Definition definition)
    {
        if (definition.Corners.IsSharp) return;
        try { TipCornerMath.Effective(definition); return; }
        catch (ContractError error) when (error.Code == TipCornerMath.BoundsCode) { }
        double le = definition.Corners.Leading, te = definition.Corners.Trailing;
        double leMax = TipCornerMath.MaxRadiusMeters(definition with { Corners = new(le, 0, false) }, "leading");
        (string edge, double requested, double largest) = le > leMax
            ? ("leading-edge", le, leMax)
            : ("trailing-edge", te, TipCornerMath.MaxRadiusMeters(definition, "trailing"));
        throw new ContractError(TipCornerMath.BoundsCode, string.Create(CultureInfo.InvariantCulture,
            $"A {requested * 1e3:0.00} mm {edge} tip corner radius does not fit this candidate's planform. Largest that fits: {largest * 1e3:0.00} mm."));
    }

    /// <summary>
    /// Structural, chunk-size, referential, and rebuild-equality checks shared by <c>NativeProject.Check</c>
    /// and <see cref="AuthoringSession.RecordNotebookSession"/>.
    /// </summary>
    internal static void CheckStore(
        NotebookSessionRecord session,
        Func<string, bool> acceptedExists,
        Func<string, string?> acceptedSurfaceHash,
        Func<string, bool> briefExists,
        Func<string, bool> goalExists)
    {
        if (session is null || session.Requirements is null || session.Turns is null || session.Candidates is null || session.Handoffs is null)
            throw new ContractError("DOC-SCHEMA");
        NativeProject.Uuid(session.SessionId);
        Guard.Require(!string.IsNullOrWhiteSpace(session.Title) && Encoding.UTF8.GetByteCount(session.Title) <= 512, "DOC-SCHEMA");
        Guard.Require(session.Requirements.Count + session.Turns.Count + session.Candidates.Count + session.Handoffs.Count > 0, "DOC-SCHEMA");
        Guard.Require(session.Turns.Count <= MaxTurns && session.Candidates.Count <= MaxCandidates, "DOC-SCHEMA");
        RequireHash(session.ContentHash);
        Guard.Require(VerifySessionHash(session), "DOC-INTEGRITY");

        var reqIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var req in session.Requirements)
        {
            Guard.Require(req is not null, "DOC-SCHEMA");
            NativeProject.Uuid(req!.ReqVersionId);
            Guard.Require(reqIds.Add(req.ReqVersionId), "DOC-REFERENCE");
            if (req.ParentReqVersionId is not null)
                Guard.Require(reqIds.Contains(req.ParentReqVersionId), "DOC-REFERENCE");
            CheckChunks(req.DslLines);
            RequireHash(req.ContentHash);
            string dslText = JoinChunks(req.DslLines);
            var parsed = FoilReqParser.Parse(dslText);
            Guard.Require(parsed.IsValid && parsed.Document is not null, "DOC-SCHEMA");
            Guard.Require(FoilReqSerializer.ComputeContentHash(parsed.Document!) == req.ContentHash, "DOC-INTEGRITY");
        }

        var turnIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var turn in session.Turns)
        {
            Guard.Require(turn is not null, "DOC-SCHEMA");
            NativeProject.Uuid(turn!.TurnId);
            Guard.Require(turnIds.Add(turn.TurnId), "DOC-REFERENCE");
            Guard.Require(!string.IsNullOrWhiteSpace(turn.Kind), "DOC-SCHEMA");
            if (turn.ReqVersionId is not null)
                Guard.Require(reqIds.Contains(turn.ReqVersionId), "DOC-REFERENCE");
            CheckChunks(turn.BodyLines);
        }

        var candById = new Dictionary<string, CandidateIterationRecord>(StringComparer.Ordinal);
        foreach (var cand in session.Candidates)
        {
            if (cand is null || cand.Delta is null || cand.OperatingPoints is null)
                throw new ContractError("DOC-SCHEMA");
            Guard.Require(!string.IsNullOrWhiteSpace(cand.CandidateId) && candById.TryAdd(cand.CandidateId, cand), "DOC-REFERENCE");
            Guard.Require(cand.Ordinal >= 1 && cand.RepairAttemptIndex is >= 0 and <= 2, "DOC-SCHEMA");
            Guard.Require(reqIds.Contains(cand.ReqVersionId), "DOC-REFERENCE");
            RequireHash(cand.Delta.DeltaHash);
            Guard.Require(CandidateIntentDelta.ComputeDeltaHash(cand.Delta) == cand.Delta.DeltaHash, "DOC-INTEGRITY");
            if (cand.Delta.CustomRootProfileSnapshotLines is not null) CheckChunks(cand.Delta.CustomRootProfileSnapshotLines);
            if (cand.Delta.CustomTipProfileSnapshotLines is not null) CheckChunks(cand.Delta.CustomTipProfileSnapshotLines);
            RequireHash(cand.ContentHash);
            Guard.Require(VerifyCandidateHash(cand), "DOC-INTEGRITY");

            if (string.Equals(cand.GeometryStatus, nameof(GeometryStatus.Certified), StringComparison.Ordinal))
            {
                RequireHash(cand.SurfaceHash);
                // Rebuild equality check (DM7): deterministic SurfaceHash_Rebuilt == SurfaceHash_Recorded.
                Guard.Require(RebuiltSurfaceHash(cand.Delta) == cand.SurfaceHash || RecordedBeforeCorners(cand), "DOC-INTEGRITY");
            }
        }

        var handoffIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var h in session.Handoffs)
        {
            Guard.Require(h is not null, "DOC-SCHEMA");
            NativeProject.Uuid(h!.HandoffId);
            Guard.Require(handoffIds.Add(h.HandoffId), "DOC-REFERENCE");
            NativeProject.Uuid(h.SeededBriefId);
            NativeProject.Uuid(h.SeededGoalStateId);
            NativeProject.Uuid(h.SeededAcceptedId);
            RequireHash(h.SurfaceHash);

            Guard.Require(candById.TryGetValue(h.CandidateId, out var cand), "DOC-REFERENCE");
            Guard.Require(string.Equals(cand!.GeometryStatus, nameof(GeometryStatus.Certified), StringComparison.Ordinal), "DOC-REFERENCE");
            Guard.Require(cand.SurfaceHash == h.SurfaceHash, "DOC-REFERENCE");
            Guard.Require(acceptedExists(h.SeededAcceptedId), "DOC-REFERENCE");
            Guard.Require(acceptedSurfaceHash(h.SeededAcceptedId) == h.SurfaceHash, "DOC-REFERENCE");
            Guard.Require(briefExists(h.SeededBriefId), "DOC-REFERENCE");
            Guard.Require(goalExists(h.SeededGoalStateId), "DOC-REFERENCE");
        }
    }

    public static string DeterministicSessionTitle(FoilReqDocument doc)
    {
        string disc = doc.Brief.Discipline;
        var riderMass = doc.Rider.Find("mass");
        string massPart = riderMass is not null ? $" · {riderMass.Quantity.Format()}" : "";
        var maxSpan = doc.FindConstraint("max_span");
        string spanPart = maxSpan is { Quantity: { } sq } ? $" · <= {sq.Format()}" : "";
        return $"{disc}{massPart}{spanPart}";
    }

    private static (string DatText, string Provenance) ResolveProfileDat(string profileId, IReadOnlyList<string>? snapshotLines,
        Lazy<IReadOnlyList<CatalogEntry>> catalog)
    {
        if (snapshotLines is { Count: > 0 })
        {
            string dat = JoinChunks(snapshotLines);
            return (dat, "my:" + profileId);
        }

        var entry = catalog.Value.FirstOrDefault(e => string.Equals(e.Id, profileId, StringComparison.OrdinalIgnoreCase))
            ?? throw new ContractError("CAT-UNAVAILABLE", $"Profile '{profileId}' is not in the admitted catalog and has no embedded snapshot.");
        if (entry.DisabledReason is not null || entry.Coordinates is null)
            throw new ContractError("CAT-UNAVAILABLE", entry.DisabledReason ?? $"Profile '{profileId}' is unavailable.");
        return (FoilSource.Utf8.GetString(entry.Coordinates), "gen:" + entry.Id);
    }

    private static void CheckChunks(IReadOnlyList<string> chunks)
    {
        Guard.Require(chunks is not null, "DOC-SCHEMA");
        foreach (string chunk in chunks!)
        {
            Guard.Require(chunk is not null && Encoding.UTF8.GetByteCount(chunk) <= MaxRawChunkUtf8Bytes, "DOC-SIZE");
        }
    }

    private static int EstimateJsonEscapedBytes(Rune rune)
    {
        int v = rune.Value;
        if (v is '"' or '\\' or '\b' or '\f' or '\n' or '\r' or '\t') return 2;
        if (v < 0x20 || v is '<' or '>' or '&' or '\'' or '+') return 6; // System.Text.Json default encoder escapes HTML-sensitive chars as \uXXXX
        if (v > 0x7F) return v <= 0xFFFF ? 6 : 12; // non-ASCII may be \uXXXX escaped
        return 1;
    }

    private static void RequireHash(string? hash) =>
        Guard.Require(hash is not null && Hex64.IsMatch(hash), "DOC-INTEGRITY");

    private static string Blake3Jcs(object? canonical) =>
        Identity.Blake3(Encoding.UTF8.GetBytes(Jcs.Write(canonical)));

    private static object? Canonical(JsonElement element, string? drop) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().Where(member => member.Name != drop)
            .ToDictionary(member => member.Name, member => Canonical(member.Value, null), StringComparer.Ordinal) as IDictionary<string, object?>,
        JsonValueKind.Array => element.EnumerateArray().Select(item => Canonical(item, null)).ToList(),
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => element.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null
    };
}

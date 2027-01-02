using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Runtime.CompilerServices;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;

[assembly: InternalsVisibleTo("CfdWorkbench.Persistence")]
[assembly: InternalsVisibleTo("CfdWorkbench.Analysis.Tests")]

namespace CfdWorkbench.Core;

public sealed record SourceRow(string Id, string[] Utf8Base64Chunks);
public sealed record DesignRow(string Id, string? Parent, string SurfaceHash, string Evaluator);
public sealed record EditReceipt(string DraftId, long Generation, string Rail, string VertexId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] ThicknessIntent Intent = ThicknessIntent.KeepCurrent,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Rule = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Curve = null);
public sealed record AcceptedRow(string Id, string? Parent, string SourceId, string DesignId, string OperationId, EditReceipt? Edit);
public sealed record CursorRow(long Sequence, string Target, string Reason, string OperationId);
public sealed record RecoveryRow(string DraftId, string BaseAcceptedId, long Generation, string Rail, string VertexId, string[] Utf8Base64Chunks, string? Profile = null, int Assignment = -1, ThicknessIntent Intent = ThicknessIntent.KeepCurrent);
public sealed record Envelope(string Format, string ProjectId, SourceRow[] Sources, DesignRow[] Designs, AcceptedRow[] Accepted, CursorRow[] Cursors, RecoveryRow? Recovery)
{
    /// <summary>The Analysis run facts (ADR-0011). Written only when a run exists, so a document with no run is
    /// <c>cfdw-project-1</c> byte for byte; non-positional, so every existing construction compiles unchanged.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AnalysisRecords? Analysis { get; init; }
    /// <summary>Area 4 local-tier sweep experiments (Ruling 271 DR-SWP-1). Omitted when empty.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<SweepExperiment>? Experiments { get; init; }
    /// <summary>Area 1 Setup &amp; Goal State records (Ruling 272 DR-SET-1). Omitted when empty.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SetupRecords? Setup { get; init; }
    /// <summary>Area 5/6 CFD run, field-evidence, and candidate records (Wave 10). Omitted when empty.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CfdRecords? Cfd { get; init; }
    /// <summary>Wave 13B AI-Guided Design Notebook session record (0..1 per project in v1). Omitted when absent.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NotebookSessionRecord? Notebook { get; init; }
    /// <summary>Wave 14 Area 4 local multipoint optimization experiments (XS-02, RES-05, CAND-01). Omitted when empty.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<OptimizationExperiment>? Optimizations { get; init; }
    /// <summary>CFD Studio v2 session record (ADR-0015, 0..1 per project). Omitted when absent.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StudioSessionRecord? Studio { get; init; }
}
public sealed record SessionDraft(string Id, string Base, long Generation, string Rail, string VertexId, byte[] Bytes, string? Profile = null, int Assignment = -1, ThicknessIntent Intent = ThicknessIntent.KeepCurrent, string? Rule = null, string? Curve = null);
public sealed record SessionBinding(string SourceHash, string Base, string DraftId, long Generation, string Evaluator, string SurfaceHash, string Rail, string VertexId);

public sealed record SessionView(string AcceptedId, string SourceHash, string SurfaceHash, byte[] Source, SessionDraft? Draft, RecoveryRow? Recovery, bool Dirty, bool ImageDirty = false);
/// <remarks>
/// Known reuse: <c>store.clear</c> puts the candidate count in <see cref="InputBytes"/> and the removed count in <see cref="OutputBytes"/>
/// (counts, not bytes). Persistence events use their action as <see cref="Operation"/>, including <c>store.clear</c> and
/// <c>store.read-origin</c>; document encoding and reopening keep their separate document operations.
/// </remarks>
public sealed record SessionEvent(long Sequence, string Operation, string Outcome, double? DurationMilliseconds, int? InputBytes,
    int? OutputBytes, string? TraceId, long? Generation, string? Evaluator, int RetainedSources, int AcceptedFacts, string Action,
    bool? PublicationKnown = null, bool? DurabilityConfirmed = null, string? EditKind = null,
    double? FitMicrometres = null, double? DeviationMicrometres = null, double? ShiftMicrometres = null, bool? FitAboveLimit = null,
    int? Frames = null, string? CurveFamily = null, string? StepKind = null, int? Steps = null, bool? Independent = null,
    double? DeviationInCurveUnit = null, int? PointsBefore = null, int? PointsAfter = null)
{
    /// <summary>The number of points moved together by <c>gesture.end</c> and by a group typed entry; null elsewhere.</summary>
    public int? Members { get; init; }
    /// <summary>The Analysis fields of <c>analysis.*</c> events (design §11); null on every other event.</summary>
    public AnalysisEvent? Analysis { get; init; }
    /// <summary>The Compare fields of <c>analysis.compare</c> and of the save-time pinned-run report (design a3d-compare.md 6.1); null elsewhere.</summary>
    public CompareEvent? Compare { get; init; }
    /// <summary>The Replace fields of <c>catalog.preview</c> and of a <c>section.step</c> whose kind is replace (m12d §10); null otherwise.</summary>
    public ReplaceEvent? Replace { get; init; }
    /// <summary>Named fields of <c>catalog.open</c>, <c>library.save</c> and <c>library.scan</c> (m12d §10); null otherwise.</summary>
    public CatalogTelemetry? Catalog { get; init; }
    /// <summary>Named fields of <c>export.write</c> and <c>export.validate</c> (docs/design/export.md section 7, H7); null otherwise.</summary>
    public ExportTelemetry? Export { get; init; }
    /// <summary>Named fields of <c>sweep.*</c> events (docs/design/local-sweeps.md §6); null otherwise.</summary>
    public SweepTelemetry? Sweep { get; init; }
    /// <summary>Named fields of <c>setup.*</c> and <c>cli.seed</c> events (docs/design/setup-seeding.md §6); null otherwise.</summary>
    public SetupTelemetry? Setup { get; init; }
    /// <summary>Named fields of Area 5 CFD run telemetry events (docs/design/cfd-run-pipeline.md §8); null otherwise.</summary>
    public CfdTelemetry? Cfd { get; init; }
    /// <summary>Zero-PII telemetry fields for <c>tip.edit</c> events (docs/design/rounded-wing-tips.md §7); null otherwise.</summary>
    public TipEditTelemetry? TipEdit { get; init; }
    /// <summary>Zero-PII telemetry fields for <c>geometry.positive_chord</c> events (docs/design/rounded-wing-tips.md §7); null otherwise.</summary>
    public PositiveChordTelemetry? PositiveChord { get; init; }
    /// <summary>Zero-PII telemetry fields for <c>export.tipcap</c> events (docs/design/rounded-wing-tips.md §7); null otherwise.</summary>
    public TipCapExportTelemetry? TipCapExport { get; init; }
    /// <summary>Zero-PII telemetry fields for <c>notebook.*</c> events (docs/design/ai-guided-design-notebook.md §7); null otherwise.</summary>
    public NotebookTelemetry? Notebook { get; init; }
    /// <summary>Zero-PII telemetry fields for <c>optimize.*</c> events (docs/design/local-optimization.md §4); null otherwise.</summary>
    public OptimizationTelemetry? Optimization { get; init; }
    /// <summary>Zero-PII telemetry fields for <c>studio.*</c> events (ADR-0015); null otherwise.</summary>
    public StudioTelemetry? Studio { get; init; }
}
/// <summary>
/// One export telemetry row on the session ring. <c>Operation</c> is <c>export.write</c> (one per write attempt) or <c>export.validate</c>
/// (one per refusal before writing). <c>Outcome</c> is <c>written</c>, <c>cancelled</c> or a stable code. It carries no path, file name, foil
/// name, user or host: only format, scope, preset and measures. A field this event does not measure is null.
/// </summary>
public sealed record ExportTelemetry(string Operation, string Format, string? Scope, string? Preset, string Outcome,
    double? Milliseconds, long? Bytes, int? Triangles, double? DeviationMm);
/// <summary>One catalog or library telemetry row on the session ring (m12d §10). Counts are never stored in the point fields. A count this event does not measure is null.</summary>
public sealed record CatalogTelemetry(string Operation, string Outcome, double? Milliseconds,
    int? Naca, int? Eppler, int? Speer, int? Mine, int? Disabled, int? Problems, int? Count);
/// <summary>Scope is <c>draft</c> or <c>chain</c>; Spacing is <c>current</c>, <c>own-&lt;n&gt;</c> or <c>exact</c>; the residual is in chord fractions.</summary>
public sealed record ReplaceEvent(string Scope, int Stations, double ResidualChord, string Spacing)
{
    /// <summary>catalog.preview only: the catalog family (null for a .dat file) and the rights class of the source.</summary>
    public string? Family { get; init; }
    public string? Class { get; init; }
    /// <summary>catalog.preview only: set when the family was needed and the catalog was unavailable (code, check, detail); null otherwise.</summary>
    public string? FamilyRefusal { get; init; }
}
public sealed record DimensionCommand(string Name, string Text);
/// <summary>SetTo gives every point the value; MoveBy moves every point by it. Span is the position along the span (MoveBy only: points can't share one).</summary>
public enum GroupValueMode { SetTo, MoveBy }
public enum GroupValueAxis { Value, Span }
/// <summary>Meters for a rail or the dihedral, the channel's own unit otherwise, as the single-point gesture takes it.</summary>
public sealed record GroupValueCommand(string Curve, IReadOnlyList<string> VertexIds, GroupValueMode Mode, GroupValueAxis Axis, double Amount);
public sealed record GroupValueOutcome(string AcceptedId, int Members, double AppliedDelta);
/// <summary>Ruling 96: which planform limit held the gesture. <c>TipMinimum</c>: the tip chord is at <see cref="TipChord.MinimumMeters"/>.
/// <c>TipAlreadyUnder</c>: a legacy tip under the minimum can't go lower. <c>RootMaximum</c>: the root chord is at the largest the tip allows.
/// <c>BlendStart</c> (Ruling 288): a corner blend's start is at its edge's last interior control point (RTIP2-COPY-14).</summary>
public enum GestureLimitKind { TipMinimum, TipAlreadyUnder, RootMaximum, BlendStart }
/// <summary>The held limit of a frame. LimitMeters is the held chord (tip minimum, the legacy tip at press, or the root maximum), or the
/// corner radius for a blend-start limit; OtherChordMeters is the root chord for a tip or blend limit and the tip chord for a root limit.</summary>
public sealed record GestureLimit(GestureLimitKind Kind, double LimitMeters, double OtherChordMeters)
{
    /// <summary>True when a rounded tip corner makes the held tip chord the flat tip edge (RTIP2-COPY-11).</summary>
    public bool FlatTipEdge { get; init; }
    /// <summary>BlendStart only: the edge whose blend holds, <c>leading</c> or <c>trailing</c>.</summary>
    public string? Rail { get; init; }
}
public sealed record GestureFrame(SessionDraft Draft, double SpanMeters, double Ordinate, IReadOnlyList<string> MovedIds, bool Clamped)
{
    /// <summary>Null when no planform limit holds this frame.</summary>
    public GestureLimit? Limit { get; init; }
}
public abstract record PointCommand(string Curve, string VertexId)
{
    public sealed record MakeAnchor(string Curve, string VertexId) : PointCommand(Curve, VertexId);
    public sealed record MakeControl(string Curve, string VertexId) : PointCommand(Curve, VertexId);
    public sealed record SetTangent(string Curve, string VertexId, TangentKind Kind, string? KeepHandleId) : PointCommand(Curve, VertexId);
    public sealed record AddPoint(string Curve, double Eta) : PointCommand(Curve, "");
    public sealed record RemovePoint(string Curve, string VertexId) : PointCommand(Curve, VertexId);
    public sealed record RebuildCurve(string Curve, int Count) : PointCommand(Curve, Curve);
}
public sealed record PointOutcome(string AcceptedId, double MaxDeviationMeters, int PointsBefore, int PointsAfter)
{
    public double AtEta { get; init; }
    public string? SelectId { get; init; }
    public string? Notice { get; init; }
}
public sealed record RebuildPreview(int Count, CurveView Curve, double MaxChange, double AtEta,
    int BreaksBefore, int BreaksAfter, double TipTurnDegrees, string? Refusal)
{
    public double AreaBeforeSquareMeters { get; init; }
    public double AreaAfterSquareMeters { get; init; }
}
public sealed record SessionPreview(SessionBinding Binding, PlacedPointEnclosure Point, double UniformWidthUpper);

/// <summary>
/// What promoting the inspection slice at <paramref name="Eta"/> would do (design add-station §3.1). <paramref name="Regime"/> is
/// R0 (same geometry), R1 (measured deviation at or below 1e-12 relative) or R2 (above); null when refused before a measurement.
/// The deviation is the largest sampled ordinate change over both adjacent intervals on <see cref="Grid"/>, never a bound.
/// <paramref name="Admitted"/> is true when Apply may proceed: R0/R1 always, R2 at or below 10 micrometres at the local chord.
/// </summary>
public sealed record PromotionPreview(double Eta, string EtaText, int Left, int Right, string? Regime, double DeviationRelative,
    double DeviationMeters, double AtEta, bool Admitted, string? RefusalCode, string? Reason)
{
    /// <summary>The station index a coincident refusal selects; null otherwise.</summary>
    public int? ExistingIndex { get; init; }
    /// <summary>The sampling grid the deviation was measured on (Ruling 252: the number is labelled sampled and names its grid).</summary>
    public string Grid { get; init; } = StationGrid.Production.Label;
    /// <summary>How many eta were sampled (both adjacent intervals, each end included, plus any interval touching a bitwise-changed CF copy).</summary>
    public int EtaCount { get; init; }
    /// <summary>Intervals measured (adjacent plus any interval touching a bitwise-changed CF copy; C3).</summary>
    public IReadOnlyList<BlendInterval>? MeasuredIntervals { get; init; }
}
public sealed record PromotionOutcome(string AcceptedId, int Index, string ProfileName, PromotionPreview Report, ThicknessIntent Thickness);
public sealed record RemovalPreview(int Index, double DeviationRelative, double DeviationMeters, double AtEta, double LimitMeters,
    bool Admitted, bool ProfileRemoved)
{
    public string Grid { get; init; } = StationGrid.Production.Label;
    public int EtaCount { get; init; }
    /// <summary>Intervals measured (adjacent plus any interval touching a bitwise-changed CF copy; C3).</summary>
    public IReadOnlyList<BlendInterval>? MeasuredIntervals { get; init; }
}
public sealed record RemovalOutcome(string AcceptedId, RemovalPreview Report);

/// <summary>
/// What matching interior station <paramref name="Index"/> to the blend of its neighbours would do (design add-station §13.5, Ruling 262 DF-Q2). Two
/// sampled numbers on the Remove grid: the change Match makes now, and the residual a later Remove would still make (<paramref name="ResidualRegime"/>
/// R0, R1 or R2). Match has no limit of its own: <see cref="Admitted"/> is true unless a refusal code is set.
/// </summary>
public sealed record MatchPreview(int Index, double ChangeRelative, double ChangeMeters, double ChangeAtEta, double ResidualRelative, double ResidualMeters,
    double ResidualAtEta, string? ResidualRegime, IReadOnlyList<int> SharedWith, int TangentsDropped, string? RefusalCode, string? Reason)
{
    public bool Admitted => RefusalCode is null;
    /// <summary>Whether a later Remove of the matched station stays within its own 10 micrometre limit.</summary>
    public bool RemoveAdmittedAfter => ResidualMeters <= StationEdits.LimitMeters;
    public string Grid { get; init; } = StationGrid.Production.Label;
    public int EtaCount { get; init; }
    /// <summary>Intervals measured (adjacent plus any interval touching a bitwise-changed CF copy; C3).</summary>
    public IReadOnlyList<BlendInterval>? MeasuredIntervals { get; init; }
}
public sealed record MatchOutcome(string AcceptedId, MatchPreview Report);

public sealed class SessionAssessment
{
    internal SessionAssessment(Guid owner, GeometryStatus status, string code, SessionBinding? key, GeometryCertificate? certificate,
        AuthoredBinding? sourceBinding = null, IEnumerable<Diagnostic>? diagnostics = null, ConstructionReport? construction = null,
        ThicknessProposal? thickness = null, ImportReport? importReport = null)
    {
        Owner = owner; Status = status; Code = code; Key = key; Certificate = certificate; SourceBinding = sourceBinding;
        Diagnostics = Array.AsReadOnly((diagnostics ?? []).ToArray()); Construction = construction; Thickness = thickness; ImportReport = importReport;
    }
    internal Guid Owner { get; }
    public GeometryStatus Status { get; }
    public string Code { get; }
    public SessionBinding? Key { get; }
    public GeometryCertificate? Certificate { get; }
    public AuthoredBinding? SourceBinding { get; }
    public IReadOnlyList<Diagnostic> Diagnostics { get; }
    public ConstructionReport? Construction { get; }
    public ImportReport? ImportReport { get; }
    public ThicknessProposal? Thickness { get; }
}

public sealed class AuthoringSession : IDisposable
{
    public AcceptedInspection InspectAccepted() => Run("inspect-accepted", () =>
    {
        byte[] bytes; AcceptedRow revision; DesignRow design;
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(current is not null, "DOC-EMPTY");
            bytes = CurrentBytes; revision = Current; design = designs.Single(item => item.Id == revision.DesignId);
        }
        var parsed = ParseOwned(bytes);
        var binding = new AuthoredBinding(parsed.SourceHash, "Accepted", revision.Id, design.Id, parsed.SurfaceHash, design.Evaluator, null, null, null);
        var matches = Compatible.Measure(parsed).Matches;
        return new AcceptedInspection(parsed.Authored().Rebind(binding), AssessOwned(parsed)) { Matches = matches };
    });
    public AuthoredProjection InspectDraft() => Run("inspect-draft", () =>
    {
        SessionDraft capture;
        lock (sync) { Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(draft is not null, "DSL-DRAFT-OWNED"); capture = Copy(draft!); }
        var parsed = FoilSource.Parse(capture.Bytes); return parsed.Authored().Rebind(DraftBinding(capture, parsed));
    });
    private static AuthoredBinding DraftBinding(SessionDraft capture, SourceParse? parsed = null) =>
        new(parsed?.SourceHash ?? Identity.Sha256(capture.Bytes), "Draft", null, null, parsed?.SurfaceHash,
            parsed?.IsParsed == true ? Evaluator.IdFor(parsed) : null, capture.Base, capture.Id, capture.Generation);
    private readonly Queue<SessionEvent> events = new();
    private readonly AsyncLocal<string?> trace = new();
    private long eventSequence;
    private bool closed;
    internal void RecordPersistence(string action, string outcome, double milliseconds, int? inputBytes, int? outputBytes,
        string traceId, bool? publicationKnown, bool? durabilityConfirmed)
    {
        lock (sync)
        {
            if (closed) return;
            if (events.Count == 256) events.Dequeue();
            events.Enqueue(new(eventSequence++, action, outcome,
                milliseconds, inputBytes, outputBytes, traceId, null, null, sources.Count, accepted.Count, action, publicationKnown, durabilityConfirmed));
        }
    }
    public IReadOnlyList<SessionEvent> ReadLocalEvents()
    { lock (sync) return Array.AsReadOnly(events.ToArray()); }

    /// <summary>Appends one named catalog or library event to the 256-event ring.</summary>
    public void RecordCatalog(CatalogTelemetry entry)
    {
        lock (sync)
        {
            if (closed) return;
            if (events.Count == 256) events.Dequeue();
            events.Enqueue(new(eventSequence++, entry.Operation, entry.Outcome, entry.Milliseconds,
                null, null, null, null, null, sources.Count, accepted.Count, entry.Operation) { Catalog = entry });
        }
    }

    /// <summary>Appends one export event (<c>export.write</c> or <c>export.validate</c>) to the 256-event ring.</summary>
    public void RecordExport(ExportTelemetry entry)
    {
        lock (sync)
        {
            if (closed) return;
            if (events.Count == 256) events.Dequeue();
            events.Enqueue(new(eventSequence++, entry.Operation, entry.Outcome, entry.Milliseconds,
                null, null, null, null, null, sources.Count, accepted.Count, entry.Operation) { Export = entry });
        }
    }

    /// <summary>Appends one zero-PII <c>export.tipcap</c> event to the 256-event ring.</summary>
    public void RecordTipCapExport(TipCapExportTelemetry entry)
    {
        lock (sync)
        {
            if (closed) return;
            if (events.Count == 256) events.Dequeue();
            events.Enqueue(new(eventSequence++, "export.tipcap", "OK", entry.DurationMs,
                null, null, null, null, null, sources.Count, accepted.Count, "export.tipcap") { TipCapExport = entry });
        }
    }

    private void RecordTipEdit(TipEditTelemetry entry)
    {
        if (closed) return;
        if (events.Count == 256) events.Dequeue();
        events.Enqueue(new(eventSequence++, "tip.edit", entry.Outcome, entry.DurationMs,
            null, null, null, null, null, sources.Count, accepted.Count, "tip.edit") { TipEdit = entry });
    }

    /// <summary>
    /// Records <c>catalog.preview</c> when the fault was measured nowhere (m12d §10).
    /// Duration and Replace fields are null, never a catalog-count row and never a zero.
    /// </summary>
    public void RecordPreviewFault(string outcome)
    {
        lock (sync)
        {
            if (closed) return;
            if (events.Count == 256) events.Dequeue();
            events.Enqueue(new(eventSequence++, "catalog.preview", outcome, null,
                null, null, null, null, null, sources.Count, accepted.Count, "catalog.preview"));
        }
    }
    public void Dispose()
    {
        lock (sync)
        {
            closed = true; events.Clear(); capturedSaveHashes.Clear(); retiredDraftIds.Clear(); stationMemo = null; removeMemo = null;
            sources.Clear(); designs.Clear(); accepted.Clear(); cursors.Clear(); redo.Clear(); operations.Clear();
            experiments.Clear();
            setupBriefs.Clear(); goalStates.Clear(); drcExclusions.Clear();
            cfdRuns.Clear(); cfdFieldEvidence.Clear(); cfdCandidates.Clear();
            notebookSession = null;
            optimizations.Clear();
            studioSession = null;
            draft = null; recovery = null; current = null; activeImportReport = null;
            section = null;
            InvalidateEnvelopeSize();
        }
    }
    private T Run<T>(string operation, Func<T> action, int? inputBytes = null, long? generation = null, string? editKind = null, string? stepKind = null)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew(); string outcome = "OK";
        string? priorTrace = trace.Value; trace.Value = Guid.NewGuid().ToString("N");
        try
        {
            lock (sync) Guard.Require(!closed, "DOC-CLOSED");
            var result = action();
            if (result is SessionAssessment assessment) outcome = assessment.Code;
            return result;
        }
        catch (ContractError error) { outcome = error.Code; throw; }
        catch (Exception) { outcome = "INTERNAL-ERROR"; throw; }
        finally
        {
            string name = operation switch
            {
                "undo" or "redo" => "document.cursor",
                "capture-recovery" or "resume-recovery" or "discard-recovery" => "document.recovery",
                "capture-save" or "acknowledge-save" => "document.save",
                _ => operation.StartsWith("geometry.", StringComparison.Ordinal) || operation.StartsWith("section.", StringComparison.Ordinal)
                    ? operation : "document." + operation
            };
            bool superseded = operation == "section.assess" && outcome == "DSL-CANCELLED";
            Record(name, superseded ? "superseded" : outcome, superseded ? null : timer.Elapsed.TotalMilliseconds,
                inputBytes, null, generation, null, operation, editKind,
                stepKind: stepKind, independent: editKind == "section" ? SectionIndependent() : null);
            trace.Value = priorTrace;
        }
    }
    private string? pendingCurveFamily;
    private int? pendingMembers;
    private void Record(string operation, string outcome, double? elapsed, int? inputBytes, int? outputBytes, long? generation, string? evaluator, string? action = null, string? editKind = null, int? frames = null, string? curveFamily = null,
        string? stepKind = null, int? steps = null, bool? independent = null)
    {
        lock (sync)
        {
            double? fit = pendingFitUm;
            double? deviation = pendingDeviationUm;
            double? shift = pendingShiftUm;
            bool? above = pendingFitAboveLimit;
            string? family = curveFamily ?? pendingCurveFamily;
            if (curveFamily is null) pendingCurveFamily = null;
            pendingFitUm = pendingDeviationUm = pendingShiftUm = null;
            pendingFitAboveLimit = null;
            if (closed) return;
            if (events.Count == 256) events.Dequeue();
            double? deviationInUnit = pendingDeviationInUnit;
            int? pointsBefore = pendingPointsBefore;
            int? pointsAfter = pendingPointsAfter;
            ReplaceEvent? replace = pendingReplace;
            pendingReplace = null;
            int? members = operation is "gesture.end" or "document.apply" ? pendingMembers : null;
            if (members is not null) pendingMembers = null;
            pendingDeviationInUnit = null;
            pendingPointsBefore = pendingPointsAfter = null;
            events.Enqueue(new(eventSequence++, operation, outcome, elapsed, inputBytes, outputBytes, trace.Value, generation, evaluator, sources.Count, accepted.Count, action ?? operation, null, null, editKind, fit, deviation, shift, above, frames, family,
                stepKind, steps, independent, deviationInUnit, pointsBefore, pointsAfter) { Replace = replace, Members = members });
        }
    }
    private SourceParse ParseOwned(byte[] bytes)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew(); SourceParse parsed;
        try { parsed = SessionSource.Parse(bytes); }
        catch (ContractError error) { Record("language.parse", error.Code, timer.Elapsed.TotalMilliseconds, bytes.Length, null, null, null); throw; }
        string evaluator = Evaluator.IdFor(parsed);
        Record("language.parse", "OK", timer.Elapsed.TotalMilliseconds, bytes.Length, bytes.Length, null, evaluator);
        timer.Restart(); _ = parsed.SourceHash; _ = parsed.SurfaceHash;
        Record("identity.canonicalize", "OK", timer.Elapsed.TotalMilliseconds, bytes.Length, null, null, evaluator);
        return parsed;
    }
    private GeometryAssessment AssessOwned(SourceParse parsed, long? generation = null)
    {
        Bernstein.LastPositiveChord = null;
        var timer = System.Diagnostics.Stopwatch.StartNew(); var result = Geometry.Assess(parsed, new ProofBudget(proofWorkLimit));
        if (Bernstein.LastPositiveChord is { } pc)
        {
            lock (sync)
            {
                if (!closed)
                {
                    if (events.Count == 256) events.Dequeue();
                    events.Enqueue(new(eventSequence++, "geometry.positive_chord", pc.Outcome, timer.Elapsed.TotalMilliseconds,
                        null, null, trace.Value, generation, Evaluator.IdFor(parsed), sources.Count, accepted.Count, "geometry.positive_chord") { PositiveChord = pc });
                }
            }
        }
        Record("geometry.validate", result.Code, timer.Elapsed.TotalMilliseconds, parsed.Source.Length, null, generation, Evaluator.IdFor(parsed));
        return result;
    }
    public byte[] Open(byte[] source, string operationId, bool acceptIdInsertion) => Run("open", () => OpenCore(source, operationId, acceptIdInsertion), source.Length);
    public SessionDraft BeginPointGesture(string draftId, string curve, string vertexId) =>
        Run("begin", () => BeginPointGestureCore(draftId, curve, vertexId));
    public GestureFrame UpdatePointGesture(string draftId, long generation, double spanMeters, double ordinate) =>
        Run("update", () => UpdatePointGestureCore(draftId, generation, spanMeters, ordinate), 2 * sizeof(double), generation);
    /// <summary>Design group-move-node-m §6: several points of one curve move as one rigid gesture. Handles ride with their anchor;
    /// point 1 without the root brings the root. The Desktop's single-point methods above are unchanged.</summary>
    public SessionDraft BeginGroupGesture(string draftId, string curve, IReadOnlyList<string> vertexIds) =>
        Run("begin", () => BeginGestureCore(draftId, curve, vertexIds));
    public GestureFrame UpdateGroupGesture(string draftId, long generation, string grabbedId, double spanMeters, double ordinate) =>
        Run("update", () => UpdateGestureCore(draftId, generation, grabbedId, spanMeters, ordinate), 2 * sizeof(double), generation);
    /// <summary>The typed set-all or move-by of several points on one curve: one atomic edit through the same patch and admission path as a point command.</summary>
    public GroupValueOutcome ApplyGroupValue(string operationId, GroupValueCommand command) =>
        Run("apply", () => ApplyGroupValueCore(operationId, command), editKind: command?.Mode == GroupValueMode.SetTo ? "group-set" : "group-move");
    public PointOutcome ApplyPointCommand(string operationId, PointCommand command) =>
        Run("apply", () => ApplyPointCommandCore(operationId, command), editKind: PointEditKind(command));
    /// <summary>
    /// Commits exactly <paramref name="candidate"/>, the bytes <see cref="Assistant.AssistantEditPlanner"/> computed from the accepted
    /// revision <paramref name="baseAcceptedId"/> (FR-002, G7), as one accepted row: one undo step restores the base bytes. Every refusal
    /// keeps the accepted bytes: <c>AI-BASE-DRIFT</c> when the accepted revision is no longer the base, <c>AI-NO-OP</c> for the base
    /// bytes themselves, and the admission and tip-chord codes every edit meets.
    /// </summary>
    public string CommitAssistantEdit(string operationId, string baseAcceptedId, byte[] candidate) =>
        Run("apply", () => CommitAssistantEditCore(operationId, baseAcceptedId, candidate), candidate?.Length, editKind: "assistant-edit");

    private string CommitAssistantEditCore(string operationId, string baseAcceptedId, byte[] candidate)
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            NativeProject.Uuid(operationId);
            ArgumentNullException.ThrowIfNull(candidate);
            Guard.Require(current is not null && draft is null && recovery is null, "DSL-DRAFT-OWNED");
            Guard.Require(!retiredDraftIds.Contains(operationId) && !operations.ContainsKey(operationId), "DSL-DRAFT-REUSED");
            if (!string.Equals(current, baseAcceptedId, StringComparison.Ordinal))
                throw new ContractError("AI-BASE-DRIFT", "The foil changed after this proposal was made. Nothing changed.");
            byte[] basis = CurrentBytes;
            if (candidate.AsSpan().SequenceEqual(basis))
                throw new ContractError("AI-NO-OP", "The proposal changes nothing. Nothing changed.");
            var next = ParseOwned(candidate);
            retiredDraftIds.Add(operationId);
            draft = new(operationId, current!, 0, "assistant-edit", "", candidate);
            try
            {
                RequireAdmission(next, Key(next, draft));
                string id = Commit(next, operationId, "apply");
                operations.Add(operationId, ("assistant-edit:" + next.SourceHash, id));
                draft = null; recovery = null; InvalidateEnvelopeSize();
                return id;
            }
            catch
            {
                draft = null; retiredDraftIds.Remove(operationId); throw;
            }
        }
    }

    /// <summary>Enables or disables a FoilDSL 4.2 G1 vertical tip tangent on <paramref name="rail"/> (<c>leading</c> or <c>trailing</c>).</summary>
    public TipEditOutcome SetTipTangent(string operationId, string rail, bool vertical) =>
        SetTipTangentCore(operationId, rail, vertical);

    /// <summary>Sets the exact derived planform tip radius on <paramref name="rail"/> (<c>leading</c> or <c>trailing</c>) when its tip tangent is vertical.
    /// Returns a structured refusal carrying <see cref="TipEditOutcome.LimitMeters"/> on <c>DSL-TIP-RADIUS-BOUNDS</c>.</summary>
    public TipEditOutcome SetTipRadius(string operationId, string rail, double targetRadiusMeters) =>
        SetTipRadiusCore(operationId, rail, targetRadiusMeters);

    /// <summary>Sets the FoilDSL 4.2 3D tip closure mode (<c>open</c> or <c>rounded</c>) and optional cap ratio in [0.25, 2.0].</summary>
    public TipEditOutcome SetTipCap(string operationId, string tipMode, double? capRatio = null) =>
        SetTipCapCore(operationId, tipMode, capRatio);

    /// <summary>
    /// Sets the FoilDSL 4.3 corner radius of <paramref name="rail"/> (<c>leading</c> or <c>trailing</c>) in metres: the
    /// tightest radius of that corner's G2 blend, 0 = sharp. One commit, one undo step; the header upgrades to 4.3 when the
    /// clause appears. Refusals keep the accepted bytes: <c>DSL-TIP-CORNER-BOUNDS</c> with <see cref="TipEditOutcome.LimitMeters"/>
    /// = the largest radius that fits (RTIP2-COPY-04/05), <c>DSL-LOCK</c> under Round tip (RTIP2-COPY-06) or on an edge with a
    /// legacy vertical tip tangent (RTIP2-COPY-08), <c>DSL-UNIT</c> for a negative or non-finite radius.
    /// </summary>
    public TipEditOutcome SetTipCornerRadius(string operationId, string rail, double radiusMeters) =>
        SetTipCornersCore(operationId, "corner", rail, (definition, _) => PlanCornerRadius(definition, rail, radiusMeters));

    /// <summary>
    /// Sets the corner shape: <c>sharp</c> removes the clause; <c>radius</c> (Rounded corners) keeps the stored radii, or from
    /// Sharp or Round tip seeds the last non-zero radii in this revision's history (else 12 / 8 mm), each limited to the largest
    /// that fits; <c>round</c> (Round tip) sizes both blends so the flat tip edge is the minimum tip chord, refused with
    /// <c>DSL-TIP-CHORD-MIN</c> when the corner chord is already below it.
    /// </summary>
    public TipEditOutcome SetTipCornerShape(string operationId, string shape) =>
        SetTipCornersCore(operationId, "corner-shape", null, (definition, parent) => PlanCornerShape(definition, shape, parent), shape);
    /// <summary>
    /// What promoting the inspection slice at <paramref name="eta"/> (written <paramref name="etaText"/>, for example <c>35 %</c>) would do.
    /// Adds no row. A domain refusal is in the result (<see cref="PromotionPreview.RefusalCode"/>); an eta outside [0, 1] or a draft in the
    /// way throws.
    /// </summary>
    public PromotionPreview PreviewPromote(double eta, string etaText) => Run("preview-promote", () => PlanPromote(eta, etaText).Preview);
    /// <summary>
    /// Promotes the slice: one new profile block, one assignment, one accepted row (one undo step). R0 and R1 are exact and take one press;
    /// an R2 promotion is refused with <c>STATION-INEXACT</c> unless <paramref name="approximate"/> is true and the measured change is at
    /// most 10 micrometres at the local chord (Ruling 252). Thickness is kept: the t/c record is byte for byte unchanged.
    /// </summary>
    public PromotionOutcome AddStation(string operationId, double eta, string etaText, bool approximate) =>
        Run("add-station", () => AddStationCore(operationId, eta, etaText, approximate));
    /// <summary>The change removing interior station <paramref name="index"/> would make; adds no row.</summary>
    public RemovalPreview PreviewRemove(int index) => Run("preview-remove", () => PlanRemove(index).Preview);
    /// <summary>Removes an interior station and re-blends the gap; refused with <c>STATION-REMOVE-ACCEPTANCE</c> above 10 micrometres.</summary>
    public RemovalOutcome RemoveStation(string operationId, int index) => Run("remove-station", () => RemoveStationCore(operationId, index));
    /// <summary>What matching interior station <paramref name="index"/> to the blend of its neighbours changes now, and what a later Remove would still change; adds no row.</summary>
    public MatchPreview PreviewMatchBlend(int index) => Run("preview-match-blend", () => PlanMatch(index).Preview);
    /// <summary>
    /// Replaces an interior station's profile with the rule-A blend of its neighbours' at its eta (one accepted row, one undo step). Ungated: the change
    /// is a deliberate edit shown in the preview; a later Remove keeps its own 10 micrometre limit.
    /// </summary>
    public MatchOutcome MatchBlend(string operationId, int index) => Run("match-blend", () => MatchBlendCore(operationId, index));
    /// <summary>Seven rebuild previews, counts 4 through 10. Does not certify and does not add a row.</summary>
    public IReadOnlyList<RebuildPreview> PreviewRebuilds(string curve)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        byte[] bytes;
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(PointModel.EditableCurves.Contains(curve), "DSL-TARGET");
            Guard.Require(current is not null && draft is null && recovery is null, "DSL-DRAFT-OWNED");
            bytes = CurrentBytes;
        }
        var parsed = FoilSource.Parse(bytes);
        Guard.Require(parsed.IsParsed && parsed.Definition is not null, "DSL-PATCH");
        var definition = parsed.Definition!;
        var original = definition.Curves[curve];
        bool mirror = definition.Locks.Any(item => item.Kind == "root_mirror" && item.Channel.Text == curve);
        int beforeBreaks = ChannelEdits.CurvatureBreaks(original);
        double beforeTip = ChannelEdits.TipAngleDegrees(original, definition.HalfSpan);
        double beforeArea = WingEstimates.From(bytes, "accepted", 0).AreaSquareMeters;
        var list = new List<RebuildPreview>();
        for (int count = ChannelEdits.Floor; count <= 10; count++)
        {
            try
            {
                var rebuilt = ChannelEdits.Rebuild(original, count, mirror);
                if (rebuilt.Identity)
                {
                    list.Add(new(count, Channels.View(bytes, curve, "Accepted", 0), 0, 0, beforeBreaks, beforeBreaks, 0, null)
                    {
                        AreaBeforeSquareMeters = beforeArea, AreaAfterSquareMeters = beforeArea
                    });
                    continue;
                }
                string? refusal = RailCrossing(definition, curve, rebuilt.Curve);
                var change = ChannelEdits.MaxChange(original, rebuilt.Curve);
                int afterBreaks = ChannelEdits.CurvatureBreaks(rebuilt.Curve);
                double turn = ChannelEdits.TipAngleDegrees(rebuilt.Curve, definition.HalfSpan) - beforeTip;
                byte[] candidate = PrintCurve(definition, curve, rebuilt.Curve);
                var view = Channels.View(candidate, curve, "Accepted", 0);
                double afterArea = WingEstimates.From(candidate, "preview", 0).AreaSquareMeters;
                list.Add(new(count, view, change.Max, change.AtEta, beforeBreaks, afterBreaks, turn, refusal)
                {
                    AreaBeforeSquareMeters = beforeArea, AreaAfterSquareMeters = afterArea
                });
            }
            catch (ContractError error)
            {
                list.Add(new(count, Channels.View(bytes, curve, "Accepted", 0), 0, 0, beforeBreaks, beforeBreaks, 0, error.Reason ?? error.Code)
                {
                    AreaBeforeSquareMeters = beforeArea, AreaAfterSquareMeters = beforeArea
                });
            }
        }
        Record("rebuild.preview", "OK", watch.Elapsed.TotalMilliseconds, bytes.Length, null, null, Evaluator.IdFor(parsed), "rebuild.preview", curveFamily: Channels.Family(curve));
        return list;
    }
    private static string PointEditKind(PointCommand? command) => command switch
    {
        PointCommand.SetTangent => "tangent-kind",
        PointCommand.AddPoint => "point-add",
        PointCommand.RemovePoint => "point-remove",
        PointCommand.RebuildCurve => "curve-rebuild",
        _ => "point-type"
    };
    public ProfileView ProfileAt(int assignmentIndex) => Run("profile", () => ProfileAtCore(assignmentIndex));
    public ScopeImpact DescribeScope(string profile, int assignmentIndex, SectionScope scope) => Run("scope", () => DescribeScopeCore(profile, assignmentIndex, scope));
    public SectionDraftView BeginSectionDraft(string draftId, int assignmentIndex) =>
        Run("section.begin", () => BeginSectionDraftCore(draftId, assignmentIndex), editKind: "section");
    /// <summary>Reads the open section draft, including recovered cursor-zero bytes.</summary>
    public SectionDraftView? CurrentSectionDraft() => Run("section.view", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            if (draft is null || draft.Rail != "section") return null;
            RequireSection(draft.Id);
            return SectionView();
        }
    }, editKind: "section");
    /// <summary>Appends one step at the cursor (dropping any redo tail). Refuses a step that does not parse or pass structure; the draft is then unchanged.</summary>
    public SectionDraftView ApplySectionStep(string draftId, long generation, SectionStep step) =>
        Run("section.step", () => ApplySectionStepCore(draftId, generation, step), generation: generation, editKind: "section", stepKind: SectionStepKind(step));
    /// <summary>
    /// Previews a Replace over the draft's bytes at this generation (m12d §5.3); nothing changes. Emits <c>catalog.preview</c>
    /// with the spacing, points, fit and outcome (§10). Applying it is <see cref="ApplySectionStep"/> with the same generation,
    /// so a stale preview is refused.
    /// </summary>
    public ReplacePreview PreviewReplace(string draftId, long generation, ReplaceSource source, ReplaceScope scope)
    {
        byte[] bytes;
        int assignment;
        SectionScope draftScope;
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            RequireSection(draftId);
            Guard.Require(draft!.Generation == generation, "DSL-CONFLICT");
            var view = SectionView();
            (bytes, assignment, draftScope) = (view.Bytes, view.Assignment, view.Scope);
        }
        var timer = System.Diagnostics.Stopwatch.StartNew();
        ReplacePreview preview;
        try { preview = SectionReplace.Preview(bytes, assignment, draftScope, source, scope); }
        catch (ContractError error)
        {
            Record("catalog.preview", error.Code, timer.Elapsed.TotalMilliseconds, bytes.Length, null, generation, Evaluator.IdFor(bytes), editKind: "section");
            throw;
        }
        lock (sync)
        {
            pendingFitUm = preview.FitResidual * preview.AcceptanceChord * 1e6;
            pendingFitAboveLimit = preview.RefusalCode is not null;
            pendingPointsAfter = preview.PointsPerSurface;
            var (family, rights, refusal) = SectionReplace.Describe(source);
            pendingReplace = new(scope == ReplaceScope.BlendChain ? "chain" : "draft", preview.Stations.Count, preview.FitResidual, preview.Spacing)
            { Family = family, Class = rights, FamilyRefusal = refusal };
        }
        Record("catalog.preview", preview.RefusalCode?.ToLowerInvariant() ?? "ok", timer.Elapsed.TotalMilliseconds, bytes.Length, null, generation,
            Evaluator.IdFor(preview.Bytes ?? bytes), editKind: "section", stepKind: preview.Spacing);
        return preview;
    }
    /// <summary>Moves the cursor back one step; a no-op at cursor 0. Never document undo.</summary>
    public SectionDraftView UndoSectionStep(string draftId) => Run("section.undo", () => MoveSectionCursor(draftId, -1), editKind: "section");
    /// <summary>Moves the cursor forward one step; a no-op at the end.</summary>
    public SectionDraftView RedoSectionStep(string draftId) => Run("section.redo", () => MoveSectionCursor(draftId, 1), editKind: "section");
    /// <summary>The full certificate of the bytes at the cursor. Finish availability comes only from this result.</summary>
    public SessionAssessment AssessSection(string draftId, long generation, CancellationToken cancellation) =>
        Run("section.assess", () => AssessSectionCore(draftId, generation, cancellation), generation: generation, editKind: "section");
    /// <summary>One accepted row for the whole draft. Null when the cursor bytes equal the base bytes, which acts as Cancel.</summary>
    public string? FinishSection(string operationId, SessionAssessment assessment) =>
        Run("apply", () => FinishSectionCore(operationId, assessment), generation: assessment.Key?.Generation, editKind: "section");
    public SessionAssessment Validate(string draftId, long generation, CancellationToken cancellation = default) => Run("validate", () => ValidateCore(draftId, generation, cancellation), generation: generation);
    public SessionPreview Preview(string draftId, long generation, double eta, double x, bool upper, bool port = false) => Run("geometry.preview", () =>
    {
        var assessment = ValidateCore(draftId, generation, default);
        Guard.Require(assessment.Status == GeometryStatus.Certified && assessment.Certificate is not null && assessment.Key is not null, "DSL-NOT-ASSESSED");
        var point = Geometry.PointAt(assessment.Certificate!, eta, x, upper, port);
        lock (sync) Guard.Require(!closed && draft?.Id == draftId && draft.Generation == generation, "DSL-CONFLICT");
        return new SessionPreview(assessment.Key!, point, assessment.Certificate!.PlacementWidthUpper);
    }, 2 * sizeof(double), generation);
    public string Apply(string operationId, SessionAssessment assessment) => Run("apply", () => ApplyCore(operationId, assessment), generation: assessment.Key?.Generation);
    public string ApplyDimension(string operationId, DimensionCommand command) =>
        Run("apply", () => ApplyDimensionCore(operationId, command), editKind: "dimension");
    public DimensionOutcome ApplyChord(string operationId, DimensionCommand command) =>
        Run("apply", () => ApplyChordCore(operationId, command), editKind: "dimension");
    public void Cancel(string draftId) => Run("cancel", () => { CancelCore(draftId); return true; });
    public string Undo(string operationId) => Run("undo", () => UndoCore(operationId));
    public string Redo(string operationId) => Run("redo", () => RedoCore(operationId));
    public SessionView Snapshot() => Run("snapshot", SnapshotCore);
    /// <summary>
    /// The current accepted revision's id, read without the lock and without a session event: a commit on any thread changes it
    /// before the commit returns, so a cache keyed by it misses once the session moves (track W).
    /// </summary>
    public string? CurrentAcceptedId => Volatile.Read(ref current);
    public RecoveryRow CaptureRecovery() => Run("capture-recovery", CaptureRecoveryCore);
    public void ResumeRecovery() => Run("resume-recovery", () => { ResumeRecoveryCore(); return true; });
    public void DiscardRecovery() => Run("discard-recovery", () => { DiscardRecoveryCore(); return true; });
    public Envelope Envelope() => Run("envelope", EnvelopeCore);
    public byte[] SaveImage() => Run("capture-save", SaveImageCore);
    public void AcknowledgeSaved(byte[] image) => Run("acknowledge-save", () => { AcknowledgeSavedCore(image); return true; }, image.Length);
    public void Reopen(byte[] image) => Run("reopen", () => { ReopenCore(image); return true; }, image.Length);
    private readonly int envelopeCap;
    private readonly long? proofWorkLimit;
    public AuthoringSession(int envelopeCap = NativeProject.MaxBytes)
    {
        Guard.Require(envelopeCap > 0 && envelopeCap <= NativeProject.MaxBytes, "DOC-SIZE");
        this.envelopeCap = envelopeCap;
    }
    private AuthoringSession(long proofWorkLimit) : this() => this.proofWorkLimit = proofWorkLimit;
    // Test seam only: every geometry assessment in this session runs under the given work limit
    // (bit-work units, at most ProofBudget.DefaultWorkLimit), so a budget refusal (GEOMETRY-BUDGET)
    // is reproduced without a pathological source. No public member exposes this.
    internal static AuthoringSession WithProofWorkLimit(long workLimit)
    {
        Guard.Require(workLimit >= 0 && workLimit <= ProofBudget.DefaultWorkLimit, "DSL-RANGE");
        return new AuthoringSession(workLimit);
    }
    readonly object sync = new();
    readonly Guid authorityId = Guid.NewGuid();
    int validating;
    readonly List<SourceRow> sources = [];
    readonly List<DesignRow> designs = [];
    readonly List<AcceptedRow> accepted = [];
    readonly List<CursorRow> cursors = [];
    readonly Stack<string> redo = [];
    readonly Dictionary<string, (string Payload, string Result)> operations = [];
    readonly HashSet<string> retiredDraftIds = [];
    readonly HashSet<string> capturedSaveHashes = [];
    SessionDraft? draft;
    double? pendingFitUm, pendingDeviationUm, pendingShiftUm, pendingDeviationInUnit;
    int? pendingPointsBefore, pendingPointsAfter;
    ReplaceEvent? pendingReplace;
    bool? pendingFitAboveLimit;
    RecoveryRow? recovery;
    ImportReport? activeImportReport;
    string? current;
    string projectId = Guid.NewGuid().ToString("D");
    public string ProjectId { get { lock (sync) { Guard.Require(!closed, "DOC-CLOSED"); return projectId; } } }
    public string? TryReadProjectId() { lock (sync) return closed ? null : projectId; }
    string? savedImageHash;
    string? winglessImageHash;
    // Cached encoded byte length of EnvelopeCore() under sync; null whenever any envelope field mutates.
    int? encodedEnvelopeBytes;
    private void InvalidateEnvelopeSize()
    {
        encodedEnvelopeBytes = null;
        winglessImageHash = null;
    }

    /// <summary>True when a Studio session record is attached to this session (with or without an accepted wing).</summary>
    public bool HasStudioSession
    {
        get
        {
            lock (sync)
            {
                Guard.Require(!closed, "DOC-CLOSED");
                return studioSession is not null;
            }
        }
    }

    /// <summary>True when this session has no accepted wing yet, holds a Studio session, and differs from the last saved image.</summary>
    public bool IsWinglessDirty()
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            if (current is not null || studioSession is null) return false;
            winglessImageHash ??= Identity.Sha256(NativeProject.Encode(EnvelopeCore()));
            return savedImageHash != winglessImageHash;
        }
    }

    /// <summary>Seeds the initial wing into a project while retaining its existing <c>ProjectId</c> and <c>StudioSessionRecord</c>.</summary>
    public byte[] OpenIntoExistingProject(byte[] source, string operationId, bool acceptIdInsertion, string existingProjectId, StudioSessionRecord? existingStudio) =>
        Run("open", () =>
        {
            lock (sync)
            {
                Guard.Require(!closed && current is null, "DOC-SESSION-NOT-EMPTY");
                NativeProject.Uuid(existingProjectId);
                projectId = existingProjectId;
                byte[] res = OpenCore(source, operationId, acceptIdInsertion);
                if (current is not null && existingStudio is not null)
                {
                    StudioRecords.CheckStore(existingStudio, AcceptedExists, AcceptedSurfaceHash);
                    int bytes = PreflightWithPinReport("record-studio-session",
                        EnvelopeCore() with
                        {
                            Format = RunRecord.Format(runs.Count, experiments.Count, HasSetup, HasCfd, HasNotebook, HasOptimizations, hasStudio: true),
                            Studio = existingStudio
                        });
                    studioSession = existingStudio;
                    encodedEnvelopeBytes = bytes;
                    winglessImageHash = null;
                }
                return res;
            }
        }, source?.Length ?? 0);
    public static string[] Chunks(byte[] bytes) => Enumerable.Range(0, (bytes.Length + 2303) / 2304).Select(i => Convert.ToBase64String(bytes.Skip(i * 2304).Take(2304).ToArray())).ToArray();
    static byte[] Decode(string[] chunks) => chunks.SelectMany(Convert.FromBase64String).ToArray();
    AcceptedRow Current => accepted.Single(a => a.Id == current);
    byte[] CurrentBytes => Decode(sources.Single(s => s.Id == Current.SourceId).Utf8Base64Chunks);
    SessionBinding Key(SourceParse p, SessionDraft d) => new(p.SourceHash, d.Base, d.Id, d.Generation, Evaluator.IdFor(p), p.SurfaceHash!, d.Rail, d.VertexId);
    // Admits a document into the session. `toleratesBudget` is for re-certifying a revision
    // that is already stored (reopen, undo/redo): a proof that merely ran out of its
    // cooperative work limit must not refuse the whole session — the revision is simply
    // carried in as NotAssessed / GEOMETRY-BUDGET (readable via InspectAccepted/Snapshot),
    // never thrown and never labelled Certified. Every other refusal (integrity, reference,
    // format) still refuses exactly as before. First admission of a brand-new source (Open)
    // does not tolerate this, since that revision is not yet a stored one to fall back to.
    void RequireAdmission(SourceParse p, SessionBinding key, bool toleratesBudget = false)
    {
        var assessment = AssessOwned(p);
        if (toleratesBudget && assessment.Status == GeometryStatus.NotAssessed && assessment.Code == "GEOMETRY-BUDGET") return;
        RequireCertified(key, assessment);
    }
    // The admission test on an assessment already in hand (Add station assesses once, to map its refusal codes, and commits on that result).
    void RequireCertified(SessionBinding key, GeometryAssessment assessment)
    {
        Guard.Require(assessment.Status == GeometryStatus.Certified && assessment.Certificate is not null &&
            assessment.Certificate.SourceHash == key.SourceHash && assessment.Certificate.SurfaceHash == key.SurfaceHash, "DSL-NOT-ASSESSED");
    }
    bool Retry(string op, string payload, out string result)
    {
        NativeProject.Uuid(op);
        if (operations.TryGetValue(op, out var prior)) { Guard.Require(prior.Payload == payload, "DOC-OPERATION-CONFLICT"); result = prior.Result; return true; }
        result = ""; return false;
    }

    // Persisted members only. curve is the B1b slot; chords pass the empty slot.
    internal static string Fingerprint(EditReceipt receipt, string? parentId, string sourceId, string curve = "") =>
        string.Join('\u001f', "dimension", receipt.Rail, curve, receipt.VertexId, receipt.Rule ?? "", parentId ?? "", sourceId);
    private byte[] OpenCore(byte[] source, string operationId, bool acceptIdInsertion)
    {
        lock (sync) { Guard.Require(!closed, "DOC-CLOSED");
            var p = ParseOwned(source);
            byte[] candidate = FoilSource.MaterializeIds(p);
            if (!candidate.SequenceEqual(source) && !acceptIdInsertion) return candidate;
            p = ParseOwned(candidate);
            if (Retry(operationId, "open:" + p.SourceHash, out _)) return candidate;
            Guard.Require(current is null, "DOC-SESSION-NOT-EMPTY");
            var key = new SessionBinding(p.SourceHash, "", "", 0, Evaluator.IdFor(p), p.SurfaceHash!, "", "");
            RequireAdmission(p, key);
            string id = Commit(p, operationId, "open"); operations.Add(operationId, ("open:" + p.SourceHash, id)); return candidate;
        }
    }
    // Ruling 93: every accepted edit passes Commit, so the minimum tip chord is enforced here and nowhere else. Open is
    // exempt (a file under the minimum still opens); an edit is admitted when it meets the minimum or is no worse than
    // the revision it edits (TipChord.Admits).
    void RequireTipChord(SourceParse p)
    {
        if (current is null || p.Definition is not { Kind: "foil" } next) return;
        var before = FoilSource.Parse(CurrentBytes).Definition; // not ParseOwned: its telemetry would consume the pending curve family
        if (before is not { Kind: "foil" }) return;
        double newRoot = RootChordMeters(next), newTip = TipChordMeters(next);
        double oldTip = TipChordOrNaN(before), oldRoot = RootChordMeters(before);
        if (TipChord.Admits(oldTip, oldRoot, newTip, newRoot)) return;
        // Ruling 96: an edit that left the tip alone and raised the root is the root's refusal, led by the root.
        // The root caused it when the same edit with the root left where it was is admitted.
        bool rootCaused = TipChord.Admits(oldTip, oldRoot, newTip, oldRoot);
        throw new ContractError(TipChord.RefusalCode, rootCaused ? TipChord.RootRefusalReason(newTip, oldRoot) : TipChord.TypedRefusalReason(newRoot));
    }

    // Ruling 93 reads the flat tip edge (spec rounded-wing-tips A5.1): the corner chord less both corner blends, which is
    // the corner chord itself when both corners are sharp. A stored radius that no longer fits its edge is refused with
    // the largest that fits (RTIP2-COPY-05); a round tip whose corner chord is under the minimum reads as its corner chord,
    // so the edit gets the tip-chord refusal.
    internal static double TipChordMeters(Definition definition)
    {
        if (definition.Kind != "foil" || definition.Corners.IsSharp) return WingEstimates.Chord(definition, 1);
        double rLe = definition.Corners.Leading, rTe = definition.Corners.Trailing;
        if (definition.Corners.Round)
        {
            try { rLe = rTe = TipCornerMath.RoundRadiusMeters(definition); }
            catch (ContractError error) when (error.Code == TipChord.RefusalCode) { return TipCornerMath.CornerChordMeters(definition); }
        }
        if (TipCornerMath.FlatFor(definition, rLe, rTe) is { } flat) return flat;
        string rail = rLe > 0 && TipCornerMath.Blend(definition, "leading", rLe) is null ? "leading" : "trailing";
        double radius = rail == "leading" ? rLe : rTe;
        throw new ContractError(TipCornerMath.BoundsCode, CornerRefusalReason(radius, TipCornerMath.MaxRadiusMeters(definition, rail), offEdge: true, definition));
    }

    // The revision being edited: a stored corner that does not fit is no prior constraint (TipChord.Admits takes NaN so).
    private static double TipChordOrNaN(Definition definition)
    {
        try { return TipChordMeters(definition); }
        catch (ContractError error) when (error.Code == TipCornerMath.BoundsCode) { return double.NaN; }
    }

    // Corners never change the root, so a rounded wing reads its authored root chord without building the blends.
    private static double RootChordMeters(Definition definition) =>
        definition.Kind != "foil" || definition.Corners.IsSharp ? WingEstimates.Chord(definition, 0) : TipCornerMath.RootChordMeters(definition);

    /// <summary>RTIP2-COPY-04 (the flat runs out) or RTIP2-COPY-05 (the blend leaves the edge), 0.01 mm everywhere. With no
    /// radius that fits at all, the tip-chord copy (the corner chord is already at the minimum).</summary>
    private static string CornerRefusalReason(double radius, double largest, bool offEdge, Definition definition)
    {
        if (!(largest > 0)) return TipChord.RefusalReason(TipCornerMath.RootChordMeters(definition));
        double min = TipChord.MinimumMeters(TipCornerMath.RootChordMeters(definition));
        return offEdge
            ? string.Create(CultureInfo.InvariantCulture, $"A {radius * 1e3:0.00} mm radius needs more of the edge than its last control point allows. Largest that fits: {largest * 1e3:0.00} mm.")
            : string.Create(CultureInfo.InvariantCulture, $"A {radius * 1e3:0.00} mm radius leaves less than {min * 1e3:0.00} mm of flat tip edge (the minimum tip chord). Largest that fits: {largest * 1e3:0.00} mm.");
    }

    string Commit(SourceParse p, string op, string reason)
    {
        NativeProject.Uuid(op);
        if (reason != "open") RequireTipChord(p);
        string? parent = current; string? priorDesign = current is null ? null : Current.DesignId;
        string design = priorDesign is not null && designs.Single(d => d.Id == priorDesign).SurfaceHash! == p.SurfaceHash! ? priorDesign : Guid.NewGuid().ToString("D");
        var nextDesigns = designs.ToList(); var nextSources = sources.ToList();
        if (!nextDesigns.Any(d => d.Id == design)) nextDesigns.Add(new(design, priorDesign, p.SurfaceHash!, Evaluator.IdFor(p)));
        if (!nextSources.Any(s => s.Id == p.SourceHash)) nextSources.Add(new(p.SourceHash, Chunks(p.Source)));
        string id = Guid.NewGuid().ToString("D");
        var row = new AcceptedRow(id, parent, p.SourceHash, design, op, draft is null ? null : new(draft.Id, draft.Generation, draft.Rail, draft.VertexId, draft.Intent, draft.Rule, draft.Curve));
        var cursor = new CursorRow(cursors.Count, id, reason, op);
        var prospective = new Envelope(RunRecord.Format(runs.Count, experiments.Count, HasSetup, HasCfd, HasNotebook, HasOptimizations, HasStudio), projectId, nextSources.ToArray(), nextDesigns.ToArray(), [.. accepted, row], [.. cursors, cursor], null) { Analysis = AnalysisCore(), Experiments = ExperimentsOrNull(), Setup = SetupOrNull(), Cfd = CfdOrNull(), Notebook = NotebookOrNull(), Optimizations = OptimizationsOrNull(), Studio = StudioOrNull() };
        NativeProject.Preflight(prospective, envelopeCap);
        designs.Clear(); designs.AddRange(nextDesigns); sources.Clear(); sources.AddRange(nextSources);
        accepted.Add(row); current = id; cursors.Add(cursor); redo.Clear(); InvalidateEnvelopeSize(); return id;
    }
    private string? gestureDraftId;
    private int gestureFrames;
    private long gestureStarted;
    /// <summary>The vertex ids a gesture moves together (the one grabbed id for a point gesture, the selection plus a seeded root for a group).</summary>
    private string[] gestureMembers = [];
    /// <summary>Rulings 285/288: the corner guard of the gesture it was read for (it depends only on the press), so a frame costs one blend.</summary>
    private (string DraftId, CornerGuard? Guard)? gestureCorner;
    /// <summary>Ruling 290: the corner-held frame of the gesture and the draft generation it wrote; cleared by any frame that is not corner-held.</summary>
    private (long Generation, (Dictionary<int, (double Eta, double Aft)> Moved, bool Clamped, GestureLimit? Limit) Frame)? gestureHold;
    private SessionDraft BeginPointGestureCore(string draftId, string curve, string vertexId) => BeginGestureCore(draftId, curve, [vertexId]);

    /// <summary>Design group-move-node-m §6. The group is the one-member case widened: same draft, same admission.</summary>
    private SessionDraft BeginGestureCore(string draftId, string curve, IReadOnlyList<string> vertexIds)
    {
        lock (sync)
        {
            NativeProject.Uuid(draftId);
            Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(current is not null && draft is null && recovery is null, "DSL-DRAFT-OWNED");
            Guard.Require(!retiredDraftIds.Contains(draftId), "DSL-DRAFT-REUSED");
            Guard.Require(PointModel.EditableCurves.Contains(curve), "DSL-TARGET");
            Guard.Require(vertexIds is { Count: > 0 }, "DSL-TARGET");
            var parsed = ParseOwned(CurrentBytes);
            var rail = parsed.Definition!.Curves[curve];
            var members = vertexIds.Distinct().ToList();
            Guard.Require(members.All(id => Array.IndexOf(rail.Ids, id) >= 0), "DSL-TARGET");
            var points = Channels.View(CurrentBytes, curve, "Accepted", 0).Points;
            bool group = members.Count > 1;
            if (group)
            {
                foreach (string id in members)
                {
                    var point = points[Array.IndexOf(rail.Ids, id)];
                    if (point.Role == PointRole.AnchorHandle && !members.Contains(point.AnchorId!))
                        throw new ContractError("DSL-GROUP-HANDLE", $"{id} is a handle without its anchor.");
                }
                // Finding 5 (Ruling 111): point 1 without the root brings the root along, like a handle with its anchor.
                if (members.Contains(rail.Ids[1]) && !members.Contains(rail.Ids[0]) && points[1].Locks.Contains("root_mirror"))
                    members.Insert(0, rail.Ids[0]);
            }
            foreach (string id in members)
            {
                if (points[Array.IndexOf(rail.Ids, id)].Freedom != PointFreedom.Fixed) continue;
                throw group ? new ContractError("DSL-LOCK", $"{id} is locked.") : new ContractError("DSL-LOCK");
            }
            RequireAdmission(parsed, new(parsed.SourceHash, current!, draftId, 0, Evaluator.IdFor(parsed), parsed.SurfaceHash!, curve, vertexIds[0]), toleratesBudget: false);
            retiredDraftIds.Add(draftId);
            draft = new(draftId, current!, 0, curve, vertexIds[0], CurrentBytes);
            gestureMembers = [.. members];
            gestureDraftId = draftId; gestureFrames = 0; gestureHold = null; gestureStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            return Copy(draft);
        }
    }

    /// <summary>The spacing rule of the gesture: the shift of the whole moved set that keeps every unselected neighbour one gap away.</summary>
    private static (double Min, double Max) SpacingShift(CurveView rail, IReadOnlyDictionary<int, (double Eta, double Aft)> moved, double halfSpan)
    {
        bool verticalTip = rail.Points.Count >= 4 && rail.Points[^1].Kind == TangentKind.Vertical && rail.Points[^2].Eta == 1.0;
        double shiftMin = double.NegativeInfinity, shiftMax = double.PositiveInfinity;
        foreach (var (index, target) in moved)
        {
            if (index > 0 && !moved.ContainsKey(index - 1) && !(verticalTip && index == rail.Points.Count - 1))
            {
                double gap = Math.Min(0.001 / halfSpan, rail.Points[index].Eta - rail.Points[index - 1].Eta);
                shiftMin = Math.Max(shiftMin, rail.Points[index - 1].Eta + gap - target.Eta);
            }
            if (index + 1 < rail.Points.Count && !moved.ContainsKey(index + 1) && !(verticalTip && index == rail.Points.Count - 2))
            {
                double gap = Math.Min(0.001 / halfSpan, rail.Points[index + 1].Eta - rail.Points[index].Eta);
                shiftMax = Math.Min(shiftMax, rail.Points[index + 1].Eta - gap - target.Eta);
            }
        }
        return (shiftMin, shiftMax);
    }

    /// <summary>The domain rule of a translated set: one delta for every member, so a group never deforms (design §3.4).
    /// A member outside the domain may still move toward it (<see cref="ClampGrowing"/>). The member that binds keeps its own clamped value.</summary>
    private static bool ClampDomainRigid(CurveView rail, Dictionary<int, (double Eta, double Aft)> moved, double lower, double upper)
    {
        int bind = -1; double bindMove = double.PositiveInfinity; bool any = false;
        foreach (var (index, target) in moved)
        {
            double original = rail.Points[index].Ordinate, next = ClampGrowing(original, target.Aft, lower, upper);
            if (next == target.Aft) continue;
            any = true;
            if (Math.Abs(next - original) < bindMove) { bindMove = Math.Abs(next - original); bind = index; }
        }
        if (!any) return false;
        double bound = ClampGrowing(rail.Points[bind].Ordinate, moved[bind].Aft, lower, upper), delta = bound - rail.Points[bind].Ordinate;
        foreach (int index in moved.Keys.ToArray())
            moved[index] = (moved[index].Eta, index == bind ? bound : rail.Points[index].Ordinate + delta);
        return true;
    }

    private GestureFrame UpdatePointGestureCore(string draftId, long generation, double spanMeters, double ordinate) =>
        UpdateGestureCore(draftId, generation, null, spanMeters, ordinate);

    private GestureFrame UpdateGestureCore(string draftId, long generation, string? grabbedId, double spanMeters, double ordinate)
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(draft?.Id == draftId && draft.Generation == generation && gestureDraftId == draftId, "DSL-CONFLICT");
            var rail = Channels.View(BaseBytes(draft!.Base), draft.Rail, "Accepted", 0);
            var pointList = rail.Points.ToList();
            int grabbed = pointList.FindIndex(point => point.Id == (grabbedId ?? draft.VertexId));
            Guard.Require(grabbed >= 0 && gestureMembers.Contains(rail.Points[grabbed].Id), "DSL-TARGET");
            var selected = rail.Points[grabbed];
            int[] members = gestureMembers.Select(id => pointList.FindIndex(point => point.Id == id)).ToArray();
            bool group = members.Length > 1;
            GestureFrame LastFrame()
            {
                var currentPoint = Channels.View(draft.Bytes, draft.Rail, "Draft", draft.Generation).Points[grabbed];
                return new(Copy(draft), currentPoint.SpanMeters, currentPoint.Ordinate, [], true);
            }
            if (!double.IsFinite(spanMeters) || !double.IsFinite(ordinate))
                return LastFrame();
            // DR-GM-5 A: one member's locked axis holds the whole group on that axis. The root's mirror partner rides with the root; vertical TipHandle rides with TipEnd.
            bool verticalTip = rail.Points.Count >= 4 && rail.Points[^1].Kind == TangentKind.Vertical;
            bool Rides(int index) =>
                (group && index == 1 && rail.Points[1].Locks.Contains("root_mirror") && members.Contains(0))
                || (group && verticalTip && index == rail.Points.Count - 2 && members.Contains(rail.Points.Count - 1));
            foreach (int member in members)
            {
                if (Rides(member)) continue;
                var freedom = rail.Points[member].Freedom;
                if (freedom == PointFreedom.Fixed) { spanMeters = selected.SpanMeters; ordinate = selected.Ordinate; }
                else if (freedom == PointFreedom.ValueOnly) spanMeters = selected.SpanMeters;
                else if (freedom == PointFreedom.SpanOnly) ordinate = selected.Ordinate;
            }
            double halfSpan = rail.Points[^1].SpanMeters / rail.Points[^1].Eta;
            double rawEta = (spanMeters - selected.SpanMeters) / halfSpan;
            double rawOrdinate = ordinate - selected.Ordinate;
            double deltaEta = Math.Round(rawEta, 7, MidpointRounding.ToEven);
            double deltaOrdinate = QuantizedOrdinate(draft.Rail, rawOrdinate);
            // Scale overflow (double.MaxValue × the quantum) is the same refusal as a non-finite request.
            if (!double.IsFinite(deltaEta) || !double.IsFinite(deltaOrdinate)) return LastFrame();
            bool handleAlone = !group && selected.Role == PointRole.AnchorHandle;
            // Parsed on first use, so a frame that resolves to nothing records no parse (as before Ruling 285).
            SourceParse? baseParse = null;
            SourceParse BaseParsed() => baseParse ??= ParseOwned(BaseBytes(draft.Base));
            int tipIndex = rail.Points.Count - 1;
            if (Resolve(deltaEta, deltaOrdinate) is not { } frame) return new(Copy(draft), selected.SpanMeters, selected.Ordinate, [], true);
            // Rulings 285 and 288: the end hold already rebuilt the blends for a frame that moves an end; any other frame on a
            // rounded wing holds here, on the gesture parameter, at the flat minimum or the blend-start limit, whichever binds first.
            bool endChecked = !handleAlone && (frame.Moved.ContainsKey(0) || frame.Moved.ContainsKey(tipIndex));
            bool cornerHeld = false;
            if (!endChecked && GestureCornerGuard() is { } guard && guard.Binding(frame.Moved) is { } binding)
            {
                // Ruling 290: a held drag sticks. While the draft is still the held frame, a frame past the limit keeps it: the
                // same bytes and generation, so the hold neither creeps along a turning pointer ray nor mints a new draft.
                if (gestureHold is { } hold && hold.Generation == generation) { gestureFrames++; return Emit(hold.Frame); }
                if (HoldAtCorner(guard, binding) is not { } held) return new(Copy(draft), selected.SpanMeters, selected.Ordinate, [], true);
                frame = held;
                cornerHeld = true;
            }
            byte[] patched = PatchGesture(BaseParsed(), draft.Rail, frame.Moved);
            draft = draft with { Generation = generation + 1, Bytes = patched };
            gestureHold = cornerHeld ? (draft.Generation, frame) : null;
            gestureFrames++;
            return Emit(frame);

            GestureFrame Emit((Dictionary<int, (double Eta, double Aft)> Moved, bool Clamped, GestureLimit? Limit) emitted)
            {
                var resolved = emitted.Moved[grabbed];
                return new(Copy(draft), resolved.Eta * halfSpan, resolved.Aft, emitted.Moved.Keys.Order().Select(index => rail.Points[index].Id).ToArray(), emitted.Clamped) { Limit = emitted.Limit };
            }

            // Run on the frame that first holds only (Ruling 290: later frames past the limit keep its result).
            // The largest step of the drag's own quanta (1 µm, 1e-7 η) from the press toward this frame that the guard
            // admits, as a frame the drag resolves: both axes scale together, and handles and spacing resolve as in a
            // free frame. The press (step 0) is admitted, so the release never meets either refusal. The hold names the
            // limit that refused the first step past the held one. Steps are capped at 2³² (a 4 km drag) so the search is
            // at most 32 frames.
            // simplify: plain bisection, about 17 blends for an 80 mm drag (12 ms Release, TipCorner_Perf_285); upgrade
            // trigger: a held interior drag drops the plan view under 60 fps, then use a safeguarded secant on the flat.
            CornerGuard? GestureCornerGuard()
            {
                if (gestureCorner is not { } cached || cached.DraftId != draftId) gestureCorner = cached = (draftId, CornerGuard.For(BaseParsed(), draft.Rail));
                return cached.Guard;
            }

            (Dictionary<int, (double Eta, double Aft)> Moved, bool Clamped, GestureLimit? Limit)? HoldAtCorner(CornerGuard guard, GestureLimit binding)
            {
                double steps = Math.Min(4294967296.0, Math.Ceiling(Math.Max(Math.Abs(deltaOrdinate) * 1e6, Math.Abs(deltaEta) * 1e7)));
                double lo = 0, hi = steps;
                var best = Resolve(0, 0);
                while (hi - lo > 1)
                {
                    double mid = Math.Floor((lo + hi) / 2);
                    var trial = Resolve(Math.Round(deltaEta * mid / steps, 7, MidpointRounding.ToEven), QuantizedOrdinate(draft.Rail, deltaOrdinate * mid / steps));
                    var refused = trial is { Limit: null } resolved ? guard.Binding(resolved.Moved) : binding;
                    if (refused is null) { lo = mid; best = trial; }
                    else { hi = mid; binding = refused; }
                }
                return best is { } held ? (held.Moved, true, binding) : null;
            }

            (Dictionary<int, (double Eta, double Aft)> Moved, bool Clamped, GestureLimit? Limit)? Resolve(double deltaEta, double deltaOrdinate)
            {
                var moved = new Dictionary<int, (double Eta, double Aft)>();
                void Add(int index, double eta, double aft) => moved[index] = (eta, aft);
                foreach (int member in members)
                {
                    var point = rail.Points[member];
                    // A handle rides with its anchor's delta and is never seeded twice (finding 4).
                    if (group && point.Role == PointRole.AnchorHandle && members.Contains(pointList.FindIndex(p => p.Id == point.AnchorId))) continue;
                    if (Rides(member)) continue;
                    Add(member, point.Eta + deltaEta, point.Ordinate + deltaOrdinate);
                    if (point.Role == PointRole.Anchor)
                    {
                        foreach (int index in new[] { member - 1, member + 1 })
                            Add(index, rail.Points[index].Eta + deltaEta, rail.Points[index].Ordinate + deltaOrdinate);
                    }
                    else if (point.Role == PointRole.RootEnd && point.Locks.Contains("root_mirror"))
                        Add(1, rail.Points[1].Eta, rail.Points[1].Ordinate + deltaOrdinate);
                    else if (point.Role == PointRole.TipEnd && verticalTip)
                        Add(rail.Points.Count - 2, rail.Points[^2].Eta, rail.Points[^2].Ordinate + deltaOrdinate);
                }
                if (handleAlone)
                {
                    int anchor = pointList.FindIndex(point => point.Id == selected.AnchorId);
                    int opposite = 2 * anchor - grabbed;
                    var a = rail.Points[anchor]; var h = moved[grabbed]; var old = rail.Points[opposite];
                    if (a.Kind == TangentKind.Symmetric)
                        Add(opposite, 2 * a.Eta - h.Eta, 2 * a.Ordinate - h.Aft);
                    else if (a.Kind == TangentKind.Smooth)
                    {
                        double ratio = (old.Eta - a.Eta) / (h.Eta - a.Eta);
                        Add(opposite, old.Eta, a.Ordinate + ratio * (h.Aft - a.Ordinate));
                    }
                }
                bool clamped = false;
                // An anchor and its handles translate together. A handle pair instead rotates
                // around a fixed anchor, so clamp the grabbed handle and derive its mate again.
                if (handleAlone)
                {
                    (double Min, double Max) Bounds(int i)
                    {
                        double leftGap = Math.Min(0.001 / halfSpan, rail.Points[i].Eta - rail.Points[i - 1].Eta);
                        double rightGap = Math.Min(0.001 / halfSpan, rail.Points[i + 1].Eta - rail.Points[i].Eta);
                        return (rail.Points[i - 1].Eta + leftGap, rail.Points[i + 1].Eta - rightGap);
                    }
                    var bounds = Bounds(grabbed);
                    int anchor = pointList.FindIndex(point => point.Id == selected.AnchorId);
                    int opposite = 2 * anchor - grabbed;
                    var a = rail.Points[anchor];
                    if (a.Kind == TangentKind.Symmetric)
                    {
                        var other = Bounds(opposite);
                        bounds = (Math.Max(bounds.Min, 2 * a.Eta - other.Max),
                            Math.Min(bounds.Max, 2 * a.Eta - other.Min));
                    }
                    if (bounds.Min > bounds.Max)
                        return null;
                    double eta = Math.Clamp(moved[grabbed].Eta, bounds.Min, bounds.Max);
                    clamped = eta != moved[grabbed].Eta;
                    moved[grabbed] = (eta, moved[grabbed].Aft);
                    if (a.Kind == TangentKind.Symmetric)
                        moved[opposite] = (2 * a.Eta - eta, 2 * a.Ordinate - moved[grabbed].Aft);
                    else if (a.Kind == TangentKind.Smooth)
                    {
                        double slope = (moved[grabbed].Aft - a.Ordinate) / (eta - a.Eta);
                        moved[opposite] = (rail.Points[opposite].Eta,
                            a.Ordinate + slope * (rail.Points[opposite].Eta - a.Eta));
                    }
                }
                else
                {
                    var (shiftMin, shiftMax) = SpacingShift(rail, moved, halfSpan);
                    if (shiftMin > shiftMax) return null;
                    double shift = Math.Clamp(0, shiftMin, shiftMax);
                    if (shift != 0) clamped = true;
                    foreach (int index in moved.Keys.ToArray()) moved[index] = (moved[index].Eta + shift, moved[index].Aft);
                }
                if (!group && verticalTip && selected.Role == PointRole.TipHandle && moved.ContainsKey(grabbed))
                {
                    double tipOrd = rail.Points[^1].Ordinate;
                    double aft = moved[grabbed].Aft;
                    if (draft.Rail == "leading" && aft > tipOrd - 1e-4)
                    {
                        moved[grabbed] = (1.0, tipOrd - 1e-4);
                        clamped = true;
                    }
                    else if (draft.Rail == "trailing" && aft < tipOrd + 1e-4)
                    {
                        moved[grabbed] = (1.0, tipOrd + 1e-4);
                        clamped = true;
                    }
                }
                var unit = Channels.Unit(draft.Rail);
                if (unit.DomainLower is double lower && unit.DomainUpper is double upper)
                {
                    if (handleAlone)
                    {
                        foreach (int index in moved.Keys.ToArray())
                        {
                            double next = ClampGrowing(rail.Points[index].Ordinate, moved[index].Aft, lower, upper);
                            if (next != moved[index].Aft) clamped = true;
                            moved[index] = (moved[index].Eta, next);
                        }
                    }
                    else if (ClampDomainRigid(rail, moved, lower, upper)) clamped = true;
                }
                GestureLimit? limit = null;
                if (!handleAlone && (moved.ContainsKey(0) || moved.ContainsKey(tipIndex)) &&
                    HoldAtChordLimit(BaseParsed(), draft.Rail, rail, moved.Keys.ToArray(), moved.ContainsKey(0) ? moved[0].Aft - rail.Points[0].Ordinate : moved[tipIndex].Aft - rail.Points[tipIndex].Ordinate) is var (held, hold))
                {
                    limit = hold; clamped = true;
                    int end = moved.ContainsKey(tipIndex) ? tipIndex : 0;
                    double endHeld = rail.Points[end].Ordinate + held, effective = endHeld - rail.Points[end].Ordinate;
                    foreach (int index in moved.Keys.ToArray())
                        moved[index] = (moved[index].Eta, index == 0 || index == tipIndex ? rail.Points[index].Ordinate + held : rail.Points[index].Ordinate + effective);
                }
                return (moved, clamped, limit);
            }
        }
    }

    /// <summary>
    /// Ruling 96: a planform end vertex (root or tip of the leading or trailing rail) holds where <see cref="TipChord.Admits"/>
    /// stops admitting it, so the drag and the release check cannot disagree. Only the two end ordinates set the root and tip
    /// chord (a clamped B-spline interpolates its ends), so on a sharp wing interior vertices and handles never limit. The search steps the
    /// drag's own 1 µm quantum from the end vertex at press, so the held frame is a point a free drag could have reached.
    /// A group holds as one body: the delta of every moved end is searched together (design group-move-node-m §3.4).
    /// Returns the held ordinate delta of the end vertices.
    /// With a rounded tip corner the tip chord is the flat tip edge, which every moved point of the rail shapes (the blends
    /// follow the edge), so each step rebuilds the blends on the moved rail and the hold reads RTIP2-COPY-11. The radii
    /// never change (US-RT2). A typed group move of interior points only is searched the same way (Ruling 285); a drag of
    /// them holds through <see cref="CornerGuard"/> instead, because a drag frame can move along the span too.
    /// simplify: when both ends of one rail move, the limit kind reports the tip's; upgrade trigger: the Desktop needs both.
    /// </summary>
    private static (double Delta, GestureLimit Limit)? HoldAtChordLimit(SourceParse baseParsed, string railName, CurveView rail, IReadOnlyCollection<int> movedIndices, double proposedDelta)
    {
        // A closing tip is never held by a session (Open refuses it: Geometry_TipPoint_UnsupportedAndNeverAdmitted), so
        // neither end is limited for a non-open tip; the release check stays the backstop with its existing text.
        if (railName is not ("leading" or "trailing") || baseParsed.Definition is not { Kind: "foil", Tip: "open" or "rounded" } definition) return null;
        bool rootIn = movedIndices.Contains(0), tipIn = movedIndices.Contains(rail.Points.Count - 1), corners = !definition.Corners.IsSharp;
        double fromRoot = rail.Points[0].Ordinate, fromTip = rail.Points[^1].Ordinate;
        var other = Channels.View(baseParsed.Source, railName == "leading" ? "trailing" : "leading", "Accepted", 0).Points;
        var leading = railName == "leading" ? rail.Points : other;
        var trailing = railName == "leading" ? other : rail.Points;
        double oldRoot = trailing[0].Ordinate - leading[0].Ordinate, oldTip = corners ? TipChordOrNaN(definition) : trailing[^1].Ordinate - leading[^1].Ordinate;
        double Chord(double aft, double otherAft) => railName == "trailing" ? aft - otherAft : otherAft - aft;
        bool Admitted(double delta) => corners
            ? AdmittedWithCorners(Moved(definition, railName, movedIndices, delta))
            : TipChord.Admits(oldTip, oldRoot,
                tipIn ? Chord(fromTip + delta, other[^1].Ordinate) : oldTip,
                rootIn ? Chord(fromRoot + delta, other[0].Ordinate) : oldRoot);
        bool AdmittedWithCorners(Definition moved)
        {
            try { return TipChord.Admits(oldTip, oldRoot, TipChordMeters(moved), RootChordMeters(moved)); }
            catch (ContractError error) when (error.Code == TipCornerMath.BoundsCode) { return false; }
        }
        static bool BlendLeavesEdge(Definition moved)
        {
            try { _ = TipChordMeters(moved); return false; }
            catch (ContractError error) when (error.Code == TipCornerMath.BoundsCode) { return true; }
        }
        if (Admitted(proposedDelta)) return null;
        double sign = Math.Sign(proposedDelta), lo = 0, hi = Math.Abs(proposedDelta) * 1e6;
        while (hi - lo > 1)
        {
            double mid = Math.Floor((lo + hi) / 2);
            if (Admitted(sign * mid * 1e-6)) lo = mid; else hi = mid;
        }
        double held = lo == 0 ? 0 : sign * lo * 1e-6;
        // Ruling 288: the step past the hold was refused because the moved rail's blend left its edge (RTIP2-COPY-14).
        if (corners && BlendLeavesEdge(Moved(definition, railName, movedIndices, hi == Math.Abs(proposedDelta) * 1e6 ? proposedDelta : sign * hi * 1e-6)))
            return (held, new(GestureLimitKind.BlendStart, definition.Corners.For(railName), oldRoot) { Rail = railName });
        if (rootIn && !tipIn) return (held, new(GestureLimitKind.RootMaximum, TipChord.MaximumRootMeters(oldTip, oldRoot), oldTip));
        return (held, TipChord.Meets(oldTip, oldRoot)
            ? new(GestureLimitKind.TipMinimum, TipChord.MinimumMeters(oldRoot), oldRoot) { FlatTipEdge = corners }
            : new(GestureLimitKind.TipAlreadyUnder, oldTip, oldRoot));
    }

    /// <summary>The definition with the given points of one rail moved chordwise by <paramref name="delta"/> metres, as the
    /// gesture patch would write them (curve indices; the chordwise coordinate of a rail point is metres).</summary>
    private static Definition Moved(Definition definition, string railName, IReadOnlyCollection<int> movedIndices, double delta)
    {
        var curve = definition.Curves[railName];
        var points = curve.Points.Select(point => (double[])point.Clone()).ToArray();
        foreach (int index in movedIndices) points[index][1] += delta;
        return definition with { Curves = new Dictionary<string, Curve>(definition.Curves, StringComparer.Ordinal) { [railName] = curve with { Points = points } } };
    }

    /// <summary>
    /// Rulings 285 and 288: the two corner limits of a wing with rounded corners (not Round tip) while one rail's points move.
    /// Every moved point of the rail shapes its blend, because the blend follows the edge. A frame is refused by the blend-start
    /// limit when the moved rail's blend no longer fits its edge (it would start inboard of the last interior control point,
    /// RTIP2-COPY-05 at release), and by the flat minimum when the flat no longer meets it exactly as the release's
    /// effective-outline build reads it (no slack). The other rail's blend end is read once, so a frame costs one blend on
    /// the moved rail. Null (nothing to hold) for a sharp wing, whose tip chord no interior point moves; for Round tip, which
    /// re-derives its radii whenever an edge moves (spec A5.4); and for a stored corner that does not fit or a flat already
    /// under the minimum, which the release check keeps.
    /// </summary>
    private sealed class CornerGuard
    {
        private readonly Definition definition;
        private readonly string railName;
        private readonly double radius, otherEnd;
        private readonly GestureLimit flatLimit, blendLimit;

        private CornerGuard(Definition definition, string railName, double otherEnd, double root)
        {
            this.definition = definition;
            this.railName = railName;
            radius = definition.Corners.For(railName);
            this.otherEnd = otherEnd;
            flatLimit = new(GestureLimitKind.TipMinimum, TipChord.MinimumMeters(root), root) { FlatTipEdge = true };
            blendLimit = new(GestureLimitKind.BlendStart, radius, root) { Rail = railName };
        }

        internal static CornerGuard? For(SourceParse baseParsed, string railName)
        {
            if (railName is not ("leading" or "trailing") || baseParsed.Definition is not { Kind: "foil", Tip: "open" or "rounded" } definition ||
                definition.Corners.IsSharp || definition.Corners.Round) return null;
            string otherName = railName == "leading" ? "trailing" : "leading";
            if (TipCornerMath.EndX(definition, otherName, definition.Corners.For(otherName)) is not { } otherEnd ||
                TipCornerMath.EndX(definition, railName, definition.Corners.For(railName)) is not { } end) return null;
            double root = RootChordMeters(definition);
            if (Flat(railName, end, otherEnd) < TipChord.MinimumMeters(root)) return null;
            return new(definition, railName, otherEnd, root);
        }

        /// <summary>The limit that refuses this frame (RTIP2-COPY-14 blend start, then RTIP2-COPY-11 flat), or null when it is admitted.</summary>
        internal GestureLimit? Binding(IReadOnlyDictionary<int, (double Eta, double Aft)> moved)
        {
            var curve = definition.Curves[railName];
            var points = curve.Points.Select(point => (double[])point.Clone()).ToArray();
            foreach (var (index, value) in moved) { points[index][0] = value.Eta; points[index][1] = value.Aft; }
            var next = definition with { Curves = new Dictionary<string, Curve>(definition.Curves, StringComparer.Ordinal) { [railName] = curve with { Points = points } } };
            if (TipCornerMath.EndX(next, railName, radius) is not { } end) return blendLimit;
            return Flat(railName, end, otherEnd) >= TipChord.MinimumMeters(RootChordMeters(next)) ? null : flatLimit;
        }

        private static double Flat(string railName, double end, double otherEnd) => railName == "leading" ? otherEnd - end : end - otherEnd;
    }

    private static double QuantizedOrdinate(string curve, double delta)
    {
        double scale = curve == "twist" ? 1e5 : curve == "thickness" ? 1e7 : 1e6;
        return Math.Round(delta * scale, 0, MidpointRounding.ToEven) / scale;
    }

    private static double ClampGrowing(double original, double proposed, double lower, double upper)
    {
        if (proposed >= lower && proposed <= upper) return proposed;
        if (original >= lower && original <= upper) return proposed > upper ? upper : lower;
        if (original > upper) return proposed > original ? original : proposed;
        if (original < lower) return proposed < original ? original : proposed;
        return proposed;
    }

    internal static byte[] PatchGesture(SourceParse parsed, string curveName, IReadOnlyDictionary<int, (double Eta, double Aft)> moved)
    {
        var definition = parsed.Definition!; var curve = definition.Curves[curveName];
        string text = FoilSource.Utf8.GetString(parsed.Source);
        var edits = new List<(int Start, int End, string Value)>();
        foreach (var (index, value) in moved)
        {
            edits.Add((curve.Abscissae[index].Start, curve.Abscissae[index].End, FoilSource.ExactDecimal(value.Eta)));
            int scale = curveName is "twist" or "thickness" ? 0 : definition.UnitScale;
            edits.Add((curve.Ordinates[index].Start, curve.Ordinates[index].End, FoilSource.ExactDecimal(value.Aft, scale)));
        }
        foreach (var edit in edits.OrderByDescending(edit => edit.Start)) text = text[..edit.Start] + edit.Value + text[edit.End..];
        byte[] result = FoilSource.Utf8.GetBytes(text);
        var check = FoilSource.Parse(result);
        Guard.Require(check.IsParsed && check.Definition is not null, "DSL-PATCH");
        foreach (var (index, value) in moved)
        {
            var point = check.Definition!.Curves[curveName].Points[index];
            Guard.Require(BitConverter.DoubleToInt64Bits(point[0]) == BitConverter.DoubleToInt64Bits(value.Eta) &&
                BitConverter.DoubleToInt64Bits(point[1]) == BitConverter.DoubleToInt64Bits(value.Aft), "DSL-PATCH");
        }
        return result;
    }
    static SessionDraft Copy(SessionDraft d) => d with { Bytes = d.Bytes.ToArray() };
    private ProfileView ProfileAtCore(int assignmentIndex)
    {
        byte[] bytes;
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(current is not null, "DOC-EMPTY");
            bytes = draft is not null && draft.Profile is not null && draft.Assignment == assignmentIndex ? draft.Bytes.ToArray() : CurrentBytes;
        }
        var parsed = ParseOwned(bytes);
        var definition = parsed.Definition ?? throw new ContractError("DSL-PROFILE-TARGET");
        Guard.Require((uint)assignmentIndex < (uint)definition.Assignments.Length, "DSL-PROFILE-TARGET");
        var profile = definition.Profiles[definition.Assignments[assignmentIndex].Profile];
        string identity = parsed.Authored().Assignments[assignmentIndex].ProfileIdentity;
        return new(profile.Name, identity, Vertices(profile.Upper, "upper", profile.Closure), Vertices(profile.Lower, "lower", profile.Closure),
            Sample(profile.Upper), Sample(profile.Lower), profile.Closure);
    }
    private ScopeImpact DescribeScopeCore(string profile, int assignmentIndex, SectionScope scope)
    {
        byte[] bytes;
        lock (sync) { Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(current is not null, "DOC-EMPTY"); bytes = CurrentBytes; }
        var parsed = ParseOwned(bytes);
        var authored = parsed.Authored();
        Guard.Require(parsed.Definition!.Profiles.Any(item => item.Name == profile), "DSL-PROFILE-TARGET");
        Guard.Require(scope is SectionScope.Shared or SectionScope.Independent && (uint)assignmentIndex < (uint)authored.Assignments.Count &&
            authored.Assignments[assignmentIndex].ProfileName == profile, "DSL-PROFILE-TARGET");
        int[] affected = scope == SectionScope.Independent ? [assignmentIndex] :
            authored.Assignments.Select((item, index) => (item, index)).Where(pair => pair.item.ProfileName == profile).Select(pair => pair.index).ToArray();
        return new(profile, scope, affected, MergeIntervals(authored.Assignments, affected));
    }
    private static ProfileVertex[] Vertices(Curve curve, string side, string closure) => curve.Points.Select((point, index) =>
        new ProfileVertex(side, curve.Ids[index], point[0], point[1], index == 0 || (closure == "closed" && index == curve.Points.Length - 1))).ToArray();
    // Display samples, cosine-spaced at the nose. Validity stays with Geometry.Assess.
    // The optional budget is not charged: this path is not the certificate.
    internal static ProfilePoint[] Sample(Curve curve, ProofBudget? watch = null)
    {
        _ = watch;
        return ProfileEvaluator.Samples(curve, 101);
    }
    private static BlendInterval[] MergeIntervals(IReadOnlyList<AuthoredAssignment> stations, IReadOnlyList<int> affected)
    {
        var raw = new List<BlendInterval>();
        foreach (int index in affected)
        {
            if (index > 0) raw.Add(new(stations[index - 1].Eta, stations[index].Eta, stations[index - 1].SpanMeters, stations[index].SpanMeters));
            if (index + 1 < stations.Count) raw.Add(new(stations[index].Eta, stations[index + 1].Eta, stations[index].SpanMeters, stations[index + 1].SpanMeters));
        }
        raw.Sort((left, right) => left.EtaStart != right.EtaStart ? left.EtaStart.CompareTo(right.EtaStart) : left.EtaEnd.CompareTo(right.EtaEnd));
        var merged = new List<BlendInterval>();
        foreach (var interval in raw)
        {
            if (merged.Count == 0) { merged.Add(interval); continue; }
            var last = merged[^1];
            bool duplicate = interval.EtaStart == last.EtaStart && interval.EtaEnd == last.EtaEnd;
            if (duplicate) continue;
            if (interval.EtaStart < last.EtaEnd)
                merged[^1] = new(last.EtaStart, Math.Max(last.EtaEnd, interval.EtaEnd), last.RootDistanceStartMeters,
                    interval.EtaEnd > last.EtaEnd ? interval.RootDistanceEndMeters : last.RootDistanceEndMeters);
            else merged.Add(interval);
        }
        return merged.ToArray();
    }
    private static Diagnostic ThicknessDiagnostic(SessionDraft capture, string fault) => new(fault, "Geometry", "Error", 0, capture.Bytes.Length, 1, 1, "thickness",
        fault == "DSL-LOCK" ? "A thickness lock contradicts the source-thickness target." : "The thickness fit is singular or its residual exceeds 1e-9.",
        "Keep the current thickness or relax the lock.");
    private SessionAssessment ValidateCore(string draftId, long generation, CancellationToken cancellation = default)
    {
        SessionDraft capture;
        byte[] baseline;
        lock (sync) { Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(draft is not null && draft.Id == draftId && draft.Generation == generation, "DSL-CONFLICT");
            Guard.Require(Interlocked.CompareExchange(ref validating, 1, 0) == 0, "DSL-VALIDATION-BUSY");
            capture = Copy(draft!);
            baseline = CurrentBytes;
        }
        try
        {
            if (cancellation.IsCancellationRequested) return new(authorityId, GeometryStatus.NotAssessed, "DSL-CANCELLED", null, null, DraftBinding(capture), null, importReport: activeImportReport);
            var timer = System.Diagnostics.Stopwatch.StartNew(); var parsed = FoilSource.Parse(capture.Bytes);
            string? parsedEvaluator = parsed.IsParsed ? Evaluator.IdFor(parsed) : null;
            Record("language.parse", parsed.IsParsed ? "OK" : parsed.Diagnostics[0].Code, timer.Elapsed.TotalMilliseconds, capture.Bytes.Length, null, generation, parsedEvaluator);
            if (!parsed.IsParsed) return new(authorityId, parsed.Diagnostics[0].Code == "DSL-LIMIT" ? GeometryStatus.NotAssessed : GeometryStatus.Invalid,
                parsed.Diagnostics[0].Code, null, null, DraftBinding(capture, parsed), parsed.Diagnostics, importReport: activeImportReport);
            timer.Restart(); var key = Key(parsed, capture);
            Record("identity.canonicalize", "OK", timer.Elapsed.TotalMilliseconds, capture.Bytes.Length, null, generation, parsedEvaluator);
            ThicknessFit.View? thickness = capture.Intent == ThicknessIntent.UseSource && capture.Profile is not null
                ? ThicknessFit.Describe(capture.Bytes, capture.Profile, baseline) : null;
            if (thickness?.Fault is string fault)
                return new(authorityId, fault == "DSL-LOCK" ? GeometryStatus.Invalid : GeometryStatus.NotAssessed, fault, key, null,
                    DraftBinding(capture, parsed), [ThicknessDiagnostic(capture, fault)], thickness: thickness.Value.Proposal);
            var result = AssessOwned(parsed, generation);
            if (cancellation.IsCancellationRequested) return new(authorityId, GeometryStatus.NotAssessed, "DSL-CANCELLED", key, null, DraftBinding(capture, parsed), importReport: activeImportReport);
            GeometryStatus status = result.Status; string code = result.Code; string reason = result.Reason;
            var diagnostics = new List<Diagnostic>();
            if (status != GeometryStatus.Certified)
                diagnostics.Add(new(code, "Geometry", "Error", 0, capture.Bytes.Length, 1, 1, capture.Rail, reason, "Revise the authored curves or retain the last accepted revision."));
            return new(authorityId, status, code, key, status == GeometryStatus.Certified ? result.Certificate : null, DraftBinding(capture, parsed), diagnostics, thickness: thickness?.Proposal, importReport: activeImportReport);
        }
        catch (ContractError error)
        { return new(authorityId, error.Code is "DSL-LIMIT" or "DSL-UNSUPPORTED" ? GeometryStatus.NotAssessed : GeometryStatus.Invalid, error.Code, null, null, DraftBinding(capture), importReport: activeImportReport); }
        finally { Interlocked.Exchange(ref validating, 0); }
    }
    private byte[] BaseBytes(string acceptedId)
    {
        var row = accepted.Single(item => item.Id == acceptedId);
        return Decode(sources.Single(item => item.Id == row.SourceId).Utf8Base64Chunks);
    }
    private string ApplyDimensionCore(string operationId, DimensionCommand command)
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(command.Name is "span" or "root-chord" or "tip-chord", "DSL-TARGET");
            Guard.Require(command.Name == "span", "DSL-TARGET");
            if (operations.ContainsKey(operationId))
            {
                var replay = PrepareSpan(operationId, command, true);
                if (Retry(operationId, replay.Payload, out string prior)) return prior;
            }
            NativeProject.Uuid(operationId);
            Guard.Require(current is not null && draft is null && recovery is null, "DSL-DRAFT-OWNED");
            Guard.Require(!retiredDraftIds.Contains(operationId), "DSL-DRAFT-REUSED");
            var fresh = PrepareSpan(operationId, command, false);
            retiredDraftIds.Add(operationId);
            draft = new(operationId, current!, 0, "dimension", command.Name, fresh.Patched);
            try
            {
                var key = Key(fresh.Parsed, draft);
                RequireAdmission(fresh.Parsed, key);
                string id = Commit(fresh.Parsed, operationId, "apply");
                operations.Add(operationId, (fresh.Payload, id));
                draft = null;
                recovery = null;
                InvalidateEnvelopeSize();
                return id;
            }
            catch
            {
                draft = null;
                retiredDraftIds.Remove(operationId);
                throw;
            }
        }
    }

    private DimensionOutcome ApplyChordCore(string operationId, DimensionCommand command)
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(command.Name is "root-chord" or "tip-chord" or "corner-chord", "DSL-TARGET");
            if (operations.ContainsKey(operationId))
            {
                var replay = PrepareChord(operationId, command, true);
                if (Retry(operationId, replay.Payload, out string prior))
                {
                    Remember(replay.Report);
                    return new(prior, replay.Report);
                }
            }
            NativeProject.Uuid(operationId);
            Guard.Require(current is not null && draft is null && recovery is null, "DSL-DRAFT-OWNED");
            Guard.Require(!retiredDraftIds.Contains(operationId), "DSL-DRAFT-REUSED");
            var fresh = PrepareChord(operationId, command, false);
            retiredDraftIds.Add(operationId);
            draft = new(operationId, current!, 0, "dimension", command.Name, fresh.Patched, Rule: fresh.Report.Rule);
            try
            {
                var key = Key(fresh.Parsed, draft);
                RequireAdmission(fresh.Parsed, key);
                string id = Commit(fresh.Parsed, operationId, "apply");
                operations.Add(operationId, (fresh.Payload, id));
                draft = null;
                recovery = null;
                InvalidateEnvelopeSize();
                Remember(fresh.Report);
                return new(id, fresh.Report);
            }
            catch
            {
                draft = null;
                retiredDraftIds.Remove(operationId);
                throw;
            }
        }
    }

    private (string Payload, byte[] Patched, SourceParse Parsed) PrepareSpan(string operationId, DimensionCommand command, bool replay)
    {
        string? parentId;
        byte[] basis;
        if (replay)
        {
            var row = accepted.Single(item => item.OperationId == operationId && item.Edit?.Rail == "dimension");
            parentId = row.Parent;
            basis = BaseBytes(parentId!);
        }
        else
        {
            parentId = current;
            basis = CurrentBytes;
        }
        double spanSi = DecimalSi.Parse(command.Text, -3);
        Guard.Require(spanSi > 0, "DSL-UNIT");
        Guard.Require(spanSi < 1e6, "DSL-EDGES-CROSS");
        byte[] patched = FoilSource.PatchSpan(basis, command.Text);
        var parsed = ParseOwned(patched);
        return (Fingerprint(new EditReceipt(operationId, 0, "dimension", "span"), parentId, parsed.SourceHash), patched, parsed);
    }

    private (string Payload, byte[] Patched, SourceParse Parsed, DimensionReport Report) PrepareChord(string operationId, DimensionCommand command, bool replay)
    {
        string? parentId;
        byte[] basis;
        if (replay)
        {
            var row = accepted.Single(item => item.OperationId == operationId && item.Edit?.Rail == "dimension");
            parentId = row.Parent;
            basis = BaseBytes(parentId!);
        }
        else
        {
            parentId = current;
            basis = CurrentBytes;
        }
        var (report, patched) = ChordDimension.Evaluate(basis, command);
        var parsed = ParseOwned(patched);
        var receipt = new EditReceipt(operationId, 0, "dimension", command.Name, Rule: report.Rule);
        return (Fingerprint(receipt, parentId, parsed.SourceHash), patched, parsed, report);
    }

    private void Remember(DimensionReport report)
    {
        pendingFitUm = report.FitResidualMeters * 1e6;
        pendingDeviationUm = report.DeviationFromLinearMeters * 1e6;
        pendingShiftUm = report.PlanformShiftMeters * 1e6;
        pendingFitAboveLimit = report.FitAboveLimit;
    }
    // Design group-move-node-m §3.6, §3.7: a typed set-all or move-by is atomic. Anything that would break a rule refuses and
    // nothing is applied. Handles ride with their anchor's delta (finding 4); the root mirror partner rides with the root.
    private GroupValueOutcome ApplyGroupValueCore(string operationId, GroupValueCommand command)
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            NativeProject.Uuid(operationId);
            Guard.Require(command is { VertexIds.Count: > 0 } && PointModel.EditableCurves.Contains(command.Curve), "DSL-TARGET");
            Guard.Require(double.IsFinite(command.Amount), "DSL-UNIT");
            Guard.Require(current is not null && draft is null && recovery is null, "DSL-DRAFT-OWNED");
            Guard.Require(!retiredDraftIds.Contains(operationId), "DSL-DRAFT-REUSED");
            if (command.Mode == GroupValueMode.SetTo && command.Axis == GroupValueAxis.Span)
                throw new ContractError("DSL-GROUP-SPAN-SET", "Points can't share a position along the span. Move them by an amount instead.");
            byte[] basis = CurrentBytes;
            var (bytes, firstDelta, ids) = PlanGroupValue(ParseOwned(basis), command);
            var next = ParseOwned(bytes);
            string first = ids[0];
            string payload = Fingerprint(new EditReceipt(operationId, 0, command.Curve, first), current, next.SourceHash);
            pendingMembers = ids.Count;
            if (bytes.AsSpan().SequenceEqual(basis))
            {
                operations.Add(operationId, (payload, current!));
                return new(current!, ids.Count, 0);
            }
            pendingCurveFamily = Channels.Family(command.Curve);
            retiredDraftIds.Add(operationId);
            draft = new(operationId, current!, 0, command.Curve, first, bytes);
            try
            {
                RequireAdmission(next, Key(next, draft));
                string id = Commit(next, operationId, "apply");
                operations.Add(operationId, (payload, id));
                draft = null; recovery = null; InvalidateEnvelopeSize();
                return new(id, ids.Count, firstDelta);
            }
            catch
            {
                draft = null; retiredDraftIds.Remove(operationId); pendingCurveFamily = null; pendingMembers = null; throw;
            }
        }
    }

    /// <summary>
    /// The bytes a typed group value would produce from <paramref name="parsed"/>, with no session state read or written: the same
    /// locks, neighbour, range and chord-limit refusals (as <see cref="ContractError"/>) the session applies. The caller has
    /// already refused a span set-to. The assistant's edit planner composes it (FR-002); the session commits through it.
    /// </summary>
    internal static (byte[] Bytes, double FirstDelta, List<string> Ids) PlanGroupValue(SourceParse parsed, GroupValueCommand command)
    {
        byte[] basis = parsed.Source;
        var rail = Channels.View(basis, command.Curve, "Accepted", 0);
        var pointList = rail.Points.ToList();
        var ids = command.VertexIds.Distinct().ToList();
        var members = ids.Select(id => pointList.FindIndex(point => point.Id == id)).ToList();
        Guard.Require(members.All(index => index >= 0), "DSL-TARGET");
        bool group = members.Count > 1;
        foreach (int member in members)
        {
            var point = rail.Points[member];
            if (group && point.Role == PointRole.AnchorHandle && !members.Contains(pointList.FindIndex(p => p.Id == point.AnchorId)))
                throw new ContractError("DSL-GROUP-HANDLE", $"{point.Id} is a handle without its anchor.");
        }
        bool verticalTip = rail.Points.Count >= 4 && rail.Points[^1].Kind == TangentKind.Vertical;
        if (group && members.Contains(1) && !members.Contains(0) && rail.Points[1].Locks.Contains("root_mirror")) members.Insert(0, 0);
        bool Rides(int index) =>
            (group && index == 1 && rail.Points[1].Locks.Contains("root_mirror") && members.Contains(0))
            || (group && verticalTip && index == rail.Points.Count - 2 && members.Contains(rail.Points.Count - 1));
        bool span = command.Axis == GroupValueAxis.Span;
        foreach (int member in members)
        {
            if (Rides(member)) continue;
            var point = rail.Points[member];
            if (point.Freedom == PointFreedom.Fixed || (span && point.Freedom == PointFreedom.ValueOnly) || (!span && point.Freedom == PointFreedom.SpanOnly))
                throw new ContractError("DSL-LOCK", $"{point.Id} is locked.");
        }
        double halfSpan = rail.Points[^1].SpanMeters / rail.Points[^1].Eta;
        var moved = new Dictionary<int, (double Eta, double Aft)>();
        void Add(int index, double eta, double aft) => moved[index] = (eta, aft);
        double firstDelta = 0;
        foreach (int member in members)
        {
            var point = rail.Points[member];
            if (group && point.Role == PointRole.AnchorHandle && members.Contains(pointList.FindIndex(p => p.Id == point.AnchorId))) continue;
            if (Rides(member)) continue;
            double dEta = span ? Math.Round(command.Amount / halfSpan, 7, MidpointRounding.ToEven) : 0;
            double dOrd = span ? 0 : QuantizedOrdinate(command.Curve, command.Mode == GroupValueMode.SetTo ? command.Amount - point.Ordinate : command.Amount);
            if (member == members[0]) firstDelta = span ? dEta * halfSpan : dOrd;
            Add(member, point.Eta + dEta, point.Ordinate + dOrd);
            if (point.Role == PointRole.Anchor)
            {
                foreach (int index in new[] { member - 1, member + 1 })
                    Add(index, rail.Points[index].Eta + dEta, rail.Points[index].Ordinate + dOrd);
            }
            else if (point.Role == PointRole.RootEnd && point.Locks.Contains("root_mirror"))
                Add(1, rail.Points[1].Eta, rail.Points[1].Ordinate + dOrd);
            else if (point.Role == PointRole.TipEnd && verticalTip)
                Add(rail.Points.Count - 2, rail.Points[^2].Eta, rail.Points[^2].Ordinate + dOrd);
        }
        // An amount carries its unit at the typed precision (Ruling 116 (3), finding 11): a span amount is a length whatever the
        // curve; a value amount is in the channel's own unit (mm, ° or %).
        // A "most they can move" amount is cut, never rounded up, so the figure named is always admitted.
        string Typed(double amount, bool most = false)
        {
            var (shown, unitText) = span || command.Curve is "leading" or "trailing" or "dihedral" ? (amount * 1e3, " mm")
                : command.Curve == "twist" ? (amount, "°") : (amount * 100, " %");
            if (most) shown = Math.Truncate(shown * 100 + 1e-6) / 100;
            return shown.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture).Replace('-', '−') + unitText;   // U+2212, as every read-only number
        }
        if (span)
        {
            var (shiftMin, shiftMax) = SpacingShift(rail, moved, halfSpan);
            double shift = Math.Clamp(0, shiftMin, shiftMax);
            if (shift != 0)
            {
                double wanted = command.Amount / halfSpan, allowed = Math.Round(wanted, 7, MidpointRounding.ToEven) + shift;
                int near = wanted > 0
                    ? moved.Keys.Where(index => index + 1 < rail.Points.Count && !moved.ContainsKey(index + 1)).Max() + 1
                    : moved.Keys.Where(index => index > 0 && !moved.ContainsKey(index - 1)).Min() - 1;
                throw new ContractError("DSL-GROUP-NEIGHBOUR",
                    $"Moving these points by {Typed(command.Amount)} would pass point {near + 1}. The most they can move that way is {Typed(Math.Max(0, Math.Abs(allowed * halfSpan) - 2 * halfSpan * 1e-7), most: true)}.");   // less the eta rounding, so the named amount is admitted
            }
        }
        var unit = Channels.Unit(command.Curve);
        if (unit.DomainLower is double lower && unit.DomainUpper is double upper &&
            moved.Where(pair => ClampGrowing(rail.Points[pair.Key].Ordinate, pair.Value.Aft, lower, upper) != pair.Value.Aft)
                .Select(pair => (int?)pair.Key).Min() is int outside)
        {
            // Data, not prose: the Desktop words it (GroupCopy G13, Ruling 119). The range is in the channel's display unit.
            double shownScale = command.Curve == "thickness" ? 100 : 1;
            throw new ContractError("DSL-GROUP-RANGE", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"point={outside + 1};min={lower * shownScale};max={upper * shownScale};unit={unit.DisplayUnit}"));
        }
        int tipIndex = rail.Points.Count - 1;
        if (!span && command.Mode == GroupValueMode.MoveBy && (moved.ContainsKey(0) || moved.ContainsKey(tipIndex) || parsed.Definition is { Corners.IsSharp: false }) &&
            HoldAtChordLimit(parsed, command.Curve, rail, moved.Keys.ToArray(), firstDelta) is var (held, hold))
        {
            string most = Typed(Math.Abs(held), most: true);
            // RTIP2-COPY-15 (proposed, Ruling 288) for the blend start.
            string reason = hold.Kind switch
            {
                GestureLimitKind.RootMaximum => $"Moving these points by {Typed(command.Amount)} would take the root chord above {TipChord.FormatMm(hold.LimitMeters)}. The most they can move that way is {most}.",
                GestureLimitKind.BlendStart => $"Moving these points by {Typed(command.Amount)} would take the {TipChord.EdgeName(hold.Rail)} blend past its last control point. The most they can move that way is {most}.",
                _ => $"Moving these points by {Typed(command.Amount)} would take {(hold.FlatTipEdge ? "the flat tip edge" : "the tip chord")} below {TipChord.FormatMm(hold.LimitMeters)}. The most they can move that way is {most}."
            };
            throw new ContractError(TipChord.RefusalCode, reason);
        }
        return (PatchGesture(parsed, command.Curve, moved), firstDelta, ids);
    }

    private PointOutcome ApplyPointCommandCore(string operationId, PointCommand command)
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            NativeProject.Uuid(operationId);
            Guard.Require(command is not null && PointModel.EditableCurves.Contains(command.Curve), "DSL-TARGET");
            pendingCurveFamily = Channels.Family(command!.Curve);
            string kind = PointEditKind(command);
            bool replay = operations.ContainsKey(operationId);
            Guard.Require(replay || current is not null && draft is null && recovery is null, "DSL-DRAFT-OWNED");
            var priorOperation = replay ? accepted.SingleOrDefault(row => row.OperationId == operationId) : null;
            if (replay && priorOperation?.Edit?.Rail != kind)
                throw new ContractError("DOC-OPERATION-CONFLICT");
            string? parent = replay ? priorOperation!.Parent : current;
            byte[] basis = replay ? BaseBytes(parent!) : CurrentBytes;
            var prior = ParseOwned(basis);
            var oldCurve = prior.Definition!.Curves[command.Curve];
            int index = command is PointCommand.AddPoint or PointCommand.RebuildCurve ? -1 : Array.IndexOf(oldCurve.Ids, command.VertexId);
            if (command is PointCommand.RemovePoint)
            {
                Guard.Require(index >= 0, "DSL-TARGET");
                var refusal = ChannelEdits.RemoveRefusal(Channels.View(basis, command.Curve, "Accepted", 0), command.VertexId);
                if (refusal is not null) throw new ContractError(refusal.Value.Code, refusal.Value.Reason);
            }
            else if (command is not (PointCommand.AddPoint or PointCommand.RebuildCurve))
                Guard.Require(index >= 0, "DSL-TARGET");
            PointPatch patch;
            try { patch = EvaluatePointCommand(prior, command, index, basis); }
            catch (ContractError) when (replay) { throw new ContractError("DOC-OPERATION-CONFLICT"); }
            byte[] bytes = patch.Bytes;
            bool identity = patch.Identity || bytes.AsSpan().SequenceEqual(basis);
            var next = ParseOwned(bytes);
            string vertex = command switch
            {
                PointCommand.AddPoint => patch.SelectId ?? "",
                PointCommand.RebuildCurve => command.Curve,
                _ => command.VertexId
            };
            var receipt = new EditReceipt(operationId, 0, kind, vertex, Curve: command.Curve);
            string payload = Fingerprint(receipt, parent, next.SourceHash, command.Curve);
            int before = oldCurve.Points.Length;
            int after = identity ? before : next.Definition!.Curves[command.Curve].Points.Length;
            double deviation = identity ? 0 : MaxPointDelta(basis, bytes, command.Curve);
            PointOutcome Done(string id) => FinishPoint(kind, id, deviation, before, after, patch);
            if (Retry(operationId, payload, out string existing))
                return Done(existing);
            if (identity)
            {
                operations.Add(operationId, (payload, current!));
                return Done(current!);
            }
            Guard.Require(!retiredDraftIds.Contains(operationId), "DSL-DRAFT-REUSED");
            retiredDraftIds.Add(operationId);
            draft = new(operationId, current!, 0, kind, vertex, bytes, Curve: command.Curve);
            try
            {
                RequireAdmission(next, Key(next, draft));
                string id = Commit(next, operationId, "apply");
                operations.Add(operationId, (payload, id));
                draft = null; recovery = null; InvalidateEnvelopeSize();
                return Done(id);
            }
            catch
            {
                draft = null; retiredDraftIds.Remove(operationId); pendingCurveFamily = null; throw;
            }
        }
    }

    private (string Id, byte[] Bytes) StationBase()
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(current is not null && draft is null && recovery is null, "DSL-DRAFT-OWNED");
            return (current!, CurrentBytes);
        }
    }

    // The press is a preview and then the command on the same slice, and a plan costs seconds (one blended eta is about 30 ms and a plan
    // samples 2 x 258 of them), so the last plan is kept for the accepted revision, slice and command it was made for.
    // simplify: one entry; a second slice or a new revision replaces it. Upgrade trigger: a caller that alternates two slices.
    // The Remove plan has its own slot: the Remove flyout also previews Match, and that plan must not evict the one Apply reuses.
    private (string Revision, string Key, object Plan)? stationMemo, removeMemo;
    /// <summary>The measurement grid of Add and Remove station. Production is 129 eta per interval x 2001 x; a test may set a coarser one before the first plan.</summary>
    internal StationGrid StationGrid { get; set; } = StationGrid.Production;
    /// <summary>Called before each plan that is measured, and not for a stored one; a test counts the plans and slows them.</summary>
    internal Action? StationPlanning { get; set; }

    private T StationPlan<T>(string revision, string key, Func<T> make) where T : class
    {
        bool remove = key.StartsWith("remove\u001f", StringComparison.Ordinal);
        lock (sync) if ((remove ? removeMemo : stationMemo) is { } memo && memo.Revision == revision && memo.Key == key && memo.Plan is T hit) return hit;
        StationPlanning?.Invoke();
        var plan = make();
        lock (sync) { if (remove) removeMemo = (revision, key, plan); else stationMemo = (revision, key, plan); }
        return plan;
    }

    private static string PromoteKey(double eta, string etaText) => "promote\u001f" + BitConverter.DoubleToInt64Bits(eta).ToString(CultureInfo.InvariantCulture) + "\u001f" + etaText;

    // The preview runs off the lock on the accepted bytes it read; the candidate is certified once, by the session's own assessment.
    private PromotionPlan PlanPromote(double eta, string etaText)
    {
        var (id, bytes) = StationBase();
        return StationPlan(id, PromoteKey(eta, etaText), () => StationEdits.Promote(bytes, eta, etaText, parsed => AssessOwned(parsed), StationGrid));
    }

    private RemovalPlan PlanRemove(int index)
    {
        var (id, bytes) = StationBase();
        return StationPlan(id, "remove\u001f" + index.ToString(CultureInfo.InvariantCulture), () => StationEdits.Remove(bytes, index, StationGrid));
    }

    private MatchPlan PlanMatch(int index)
    {
        var (id, bytes) = StationBase();
        return StationPlan(id, "match\u001f" + index.ToString(CultureInfo.InvariantCulture), () => StationEdits.Match(bytes, index, parsed => AssessOwned(parsed), StationGrid));
    }

    private PromotionOutcome AddStationCore(string operationId, double eta, string etaText, bool approximate)
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            NativeProject.Uuid(operationId);
            bool replay = operations.ContainsKey(operationId);
            var prior = replay ? accepted.SingleOrDefault(row => row.OperationId == operationId && row.Edit?.Rail == "station-add") : null;
            if (replay && prior is null) throw new ContractError("DOC-OPERATION-CONFLICT");
            Guard.Require(replay || current is not null && draft is null && recovery is null, "DSL-DRAFT-OWNED");
            string? parent = replay ? prior!.Parent : current;
            PromotionPlan plan;
            try
            {
                plan = replay ? StationEdits.Promote(BaseBytes(parent!), eta, etaText, parsed => AssessOwned(parsed), StationGrid)
                    : StationPlan(current!, PromoteKey(eta, etaText), () => StationEdits.Promote(CurrentBytes, eta, etaText, parsed => AssessOwned(parsed), StationGrid));
            }
            catch (ContractError) when (replay) { throw new ContractError("DOC-OPERATION-CONFLICT"); }
            var report = plan.Preview;
            if (!report.Admitted) throw new ContractError(report.RefusalCode!, report.Reason!);
            if (report.Regime == "R2" && !approximate)
                throw new ContractError("STATION-INEXACT", "Promote needs a preview: the new station would change the loft by " +
                    (report.DeviationMeters * 1e6).ToString("F1", CultureInfo.InvariantCulture) + " µm (" + report.DeviationRelative.ToString("E2", CultureInfo.InvariantCulture) +
                    " of chord) at eta " + report.AtEta.ToString("F4", CultureInfo.InvariantCulture) + ", so it is an approximate promotion. Nothing changed.");
            var receipt = new EditReceipt(operationId, 0, "station-add", plan.ProfileName!);
            string payload = Fingerprint(receipt, parent, plan.Parsed!.SourceHash);
            PromotionOutcome Done(string id) => new(id, report.Left + 1, plan.ProfileName!, report, ThicknessIntent.KeepCurrent);
            if (Retry(operationId, payload, out string existing)) return Done(existing);
            Guard.Require(!retiredDraftIds.Contains(operationId), "DSL-DRAFT-REUSED");
            retiredDraftIds.Add(operationId);
            draft = new(operationId, current!, 0, "station-add", plan.ProfileName!, plan.Candidate!);
            try
            {
                RequireCertified(Key(plan.Parsed, draft), plan.Assessment!);
                string id = Commit(plan.Parsed, operationId, "apply");
                operations.Add(operationId, (payload, id));
                draft = null; recovery = null; InvalidateEnvelopeSize();
                pendingDeviationUm = report.DeviationMeters * 1e6;
                return Done(id);
            }
            catch
            {
                draft = null; retiredDraftIds.Remove(operationId); throw;
            }
        }
    }

    private RemovalOutcome RemoveStationCore(string operationId, int index)
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            NativeProject.Uuid(operationId);
            bool replay = operations.ContainsKey(operationId);
            var prior = replay ? accepted.SingleOrDefault(row => row.OperationId == operationId && row.Edit?.Rail == "station-remove") : null;
            if (replay && prior is null) throw new ContractError("DOC-OPERATION-CONFLICT");
            Guard.Require(replay || current is not null && draft is null && recovery is null, "DSL-DRAFT-OWNED");
            string? parent = replay ? prior!.Parent : current;
            RemovalPlan plan;
            try
            {
                plan = replay ? StationEdits.Remove(BaseBytes(parent!), index, StationGrid)
                    : StationPlan(current!, "remove\u001f" + index.ToString(CultureInfo.InvariantCulture), () => StationEdits.Remove(CurrentBytes, index, StationGrid));
            }
            catch (ContractError) when (replay) { throw new ContractError("DOC-OPERATION-CONFLICT"); }
            var report = plan.Preview;
            if (!report.Admitted)
                throw new ContractError("STATION-REMOVE-ACCEPTANCE", "Apply is disabled: the change is " + (report.DeviationMeters * 1e6).ToString("F1", CultureInfo.InvariantCulture) +
                    " µm at eta " + report.AtEta.ToString("F4", CultureInfo.InvariantCulture) + ", above the 10 µm limit. Nothing changed.");
            var receipt = new EditReceipt(operationId, 0, "station-remove", plan.ProfileName);
            string payload = Fingerprint(receipt, parent, plan.Parsed!.SourceHash);
            if (Retry(operationId, payload, out string existing)) return new(existing, report);
            Guard.Require(!retiredDraftIds.Contains(operationId), "DSL-DRAFT-REUSED");
            retiredDraftIds.Add(operationId);
            draft = new(operationId, current!, 0, "station-remove", plan.ProfileName, plan.Candidate!);
            try
            {
                RequireCertified(Key(plan.Parsed, draft), AssessOwned(plan.Parsed));
                string id = Commit(plan.Parsed, operationId, "apply");
                operations.Add(operationId, (payload, id));
                draft = null; recovery = null; InvalidateEnvelopeSize();
                pendingDeviationUm = report.DeviationMeters * 1e6;
                return new(id, report);
            }
            catch
            {
                draft = null; retiredDraftIds.Remove(operationId); throw;
            }
        }
    }

    private MatchOutcome MatchBlendCore(string operationId, int index)
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            NativeProject.Uuid(operationId);
            bool replay = operations.ContainsKey(operationId);
            var prior = replay ? accepted.SingleOrDefault(row => row.OperationId == operationId && row.Edit?.Rail == "station-match") : null;
            if (replay && prior is null) throw new ContractError("DOC-OPERATION-CONFLICT");
            Guard.Require(replay || current is not null && draft is null && recovery is null, "DSL-DRAFT-OWNED");
            string? parent = replay ? prior!.Parent : current;
            MatchPlan plan;
            try
            {
                plan = replay ? StationEdits.Match(BaseBytes(parent!), index, parsed => AssessOwned(parsed), StationGrid)
                    : StationPlan(current!, "match\u001f" + index.ToString(CultureInfo.InvariantCulture), () => StationEdits.Match(CurrentBytes, index, parsed => AssessOwned(parsed), StationGrid));
            }
            catch (ContractError) when (replay) { throw new ContractError("DOC-OPERATION-CONFLICT"); }
            var report = plan.Preview;
            if (!report.Admitted) throw new ContractError(report.RefusalCode!, report.Reason!);
            var receipt = new EditReceipt(operationId, 0, "station-match", plan.ProfileName!);
            string payload = Fingerprint(receipt, parent, plan.Parsed!.SourceHash);
            if (Retry(operationId, payload, out string existing)) return new(existing, report);
            Guard.Require(!retiredDraftIds.Contains(operationId), "DSL-DRAFT-REUSED");
            retiredDraftIds.Add(operationId);
            draft = new(operationId, current!, 0, "station-match", plan.ProfileName!, plan.Candidate!);
            try
            {
                RequireCertified(Key(plan.Parsed, draft), plan.Assessment!);
                string id = Commit(plan.Parsed, operationId, "apply");
                operations.Add(operationId, (payload, id));
                draft = null; recovery = null; InvalidateEnvelopeSize();
                pendingDeviationUm = report.ChangeMeters * 1e6;
                return new(id, report);
            }
            catch
            {
                draft = null; retiredDraftIds.Remove(operationId); throw;
            }
        }
    }

    private readonly record struct PointPatch(byte[] Bytes, string? SelectId, string? Notice, double AtEta, bool Identity);

    private PointOutcome FinishPoint(string kind, string id, double deviation, int before, int after, PointPatch patch)
    {
        if (kind is "point-add" or "point-remove" or "curve-rebuild")
        {
            pendingDeviationInUnit = deviation;
            pendingPointsBefore = before;
            pendingPointsAfter = after;
        }
        return new PointOutcome(id, deviation, before, after) { AtEta = patch.AtEta, SelectId = patch.SelectId, Notice = patch.Notice };
    }

    private static double MaxPointDelta(byte[] before, byte[] after, string curve)
    {
        var first = FoilSource.Parse(before).Definition!.Curves[curve];
        var second = FoilSource.Parse(after).Definition!.Curves[curve];
        return ChannelEdits.MaxChange(first, second).Max;
    }

    private static PointPatch EvaluatePointCommand(SourceParse parsed, PointCommand command, int index, byte[] basis)
    {
        var definition = parsed.Definition!;
        var original = definition.Curves[command.Curve];
        bool mirror = definition.Locks.Any(item => item.Kind == "root_mirror" && item.Channel.Text == command.Curve);
        if (command is PointCommand.AddPoint add)
        {
            var added = ChannelEdits.Add(original, add.Eta);
            byte[] printed = PrintCurve(definition, add.Curve, added.Curve);
            return new(printed, added.Curve.Ids[added.Index], added.Notice, add.Eta, false);
        }
        if (command is PointCommand.RemovePoint)
        {
            var removed = ChannelEdits.Remove(original, index, mirror);
            byte[] printed = PrintCurve(definition, command.Curve, removed.Curve);
            return new(printed, removed.Curve.Ids[removed.SelectIndex], removed.Notice, original.Points[index][0], false);
        }
        if (command is PointCommand.RebuildCurve rebuild)
        {
            var result = ChannelEdits.Rebuild(original, rebuild.Count, mirror);
            if (result.Identity) return new(basis, null, null, 0, true);
            string? crossing = RailCrossing(definition, rebuild.Curve, result.Curve);
            if (crossing is not null) throw new ContractError("DSL-GEOMETRY", crossing);
            byte[] printed = PrintCurve(definition, rebuild.Curve, result.Curve);
            double at = ChannelEdits.MaxChange(original, result.Curve).AtEta;
            return new(printed, null, result.Notice, at, false);
        }
        var point = Channels.View(parsed.Source, command.Curve, "Accepted", 0).Points[index];
        Curve changed = command switch
        {
            PointCommand.MakeAnchor => MakeAnchor(original, index, point),
            PointCommand.MakeControl => MakeControl(original, index, point),
            PointCommand.SetTangent tangent => SetTangent(original, index, point, tangent),
            _ => throw new ContractError("DSL-TARGET")
        };
        byte[] document = PrintCurve(definition, command.Curve, changed);
        return new(document, null, null, 0, false);
    }

    private static byte[] PrintCurve(Definition definition, string curve, Curve changed)
    {
        var curves = new Dictionary<string, Curve>(definition.Curves, StringComparer.Ordinal) { [curve] = changed };
        var updatedDef = definition with { Curves = curves };
        byte[] printed = FoilSource.Print(updatedDef);
        bool needs42 = updatedDef.Tip == "rounded"
            || TipCapMath.HasVerticalTip(updatedDef)
            || curves.Values.Any(c => c.Path is "leading" or "trailing" && c.Tangents.Any(t => t.Kind == "vertical"));
        if (needs42)
            printed = FoilSource.EnsureHeader42(printed);
        else if (changed.Tangents.Length > 0 || changed.Points.Length > 10 || changed.Points.Length < 6)
            printed = FoilSource.EnsureHeader41(printed);
        var check = FoilSource.Parse(printed);
        Guard.Require(check.IsParsed, check.Diagnostics.Count == 0 ? "DSL-PATCH" : check.Diagnostics[0].Code);
        return printed;
    }

    private TipEditOutcome SetTipTangentCore(string operationId, string rail, bool vertical)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            NativeProject.Uuid(operationId);
            if (rail is not ("leading" or "trailing"))
            {
                var r = new TipEditOutcome(false, null, "DSL-TARGET", "Tip tangent applies only to leading or trailing rails.");
                RecordTipEdit(new("tangent", rail, "refused", "DSL-TARGET", timer.Elapsed.TotalMilliseconds));
                return r;
            }
            bool replay = operations.ContainsKey(operationId);
            var prior = replay ? accepted.SingleOrDefault(row => row.OperationId == operationId && row.Edit?.Rail == "tip-tangent") : null;
            if (replay && prior is null) throw new ContractError("DOC-OPERATION-CONFLICT");
            Guard.Require(replay || current is not null && draft is null && recovery is null, "DSL-DRAFT-OWNED");
            string? parent = replay ? prior!.Parent : current;
            byte[] basis = replay ? BaseBytes(parent!) : CurrentBytes;
            var parsed = ParseOwned(basis);
            var definition = parsed.Definition!;
            var original = definition.Curves[rail];
            double oldRoot = RootChordMeters(definition), oldTip = TipChordOrNaN(definition);

            bool CandidateAdmitted(Curve cand)
            {
                try
                {
                    byte[] bytes = PrintCurve(definition, rail, cand);
                    var next = FoilSource.Parse(bytes);
                    if (!next.IsParsed || next.Definition is null) return false;
                    if (!TipChord.Admits(oldTip, oldRoot, TipChordMeters(next.Definition), RootChordMeters(next.Definition))) return false;
                    return Geometry.Assess(next, new ProofBudget(proofWorkLimit)).Status == GeometryStatus.Certified;
                }
                catch (ContractError) { return false; }
            }

            Curve updated;
            byte[] candidateBytes;
            try
            {
                updated = ChannelEdits.SetTipVertical(original, vertical, definition.HalfSpan, CandidateAdmitted);
                candidateBytes = PrintCurve(definition, rail, updated);
            }
            catch (ContractError error)
            {
                RecordTipEdit(new("tangent", rail, "refused", error.Code, timer.Elapsed.TotalMilliseconds));
                return new(false, null, error.Code, error.Reason ?? error.Code);
            }

            var nextParsed = FoilSource.Parse(candidateBytes);
            if (!nextParsed.IsParsed || nextParsed.Definition is null)
            {
                string code = nextParsed.Diagnostics.Count > 0 ? nextParsed.Diagnostics[0].Code : "DSL-PATCH";
                RecordTipEdit(new("tangent", rail, "refused", code, timer.Elapsed.TotalMilliseconds));
                return new(false, null, code, nextParsed.Diagnostics.FirstOrDefault()?.Reason ?? code);
            }
            string rule = vertical ? "vertical" : "free";
            string tipId = nextParsed.Definition.Curves[rail].Ids[^1];
            var receipt = new EditReceipt(operationId, 0, "tip-tangent", tipId, Rule: rule, Curve: rail);
            string payload = Fingerprint(receipt, parent, nextParsed.SourceHash, rail);
            if (Retry(operationId, payload, out string existing))
                return new(true, existing, "OK", null, null, Planform.TipRadiusMeters(nextParsed.Definition.Curves[rail], nextParsed.Definition.HalfSpan));

            Guard.Require(!retiredDraftIds.Contains(operationId), "DSL-DRAFT-REUSED");
            retiredDraftIds.Add(operationId);
            draft = new(operationId, current!, 0, "tip-tangent", tipId, candidateBytes, Rule: rule, Curve: rail);
            try
            {
                var assessment = AssessOwned(nextParsed);
                if (assessment.Status != GeometryStatus.Certified || assessment.Certificate is null)
                {
                    draft = null; retiredDraftIds.Remove(operationId);
                    string code = assessment.Code;
                    RecordTipEdit(new("tangent", rail, "refused", code, timer.Elapsed.TotalMilliseconds));
                    return new(false, null, code, assessment.Reason);
                }
                string id = Commit(nextParsed, operationId, "apply");
                operations.Add(operationId, (payload, id));
                draft = null; recovery = null; InvalidateEnvelopeSize();
                RecordTipEdit(new("tangent", rail, "ok", "OK", timer.Elapsed.TotalMilliseconds));
                return new(true, id, "OK", null, null, Planform.TipRadiusMeters(nextParsed.Definition.Curves[rail], nextParsed.Definition.HalfSpan));
            }
            catch (ContractError error)
            {
                draft = null; retiredDraftIds.Remove(operationId);
                RecordTipEdit(new("tangent", rail, "refused", error.Code, timer.Elapsed.TotalMilliseconds));
                return new(false, null, error.Code, error.Reason ?? error.Code);
            }
            catch
            {
                draft = null; retiredDraftIds.Remove(operationId); throw;
            }
        }
    }

    private TipEditOutcome SetTipRadiusCore(string operationId, string rail, double targetRadiusMeters)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            NativeProject.Uuid(operationId);
            if (rail is not ("leading" or "trailing"))
            {
                RecordTipEdit(new("radius", rail, "refused", "DSL-TARGET", timer.Elapsed.TotalMilliseconds));
                return new(false, null, "DSL-TARGET", "Tip radius applies only to leading or trailing rails.");
            }
            if (!double.IsFinite(targetRadiusMeters) || targetRadiusMeters <= 0.0)
            {
                RecordTipEdit(new("radius", rail, "refused", "DSL-UNIT", timer.Elapsed.TotalMilliseconds));
                return new(false, null, "DSL-UNIT", "Enter a positive finite tip radius.");
            }
            bool replay = operations.ContainsKey(operationId);
            var prior = replay ? accepted.SingleOrDefault(row => row.OperationId == operationId && row.Edit?.Rail == "tip-radius") : null;
            if (replay && prior is null) throw new ContractError("DOC-OPERATION-CONFLICT");
            Guard.Require(replay || current is not null && draft is null && recovery is null, "DSL-DRAFT-OWNED");
            string? parent = replay ? prior!.Parent : current;
            byte[] basis = replay ? BaseBytes(parent!) : CurrentBytes;
            var parsed = ParseOwned(basis);
            var definition = parsed.Definition!;
            var original = definition.Curves[rail];
            if (!TipCapMath.IsVerticalTip(original) || !original.Tangents.Any(t => t.Id == original.Ids[^1] && t.Kind == "vertical"))
            {
                RecordTipEdit(new("radius", rail, "refused", "DSL-LOCK", timer.Elapsed.TotalMilliseconds));
                return new(false, null, "DSL-LOCK", "Vertical tip tangent requires a nonzero handle length along the tip edge.");
            }
            double oldRoot = RootChordMeters(definition), oldTip = TipChordOrNaN(definition);

            bool CandidateAdmitted(Curve cand)
            {
                try
                {
                    double rCand = Planform.TipRadiusMeters(cand, definition.HalfSpan);
                    if (!ChannelEdits.WithinTipRadiusEnvelope(cand, rCand, definition.HalfSpan, oldRoot)) return false;
                    byte[] bytes = PrintCurve(definition, rail, cand);
                    var next = FoilSource.Parse(bytes);
                    if (!next.IsParsed || next.Definition is null) return false;
                    if (!TipChord.Admits(oldTip, oldRoot, TipChordMeters(next.Definition), RootChordMeters(next.Definition))) return false;
                    return Geometry.Assess(next, new ProofBudget(proofWorkLimit)).Status == GeometryStatus.Certified;
                }
                catch (ContractError) { return false; }
            }

            TipEditOutcome OutOfBounds()
            {
                double maxFeasible = ChannelEdits.MaxFeasibleTipRadiusMeters(original, definition.HalfSpan, targetRadiusMeters, CandidateAdmitted);
                double reqMm = targetRadiusMeters * 1000.0;
                double maxMm = maxFeasible * 1000.0;
                string reason = string.Create(CultureInfo.InvariantCulture,
                    $"Tip radius {reqMm:0.0} mm exceeds feasible envelope (max {maxMm:0.00} mm at current tip chord and span). Use {maxMm:0.00} mm");
                RecordTipEdit(new("radius", rail, "refused", "DSL-TIP-RADIUS-BOUNDS", timer.Elapsed.TotalMilliseconds));
                return new(false, null, "DSL-TIP-RADIUS-BOUNDS", reason, LimitMeters: maxFeasible > 0.0 ? maxFeasible : null);
            }

            Curve updated;
            byte[] candidateBytes;
            try
            {
                updated = ChannelEdits.WithTipRadius(original, targetRadiusMeters, definition.HalfSpan);
                if (!ChannelEdits.WithinTipRadiusEnvelope(updated, targetRadiusMeters, definition.HalfSpan, oldRoot))
                    return OutOfBounds();
                candidateBytes = PrintCurve(definition, rail, updated);
            }
            catch (ContractError error) when (error.Code == "DSL-LOCK")
            {
                RecordTipEdit(new("radius", rail, "refused", "DSL-LOCK", timer.Elapsed.TotalMilliseconds));
                return new(false, null, "DSL-LOCK", "Vertical tip tangent requires a nonzero handle length along the tip edge.");
            }
            catch (ContractError)
            {
                return OutOfBounds();
            }

            var nextParsed = FoilSource.Parse(candidateBytes);
            if (!nextParsed.IsParsed || nextParsed.Definition is null)
                return OutOfBounds();
            if (!TipChord.Admits(oldTip, oldRoot, TipChordOrNaN(nextParsed.Definition), RootChordMeters(nextParsed.Definition)))
                return OutOfBounds();

            string tipId = nextParsed.Definition.Curves[rail].Ids[^1];
            var receipt = new EditReceipt(operationId, 0, "tip-radius", tipId, Curve: rail);
            string payload = Fingerprint(receipt, parent, nextParsed.SourceHash, rail);
            if (Retry(operationId, payload, out string existing))
                return new(true, existing, "OK", null, null, Planform.TipRadiusMeters(nextParsed.Definition.Curves[rail], nextParsed.Definition.HalfSpan));

            Guard.Require(!retiredDraftIds.Contains(operationId), "DSL-DRAFT-REUSED");
            retiredDraftIds.Add(operationId);
            draft = new(operationId, current!, 0, "tip-radius", tipId, candidateBytes, Curve: rail);
            try
            {
                var assessment = AssessOwned(nextParsed);
                if (assessment.Status != GeometryStatus.Certified || assessment.Certificate is null)
                {
                    draft = null; retiredDraftIds.Remove(operationId);
                    return OutOfBounds();
                }
                string id = Commit(nextParsed, operationId, "apply");
                operations.Add(operationId, (payload, id));
                draft = null; recovery = null; InvalidateEnvelopeSize();
                RecordTipEdit(new("radius", rail, "ok", "OK", timer.Elapsed.TotalMilliseconds));
                return new(true, id, "OK", null, null, Planform.TipRadiusMeters(nextParsed.Definition.Curves[rail], nextParsed.Definition.HalfSpan));
            }
            catch (ContractError error)
            {
                draft = null; retiredDraftIds.Remove(operationId);
                RecordTipEdit(new("radius", rail, "refused", error.Code, timer.Elapsed.TotalMilliseconds));
                return new(false, null, error.Code, error.Reason ?? error.Code);
            }
            catch
            {
                draft = null; retiredDraftIds.Remove(operationId); throw;
            }
        }
    }

    private TipEditOutcome SetTipCapCore(string operationId, string tipMode, double? capRatio)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            NativeProject.Uuid(operationId);
            if (tipMode is not ("open" or "rounded"))
            {
                RecordTipEdit(new("cap", null, "refused", "DSL-TARGET", timer.Elapsed.TotalMilliseconds));
                return new(false, null, "DSL-TARGET", "Tip cap mode must be open or rounded.");
            }
            if (tipMode == "rounded")
            {
                double r = capRatio ?? TipCapMath.DefaultCapRatio;
                if (!double.IsFinite(r) || r < TipCapMath.MinCapRatio || r > TipCapMath.MaxCapRatio)
                {
                    RecordTipEdit(new("cap", null, "refused", "DSL-UNIT", timer.Elapsed.TotalMilliseconds));
                    return new(false, null, "DSL-UNIT", "Cap ratio must be between 0.25 and 2.00.");
                }
            }
            bool replay = operations.ContainsKey(operationId);
            var prior = replay ? accepted.SingleOrDefault(row => row.OperationId == operationId && row.Edit?.Rail == "tip-cap") : null;
            if (replay && prior is null) throw new ContractError("DOC-OPERATION-CONFLICT");
            Guard.Require(replay || current is not null && draft is null && recovery is null, "DSL-DRAFT-OWNED");
            string? parent = replay ? prior!.Parent : current;
            byte[] basis = replay ? BaseBytes(parent!) : CurrentBytes;

            byte[] candidateBytes;
            try { candidateBytes = FoilSource.PatchTipCap(basis, tipMode, capRatio); }
            catch (ContractError error)
            {
                RecordTipEdit(new("cap", null, "refused", error.Code, timer.Elapsed.TotalMilliseconds));
                return new(false, null, error.Code, error.Reason ?? error.Code);
            }
            var nextParsed = FoilSource.Parse(candidateBytes);
            if (!nextParsed.IsParsed || nextParsed.Definition is null)
            {
                string code = nextParsed.Diagnostics.Count > 0 ? nextParsed.Diagnostics[0].Code : "DSL-PATCH";
                RecordTipEdit(new("cap", null, "refused", code, timer.Elapsed.TotalMilliseconds));
                return new(false, null, code, nextParsed.Diagnostics.FirstOrDefault()?.Reason ?? code);
            }
            var receipt = new EditReceipt(operationId, 0, "tip-cap", tipMode);
            string payload = Fingerprint(receipt, parent, nextParsed.SourceHash);
            if (Retry(operationId, payload, out string existing))
                return new(true, existing, "OK");

            Guard.Require(!retiredDraftIds.Contains(operationId), "DSL-DRAFT-REUSED");
            retiredDraftIds.Add(operationId);
            draft = new(operationId, current!, 0, "tip-cap", tipMode, candidateBytes);
            try
            {
                var assessment = AssessOwned(nextParsed);
                if (assessment.Status != GeometryStatus.Certified || assessment.Certificate is null)
                {
                    draft = null; retiredDraftIds.Remove(operationId);
                    RecordTipEdit(new("cap", null, "refused", assessment.Code, timer.Elapsed.TotalMilliseconds));
                    return new(false, null, assessment.Code, assessment.Reason);
                }
                string id = Commit(nextParsed, operationId, "apply");
                operations.Add(operationId, (payload, id));
                draft = null; recovery = null; InvalidateEnvelopeSize();
                RecordTipEdit(new("cap", null, "ok", "OK", timer.Elapsed.TotalMilliseconds));
                return new(true, id, "OK");
            }
            catch (ContractError error)
            {
                draft = null; retiredDraftIds.Remove(operationId);
                RecordTipEdit(new("cap", null, "refused", error.Code, timer.Elapsed.TotalMilliseconds));
                return new(false, null, error.Code, error.Reason ?? error.Code);
            }
            catch
            {
                draft = null; retiredDraftIds.Remove(operationId); throw;
            }
        }
    }

    // ---------- FoilDSL 4.3 tip corners (docs/design/tip-corner-fillet.md §2.4) ----------

    private const string RoundTipNote = TipCornerMath.RoundLockReason;
    private const string LegacyTangentCopy = "This edge uses the earlier tip tangent. Set its tip tangent to Free first.";   // RTIP2-COPY-08
    private const double SeedLeadingMeters = 0.012, SeedTrailingMeters = 0.008;   // spec B1: Rounded corners from Sharp
    private static readonly string[] Rails = ["leading", "trailing"];

    /// <summary>The next corners, or the refusal that leaves the accepted bytes as they are.</summary>
    private readonly record struct CornerPlan(TipCorners? Next, TipEditOutcome? Refusal)
    {
        internal static CornerPlan Refuse(string code, string reason, double? limitMeters = null) => new(null, new(false, null, code, reason, limitMeters));
    }

    private static CornerPlan PlanCornerRadius(Definition definition, string rail, double radiusMeters)
    {
        if (rail is not ("leading" or "trailing")) return CornerPlan.Refuse("DSL-TARGET", "A corner radius applies only to the leading or trailing edge.");
        if (!double.IsFinite(radiusMeters) || radiusMeters < 0) return CornerPlan.Refuse("DSL-UNIT", "Enter a corner radius of 0 mm or more.");
        var corners = definition.Corners;
        if (corners.Round) return CornerPlan.Refuse("DSL-LOCK", RoundTipNote);
        if (radiusMeters > 0 && TipCapMath.IsVerticalTip(definition.Curves[rail])) return CornerPlan.Refuse("DSL-LOCK", LegacyTangentCopy);
        var next = rail == "leading" ? corners with { Leading = radiusMeters } : corners with { Trailing = radiusMeters };
        return RefuseUnlessFits(definition, next, rail) ?? new(next, null);
    }

    /// <summary>
    /// The bytes <see cref="SetTipCornerRadius"/> (<paramref name="shape"/> null) or <see cref="SetTipCornerShape"/> would commit
    /// on <paramref name="basis"/>, for the guided planner (FR-002, ADR-0002): the same plan and the same patch. A refusal throws
    /// its code; <c>DSL-TIP-CORNER-BOUNDS</c> carries the largest radius that fits in <c>Data["LimitMeters"]</c>. With no history
    /// a shape of <c>radius</c> from Sharp seeds 12 / 8 mm.
    /// </summary>
    internal static byte[] PlanCornerBytes(byte[] basis, string? rail, double radiusMeters, string? shape)
    {
        var definition = FoilSource.Parse(basis).Definition ?? throw new ContractError("DSL-PATCH");
        if (definition.Kind != "foil") throw new ContractError("DSL-TARGET", "Tip corners apply only to a foil.");
        var (next, refusal) = shape is null
            ? PlanCornerRadius(definition, rail!, radiusMeters)
            : PlanCornerShape(definition, shape, () => (SeedLeadingMeters, SeedTrailingMeters));
        if (refusal is { } r)
        {
            var error = new ContractError(r.Code!, r.Reason ?? r.Code!);
            if (r.LimitMeters is { } limit) error.Data["LimitMeters"] = limit;
            throw error;
        }
        return FoilSource.PatchCorners(basis, next!);
    }

    /// <summary>RTIP2-COPY-04/05 with the largest radius on <paramref name="rail"/> that fits beside the other corner, or null when <paramref name="next"/> fits.</summary>
    private static CornerPlan? RefuseUnlessFits(Definition definition, TipCorners next, string rail)
    {
        var candidate = definition with { Corners = next };
        try { TipCornerMath.Effective(candidate); return null; }
        catch (ContractError error) when (error.Code == TipCornerMath.BoundsCode) { }
        double radius = next.For(rail), largest = TipCornerMath.MaxRadiusMeters(candidate, rail);
        bool offEdge = TipCornerMath.Blend(definition, rail, radius) is null;
        return CornerPlan.Refuse(TipCornerMath.BoundsCode, CornerRefusalReason(radius, largest, offEdge, definition), largest > 0 ? largest : null);
    }

    private CornerPlan PlanCornerShape(Definition definition, string shape, string? historyFrom) =>
        PlanCornerShape(definition, shape, () => LastCornerRadii(historyFrom));

    // The seed for Rounded corners from Sharp comes from the revision history in the session; the guided planner has no
    // history and passes the spec B1 defaults (12 / 8 mm).
    private static CornerPlan PlanCornerShape(Definition definition, string shape, Func<(double Leading, double Trailing)> historySeed)
    {
        var corners = definition.Corners;
        bool LegacyEdge(string rail) => TipCapMath.IsVerticalTip(definition.Curves[rail]);
        switch (shape)
        {
            case "sharp":
                return new(TipCorners.None, null);
            case "round":
                if (Rails.Any(LegacyEdge)) return CornerPlan.Refuse("DSL-LOCK", LegacyTangentCopy);
                var round = new TipCorners(0, 0, true);
                try { TipCornerMath.Effective(definition with { Corners = round }); }
                catch (ContractError error) when (error.Code == TipChord.RefusalCode)
                { return CornerPlan.Refuse(TipChord.RefusalCode, TipChord.RefusalReason(TipCornerMath.RootChordMeters(definition))); }
                catch (ContractError error) { return CornerPlan.Refuse(error.Code, error.Reason ?? error.Code); }
                return new(round, null);
            case "radius":
                if (!corners.Round && !corners.IsSharp) return new(corners, null);
                if (Rails.All(LegacyEdge)) return CornerPlan.Refuse("DSL-LOCK", LegacyTangentCopy);
                (double seedLe, double seedTe) = corners.Round ? RoundRadiiTruncated(definition) : historySeed();
                if (LegacyEdge("leading")) seedLe = 0;
                if (LegacyEdge("trailing")) seedTe = 0;
                var seeded = new TipCorners(seedLe, seedTe, false);
                if (RefuseUnlessFits(definition, seeded, "leading") is null) return new(seeded, null);
                // The seed does not fit: limit each edge to the largest that fits (LE alone, then TE beside it).
                var sharp = definition with { Corners = TipCorners.None };
                double le = Math.Min(seedLe, TipCornerMath.MaxRadiusMeters(sharp, "leading"));
                double te = Math.Min(seedTe, TipCornerMath.MaxRadiusMeters(sharp with { Corners = new(le, 0, false) }, "trailing"));
                // Never Rounded corners with both radii 0 (spec B1): no radius fits, so the corner chord is at the minimum.
                if (!(le > 0 || te > 0)) return CornerPlan.Refuse(TipCornerMath.BoundsCode, TipChord.RefusalReason(TipCornerMath.RootChordMeters(definition)));
                return new(new(le, te, false), null);
            default:
                return CornerPlan.Refuse("DSL-TARGET", "Corner shape must be sharp, radius or round.");
        }
    }

    // Round tip → Rounded corners keeps the radii it showed, truncated to the 0.01 mm grid so the flat stays at or above the minimum.
    private static (double Leading, double Trailing) RoundRadiiTruncated(Definition definition)
    {
        var plan = TipCornerMath.Effective(definition);
        double Truncated(CornerBlend? blend) => blend is null ? 0 : Math.Floor(blend.RadiusMeters * 1e5) / 1e5;
        return (Truncated(plan.Le), Truncated(plan.Te));
    }

    // Spec B1: Rounded corners from Sharp seeds each edge's last non-zero radius along this revision's ancestry (derived from
    // the history, so it survives Undo and reopen), else 12 / 8 mm.
    private (double Leading, double Trailing) LastCornerRadii(string? from)
    {
        double? le = null, te = null;
        for (string? id = from; id is not null && (le is null || te is null); id = accepted.Single(row => row.Id == id).Parent)
        {
            if (FoilSource.Parse(BaseBytes(id)).Definition?.Corners is not { Round: false } corners) continue;
            if (le is null && corners.Leading > 0) le = corners.Leading;
            if (te is null && corners.Trailing > 0) te = corners.Trailing;
        }
        return (le ?? SeedLeadingMeters, te ?? SeedTrailingMeters);
    }

    /// <summary>One corners edit: a <c>corners</c> clause patch, one accepted row (one undo step), receipt <c>tip-corner</c>
    /// (Curve = rail, VertexId = the corner point) or <c>tip-corner-shape</c> (VertexId = shape). Mirrors <see cref="SetTipCapCore"/>.</summary>
    private TipEditOutcome SetTipCornersCore(string operationId, string kind, string? rail, Func<Definition, string?, CornerPlan> plan, string? shape = null)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            NativeProject.Uuid(operationId);
            string receiptRail = "tip-" + kind;
            TipEditOutcome Refused(TipEditOutcome refusal)
            {
                RecordTipEdit(new(kind, rail is "leading" or "trailing" ? rail : null, "refused", refusal.Code!, timer.Elapsed.TotalMilliseconds));
                return refusal;
            }
            bool replay = operations.ContainsKey(operationId);
            var prior = replay ? accepted.SingleOrDefault(row => row.OperationId == operationId && row.Edit?.Rail == receiptRail) : null;
            if (replay && prior is null) throw new ContractError("DOC-OPERATION-CONFLICT");
            Guard.Require(replay || current is not null && draft is null && recovery is null, "DSL-DRAFT-OWNED");
            string? parent = replay ? prior!.Parent : current;
            byte[] basis = replay ? BaseBytes(parent!) : CurrentBytes;
            var definition = ParseOwned(basis).Definition!;
            if (definition.Kind != "foil") return Refused(new(false, null, "DSL-TARGET", "Tip corners apply only to a foil."));
            var (next, refusal) = plan(definition, parent);
            if (refusal is not null) return Refused(refusal);

            byte[] candidateBytes;
            try { candidateBytes = FoilSource.PatchCorners(basis, next!); }
            catch (ContractError error) { return Refused(new(false, null, error.Code, error.Reason ?? error.Code)); }
            var nextParsed = FoilSource.Parse(candidateBytes);
            if (!nextParsed.IsParsed || nextParsed.Definition is null)
            {
                string code = nextParsed.Diagnostics.Count > 0 ? nextParsed.Diagnostics[0].Code : "DSL-PATCH";
                return Refused(new(false, null, code, nextParsed.Diagnostics.FirstOrDefault()?.Reason ?? code));
            }
            double? radius = rail is null ? null : next!.For(rail);
            var receipt = rail is null
                ? new EditReceipt(operationId, 0, receiptRail, shape!)
                : new EditReceipt(operationId, 0, receiptRail, nextParsed.Definition.Curves[rail].Ids[^1], Curve: rail);
            string payload = Fingerprint(receipt, parent, nextParsed.SourceHash, rail ?? "");
            if (Retry(operationId, payload, out string existing))
                return new(true, existing, "OK", null, null, radius);

            Guard.Require(!retiredDraftIds.Contains(operationId), "DSL-DRAFT-REUSED");
            retiredDraftIds.Add(operationId);
            draft = new(operationId, current!, 0, receiptRail, receipt.VertexId, candidateBytes, Curve: rail);
            try
            {
                var assessment = AssessOwned(nextParsed);
                if (assessment.Status != GeometryStatus.Certified || assessment.Certificate is null)
                {
                    draft = null; retiredDraftIds.Remove(operationId);
                    return Refused(new(false, null, assessment.Code, assessment.Reason));
                }
                string id = Commit(nextParsed, operationId, "apply");
                operations.Add(operationId, (payload, id));
                draft = null; recovery = null; InvalidateEnvelopeSize();
                RecordTipEdit(new(kind, rail, "ok", "OK", timer.Elapsed.TotalMilliseconds));
                return new(true, id, "OK", null, null, radius);
            }
            catch (ContractError error)
            {
                draft = null; retiredDraftIds.Remove(operationId);
                return Refused(new(false, null, error.Code, error.Reason ?? error.Code));
            }
            catch
            {
                draft = null; retiredDraftIds.Remove(operationId); throw;
            }
        }
    }

    private static string? RailCrossing(Definition definition, string curve, Curve changed)
    {
        if (curve is not ("leading" or "trailing")) return null;
        var leading = curve == "leading" ? changed : definition.Curves["leading"];
        var trailing = curve == "trailing" ? changed : definition.Curves["trailing"];
        if (!ChannelEdits.RailsCross(leading, trailing, out double at)) return null;
        return ChannelEdits.CrossingCopy(changed.Points.Length, at * definition.HalfSpan * 1000);
    }

    private static Curve MakeAnchor(Curve curve, int index, PointView point)
    {
        Guard.Require(point.Role == PointRole.Control, "DSL-LOCK");
        double eta = curve.Points[index][0];
        double low = 0, high = 1;
        for (int step = 0; step < 64; step++)
        {
            double middle = (low + high) / 2;
            var basis = SplineBasis.Evaluate(curve.Knots, curve.Degree, middle);
            double value = 0;
            for (int i = 0; i < curve.Points.Length; i++) value += basis.N[i] * curve.Points[i][0];
            if (value < eta) low = middle; else high = middle;
        }
        double knot = (low + high) / 2;
        foreach (double existing in curve.Knots)
            if (Math.Abs(existing - knot) <= 1e-12 * Math.Max(1, Math.Abs(knot))) { knot = existing; break; }
        int multiplicity = curve.Knots.Count(value => value == knot);
        int additions = 3 - multiplicity;
        Guard.Require(additions > 0, "DSL-LOCK");
        int ceiling = 16;
        if (curve.Points.Length + additions > ceiling)
            throw new ContractError("DSL-CURVE", $"Making this an anchor needs {additions} more points. This rail has {curve.Points.Length} of {ceiling}.");
        var knots = curve.Knots; var points = curve.Points.Select(p => p.ToArray()).ToArray(); var ids = curve.Ids.ToArray();
        int suffix = ids.Select(id => id.StartsWith("cv-", StringComparison.Ordinal) && int.TryParse(id.AsSpan(3), out int n) ? n : -1).Max() + 1;
        for (int turn = 0; turn < additions; turn++)
        {
            var (nextKnots, nextPoints, inserted) = FoilSource.InsertOnce(knots, points, curve.Degree, knot);
            var nextIds = ids.ToList();
            nextIds.Insert(inserted, "cv-" + suffix++);
            knots = nextKnots; points = nextPoints; ids = nextIds.ToArray();
        }
        int anchor = Enumerable.Range(3, points.Length - 6).Single(i =>
            knots[i + 1] == knot && FoilSource.IsAnchor(knots, points.Length, 3, i));
        int oldIdAtAnchor = Array.IndexOf(ids, point.Id);
        if (oldIdAtAnchor != anchor)
        {
            string displaced = ids[anchor]; ids[anchor] = point.Id;
            ids[oldIdAtAnchor] = displaced;
        }
        var sample = SplineBasis.Evaluate(knots, 3, knot);
        double aft = 0;
        for (int i = 0; i < points.Length; i++) aft += sample.N[i] * points[i][1];
        double shift = point.Ordinate - aft;
        for (int i = anchor - 1; i <= anchor + 1; i++) points[i][1] += shift;
        bool verticalTip = TipCapMath.IsVerticalTip(curve);
        for (int i = 1; i < points.Length; i++)
        {
            if (verticalTip && i == points.Length - 1 && points[^2][0] == 1.0 && points[^1][0] == 1.0) continue;
            Guard.Require((points[i][0] - points[i - 1][0]) * 1 >= 1e-7 - 1e-12, "DSL-CURVE");
        }
        return curve with { Knots = knots, Points = points, Ids = ids,
            Tangents = [.. curve.Tangents, new TangentRow(point.Id, "smooth", null)] };
    }

    private static Curve MakeControl(Curve curve, int index, PointView point)
    {
        Guard.Require(point.Role == PointRole.Anchor, "DSL-LOCK");
        Guard.Require(curve.Points.Length >= 7, "DSL-CURVE");
        double knot = curve.Knots[index + 1];
        var points = curve.Points.Where((_, i) => i != index - 1 && i != index + 1).ToArray();
        var ids = curve.Ids.Where((_, i) => i != index - 1 && i != index + 1).ToArray();
        var knots = curve.Knots.ToList();
        for (int i = 0; i < 2; i++) knots.Remove(knot);
        return curve with { Knots = knots.ToArray(), Points = points, Ids = ids,
            Tangents = curve.Tangents.Where(row => row.Id != point.Id).ToArray() };
    }

    private static Curve SetTangent(Curve curve, int index, PointView point, PointCommand.SetTangent command)
    {
        Guard.Require(point.Role == PointRole.Anchor, "DSL-LOCK");
        Guard.Require(command.KeepHandleId is null || command.KeepHandleId == curve.Ids[index - 1] || command.KeepHandleId == curve.Ids[index + 1], "DSL-TARGET");
        var points = curve.Points.Select(p => p.ToArray()).ToArray();
        if (command.Kind != TangentKind.Corner)
        {
            int keep = command.KeepHandleId == curve.Ids[index + 1] ? index + 1 : index - 1;
            int move = keep == index - 1 ? index + 1 : index - 1;
            double slope;
            if (command.KeepHandleId is null)
            {
                double halfSpan = point.SpanMeters / point.Eta;
                double left = (points[index][1] - points[index - 1][1]) / ((points[index][0] - points[index - 1][0]) * halfSpan);
                double right = (points[index + 1][1] - points[index][1]) / ((points[index + 1][0] - points[index][0]) * halfSpan);
                double leftNorm = Math.Sqrt(1 + left * left), rightNorm = Math.Sqrt(1 + right * right);
                slope = halfSpan * (left / leftNorm + right / rightNorm) / (1 / leftNorm + 1 / rightNorm);
                points[index - 1][1] = points[index][1] + slope * (points[index - 1][0] - points[index][0]);
                points[index + 1][1] = points[index][1] + slope * (points[index + 1][0] - points[index][0]);
            }
            else
            {
                slope = (points[keep][1] - points[index][1]) / (points[keep][0] - points[index][0]);
                points[move][1] = points[index][1] + slope * (points[move][0] - points[index][0]);
            }
            if (command.Kind == TangentKind.Symmetric)
            {
                double shortEta = Math.Min(points[index][0] - points[index - 1][0], points[index + 1][0] - points[index][0]);
                points[index - 1][0] = points[index][0] - shortEta;
                points[index + 1][0] = points[index][0] + shortEta;
                points[index - 1][1] = points[index][1] - slope * shortEta;
                points[index + 1][1] = points[index][1] + slope * shortEta;
            }
        }
        var rows = curve.Tangents.Where(row => row.Id != point.Id).ToList();
        if (command.Kind != TangentKind.Corner)
            rows.Add(new(point.Id, command.Kind == TangentKind.Symmetric ? "symmetric" : "smooth", null));
        return curve with { Points = points, Tangents = rows.ToArray() };
    }
    private string ApplyCore(string operationId, SessionAssessment assessment)
    {
        lock (sync) { Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(assessment.ImportReport is null || assessment.ImportReport.Accepted, "DSL-TOLERANCE");
            Guard.Require(assessment.Key is not null && assessment.Status == GeometryStatus.Certified && assessment.Certificate is not null, "DSL-NOT-ASSESSED");
            if (assessment.Thickness is { } proposal)
                Guard.Require(proposal.Residuals.All(item => Math.Abs(item) <= 1e-9), "GEOMETRY-FIT-SINGULAR");
            string payload = "apply:" + JsonSerializer.Serialize(assessment.Key);
            if (Retry(operationId, payload, out string prior)) return prior;
            Guard.Require(draft is not null && current == draft.Base, "DSL-CONFLICT");
            var p = ParseOwned(draft!.Bytes); var key = Key(p, draft);
            Guard.Require(assessment.Owner == authorityId && assessment.Certificate!.SourceHash == key.SourceHash &&
                assessment.Certificate.SurfaceHash == key.SurfaceHash && assessment.Key == key, "DSL-CONFLICT");
            bool gesture = gestureDraftId == draft.Id;
            string? family = Channels.Family(draft.Curve ?? draft.Rail);
            pendingCurveFamily = family;
            string id;
            try { id = Commit(p, operationId, "apply"); }
            catch { pendingCurveFamily = null; throw; }   // a refusal (DSL-TIP-CHORD-MIN) keeps the draft owned but leaves no stale family
            operations.Add(operationId, (payload, id)); draft = null; recovery = null; activeImportReport = null; section = null; InvalidateEnvelopeSize();
            if (gesture) { pendingMembers = gestureMembers.Length; Record("gesture.end", "OK", System.Diagnostics.Stopwatch.GetElapsedTime(gestureStarted).TotalMilliseconds, null, null, assessment.Key!.Generation, Evaluator.IdFor(p), frames: gestureFrames, curveFamily: family); gestureDraftId = null; gestureFrames = 0; }
            return id;
        }
    }
    private void CancelCore(string draftId)
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(draft?.Id == draftId, "DSL-CONFLICT");
            string? family = gestureDraftId == draftId ? Channels.Family(draft!.Rail) : null;
            if (section is not null && draft!.Rail == "section") EndSection("section.cancel", "OK", null);
            draft = null; recovery = null; activeImportReport = null; InvalidateEnvelopeSize();
            if (gestureDraftId == draftId) { pendingMembers = gestureMembers.Length; Record("gesture.end", "NoChange", System.Diagnostics.Stopwatch.GetElapsedTime(gestureStarted).TotalMilliseconds, null, null, null, current is null ? Evaluator.V2 : Evaluator.IdFor(CurrentBytes), frames: gestureFrames, curveFamily: family); gestureDraftId = null; gestureFrames = 0; }
        }
    }
    // Section draft (ADR-0007 with Amendment 1; m12c-section-editor.md §3.2–§3.3, §5.1, §10). Command + Memento-by-bytes
    // with a cursor: Steps[0] holds the entry bytes and Steps[i] the bytes after step i. The session draft always carries
    // the cursor's bytes, so Assess, Finish, Snapshot and recovery read one place. simplify: a full byte copy per step;
    // ceiling and upgrade trigger: a draft measured over 64 MB.
    private sealed record SectionMemento(byte[] Bytes, string Profile, ThicknessIntent Intent, SectionStepReport? Report);
    private sealed class SectionState(string entryProfile, long began)
    {
        /// <summary>The base profile at the assignment at entry; a section recovery names it (§3.3).</summary>
        internal string EntryProfile { get; } = entryProfile;
        internal long Began { get; } = began;
        internal List<SectionMemento> Steps { get; } = [];
        internal int Cursor { get; set; }
    }
    private SectionState? section;
    private const string ProfileChangeOracle = "FoilSource.MaxOrdinateDeviation";

    private const string StationThicknessKind = "station-thickness";

    private static string SectionStepKind(SectionStep? step) => step switch
    {
        SectionStep.Move => "move",
        SectionStep.SetType => "set-type",
        SectionStep.InsertAnchor => "insert-anchor",
        SectionStep.SetTangent => "set-tangent",
        SectionStep.Insert => "insert",
        SectionStep.Delete => "delete",
        SectionStep.Fair => "fair",
        SectionStep.Rebuild => "rebuild",
        SectionStep.Import or SectionStep.Replace => "replace",
        SectionStep.MakeUnique => "make-unique",
        SectionStep.Thickness => "thickness",
        SectionStep.StationThickness => StationThicknessKind,
        _ => "unknown"
    };

    private bool? SectionIndependent() { lock (sync) return section is null || draft is null ? null : draft.Profile != section.EntryProfile; }

    private void StartSection(string entryProfile, byte[] bytes, string profile, ThicknessIntent intent)
    {
        section = new SectionState(entryProfile, System.Diagnostics.Stopwatch.GetTimestamp());
        section.Steps.Add(new(bytes.ToArray(), profile, intent, null));
        activeImportReport = null;
    }

    // Closes the open section draft with its event: the steps at the cursor and the milliseconds since it began.
    private void EndSection(string operation, string outcome, long? generation)
    {
        var state = section!;
        string evaluator = draft is not null ? Evaluator.IdFor(draft.Bytes) : Evaluator.V2;
        Record(operation, outcome, System.Diagnostics.Stopwatch.GetElapsedTime(state.Began).TotalMilliseconds, null, null, generation, evaluator,
            operation, "section", steps: state.Cursor, independent: draft?.Profile != state.EntryProfile);
        section = null;
    }

    private static string SectionProfileName(byte[] bytes, int assignment)
    {
        var definition = SessionSource.Parse(bytes).Definition!;
        Guard.Require((uint)assignment < (uint)definition.Assignments.Length, "DSL-PROFILE-TARGET");
        return definition.Profiles[definition.Assignments[assignment].Profile].Name;
    }

    private SectionDraftView BeginSectionDraftCore(string draftId, int assignmentIndex)
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            NativeProject.Uuid(draftId);
            Guard.Require(current is not null && draft is null && recovery is null, "DSL-DRAFT-OWNED");
            Guard.Require(!retiredDraftIds.Contains(draftId), "DSL-DRAFT-REUSED");
            byte[] bytes = CurrentBytes;
            string profile = SectionProfileName(bytes, assignmentIndex);
            retiredDraftIds.Add(draftId);
            draft = new(draftId, current!, 0, "section", profile, bytes, profile, assignmentIndex);
            StartSection(profile, bytes, profile, ThicknessIntent.KeepCurrent);
            return SectionView();
        }
    }

    // The open section draft with this id. Legacy profile recoveries are converted on ResumeRecovery.
    private SectionState RequireSection(string draftId)
    {
        Guard.Require(draft is not null && draft.Id == draftId, "DSL-CONFLICT");
        Guard.Require(section is not null && draft!.Rail == "section", "DSL-CONFLICT");
        return section!;
    }

    private SectionDraftView SectionView()
    {
        var state = section!;
        var at = state.Steps[state.Cursor];
        return new(draft!.Id, draft.Base, draft.Assignment, at.Profile, at.Profile == state.EntryProfile ? SectionScope.Shared : SectionScope.Independent,
            at.Intent, draft.Generation, state.Cursor, state.Steps.Count - 1, draft.Bytes.ToArray(), at.Report);
    }

    // Points the draft at the cursor's memento under a new generation, so an assessment of other bytes no longer matches.
    private void SyncSectionDraft(SectionState state, long generation)
    {
        var at = state.Steps[state.Cursor];
        draft = draft! with { Generation = generation, Bytes = at.Bytes.ToArray(), VertexId = at.Profile, Profile = at.Profile, Intent = at.Intent };
        var imported = state.Steps.Take(state.Cursor + 1).LastOrDefault(item => item.Report?.Import is not null);
        activeImportReport = imported?.Report!.Import;
    }

    private SectionDraftView ApplySectionStepCore(string draftId, long generation, SectionStep step)
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            var state = RequireSection(draftId);
            Guard.Require(draft!.Generation == generation && generation < 9007199254740991, "DSL-CONFLICT");
            Guard.Require(step is not null, "DSL-TARGET");
            if (step is SectionStep.StationThickness asked && StationThickness.AsksForPresent(Sections.Facts(draft.Bytes, draft.Assignment).StationThicknessRatio, asked)) return SectionView();
            var next = PatchSectionStep(draft.Bytes, state.Steps[state.Cursor].Intent, draft.Assignment, step!, BaseBytes(draft.Base));
            if (step is SectionStep.Thickness { Intent: ThicknessIntent.KeepCurrent })
                next = next with { Report = next.Report! with { DroppedThickness = StandingTarget(state) } };
            _ = ParseOwned(next.Bytes);
            state.Steps.RemoveRange(state.Cursor + 1, state.Steps.Count - state.Cursor - 1);
            state.Steps.Add(next);
            state.Cursor++;
            if (next.Report?.Import is { } replaced)
                pendingReplace = new(step is SectionStep.Replace { Scope: ReplaceScope.BlendChain } ? "chain" : "draft", replaced.Stations?.Count ?? 0,
                    replaced.MaxResidual, replaced.Basis == "own" ? "own-" + replaced.VertexCount.ToString(CultureInfo.InvariantCulture) : replaced.Basis ?? "");
            SyncSectionDraft(state, generation + 1);
            return SectionView();
        }
    }

    // The last station t/c set by a step since the Thickness curve last stood at the draft's base, or null.
    private static double? StandingTarget(SectionState state) => state.Steps.Take(state.Cursor + 1).LastOrDefault(item =>
        item.Report?.StationThickness is not null || item is { Intent: ThicknessIntent.KeepCurrent, Report.Kind: "thickness" })?.Report!.StationThickness?.After;

    private SectionDraftView MoveSectionCursor(string draftId, int delta)
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            var state = RequireSection(draftId);
            int target = state.Cursor + delta;
            if (target < 0 || target >= state.Steps.Count) return SectionView();
            state.Cursor = target;
            SyncSectionDraft(state, draft!.Generation + 1);
            return SectionView();
        }
    }

    private SessionAssessment AssessSectionCore(string draftId, long generation, CancellationToken cancellation)
    {
        if (cancellation.IsCancellationRequested)
            return new(authorityId, GeometryStatus.NotAssessed, "DSL-CANCELLED", null, null);
        try
        {
            lock (sync) { Guard.Require(!closed, "DOC-CLOSED"); RequireSection(draftId); }
            return ValidateCore(draftId, generation, cancellation);
        }
        catch (ContractError) when (cancellation.IsCancellationRequested)
        {
            return new(authorityId, GeometryStatus.NotAssessed, "DSL-CANCELLED", null, null);
        }
    }

    private string? FinishSectionCore(string operationId, SessionAssessment assessment)
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(assessment is not null, "DSL-NOT-ASSESSED");
            if (Retry(operationId, "apply:" + JsonSerializer.Serialize(assessment!.Key), out string prior)) return prior;
            Guard.Require(draft is not null, "DSL-CONFLICT");
            var state = RequireSection(draft!.Id);
            // Grain (§3.3): one accepted row per Finish whose cursor bytes differ from the base bytes; equal bytes act as Cancel.
            if (draft.Bytes.AsSpan().SequenceEqual(BaseBytes(draft.Base)))
            {
                EndSection("section.finish", "NoChange", draft.Generation);
                draft = null; recovery = null; activeImportReport = null; InvalidateEnvelopeSize();
                return null;
            }
            int steps = state.Cursor;
            bool independent = draft.Profile != state.EntryProfile;
            string id = ApplyCore(operationId, assessment);
            Record("section.finish", "OK", System.Diagnostics.Stopwatch.GetElapsedTime(state.Began).TotalMilliseconds, null, null, assessment.Key!.Generation,
                assessment.Key.Evaluator, "section.finish", "section", steps: steps, independent: independent);
            return id;
        }
    }

    // One step's pure byte patch over the cursor bytes, then the thickness refit its intent asks for. Shared-basis kinds use
    // the as-built FoilSource patches (fixtures are shared-basis until GCRT); the type kinds and per-surface Fair/Rebuild
    // dispatch to SectionEdits, whose body SPT owns (seam S-8).
    private static SectionMemento PatchSectionStep(byte[] bytes, ThicknessIntent intent, int assignment, SectionStep step, byte[] baseBytes)
    {
        var definition = SessionSource.Parse(bytes).Definition!;
        Guard.Require((uint)assignment < (uint)definition.Assignments.Length, "DSL-PROFILE-TARGET");
        var prior = definition.Profiles[definition.Assignments[assignment].Profile];
        byte[] next;
        double? achieved = null;
        ImportReport? import = null;
        SectionStepReport? delegated = null;
        StationThicknessChange? stationThickness = null;
        switch (step)
        {
            case SectionStep.Move move:
                next = MoveSectionPoint(bytes, prior, move);
                break;
            case SectionStep.Insert insert:
                Guard.Require(double.IsFinite(insert.X) && insert.X > 0 && insert.X < 1, "DSL-PROFILE-TARGET");
                if (Surface(prior, insert.Side).Points.Length >= 32) throw new ContractError("DSL-CURVE", "A surface holds at most 32 points.");
                next = FoilSource.InsertProfileKnot(bytes, prior.Name, insert.X).Source;
                break;
            case SectionStep.Delete delete:
            {
                var curve = Surface(prior, delete.Side);
                int index = Array.IndexOf(curve.Ids, delete.VertexId);
                Guard.Require(index >= 0, "DSL-PROFILE-TARGET");
                Guard.Require(index != 0 && index != curve.Points.Length - 1, "DSL-LOCK");
                if (curve.Points.Length <= 7) throw new ContractError("DSL-CURVE", "Delete would leave fewer than p + 2 = 7 vertices");
                next = FoilSource.DeleteProfileVertex(bytes, prior.Name, index).Source;
                break;
            }
            case SectionStep.Fair { Side: null } fair:
            {
                var (patched, result) = FoilSource.FairProfile(bytes, prior.Name, fair.Tolerance, fair.Ends);
                RequireFair(result);
                (next, achieved) = (patched, result.MaxDeviation);
                break;
            }
            case SectionStep.Rebuild { Side: null } rebuild:
            {
                byte[] clean = bytes;
                if (prior.Upper.Tangents.Length > 0) clean = FoilSource.WriteSideTangents(clean, prior.Name, SurfaceSide.Upper, []);
                if (prior.Lower.Tangents.Length > 0) clean = FoilSource.WriteSideTangents(clean, prior.Name, SurfaceSide.Lower, []);
                var (patched, result) = FoilSource.RebuildProfile(clean, prior.Name, rebuild.VertexCount, rebuild.Tolerance, rebuild.Ends);
                RequireFair(result);
                (next, achieved) = (patched, result.MaxDeviation);
                break;
            }
            case SectionStep.Import importStep:
                (next, import) = SectionReplace.Patch(bytes, assignment, ScopeOf(definition, assignment), SectionReplace.FromDat(importStep.Dat));
                break;
            case SectionStep.Replace replace:
                (next, import) = SectionReplace.Patch(bytes, assignment, ScopeOf(definition, assignment), replace);
                break;
            case SectionStep.MakeUnique:
                Guard.Require(definition.Assignments.Count(item => item.Profile == definition.Assignments[assignment].Profile) > 1, "DSL-PROFILE-TARGET");
                next = FoilSource.MakeIndependent(bytes, prior.Name, assignment).Source;
                break;
            case SectionStep.Thickness thickness:
                Guard.Require(thickness.Intent is ThicknessIntent.KeepCurrent or ThicknessIntent.UseSource, "DSL-TARGET");
                intent = thickness.Intent;
                next = intent == ThicknessIntent.KeepCurrent ? KeepThickness(bytes, baseBytes) : bytes;
                break;
            case SectionStep.StationThickness station:
                (next, var change) = ThicknessFit.FitStation(bytes, assignment, station);
                stationThickness = change with { IntentChanged = intent != ThicknessIntent.KeepCurrent };
                intent = ThicknessIntent.KeepCurrent;
                break;
            default:
                (next, delegated) = SectionEdits.Apply(bytes, assignment, step);
                break;
        }
        string name = SectionProfileName(next, assignment);
        if (intent == ThicknessIntent.UseSource) next = ThicknessFit.Fit(next, name);
        // m12d §5.1: the one writer of " modified", after any step but Replace (and Import, a Replace) that changed the shape.
        if (step is not (SectionStep.Replace or SectionStep.Import)) next = Provenance.MarkModified(next, name, bytes);
        var afterParsed = SessionSource.Parse(next);
        var after = afterParsed.Definition!;
        // Ruling 73 / 269 at the one step choke point: compatible-fit residual + blend capacity on candidate bytes.
        // Replace (and Import, which is a Replace) is judged once, inside SectionReplace, before its preview is offered.
        if (step is not (SectionStep.Replace or SectionStep.Import)) SectionEdits.RequireNeighbourAbscissa(definition, after, assignment);
        var profile = after.Profiles.Single(item => item.Name == name);
        var matches = Compatible.Measure(afterParsed).Matches;
        ThicknessProposal? proposal = intent == ThicknessIntent.UseSource ? ThicknessFit.Describe(next, name, baseBytes).Proposal : null;
        var report = delegated is not null
            ? delegated with { Thickness = proposal ?? delegated.Thickness, Matches = matches }
            : new SectionStepReport(SectionStepKind(step), achieved ?? FoilSource.MaxOrdinateDeviation(prior, profile),
                achieved is null ? ProfileChangeOracle : "ProfileFair.MaxDeviation", profile.Upper.Points.Length, profile.Lower.Points.Length,
                import, proposal, RowsRemoved(prior, profile), matches) { StationThickness = stationThickness };
        return new(next, name, intent, report);
    }

    // The block's scope at this station: shared when another station uses it too.
    private static SectionScope ScopeOf(Definition definition, int assignment) =>
        definition.Assignments.Count(item => item.Profile == definition.Assignments[assignment].Profile) > 1 ? SectionScope.Shared : SectionScope.Independent;

    private static byte[] MoveSectionPoint(byte[] bytes, ProfileDefinition profile, SectionStep.Move move)
    {
        var curve = Surface(profile, move.Side);
        int index = Array.IndexOf(curve.Ids, move.VertexId);
        Guard.Require(index >= 0, "DSL-PROFILE-TARGET");
        Guard.Require(index != 0 && (profile.Closure != "closed" || index != curve.Points.Length - 1), "DSL-LOCK");
        Guard.Require(double.IsFinite(move.X) && double.IsFinite(move.Y) && OrderedAt(curve, index, move.X), "DSL-PROFILE-ORDER");
        bool upper = move.Side == SurfaceSide.Upper;
        if (move.X != curve.Points[index][0])
        {
            // Shared basis until SPT: the paired vertex of the other surface takes the same abscissa (as built).
            var other = upper ? profile.Lower : profile.Upper;
            Guard.Require((uint)index < (uint)other.Points.Length, "DSL-PROFILE-TARGET");
            Guard.Require(OrderedAt(other, index, move.X), "DSL-PROFILE-ORDER");
            bytes = FoilSource.PatchProfilePoint(bytes, profile.Name, upper ? "lower" : "upper", other.Ids[index], move.X, other.Points[index][1]);
        }
        return FoilSource.PatchProfilePoint(bytes, profile.Name, upper ? "upper" : "lower", move.VertexId, move.X, move.Y);
    }

    private static bool OrderedAt(Curve curve, int index, double x) =>
        x >= (index == 0 ? double.NegativeInfinity : curve.Points[index - 1][0]) &&
        x <= (index + 1 == curve.Points.Length ? double.PositiveInfinity : curve.Points[index + 1][0]);

    private static Curve Surface(ProfileDefinition profile, SurfaceSide side) => side switch
    {
        SurfaceSide.Upper => profile.Upper,
        SurfaceSide.Lower => profile.Lower,
        _ => throw new ContractError("DSL-PROFILE-TARGET")
    };

    // As built (Validate on a fair or rebuild draft): a result outside its tolerance, or one that adds monotone pieces, is refused.
    private static void RequireFair(FairResult result)
    {
        if (!result.WithinTolerance) throw new ContractError("DSL-GEOMETRY", "Fair result exceeds tolerance");
        if (result.MonotonePiecesAfter > result.MonotonePiecesBefore) throw new ContractError("DSL-GEOMETRY", "Fair increased monotone pieces");
    }

    // Keep current thickness: the thickness channel returns to the base's ordinates.
    private static byte[] KeepThickness(byte[] bytes, byte[] baseBytes) =>
        SessionSource.Parse(baseBytes).Definition!.Curves.TryGetValue("thickness", out var channel)
            ? FoilSource.PatchChannelOrdinates(bytes, channel.Points.Select(point => point[1]).ToArray())
            : bytes;

    private static string[] RowsRemoved(ProfileDefinition before, ProfileDefinition after) =>
        before.Upper.Tangents.Select(row => row.Id).Except(after.Upper.Tangents.Select(row => row.Id))
            .Concat(before.Lower.Tangents.Select(row => row.Id).Except(after.Lower.Tangents.Select(row => row.Id))).ToArray();

    private string UndoCore(string operationId) => Move(operationId, false);
    private string RedoCore(string operationId) => Move(operationId, true);
    string Move(string op, bool forward)
    {
        lock (sync) { Guard.Require(!closed, "DOC-CLOSED");
            string payload = forward ? "redo" : "undo";
            if (Retry(op, payload, out string prior)) return prior;
            Guard.Require(draft is null && current is not null, "DSL-DRAFT-OWNED");
            string? target = forward ? redo.Count > 0 ? redo.Peek() : null : Current.Parent;
            if (target is null) { operations.Add(op, (payload, current!)); return current!; }
            var targetRow = accepted.Single(a => a.Id == target);
            var targetParsed = ParseOwned(Decode(sources.Single(s => s.Id == targetRow.SourceId).Utf8Base64Chunks));
            RequireAdmission(targetParsed, new(targetParsed.SourceHash, "", "", 0, Evaluator.IdFor(targetParsed), targetParsed.SurfaceHash!, "", ""), toleratesBudget: true);
            var cursor = new CursorRow(cursors.Count, target, payload, op);
            NativeProject.Preflight(EnvelopeCore() with { Cursors = [.. cursors, cursor] }, envelopeCap);
            if (forward) redo.Pop(); else redo.Push(current!);
            current = target; cursors.Add(cursor); operations.Add(op, (payload, target)); InvalidateEnvelopeSize(); return target;
        }
    }
    private SessionView SnapshotCore()
    {
        lock (sync) { Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(current is not null, "DOC-EMPTY");
            bool imageDirty = savedImageHash != Identity.Sha256(NativeProject.Encode(EnvelopeCore()));
            return new(current!, Current.SourceId, designs.Single(d => d.Id == Current.DesignId).SurfaceHash!, CurrentBytes, draft is null ? null : Copy(draft), CopyRecovery(recovery), draft is not null || imageDirty, imageDirty);
        }
    }
    private RecoveryRow CaptureRecoveryCore()
    {
        lock (sync) { Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(draft is not null, "DOC-NO-RECOVERY");
            // A section recovery names the base profile at the assignment at entry, which the base always holds, even
            // after a Make unique step (§3.3, F-6); its scope is derived from the recovered bytes.
            var next = section is not null && draft!.Rail == "section"
                ? new RecoveryRow(draft.Id, draft.Base, draft.Generation, "section", section.EntryProfile, Chunks(draft.Bytes), section.EntryProfile, draft.Assignment, draft.Intent)
                : new RecoveryRow(draft!.Id, draft.Base, draft.Generation, draft.Rail, draft.VertexId, Chunks(draft.Bytes), draft.Profile, draft.Assignment, draft.Intent);
            NativeProject.Preflight(EnvelopeCore() with { Recovery = next }, envelopeCap);
            recovery = next; InvalidateEnvelopeSize(); return CopyRecovery(recovery)!;
        }
    }
    private void ResumeRecoveryCore()
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(recovery is not null && draft is null && recovery.BaseAcceptedId == current, "DOC-RECOVERY-BASE");
            byte[] bytes = Decode(recovery!.Utf8Base64Chunks);
            if (recovery.Rail == "section")
            {
                // Cursor 0 on the recovered bytes with an empty inner undo (§3.3).
                string profile = SectionProfileName(bytes, recovery.Assignment);
                draft = new(recovery.DraftId, recovery.BaseAcceptedId, recovery.Generation, "section", profile, bytes, profile, recovery.Assignment, recovery.Intent);
                StartSection(recovery.Profile!, bytes, profile, recovery.Intent);
                return;
            }
            if (recovery.Profile is not null)
            {
                string entryProfile = SectionProfileName(BaseBytes(recovery.BaseAcceptedId), recovery.Assignment);
                string profile = SectionProfileName(bytes, recovery.Assignment);
                draft = new(recovery.DraftId, recovery.BaseAcceptedId, recovery.Generation, "section", profile, bytes,
                    profile, recovery.Assignment, recovery.Intent);
                StartSection(entryProfile, bytes, profile, recovery.Intent);
                return;
            }
            draft = new(recovery.DraftId, recovery.BaseAcceptedId, recovery.Generation, recovery.Rail, recovery.VertexId, bytes, recovery.Profile, recovery.Assignment, recovery.Intent);
        }
    }
    private void DiscardRecoveryCore() { lock (sync) { Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(draft is null, "DSL-DRAFT-OWNED"); recovery = null; InvalidateEnvelopeSize(); } }
    static RecoveryRow? CopyRecovery(RecoveryRow? r) => r is null ? null : r with { Utf8Base64Chunks = r.Utf8Base64Chunks.ToArray() };
    private Envelope EnvelopeCore()
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            return new(RunRecord.Format(runs.Count, experiments.Count, HasSetup, HasCfd, HasNotebook, HasOptimizations, HasStudio), projectId, sources.Select(s => s with { Utf8Base64Chunks = s.Utf8Base64Chunks.ToArray() }).ToArray(), designs.ToArray(), accepted.ToArray(), cursors.ToArray(), CopyRecovery(recovery))
            { Analysis = AnalysisCore(), Experiments = ExperimentsOrNull(), Setup = SetupOrNull(), Cfd = CfdOrNull(), Notebook = NotebookOrNull(), Optimizations = OptimizationsOrNull(), Studio = StudioOrNull() };
        }
    }
    private byte[] SaveImageCore()
    {
        lock (sync) { Guard.Require(!closed, "DOC-CLOSED");
            int pinned = PruneRunsAtSave();
            PreflightWithPinReport("save-image", EnvelopeCore());
            byte[] image = NativeProject.Encode(EnvelopeCore()); encodedEnvelopeBytes = image.Length; string hash = Identity.Sha256(image);
            // Ruling 251: every save of a document with runs emits the pinned-run count and the image's byte size.
            // "captured": the image exists, whether it is written is the store.save event.
            if (runs.Count > 0) RecordCompareEvent("captured", null, new CompareEvent { Records = discrepancies.Count, PinnedRuns = pinned, DocumentBytes = image.Length }, "analysis.save");
            Guard.Require(capturedSaveHashes.Contains(hash) || capturedSaveHashes.Count < 256, "DOC-SAVE-PENDING");
            capturedSaveHashes.Add(hash); return image;
        }
    }
    private void AcknowledgeSavedCore(byte[] image)
    {
        lock (sync) { Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(image.Length <= NativeProject.MaxBytes, "DOC-SIZE");
            string hash = Identity.Sha256(image.ToArray());
            Guard.Require(capturedSaveHashes.Remove(hash), "DOC-SAVE-CAPTURE");
            savedImageHash = hash;
            if (current is null) winglessImageHash = hash;
        }
    }
    private void ReopenCore(byte[] image)
    {
        lock (sync) { Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(current is null, "DOC-SESSION-NOT-EMPTY"); var env = NativeProject.Read(image);
            if (env.Accepted.Length == 0)
            {
                projectId = env.ProjectId;
                LoadStudio(env.Studio);
                byte[] winglessEncoded = NativeProject.Encode(EnvelopeCore());
                savedImageHash = winglessImageHash = Identity.Sha256(winglessEncoded);
                encodedEnvelopeBytes = winglessEncoded.Length;
                return;
            }
            var replay = NativeProject.Replay(env); var active = env.Accepted.Single(a => a.Id == replay.Current);
            var p = ParseOwned(Decode(env.Sources.Single(s => s.Id == active.SourceId).Utf8Base64Chunks));
            var key = new SessionBinding(p.SourceHash, "", "", 0, Evaluator.IdFor(p), p.SurfaceHash!, "", "");
            RequireAdmission(p, key, toleratesBudget: true);
            projectId = env.ProjectId;
            sources.AddRange(env.Sources); designs.AddRange(env.Designs); accepted.AddRange(env.Accepted); cursors.AddRange(env.Cursors); recovery = env.Recovery;
            LoadRuns(env.Analysis);
            LoadExperiments(env.Experiments);
            LoadSetup(env.Setup);
            LoadCfd(env.Cfd);
            LoadNotebook(env.Notebook);
            LoadOptimizations(env.Optimizations);
            LoadStudio(env.Studio);
            current = replay.Current;
            foreach (var row in accepted) if (row.Edit is not null) retiredDraftIds.Add(row.Edit.DraftId);
            if (recovery is not null) retiredDraftIds.Add(recovery.DraftId);
            foreach (string id in replay.Redo.Reverse()) redo.Push(id);
            foreach (var c in cursors)
            {
                if (c.Reason is "undo" or "redo") operations[c.OperationId] = (c.Reason, c.Target);
                else
                {
                    var a = env.Accepted.Single(a => a.Id == c.Target);
                    var d = env.Designs.Single(d => d.Id == a.DesignId);
                    string payload = c.Reason == "open"
                        ? "open:" + a.SourceId
                        : a.Edit?.Rail == "assistant-edit"
                            ? "assistant-edit:" + a.SourceId
                        : a.Edit?.Rail is "dimension" or "station-add" or "station-remove" or "station-match"
                            ? Fingerprint(a.Edit, a.Parent, a.SourceId)
                            : a.Edit?.Rail is "point-type" or "tangent-kind" or "tip-tangent" or "tip-radius" or "tip-cap" or "tip-corner" or "tip-corner-shape"
                                ? Fingerprint(a.Edit, a.Parent, a.SourceId, a.Edit.Curve ?? "")
                            : "apply:" + JsonSerializer.Serialize(new SessionBinding(a.SourceId, a.Parent!, a.Edit!.DraftId, a.Edit.Generation, d.Evaluator, d.SurfaceHash!, a.Edit.Rail, a.Edit.VertexId));
                    operations[c.OperationId] = (payload, c.Target);
                }
            }
            // Dirty-state identity is independent of original on-disk formatting/conflict token.
            byte[] encoded = NativeProject.Encode(EnvelopeCore());
            savedImageHash = Identity.Sha256(encoded);
            encodedEnvelopeBytes = encoded.Length;
        }
    }

    #region Analysis runs
    // ADR-0011: runs are append-only facts beside the accepted revisions. Recording one is not an edit: it never touches
    // the cursor or the redo stack, and it makes the document dirty only because the saved image now differs.
    readonly List<AnalysisRun> runs = [];
    readonly List<DiscrepancyRecord> discrepancies = [];
    readonly List<PolarSample> polarSamples = [];
    readonly List<PrunedRun> prunedRuns = [];
    // simplify: the system clock stamps tombstones only (prunedAt is never compared or keyed). Upgrade trigger: a test
    // or a reader that asserts a prune time needs a TimeProvider seam here.
    readonly TimeProvider pruneClock = TimeProvider.System;
    /// <summary>Retention keeps this many runs per tier beyond the reachable ones (ADR-0011 §7).</summary>
    public const int RetainedOthersPerTier = 20;

    /// <summary>
    /// Appends one run row (ADR-0011 §3, §8). The checks and the append are one step under the session lock: the row's
    /// hashes must match what it holds, it must name an accepted revision and that revision's surface, its id must be
    /// new, a key may hold one Completed row, and the document must stay within its size. Refused after close.
    /// </summary>
    public void RecordRun(AnalysisRun run) => Run("record-run", () => { RecordRunCore(run); return true; });

    /// <summary>Every stored run in document order, each with its integrity recomputed now, and the tombstones.</summary>
    public RunLedger ReadRuns() => Run("read-runs", ReadRunsCore);

    /// <summary>
    /// The accepted source bytes of a revision this session holds (its accepted history, which undo and redo only move a cursor
    /// over, and a reopened native file's envelope). Null when the id names no held revision: never another revision's bytes.
    /// Read-only; nothing is stored or changed.
    /// </summary>
    public byte[]? AcceptedSourceOf(string acceptedId) => Run("accepted-source-of", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            var row = accepted.Find(item => item.Id == acceptedId);
            return row is null ? null : BaseBytes(row.Id);
        }
    });

    /// <summary>The ordinal and edit rail of an accepted revision (design §18.5 G-T1).</summary>
    public RevisionLabel RevisionOf(string acceptedId) => Run("revision-of", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            int index = accepted.FindIndex(row => row.Id == acceptedId);
            Guard.Require(index >= 0, "DOC-REFERENCE");
            return new RevisionLabel(index + 1, accepted[index].Edit?.Rail);
        }
    });

    /// <summary>Resolves an accepted revision by <c>rN</c> ordinal label (for example <c>r1</c>, <c>2</c>) or exact <c>AcceptedId</c>.</summary>
    public (string AcceptedId, int Ordinal, string SurfaceHash, byte[] Source)? AcceptedByLabel(string? label) => Run("accepted-by-label", () =>
    {
        if (string.IsNullOrWhiteSpace(label)) return ((string, int, string, byte[])?)null;
        string trimmed = label.Trim();
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            int byId = accepted.FindIndex(row => string.Equals(row.Id, trimmed, StringComparison.OrdinalIgnoreCase));
            if (byId >= 0)
            {
                var found = accepted[byId];
                string surfHash = designs.FirstOrDefault(d => d.Id == found.DesignId)?.SurfaceHash ?? "";
                return (found.Id, byId + 1, surfHash, BaseBytes(found.Id));
            }

            string ordToken = trimmed.StartsWith("r", StringComparison.OrdinalIgnoreCase) ? trimmed[1..] : trimmed;
            if (int.TryParse(ordToken, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int ord) &&
                ord >= 1 && ord <= accepted.Count)
            {
                var row = accepted[ord - 1];
                string surfHash = designs.FirstOrDefault(d => d.Id == row.DesignId)?.SurfaceHash ?? "";
                return (row.Id, ord, surfHash, BaseBytes(row.Id));
            }
            return null;
        }
    });

    /// <summary>
    /// The Analysis entry to the session's event queue (design §11, G-T10): <c>analysis.run</c>, <c>.toggle</c> and
    /// <c>.project</c> arrive here because <c>Record</c> is private. A closed session drops the event (no measurement).
    /// </summary>
    public void RecordAnalysisEvent(string operation, string outcome, double? durationMilliseconds, AnalysisEvent fields)
    {
        Guard.Require(operation.StartsWith("analysis.", StringComparison.Ordinal), "DSL-RANGE");
        lock (sync)
        {
            if (closed) return;
            if (events.Count == 256) events.Dequeue();
            events.Enqueue(new SessionEvent(eventSequence++, operation, outcome, durationMilliseconds, null, null, trace.Value,
                null, null, sources.Count, accepted.Count, operation) { Analysis = fields });
        }
    }

    private void RecordRunCore(AnalysisRun run)
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(current is not null, "DOC-EMPTY");
            var prospective = new AnalysisRecords([.. runs, run], polarSamples.ToArray(), prunedRuns.ToArray(), DiscrepanciesOrNull());
            RunRecord.CheckStore(prospective, AcceptedExists, AcceptedOrdinal);
            Guard.Require(RunRecord.Verify(run) && SurfaceMatches(run), "DOC-INTEGRITY");
            int bytes = PreflightWithPinReport("record-run", EnvelopeCore() with { Format = RunRecord.Format(runs.Count + 1, experiments.Count, HasSetup, HasCfd, HasNotebook, HasOptimizations, HasStudio), Analysis = prospective });
            runs.Add(run);
            encodedEnvelopeBytes = bytes;
        }
    }

    private RunLedger ReadRunsCore()
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            var stored = runs.Select(run => new StoredRun(run,
                RunRecord.Verify(run) && SurfaceMatches(run) ? RunIntegrity.Intact : RunIntegrity.PayloadFailedCheck)).ToArray();
            return new RunLedger(stored, prunedRuns.ToArray());
        }
    }

    private bool AcceptedExists(string acceptedId) => accepted.Any(row => row.Id == acceptedId);

    // The run claims the surface of the revision it names; a claim the revision does not hold fails the run's check.
    private bool SurfaceMatches(AnalysisRun run)
    {
        var row = accepted.SingleOrDefault(item => item.Id == run.Inputs.AcceptedId);
        return row is not null && designs.Single(design => design.Id == row.DesignId).SurfaceHash == run.Inputs.SurfaceHash;
    }

    private AnalysisRecords? AnalysisCore() =>
        runs.Count == 0 ? null : new AnalysisRecords(runs.ToArray(), polarSamples.ToArray(), prunedRuns.ToArray(), DiscrepanciesOrNull());

    // Omitted from the document when empty, so a document with no record keeps its bytes (design a3d-compare.md 1.8).
    private IReadOnlyList<DiscrepancyRecord>? DiscrepanciesOrNull() => discrepancies.Count == 0 ? null : discrepancies.ToArray();

    // The 1-based accepted-row ordinal (r1 is the open), null when the id names no accepted row.
    private int? AcceptedOrdinal(string acceptedId)
    {
        int index = accepted.FindIndex(row => row.Id == acceptedId);
        return index < 0 ? null : index + 1;
    }

    private void LoadRuns(AnalysisRecords? records)
    {
        if (records is null) return;
        runs.AddRange(records.Runs); polarSamples.AddRange(records.PolarSamples); prunedRuns.AddRange(records.Pruned);
        if (records.Discrepancies is { } loaded) discrepancies.AddRange(loaded);
    }

    /// <summary>The Discrepancy records in document order (canonical orientation), as stored. Integrity is the reader's to judge (Compare.Verify).</summary>
    public IReadOnlyList<DiscrepancyRecord> ReadDiscrepancies() => Run("read-discrepancies", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            return (IReadOnlyList<DiscrepancyRecord>)discrepancies.ToArray();
        }
    });

    /// <summary>
    /// Records one comparison, or reads the earlier one. The record arrives in canonical orientation (the caller orients with
    /// <see cref="DiscrepancyRecords.AFirst"/> and builds the lines with Compare). Under the lock: the key is looked up and a hit
    /// returns the stored record and writes nothing, so the document is not made dirty; a miss is checked against the store
    /// invariants and the size cap and appended. Every call emits <c>analysis.compare</c> with its outcome.
    /// </summary>
    public DiscrepancyOutcome RecordDiscrepancy(DiscrepancyRecord record) => Run("record-discrepancy", () =>
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        string outcome = "refused";
        CompareEvent? fields = null;
        try
        {
            lock (sync)
            {
                Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(current is not null, "DOC-EMPTY");
                string key = DiscrepancyRecords.Key(record);
                var hit = discrepancies.FirstOrDefault(stored => DiscrepancyRecords.Key(stored) == key);
                if (hit is not null)
                {
                    outcome = "read";
                    fields = CompareFields(hit, discrepancies.Count);
                    return new DiscrepancyOutcome(hit, false);
                }
                var prospective = new AnalysisRecords(runs.ToArray(), polarSamples.ToArray(), prunedRuns.ToArray(), [.. discrepancies, record]);
                RunRecord.CheckStore(prospective, AcceptedExists, AcceptedOrdinal);
                int bytes = PreflightWithPinReport("record-discrepancy", EnvelopeCore() with { Analysis = prospective });
                discrepancies.Add(record);
                encodedEnvelopeBytes = bytes;
                outcome = "recorded";
                fields = CompareFields(record, discrepancies.Count);
                return new DiscrepancyOutcome(record, true);
            }
        }
        catch (ContractError error) { outcome = error.Code; throw; }
        finally
        {
            RecordCompareEvent(outcome == "recorded" || outcome == "read" ? outcome : "refused",
                System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                (fields ?? new CompareEvent()) with { Records = fields?.Records ?? discrepancies.Count });
        }
    });

    // Test seam only: counts full envelope encodes performed inside CompareFields so tests can prove cache hits without timing flakes.
    internal int CompareFieldsEncodeCount { get; private set; }

    // The document size is measured by encoding the image the next save would capture (cached under sync until any envelope
    // field mutates); a failed encode stays null ("not recorded").
    private CompareEvent CompareFields(DiscrepancyRecord record, int count)
    {
        int? bytes = encodedEnvelopeBytes;
        if (bytes is null)
        {
            try
            {
                CompareFieldsEncodeCount++;
                bytes = NativeProject.Encode(EnvelopeCore()).Length;
                encodedEnvelopeBytes = bytes;
            }
            catch (ContractError) { }
        }
        return new()
        {
            BaseTier = runs.FirstOrDefault(run => run.RunId == record.BaseRunId)?.Tier,
            ComparedTier = runs.FirstOrDefault(run => run.RunId == record.ComparedRunId)?.Tier,
            Records = count,
            PinnedRuns = KeepPlan().Pinned,
            DocumentBytes = bytes
        };
    }

    /// <summary>
    /// The Compare entry to the session's event queue (design a3d-compare.md 6.1): <c>analysis.compare</c> and the save-time
    /// report arrive here because <c>Record</c> is private. Outcome: recorded, read, blocked-reference, blocked-point,
    /// blocked-water or refused. A closed session drops the event.
    /// </summary>
    public void RecordCompareEvent(string outcome, double? durationMilliseconds, CompareEvent fields, string operation = "analysis.compare")
    {
        Guard.Require(operation.StartsWith("analysis.", StringComparison.Ordinal), "DSL-RANGE");
        lock (sync)
        {
            if (closed) return;
            if (events.Count == 256) events.Dequeue();
            events.Enqueue(new SessionEvent(eventSequence++, operation, outcome, durationMilliseconds, null, null, trace.Value,
                null, null, sources.Count, accepted.Count, operation) { Compare = fields });
        }
    }

    // The size preflight. A DOC-SIZE refusal in a document that holds records is emitted with its pinned-run count, so it can
    // be told apart from an ordinary size refusal (Ruling 251).
    private int PreflightWithPinReport(string operation, Envelope prospective)
    {
        try { return NativeProject.PreflightBytes(prospective, envelopeCap); }
        catch (ContractError error) when (error.Code == "DOC-SIZE" && discrepancies.Count > 0)
        {
            RecordCompareEvent("DOC-SIZE", null, new CompareEvent { Records = discrepancies.Count, PinnedRuns = KeepPlan().Pinned }, "analysis.size");
            throw;
        }
    }

    /// <summary>
    /// Retention at save (ADR-0011 §7). Kept: every run on a surface Undo or Redo can reach (the current revision, its
    /// ancestors and the redo stack); the latest <see cref="RetainedOthersPerTier"/> other runs per tier in document
    /// order; the latest Failed row per key. The rest leave a tombstone, so a key that comes back reads "pruned".
    /// Reachability is ruled (Data &amp; Persistence Architect, STO clearance 2026-10-04; ADR-0011 §7): the surfaces of
    /// the current revision, its parent chain and every redo-stack id (<see cref="ReachableSurfaces"/>), because those
    /// are the only revisions a session can return to: Undo walks parents (<c>Move</c>), reopen rebuilds the redo stack
    /// from the cursors (<c>ReopenCore</c>, <see cref="NativeProject.Replay"/>), and a recovery resumes only on the
    /// current revision (<c>ResumeRecoveryCore</c>). Condition C1: a later feature that opens a revision outside
    /// Undo/Redo (a history jump) widens <see cref="ReachableSurfaces"/> in the same change. A3d Compare meets C1 without
    /// widening it: Compare reads the stored runs and opens no revision outside Undo/Redo, and a run a Discrepancy record
    /// references is kept by its run id, on top of the quota (the record names the run, never the surface). Records are
    /// never pruned in A3d and nothing unpins a run (Ruling 251).
    /// </summary>
    private int PruneRunsAtSave()
    {
        if (runs.Count == 0) return 0;
        var (keep, pinned, keys) = KeepPlan();
        if (keep.All(kept => kept)) return pinned;
        var now = pruneClock.GetUtcNow();
        var kept = new List<AnalysisRun>();
        int pruned = 0;
        for (int i = 0; i < runs.Count; i++)
        {
            if (keep[i]) { kept.Add(runs[i]); continue; }
            prunedRuns.Add(new PrunedRun(runs[i].RunId, keys[i], now)); pruned++;
        }
        runs.Clear(); runs.AddRange(kept); InvalidateEnvelopeSize();
        // "planned": the prune is part of the captured image; whether that image was saved is the store.save event's
        // outcome, so this event never claims a completed save.
        RecordAnalysisEvent("analysis.prune", "planned", null, new AnalysisEvent { Pruned = pruned });
        return pinned;
    }

    // Which runs a save keeps, and how many are kept only because a Discrepancy record references them (Ruling 251's
    // pinnedRuns). Pure: nothing is changed here. The record names a run by id, so its surface need not be reachable.
    private (bool[] Keep, int Pinned, string[] Keys) KeepPlan()
    {
        var reachable = ReachableSurfaces();
        var keys = runs.Select(RunRecord.RecomputedKey).ToArray();
        var keep = new bool[runs.Count];
        for (int i = 0; i < runs.Count; i++) keep[i] = reachable.Contains(runs[i].Inputs.SurfaceHash);
        // Referenced runs are marked before the per-tier quota, so they never take a quota slot (Ruling 251, Ruling 271 DR-SWP-2).
        var referenced = discrepancies.SelectMany(record => new[] { record.BaseRunId, record.ComparedRunId }).ToHashSet(StringComparer.Ordinal);
        foreach (var exp in experiments)
        {
            if (exp.IsArchived) continue;
            foreach (string runId in exp.SelectedCompletedRunIds()) referenced.Add(runId);
        }
        int pinned = 0;
        for (int i = 0; i < runs.Count; i++)
            if (!keep[i] && referenced.Contains(runs[i].RunId)) { keep[i] = true; pinned++; }
        foreach (var tier in runs.Select((run, index) => (run, index)).Where(item => !keep[item.index]).GroupBy(item => item.run.Tier))
            foreach (var (_, index) in tier.TakeLast(RetainedOthersPerTier)) keep[index] = true;
        var latestFailed = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < runs.Count; i++) if (runs[i].Outcome is RunOutcome.Failed) latestFailed[keys[i]] = i;
        foreach (int index in latestFailed.Values) keep[index] = true;
        return (keep, pinned, keys);
    }

    private HashSet<string> ReachableSurfaces()
    {
        var revisions = new HashSet<string>(redo, StringComparer.Ordinal);
        for (string? id = current; id is not null; id = accepted.Single(row => row.Id == id).Parent) revisions.Add(id);
        return accepted.Where(row => revisions.Contains(row.Id))
            .Select(row => designs.Single(design => design.Id == row.DesignId).SurfaceHash).ToHashSet(StringComparer.Ordinal);
    }

    // ---- Area 4 Local-tier sweeps (Ruling 271) ----
    readonly List<SweepExperiment> experiments = [];

    private IReadOnlyList<SweepExperiment>? ExperimentsOrNull() => experiments.Count == 0 ? null : experiments.ToArray();

    private void LoadExperiments(IReadOnlyList<SweepExperiment>? loaded)
    {
        if (loaded is null) return;
        experiments.AddRange(loaded);
    }

    private string? AcceptedSurfaceHash(string acceptedId)
    {
        var row = accepted.SingleOrDefault(item => item.Id == acceptedId);
        return row is null ? null : designs.Single(design => design.Id == row.DesignId).SurfaceHash;
    }

    /// <summary>
    /// Read-only snapshot of the active Goal state for Area 4 sweeps (Ruling 271 &amp; Ruling 272 DR-SET-1).
    /// Returns null when the document carries no Goal state yet.
    /// </summary>
    public GoalStateSweepSnapshot? CurrentGoalSweepSnapshot() => Run("current-goal-sweep-snapshot", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            return goalStates.Count == 0 ? null : goalStates[^1].ToSweepSnapshot();
        }
    });

    /// <summary>Measured serialized byte size of the current save image (for sweep storage headroom, IO1).</summary>
    public int DocumentBytes()
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            if (encodedEnvelopeBytes is { } cached) return cached;
            int bytes = NativeProject.Encode(EnvelopeCore()).Length;
            encodedEnvelopeBytes = bytes;
            return bytes;
        }
    }

    /// <summary>Every stored sweep experiment in document order, with its hash integrity recomputed now.</summary>
    public IReadOnlyList<StoredSweepExperiment> ReadExperiments() => Run("read-experiments", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            return (IReadOnlyList<StoredSweepExperiment>)experiments.Select(exp => new StoredSweepExperiment(exp,
                SweepRecords.Verify(exp) && AcceptedSurfaceHash(exp.Definition.DesignRef.AcceptedId) == exp.Definition.DesignRef.SurfaceHash
                    ? SweepIntegrity.Intact
                    : SweepIntegrity.PayloadFailedCheck)).ToArray();
        }
    });

    /// <summary>Appends a new sweep experiment (Draft or Queued) after validating all structural and integrity invariants.</summary>
    public void RecordExperiment(SweepExperiment experiment) => Run("record-experiment", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(current is not null, "DOC-EMPTY");
            Guard.Require(experiment is not null && SweepRecords.Verify(experiment), "DOC-INTEGRITY");
            SweepExperiment[] prospective = [.. experiments, experiment!];
            SweepRecords.Check(prospective, AnalysisCore(), AcceptedExists, AcceptedSurfaceHash);
            int bytes = PreflightWithPinReport("record-experiment",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, prospective.Length, HasSetup, HasCfd, HasNotebook, HasOptimizations, HasStudio), Experiments = prospective });
            experiments.Add(experiment!);
            encodedEnvelopeBytes = bytes;
            return true;
        }
    });

    /// <summary>Updates a Draft sweep experiment before Queue. Refuses any Queued experiment (XS-03).</summary>
    public void UpdateDraftExperiment(SweepExperiment updated) => Run("update-draft-experiment", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(current is not null, "DOC-EMPTY");
            Guard.Require(updated is not null && SweepRecords.Verify(updated), "DOC-INTEGRITY");
            int idx = experiments.FindIndex(item => item.Id == updated!.Id);
            Guard.Require(idx >= 0, "DOC-REFERENCE");
            // XS-03: once Queued, Definition, Cases, DesignRef, GoalStateRef, and BackendPin are immutable.
            Guard.Require(!experiments[idx].IsQueued, "DOC-SCHEMA");
            var prospective = experiments.ToArray();
            prospective[idx] = updated!;
            SweepRecords.Check(prospective, AnalysisCore(), AcceptedExists, AcceptedSurfaceHash);
            int bytes = PreflightWithPinReport("update-draft-experiment",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, prospective.Length, HasSetup, HasCfd, HasNotebook, HasOptimizations, HasStudio), Experiments = prospective });
            experiments[idx] = updated!;
            encodedEnvelopeBytes = bytes;
            return true;
        }
    });

    /// <summary>Appends one lifecycle event (Queued, CancelRequested, Archived) to an existing sweep experiment.</summary>
    public void AppendSweepEvent(string experimentId, ExperimentEvent ev, BackendPin? backendPin = null) => Run("append-sweep-event", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(current is not null, "DOC-EMPTY");
            int idx = experiments.FindIndex(item => item.Id == experimentId);
            Guard.Require(idx >= 0, "DOC-REFERENCE");
            var existing = experiments[idx];
            var nextPin = ev.Kind == SweepEventKind.Queued ? (backendPin ?? existing.BackendPin) : existing.BackendPin;
            var updated = existing with { BackendPin = nextPin, Events = [.. existing.Events, ev] };
            var prospective = experiments.ToArray();
            prospective[idx] = updated;
            SweepRecords.Check(prospective, AnalysisCore(), AcceptedExists, AcceptedSurfaceHash);
            int bytes = PreflightWithPinReport("append-sweep-event",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, prospective.Length, HasSetup, HasCfd, HasNotebook, HasOptimizations, HasStudio), Experiments = prospective });
            experiments[idx] = updated;
            encodedEnvelopeBytes = bytes;
            return true;
        }
    });

    /// <summary>Appends one execution attempt to a Queued, non-archived sweep experiment (append-only, never overwrites).</summary>
    public void RecordSweepAttempt(string experimentId, SweepAttempt attempt) => Run("record-sweep-attempt", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(current is not null, "DOC-EMPTY");
            int idx = experiments.FindIndex(item => item.Id == experimentId);
            Guard.Require(idx >= 0, "DOC-REFERENCE");
            var existing = experiments[idx];
            Guard.Require(existing.IsQueued && !existing.IsArchived, "DOC-SCHEMA");
            var updated = existing with { Attempts = [.. existing.Attempts, attempt] };
            var prospective = experiments.ToArray();
            prospective[idx] = updated;
            SweepRecords.Check(prospective, AnalysisCore(), AcceptedExists, AcceptedSurfaceHash);
            int bytes = PreflightWithPinReport("record-sweep-attempt",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, prospective.Length, HasSetup, HasCfd, HasNotebook, HasOptimizations, HasStudio), Experiments = prospective });
            experiments[idx] = updated;
            encodedEnvelopeBytes = bytes;
            return true;
        }
    });

    /// <summary>Normal-path sweep telemetry entry (docs/design/local-sweeps.md §6, IO1–IO12). Closed session drops.</summary>
    public void RecordSweepEvent(string operation, string outcome, double? durationMilliseconds, SweepTelemetry fields)
    {
        Guard.Require(operation.StartsWith("sweep.", StringComparison.Ordinal), "DSL-RANGE");
        lock (sync)
        {
            if (closed) return;
            if (events.Count == 256) events.Dequeue();
            events.Enqueue(new SessionEvent(eventSequence++, operation, outcome, durationMilliseconds, null, null, trace.Value,
                null, null, sources.Count, accepted.Count, operation) { Sweep = fields });
        }
    }
    #endregion

    #region Area 1 Setup & Goal State
    // Ruling 272 (DR-SET-1..4): append-only SetupBriefVersion, GoalStateVersion, and DrcExclusion facts stored in
    // Envelope.Setup. Writers: Seed, UpdateGoalState, RecordDrcExclusion. Derived readers: RecipeStatus, CurrentGoalSweepSnapshot.
    readonly List<SetupBriefVersion> setupBriefs = [];
    readonly List<GoalStateVersion> goalStates = [];
    readonly List<DrcExclusion> drcExclusions = [];

    private bool HasSetup => setupBriefs.Count > 0 || goalStates.Count > 0 || drcExclusions.Count > 0;

    private SetupRecords? SetupOrNull() => HasSetup
        ? new SetupRecords(setupBriefs.ToArray(), goalStates.ToArray(), drcExclusions.ToArray())
        : null;

    private void LoadSetup(SetupRecords? loaded)
    {
        setupBriefs.Clear();
        goalStates.Clear();
        drcExclusions.Clear();
        if (loaded is null) return;
        setupBriefs.AddRange(loaded.Briefs);
        goalStates.AddRange(loaded.GoalStates);
        drcExclusions.AddRange(loaded.DrcExclusions);
    }

    private bool DesignExists(string designId) => designs.Any(d => d.Id == designId);

    /// <summary>Returns a defensive copy of the stored Area 1 Setup records, or null if none exist.</summary>
    public SetupRecords? ReadSetup() => Run("read-setup", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            return SetupOrNull();
        }
    });

    /// <summary>Derives starter-recipe link status strictly from accepted history and briefs (zero shadow flag, GEO-04).</summary>
    public RecipeProvenanceStatus RecipeStatus() => Run("recipe-status", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            return SetupStore.DeriveRecipeStatus(current, accepted, setupBriefs);
        }
    });

    /// <summary>
    /// Seeds a new design (on an empty session) or re-seeds an existing document (appending a new accepted revision
    /// with <c>edit.rail = "seed"</c>, preserving all prior revisions and marking earlier runs Historical via run-key
    /// inequality, SET-03 / ANA-07). Enforces <c>SETUP-FLAGGED-UNACK</c>, <c>TipChord</c>, <c>Geometry.Assess == Certified</c>,
    /// and atomic <c>DOC-SIZE</c> preflight before mutating session state.
    /// </summary>
    public SetupSeedOutcome Seed(SetupSeedRequest request, string operationId) => Run("setup.seed", () =>
    {
        ArgumentNullException.ThrowIfNull(request);
        NativeProject.Uuid(operationId);
        var totalTimer = System.Diagnostics.Stopwatch.StartNew();

        var resolution = DisciplinePresets.ResolvePurpose(request.Purpose);
        var preset = resolution.Preset;
        var softTargets = request.SoftTargets ?? DisciplinePresets.DefaultSoftTargets(preset);
        SetupStore.CheckSoftTargets(softTargets);

        // Enforce mandatory Flagged acknowledgement gate (SET-04, CAT-03, COPY-39).
        var requiredFlags = DisciplinePresets.FlaggedFor(resolution);
        IReadOnlyList<FlaggedAcknowledgement> acks;
        if (request.AcknowledgeAllFlagged)
        {
            acks = requiredFlags.Select(f => new FlaggedAcknowledgement(f.FieldPath, f.Label, f.Source)).ToArray();
        }
        else
        {
            acks = request.FlaggedAcknowledgements?.ToArray() ?? [];
            if (requiredFlags.Count > 0)
            {
                var ackedPaths = new HashSet<string>(acks.Select(a => a.FieldPath), StringComparer.Ordinal);
                var missing = requiredFlags.Where(f => !ackedPaths.Contains(f.FieldPath)).ToArray();
                if (missing.Length > 0)
                    throw new ContractError("SETUP-FLAGGED-UNACK",
                        $"Flagged — {missing[0].Source} · Acknowledge to continue");
            }
        }

        // Resolve admitted GEN catalog profile and fallback disclosure (DR-SET-4).
        var catalog = Catalog.Load();
        string requestedProfileId = string.IsNullOrWhiteSpace(request.ProfileId) ? preset.GenFallbackProfileId : request.ProfileId.Trim();
        var genEntry = catalog.FirstOrDefault(e => string.Equals(e.Id, requestedProfileId, StringComparison.OrdinalIgnoreCase))
            ?? throw new ContractError("CAT-UNAVAILABLE", $"Catalog profile '{requestedProfileId}' is not available.");
        if (genEntry.DisabledReason is not null || genEntry.Coordinates is null)
            throw new ContractError("CAT-UNAVAILABLE", genEntry.DisabledReason ?? $"Profile '{requestedProfileId}' is unavailable.");

        string? preferredId = string.Equals(requestedProfileId, preset.GenFallbackProfileId, StringComparison.OrdinalIgnoreCase)
            ? preset.PreferredProfileId
            : genEntry.Id;
        string? fallbackReason = string.Equals(preferredId, genEntry.Id, StringComparison.OrdinalIgnoreCase)
            ? null
            : preset.FallbackReason;

        double defaultK = RecipeSeeder.Kappa(preset.Taper);
        double defaultSpan = Math.Sqrt(preset.TargetAreaSquareMeters * preset.TargetAspectRatio);
        double defaultRoot = Math.Sqrt(preset.TargetAreaSquareMeters / preset.TargetAspectRatio) / defaultK;

        var solveInput = new RecipeSolveInput(
            SoftTargets: softTargets,
            DefaultSpanMeters: defaultSpan,
            DefaultRootChordMeters: defaultRoot,
            AnhedralDeg: request.AnhedralDeg ?? preset.AnhedralDeg,
            WashoutDeg: request.WashoutDeg ?? preset.WashoutDeg,
            RootThicknessRatio: request.RootThicknessRatio ?? preset.RootThicknessRatio,
            SweepQuarterChordDeg: 0.0,
            ProfileId: genEntry.Id,
            PreferredProfileId: preferredId,
            FallbackReason: fallbackReason);

        var solved = RecipeSeeder.Solve(solveInput);
        byte[] foilBytes = RecipeSeeder.EmitFoilDsl(solved.Recipe, genEntry, preset.Name);

        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(draft is null && recovery is null, "DSL-DRAFT-OWNED");
            Guard.Require(!retiredDraftIds.Contains(operationId), "DSL-DRAFT-REUSED");

            var parsed = ParseOwned(foilBytes);
            byte[] candidate = FoilSource.MaterializeIds(parsed);
            parsed = ParseOwned(candidate);

            bool isReseed = current is not null;
            string briefId = Guid.NewGuid().ToString("D");
            string goalId = Guid.NewGuid().ToString("D");
            string acceptedId = Guid.NewGuid().ToString("D");

            // Check TipChord minimum (Ruling 93): seeded wings must always satisfy TipChord.Meets directly.
            var def = parsed.Definition!;
            double emittedRoot = RootChordMeters(def);
            double emittedTip = TipChordMeters(def);
            if (!TipChord.Meets(emittedTip, emittedRoot))
                throw new ContractError(TipChord.RefusalCode, TipChord.TypedRefusalReason(emittedRoot));

            // Certify geometry via Geometry.Assess before any commit (DATA-E).
            var assessTimer = System.Diagnostics.Stopwatch.StartNew();
            var bindingKey = isReseed
                ? new SessionBinding(parsed.SourceHash, current!, operationId, 0, Evaluator.IdFor(parsed), parsed.SurfaceHash!, "seed", briefId)
                : new SessionBinding(parsed.SourceHash, "", "", 0, Evaluator.IdFor(parsed), parsed.SurfaceHash!, "", "");
            var assessment = AssessOwned(parsed);
            assessTimer.Stop();
            RequireCertified(bindingKey, assessment);

            string? parentAccepted = current;
            string? priorDesign = current is null ? null : Current.DesignId;
            string designId = priorDesign is not null && designs.Single(d => d.Id == priorDesign).SurfaceHash! == parsed.SurfaceHash!
                ? priorDesign
                : Guid.NewGuid().ToString("D");

            var nextDesigns = designs.ToList();
            var nextSources = sources.ToList();
            if (!nextDesigns.Any(d => d.Id == designId))
                nextDesigns.Add(new(designId, priorDesign, parsed.SurfaceHash!, Evaluator.IdFor(parsed)));
            if (!nextSources.Any(s => s.Id == parsed.SourceHash))
                nextSources.Add(new(parsed.SourceHash, Chunks(parsed.Source)));

            EditReceipt? receipt = isReseed ? new EditReceipt(operationId, 0, "seed", briefId) : null;
            var acceptedRow = new AcceptedRow(acceptedId, parentAccepted, parsed.SourceHash, designId, operationId, receipt);
            var cursorRow = new CursorRow(cursors.Count, acceptedId, isReseed ? "apply" : "open", operationId);

            string? parentGoalId = goalStates.Count > 0 ? goalStates[^1].GoalStateId : null;
            var goalState = DisciplinePresets.BuildGoalState(
                goalStateId: goalId,
                parentGoalStateId: parentGoalId,
                briefId: briefId,
                resolution: resolution,
                softTargets: softTargets,
                riderMassKg: request.RiderMassKg,
                water: request.Water,
                waterProvenance: request.WaterProvenance,
                hRefMeters: request.HRefMeters,
                mastLengthCm: request.MastLengthCm,
                classRulePresetId: request.ClassRulePresetId,
                classRuleVersion: request.ClassRuleVersion);

            string? parentBriefId = setupBriefs.Count > 0 ? setupBriefs[^1].BriefId : null;
            var briefDraft = new SetupBriefVersion(
                BriefId: briefId,
                Parent: parentBriefId,
                ContentHash: "",
                EntryKind: request.EntryKind,
                Purpose: resolution.NormalizedPurpose,
                DisciplinePresetId: preset.Id,
                DisciplinePresetVersion: preset.Version,
                Text: request.Text,
                LanguageMeta: request.LanguageMeta,
                SoftTargets: softTargets,
                FlaggedAcknowledgements: acks,
                Recipe: solved.Recipe,
                SeededGoalStateId: goalId,
                SeededAcceptedId: acceptedId);
            var brief = briefDraft with { ContentHash = SetupStore.BriefContentHash(briefDraft) };

            var nextSetup = new SetupRecords([.. setupBriefs, brief], [.. goalStates, goalState], drcExclusions.ToArray());
            var nextAccepted = accepted.Append(acceptedRow).ToArray();
            SetupStore.Check(
                nextSetup,
                id => nextAccepted.Any(a => a.Id == id),
                id => nextDesigns.Any(d => d.Id == id));

            var prospective = new Envelope(
                RunRecord.Format(runs.Count, experiments.Count, hasSetup: true, hasCfd: HasCfd, hasNotebook: HasNotebook, hasOptimizations: HasOptimizations, hasStudio: HasStudio),
                projectId,
                nextSources.ToArray(),
                nextDesigns.ToArray(),
                nextAccepted,
                [.. cursors, cursorRow],
                null)
            {
                Analysis = AnalysisCore(),
                Experiments = ExperimentsOrNull(),
                Setup = nextSetup,
                Cfd = CfdOrNull(),
                Notebook = NotebookOrNull(),
                Optimizations = OptimizationsOrNull(),
                Studio = StudioOrNull()
            };
            int bytes = PreflightWithPinReport(isReseed ? "setup.reseed" : "setup.seed", prospective);

            // Commit atomically after all validations & preflight succeed.
            designs.Clear(); designs.AddRange(nextDesigns);
            sources.Clear(); sources.AddRange(nextSources);
            accepted.Add(acceptedRow);
            cursors.Add(cursorRow);
            current = acceptedId;
            redo.Clear();
            setupBriefs.Add(brief);
            goalStates.Add(goalState);
            if (isReseed) retiredDraftIds.Add(operationId);
            string opPayload = isReseed
                ? "apply:" + JsonSerializer.Serialize(bindingKey)
                : "open:" + parsed.SourceHash;
            operations.Add(operationId, (opPayload, acceptedId));
            encodedEnvelopeBytes = bytes;

            totalTimer.Stop();
            int ordinal = accepted.Count;
            EnqueueSetupEvent(
                isReseed ? "setup.reseed" : "setup.seed",
                "OK",
                totalTimer.Elapsed.TotalMilliseconds,
                new SetupTelemetry
                {
                    EntryKind = request.EntryKind,
                    PresetId = preset.Id,
                    ClassRuleId = goalState.ClassRulePresetId,
                    ClassRuleVersion = goalState.ClassRuleVersion,
                    BriefVersion = setupBriefs.Count,
                    GoalVersion = goalStates.Count,
                    RevisionOrdinal = ordinal,
                    FlaggedAcknowledgedCount = acks.Count,
                    FallbackUsed = fallbackReason is not null,
                    Conflict = solved.Conflict,
                    MaxRelativeDeviation = solved.MaxRelativeDeviation,
                    TipClampActive = solved.TipClampActive,
                    CandidatesEvaluated = solved.CandidatesEvaluated,
                    SolveMs = solved.SolveMs,
                    AssessMs = assessTimer.Elapsed.TotalMilliseconds,
                    SurfaceHash12 = parsed.SurfaceHash![..12],
                    GoalHash12 = goalState.ContentHash[..12],
                    OutputBytes = bytes
                });

            return new SetupSeedOutcome(acceptedId, parsed.SurfaceHash!, brief, goalState, isReseed, ordinal);
        }
    });

    /// <summary>
    /// Appends a new immutable <see cref="GoalStateVersion"/> (GOAL-01, GOAL-03). Never mutates prior versions and
    /// never appends an <see cref="AcceptedRow"/> or changes geometry.
    /// </summary>
    public GoalStateVersion UpdateGoalState(GoalStateVersion candidate) => Run("setup.goal.update", () =>
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(current is not null, "DOC-EMPTY");
            var prior = goalStates.Count > 0 ? goalStates[^1] : null;
            string newId = Guid.NewGuid().ToString("D");
            var normalized = candidate with
            {
                GoalStateId = newId,
                Parent = prior?.GoalStateId,
                BriefId = candidate.BriefId ?? prior?.BriefId,
                ContentHash = ""
            };
            var finalized = normalized with { ContentHash = SetupStore.GoalContentHash(normalized) };
            var nextSetup = new SetupRecords(setupBriefs.ToArray(), [.. goalStates, finalized], drcExclusions.ToArray());
            SetupStore.Check(nextSetup, AcceptedExists, DesignExists);

            int bytes = PreflightWithPinReport("setup.goal.update",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, experiments.Count, hasSetup: true, hasCfd: HasCfd, hasNotebook: HasNotebook, hasOptimizations: HasOptimizations, hasStudio: HasStudio), Setup = nextSetup });

            goalStates.Add(finalized);
            encodedEnvelopeBytes = bytes;
            timer.Stop();

            bool depthChanged = prior is not null && prior.DepthBand != finalized.DepthBand;
            bool waterChanged = prior is not null && prior.Water != finalized.Water;
            EnqueueSetupEvent(
                "setup.goal.update",
                "OK",
                timer.Elapsed.TotalMilliseconds,
                new SetupTelemetry
                {
                    PresetId = finalized.DisciplinePresetId,
                    ClassRuleId = finalized.ClassRulePresetId,
                    ClassRuleVersion = finalized.ClassRuleVersion,
                    GoalVersion = goalStates.Count,
                    EditedConstraintCount = finalized.Constraints.Count(c => c.EditedByUser),
                    OperatingPointCount = finalized.OperatingPoints.Count,
                    DepthBandChanged = depthChanged,
                    WaterChanged = waterChanged,
                    GoalHash12 = finalized.ContentHash[..12],
                    OutputBytes = bytes
                });

            return finalized;
        }
    });

    /// <summary>Appends an immutable user exclusion for one located DRC finding on one DesignRevision (A5.8).</summary>
    public DrcExclusion RecordDrcExclusion(
        string designId,
        string ruleId,
        string ruleVersion,
        string locationKey,
        string reason,
        string attribution = "") => Run("setup.drc.exclude", () =>
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(current is not null, "DOC-EMPTY");
            Guard.Require(!string.IsNullOrWhiteSpace(reason), "SETUP-EXCLUSION-REASON");
            var exclusion = new DrcExclusion(
                Guid.NewGuid().ToString("D"),
                designId,
                ruleId.Trim(),
                ruleVersion.Trim(),
                locationKey.Trim(),
                reason.Trim(),
                (attribution ?? "").Trim());
            var nextSetup = new SetupRecords(setupBriefs.ToArray(), goalStates.ToArray(), [.. drcExclusions, exclusion]);
            SetupStore.Check(nextSetup, AcceptedExists, DesignExists);

            int bytes = PreflightWithPinReport("setup.drc.exclude",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, experiments.Count, hasSetup: true, hasCfd: HasCfd, hasNotebook: HasNotebook, hasOptimizations: HasOptimizations, hasStudio: HasStudio), Setup = nextSetup });

            drcExclusions.Add(exclusion);
            encodedEnvelopeBytes = bytes;
            timer.Stop();

            EnqueueSetupEvent(
                "setup.drc.exclude",
                "OK",
                timer.Elapsed.TotalMilliseconds,
                new SetupTelemetry
                {
                    ClassRuleVersion = exclusion.RuleVersion,
                    ExcludedCount = drcExclusions.Count,
                    OutputBytes = bytes
                });

            return exclusion;
        }
    });

    /// <summary>Normal-path Area 1 Setup telemetry entry (docs/design/setup-seeding.md §6, IO1–IO12). Closed session drops.</summary>
    public void RecordSetupEvent(string operation, string outcome, double? durationMilliseconds, SetupTelemetry fields)
    {
        Guard.Require(operation.StartsWith("setup.", StringComparison.Ordinal) || operation == "cli.seed", "DSL-RANGE");
        lock (sync)
        {
            if (closed) return;
            EnqueueSetupEvent(operation, outcome, durationMilliseconds, fields);
        }
    }

    private void EnqueueSetupEvent(string operation, string outcome, double? durationMilliseconds, SetupTelemetry fields)
    {
        if (events.Count == 256) events.Dequeue();
        events.Enqueue(new SessionEvent(eventSequence++, operation, outcome, durationMilliseconds, null, null, trace.Value,
            null, null, sources.Count, accepted.Count, operation) { Setup = fields });
    }
    #endregion

    #region Area 5 CFD Run Pipeline & Area 6 Field Evidence / Candidates
    readonly List<CfdRunRecord> cfdRuns = [];
    readonly List<FieldEvidenceRecord> cfdFieldEvidence = [];
    readonly List<CandidateRecord> cfdCandidates = [];

    private bool HasCfd => cfdRuns.Count > 0 || cfdFieldEvidence.Count > 0 || cfdCandidates.Count > 0;

    private CfdRecords? CfdOrNull() => HasCfd
        ? new CfdRecords(cfdRuns.ToArray(), cfdFieldEvidence.ToArray(), cfdCandidates.ToArray())
        : null;

    private void LoadCfd(CfdRecords? loaded)
    {
        cfdRuns.Clear();
        cfdFieldEvidence.Clear();
        cfdCandidates.Clear();
        if (loaded is null) return;
        cfdRuns.AddRange(loaded.Runs);
        cfdFieldEvidence.AddRange(loaded.FieldEvidence);
        cfdCandidates.AddRange(loaded.Candidates);
    }

    private bool CfdRunSurfaceMatches(CfdRunRecord run)
    {
        var row = accepted.SingleOrDefault(item => item.Id == run.Inputs.AcceptedId);
        return row is not null && designs.Single(design => design.Id == row.DesignId).SurfaceHash == run.Inputs.SurfaceHash;
    }

    private bool CandidateBaseSurfaceMatches(CandidateRecord candidate)
    {
        var row = accepted.SingleOrDefault(item => item.Id == candidate.BaseAcceptedId);
        return row is not null && designs.Single(design => design.Id == row.DesignId).SurfaceHash == candidate.BaseSurfaceHash;
    }

    /// <summary>Appends one immutable Area 5 CFD run record under the session lock with DOC-SIZE preflight.</summary>
    public void RecordCfdRun(CfdRunRecord run) => Run("record-cfd-run", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(current is not null, "DOC-EMPTY");
            Guard.Require(run is not null && CfdRunRecords.VerifyRun(run) && CfdRunSurfaceMatches(run), "DOC-INTEGRITY");
            var prospective = new CfdRecords([.. cfdRuns, run!], cfdFieldEvidence.ToArray(), cfdCandidates.ToArray());
            CfdRunRecords.CheckStore(prospective, AcceptedExists);
            int bytes = PreflightWithPinReport("record-cfd-run",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, experiments.Count, HasSetup, hasCfd: true, hasNotebook: HasNotebook, hasOptimizations: HasOptimizations, hasStudio: HasStudio), Cfd = prospective });
            cfdRuns.Add(run!);
            encodedEnvelopeBytes = bytes;
            return true;
        }
    });

    /// <summary>Appends one immutable harvested field-evidence record under the session lock.</summary>
    public void RecordFieldEvidence(FieldEvidenceRecord evidence) => Run("record-field-evidence", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(current is not null, "DOC-EMPTY");
            Guard.Require(evidence is not null && CfdRunRecords.VerifyEvidence(evidence), "DOC-INTEGRITY");
            var prospective = new CfdRecords(cfdRuns.ToArray(), [.. cfdFieldEvidence, evidence!], cfdCandidates.ToArray());
            CfdRunRecords.CheckStore(prospective, AcceptedExists);
            int bytes = PreflightWithPinReport("record-field-evidence",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, experiments.Count, HasSetup, hasCfd: true, hasNotebook: HasNotebook, hasOptimizations: HasOptimizations, hasStudio: HasStudio), Cfd = prospective });
            cfdFieldEvidence.Add(evidence!);
            encodedEnvelopeBytes = bytes;
            return true;
        }
    });

    /// <summary>Appends one immutable COMMIT-01 candidate snapshot under the session lock.</summary>
    public void RecordCandidate(CandidateRecord candidate) => Run("record-candidate", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(current is not null, "DOC-EMPTY");
            Guard.Require(candidate is not null && CfdRunRecords.VerifyCandidate(candidate) && CandidateBaseSurfaceMatches(candidate), "DOC-INTEGRITY");
            var prospective = new CfdRecords(cfdRuns.ToArray(), cfdFieldEvidence.ToArray(), [.. cfdCandidates, candidate!]);
            CfdRunRecords.CheckStore(prospective, AcceptedExists);
            int bytes = PreflightWithPinReport("record-candidate",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, experiments.Count, HasSetup, hasCfd: true, hasNotebook: HasNotebook, hasOptimizations: HasOptimizations, hasStudio: HasStudio), Cfd = prospective });
            cfdCandidates.Add(candidate!);
            encodedEnvelopeBytes = bytes;
            return true;
        }
    });

    /// <summary>Reads all stored CFD runs, field evidence, and candidates, recomputing BLAKE3(JCS) hashes on every read.</summary>
    public CfdLedger ReadCfdLedger() => Run("read-cfd-ledger", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            var storedRuns = cfdRuns.Select(r => new StoredCfdRun(r,
                CfdRunRecords.VerifyRun(r) && CfdRunSurfaceMatches(r)
                    ? CfdRecordIntegrity.Intact
                    : CfdRecordIntegrity.PayloadFailedCheck)).ToArray();
            var storedEvidence = cfdFieldEvidence.Select(e => new StoredFieldEvidence(e,
                CfdRunRecords.VerifyEvidence(e)
                    ? CfdRecordIntegrity.Intact
                    : CfdRecordIntegrity.PayloadFailedCheck)).ToArray();
            var storedCandidates = cfdCandidates.Select(c => new StoredCandidate(c,
                CfdRunRecords.VerifyCandidate(c) && CandidateBaseSurfaceMatches(c)
                    ? CfdRecordIntegrity.Intact
                    : CfdRecordIntegrity.PayloadFailedCheck)).ToArray();
            return new CfdLedger(storedRuns, storedEvidence, storedCandidates);
        }
    });

    /// <summary>Normal-path Area 5 CFD run telemetry entry (docs/design/cfd-run-pipeline.md §8, IO1-IO12). Closed session drops.</summary>
    public void RecordCfdEvent(string operation, string outcome, double? durationMilliseconds, CfdTelemetry fields)
    {
        Guard.Require(
            operation.StartsWith("cfd.", StringComparison.Ordinal) ||
            operation == "mesh.generate" ||
            operation == "solver.process",
            "DSL-RANGE");
        lock (sync)
        {
            if (closed) return;
            if (events.Count == 256) events.Dequeue();
            events.Enqueue(new SessionEvent(eventSequence++, operation, outcome, durationMilliseconds, null, null, trace.Value,
                null, null, sources.Count, accepted.Count, operation) { Cfd = fields });
        }
    }
    #endregion

    #region CFD Studio v2
    StudioSessionRecord? studioSession;

    private bool HasStudio => studioSession is not null;

    private StudioSessionRecord? StudioOrNull() => studioSession;

    private void LoadStudio(StudioSessionRecord? loaded)
    {
        studioSession = loaded;
    }

    /// <summary>Returns the current CFD Studio v2 session record (in-memory or persisted), or null.</summary>
    public StudioSessionRecord? ReadStudioSession() => Run("read-studio-session", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            return studioSession;
        }
    });

    /// <summary>Validates and records a <see cref="StudioSessionRecord"/> into <c>Envelope.Studio</c> (ADR-0015).</summary>
    public StudioSessionRecord RecordStudioSession(StudioSessionRecord sessionRecord) => Run("record-studio-session", () =>
    {
        ArgumentNullException.ThrowIfNull(sessionRecord);
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            StudioRecords.CheckStore(sessionRecord, AcceptedExists, AcceptedSurfaceHash);
            int bytes = PreflightWithPinReport("record-studio-session",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, experiments.Count, HasSetup, HasCfd, HasNotebook, HasOptimizations, hasStudio: true), Studio = sessionRecord });
            studioSession = sessionRecord;
            encodedEnvelopeBytes = bytes;
            winglessImageHash = null;
            return studioSession;
        }
    });

    /// <summary>Appends or replaces a <see cref="StudioCouncilRunRecord"/> in <c>Envelope.Studio.CouncilRuns</c> (capped at <see cref="StudioRecords.MaxCouncilRuns"/>) and recomputes <c>ContentHash</c>.</summary>
    public StudioSessionRecord AppendStudioCouncilRun(StudioCouncilRunRecord councilRun, string? defaultTitle = null) => Run("append-studio-council-run", () =>
    {
        ArgumentNullException.ThrowIfNull(councilRun);
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            var baseRec = studioSession ?? new StudioSessionRecord(
                SessionId: Guid.NewGuid().ToString("D"),
                Title: string.IsNullOrWhiteSpace(defaultTitle) ? "CFD Studio Session" : defaultTitle.Trim(),
                CreatedUtc: DateTimeOffset.UtcNow,
                FoilReqs: [],
                SimReqs: [],
                Turns: [],
                ProofFacts: [],
                ContentHash: new string('0', 64));
            var runsList = StudioRecords.AddCouncilRun(baseRec.CouncilRuns, councilRun);
            var finalized = StudioRecords.FinalizeSession(baseRec with { CouncilRuns = runsList });
            StudioRecords.CheckStore(finalized, AcceptedExists, AcceptedSurfaceHash);
            int bytes = PreflightWithPinReport("append-studio-council-run",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, experiments.Count, HasSetup, HasCfd, HasNotebook, HasOptimizations, hasStudio: true), Studio = finalized });
            studioSession = finalized;
            encodedEnvelopeBytes = bytes;
            winglessImageHash = null;
            return studioSession;
        }
    });

    /// <summary>Appends a <see cref="StudioDecisionSnapshot"/> to <c>Envelope.Studio.Decisions</c> (capped at <see cref="StudioRecords.MaxDecisions"/>) and recomputes <c>ContentHash</c>.</summary>
    public StudioSessionRecord AppendStudioDecision(StudioDecisionSnapshot decision, string? defaultTitle = null) => Run("append-studio-decision", () =>
    {
        ArgumentNullException.ThrowIfNull(decision);
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            var baseRec = studioSession ?? new StudioSessionRecord(
                SessionId: Guid.NewGuid().ToString("D"),
                Title: string.IsNullOrWhiteSpace(defaultTitle) ? "CFD Studio Session" : defaultTitle.Trim(),
                CreatedUtc: DateTimeOffset.UtcNow,
                FoilReqs: [],
                SimReqs: [],
                Turns: [],
                ProofFacts: [],
                ContentHash: new string('0', 64));
            var list = new List<StudioDecisionSnapshot>((baseRec.Decisions?.Count ?? 0) + 1);
            if (baseRec.Decisions is { Count: > 0 } existing)
                list.AddRange(existing);
            list.Add(decision);
            if (list.Count > StudioRecords.MaxDecisions)
                list.RemoveRange(0, list.Count - StudioRecords.MaxDecisions);
            var finalized = StudioRecords.FinalizeSession(baseRec with { Decisions = list.ToArray() });
            StudioRecords.CheckStore(finalized, AcceptedExists, AcceptedSurfaceHash);
            int bytes = PreflightWithPinReport("append-studio-decision",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, experiments.Count, HasSetup, HasCfd, HasNotebook, HasOptimizations, hasStudio: true), Studio = finalized });
            studioSession = finalized;
            encodedEnvelopeBytes = bytes;
            winglessImageHash = null;
            return studioSession;
        }
    });

    /// <summary>Appends a <see cref="WorkbenchAuditEntry"/> to <c>Envelope.Studio.AuditEntries</c> (capped at <see cref="StudioRecords.MaxAuditEntries"/>) and recomputes <c>ContentHash</c>.</summary>
    public StudioSessionRecord AppendStudioAuditEntry(WorkbenchAuditEntry entry, string? defaultTitle = null) => Run("append-studio-audit-entry", () =>
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            var baseRec = studioSession ?? new StudioSessionRecord(
                SessionId: Guid.NewGuid().ToString("D"),
                Title: string.IsNullOrWhiteSpace(defaultTitle) ? "CFD Studio Session" : defaultTitle.Trim(),
                CreatedUtc: DateTimeOffset.UtcNow,
                FoilReqs: [],
                SimReqs: [],
                Turns: [],
                ProofFacts: [],
                ContentHash: new string('0', 64));
            var list = new List<WorkbenchAuditEntry>((baseRec.AuditEntries?.Count ?? 0) + 1);
            if (baseRec.AuditEntries is { Count: > 0 } existing)
                list.AddRange(existing);
            list.Add(entry);
            if (list.Count > StudioRecords.MaxAuditEntries)
                list.RemoveRange(0, list.Count - StudioRecords.MaxAuditEntries);
            var finalized = StudioRecords.FinalizeSession(baseRec with { AuditEntries = list.ToArray() });
            StudioRecords.CheckStore(finalized, AcceptedExists, AcceptedSurfaceHash);
            int bytes = PreflightWithPinReport("append-studio-audit-entry",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, experiments.Count, HasSetup, HasCfd, HasNotebook, HasOptimizations, hasStudio: true), Studio = finalized });
            studioSession = finalized;
            encodedEnvelopeBytes = bytes;
            winglessImageHash = null;
            return studioSession;
        }
    });

    /// <summary>Normal-path zero-PII telemetry entry for <c>studio.*</c> events (ADR-0015, IO1–IO12). Closed session drops.</summary>
    public void RecordStudio(StudioTelemetry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        Guard.Require(entry.Operation.StartsWith("studio.", StringComparison.Ordinal), "DSL-RANGE");
        lock (sync)
        {
            if (closed) return;
            if (events.Count == 256) events.Dequeue();
            events.Enqueue(new SessionEvent(eventSequence++, entry.Operation, entry.Outcome, entry.DurationMs, null, null, trace.Value,
                null, null, sources.Count, accepted.Count, entry.Operation) { Studio = entry });
        }
    }
    #endregion

    #region Wave 13B AI-Guided Design Notebook
    NotebookSessionRecord? notebookSession;

    private bool HasNotebook => notebookSession is not null;

    private NotebookSessionRecord? NotebookOrNull() => notebookSession;

    private void LoadNotebook(NotebookSessionRecord? loaded)
    {
        notebookSession = loaded;
    }

    private bool BriefExists(string briefId) => setupBriefs.Any(b => b.BriefId == briefId);
    private bool GoalExists(string goalId) => goalStates.Any(g => g.GoalStateId == goalId);

    /// <summary>Returns the current Wave 13B notebook session (in-memory pre-handoff or persisted), or null.</summary>
    public NotebookSessionRecord? ReadNotebookSession() => Run("read-notebook-session", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            return notebookSession;
        }
    });

    /// <summary>
    /// Validates and records a <see cref="NotebookSessionRecord"/>.
    /// Pre-handoff (<c>current == null</c>, launched from Start): lives in session memory until <see cref="HandoffNotebookCandidate"/> seeds r1.
    /// Open project (<c>current != null</c>): validates against existing accepted revisions and runs atomic <c>DOC-SIZE</c> preflight.
    /// </summary>
    public NotebookSessionRecord RecordNotebookSession(NotebookSessionRecord sessionRecord) => Run("record-notebook-session", () =>
    {
        ArgumentNullException.ThrowIfNull(sessionRecord);
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            NotebookRecords.CheckStore(sessionRecord, AcceptedExists, AcceptedSurfaceHash, BriefExists, GoalExists);
            if (current is not null)
            {
                int bytes = PreflightWithPinReport("record-notebook-session",
                    EnvelopeCore() with { Format = RunRecord.Format(runs.Count, experiments.Count, HasSetup, HasCfd, hasNotebook: true, hasOptimizations: HasOptimizations, hasStudio: HasStudio), Notebook = sessionRecord });
                notebookSession = sessionRecord;
                encodedEnvelopeBytes = bytes;
            }
            else
            {
                // Pre-handoff in-memory lifecycle (docs/design/ai-guided-design-notebook.md §1.1).
                notebookSession = sessionRecord;
                InvalidateEnvelopeSize();
            }
            return notebookSession;
        }
    });

    /// <summary>Normal-path zero-PII telemetry entry for <c>notebook.*</c> events. Closed session drops.</summary>
    public void RecordNotebookEvent(string operation, string outcome, double? durationMilliseconds, NotebookTelemetry fields)
    {
        Guard.Require(operation.StartsWith("notebook.", StringComparison.Ordinal), "DSL-RANGE");
        lock (sync)
        {
            if (closed) return;
            if (events.Count == 256) events.Dequeue();
            events.Enqueue(new SessionEvent(eventSequence++, operation, outcome, durationMilliseconds, null, null, trace.Value,
                null, null, sources.Count, accepted.Count, operation) { Notebook = fields });
        }
    }

    /// <summary>
    /// Non-destructive CAD handoff of a <see cref="GeometryStatus.Certified"/> notebook candidate into Area 2 CAD
    /// (<c>docs/design/ai-guided-design-notebook.md §1.1</c>).
    /// When <c>current == null</c> (launched from Start), seeds r1 with <c>Edit = null</c> and cursor <c>"open"</c>.
    /// When <c>current != null</c> (open project), appends rN with <c>Edit = new EditReceipt(operationId, 0, "seed", briefId)</c>
    /// and cursor <c>"apply"</c> (1-step Undo), preserving all prior revisions and appending a <see cref="CadHandoffRecord"/>.
    /// </summary>
    public CadHandoffOutcome HandoffNotebookCandidate(
        string candidateId,
        string operationId,
        string? purposeOverride = null,
        bool acknowledgeAllFlagged = true) => Run("notebook.handoff", () =>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(candidateId);
        NativeProject.Uuid(operationId);
        var totalTimer = System.Diagnostics.Stopwatch.StartNew();

        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(draft is null && recovery is null, "DSL-DRAFT-OWNED");
            Guard.Require(!retiredDraftIds.Contains(operationId), "DSL-DRAFT-REUSED");
            Guard.Require(notebookSession is not null, "DOC-EMPTY");

            var candidate = notebookSession!.Candidates.FirstOrDefault(c => string.Equals(c.CandidateId, candidateId, StringComparison.Ordinal))
                ?? throw new ContractError("DOC-REFERENCE", $"Notebook candidate '{candidateId}' was not found.");
            if (!string.Equals(candidate.GeometryStatus, nameof(GeometryStatus.Certified), StringComparison.Ordinal))
                throw new ContractError("NB-CANDIDATE-NOT-CERTIFIED", $"Candidate '{candidateId}' has status '{candidate.GeometryStatus}'; only Certified candidates may hand off to CAD.");

            var reqVer = notebookSession.Requirements.FirstOrDefault(r => string.Equals(r.ReqVersionId, candidate.ReqVersionId, StringComparison.Ordinal))
                ?? throw new ContractError("DOC-REFERENCE", $"Requirement version '{candidate.ReqVersionId}' was not found.");
            var parsedReq = FoilReqParser.Parse(NotebookRecords.JoinChunks(reqVer.DslLines));
            Guard.Require(parsedReq.IsValid && parsedReq.Document is not null, "DOC-SCHEMA");
            var reqDoc = parsedReq.Document!;

            string purpose = string.IsNullOrWhiteSpace(purposeOverride) ? reqDoc.Brief.Discipline : purposeOverride.Trim();
            var resolution = DisciplinePresets.ResolvePurpose(purpose);
            var preset = resolution.Preset;
            var requiredFlags = DisciplinePresets.FlaggedFor(resolution);
            IReadOnlyList<FlaggedAcknowledgement> acks = acknowledgeAllFlagged
                ? requiredFlags.Select(f => new FlaggedAcknowledgement(f.FieldPath, f.Label, f.Source)).ToArray()
                : [];
            if (!acknowledgeAllFlagged && requiredFlags.Count > 0)
                throw new ContractError("SETUP-FLAGGED-UNACK", $"Flagged — {requiredFlags[0].Source} · Acknowledge to continue");

            // Deterministically materialize FoilDSL and verify rebuild hash equality.
            byte[] candidateBytes = NotebookRecords.MaterializeCandidateDsl(candidate.Delta, $"Notebook {candidate.CandidateId}");
            var parsed = ParseOwned(candidateBytes);
            Guard.Require(parsed.SurfaceHash == candidate.SurfaceHash, "DOC-INTEGRITY");

            var def = parsed.Definition!;
            double emittedRoot = RootChordMeters(def);
            double emittedTip = TipChordMeters(def);
            if (!TipChord.Meets(emittedTip, emittedRoot))
                throw new ContractError(TipChord.RefusalCode, TipChord.TypedRefusalReason(emittedRoot));

            bool isReseed = current is not null;
            string briefId = Guid.NewGuid().ToString("D");
            string goalId = Guid.NewGuid().ToString("D");
            string acceptedId = Guid.NewGuid().ToString("D");
            string handoffId = Guid.NewGuid().ToString("D");

            var assessTimer = System.Diagnostics.Stopwatch.StartNew();
            var bindingKey = isReseed
                ? new SessionBinding(parsed.SourceHash, current!, operationId, 0, Evaluator.IdFor(parsed), parsed.SurfaceHash!, "seed", briefId)
                : new SessionBinding(parsed.SourceHash, "", "", 0, Evaluator.IdFor(parsed), parsed.SurfaceHash!, "", "");
            var assessment = AssessOwned(parsed);
            assessTimer.Stop();
            RequireCertified(bindingKey, assessment);

            string? parentAccepted = current;
            string? priorDesign = current is null ? null : Current.DesignId;
            string designId = priorDesign is not null && designs.Single(d => d.Id == priorDesign).SurfaceHash! == parsed.SurfaceHash!
                ? priorDesign
                : Guid.NewGuid().ToString("D");

            var nextDesigns = designs.ToList();
            var nextSources = sources.ToList();
            if (!nextDesigns.Any(d => d.Id == designId))
                nextDesigns.Add(new(designId, priorDesign, parsed.SurfaceHash!, Evaluator.IdFor(parsed)));
            if (!nextSources.Any(s => s.Id == parsed.SourceHash))
                nextSources.Add(new(parsed.SourceHash, Chunks(parsed.Source)));

            EditReceipt? receipt = isReseed ? new EditReceipt(operationId, 0, "seed", briefId) : null;
            var acceptedRow = new AcceptedRow(acceptedId, parentAccepted, parsed.SourceHash, designId, operationId, receipt);
            var cursorRow = new CursorRow(cursors.Count, acceptedId, isReseed ? "apply" : "open", operationId);

            var d = candidate.Delta;
            var softTargets = new SoftTargetSet(
                new SoftTargetScalar(d.SpanMeters, 1.0, "Stated", "AI-Guided Design Notebook"),
                new SoftTargetScalar(d.RootChordMeters, 1.0, "Inferred", "AI-Guided Design Notebook"),
                new SoftTargetScalar(d.AreaSquareMeters, 1.0, "Stated", "AI-Guided Design Notebook"),
                new SoftTargetScalar(d.AspectRatio, 1.0, "Stated", "AI-Guided Design Notebook"),
                new SoftTargetTaper(d.Taper, "Stated", "AI-Guided Design Notebook"),
                "notebook-handoff");

            double? riderMassKg = reqDoc.Rider.Find("mass") is { } mf && mf.Quantity.TryToKg(out double rkg) ? rkg : null;
            double? hRefM = !reqDoc.Water.IsDepthUnset && reqDoc.Water.DepthRef is { } dq && dq.TryToMeters(out double dm) ? dm : null;
            bool kindStated = reqDoc.Water.KindTag.Kind == "@stated";
            bool tempStated = reqDoc.Water.TempTag.Kind == "@stated";
            WaterRecord? waterRec = kindStated || tempStated
                ? IttcWater.At(
                    tempStated ? reqDoc.Water.ToWaterRecord().TemperatureC : DisciplinePresets.DefaultSaltWater15C.TemperatureC,
                    kindStated && !reqDoc.Water.Kind.Equals("salt", StringComparison.OrdinalIgnoreCase) ? 0.0 : SetupStore.SaltSalinityGPerKg)
                : null;
            FieldProvenance? waterProv = !kindStated && !tempStated ? null
                : !kindStated ? DisciplinePresets.DefaultWaterKind
                : !tempStated ? DisciplinePresets.DefaultWaterTemperature
                : null;

            string? parentGoalId = goalStates.Count > 0 ? goalStates[^1].GoalStateId : null;
            var goalState = DisciplinePresets.BuildGoalState(
                goalStateId: goalId,
                parentGoalStateId: parentGoalId,
                briefId: briefId,
                resolution: resolution,
                softTargets: softTargets,
                riderMassKg: riderMassKg,
                water: waterRec,
                waterProvenance: waterProv,
                hRefMeters: hRefM);

            var recipe = new RecipeRecord(
                SolverVersion: RecipeSeeder.SolverVersion,
                PlanformFamily: RecipeSeeder.PlanformFamily,
                SpanMeters: d.SpanMeters,
                RootChordMeters: d.RootChordMeters,
                TipChordMeters: d.TipChordMeters,
                Taper: d.Taper,
                SweepQuarterChordDeg: d.SweepQuarterChordDeg,
                AnhedralDeg: d.AnhedralDeg,
                WashoutDeg: d.WashoutDeg,
                RootThicknessRatio: d.RootThicknessRatio,
                ProfileId: d.RootProfileId,
                ProfileOrigin: d.CustomRootProfileSnapshotLines is { Count: > 0 } ? "my:" + d.RootProfileId : "gen:" + d.RootProfileId,
                PreferredProfileId: d.RootProfileId,
                FallbackReason: null,
                ConflictNotice: null,
                Deviations: []);

            string? parentBriefId = setupBriefs.Count > 0 ? setupBriefs[^1].BriefId : null;
            var briefDraft = new SetupBriefVersion(
                BriefId: briefId,
                Parent: parentBriefId,
                ContentHash: "",
                EntryKind: "language",
                Purpose: resolution.NormalizedPurpose,
                DisciplinePresetId: preset.Id,
                DisciplinePresetVersion: preset.Version,
                Text: $"Notebook handoff of {candidate.CandidateId} ({reqVer.OrdinalLabel})",
                LanguageMeta: "en",
                SoftTargets: softTargets,
                FlaggedAcknowledgements: acks,
                Recipe: recipe,
                SeededGoalStateId: goalId,
                SeededAcceptedId: acceptedId);
            var brief = briefDraft with { ContentHash = SetupStore.BriefContentHash(briefDraft) };

            var handoff = new CadHandoffRecord(
                HandoffId: handoffId,
                CandidateId: candidate.CandidateId,
                SurfaceHash: parsed.SurfaceHash!,
                SeededBriefId: briefId,
                SeededGoalStateId: goalId,
                SeededAcceptedId: acceptedId,
                HandedOffUtc: DateTimeOffset.UtcNow);

            var nextNotebook = NotebookRecords.FinalizeSession(notebookSession with
            {
                Handoffs = [.. notebookSession.Handoffs, handoff]
            });

            var nextSetup = new SetupRecords([.. setupBriefs, brief], [.. goalStates, goalState], drcExclusions.ToArray());
            var nextAccepted = accepted.Append(acceptedRow).ToArray();

            SetupStore.Check(nextSetup, id => nextAccepted.Any(a => a.Id == id), id => nextDesigns.Any(dn => dn.Id == id));
            NotebookRecords.CheckStore(
                nextNotebook,
                id => nextAccepted.Any(a => a.Id == id),
                id =>
                {
                    var row = nextAccepted.FirstOrDefault(a => a.Id == id);
                    return row is null ? null : nextDesigns.Single(dn => dn.Id == row.DesignId).SurfaceHash;
                },
                id => nextSetup.Briefs.Any(b => b.BriefId == id),
                id => nextSetup.GoalStates.Any(g => g.GoalStateId == id));

            var prospective = new Envelope(
                RunRecord.Format(runs.Count, experiments.Count, hasSetup: true, hasCfd: HasCfd, hasNotebook: true, hasOptimizations: HasOptimizations, hasStudio: HasStudio),
                projectId,
                nextSources.ToArray(),
                nextDesigns.ToArray(),
                nextAccepted,
                [.. cursors, cursorRow],
                null)
            {
                Analysis = AnalysisCore(),
                Experiments = ExperimentsOrNull(),
                Setup = nextSetup,
                Cfd = CfdOrNull(),
                Notebook = nextNotebook,
                Optimizations = OptimizationsOrNull(),
                Studio = StudioOrNull()
            };
            int bytes = PreflightWithPinReport("notebook.handoff", prospective);

            // Commit atomically.
            designs.Clear(); designs.AddRange(nextDesigns);
            sources.Clear(); sources.AddRange(nextSources);
            accepted.Add(acceptedRow);
            cursors.Add(cursorRow);
            current = acceptedId;
            redo.Clear();
            setupBriefs.Add(brief);
            goalStates.Add(goalState);
            notebookSession = nextNotebook;
            if (isReseed) retiredDraftIds.Add(operationId);
            string opPayload = isReseed
                ? "apply:" + JsonSerializer.Serialize(bindingKey)
                : "open:" + parsed.SourceHash;
            operations.Add(operationId, (opPayload, acceptedId));
            encodedEnvelopeBytes = bytes;

            totalTimer.Stop();
            int ordinal = accepted.Count;
            if (events.Count == 256) events.Dequeue();
            events.Enqueue(new SessionEvent(eventSequence++, "notebook.handoff", "ok", totalTimer.Elapsed.TotalMilliseconds, null, bytes, trace.Value,
                null, Evaluator.IdFor(parsed), sources.Count, accepted.Count, "notebook.handoff")
            {
                Notebook = new NotebookTelemetry(
                    EventKind: "notebook.handoff",
                    CandidateOrdinal: candidate.Ordinal,
                    RevisionOrdinal: ordinal,
                    Code: "ok")
            });

            var seedOutcome = new SetupSeedOutcome(acceptedId, parsed.SurfaceHash!, brief, goalState, isReseed, ordinal);
            return new CadHandoffOutcome(handoff, seedOutcome);
        }
    });
    #endregion

    #region Area 4 Optimization Loop (Wave 14)
    readonly List<OptimizationExperiment> optimizations = [];

    private bool HasOptimizations => optimizations.Count > 0;

    private IReadOnlyList<OptimizationExperiment>? OptimizationsOrNull() =>
        optimizations.Count == 0 ? null : optimizations.ToArray();

    private void LoadOptimizations(IReadOnlyList<OptimizationExperiment>? loaded)
    {
        optimizations.Clear();
        if (loaded is not null) optimizations.AddRange(loaded);
    }

    /// <summary>Every stored optimization experiment in document order, with BLAKE3 definition integrity recomputed now.</summary>
    public IReadOnlyList<StoredOptimizationExperiment> ReadOptimizations() => Run("read-optimizations", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            return (IReadOnlyList<StoredOptimizationExperiment>)optimizations.Select(exp => new StoredOptimizationExperiment(exp,
                OptimizationRecords.Verify(exp) && AcceptedSurfaceHash(exp.Definition.DesignRef.AcceptedId) == exp.Definition.DesignRef.SurfaceHash
                    ? OptimizationIntegrity.Intact
                    : OptimizationIntegrity.PayloadFailedCheck)).ToArray();
        }
    });

    /// <summary>Appends a new optimization experiment (Queued or Draft) after validating all structural &amp; integrity invariants.</summary>
    public void RecordOptimization(OptimizationExperiment experiment) => Run("record-optimization", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(current is not null, "DOC-EMPTY");
            Guard.Require(experiment is not null && OptimizationRecords.Verify(experiment), "DOC-INTEGRITY");
            OptimizationExperiment[] prospective = [.. optimizations, experiment!];
            OptimizationRecords.Check(prospective, AcceptedExists, AcceptedSurfaceHash);
            int bytes = PreflightWithPinReport("record-optimization",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, experiments.Count, HasSetup, HasCfd, HasNotebook, hasOptimizations: true, hasStudio: HasStudio), Optimizations = prospective });
            optimizations.Add(experiment!);
            encodedEnvelopeBytes = bytes;
            return true;
        }
    });

    /// <summary>Appends one lifecycle event (Queued, CancelRequested, Archived, CandidateAccepted) to an optimization experiment.</summary>
    public void AppendOptimizationEvent(string experimentId, OptimizationEvent ev, BackendPin? backendPin = null) => Run("append-optimization-event", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(current is not null, "DOC-EMPTY");
            int idx = optimizations.FindIndex(item => item.Id == experimentId);
            Guard.Require(idx >= 0, "DOC-REFERENCE");
            var existing = optimizations[idx];
            var nextPin = ev.Kind == OptimizationEventKind.Queued ? (backendPin ?? existing.BackendPin) : existing.BackendPin;
            var updated = existing with { BackendPin = nextPin, Events = [.. existing.Events, ev] };
            var prospective = optimizations.ToArray();
            prospective[idx] = updated;
            OptimizationRecords.Check(prospective, AcceptedExists, AcceptedSurfaceHash);
            int bytes = PreflightWithPinReport("append-optimization-event",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, experiments.Count, HasSetup, HasCfd, HasNotebook, hasOptimizations: true, hasStudio: HasStudio), Optimizations = prospective });
            optimizations[idx] = updated;
            encodedEnvelopeBytes = bytes;
            return true;
        }
    });

    /// <summary>Appends one deterministic evaluation fact to a Queued, non-archived optimization experiment.</summary>
    public void RecordOptimizationEvaluation(string experimentId, OptimizationEvaluation evaluation) => Run("record-optimization-eval", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(current is not null, "DOC-EMPTY");
            int idx = optimizations.FindIndex(item => item.Id == experimentId);
            Guard.Require(idx >= 0, "DOC-REFERENCE");
            var existing = optimizations[idx];
            Guard.Require(existing.IsQueued && !existing.IsArchived, "DOC-SCHEMA");
            var updated = existing with { Evaluations = [.. existing.Evaluations, evaluation] };
            var prospective = optimizations.ToArray();
            prospective[idx] = updated;
            OptimizationRecords.Check(prospective, AcceptedExists, AcceptedSurfaceHash);
            int bytes = PreflightWithPinReport("record-optimization-eval",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, experiments.Count, HasSetup, HasCfd, HasNotebook, hasOptimizations: true, hasStudio: HasStudio), Optimizations = prospective });
            optimizations[idx] = updated;
            encodedEnvelopeBytes = bytes;
            return true;
        }
    });

    /// <summary>Records designated COMMIT-01 Pareto candidates for a Queued optimization experiment.</summary>
    public void RecordOptimizationCandidates(string experimentId, IReadOnlyList<OptimizationCandidate> candidates) => Run("record-optimization-candidates", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED"); Guard.Require(current is not null, "DOC-EMPTY");
            int idx = optimizations.FindIndex(item => item.Id == experimentId);
            Guard.Require(idx >= 0, "DOC-REFERENCE");
            var existing = optimizations[idx];
            Guard.Require(existing.IsQueued && !existing.IsArchived, "DOC-SCHEMA");
            var updated = existing with { Candidates = candidates.ToArray() };
            var prospective = optimizations.ToArray();
            prospective[idx] = updated;
            OptimizationRecords.Check(prospective, AcceptedExists, AcceptedSurfaceHash);
            int bytes = PreflightWithPinReport("record-optimization-candidates",
                EnvelopeCore() with { Format = RunRecord.Format(runs.Count, experiments.Count, HasSetup, HasCfd, HasNotebook, hasOptimizations: true, hasStudio: HasStudio), Optimizations = prospective });
            optimizations[idx] = updated;
            encodedEnvelopeBytes = bytes;
            return true;
        }
    });

    /// <summary>
    /// Accepts a designated Pareto <see cref="OptimizationCandidate"/> into Area 2 CAD as one atomic, undoable
    /// <see cref="AcceptedRow"/> (CAND-01, COMMIT-01). Re-verifies SurfaceHash, TipChord floor, and GeometryStatus.Certified.
    /// Named Handoff* (not Apply*) to satisfy ArchitectureTests.cs Core-reference contract.
    /// </summary>
    public string HandoffOptimizationCandidate(string experimentId, string candidateId, string operationId) => Run("optimize.accept", () =>
    {
        lock (sync)
        {
            Guard.Require(!closed, "DOC-CLOSED");
            Guard.Require(current is not null, "DOC-EMPTY");
            Guard.Require(draft is null && recovery is null, "DSL-DRAFT-OWNED");
            NativeProject.Uuid(operationId);
            Guard.Require(!retiredDraftIds.Contains(operationId), "DSL-DRAFT-REUSED");

            int expIdx = optimizations.FindIndex(item => item.Id == experimentId);
            Guard.Require(expIdx >= 0, "DOC-REFERENCE");
            var exp = optimizations[expIdx];
            var candidate = exp.Candidates.FirstOrDefault(c => string.Equals(c.CandidateId, candidateId, StringComparison.Ordinal))
                ?? throw new ContractError("DOC-REFERENCE", $"Optimization candidate '{candidateId}' not found.");

            byte[] candidateBytes = OptimizationRecords.DecodeChunks(candidate.FoilDslBase64Chunks);
            var parsed = ParseOwned(candidateBytes);
            Guard.Require(parsed.SurfaceHash == candidate.SurfaceHash, "DOC-INTEGRITY");

            var def = parsed.Definition!;
            double rootChord = RootChordMeters(def);
            double tipChord = TipChordMeters(def);
            if (!TipChord.Meets(tipChord, rootChord))
                throw new ContractError(TipChord.RefusalCode, TipChord.TypedRefusalReason(rootChord));

            var bindingKey = new SessionBinding(parsed.SourceHash, current!, operationId, 0, Evaluator.IdFor(parsed), parsed.SurfaceHash!, "optimize-candidate", candidateId);
            var assessment = AssessOwned(parsed);
            RequireCertified(bindingKey, assessment);

            string acceptedId = Guid.NewGuid().ToString("D");
            string parentAccepted = current!;
            string priorDesign = Current.DesignId;
            string designId = designs.Single(d => d.Id == priorDesign).SurfaceHash! == parsed.SurfaceHash!
                ? priorDesign
                : Guid.NewGuid().ToString("D");

            var nextDesigns = designs.ToList();
            var nextSources = sources.ToList();
            if (!nextDesigns.Any(d => d.Id == designId))
                nextDesigns.Add(new(designId, priorDesign, parsed.SurfaceHash!, Evaluator.IdFor(parsed)));
            if (!nextSources.Any(s => s.Id == parsed.SourceHash))
                nextSources.Add(new(parsed.SourceHash, Chunks(parsed.Source)));

            var acceptedRow = new AcceptedRow(acceptedId, parentAccepted, parsed.SourceHash, designId, operationId,
                new EditReceipt(operationId, 0, "optimize-candidate", candidateId));
            var cursorRow = new CursorRow(cursors.Count, acceptedId, "apply", operationId);

            var acceptEv = new OptimizationEvent(exp.Events.Count, OptimizationEventKind.CandidateAccepted, DateTimeOffset.UtcNow,
                $"Accepted candidate {candidateId} ({candidate.LadderRung})", acceptedId);
            var nextOpts = optimizations.ToArray();
            nextOpts[expIdx] = exp with { Events = [.. exp.Events, acceptEv] };

            var nextAccepted = accepted.Append(acceptedRow).ToArray();
            OptimizationRecords.Check(nextOpts,
                id => nextAccepted.Any(a => a.Id == id),
                id =>
                {
                    var row = nextAccepted.FirstOrDefault(a => a.Id == id);
                    return row is null ? null : nextDesigns.Single(d => d.Id == row.DesignId).SurfaceHash;
                });

            var prospective = new Envelope(
                RunRecord.Format(runs.Count, experiments.Count, HasSetup, HasCfd, HasNotebook, hasOptimizations: true, hasStudio: HasStudio),
                projectId,
                nextSources.ToArray(),
                nextDesigns.ToArray(),
                nextAccepted,
                [.. cursors, cursorRow],
                null)
            {
                Analysis = AnalysisCore(),
                Experiments = ExperimentsOrNull(),
                Setup = SetupOrNull(),
                Cfd = CfdOrNull(),
                Notebook = NotebookOrNull(),
                Optimizations = nextOpts,
                Studio = StudioOrNull()
            };
            int bytes = PreflightWithPinReport("optimize.accept", prospective);

            designs.Clear(); designs.AddRange(nextDesigns);
            sources.Clear(); sources.AddRange(nextSources);
            accepted.Add(acceptedRow);
            cursors.Add(cursorRow);
            current = acceptedId;
            redo.Clear();
            optimizations[expIdx] = nextOpts[expIdx];
            retiredDraftIds.Add(operationId);
            operations.Add(operationId, ("apply:" + JsonSerializer.Serialize(bindingKey), acceptedId));
            encodedEnvelopeBytes = bytes;
            return acceptedId;
        }
    });

    /// <summary>Normal-path optimization telemetry entry (docs/design/local-optimization.md §4, IO1-IO12). Closed session drops.</summary>
    public void RecordOptimizationEvent(string operation, string outcome, double? durationMilliseconds, OptimizationTelemetry fields)
    {
        Guard.Require(operation.StartsWith("optimize.", StringComparison.Ordinal), "DSL-RANGE");
        lock (sync)
        {
            if (closed) return;
            if (events.Count == 256) events.Dequeue();
            events.Enqueue(new SessionEvent(eventSequence++, operation, outcome, durationMilliseconds, null, fields.DocumentBytes, trace.Value,
                null, null, sources.Count, accepted.Count, operation) { Optimization = fields });
        }
    }
    #endregion
}

internal sealed class RecoveryRowConverter : JsonConverter<RecoveryRow>
{
    // A rail recovery (Profile null) serializes exactly as before this field was
    // added, so an envelope holding only rail recoveries is byte-for-byte
    // unchanged and the "no such fields" backward-read path is exercised for real.
    public override RecoveryRow Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        var root = doc.RootElement;
        string[] chunks = root.GetProperty("utf8Base64Chunks").EnumerateArray().Select(e => e.GetString()!).ToArray();
        string? profile = root.TryGetProperty("profile", out var p) && p.ValueKind != JsonValueKind.Null ? p.GetString() : null;
        int assignment = root.TryGetProperty("assignment", out var a) && a.ValueKind != JsonValueKind.Null ? a.GetInt32() : -1;
        ThicknessIntent intent = ThicknessIntent.KeepCurrent;
        if (root.TryGetProperty("intent", out var intentElement) && intentElement.ValueKind != JsonValueKind.Null)
            intent = intentElement.ValueKind == JsonValueKind.String
                ? Enum.Parse<ThicknessIntent>(intentElement.GetString()!)
                : (ThicknessIntent)intentElement.GetInt32();
        return new RecoveryRow(root.GetProperty("draftId").GetString()!, root.GetProperty("baseAcceptedId").GetString()!,
            root.GetProperty("generation").GetInt64(), root.GetProperty("rail").GetString()!, root.GetProperty("vertexId").GetString()!,
            chunks, profile, assignment, intent);
    }
    public override void Write(Utf8JsonWriter writer, RecoveryRow value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("draftId", value.DraftId);
        writer.WriteString("baseAcceptedId", value.BaseAcceptedId);
        writer.WriteNumber("generation", value.Generation);
        writer.WriteString("rail", value.Rail);
        writer.WriteString("vertexId", value.VertexId);
        writer.WriteStartArray("utf8Base64Chunks");
        foreach (string chunk in value.Utf8Base64Chunks) writer.WriteStringValue(chunk);
        writer.WriteEndArray();
        if (value.Profile is not null) { writer.WriteString("profile", value.Profile); writer.WriteNumber("assignment", value.Assignment); }
        if (value.Intent != ThicknessIntent.KeepCurrent) writer.WriteString("intent", value.Intent.ToString());
        writer.WriteEndObject();
    }
}

public static class NativeProject
{
    public const int MaxBytes = 32_000_000;
    public const string Extension = ".cfdw";
    public const string LegacyExtension = ".cfdw.json";
    public const string SuggestedFileName = "foil.cfdw";

    public static bool IsProjectPath(string? path) =>
        !string.IsNullOrEmpty(path) &&
        (path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ||
         path.EndsWith(LegacyExtension, StringComparison.OrdinalIgnoreCase));

    public static bool IsProjectPathOrdinal(string? path) =>
        !string.IsNullOrEmpty(path) &&
        (path.EndsWith(Extension, StringComparison.Ordinal) ||
         path.EndsWith(LegacyExtension, StringComparison.Ordinal));

    public static string StripProjectExtension(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.EndsWith(LegacyExtension, StringComparison.OrdinalIgnoreCase))
            return path[..^LegacyExtension.Length];
        if (path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            return path[..^Extension.Length];
        return path;
    }
    // RespectRequiredConstructorParameters: a run row missing a member is refused, never read as a zero (ADR-0011 §3).
    // Every pre-A3a member it now requires was already required by the Exact schema checks in Read.
    static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, NewLine = "\n", UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow, RespectRequiredConstructorParameters = true, Converters = { new RecoveryRowConverter() } };
    /// <summary>The <c>format</c> string of a native image, or null when the image is not a readable JSON object with
    /// one. Lets the store decide on the <c>.v1.bak</c> without parsing the rest (ADR-0011 §6).</summary>
    public static string? FormatOf(byte[] image)
    {
        // The writer puts `format` first, so this normally reads one property; other members are skipped, not parsed.
        var reader = new Utf8JsonReader(image, new JsonReaderOptions { MaxDepth = 32 });
        try
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) return null;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                bool isFormat = reader.ValueTextEquals("format"u8);
                if (!reader.Read()) return null;
                if (isFormat) return reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
                reader.Skip();
            }
            return null;
        }
        catch (JsonException) { return null; }
    }
    public static void Uuid(string id) => Guard.Require(Regex.IsMatch(id, @"\A[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\z") && Guid.TryParseExact(id, "D", out _), "DOC-ID");
    static void Hash(string hash) => Guard.Require(Regex.IsMatch(hash, @"\A[0-9a-f]{64}\z"), "DOC-INTEGRITY");
    public static byte[] Encode(Envelope envelope) => JsonSerializer.SerializeToUtf8Bytes(envelope, Options);
    internal static int PreflightBytes(Envelope envelope, int cap)
    {
        byte[] bytes = Encode(envelope);
        Guard.Require(bytes.Length <= cap && FoilSource.Utf8.GetString(bytes).Split('\n').All(l => FoilSource.Utf8.GetByteCount(l.TrimEnd('\r')) <= 4096), "DOC-SIZE");
        return bytes.Length;
    }
    public static void Preflight(Envelope envelope, int cap) => _ = PreflightBytes(envelope, cap);
    static byte[] Decode(string[] chunks, bool allowEmpty = false)
    {
        Guard.Require(allowEmpty || chunks.Length > 0, "DOC-SCHEMA"); var result = new List<byte>();
        foreach (string chunk in chunks)
        {
            Guard.Require(chunk.Length is > 0 and <= 3072 && chunk.Length % 4 == 0, "DOC-SCHEMA");
            byte[] bytes; try { bytes = Convert.FromBase64String(chunk); } catch (FormatException) { throw new ContractError("DOC-SCHEMA"); }
            Guard.Require(Convert.ToBase64String(bytes) == chunk, "DOC-SCHEMA");
            Guard.Require(result.Count + bytes.Length <= 1_048_576, "DOC-SIZE"); result.AddRange(bytes);
        }
        for (int i = 0; i + 1 < chunks.Length; i++) Guard.Require(!chunks[i].Contains('='), "DOC-SCHEMA");
        _ = SessionSource.Text(result.ToArray()); return result.ToArray();
    }
    static void Exact(JsonElement element, string[] required, string[]? optional = null)
    {
        Guard.Require(element.ValueKind == JsonValueKind.Object, "DOC-SCHEMA");
        var names = element.EnumerateObject().Select(p => p.Name).ToArray();
        Guard.Require(names.Distinct(StringComparer.Ordinal).Count() == names.Length, "DOC-SCHEMA");
        Guard.Require(required.All(names.Contains), "DOC-SCHEMA");
        var allowed = optional is null ? required : [.. required, .. optional];
        Guard.Require(names.All(allowed.Contains), "DOC-UNSUPPORTED-FIELD");
    }
    static void Exact(JsonElement element, params string[] keys) => Exact(element, keys, null);
    public static Envelope Read(byte[] bytes)
    {
        Guard.Require(bytes.Length <= MaxBytes, "DOC-SIZE");
        bytes = bytes.ToArray();
        string text; try { text = FoilSource.Utf8.GetString(bytes); } catch (DecoderFallbackException) { throw new ContractError("DOC-SCHEMA"); }
        Guard.Require(!text.StartsWith('\uFEFF') && text.Split('\n').All(l => FoilSource.Utf8.GetByteCount(l.TrimEnd('\r')) <= 4096), "DOC-SCHEMA");
        try
        {
            using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 }); var root = doc.RootElement;
            // Complete cfdw-project-2 optional admission (Ruling 271, Ruling 272, Wave 10, Wave 13B, Wave 14, ADR-0015): ["analysis", "setup", "experiments", "cfd", "notebook", "optimizations", "studio"].
            Exact(root, ["format", "projectId", "sources", "designs", "accepted", "cursors", "recovery"], ["analysis", "setup", "experiments", "cfd", "notebook", "optimizations", "studio"]);
            string? format = root.GetProperty("format").GetString();
            Guard.Require(format is "cfdw-project-1" or "cfdw-project-2", "DOC-VERSION");
            int runCount = 0;
            bool hasAnalysis = root.TryGetProperty("analysis", out var analysisElement);
            if (hasAnalysis)
            {
                Exact(analysisElement, ["runs", "polarSamples", "pruned"], ["discrepancies"]);
                Guard.Require(analysisElement.GetProperty("runs").ValueKind == JsonValueKind.Array, "DOC-SCHEMA");
                runCount = analysisElement.GetProperty("runs").GetArrayLength();
                Guard.Require(runCount > 0, "DOC-SCHEMA");
            }
            bool hasSetup = root.TryGetProperty("setup", out var setupElement);
            if (hasSetup)
            {
                Exact(setupElement, "briefs", "goalStates", "drcExclusions");
                Guard.Require(setupElement.GetProperty("briefs").ValueKind == JsonValueKind.Array &&
                              setupElement.GetProperty("goalStates").ValueKind == JsonValueKind.Array &&
                              setupElement.GetProperty("drcExclusions").ValueKind == JsonValueKind.Array, "DOC-SCHEMA");
                int setupCount = setupElement.GetProperty("briefs").GetArrayLength()
                    + setupElement.GetProperty("goalStates").GetArrayLength()
                    + setupElement.GetProperty("drcExclusions").GetArrayLength();
                Guard.Require(setupCount > 0, "DOC-SCHEMA");
            }
            int experimentCount = 0;
            if (root.TryGetProperty("experiments", out var experimentsElement))
            {
                Guard.Require(experimentsElement.ValueKind == JsonValueKind.Array, "DOC-SCHEMA");
                experimentCount = experimentsElement.GetArrayLength();
                Guard.Require(experimentCount > 0, "DOC-SCHEMA");
            }
            bool hasCfd = root.TryGetProperty("cfd", out var cfdElement);
            if (hasCfd)
            {
                Exact(cfdElement, "runs", "fieldEvidence", "candidates");
                Guard.Require(cfdElement.GetProperty("runs").ValueKind == JsonValueKind.Array &&
                              cfdElement.GetProperty("fieldEvidence").ValueKind == JsonValueKind.Array &&
                              cfdElement.GetProperty("candidates").ValueKind == JsonValueKind.Array, "DOC-SCHEMA");
                int cfdCount = cfdElement.GetProperty("runs").GetArrayLength()
                    + cfdElement.GetProperty("fieldEvidence").GetArrayLength()
                    + cfdElement.GetProperty("candidates").GetArrayLength();
                Guard.Require(cfdCount > 0, "DOC-SCHEMA");
            }
            bool hasNotebook = root.TryGetProperty("notebook", out var notebookElement);
            if (hasNotebook)
            {
                Exact(notebookElement, "sessionId", "title", "createdUtc", "requirements", "turns", "candidates", "handoffs", "contentHash");
                Guard.Require(notebookElement.GetProperty("requirements").ValueKind == JsonValueKind.Array &&
                              notebookElement.GetProperty("turns").ValueKind == JsonValueKind.Array &&
                              notebookElement.GetProperty("candidates").ValueKind == JsonValueKind.Array &&
                              notebookElement.GetProperty("handoffs").ValueKind == JsonValueKind.Array, "DOC-SCHEMA");
                int nbCount = notebookElement.GetProperty("requirements").GetArrayLength()
                    + notebookElement.GetProperty("turns").GetArrayLength()
                    + notebookElement.GetProperty("candidates").GetArrayLength()
                    + notebookElement.GetProperty("handoffs").GetArrayLength();
                Guard.Require(nbCount > 0, "DOC-SCHEMA");
            }
            bool hasOptimizations = root.TryGetProperty("optimizations", out var optElement);
            if (hasOptimizations)
            {
                Guard.Require(optElement.ValueKind == JsonValueKind.Array && optElement.GetArrayLength() > 0, "DOC-SCHEMA");
            }
            bool hasStudio = root.TryGetProperty("studio", out var studioElement);
            if (hasStudio)
            {
                Exact(studioElement, ["sessionId", "title", "createdUtc", "foilReqs", "simReqs", "turns", "proofFacts", "contentHash"], ["decisions", "auditEntries", "councilRuns"]);
                Guard.Require(studioElement.GetProperty("foilReqs").ValueKind == JsonValueKind.Array &&
                              studioElement.GetProperty("simReqs").ValueKind == JsonValueKind.Array &&
                              studioElement.GetProperty("turns").ValueKind == JsonValueKind.Array &&
                              studioElement.GetProperty("proofFacts").ValueKind == JsonValueKind.Array, "DOC-SCHEMA");
                int decisionLen = 0;
                if (studioElement.TryGetProperty("decisions", out var decElement) && decElement.ValueKind != JsonValueKind.Null)
                {
                    Guard.Require(decElement.ValueKind == JsonValueKind.Array, "DOC-SCHEMA");
                    decisionLen = decElement.GetArrayLength();
                }
                int auditLen = 0;
                if (studioElement.TryGetProperty("auditEntries", out var audElement) && audElement.ValueKind != JsonValueKind.Null)
                {
                    Guard.Require(audElement.ValueKind == JsonValueKind.Array, "DOC-SCHEMA");
                    auditLen = audElement.GetArrayLength();
                }
                int councilRunLen = 0;
                if (studioElement.TryGetProperty("councilRuns", out var crElement) && crElement.ValueKind != JsonValueKind.Null)
                {
                    Guard.Require(crElement.ValueKind == JsonValueKind.Array, "DOC-SCHEMA");
                    councilRunLen = crElement.GetArrayLength();
                }
                int studioCount = studioElement.GetProperty("foilReqs").GetArrayLength()
                    + studioElement.GetProperty("simReqs").GetArrayLength()
                    + studioElement.GetProperty("turns").GetArrayLength()
                    + studioElement.GetProperty("proofFacts").GetArrayLength()
                    + decisionLen
                    + auditLen
                    + councilRunLen;
                Guard.Require(studioCount > 0, "DOC-SCHEMA");
            }
            Guard.Require(format == RunRecord.Format(runCount, experimentCount, hasSetup, hasCfd, hasNotebook, hasOptimizations, hasStudio), "DOC-SCHEMA");
            foreach (var s in root.GetProperty("sources").EnumerateArray()) Exact(s, "id", "utf8Base64Chunks");
            foreach (var d in root.GetProperty("designs").EnumerateArray()) Exact(d, "id", "parent", "surfaceHash", "evaluator");
            foreach (var a in root.GetProperty("accepted").EnumerateArray())
            {
                Exact(a, "id", "parent", "sourceId", "designId", "operationId", "edit");
                if (a.GetProperty("edit").ValueKind != JsonValueKind.Null)
                    Exact(a.GetProperty("edit"), ["draftId", "generation", "rail", "vertexId"], ["intent", "rule", "curve"]);
            }
            foreach (var c in root.GetProperty("cursors").EnumerateArray()) Exact(c, "sequence", "target", "reason", "operationId");
            var recoveryElement = root.GetProperty("recovery");
            if (recoveryElement.ValueKind != JsonValueKind.Null)
            {
                Exact(recoveryElement, ["draftId", "baseAcceptedId", "generation", "rail", "vertexId", "utf8Base64Chunks"], ["profile", "assignment", "intent"]);
                Guard.Require(recoveryElement.TryGetProperty("profile", out _) == recoveryElement.TryGetProperty("assignment", out _), "DOC-SCHEMA");
            }
            var env = JsonSerializer.Deserialize<Envelope>(bytes, Options)!; Check(env); return env;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or NullReferenceException or KeyNotFoundException) { throw new ContractError("DOC-SCHEMA"); }
    }
    static bool EditTarget(Definition definition, string channel, string vertexId) => channel switch
    {
        "leading" or "trailing" or "dihedral" or "twist" or "thickness" => definition.Curves[channel].Ids.Contains(vertexId),
        "upper" or "lower" => definition.Profiles.Any(profile => (channel == "upper" ? profile.Upper : profile.Lower).Ids.Contains(vertexId)),
        _ => false
    };
    static bool ProfileHas(Definition definition, string vertexId) =>
        definition.Profiles.Any(profile => profile.Upper.Ids.Contains(vertexId) || profile.Lower.Ids.Contains(vertexId));
    // A construction (insert/delete/fair/rebuild) rail names a profile vertex rather than a
    // channel EditTarget knows. Insert's vertex is freshly minted, so only the child has it.
    // Delete's and rebuild's vertex is read off the profile before the operation runs (and
    // rebuild may then renumber every id, per FoilSource.RebuildProfile.NextVertexIds), so
    // only the parent is guaranteed to hold it. Fair renumbers neither, so both must.
    static bool EditReference(Definition child, Definition parent, EditReceipt edit, Func<string, bool>? setupBriefExists = null, Func<string, bool>? optCandidateExists = null) => edit.Rail switch
    {
        "leading" or "trailing" or "dihedral" or "twist" or "thickness" or "upper" or "lower" => edit.Curve is null && edit.Rule is null && EditTarget(child, edit.Rail, edit.VertexId) && EditTarget(parent, edit.Rail, edit.VertexId),
        "insert" => edit.Curve is null && edit.Rule is null && ProfileHas(child, edit.VertexId),
        "delete" or "rebuild" => edit.Curve is null && edit.Rule is null && ProfileHas(parent, edit.VertexId),
        "fair" => edit.Curve is null && edit.Rule is null && ProfileHas(child, edit.VertexId) && ProfileHas(parent, edit.VertexId),
        "dimension" => edit.Curve is null && edit.VertexId is "span" or "root-chord" or "tip-chord" or "corner-chord"
            && (edit.VertexId == "span"
                ? edit.Rule is null
                : edit.Rule is ChordDimension.RootFlat or ChordDimension.Linear),
        "point-type" or "tangent-kind" => edit.Rule is null && edit.Curve is not null &&
            PointModel.EditableCurves.Contains(edit.Curve) &&
            EditTarget(child, edit.Curve, edit.VertexId) && EditTarget(parent, edit.Curve, edit.VertexId),
        "point-add" => edit.Rule is null && edit.Curve is not null &&
            PointModel.EditableCurves.Contains(edit.Curve) &&
            EditTarget(child, edit.Curve, edit.VertexId) && !EditTarget(parent, edit.Curve, edit.VertexId),
        "point-remove" => edit.Rule is null && edit.Curve is not null &&
            PointModel.EditableCurves.Contains(edit.Curve) &&
            EditTarget(parent, edit.Curve, edit.VertexId) && !EditTarget(child, edit.Curve, edit.VertexId),
        // Add station names the profile it created (the child has it, the parent does not, an assignment uses it); Remove names the one it dropped.
        "station-add" => edit.Curve is null && edit.Rule is null && ProfileNamed(child, edit.VertexId) && !ProfileNamed(parent, edit.VertexId) &&
            child.Assignments.Any(item => child.Profiles[item.Profile].Name == edit.VertexId),
        "station-remove" => edit.Curve is null && edit.Rule is null && ProfileNamed(parent, edit.VertexId),
        // Match names the profile the station now uses: the child has it and an assignment uses it (its own, or a fresh one when the old was shared).
        "station-match" => edit.Curve is null && edit.Rule is null && ProfileNamed(child, edit.VertexId) &&
            child.Assignments.Any(item => child.Profiles[item.Profile].Name == edit.VertexId),
        "curve-rebuild" => edit.Rule is null && edit.Curve is not null &&
            PointModel.EditableCurves.Contains(edit.Curve) && edit.VertexId == edit.Curve,
        // A section receipt names the profile at Finish (§3.3): the parent has it, or the child newly assigns it (Make unique, Import).
        "section" => edit.Curve is null && edit.Rule is null && ProfileNamed(child, edit.VertexId) &&
            (ProfileNamed(parent, edit.VertexId) || child.Assignments.Any(item => child.Profiles[item.Profile].Name == edit.VertexId)),
        // Area 1 Setup re-seed receipt (SET-03, Ruling 272): vertexId names the immutable SetupBriefVersion that seeded the revision.
        "seed" => edit.Curve is null && edit.Rule is null && setupBriefExists is not null && setupBriefExists(edit.VertexId),
        // Wave 13A FoilDSL 4.2 rounded & radiused wing tip receipts (docs/design/rounded-wing-tips.md §3.2).
        "tip-cap" => edit.Curve is null && edit.Rule is null && edit.VertexId is "open" or "rounded",
        "tip-tangent" => edit.Curve is "leading" or "trailing" && edit.Rule is "free" or "vertical" && edit.VertexId == child.Curves[edit.Curve].Ids[^1],
        "tip-radius" => edit.Curve is "leading" or "trailing" && edit.Rule is null && edit.VertexId == child.Curves[edit.Curve].Ids[^1],
        // FoilDSL 4.3 tip corners (docs/design/tip-corner-fillet.md §2.4): a radius edit names its corner point and never
        // lands under Round tip; a shape edit names the shape the child has.
        "tip-corner" => edit.Curve is "leading" or "trailing" && edit.Rule is null && edit.VertexId == child.Curves[edit.Curve].Ids[^1] && !child.Corners.Round,
        "tip-corner-shape" => edit.Curve is null && edit.Rule is null && edit.VertexId switch
        {
            "sharp" => child.Corners.IsSharp,
            "round" => child.Corners.Round,
            "radius" => !child.Corners.Round && !child.Corners.IsSharp,
            _ => false
        },
        // Wave 14 Area 4 Optimization accepted candidate receipt (docs/design/local-optimization.md §2).
        "optimize-candidate" => edit.Curve is null && edit.Rule is null && optCandidateExists is not null && optCandidateExists(edit.VertexId),
        // Guided assistant & CFD Studio planned edits committed via CommitAssistantEdit (FR-002, ADR-0015).
        "assistant-edit" => edit.Curve is null && edit.Rule is null && edit.VertexId == "",
        _ => false
    };
    static bool ProfileNamed(Definition definition, string name) => definition.Profiles.Any(profile => profile.Name == name);
    // Same construction rails, against the recovered draft's base: insert/rebuild name a
    // vertex the base does not have yet (or has renumbered), so there is nothing to check there.
    static bool RecoveryReference(Definition definition, string rail, string vertexId) => rail switch
    {
        "leading" or "trailing" or "upper" or "lower" => EditTarget(definition, rail, vertexId),
        "delete" or "fair" => ProfileHas(definition, vertexId),
        "insert" or "rebuild" => true,
        "section" => ProfileNamed(definition, vertexId),
        _ => false
    };
    static void Check(Envelope e)
    {
        Uuid(e.ProjectId);
        if (e.Sources.Length == 0 && e.Designs.Length == 0 && e.Accepted.Length == 0 && e.Cursors.Length == 0)
        {
            Guard.Require(e.Studio is not null && e.Recovery is null && e.Analysis is null && e.Experiments is null &&
                e.Setup is null && e.Cfd is null && e.Notebook is null && e.Optimizations is null, "DOC-REFERENCE");
            StudioRecords.CheckStore(e.Studio!, _ => false, _ => null);
            return;
        }
        Guard.Require(e.Sources.Length > 0 && e.Designs.Length > 0 && e.Accepted.Length > 0 && e.Cursors.Length > 0, "DOC-REFERENCE");
        Guard.Require(e.Sources.Select(x => x.Id).Distinct().Count() == e.Sources.Length && e.Designs.Select(x => x.Id).Distinct().Count() == e.Designs.Length && e.Accepted.Select(x => x.Id).Distinct().Count() == e.Accepted.Length, "DOC-REFERENCE");
        // Native compatibility is checked before parsing any retained source or
        // considering adoption. Both cfdw-cv/2 and cfdw-cv/3 are accepted (Ruling 73 / 269).
        foreach (var design in e.Designs) Guard.Require(Evaluator.IsKnown(design.Evaluator), "DOC-VERSION");
        var parsed = new Dictionary<string, SourceParse>();
        foreach (var s in e.Sources) { Hash(s.Id); byte[] bytes = Decode(s.Utf8Base64Chunks); Guard.Require(Identity.Sha256(bytes) == s.Id, "DOC-INTEGRITY"); var p = SessionSource.Parse(bytes); Guard.Require(p.Definition!.Curves.Values.All(c => !c.MissingIds), "DOC-INTEGRITY"); parsed.Add(s.Id, p); }
        var designs = new Dictionary<string, DesignRow>();
        foreach (var d in e.Designs) { Uuid(d.Id); Hash(d.SurfaceHash!); Guard.Require(designs.Count == 0 ? d.Parent is null : d.Parent is not null && designs.ContainsKey(d.Parent), "DOC-REFERENCE"); designs.Add(d.Id, d); }
        var accepted = new Dictionary<string, AcceptedRow>();
        foreach (var a in e.Accepted)
        {
            Uuid(a.Id); Uuid(a.OperationId); Guard.Require(accepted.Count == 0 ? a.Parent is null : a.Parent is not null && accepted.ContainsKey(a.Parent), "DOC-REFERENCE");
            Guard.Require(parsed.ContainsKey(a.SourceId) && designs.ContainsKey(a.DesignId), "DOC-REFERENCE");
            Guard.Require(parsed[a.SourceId].SurfaceHash! == designs[a.DesignId].SurfaceHash!, "DOC-INTEGRITY");
            // Ruling 269 DR-DF-9(a): a cfdw-cv/2 row whose source requires CF is refused with DOC-VERSION.
            Guard.Require(!(designs[a.DesignId].Evaluator == Evaluator.V2 && Evaluator.NeedsCompatibleFit(parsed[a.SourceId].Definition)), "DOC-VERSION");
            if (a.Parent is not null)
            {
                Guard.Require(a.Edit is not null, "DOC-REFERENCE"); Uuid(a.Edit!.DraftId);
                Guard.Require(a.Edit.Generation is >= 0 and <= 9007199254740991, "DOC-REFERENCE");
                var parent = accepted[a.Parent]; bool same = parsed[a.SourceId].SurfaceHash! == parsed[parent.SourceId].SurfaceHash!;
                Func<string, bool>? briefExists = e.Setup?.Briefs is null ? null : id => e.Setup.Briefs.Any(b => b.BriefId == id);
                Func<string, bool>? optCandidateExists = e.Optimizations is null ? null : id => e.Optimizations.Any(o => o.Candidates.Any(c => c.CandidateId == id));
                Guard.Require(EditReference(parsed[a.SourceId].Definition!, parsed[parent.SourceId].Definition!, a.Edit, briefExists, optCandidateExists), "DOC-REFERENCE");
                Guard.Require(same ? a.DesignId == parent.DesignId : designs[a.DesignId].Parent == parent.DesignId, "DOC-REFERENCE");
            }
            else Guard.Require(a.Edit is null, "DOC-REFERENCE");
            accepted.Add(a.Id, a);
        }
        Guard.Require(e.Sources.All(s => e.Accepted.Any(a => a.SourceId == s.Id)) && e.Designs.All(d => e.Accepted.Any(a => a.DesignId == d.Id)), "DOC-REFERENCE");
        _ = Replay(e);
        if (e.Analysis is not null)
        {
            var ordinals = e.Accepted.Select((row, index) => (row.Id, Ordinal: index + 1)).ToDictionary(item => item.Id, item => item.Ordinal, StringComparer.Ordinal);
            RunRecord.CheckStore(e.Analysis, accepted.ContainsKey, id => ordinals.TryGetValue(id, out int ordinal) ? ordinal : null);
        }
        if (e.Experiments is not null)
        {
            SweepRecords.Check(e.Experiments, e.Analysis, accepted.ContainsKey, id => accepted.TryGetValue(id, out var row) ? designs[row.DesignId].SurfaceHash : null);
        }
        if (e.Setup is not null)
        {
            SetupStore.Check(e.Setup, accepted.ContainsKey, designs.ContainsKey);
        }
        if (e.Cfd is not null)
        {
            CfdRunRecords.CheckStore(e.Cfd, accepted.ContainsKey);
        }
        if (e.Notebook is not null)
        {
            NotebookRecords.CheckStore(
                e.Notebook,
                accepted.ContainsKey,
                id => accepted.TryGetValue(id, out var row) ? designs[row.DesignId].SurfaceHash : null,
                id => e.Setup?.Briefs.Any(b => b.BriefId == id) == true,
                id => e.Setup?.GoalStates.Any(g => g.GoalStateId == id) == true);
        }
        if (e.Optimizations is not null)
        {
            OptimizationRecords.Check(
                e.Optimizations,
                accepted.ContainsKey,
                id => accepted.TryGetValue(id, out var row) ? designs[row.DesignId].SurfaceHash : null);
        }
        if (e.Studio is not null)
        {
            StudioRecords.CheckStore(
                e.Studio,
                accepted.ContainsKey,
                id => accepted.TryGetValue(id, out var row) ? designs[row.DesignId].SurfaceHash : null);
        }
        if (e.Recovery is not null)
        {
            var r = e.Recovery; Uuid(r.DraftId);
            Guard.Require(accepted.ContainsKey(r.BaseAcceptedId) && r.Generation is >= 0 and <= 9007199254740991
                && r.Rail is "leading" or "trailing" or "upper" or "lower" or "insert" or "delete" or "fair" or "rebuild" or "section", "DOC-REFERENCE");
            Guard.Require(r.Rail is not ("insert" or "delete" or "fair" or "rebuild" or "section") || r.Profile is not null, "DOC-REFERENCE");
            // A section recovery's vertex id is the base profile name at entry, the same name as its Profile (§3.3).
            Guard.Require(r.Rail != "section" || r.VertexId == r.Profile, "DOC-REFERENCE");
            var definition = parsed[accepted[r.BaseAcceptedId].SourceId].Definition!;
            Guard.Require(r.VertexId.Length > 0 && r.VertexId.EnumerateRunes().Count() <= 4096 && RecoveryReference(definition, r.Rail, r.VertexId), "DOC-REFERENCE"); _ = Decode(r.Utf8Base64Chunks, allowEmpty: true);
            if (r.Profile is not null)
            {
                // A profile-edit or construction recovery names its target explicitly; a rail
                // recovery (Profile null) keeps the RecoveryReference check above unchanged.
                Guard.Require(r.Rail is "upper" or "lower" or "insert" or "delete" or "fair" or "rebuild" or "section" && (uint)r.Assignment < (uint)definition.Assignments.Length, "DOC-REFERENCE");
                var profile = definition.Profiles[definition.Assignments[r.Assignment].Profile];
                Guard.Require(profile.Name == r.Profile, "DOC-REFERENCE");
                if (r.Rail is "upper" or "lower")
                {
                    var curve = r.Rail == "upper" ? profile.Upper : profile.Lower;
                    Guard.Require(curve.Ids.Contains(r.VertexId), "DOC-REFERENCE");
                }
            }
        }
    }
    public static (string Current, string[] Redo) Replay(Envelope e)
    {
        string? current = null; var redo = new Stack<string>(); var seen = new HashSet<string>(); int nextAccepted = 0;
        for (int i = 0; i < e.Cursors.Length; i++)
        {
            var c = e.Cursors[i]; Uuid(c.OperationId); Guard.Require(c.Sequence == i && seen.Add(c.OperationId), "DOC-REFERENCE");
            var target = e.Accepted.SingleOrDefault(a => a.Id == c.Target); Guard.Require(target is not null, "DOC-REFERENCE");
            switch (c.Reason)
            {
                case "open": Guard.Require(i == 0 && target!.Parent is null, "DOC-REFERENCE"); goto case "apply";
                case "apply":
                    Guard.Require(i > 0 || c.Reason == "open", "DOC-REFERENCE");
                    Guard.Require(nextAccepted < e.Accepted.Length && e.Accepted[nextAccepted] == target && target!.Parent == current && target.OperationId == c.OperationId, "DOC-REFERENCE");
                    nextAccepted++; redo.Clear(); break;
                case "undo":
                    Guard.Require(current is not null && e.Accepted.Single(a => a.Id == current).Parent == c.Target, "DOC-REFERENCE"); redo.Push(current!); break;
                case "redo":
                    Guard.Require(redo.Count > 0 && redo.Peek() == c.Target && target!.Parent == current, "DOC-REFERENCE"); redo.Pop(); break;
                default: throw new ContractError("DOC-REFERENCE");
            }
            current = c.Target;
        }
        Guard.Require(nextAccepted == e.Accepted.Length && current is not null, "DOC-REFERENCE");
        Guard.Require(e.Accepted.Select(a => a.OperationId).Distinct().Count() == e.Accepted.Length, "DOC-REFERENCE");
        return (current!, redo.ToArray());
    }
}

internal sealed record PromotionPlan(PromotionPreview Preview, byte[]? Candidate, string? ProfileName, SourceParse? Parsed, GeometryAssessment? Assessment);

internal sealed record RemovalPlan(RemovalPreview Preview, byte[]? Candidate, SourceParse? Parsed, string ProfileName);

internal sealed record MatchPlan(MatchPreview Preview, byte[]? Candidate, string? ProfileName, SourceParse? Parsed, GeometryAssessment? Assessment);

/// <summary>
/// Promote and Remove over source bytes (design add-station §2, Ruling 252). The promoted profile is built in control-point space by
/// <see cref="PlacementRule"/>, the one rule-A definition, so there is no second evaluator; the deviation is measured through
/// <see cref="Placement.Sections"/> (its measure path, <c>SectionsForMeasure</c>, same bits) on the document before against the document after, never predicted. Nothing here touches the session.
/// </summary>
internal readonly record struct StationGrid(int EtaSamples, int XSamples)
{
    /// <summary>The product's grid, named in the preview and in the copy (Ruling 252).</summary>
    internal static readonly StationGrid Production = new(129, 2001);
    internal string Label => $"sampled on {EtaSamples} eta per interval x {XSamples} x";
}

internal static class StationEdits
{
    internal const double ExactRelative = 1e-12;
    internal const double LimitMeters = 10e-6;

    /// <summary>
    /// Plans the promotion of the slice at <paramref name="eta"/> written as <paramref name="etaText"/>. A domain refusal is returned in the
    /// preview (its <c>RefusalCode</c>); only an out-of-range eta throws. <paramref name="assess"/> certifies the candidate and is not
    /// called when a refusal comes first or when the measured change already rules the promotion out.
    /// </summary>
    /// <summary>
    /// The regime follows the measurement (Ruling 252): R0 only when the neighbours are one record and the measured change is exactly 0,
    /// R1 at or below 1e-12 of chord, R2 above. The record predicate alone never decides.
    /// </summary>
    internal static string Regime(bool sameRecord, double worstRelative) =>
        sameRecord && worstRelative == 0 ? "R0" : worstRelative <= ExactRelative ? "R1" : "R2";

    internal static PromotionPlan Promote(byte[] source, double eta, string etaText, Func<SourceParse, GeometryAssessment> assess, StationGrid? gridOverride = null)
    {
        var grid = gridOverride ?? StationGrid.Production;
        Guard.Require(double.IsFinite(eta) && eta >= 0 && eta <= 1, "DSL-RANGE");
        var definition = FoilSource.Parse(source).Definition ?? throw new ContractError("DSL-PATCH");
        Guard.Require(definition.Kind == "foil", "DSL-TARGET");
        var stations = definition.Assignments;
        double half = definition.HalfSpan;
        // Ruling 252 (S1-Q3): coincident is decided on resolved span positions in metres, not on eta.
        for (int index = 0; index < stations.Length; index++)
            if (Math.Abs(eta * half - stations[index].Eta * half) <= LimitMeters)
                return Refused(eta, etaText, -1, -1, "STATION-COINCIDENT", StationNames.Of(index, stations[index].Eta) + " is already at " +
                    Millimetres(stations[index].Eta * half) + " mm (within the 10 µm join tolerance). Selected it.", index);
        int left = PlacementRule.Bracket(stations.Select(item => item.Eta).ToArray(), eta);
        var l = definition.Profiles[stations[left].Profile];
        var r = definition.Profiles[stations[left + 1].Profile];
        bool same = Placement.SameRecord(l, r);
        // C4 (Ruling 269): when L and R share their own spacing (even inside a mixed document), P keeps L's spacing bitwise (S1 path).
        // Only an R3 pair (different spacings) blends on compatible copies L* and R* on S*.
        bool sharedSpacing = same || FourCurvesShareSpacing(l, r);
        ProfileDefinition blendLeft = l, blendRight = r;
        if (!sharedSpacing)
        {
            var compat = Compatible.Of(definition);
            if (compat.Failed)
                return Refused(eta, etaText, left, left + 1, "STATION-NOT-ASSESSED",
                    "Promote is not available: " + (compat.FailureReason ?? "compatible fit failed."));
            blendLeft = compat.Definition.Profiles[stations[left].Profile];
            blendRight = compat.Definition.Profiles[stations[left + 1].Profile];
        }
        var names = definition.Profiles.Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
        string name = StationNames.Of(left + 1, eta);
        for (int k = 2; names.Contains(name); k++) name = StationNames.Of(left + 1, eta) + "-" + k.ToString(CultureInfo.InvariantCulture);
        string block;
        if (same) block = FoilSource.CopyProfileBlock(source, l.Name, name);
        else
        {
            double thickness = ChannelEvaluator.At(definition.Curves["thickness"], eta);
            Guard.Require(thickness > 0, "DSL-PATCH");
            double weight = Binary64.BlendWeight(eta, stations[left].Eta, stations[left + 1].Eta).Value;
            string provenance = "promoted from the blend of " + l.Name + " and " + r.Name + " at " + etaText;
            block = FoilSource.Utf8.GetString(FoilSource.ProfileBlock(Blend(blendLeft, blendRight, weight, thickness, name, provenance)));
        }
        byte[] candidate = FoilSource.AddAssignment(source, eta, etaText, name, block);
        var parsed = FoilSource.Parse(candidate);
        var (measured, intervals) = MeasurePlan(definition, parsed.Definition!, [(stations[left].Eta, eta), (eta, stations[left + 1].Eta)], grid);
        int etasMeasured = measured.Count;
        var (relative, meters, at, worstRelative) = Measure(source, candidate, measured, grid.XSamples);
        string regime = Regime(same, worstRelative);
        PromotionPreview Report(bool admitted, string? code, string? reason) =>
            new(eta, etaText, left, left + 1, regime, relative, meters, at, admitted, code, reason) { EtaCount = etasMeasured, Grid = grid.Label, MeasuredIntervals = intervals };
        if (regime == "R2" && meters > LimitMeters)
            return new(Report(false, "STATION-INEXACT", "Promote refused: the new station would change the loft by " + Micrometres(meters) + " µm (" +
                relative.ToString("E2", CultureInfo.InvariantCulture) + " of chord) at eta " + at.ToString("F4", CultureInfo.InvariantCulture) +
                ", above the 10 µm limit. Nothing changed."), candidate, name, parsed, null);
        var assessment = assess(parsed);
        if (assessment.Status == GeometryStatus.NotAssessed && assessment.Code == Geometry.OperationBoundCode)
        {
            int differing = DifferingStations(parsed.Definition!);
            return new(Report(false, "STATION-BUDGET", "Promote refused: " + differing.ToString(CultureInfo.InvariantCulture) +
                " stations would have different sections, more than the blend certificate can carry. Make one of them match a neighbour first. Nothing changed."),
                candidate, name, parsed, assessment);
        }
        if (assessment.Status != GeometryStatus.Certified)
            return new(Report(false, "STATION-NOT-ASSESSED", "Promote is not available: the loft is not assessed (" + assessment.Reason + ")."), candidate, name, parsed, assessment);
        return new(Report(true, null, null), candidate, name, parsed, assessment);
    }

    /// <summary>Plans the removal of interior station <paramref name="index"/>: the gap is re-blended by rule A, nothing is fitted (§2.9).</summary>
    internal static RemovalPlan Remove(byte[] source, int index, StationGrid? gridOverride = null)
    {
        var grid = gridOverride ?? StationGrid.Production;
        var definition = FoilSource.Parse(source).Definition ?? throw new ContractError("DSL-PATCH");
        Guard.Require(definition.Kind == "foil" && index >= 0 && index < definition.Assignments.Length, "DSL-TARGET");
        if (index == 0 || index == definition.Assignments.Length - 1)
            throw new ContractError("STATION-ENDPOINT", "Root and tip stations cannot be removed.");
        var (candidate, removed, profile) = FoilSource.RemoveAssignment(source, index);
        var parsedAfter = FoilSource.Parse(candidate);
        var stations = definition.Assignments;
        // Both intervals that join into the gap, plus (C3) every interval touching any bitwise-changed compatible copy.
        var (etas, intervals) = MeasurePlan(definition, parsedAfter.Definition!, [(stations[index - 1].Eta, stations[index].Eta), (stations[index].Eta, stations[index + 1].Eta)], grid);
        var (relative, meters, at, _) = Measure(source, candidate, etas, grid.XSamples);
        var preview = new RemovalPreview(index, relative, meters, at, LimitMeters, meters <= LimitMeters, removed) { EtaCount = etas.Count, Grid = grid.Label, MeasuredIntervals = intervals };
        return new(preview, candidate, parsedAfter, profile);
    }

    /// <summary>
    /// Plans matching interior station <paramref name="index"/> to the blend of its neighbours (design add-station §13.2). The profile is the one
    /// <see cref="Blend"/> builds for Promote at the station's eta, written over the station's whole profile block, so no old tangent row, closure, knot
    /// or provenance survives. Two measurements on the Remove grid: the change now, and the change a later Remove would still make. A domain refusal is in
    /// the preview (<c>RefusalCode</c>); only a bad index or a root/tip station throws.
    /// </summary>
    internal static MatchPlan Match(byte[] source, int index, Func<SourceParse, GeometryAssessment> assess, StationGrid? gridOverride = null)
    {
        var grid = gridOverride ?? StationGrid.Production;
        var definition = FoilSource.Parse(source).Definition ?? throw new ContractError("DSL-PATCH");
        Guard.Require(definition.Kind == "foil" && index >= 0 && index < definition.Assignments.Length, "DSL-TARGET");
        if (index == 0 || index == definition.Assignments.Length - 1)
            throw new ContractError("STATION-ENDPOINT", "Root and tip stations cannot be matched.");
        var stations = definition.Assignments;
        var l = definition.Profiles[stations[index - 1].Profile];
        var r = definition.Profiles[stations[index + 1].Profile];
        var m = definition.Profiles[stations[index].Profile];
        var shared = Enumerable.Range(0, stations.Length).Where(i => i != index && stations[i].Profile == stations[index].Profile).ToArray();
        int tangents = m.Upper.Tangents.Length + m.Lower.Tangents.Length;
        bool same = Placement.SameRecord(l, r);
        bool sharedSpacing = same || FourCurvesShareSpacing(l, r);
        ProfileDefinition blendLeft = l, blendRight = r;
        if (!sharedSpacing)
        {
            var compat = Compatible.Of(definition);
            if (compat.Failed)
                return new(new MatchPreview(index, 0, 0, 0, 0, 0, 0, null, shared, tangents, "STATION-NOT-ASSESSED",
                    "Match is not available: " + (compat.FailureReason ?? "compatible fit failed.")), null, null, null, null);
            blendLeft = compat.Definition.Profiles[stations[index - 1].Profile];
            blendRight = compat.Definition.Profiles[stations[index + 1].Profile];
        }
        // A profile another station also names is first made independent for this one (SF2-I2).
        byte[] work = source;
        string name = m.Name;
        if (shared.Length > 0) (work, name) = FoilSource.MakeIndependent(source, m.Name, index);
        double eta = stations[index].Eta;
        string provenance = "matched to the blend of " + l.Name + " and " + r.Name + " at " + (eta * 100).ToString("0.######", CultureInfo.InvariantCulture) + " %";
        ProfileDefinition matched;
        if (same)
            matched = new ProfileDefinition(name, With(l.Upper, l.Upper.Points.Select(point => point[1]).ToArray()), With(l.Lower, l.Lower.Points.Select(point => point[1]).ToArray()),
                l.Closure, 0, 0) { Provenance = provenance };
        else
        {
            double thickness = ChannelEvaluator.At(definition.Curves["thickness"], eta);
            Guard.Require(thickness > 0, "DSL-PATCH");
            double weight = Binary64.BlendWeight(eta, stations[index - 1].Eta, stations[index + 1].Eta).Value;
            matched = Blend(blendLeft, blendRight, weight, thickness, name, provenance);
        }
        byte[] candidate = FoilSource.ReplaceProfileBlock(work, name, FoilSource.Utf8.GetString(FoilSource.ProfileBlock(matched)));
        var parsed = FoilSource.Parse(candidate);
        var (etas, intervals) = MeasurePlan(definition, parsed.Definition!, [(stations[index - 1].Eta, eta), (eta, stations[index + 1].Eta)], grid);
        var (relative, meters, at, worstRelative) = Measure(source, candidate, etas, grid.XSamples);
        MatchPreview Report(string? code, string? reason, string? regime = null, double[]? residual = null) =>
            new(index, relative, meters, at, residual?[0] ?? 0, residual?[1] ?? 0, residual?[2] ?? 0, regime, shared, tangents, code, reason) { EtaCount = etas.Count, Grid = grid.Label, MeasuredIntervals = intervals };
        if (worstRelative <= ExactRelative)
        {
            // The station already matches, but what a later Remove changes is still measured: only a residual at or below 1e-12 says "exact".
            var (alreadyRelative, alreadyMeters, alreadyAt, alreadyWorst) = RemoveResidual(candidate, index, grid);
            string stationName = StationNames.Of(index, eta);
            string reason = alreadyWorst <= ExactRelative
                ? stationName + " already matches the blend of its neighbours. Remove is exact."
                : stationName + " already matches the blend of its neighbours. Removing it would still change the loft by " + Micrometres(alreadyMeters) + " µm at η " +
                    (alreadyAt * 100).ToString("F1", CultureInfo.InvariantCulture) + " % (sampled).";
            return new(Report("STATION-MATCHED", reason, Regime(same, alreadyWorst), [alreadyRelative, alreadyMeters, alreadyAt]), candidate, name, parsed, null);
        }
        var assessment = assess(parsed);
        if (assessment.Status == GeometryStatus.NotAssessed && assessment.Code == Geometry.OperationBoundCode)
        {
            int differing = DifferingStations(parsed.Definition!);
            return new(Report("STATION-BUDGET", "Match refused: " + differing.ToString(CultureInfo.InvariantCulture) +
                " stations would have different sections, more than the blend certificate can carry. Make one of them match a neighbour first. Nothing changed."),
                candidate, name, parsed, assessment);
        }
        if (assessment.Status != GeometryStatus.Certified)
            return new(Report("STATION-NOT-ASSESSED", "Match is not available: the loft is not assessed (" + assessment.Reason + ")."), candidate, name, parsed, assessment);
        // What a later Remove would still change: the loft with the matched station against the loft without it, on the same grid (with C3 widened intervals if copies change).
        var (residualRelative, residualMeters, residualAt, residualWorst) = RemoveResidual(candidate, index, grid);
        return new(Report(null, null, Regime(same, residualWorst), [residualRelative, residualMeters, residualAt]), candidate, name, parsed, assessment);
    }

    private static (double Relative, double Meters, double AtEta, double WorstRelative) RemoveResidual(byte[] matched, int index, StationGrid grid)
    {
        var beforeDef = FoilSource.Parse(matched).Definition!;
        var (afterRemove, _, _) = FoilSource.RemoveAssignment(matched, index);
        var afterDef = FoilSource.Parse(afterRemove).Definition!;
        var stations = beforeDef.Assignments;
        var (etas, _) = MeasurePlan(beforeDef, afterDef, [(stations[index - 1].Eta, stations[index].Eta), (stations[index].Eta, stations[index + 1].Eta)], grid);
        return Measure(matched, afterRemove, etas, grid.XSamples);
    }

    // C3 (Ruling 269): compare every compatible copy before and after; when any surviving station's compatible copy
    // changes bitwise, add every interval in `after` that touches that changed copy (outside the already-measured adjacent span).
    private static (List<double> Etas, BlendInterval[] Intervals) MeasurePlan(
        Definition before, Definition after, (double From, double To)[] adjacent, StationGrid grid)
    {
        var intervals = new List<(double From, double To)>(adjacent);
        var compatBefore = Compatible.Of(before);
        var compatAfter = Compatible.Of(after);
        if (!compatBefore.Failed && !compatAfter.Failed && (compatBefore.NeedsFit || compatAfter.NeedsFit))
        {
            double adjMin = adjacent.Min(iv => iv.From);
            double adjMax = adjacent.Max(iv => iv.To);
            var beforeByEta = new Dictionary<long, ProfileDefinition>(before.Assignments.Length);
            foreach (var st in before.Assignments)
                beforeByEta[BitConverter.DoubleToInt64Bits(st.Eta)] = compatBefore.Definition.Profiles[st.Profile];

            var extra = new HashSet<(long FromBits, long ToBits)>();
            for (int i = 0; i < after.Assignments.Length; i++)
            {
                long etaBits = BitConverter.DoubleToInt64Bits(after.Assignments[i].Eta);
                if (!beforeByEta.TryGetValue(etaBits, out var prevCopy)) continue;
                var nextCopy = compatAfter.Definition.Profiles[after.Assignments[i].Profile];
                if (SameCopyBits(prevCopy, nextCopy)) continue;
                if (i > 0) AddExtra(after.Assignments[i - 1].Eta, after.Assignments[i].Eta);
                if (i + 1 < after.Assignments.Length) AddExtra(after.Assignments[i].Eta, after.Assignments[i + 1].Eta);
            }

            void AddExtra(double from, double to)
            {
                if (from >= adjMin && to <= adjMax) return;
                if (extra.Add((BitConverter.DoubleToInt64Bits(from), BitConverter.DoubleToInt64Bits(to))))
                    intervals.Add((from, to));
            }
            intervals.Sort((a, b) => a.From != b.From ? a.From.CompareTo(b.From) : a.To.CompareTo(b.To));
        }

        var etas = Grid(grid, intervals.ToArray());
        double half = before.HalfSpan;
        var named = intervals.Select(iv => new BlendInterval(iv.From, iv.To, iv.From * half, iv.To * half)).ToArray();
        return (etas, named);
    }

    private static bool SameCopyBits(ProfileDefinition left, ProfileDefinition right) =>
        ReferenceEquals(left, right) || SameCurveBits(left.Upper, right.Upper) && SameCurveBits(left.Lower, right.Lower);

    private static bool SameCurveBits(Curve left, Curve right)
    {
        if (left.Degree != right.Degree || left.Knots.Length != right.Knots.Length || left.Points.Length != right.Points.Length) return false;
        for (int i = 0; i < left.Knots.Length; i++)
            if (BitConverter.DoubleToInt64Bits(left.Knots[i]) != BitConverter.DoubleToInt64Bits(right.Knots[i])) return false;
        for (int i = 0; i < left.Points.Length; i++)
            if (BitConverter.DoubleToInt64Bits(left.Points[i][0]) != BitConverter.DoubleToInt64Bits(right.Points[i][0]) ||
                BitConverter.DoubleToInt64Bits(left.Points[i][1]) != BitConverter.DoubleToInt64Bits(right.Points[i][1])) return false;
        return true;
    }

    /// <summary>
    /// The profile at the promoted station. Per control index the neighbours' components (camber, unit thickness) are blended with the one
    /// <see cref="PlacementRule.Blend"/>, then P is rescaled about its camber by 1/k so that P, opened alone, has the thickness the slice shows
    /// (k is P's own maximum over the station thickness). Neither scalar changes the loft: the certificate renormalises P by its own maximum.
    /// </summary>
    private static ProfileDefinition Blend(ProfileDefinition l, ProfileDefinition r, double weight, double thickness, string name, string provenance)
    {
        int count = l.Upper.Points.Length;
        double reciprocalL = 1 / Placement.ProfileDifferenceMaximum(l.Upper, l.Lower), reciprocalR = 1 / Placement.ProfileDifferenceMaximum(r.Upper, r.Lower);
        var upper = new double[count];
        var lower = new double[count];
        for (int i = 0; i < count; i++)
        {
            var a = PlacementRule.Components(Binary64.Point(l.Upper.Points[i][1]), Binary64.Point(l.Lower.Points[i][1]), Binary64.Point(reciprocalL));
            var b = PlacementRule.Components(Binary64.Point(r.Upper.Points[i][1]), Binary64.Point(r.Lower.Points[i][1]), Binary64.Point(reciprocalR));
            var (u, d) = PlacementRule.Blend(a, b, Binary64.Point(weight), Binary64.Point(1), Binary64.Point(thickness));
            (upper[i], lower[i]) = (u.Value, d.Value);
        }
        double k = Placement.ProfileDifferenceMaximum(With(l.Upper, upper), With(l.Lower, lower)) / thickness;
        for (int i = 0; i < count; i++)
        {
            double camber = (upper[i] + lower[i]) / 2, halfWidth = (upper[i] - lower[i]) / 2 / k;
            (upper[i], lower[i]) = (camber + halfWidth, camber - halfWidth);
        }
        string closure = l.Closure == "closed" && r.Closure == "closed" ? "closed" : "open";
        return new ProfileDefinition(name, With(l.Upper, upper), With(l.Lower, lower), closure, 0, 0) { Provenance = provenance };
    }

    // Spacing, degree and ids stay the left neighbour's; tangent rows are dropped (they name the neighbour's points).
    private static Curve With(Curve curve, double[] ordinates) => curve with
    {
        Points = curve.Points.Select((point, i) => new[] { point[0], ordinates[i] }).ToArray(),
        Ids = Enumerable.Range(0, curve.Points.Length).Select(i => "cv-" + i.ToString(CultureInfo.InvariantCulture)).ToArray(),
        Tangents = []
    };

    /// <summary>Camber, thickness and their sum differences, 129 eta per interval plus the interval ends, 2001 x: sampled, not a bound.</summary>
    internal static (double Relative, double Meters, double AtEta, double WorstRelative) Measure(byte[] before, byte[] after, IReadOnlyList<double> etas, int xSamples)
    {
        var xs = Enumerable.Range(0, xSamples).Select(i => i / (double)(xSamples - 1)).ToArray();
        var a = SectionsParallel(before, etas, xs);
        var b = SectionsParallel(after, etas, xs);
        return CompareMeasures(a, b, etas, xs.Length);
    }

    /// <summary>Shared surface norm used identically by <see cref="StationEdits"/> and <see cref="Compatible"/> (Ruling 269).</summary>
    internal static (double Relative, double Meters, double AtEta, double WorstRelative) CompareMeasures(
        SectionMeasure[] a, SectionMeasure[] b, IReadOnlyList<double> etas, int xCount)
    {
        double relative = 0, meters = 0, at = etas[0], worstRelative = 0;
        for (int i = 0; i < etas.Count; i++)
        {
            double worst = 0;
            for (int j = 0; j < xCount; j++)
            {
                double camber = b[i].Camber[j] - a[i].Camber[j], width = (b[i].Thickness[j] - a[i].Thickness[j]) / 2;
                worst = Math.Max(worst, Math.Max(Math.Abs(camber + width), Math.Abs(camber - width)));
            }
            worstRelative = Math.Max(worstRelative, worst);
            double placed = worst * a[i].Frame.ChordMeters;
            // The relative figure is the one measured at the eta of the metres maximum, so the copy's pair "<rel> of chord (<um>) at eta" has one owner.
            if (placed > meters) (meters, at, relative) = (placed, etas[i], worst);
        }
        return (relative, meters, at, worstRelative);
    }

    // Each eta is independent, so the etas split across cores; the result is the same samples in the same order. One blended eta costs about
    // 30 ms on the reference laptop (the maximum of the blended unit thickness is searched per eta), so 258 etas on one core is seconds.
    private static SectionMeasure[] SectionsParallel(byte[] source, IReadOnlyList<double> etas, IReadOnlyList<double> xs)
    {
        var samples = new SectionMeasure[etas.Count];
        int chunks = Math.Min(etas.Count, Environment.ProcessorCount);
        Parallel.For(0, chunks, chunk =>
        {
            int from = (int)((long)etas.Count * chunk / chunks), to = (int)((long)etas.Count * (chunk + 1) / chunks);
            var part = Placement.SectionsForMeasure(source, [.. etas.Skip(from).Take(to - from)], xs, CancellationToken.None);
            for (int i = 0; i < part.Count; i++) samples[from + i] = part[i];
        });
        return samples;
    }

    internal static List<double> Grid(StationGrid grid, params (double From, double To)[] intervals)
    {
        var etas = new List<double>();
        foreach (var (from, to) in intervals)
        {
            for (int i = 0; i < grid.EtaSamples - 1; i++) etas.Add(from + (to - from) * i / (grid.EtaSamples - 1));
            etas.Add(to);
        }
        return etas;
    }

    private static int DifferingStations(Definition definition)
    {
        var watch = new ProofBudget();
        int count = 0;
        for (int i = 0; i < definition.Assignments.Length; i++)
            if (i > 0 && !Geometry.SameGeometry(definition.Profiles[definition.Assignments[i - 1].Profile], definition.Profiles[definition.Assignments[i].Profile], watch) ||
                i + 1 < definition.Assignments.Length && !Geometry.SameGeometry(definition.Profiles[definition.Assignments[i].Profile], definition.Profiles[definition.Assignments[i + 1].Profile], watch))
                count++;
        return count;
    }

    private static bool FourCurvesShareSpacing(ProfileDefinition l, ProfileDefinition r) =>
        Placement.SameAbscissa(l.Upper, l.Lower) && Placement.SameAbscissa(l.Upper, r.Upper) && Placement.SameAbscissa(l.Upper, r.Lower);

    private static PromotionPlan Refused(double eta, string etaText, int left, int right, string code, string reason, int? existing = null) =>
        new(new PromotionPreview(eta, etaText, left, right, null, 0, 0, 0, false, code, reason) { ExistingIndex = existing }, null, null, null, null);

    private static string Millimetres(double metres) => (metres * 1000).ToString("F1", CultureInfo.InvariantCulture);
    private static string Micrometres(double metres) => (metres * 1e6).ToString("F1", CultureInfo.InvariantCulture);
}

internal static class SessionSource
{
    internal static SourceParse Parse(byte[] bytes)
    {
        var parsed = FoilSource.Parse(bytes);
        if (!parsed.IsParsed) throw new ContractError(parsed.Diagnostics[0].Code);
        return parsed;
    }
    internal static string Text(byte[] bytes)
    {
        Guard.Require(bytes.Length <= 1_048_576, "DSL-LIMIT");
        try { return FoilSource.Utf8.GetString(bytes); }
        catch (DecoderFallbackException) { throw new ContractError("DSL-LEX"); }
    }
}

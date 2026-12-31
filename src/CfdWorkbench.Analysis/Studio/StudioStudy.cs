using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.Studio;

// The study record of a 3D sweep (item 25; Ruling 347 item 4; the model the Data & Persistence lens reviewed, 2026-12-16). It reuses the
// Area 4 words and types (SweepCase, SweepAttempt, AttemptStateEvent, SweepAttemptState, SolvedAlphaRecord and the selected-attempt rule);
// docs/notes/decision-studio-study-record.md says why it is not a new tier of SweepExperiment.

/// <summary>
/// One case of a study: one wing (the study's confirmed revision) at one operating point. <see cref="Case"/> is the Area 4 case (its
/// <see cref="SweepCase.CaseKey"/> keeps the Area 4 meaning); <see cref="SolvedAlpha"/> is the angle a held load found when the study was
/// confirmed, frozen; <see cref="RunKey"/> is the run's key (<see cref="TypedCaseModel.ComputeCaseKey"/>: foil, point, water, mesh and stop
/// limits), the identity skip-done matches across studies. The operating point carries no load (as <see cref="StudioSolvePlan"/> builds it),
/// so a held load and a fixed angle are the same run when their angles are the same number: a solved angle is rounded to 0.01° and a typed
/// angle is kept as typed (StudioSolvePlan.Point), so 3° typed and a load that solves to 3.00° meet, and 2.375° typed meets no solved angle.
/// </summary>
public sealed record StudioStudyCase(SweepCase Case, SolvedAlphaRecord? SolvedAlpha, string RunKey)
{
    [JsonIgnore]
    public int Index => Case.CaseIndex;

    [JsonIgnore]
    public double SpeedKnots => Case.SpeedMetersPerSecond / DisciplinePresets.KnotsToMps;

    [JsonIgnore]
    public double AlphaDeg => Case.AlphaDeg ?? SolvedAlpha!.AlphaDeg;

    /// <summary>The run's operating point, derived from the case: never stored twice.</summary>
    [JsonIgnore]
    public OperatingPoint Op => new(Case.SpeedMetersPerSecond, Case.PAtm, Case.HRefMeters, Case.Datum, AlphaDeg, null);
}

/// <summary>
/// A confirmed study: one row is exactly one confirmed study. Written once (study.json) and never changed. It keeps the wing it was confirmed
/// for: a resume on another revision is refused, never re-pointed.
/// </summary>
public sealed record StudioStudyDefinition(
    int SchemaVersion,
    string StudyId,
    DateTimeOffset CreatedUtc,
    string Kind,
    SweepDesignRef DesignRef,
    WaterRecord Water,
    double HalfSpanMeters,
    IReadOnlyList<FlowProfileStation> Stations,
    bool Experiment,
    bool StopOnFail,
    IReadOnlyList<StudioStudyCase> Cases,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SquaredTipConsent? SquaredTip = null)
{
    public const int CurrentSchema = 1;

    /// <summary>The only kind built so far: the cases differ only in speed (proposal step 1).</summary>
    public const string SpeedSweep = "speed-sweep";

    /// <summary>
    /// The plan the runner solves: the cases as the points of one Studio plan, on <paramref name="acceptedId"/> (the revision open now, whose
    /// surface is the study's; null: the one it was confirmed on). The wing is its surface: a console seeds a new revision id each time it
    /// opens the same foil, and the run key does not hold the revision id.
    /// </summary>
    public StudioSolvePlan Plan(string? acceptedId = null) => new(acceptedId ?? DesignRef.AcceptedId, DesignRef.SurfaceHash, Water, HalfSpanMeters, Stations,
        Cases.Select(c => new StudioSolvePoint(c.Case.Label ?? "", c.Op, c.SolvedAlpha is not null)).ToArray(), Experiment);

    /// <summary>The content hash the confirmed fact carries: a study.json that no longer matches it is refused.</summary>
    public string ContentHash() => StudioStudyStore.Hash(JsonSerializer.SerializeToUtf8Bytes(this, StudioStudyStore.Json));
}

/// <summary>What one fact says. One stream holds the study's facts and its attempts' facts.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StudioStudyFactKind>))]
public enum StudioStudyFactKind
{
    /// <summary>Sequence 0: the study was confirmed; carries the definition's content hash.</summary>
    Confirmed,

    /// <summary>One state change of one attempt of one case: running (started, then staged on its run folder), or how it ended.</summary>
    Attempt,

    /// <summary>One case's result taken from another study's selected attempt of the same run key (skip-done): the case's next attempt, completed.</summary>
    Reused,

    /// <summary>The study is to stop after the case that is running (asked, or the disk was short).</summary>
    PauseRequested,

    /// <summary>The running case was stopped.</summary>
    StopRequested,

    /// <summary>The study goes on after a pause or a stop.</summary>
    Resumed,

    /// <summary>The study will not be run on.</summary>
    Abandoned
}

/// <summary>Where a reused result came from: the source attempt by identity, and the content hash of the run record it carries.</summary>
public sealed record StudioReusedSource(string StudyId, int CaseIndex, int AttemptIndex, string RunId, string RunKey, string ContentHash);

/// <summary>
/// One fact: one row is exactly one change of the study or of one attempt. Nothing is rewritten; a restart appends. A terminal attempt fact
/// carries the sealed run record by value with its <see cref="RunContentHash"/> (checked on every read), the run folder's name and the flow
/// bundle relative to the runs root.
/// </summary>
public sealed record StudioStudyFact(
    int Seq,
    StudioStudyFactKind Kind,
    DateTimeOffset AtUtc,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CaseIndex = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? AttemptIndex = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AttemptId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SweepAttemptState? State = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Code = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RunFolder = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CfdRunRecord? Run = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RunContentHash = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FlowBundle = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StudioReusedSource? From = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DefinitionHash = null);

/// <summary>A study as read back: its definition and its facts in order.</summary>
public sealed record StudioStudyRecord(StudioStudyDefinition Definition, IReadOnlyList<StudioStudyFact> Facts);

/// <summary>
/// Where studies are kept: <c>&lt;runs root&gt;/studies/&lt;studyId&gt;/</c> with <c>study.json</c> (written once) and <c>facts.jsonl</c>
/// (appended), and beside it the queue's lock and a pause request. Outside the run folders, so retention never touches it. In the runs root,
/// not the project file, so a queue survives a closed window and a restart without a save, and a console study is kept without <c>--out</c>.
/// Reading takes no lock; appending needs the study's <see cref="StudioStudyHold"/>.
/// </summary>
public sealed class StudioStudyStore(string runsRoot)
{
    public const string FolderName = "studies", DefinitionFile = "study.json", FactsFile = "facts.jsonl", LockSuffix = ".lock", PauseSuffix = ".pause-request";

    internal static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string RunsRoot { get; } = Path.GetFullPath(runsRoot);

    public string StudiesFolder => Path.Combine(RunsRoot, FolderName);

    internal string Folder(string studyId)
    {
        NativeProject.Uuid(studyId);   // a lower-case UUID: no path can be made of it
        return Path.Combine(StudiesFolder, studyId);
    }

    internal static string Hash(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>
    /// Writes a new study and holds it: the lock first; then the definition, through a temporary file flushed to the disk and moved into place
    /// (never over another); then the confirmed fact, sequence 0, which is the commit point. A definition with no confirmed fact is not a study.
    /// </summary>
    public StudioStudyHold Create(StudioStudyDefinition definition, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ReadAll(tidy: true);
        string folder = Folder(definition.StudyId);
        Directory.CreateDirectory(folder);
        var hold = TryHold(definition.StudyId) ?? throw new ContractError(StudioStudyCopy.BusyCode, StudioStudyCopy.Busy);
        try
        {
            string path = Path.Combine(folder, DefinitionFile), temp = path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                JsonSerializer.Serialize(stream, definition, Json);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: false);
            hold.Append(new StudioStudyFact(0, StudioStudyFactKind.Confirmed, now, DefinitionHash: definition.ContentHash()));
            return hold;
        }
        catch
        {
            hold.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The study's lock, held until disposed, or null when another queue holds it (the shape of SetupExecutor's run lock: one runner per
    /// study). Taking it drops any pause request already waiting: one written while nobody held the study, or left by a holder that stopped
    /// between taking a request and deleting it, is not for this queue; the ledger says whether the study is paused.
    /// </summary>
    public StudioStudyHold? TryHold(string studyId)
    {
        NativeProject.Uuid(studyId);
        Directory.CreateDirectory(StudiesFolder);
        FileStream stream;
        try
        {
            stream = new FileStream(Path.Combine(StudiesFolder, studyId + LockSuffix), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1,
                FileOptions.DeleteOnClose);
        }
        catch (IOException)
        {
            return null;
        }
        var hold = new StudioStudyHold(this, studyId, stream);
        hold.DropPauseRequest();
        return hold;
    }

    /// <summary>
    /// Asks the queue that holds the study to pause after its case. Only the holder appends, so this writes a request it reads: a temporary
    /// file renamed into place, tried again while Windows still holds a request being deleted.
    /// </summary>
    public void RequestPause(string studyId)
    {
        NativeProject.Uuid(studyId);
        Directory.CreateDirectory(StudiesFolder);
        string path = PauseRequestPath(studyId), temp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        File.WriteAllText(temp, "");
        for (int tries = 0; ; tries++)
        {
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && tries < 20)
            {
                Thread.Sleep(50);
            }
        }
    }

    internal string PauseRequestPath(string studyId) => Path.Combine(StudiesFolder, studyId + PauseSuffix);

    /// <summary>
    /// The study, or null when there is none of that id. Refused by name (<see cref="StudioStudyCopy.DamagedCode"/>) when its definition no
    /// longer matches the confirmed fact, or when a fact before the last cannot be read. A torn last line is not written.
    /// </summary>
    public StudioStudyRecord? Read(string studyId)
    {
        string folder = Folder(studyId), definitionPath = Path.Combine(folder, DefinitionFile), factsPath = Path.Combine(folder, FactsFile);
        byte[] bytes = [];
        if (File.Exists(factsPath))
        {
            using var stream = new FileStream(factsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
        }
        var (facts, _) = ParseFacts(bytes, studyId);
        // Sequence 0 is the commit point: without it there is no study, whatever else the folder holds.
        if (facts.Count == 0) return null;
        StudioStudyDefinition? def = null;
        try
        {
            if (File.Exists(definitionPath))
            {
                using var read = new FileStream(definitionPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                def = JsonSerializer.Deserialize<StudioStudyDefinition>(read, Json);
            }
        }
        catch (JsonException) { }
        if (def is null || facts[0] is not { Kind: StudioStudyFactKind.Confirmed } confirmed || confirmed.DefinitionHash != def.ContentHash() || def.StudyId != studyId)
            throw new ContractError(StudioStudyCopy.DamagedCode, StudioStudyCopy.Damaged(studyId));
        return new StudioStudyRecord(def, facts);
    }

    /// <summary>
    /// Removes the folder of a study that was never committed (a definition with no confirmed fact, left by a confirm that stopped part way),
    /// when no queue holds it. Returns true when one was removed.
    /// </summary>
    public bool RemoveUncommitted(string studyId)
    {
        string folder = Folder(studyId);
        if (!Directory.Exists(folder)) return false;
        using var hold = TryHold(studyId);
        if (hold is null || Read(studyId) is not null) return false;
        Directory.Delete(folder, recursive: true);
        return true;
    }

    /// <summary>
    /// Every readable study in the root, oldest first. A damaged one is left out here and refused by name when it is opened. A read changes
    /// nothing; <paramref name="tidy"/> (only <see cref="Create"/>, a write) also removes the folders of studies that were never committed.
    /// </summary>
    public IReadOnlyList<StudioStudyRecord> ReadAll(bool tidy = false)
    {
        if (!Directory.Exists(StudiesFolder)) return [];
        var all = new List<StudioStudyRecord>();
        foreach (string dir in Directory.EnumerateDirectories(StudiesFolder))
        {
            string id = Path.GetFileName(dir);
            if (!Guid.TryParseExact(id, "D", out _) || id != id.ToLowerInvariant()) continue;
            try
            {
                if (Read(id) is { } study) all.Add(study);
                else if (tidy) RemoveUncommitted(id);
            }
            catch (Exception e) when (e is ContractError or IOException or UnauthorizedAccessException) { }
        }
        return all.OrderBy(s => s.Definition.CreatedUtc).ToArray();
    }

    /// <summary>The newest study that is neither finished nor abandoned, or null.</summary>
    public StudioStudyRecord? NewestUnfinished() => ReadAll().LastOrDefault(s => StudioStudyView.Of(s) is { Finished: false, Abandoned: false });

    /// <summary>
    /// Skip-done across studies: the newest selected, completed, converged and intact attempt of <paramref name="runKey"/> in another study
    /// whose flow bundle is still readable. A run that did not converge is not reused: it has no point to draw.
    /// </summary>
    public (StudioReusedSource Source, StudioAttemptView Attempt)? FindConverged(string runKey, string exceptStudyId)
    {
        foreach (var study in ReadAll().Reverse())
        {
            if (study.Definition.StudyId == exceptStudyId) continue;
            foreach (var c in StudioStudyView.Of(study).Cases)
                if (c.Selected is { Converged: true, Run: { } run, FlowBundle: { } bundle } a && run.RunKey == runKey && File.Exists(Path.Combine(RunsRoot, bundle)))
                    return (new StudioReusedSource(study.Definition.StudyId, c.Case.Index, a.Attempt.AttemptIndex, run.RunId, run.RunKey,
                        CfdRunRecords.ContentHash(run)), a);
        }
        return null;
    }

    /// <summary>
    /// The torn-line rule (lens change 2): every fact is one line ending in a newline and numbered in order. A last line with no newline, or
    /// that does not parse, was not written: it is left out, and <paramref name="valid"/> ends before it. A bad line before the last is refused.
    /// </summary>
    internal static (List<StudioStudyFact> Facts, long Valid) ParseFacts(byte[] bytes, string studyId)
    {
        var facts = new List<StudioStudyFact>();
        long valid = 0;
        int start = 0;
        while (start < bytes.Length)
        {
            int end = Array.IndexOf(bytes, (byte)'\n', start);
            if (end < 0) break;   // a torn last line: not written
            StudioStudyFact? fact;
            try { fact = JsonSerializer.Deserialize<StudioStudyFact>(bytes.AsSpan(start, end - start), Json); }
            catch (JsonException) { fact = null; }
            bool last = Array.IndexOf(bytes, (byte)'\n', end + 1) < 0 && bytes.Length - (end + 1) == 0;
            if (fact is null || fact.Seq != facts.Count)
            {
                if (last) break;   // the last line did not parse: not written
                throw new ContractError(StudioStudyCopy.DamagedCode, StudioStudyCopy.Damaged(studyId));
            }
            facts.Add(fact);
            valid = end + 1;
            start = end + 1;
        }
        return (facts, valid);
    }
}

/// <summary>
/// The one runner's hold on a study: the lock is open (no other queue can take it) until this is disposed, and only this appends. An append
/// cuts a torn last line first, writes one line through to the disk and flushes it, so a mark turned after it never runs ahead of the ledger.
/// </summary>
public sealed class StudioStudyHold : IDisposable
{
    private readonly FileStream lockStream;
    private readonly object gate = new();

    internal StudioStudyHold(StudioStudyStore store, string studyId, FileStream lockStream)
    {
        (Store, StudyId, this.lockStream) = (store, studyId, lockStream);
    }

    public StudioStudyStore Store { get; }

    public string StudyId { get; }

    public StudioStudyRecord Read() => Store.Read(StudyId) ?? throw new ContractError(StudioStudyCopy.NoneCode, StudioSweepCopy.NoStudy);

    public StudioStudyView View() => StudioStudyView.Of(Read());

    /// <summary>Appends <paramref name="fact"/> with the next sequence number (its own is replaced) and returns it as written.</summary>
    public StudioStudyFact Append(StudioStudyFact fact)
    {
        ArgumentNullException.ThrowIfNull(fact);
        lock (gate)
        {
            string path = Path.Combine(Store.Folder(StudyId), StudioStudyStore.FactsFile);
            using var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete, 4096, FileOptions.WriteThrough);
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            var (facts, valid) = StudioStudyStore.ParseFacts(bytes, StudyId);
            if (valid < stream.Length) stream.SetLength(valid);
            var written = fact with { Seq = facts.Count };
            stream.Seek(0, SeekOrigin.End);
            stream.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(written, StudioStudyStore.Json) + "\n"));
            stream.Flush(flushToDisk: true);
            return written;
        }
    }

    /// <summary>Takes a pause asked from another window or console: true when one was waiting (the request is then a fact, and gone).</summary>
    public bool TakePauseRequest(DateTimeOffset now)
    {
        string path = Store.PauseRequestPath(StudyId);
        if (!File.Exists(path)) return false;
        Append(new StudioStudyFact(0, StudioStudyFactKind.PauseRequested, now, Reason: "asked"));
        File.Delete(path);
        return true;
    }

    /// <summary>A pause asked before this queue began is not for it: a resume is the later word.</summary>
    public void DropPauseRequest() => File.Delete(Store.PauseRequestPath(StudyId));

    public void Dispose() => lockStream.Dispose();
}

/// <summary>
/// The mark retention reads in a run folder (<see cref="CfdRunRetention.StudyMarkerFile"/>): <c>{"studyId":..,"caseIndex":..,"finished":..}</c>,
/// a projection of the study's facts for retention, which reads run folders only. <c>finished</c> says this folder's part in its study is done:
/// its attempt has ended in the ledger (with a result, or cancelled, or left by a restart). While false, retention keeps the folder whole
/// (Ruling 333 D6 as amended by Ruling 347 item 5 and Ruling 348). It goes only from false to true, after the fact; it is written to a
/// temporary file and renamed.
/// </summary>
public static class StudioStudyMark
{
    public sealed record Mark(string StudyId, int CaseIndex, bool Finished);

    public static void Write(string runFolder, string studyId, int caseIndex, bool finished)
    {
        string path = Path.Combine(runFolder, CfdRunRetention.StudyMarkerFile), temp = path + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new Mark(studyId, caseIndex, finished), StudioStudyStore.Json));
        File.Move(temp, path, overwrite: true);
    }

    public static Mark? Read(string runFolder)
    {
        string path = Path.Combine(runFolder, CfdRunRetention.StudyMarkerFile);
        try
        {
            if (!File.Exists(path)) return null;
            // Delete sharing: the mark is replaced by a rename while retention or another queue may be reading it (READER-SHARE).
            using var read = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            return JsonSerializer.Deserialize<Mark>(read, StudioStudyStore.Json);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The run folder of a case folder: the folder directly under <paramref name="runsRoot"/> that holds it; null when it is not under the root.</summary>
    public static string? RunFolderOf(string caseDirectory, string runsRoot)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(runsRoot));
        for (var dir = new DirectoryInfo(Path.GetFullPath(caseDirectory)); dir?.Parent is { } parent; dir = parent)
            if (string.Equals(Path.TrimEndingDirectorySeparator(parent.FullName), root, StringComparison.OrdinalIgnoreCase))
                return dir.FullName;
        return null;
    }

    /// <summary>
    /// Brings the marks of <paramref name="view"/>'s study in line with its ledger (lens change 7): a folder whose attempt has ended there is
    /// marked finished. Idempotent; never turns a mark back, and never touches a folder whose attempt has not ended. Returns the folders turned.
    /// </summary>
    public static IReadOnlyList<string> Reconcile(string runsRoot, StudioStudyView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var turned = new List<string>();
        foreach (var attempt in view.Cases.SelectMany(c => c.Attempts))
        {
            if (attempt.RunFolder is not { } name || attempt.Attempt.State is SweepAttemptState.Running or SweepAttemptState.Pending) continue;
            string folder = Path.Combine(runsRoot, name);
            if (Read(folder) is { Finished: false } mark && mark.StudyId == view.Definition.StudyId)
            {
                Write(folder, mark.StudyId, mark.CaseIndex, finished: true);
                turned.Add(name);
            }
        }
        return turned;
    }
}

/// <summary>One attempt as folded from its facts: the Area 4 attempt, the sealed run it carries, whether that copy is intact, and where it came from.</summary>
public sealed record StudioAttemptView(SweepAttempt Attempt, CfdRunRecord? Run, bool Intact, string? RunFolder, string? FlowBundle, StudioReusedSource? From)
{
    /// <summary>Computed at read (lens change 8): the run's converged label exists, and its copy matches its content hash.</summary>
    public bool Converged => Attempt.State == SweepAttemptState.Completed && Run is { } run && Intact && StudioStudyView.ConvergedLabel(run) is not null;
}

/// <summary>One case as derived: its attempts in order and the selected one (the highest attempt index, the Area 4 rule).</summary>
public sealed record StudioCaseView(StudioStudyCase Case, IReadOnlyList<StudioAttemptView> Attempts)
{
    public StudioAttemptView? Selected => Attempts.Count == 0 ? null : Attempts[^1];

    public SweepAttemptState State => Selected?.Attempt.State ?? SweepAttemptState.Pending;

    /// <summary>A case has its result when its selected attempt completed: converged or not. A failed or cancelled attempt is run again, and one that was
    /// refused for its squared tip was never solved.</summary>
    public bool Done => State == SweepAttemptState.Completed && Selected?.Run?.Events[^1].Code != WingShapeRule.RefusalCode;

    public bool Converged => Selected?.Converged == true;
}

/// <summary>One point of a speed curve: a converged case's window means, or a gap with its reason (never drawn as a value).</summary>
public sealed record StudioCurvePoint(int CaseIndex, double SpeedKnots, double AlphaDeg, double? Cl, double? Cd, double? LiftOverDrag, string? Gap);

/// <summary>
/// A study as derived from its ledger on every read (Ruling 347 item 4): the attempts, progress, the converged label and the curves are
/// worked out, never stored. The ledger is the source: nothing here reads the project's runs or filters them by experiment id.
/// </summary>
public sealed record StudioStudyView(StudioStudyDefinition Definition, IReadOnlyList<StudioCaseView> Cases, bool PauseRequested, bool StopRequested,
    bool Abandoned, IReadOnlyList<StudioStudyFact> Facts)
{
    public bool Finished => Cases.All(c => c.Done);

    public int DoneCount => Cases.Count(c => c.Done);

    /// <summary>Cases whose last attempt is running: running while its queue holds the lock, left by a restart when the holder finds it.</summary>
    public IEnumerable<StudioCaseView> Running => Cases.Where(c => c.State == SweepAttemptState.Running);

    /// <summary>The first case without a result: where a queue starts or goes on.</summary>
    public StudioCaseView? Next => Cases.FirstOrDefault(c => !c.Done);

    /// <summary>The label every surface gives a run (<see cref="CfdRunProjection.ConvergedLabel"/>), for a sealed copy that is intact.
    /// A study has no revisions at hand, so of a run saved before its deviation was recorded it says that this is not known.</summary>
    public static string? ConvergedLabel(CfdRunRecord run)
    {
        string? label = CfdRunProjection.ConvergedLabel(run, intact: true);
        return label is not null && run is { Section: null, ShapeDeviation: null } ? WingShapeCopy.ConvergedDeviationUnknown + label["Converged: ".Length..] : label;
    }

    public static StudioStudyView Of(StudioStudyRecord study)
    {
        ArgumentNullException.ThrowIfNull(study);
        var def = study.Definition;
        bool paused = false, stopped = false, abandoned = false;
        var attempts = def.Cases.Select(_ => new List<StudioAttemptView>()).ToArray();
        foreach (var fact in study.Facts)
        {
            switch (fact.Kind)
            {
                case StudioStudyFactKind.PauseRequested: paused = true; continue;
                case StudioStudyFactKind.StopRequested: stopped = true; continue;
                case StudioStudyFactKind.Resumed: (paused, stopped) = (false, false); continue;
                case StudioStudyFactKind.Abandoned: abandoned = true; continue;
                case StudioStudyFactKind.Confirmed: continue;
            }
            if (fact is not { CaseIndex: { } i, AttemptIndex: { } n, AttemptId: { } id, State: { } state } || i < 0 || i >= attempts.Length) continue;
            var list = attempts[i];
            var prior = list.Count > 0 && list[^1].Attempt.AttemptIndex == n ? list[^1] : null;
            if (prior is null && list.Count > 0 && list[^1].Attempt.AttemptIndex >= n) continue;   // only a later attempt starts a new one
            var events = prior?.Attempt.Events.ToList() ?? [];
            events.Add(new AttemptStateEvent(events.Count, state, fact.AtUtc, fact.Code, fact.Reason));
            var run = fact.Run ?? prior?.Run;
            bool intact = fact.Run is null ? prior?.Intact ?? true : fact.RunContentHash == CfdRunRecords.ContentHash(fact.Run);
            var attempt = new SweepAttempt(id, i, n, prior?.Attempt.PriorAttemptId ?? (list.Count > 0 ? list[^1].Attempt.AttemptId : null),
                state == SweepAttemptState.Completed ? run?.RunId : null, def.Cases[i].SolvedAlpha, null, events);
            var view = new StudioAttemptView(attempt, run, intact, fact.RunFolder ?? prior?.RunFolder, fact.FlowBundle ?? prior?.FlowBundle, fact.From ?? prior?.From);
            if (prior is null) list.Add(view);
            else list[^1] = view;
        }
        var cases = def.Cases.Select((c, i) => new StudioCaseView(c, attempts[i])).ToArray();
        return new StudioStudyView(def, cases, paused, stopped, abandoned, study.Facts);
    }

    /// <summary>
    /// The speed curves, from the finished cases only: Cl, Cd (the run's window means) and lift over drag against speed. A case without a
    /// converged, intact result is a gap with its reason. Ordered by speed. Above 25 knots the mesh has the thinner wall layer, so a curve
    /// across that speed includes a mesh change (FR-086).
    /// </summary>
    public IReadOnlyList<StudioCurvePoint> Curve() => Cases.OrderBy(c => c.Case.Case.SpeedMetersPerSecond).Select(c =>
    {
        double knots = c.Case.SpeedKnots, alpha = c.Case.AlphaDeg;
        if (c.Converged && c.Selected?.Run?.ResidualSummary is { } r)
            return new StudioCurvePoint(c.Case.Index, knots, alpha, r.ClWindowMean, r.CdWindowMean, r.CdWindowMean > 0 ? r.ClWindowMean / r.CdWindowMean : null, null);
        string gap = c.Selected switch
        {
            { Intact: false } => StudioStudyCopy.GapDamaged,
            { Attempt.State: SweepAttemptState.Completed } => StudioStudyCopy.GapNotConverged,
            { Attempt.State: SweepAttemptState.Running } => StudioStudyCopy.GapRunning,
            _ => StudioStudyCopy.GapNotRun
        };
        return new StudioCurvePoint(c.Case.Index, knots, alpha, null, null, null, gap);
    }).ToArray();

    /// <summary>
    /// One curve against speed in knots, as the Area 4 chart's points and gap markers: <paramref name="pick"/> chooses Cl, Cd or lift over
    /// drag from each point (lift over drag is the mean Cl over the mean Cd of one run, never a mean of ratios).
    /// </summary>
    public (IReadOnlyList<SweepPlotPoint> Points, IReadOnlyList<SweepGapMarker> Gaps) Series(Func<StudioCurvePoint, double?> pick)
    {
        ArgumentNullException.ThrowIfNull(pick);
        var points = new List<SweepPlotPoint>();
        var gaps = new List<SweepGapMarker>();
        foreach (var p in Curve())
        {
            string label = string.Create(CultureInfo.InvariantCulture, $"{p.SpeedKnots:0.#} kn at {p.AlphaDeg:0.0}°");
            if (p.Gap is null && pick(p) is { } y) points.Add(new SweepPlotPoint(p.CaseIndex, p.SpeedKnots, y, null, label));
            else gaps.Add(new SweepGapMarker(p.CaseIndex, p.SpeedKnots, "STU-STUDY-GAP", p.Gap ?? StudioStudyCopy.GapNotRun, label + ": " + (p.Gap ?? StudioStudyCopy.GapNotRun)));
        }
        return (points, gaps);
    }
}

/// <summary>The check before the hours, and before each case (Ruling 347 item 5; lens change 9): the disk the cases left need against the disk free.</summary>
public static class StudioStudyDisk
{
    /// <summary>
    /// What one case may take, from the largest run folder measured for its mesh (FR-077 proof): 3.8 GB on the standard first cell (the
    /// example wing at 8 knots) and 4.8 GB on the thinner one (the tapered wing at 30 knots; the example wing took 4.5 GB there). The solver
    /// writes in the run folder (the case's /mnt path, ICfdRunSubstrate.cs:465), so the runs root's drive is the one that fills.
    /// assume: another wing's mesh is not much larger than these; confirm by the five-speed live sweep's folder sizes. If false, a case can
    /// start that fills the disk; the check before each case narrows that to one case.
    /// </summary>
    public const long StandardCellBytes = (long)(3.8 * 1024 * 1024 * 1024), ThinCellBytes = (long)(4.8 * 1024 * 1024 * 1024);

    public static long BytesFor(StudioStudyCase c, WaterRecord water) =>
        StudioSolvePlan.TakesThinCell(c.Case.SpeedMetersPerSecond, water) ? ThinCellBytes : StandardCellBytes;

    /// <summary>The disk free where <paramref name="runsRoot"/> is, or null when it cannot be read.</summary>
    public static long? FreeBytes(string runsRoot)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(runsRoot))!).AvailableFreeSpace; }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The statement of need against free, and whether it is short (or the free space could not be read).</summary>
    public static (string Statement, bool Short) Check(IReadOnlyCollection<StudioStudyCase> cases, WaterRecord water, long? freeBytes)
    {
        long need = cases.Sum(c => BytesFor(c, water));
        if (freeBytes is not { } free) return (StudioStudyCopy.DiskUnknown(cases.Count, need), true);
        return free >= need ? (StudioStudyCopy.DiskEnough(cases.Count, need, free), false) : (StudioStudyCopy.DiskShort(cases.Count, need, free), true);
    }
}

/// <summary>The words of a study (COPY-1250 onward).</summary>
public static class StudioStudyCopy
{
    public const string DamagedCode = "STU-STUDY-DAMAGED", DiskCode = "STU-STUDY-DISK", NoneCode = "STU-STUDY-NONE", CountCode = "STU-STUDY-COUNT",
        ChangedCode = "STU-STUDY-CHANGED", BusyCode = "STU-STUDY-BUSY", SolverLiveCode = "STU-STUDY-SOLVER-LIVE", RestartCode = "STU-STUDY-RESTART";

    public static string Damaged(string studyId) =>
        $"The record of sweep {Short(studyId)} cannot be read as it was written, so it is not run or changed. Start a new sweep with /solve sweep."; // COPY-1250

    public const string GapNotConverged = "did not converge"; // COPY-1251
    public const string GapRunning = "still solving"; // COPY-1252
    public const string GapNotRun = "not run yet"; // COPY-1253
    public const string GapDamaged = "its record does not match what was written"; // COPY-1264

    public const string Busy = "This sweep is already running in another window or console. Type /solve pause there, or wait for it to end."; // COPY-1265

    private static string Gb(long bytes) => (bytes / (1024.0 * 1024 * 1024)).ToString("0.0", CultureInfo.InvariantCulture);

    public static string DiskEnough(int cases, long need, long free) => string.Create(CultureInfo.InvariantCulture,
        $"Disk: {cases} run{(cases == 1 ? "" : "s")} need about {Gb(need)} GB; {Gb(free)} GB is free."); // COPY-1254

    public static string DiskShort(int cases, long need, long free) => string.Create(CultureInfo.InvariantCulture,
        $"Not started: {cases} run{(cases == 1 ? "" : "s")} need about {Gb(need)} GB of disk and only {Gb(free)} GB is free. Free some space, then type /solve resume."); // COPY-1255

    public static string DiskUnknown(int cases, long need) => string.Create(CultureInfo.InvariantCulture,
        $"Not started: {cases} run{(cases == 1 ? "" : "s")} need about {Gb(need)} GB of disk, and the free space could not be read."); // COPY-1256

    public static string Short(string studyId) => studyId.Length >= 8 ? studyId[..8] : studyId;
}

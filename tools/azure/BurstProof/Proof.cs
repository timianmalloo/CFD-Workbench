using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Azure;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace BurstProof;

/// <summary>What burst_run.py knows of the setup that it made, and the terms of the run. It stands in the folder of the run, which is outside every repository.</summary>
internal sealed record ProofTerms(Guid SubscriptionId, string Region, string ResourceGroup, string BatchAccount, string StorageAccount, string PoolId, string VmSize, string VmFamily, int Cores,
    int TimeLimitMinutes, decimal HourlyRate, decimal OtherCosts, decimal Limit);

/// <summary>The case of a run: the one of a local run that the project holds, or (<see cref="Proof.Alone"/>) one that is built from a drawing and compared with nothing.</summary>
/// <param name="Cells">Of a wing, from its mesh, which is built here in memory; a section has none here.</param>
/// <param name="MaxSteps">The solve ends there at the latest.</param>
internal sealed record ProofCase(string RunKey, string Kind, string LocalRunId, double SpeedMs, double AngleDeg, int Files, long Bytes, int? Cells, int MaxSteps, string? FoilClass, double? OuterLeanDeg, double? CornerLeanDeg);

/// <summary>What a person gives with a drawing, in the words of <c>cfd-run run</c>.</summary>
/// <param name="WatchedWinglet">The one winglet that is solved although its mesh leans past the warning (Ruling 459 D3).</param>
internal sealed record ProofPoint(double SpeedMs, double AngleDeg, double TemperatureC = 15, bool Fresh = false, CfdRunSettings? Settings = null, bool WatchedWinglet = false);

internal sealed record ProofSent(string JobId, Guid RunId, string RunKey, DateTimeOffset DeadlineUtc, decimal HighestCost);

/// <param name="Difference">Azure minus here; null when one side has no value.</param>
/// <param name="Band">Provisional, by nobody ruled (spec, A6).</param>
internal sealed record ProofValue(string Name, double? Here, double? Azure, double? Difference, double Band, bool? Inside);

/// <param name="Converged">The run completed and has the product's own Converged label. With the steps and the gate of y+ it is what the campaign calls solved (burst_run.py, falls_short).</param>
/// <param name="YPlusPassed">The last gate, after the solve; null when it did not judge y+.</param>
internal sealed record ProofResult(string State, string? Reason, string? AzureState, string? HereState, double? AzureSolveMinutes, double? HereSolveMinutes, long? AzureCells, long? HereCells, IReadOnlyList<ProofValue> Values, string? HowItEnded = null,
    bool Converged = false, int? Steps = null, bool? YPlusPassed = null);

/// <summary>The two moments of a proof run at which the product works. In between the files travel, and none of that is here.</summary>
internal static class Proof
{
    internal const string ProjectFile = "project.cfdw", SendFolder = "send", BackFolder = "back";

    /// <summary>In the place of a local run: the case comes from a drawing, and its result is compared with nothing.</summary>
    internal const string Alone = "none";

    /// <summary>The longest solve that this tool sends; burst_run.py takes a shorter one from the cells and the steps, and shows its highest cost.</summary>
    internal static readonly TimeSpan LongestTime = TimeSpan.FromMinutes(440);

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow, RespectRequiredConstructorParameters = true };

    /// <summary>Builds the case and its upload, and writes nothing: what cannot be sent is refused here, before anything exists in Azure.</summary>
    internal static ProofCase Check(string projectPath, BurstCaseKind kind, string? localRunId, ProofPoint? point = null)
    {
        using var session = Open(projectPath, localRunId);
        var (runId, model, upload) = CaseOf(session, kind, localRunId, point);
        int? cells = null;
        CfdCellLean? lean = null;
        CfdFoilClass? foil = null;
        if (kind == BurstCaseKind.Wing)
        {
            byte[] source = session.AcceptedSourceOf(model.Inputs.AcceptedId)!;
            var mesh = StructuredCase.BuildMesh(System.Text.Encoding.UTF8.GetString(upload.Files.Single(f => f.Name == StructuredCase.DictPath).Bytes), source).Mesh;
            (cells, lean, foil) = (mesh.Cells, StructuredMeshQuality.Measure(mesh).Lean, FoilClassRule.Of(source));
            // What the product would refuse after the solve is refused before it is paid for.
            if (CellLeanRule.Holds(foil, lean) && point is not { WatchedWinglet: true })
                throw new ContractError(CellLeanRule.HeldCode, "This is a winglet whose cells lean past the warning, and the app holds it before the solve. Only the one watched solve of Ruling 459 goes on: say watched-winglet=yes.");
            if (WingShapeDeviation.CanBeOff(source) && WingShapeRule.SolveRefusal(model.Inputs.SurfaceHash, WingShapeDeviation.Measure(source, model.EffectiveMesh.FirstLayerHeightMeters), null) is { } squared)
                throw new ContractError(WingShapeRule.RefusalCode, squared);
        }
        return new ProofCase(model.ComputeCaseKey(), kind.ToString(), runId, model.Op.Speed, model.Op.AlphaDeg, upload.Files.Count, upload.Files.Sum(f => (long)f.Bytes.Length), cells, model.MaxIterations,
            foil?.Class, lean?.Outer.Degrees, lean?.Corner.Degrees);
    }

    /// <summary>
    /// Writes to <paramref name="folder"/> what goes to Azure (<c>send</c>), a copy of the project, and the journal of the run. The time limit runs from now,
    /// so this comes last before the files go.
    /// </summary>
    internal static async Task<ProofSent> PrepareAsync(string projectPath, BurstCaseKind kind, string? localRunId, string termsPath, string folder, TimeProvider clock, ProofPoint? point = null)
    {
        var terms = JsonSerializer.Deserialize<ProofTerms>(File.ReadAllBytes(termsPath), Json) ?? throw new ContractError(AzureCodes.RequestInvalid, "The terms of the run cannot be read.");
        using var session = Open(projectPath, localRunId);
        var (_, model, upload) = CaseOf(session, kind, localRunId, point);
        // A run alone comes home into a project of its own; the drawing or the project that it came from is not written to.
        byte[] project = localRunId == Alone ? session.SaveImage() : File.ReadAllBytes(projectPath);
        var now = clock.GetUtcNow();
        var setup = new BurstSetup(Guid.Empty, terms.SubscriptionId, terms.Region, terms.ResourceGroup, terms.BatchAccount, terms.StorageAccount, terms.PoolId, terms.VmSize, terms.VmFamily, terms.Cores, terms.Limit, now, null);
        var plan = new BurstPlan(Guid.NewGuid(), model.ComputeCaseKey(), Guid.Parse(NativeProject.Read(project).ProjectId), model.Inputs.AcceptedId, session.RevisionOf(model.Inputs.AcceptedId).Ordinal, kind,
            "openfoam-esi", "v2512", terms.SubscriptionId, terms.Region, terms.VmSize, 1, TimeSpan.FromMinutes(terms.TimeLimitMinutes), terms.Limit, model.Op, model.Water);
        var price = new BurstPrice(terms.HourlyRate, terms.OtherCosts, false, now);
        BurstLimits.Check(plan, price, kind == BurstCaseKind.Wing ? LongestTime : null);
        var deadline = now + plan.TimeLimit - BurstLimits.UploadReserve;
        decimal highest = BurstLimits.HighestCost(plan, price);

        string send = Path.Combine(folder, SendFolder), sentCase = Path.Combine(send, "case", plan.JobId);
        if (Directory.Exists(send)) throw new ContractError(AzureCodes.RequestInvalid, "This folder holds a run already. Give a new one.");
        foreach (var file in upload.Files.Append(new BurstFile(BurstJob.RequestFile, BurstJob.Request(plan, deadline, upload))))
        {
            string path = Path.Combine(sentCase, file.Name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, file.Bytes).ConfigureAwait(false);
        }
        await File.WriteAllBytesAsync(Path.Combine(send, "job.json"), BurstJob.Body(setup, plan)).ConfigureAwait(false);
        await File.WriteAllBytesAsync(Path.Combine(folder, ProjectFile), project).ConfigureAwait(false);

        using var store = await AzurePlacesStore.EnterAsync(folder).ConfigureAwait(false);
        var places = (store.Places with { Setup = setup }).Begin(new BurstJournalEntry(plan.RunId, plan.RunKey, plan.ProjectId, plan.AcceptedId, plan.Kind, plan.Op, plan.Water, plan.Region,
            terms.TimeLimitMinutes, deadline, plan.SpendLimit, price.HourlyRate, price.ReadAt, highest, BurstState.Prepared, now, CfdCaseModels.SettingsOf(model)));
        foreach (var state in new[] { BurstState.Uploaded, BurstState.Submitting, BurstState.Submitted }) places = places.Move(plan.RunId, state, now);
        store.Save(places);
        return new ProofSent(plan.JobId, plan.RunId, plan.RunKey, deadline, highest);
    }

    /// <summary>Takes the returned files through the product's own collect into the copy of the project, and sets the two runs side by side.</summary>
    internal static async Task<ProofResult> CollectAsync(string folder, Guid runId, string localRunId, TimeProvider clock, Func<string, ReturnedList, string, CfdExecution, AzureRunSubstrate>? substrate = null)
    {
        string path = Path.Combine(folder, ProjectFile);
        using var session = Open(path, null);
        using var store = await AzurePlacesStore.EnterAsync(folder).ConfigureAwait(false);
        bool alone = localRunId == Alone;
        var here = alone ? null : session.ReadCfdLedger().Runs.Single(r => r.Run.RunId == localRunId).Run;
        // A collect that ended well leaves no entry in the journal: its row stands in the project.
        if (store.Places.Journal.All(e => e.RunId != runId) && session.ReadCfdLedger().Runs.FirstOrDefault(r => r.Run.RunId == runId.ToString("D")) is { } done)
            return Compare(nameof(FetchState.Ready), done.Run, here, LastStep(folder));
        var azure = new FolderAzure(Path.Combine(folder, BackFolder));
        var client = new BurstClient(azure, azure, clock);
        var note = alone ? new CfdRunStartNote(AloneCode, AloneReason) : null;
        // Check refused a leaning winglet that nobody asked for, so one that comes home here is the watched one.
        var collect = substrate is null ? new BurstCollect(client, clock) { StartNote = note, TakesHeldWinglet = alone } : new BurstCollect(client, clock) { StartNote = note, TakesHeldWinglet = alone, Substrate = substrate };
        var got = await collect.CollectAsync(store, runId, new Project(session, path), Path.Combine(folder, "runs")).ConfigureAwait(false);
        var result = Compare(got.State.ToString(), got.Run, here, LastStep(folder));
        await File.WriteAllBytesAsync(Path.Combine(folder, "comparison.json"), JsonSerializer.SerializeToUtf8Bytes(result, Json)).ConfigureAwait(false);
        return result;
    }

    /// <summary>The last step whose fields came home, from the node's own list; null when it cannot be read.</summary>
    private static int? LastStep(string folder)
    {
        try
        {
            using var list = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, BackFolder, "result.json")));
            return list.RootElement.GetProperty("finalTime").GetInt32();
        }
        catch (Exception e) when (e is IOException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    /// <summary>What stands in the row of a run that has no local one beside it.</summary>
    internal const string AloneCode = "AZ-COMPARED-WITH-NOTHING", AloneReason = "Solved in Azure. Compared with nothing: no run of this case on this computer was put beside it.";

    internal static ProofResult Compare(string state, CfdRunRecord? there, CfdRunRecord? here, int? steps = null)
    {
        ProofValue Value(string name, Func<CfdRunRecord, double?> of, double band, bool share = false)
        {
            double? a = here is null ? null : of(here), b = there is null ? null : of(there), d = b - a;
            return new ProofValue(name, a, b, d, band, d is null ? null : Math.Abs(share ? d.Value / a!.Value : d.Value) <= band);
        }
        return new ProofResult(state, there?.Events[^1].Reason, there?.CurrentState.ToString(), here?.CurrentState.ToString(), there?.Resources.WallMs / 6e4, here?.Resources.WallMs / 6e4, there?.Resources.Cells, here?.Resources.Cells,
        [
            Value("Cl", r => r.ResidualSummary?.ClWindowMean, 0.001),
            Value("Cd", r => r.ResidualSummary?.CdWindowMean, 0.0002),
            Value("y+ p95 (share)", r => r.MeshGate?.YPlusP95, 0.05, share: true)
        ], there is null ? null : CfdRunProjection.ConvergedLabel(there, intact: true),
            Converged: there is { CurrentState: CfdRunState.Completed } && CfdRunProjection.ConvergedLabel(there, intact: true) is not null,
            Steps: steps, YPlusPassed: there?.MeshGate is { IsScreenOnly: false, YPlusP95: not null } gate ? gate.Passed : null);
    }

    /// <summary>The project with its runs; for a run alone a new project that holds the one drawing: the file itself, or the accepted design of a project.</summary>
    private static AuthoringSession Open(string path, string? localRunId)
    {
        byte[] bytes = File.ReadAllBytes(path);
        if (localRunId == Alone)
        {
            if (NativeProject.IsProjectPath(path))
            {
                using var project = Open(path, null);
                bytes = project.Snapshot().Source;
            }
            var drawing = new AuthoringSession();
            drawing.Open(bytes, new Guid(SHA256.HashData(bytes).AsSpan(0, 16)).ToString("D"), true);   // the id of the revision is in the case key, so one drawing has one id: what is checked is what is sent
            return drawing;
        }
        var session = new AuthoringSession();
        session.Reopen(bytes);
        return session;
    }

    /// <summary>The case of the named local run, or of the last completed one of this kind. It is refused when today's code no longer builds the same case.</summary>
    private static (string LocalRunId, TypedCaseModel Model, BurstUpload Upload) CaseOf(AuthoringSession session, BurstCaseKind kind, string? localRunId, ProofPoint? point)
    {
        if (localRunId == Alone != point is not null) throw new ContractError(AzureCodes.RequestInvalid, "A point goes with a drawing, and a drawing needs its speed and its angle. A local run has its own.");
        if (point is { } at)
        {
            var water = WaterTable.At(at.TemperatureC, at.Fresh ? 0 : OperatingPoints.SaltSalinityGPerKg);
            if (kind == BurstCaseKind.Wing && RunSetupRefusals.SpeedRefusal(at.SpeedMs, water, SpeedUnit.MetresPerSecond, at.AngleDeg) is { } tooFast) throw new ContractError(RunSetupRefusals.SpeedCode, tooFast);
            var built = CfdCaseRun.Model(session, kind == BurstCaseKind.Wing ? CfdCaseKind.Wing : CfdCaseKind.Section, OperatingPoints.Custom(at.SpeedMs, at.AngleDeg, hRef: 0.5), water, settings: at.Settings);
            built.ValidateInputs();
            return (Alone, built, BurstUpload.Of(built, session.AcceptedSourceOf(built.Inputs.AcceptedId)!));
        }
        var local = session.ReadCfdLedger().Runs.Select(r => r.Run).LastOrDefault(r => localRunId is null
                ? r.CurrentState == CfdRunState.Completed && r.Execution is null && (r.Section is null) == (kind == BurstCaseKind.Wing) : r.RunId == localRunId)
            ?? throw new ContractError(AzureCodes.RequestInvalid, "The project holds no completed run of this kind from this computer, so there is nothing to compare with.");
        if ((local.Section is null) != (kind == BurstCaseKind.Wing)) throw new ContractError(AzureCodes.RequestInvalid, "The named run is of the other kind.");
        var model = CfdCaseRun.Model(session, kind == BurstCaseKind.Wing ? CfdCaseKind.Wing : CfdCaseKind.Section, local.Op, local.Water, local);
        return (local.RunId, model, BurstUpload.Of(model, session.AcceptedSourceOf(model.Inputs.AcceptedId) ?? throw new ContractError(AzureCodes.RequestInvalid, "The design of the run is not in the project.")));
    }

    /// <summary>The words `name=value` of a point, each by the name that <c>cfd-run run</c> has for it; null when there is none. An unknown word, or a value that is no number, is refused.</summary>
    internal static ProofPoint? PointOf(IReadOnlyList<string> words)
    {
        if (words.Count == 0) return null;
        static ContractError Bad(string name) => new(AzureCodes.RequestInvalid, "A word of the point is not known, is there twice, or has no good value: " + name + ".");
        var given = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string word in words)
            if (word.Split('=', 2) is not [var name, var value] || !given.TryAdd(name, value)) throw Bad(word);
        double? Number(string name) => !given.Remove(name, out string? text) ? null : double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : throw Bad(name);
        double? Positive(string name) => Number(name) is not { } v ? null : v > 0 ? v : throw Bad(name);
        int? Count(string name) => Positive(name) is not { } v ? null : v == Math.Floor(v) && v <= 100_000 ? (int)v : throw Bad(name);
        bool Is(string name, string yes, string no) => given.Remove(name, out string? text) && (text == yes || (text == no ? false : throw Bad(name)));
        var point = new ProofPoint(Positive("speed") ?? throw Bad("speed"), Number("alpha") ?? throw Bad("alpha"), Number("water-temp") ?? 15, Is("water", "fresh", "salt"),
            new CfdRunSettings(Count("max-iterations"), Positive("first-cell-um") is { } um ? um is >= 0.5 and <= 100 ? (double)((decimal)um / 1_000_000m) : throw Bad("first-cell-um") : null,
                Positive("refine") is { } refine ? new StructuredGridStudy(Refinement: refine) : null, null, Positive("cl-band"), Positive("cd-band")), Is("watched-winglet", "yes", "no"));
        return given.Count == 0 ? point : throw Bad(given.Keys.First());
    }

    internal static string Text<T>(T value) => JsonSerializer.Serialize(value, Json);

    private sealed class Project(AuthoringSession session, string path) : IBurstProject
    {
        public AuthoringSession Session => session;

        public async Task SaveAsync(CancellationToken ct)
        {
            await File.WriteAllBytesAsync(path + ".new", session.SaveImage(), ct).ConfigureAwait(false);
            File.Move(path + ".new", path, overwrite: true);
        }

        public async Task<byte[]?> ReadSavedAsync(CancellationToken ct) => await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
    }
}

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Azure;

internal sealed record NodeRequest(int SchemaVersion, Guid RunId, string RunKey, string Kind, string Solver, string SolverVersion, DateTimeOffset DeadlineUtc, int LeastWorkMinutes, IReadOnlyList<NodeFile> Files);

internal sealed record NodeFile(string Name, long Bytes, string Sha256);

/// <summary>
/// What the computer in Azure does with one case: the mesh step and the solve step of a local run, by the same code, inside the time that is left;
/// then each result file under its fixed name, and last the list of them. It has no network client and it judges nothing.
/// </summary>
public static partial class NodeRun
{
    /// <summary>The mesh hash of a run that made no mesh.</summary>
    private static readonly string NoMesh = new('0', 64);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };

    /// <summary>0: solved. 1: a step failed or the time ran out, and the list says which. 2: the case is not the one that was sent, so nothing ran; the list names the file, when the request itself could be read.</summary>
    public static async Task<int> RunAsync(string requestPath, string workRoot, string outFolder, string bundleSha256, string? processor, ICfdRunSubstrate steps, TimeProvider clock, IReadOnlyList<string>? newerPackages = null, CancellationToken ct = default)
    {
        if (Read(requestPath) is not { } request) return 2;
        var prepared = new SolverLauncher(workRoot).PrepareExclusiveRunDirectory(request.RunKey);
        string? other = null;
        var wing = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in request.Files)
        {
            string to = ReturnedCase.At(prepared.RunDirectory, file.Name);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            byte[]? bytes = null;
            try { bytes = ReturnedCase.ReadBytes(ReturnedCase.At(Path.GetDirectoryName(requestPath)!, file.Name)); }
            catch (IOException) { }   // a file that is not there is not the one that was sent
            if (bytes is null || bytes.Length != file.Bytes || Convert.ToHexStringLower(SHA256.HashData(bytes)) != file.Sha256) { other = file.Name; break; }
            await File.WriteAllBytesAsync(to, bytes, ct).ConfigureAwait(false);
            if (file.Name is StructuredCase.DictPath or StructuredCase.FoilPath) wing[file.Name] = bytes;
        }

        ReturnedStep? mesh = null, solve = null;
        string poly = NoMesh;
        int ranks = 1;
        bool parts = false;   // the last written time still lies in parts, so what stands under its name is no result
        var left = request.DeadlineUtc - clock.GetUtcNow();
        if (other is not null)
            mesh = new ReturnedStep(1, 0, false, null, $"Nothing was started: {other} is not the file of the sealed request.");
        else if (left < TimeSpan.FromMinutes(request.LeastWorkMinutes))
            await File.WriteAllTextAsync(Path.Combine(prepared.RunDirectory, MeshLog), "Too little time was left, so nothing was started.\n", ct).ConfigureAwait(false);
        else
        {
            // Every file was compared with the request by now, so these two are the wing that the steps hold the folder against.
            if (request.Kind == "wing" && steps is LocalCfdRunSubstrate own) own.TakeVerifiedWing(prepared.RunDirectory, wing[StructuredCase.DictPath], wing[StructuredCase.FoilPath]);
            using var limit = new CancellationTokenSource(left, clock);
            using var end = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, ct);
            async Task<ReturnedStep> StepAsync(SubstrateStepKind kind)
            {
                var step = await steps.ExecuteStepAsync(new SubstrateStepRequest(request.RunKey, prepared.RunDirectory, prepared.HomeDirectory, CfdBackendKind.OpenFoamEsi, kind), end.Token).ConfigureAwait(false);
                ranks = Math.Max(ranks, step.Ranks);
                bool good = step is { ExitCode: 0, FailureReason: null, Cancelled: false, TimedOut: false };
                return new ReturnedStep(good ? 0 : step.ExitCode == 0 ? 1 : step.ExitCode, step.DurationMs / 1000.0, step.TimedOut || limit.IsCancellationRequested, step.PeakRssBytes, good ? null : ReturnedStep.Plain(step.FailureReason));
            }

            mesh = await StepAsync(SubstrateStepKind.Mesh).ConfigureAwait(false);
            if (mesh is { ExitCode: 0, TimedOut: false })
            {
                // checkMesh leaves sets of cells beside the mesh. They are no part of it and do not come back, so the hash must not hold them.
                string sets = Path.Combine(prepared.RunDirectory, "constant", "polyMesh", "sets");
                if (Directory.Exists(sets)) Directory.Delete(sets, recursive: true);
                poly = CfdResumeGate.ComputePolyMeshHash(prepared.RunDirectory) ?? NoMesh;
                solve = await StepAsync(SubstrateStepKind.Solve).ConfigureAwait(false);
                // The deadline ended a parallel solve: the last time that it wrote still lies in parts. The reserve of the upload pays for this, so it has a limit of its own.
                if (solve.TimedOut && Directory.Exists(Path.Combine(prepared.RunDirectory, "processor0")))
                {
                    var rebuilt = await steps.ExecuteStepAsync(new SubstrateStepRequest(request.RunKey, prepared.RunDirectory, prepared.HomeDirectory, CfdBackendKind.OpenFoamEsi, SubstrateStepKind.Rebuild, Timeout: RebuildLimit), ct).ConfigureAwait(false);
                    parts = rebuilt is not { ExitCode: 0, FailureReason: null, Cancelled: false, TimedOut: false };
                }
            }
        }

        // A step that was refused before it started leaves no log, and a list that names no file counts as none at home.
        if (mesh is { ExitCode: not 0 } && Source(prepared.RunDirectory, "log-mesh.gz", 0) is null)
            await File.WriteAllTextAsync(Path.Combine(prepared.RunDirectory, MeshLog), (mesh.Reason ?? $"The mesh step ended with exit {mesh.ExitCode} and wrote no log.") + "\n", ct).ConfigureAwait(false);

        Directory.CreateDirectory(outFolder);
        int time = Directory.EnumerateDirectories(prepared.RunDirectory).Select(d => int.TryParse(Path.GetFileName(d), NumberStyles.None, CultureInfo.InvariantCulture, out int t) ? t : 0).DefaultIfEmpty(0).Max();
        // A solve that was ended, or a rebuild that failed, can leave a cut field. Then no field goes, and the list says that none is there.
        if (parts || solve is not { ExitCode: 0, TimedOut: false } && !BurstJob.ResultFiles.Where(ReturnedCase.IsSolved).Select(n => Source(prepared.RunDirectory, n, time)).OfType<string>().All(f => ReturnedCase.IsWholeField(f, null)))
            time = 0;
        var rows = new List<ReturnedFile>();
        foreach (string name in BurstJob.ResultFiles)
        {
            if (Source(prepared.RunDirectory, name, time) is not { } from) continue;
            string to = Path.Combine(outFolder, name);
            long clear;
            await using (var source = ReturnedCase.Open(from))
            {
                clear = source.Length;
                await using var zip = new GZipStream(File.Create(to), CompressionLevel.Optimal);
                await source.CopyToAsync(zip, ct).ConfigureAwait(false);
            }
            await using var packed = ReturnedCase.Open(to);
            rows.Add(new ReturnedFile(name, packed.Length, Convert.ToHexStringLower(await SHA256.HashDataAsync(packed, ct).ConfigureAwait(false)), clear));
        }
        // The list comes last: a folder with a list is a whole result.
        string list = Path.Combine(outFolder, "result.json");
        await File.WriteAllBytesAsync(list + ".part", JsonSerializer.SerializeToUtf8Bytes(new ReturnedList(1, request.RunId, request.RunKey, bundleSha256, poly, ranks, 1, time, processor, mesh, solve, rows, newerPackages), Json), ct).ConfigureAwait(false);
        File.Move(list + ".part", list, overwrite: true);
        return other is not null ? 2 : solve is { ExitCode: 0, TimedOut: false } ? 0 : 1;
    }

    public static string ReadText(string path) => ReturnedCase.ReadText(path);

    /// <summary>The processor's own name from <c>/proc/cpuinfo</c>, as the run row takes it; null when it does not say.</summary>
    public static string? Processor(string cpuInfo)
    {
        string name = ModelLine().Match(cpuInfo).Groups[1].Value;
        string clean = string.Join(' ', new string([.. name.Where(c => char.IsAsciiLetterOrDigit(c) || " ()@.,+-".Contains(c))]).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return clean.Length == 0 ? null : clean[..Math.Min(clean.Length, 100)];
    }

    /// <summary>assume: 5 of the 15 minutes of the reserve. A rebuild of 4.8 million cells took under a minute on 2027-01-02; one that needs more, or fails, brings no fields, and the run says so.</summary>
    private static readonly TimeSpan RebuildLimit = TimeSpan.FromMinutes(5);

    private const string MeshLog = "log.structuredMesh";

    /// <summary>The request, when it is one that this program can have been sent. Every name in it is on the list of an upload, so none leaves the case folder.</summary>
    private static NodeRequest? Read(string path)
    {
        try
        {
            var request = JsonSerializer.Deserialize<NodeRequest>(ReturnedCase.ReadBytes(path), Json);
            return request is { SchemaVersion: 1, Kind: "wing" or "section", Solver: "openfoam-esi", SolverVersion: "v2512", LeastWorkMinutes: > 0, Files.Count: > 0 } && Key().IsMatch(request.RunKey)
                && request.Files.All(f => f.Name != BurstJob.RequestFile && BurstUpload.AllNames.Contains(f.Name, StringComparer.Ordinal))
                && new[] { StructuredCase.DictPath, StructuredCase.FoilPath }.All(n => request.Files.Any(f => f.Name == n) == (request.Kind == "wing"))   // what makes a wing, whole or not at all
                && request.Files.Select(f => f.Name).Distinct(StringComparer.Ordinal).Count() == request.Files.Count ? request : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Where the case folder has a result file; null when the run did not come to it.</summary>
    private static string? Source(string caseDirectory, string name, int time)
    {
        string[] places = name switch
        {
            "log-mesh.gz" => [MeshLog, "log.blockMesh"],
            "log-checkMesh.gz" => ["log.checkMesh"],
            "log-solve.gz" => ["log.mpirun", "log.simpleFoam"],
            "log-decompose.gz" => ["log.decomposePar"],
            "log-reconstruct.gz" => ["log.reconstructPar"],
            _ => ReturnedCase.Place(name, time.ToString(CultureInfo.InvariantCulture)) is { } place && !(time == 0 && ReturnedCase.IsSolved(name)) ? [place] : []
        };
        return places.Select(p => ReturnedCase.At(caseDirectory, p)).FirstOrDefault(File.Exists);
    }

    [GeneratedRegex(@"^model name\s*:\s*(.+)$", RegexOptions.CultureInvariant | RegexOptions.Multiline)] private static partial Regex ModelLine();
    [GeneratedRegex(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant)] private static partial Regex Key();
}

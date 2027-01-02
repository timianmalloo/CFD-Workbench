using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Azure;

/// <summary>The mesh that this computer expects of a case: its size and the names of its patches.</summary>
public sealed record ExpectedMesh(MeshCounts Counts, IReadOnlySet<string> Patches, CfdCellLean? Lean = null, IReadOnlyList<MeshMeasurePlace>? Places = null)
{
    /// <summary>From the staged case: the blocks of a section, or the wing's mesh built here in memory for its size alone.</summary>
    public static ExpectedMesh Of(string caseDirectory, CancellationToken ct)
    {
        string blocks = Path.Combine(caseDirectory, "system", "blockMeshDict");
        if (File.Exists(blocks)) return new(BlockMeshCounts.Of(ReturnedCase.ReadText(blocks)), new HashSet<string>(StringComparer.Ordinal) { "wing", "farfield", "frontAndBack" });
        using var source = ReturnedCase.Open(ReturnedCase.At(caseDirectory, StructuredCase.FoilPath));
        using var copy = new MemoryStream();
        source.CopyTo(copy);
        byte[] foil = copy.ToArray();
        var mesh = StructuredCase.BuildMesh(ReturnedCase.ReadText(ReturnedCase.At(caseDirectory, StructuredCase.DictPath)), foil, ct).Mesh;
        var read = LocalCfdRunSubstrate.ReadQuality(() => StructuredMeshQuality.Measure(mesh, ct), foil);   // the hold of a winglet rests on it, as in a local run
        int largest = 0;
        for (int f = 0; f + 1 < mesh.FaceStart.Length; f++) largest = Math.Max(largest, mesh.FaceStart[f + 1] - mesh.FaceStart[f]);
        return new(new MeshCounts(mesh.Points, mesh.Faces, mesh.Neighbour.Length, mesh.Cells, largest), mesh.Patches.Select(p => p.Name).ToHashSet(StringComparer.Ordinal), read.Lean, read.Places);
    }
}

/// <summary>Puts the files that a run returned where a local run would have written them, one by one, and looks at each before it gets its place.</summary>
internal static partial class ReturnedCase
{
    private const long LargestLog = 64L << 20;

    internal static string At(string caseDirectory, string relative) => Path.Combine(caseDirectory, relative.Replace('/', Path.DirectorySeparatorChar));

    internal static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

    internal static byte[] ReadBytes(string path)
    {
        using var file = Open(path);
        using var copy = new MemoryStream();
        file.CopyTo(copy);
        return copy.ToArray();
    }

    internal static string ReadText(string path)
    {
        using var reader = new StreamReader(Open(path), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    internal static ContractError Unsafe() => new(AzureCodes.BundleUnsafe, "A result file is damaged or not safe, so nothing was stored from it. The files stay in Azure.");

    /// <summary>The place of a returned file in the case folder; null for a log, and for a file that is not part of the case. <paramref name="time"/> is the last iteration.</summary>
    internal static string? Place(string name, string time) => name switch
    {
        "mesh-points.gz" or "mesh-faces.gz" or "mesh-owner.gz" or "mesh-neighbour.gz" or "mesh-boundary.gz" => "constant/polyMesh/" + name[5..^3],
        "cellDeterminant.gz" => "0/cellDeterminant",
        "U.gz" or "p.gz" or "nuTilda.gz" or "k.gz" or "omega.gz" => time + "/" + name[..^3],
        "forceCoeffs.gz" => "postProcessing/forceCoeffs/0/coefficient.dat",
        "solverInfo.gz" or "yPlus.gz" or "wallShearStress.gz" => $"postProcessing/{name[..^3]}/0/{name[..^3]}.dat",
        "wingYPlus.gz" => $"postProcessing/wingYPlus/{time}/yPlus_wing.raw",
        "wingPressure.gz" => $"postProcessing/wingSurface/{time}/p_wing.raw",
        "wingShear.gz" => $"postProcessing/wingSurface/{time}/wallShearStress_wing.raw",
        _ => null
    };

    /// <summary>A field of the solve: at iteration 0 the case holds its start values under the same name.</summary>
    internal static bool IsSolved(string name) => IsField(name) && name != "cellDeterminant.gz";

    private static bool IsField(string name) => name is "cellDeterminant.gz" or "U.gz" or "p.gz" or "nuTilda.gz" or "k.gz" or "omega.gz";

    /// <summary>Unpacks the listed files that <paramref name="wanted"/> names. A file that is not in the list is left out: the code that needs it says so, as for a local run.</summary>
    internal static void Put(string resultFolder, ReturnedList list, string caseDirectory, Func<string, bool> wanted, MeshCounts counts, CancellationToken ct)
    {
        string time = list.FinalTime.ToString(CultureInfo.InvariantCulture);
        foreach (var file in list.Files.Where(f => wanted(f.Name)))
        {
            if (Place(file.Name, time) is not { } place) continue;
            string path = At(caseDirectory, place);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var to = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                Unpack(Path.Combine(resultFolder, file.Name), file.UnpackedBytes, to, ct);
            if (IsField(file.Name)) CheckField(path, counts.Cells);
        }
    }

    /// <summary>A log with nothing in it that names the node: its host, its processes and its folders. Empty when the run returned none.</summary>
    internal static string Log(string resultFolder, ReturnedList list, string name, CancellationToken ct)
    {
        if (list.Files.FirstOrDefault(f => f.Name == name) is not { } file) return "";
        if (file.UnpackedBytes > LargestLog) throw Unsafe();
        using var clear = new MemoryStream();
        Unpack(Path.Combine(resultFolder, name), file.UnpackedBytes, clear, ct);
        return Scrub(Encoding.UTF8.GetString(clear.GetBuffer(), 0, (int)clear.Length));
    }

    internal static string Scrub(string log)
    {
        var hosts = new HashSet<string>(HostLine().Matches(log).Select(m => m.Groups[1].Value).Concat(HostEntry().Matches(log).Select(m => m.Groups[1].Value)).Where(h => h.Length > 0), StringComparer.Ordinal);
        string clean = PlaceLine().Replace(log, "${1}(on the node)");
        clean = NodePath().Replace(clean, "(a path on the node)");
        foreach (string host in hosts.OrderByDescending(h => h.Length)) clean = clean.Replace(host, "azure-node", StringComparison.Ordinal);
        return clean;
    }

    private static void Unpack(string path, long bytes, Stream to, CancellationToken ct)
    {
        try
        {
            using var zip = new GZipStream(Open(path), CompressionMode.Decompress);
            byte[] piece = new byte[1 << 16];
            long all = 0;
            for (int read; (read = zip.Read(piece)) > 0;)
            {
                ct.ThrowIfCancellationRequested();
                if ((all += read) > bytes) throw Unsafe();
                to.Write(piece, 0, read);
            }
            if (all != bytes) throw Unsafe();
        }
        catch (InvalidDataException) { throw Unsafe(); }
    }

    /// <summary>A field holds one value for each cell, or one for all: its count is looked at before a reader takes memory for it.</summary>
    private static void CheckField(string path, long cells)
    {
        if (!IsWholeField(path, cells)) throw Unsafe();
    }

    /// <summary>
    /// Whether a field holds as many values as it says, and as the mesh has cells where <paramref name="cells"/> is given, and then goes on to the line
    /// with which OpenFOAM ends a file. A solver or a rebuild that was ended leaves a file that begins well and stops anywhere. It is read line by line and nothing of it is kept.
    /// </summary>
    internal static bool IsWholeField(string path, long? cells)
    {
        byte[] start = new byte[4096];
        using var file = Open(path);
        string head = Encoding.ASCII.GetString(start, 0, file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false));
        var values = FieldStart().Match(head);
        if (!values.Success) return false;
        long? count = values.Groups[1].Success ? long.Parse(values.Groups[1].Value, CultureInfo.InvariantCulture) : null;
        if (count is not null && cells is not null && count != cells) return false;
        file.Position = values.Index + values.Length;   // ASCII, so a character is a byte
        using var reader = new StreamReader(file, Encoding.ASCII, false, 1 << 16);
        if (count is { } want)
        {
            string? rest = reader.ReadLine();
            if (rest is null) return false;
            if (rest.Trim().Length == 0)   // one value a line; a list of a few values stands on one line, and its bracket too
            {
                for (long n = 0; n < want; n++)
                    if (reader.ReadLine() is not { Length: > 0 } value || value[0] == ')' || value[0] == '(' && value[^1] != ')') return false;
                if (reader.ReadLine()?.Trim() != ")") return false;
            }
            else if (!rest.Contains(");", StringComparison.Ordinal)) return false;
        }
        string last = "";
        while (reader.ReadLine() is { } line)
            if (!string.IsNullOrWhiteSpace(line)) last = line;
        last = last.TrimEnd();
        return last.StartsWith("// *****", StringComparison.Ordinal) && last.EndsWith("* //", StringComparison.Ordinal);   // the whole line with which OpenFOAM ends each file
    }

    [GeneratedRegex(@"internalField\s+(?:uniform\s|nonuniform\s+List<(?:scalar|vector)>\s*(\d{1,18})\s*\()", RegexOptions.CultureInvariant)] private static partial Regex FieldStart();
    [GeneratedRegex(@"^Host[ \t]*:[ \t]*""?([^""\r\n]+?)""?[ \t]*\r?$", RegexOptions.CultureInvariant | RegexOptions.Multiline)] private static partial Regex HostLine();
    // The list of hosts of a parallel run: `(name 16)`, or `"name.1234"` for each process.
    [GeneratedRegex(@"^[ \t]*[(""]([^\s()""]+?)(?:\.\d+""| \d+\))[ \t]*\r?$", RegexOptions.CultureInvariant | RegexOptions.Multiline)] private static partial Regex HostEntry();
    [GeneratedRegex(@"^((?:Exec|Host|PID|Case|Date|Time)[ \t]*:[ \t]*)(?!\r?$)[^\r\n]*", RegexOptions.CultureInvariant | RegexOptions.Multiline)] private static partial Regex PlaceLine();
    [GeneratedRegex(@"(?<![\w/])/(?:mnt|home|root|opt|tmp|var|etc)/[^\s""')]*", RegexOptions.CultureInvariant)] private static partial Regex NodePath();
}

/// <summary>
/// The place where today's pipeline meets a run that was solved in Azure. It starts nothing: each step gives the pipeline what the node returned, and
/// the pipeline judges it as it judges a local run. A log is stored only after it was scrubbed.
/// </summary>
public sealed class AzureRunSubstrate(string resultFolder, ReturnedList list, string runFolder, CfdExecution execution) : ICfdRunSubstrate
{
    /// <summary>What is measured of the mesh, and what is expected of it; a check with a mesh of its own replaces both.</summary>
    internal Func<string, SubstrateProcessResult, CheckMeshSummary, double?, SubstrateProcessResult> Measure { get; init; } = LocalCfdRunSubstrate.Measure;
    internal Func<string, CancellationToken, ExpectedMesh> Expect { get; init; } = ExpectedMesh.Of;

    private ExpectedMesh? expected;

    /// <summary>No distro runs anything here, so the run has no log of its own: the journal is the one place of a run in flight.</summary>
    public string? DistroName => null;

    public CfdExecution? Execution => execution;

    public Task<int?> ReadCoreCountAsync(CancellationToken ct) => Task.FromResult<int?>(Math.Max(list.Ranks, StructuredCase.Ranks));

    public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, CancellationToken ct) =>
        StageCaseAsync(model, files, new Dictionary<string, byte[]>(), ct);

    /// <summary>Stages the case as a local run does. A folder that an earlier try left is a copy of what is still here, so it is made again.</summary>
    public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, IReadOnlyDictionary<string, byte[]> binaryFiles, CancellationToken ct)
    {
        if (Directory.Exists(runFolder)) Directory.Delete(runFolder, recursive: true);
        return new LocalCfdRunSubstrate(runFolder).StageCaseAsync(model, files, binaryFiles, ct);
    }

    public Task<SubstrateProcessResult> ExecuteStepAsync(SubstrateStepRequest request, CancellationToken ct) => Task.Run(() => request.Step switch
    {
        SubstrateStepKind.Mesh => MeshStep(request, ct),
        SubstrateStepKind.Solve => SolveStep(request, ct),
        SubstrateStepKind.SampleFlow => throw new ContractError("CFD-FLOW-SAMPLE", "A run on Azure takes no velocity sample yet."),   // the pipeline keeps the words and the row
        _ => throw new InvalidOperationException("A returned run has no step " + request.Step + ".")
    }, ct);

    private SubstrateProcessResult MeshStep(SubstrateStepRequest request, CancellationToken ct)
    {
        string mesh = Store(request, "log-mesh.gz", "log.mesh", ct), check = Store(request, "log-checkMesh.gz", "log.checkMesh", ct);
        if (list.Mesh is not { } step) return Ended(new ReturnedStep(-1, 0, false, null), mesh) with { FailureReason = "The computer in Azure had too little time left, so it ended before the mesh." };
        var ended = Ended(step, mesh + check);
        if (step.ExitCode != 0 || step.TimedOut) return ended with { FailureReason = Said(step) };
        expected = Expect(request.CaseDirectory, ct);
        ReturnedCase.Put(resultFolder, list, request.CaseDirectory, n => n.StartsWith("mesh-", StringComparison.Ordinal) || n == "cellDeterminant.gz", expected.Counts, ct);
        string poly = Path.Combine(request.CaseDirectory, "constant", "polyMesh");
        ReturnedMesh.Check(name => File.Exists(Path.Combine(poly, name)) ? ReturnedCase.Open(Path.Combine(poly, name)) : throw ReturnedCase.Unsafe(), expected.Counts, expected.Patches, ct);
        if (CfdResumeGate.ComputePolyMeshHash(request.CaseDirectory) != list.PolyMeshHash)
            throw new ContractError(AzureCodes.BundleHash, "The mesh that came back is not the one that was solved, so nothing was stored. The files stay in Azure. Collect again.");
        CheckMeshSummary summary;
        try { summary = OpenFoamMeshLog.ParseCheckMesh(check); }
        catch (ContractError) { return ended; }   // no metrics: the gate of the pipeline refuses the mesh
        return Measure(request.CaseDirectory, ended, summary, request.RootChordMeters) with { CellLean = expected.Lean, MeshPlaces = expected.Places };
    }

    private SubstrateProcessResult SolveStep(SubstrateStepRequest request, CancellationToken ct)
    {
        foreach (string name in new[] { "decompose", "reconstruct" }) Store(request, "log-" + name + ".gz", "log." + name, ct);
        string solve = Store(request, "log-solve.gz", "log.solve", ct);
        if (list.Solve is not { } step) return Ended(new ReturnedStep(-1, 0, false, null), solve) with { FailureReason = "The computer in Azure ended before the solve." };
        bool kept = step.TimedOut && list.FinalTime > 0 && new[] { "U.gz", "p.gz" }.All(n => list.Files.Any(f => f.Name == n));   // the deadline ended it, and the last fields that it wrote came home
        if (step.ExitCode == 0 || kept) ReturnedCase.Put(resultFolder, list, request.CaseDirectory, n => !n.StartsWith("mesh-", StringComparison.Ordinal) && n != "cellDeterminant.gz", expected!.Counts, ct);
        return Ended(step, solve) with { FailureReason = !step.TimedOut ? Said(step) : kept ? string.Create(CultureInfo.InvariantCulture, $"Its deadline ended the solve. The fields of step {list.FinalTime} are in the case folder.") : "Its deadline ended the solve before a step was written, or its parts could not be put together. No fields came home." };
    }

    /// <summary>The step's own words, as a log of the node is taken: with nothing in them that names a folder there. Null for a step that was good, or that said nothing.</summary>
    private static string? Said(ReturnedStep step) => step is { ExitCode: not 0, Reason: { } reason } ? ReturnedCase.Scrub(reason) : null;

    private SubstrateProcessResult Ended(ReturnedStep step, string output) =>
        new(step.ExitCode, output, "", Cancelled: false, step.TimedOut, (long)(step.Seconds * 1000), list.Ranks, PeakRssBytes: step.PeakRssBytes);

    private string Store(SubstrateStepRequest request, string name, string file, CancellationToken ct)
    {
        string log = ReturnedCase.Log(resultFolder, list, name, ct);
        if (log.Length > 0) File.WriteAllText(Path.Combine(request.CaseDirectory, file), log);
        return log;
    }

    /// <summary>Nothing of this run lives on this computer, and its job had ended before a file was fetched.</summary>
    public Task<SubstrateCancelResult> CancelRunAsync(string runKey, TimeSpan boundedWait, CancellationToken ct) =>
        Task.FromResult(new SubstrateCancelResult(false, false, 0, new OrphanScanResult(runKey, [])));

    public Task<OrphanScanResult> ScanOrphansAsync(string runKey, CancellationToken ct) => Task.FromResult(new OrphanScanResult(runKey, []));
}

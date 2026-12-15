using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// FR-080, Ruling 333 D6: run-folder retention. Every check builds its run folders under a temporary root and hands that root to
/// the rule; none reads or deletes under the real <c>%LOCALAPPDATA%\CFD Workbench\cfd-runs</c> (tools/runs-root-guard.sh compares it
/// before and after the suite). The sizes are bytes, not gigabytes: the cap in each policy is set against them.
/// </summary>
internal static class CfdRunRetentionTests
{
    private const int Heavy = 1024;   // bytes of mesh and field per run
    private const int Light = 40;     // bytes of everything the rule keeps
    private static readonly DateTimeOffset Later = DateTimeOffset.UtcNow.AddDays(30);   // every folder written today is idle then

    internal static void Run()
    {
        Check("Retention_OverCap_TrimsOldestUnprotected_KeepsRecordLogsBundle_StatesSizeFreed", OverCapTrimsOldest);
        Check("Retention_UnderCap_RemovesNothing_SaysNothing", UnderCapRemovesNothing);
        Check("Retention_NewestThreePerWing_AreKeptWhole_EachWingCountsAlone", NewestPerWing);
        Check("Retention_RunningAndUnfinishedStudy_AreKeptWhole_FinishedStudyIsNot", RunningAndStudies);
        Check("Retention_NoWingIdentity_OtherNames_AndLinks_AreNeverTouched", UnidentifiedAndForeign);
        Check("Retention_SecondPass_IsANoOp", SecondPassNoOp);
        Check("CfdSubstrateFactory_Create_TrimsAnInjectedRoot_AndCarriesTheNote", FactoryTrimsInjectedRoot);
    }

    private static string NewRoot() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cfdw-retention-" + Guid.NewGuid().ToString("N"))).FullName;

    private static string Name(int day, string tail = "aaaaaaaa") => $"202601{day:00}T000000Z-{tail}";

    /// <summary>One run folder as the product writes it: staged foil, mesh, a field per rank and per time, logs, manifest, results, the bundle.</summary>
    private static string Make(string root, string name, string? foil = "wing-A")
    {
        string caseDir = Path.Combine(root, name, "runs", "key");
        void Put(string rel, int bytes)
        {
            string full = Path.Combine(caseDir, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, new byte[bytes]);
        }
        if (foil is not null) { Directory.CreateDirectory(Path.Combine(caseDir, "constant", "cfdw")); File.WriteAllText(Path.Combine(caseDir, StructuredCase.FoilPath), foil); }
        Put("constant/polyMesh/points", Heavy / 2);
        Put("processor0/100/U", Heavy / 4);
        Put("processor1/100/U", Heavy / 8);
        Put("0/U", Heavy / 16);
        Put("100/U", Heavy / 16);
        Put("log.simpleFoam", Light);
        Put("cfdw-manifest.json", Light);
        Put("postProcessing/forceCoeffs/0/coefficient.dat", Light);
        Put("flow-bundle/bundle.json", Light);
        Put(".home/.OpenFOAM/2512/controlDict", Light);
        return Path.Combine(root, name);
    }

    private static bool Whole(string run) => Directory.Exists(Path.Combine(run, "runs", "key", "constant", "polyMesh"))
        && Directory.Exists(Path.Combine(run, "runs", "key", "processor0")) && Directory.Exists(Path.Combine(run, "runs", "key", "100"));

    private static bool KeepsTheRest(string run) => new[] { "log.simpleFoam", "cfdw-manifest.json", "postProcessing/forceCoeffs/0/coefficient.dat",
            "flow-bundle/bundle.json", ".home/.OpenFOAM/2512/controlDict", "constant/cfdw/wing.foil" }
        .All(rel => File.Exists(Path.Combine(run, "runs", "key", rel.Replace('/', Path.DirectorySeparatorChar))));

    private static bool Trimmed(string run) => KeepsTheRest(run) && !Directory.Exists(Path.Combine(run, "runs", "key", "constant", "polyMesh"))
        && !Directory.Exists(Path.Combine(run, "runs", "key", "processor0")) && !Directory.Exists(Path.Combine(run, "runs", "key", "processor1"))
        && !Directory.Exists(Path.Combine(run, "runs", "key", "0")) && !Directory.Exists(Path.Combine(run, "runs", "key", "100"));

    private static void OverCapTrimsOldest()
    {
        string root = NewRoot();
        try
        {
            var runs = Enumerable.Range(1, 5).Select(d => Make(root, Name(d))).ToArray();
            long each = Heavy + 5 * Light + 6;   // the heavy bytes, five files of Light, and the six-byte foil
            var report = CfdRunRetention.Apply(root, new CfdRetentionPolicy(KeepNewestPerWing: 3, CapBytes: 5 * each - 1500), Later);
            Equal(true, runs.Skip(2).All(Whole), "the newest three are whole");
            Equal(true, Trimmed(runs[0]) && Trimmed(runs[1]), "the oldest two lose mesh and fields only");
            Equal(Name(1) + "," + Name(2), string.Join(",", report.Trimmed.Select(t => t.Folder)), "oldest first, named");
            Equal(true, report.Trimmed.All(t => t.BytesFreed == Heavy), "the heavy bytes each");
            Equal(2L * Heavy, report.BytesFreed, "the size freed");
            string statement = report.Statement ?? "";
            Equal(true, statement.Contains("2 earlier runs", StringComparison.Ordinal) && statement.Contains("Freed", StringComparison.Ordinal)
                && statement.Contains("records, logs and results stay", StringComparison.Ordinal), "the statement: " + statement);
            Equal(false, System.Text.RegularExpressions.Regex.IsMatch(statement, @"\b[A-Z]{2,}-\d"), "no internal code in the words");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void UnderCapRemovesNothing()
    {
        string root = NewRoot();
        try
        {
            var runs = Enumerable.Range(1, 5).Select(d => Make(root, Name(d))).ToArray();
            var report = CfdRunRetention.Apply(root, new CfdRetentionPolicy(CapBytes: 1_000_000), Later);
            Equal(true, runs.All(Whole), "all five whole");
            Equal<string?>(null, report.Statement, "nothing freed, nothing said");
            Equal(0, report.Trimmed.Count, "no trims");
            Equal(0, CfdRunRetention.Apply(Path.Combine(root, "never-made"), new CfdRetentionPolicy(), Later).Trimmed.Count, "a missing root is empty");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void NewestPerWing()
    {
        string root = NewRoot();
        try
        {
            // Wing A: days 2-5 (four runs). Wing B: day 1 only, the oldest folder of all, but the newest of its wing.
            string b = Make(root, Name(1), foil: "wing-B");
            var a = Enumerable.Range(2, 4).Select(d => Make(root, Name(d), foil: "wing-A")).ToArray();
            CfdRunRetention.Apply(root, new CfdRetentionPolicy(KeepNewestPerWing: 3, CapBytes: 0), Later);
            Equal(true, Whole(b), "the only run of wing B is its newest");
            Equal(true, Trimmed(a[0]), "wing A's oldest is trimmed");
            Equal(true, a.Skip(1).All(Whole), "wing A's newest three stay whole");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void RunningAndStudies()
    {
        string root = NewRoot();
        try
        {
            string idle = Make(root, Name(1)), running = Make(root, Name(2)), unfinished = Make(root, Name(3)), finished = Make(root, Name(4)),
                unreadable = Make(root, Name(5)), newest = Make(root, Name(6)), n7 = Make(root, Name(7)), n8 = Make(root, Name(8));
            File.WriteAllText(Path.Combine(unfinished, "runs", "key", CfdRunRetention.StudyMarkerFile), "{\"studyId\":\"s1\",\"finished\":false}");
            File.WriteAllText(Path.Combine(finished, CfdRunRetention.StudyMarkerFile), "{\"studyId\":\"s0\",\"finished\":true}");
            File.WriteAllText(Path.Combine(unreadable, CfdRunRetention.StudyMarkerFile), "{not json");
            // A solver still writing its log: the running folder keeps today's write times, every other folder is 30 days old.
            foreach (string run in new[] { idle, unfinished, finished, unreadable, newest, n7, n8 }) AgeEverything(run, DateTime.UtcNow.AddDays(-30));

            CfdRunRetention.Apply(root, new CfdRetentionPolicy(KeepNewestPerWing: 3, CapBytes: 0), DateTimeOffset.UtcNow);
            Equal(true, Trimmed(idle), "idle, no study: trimmed");
            Equal(true, Trimmed(finished), "a finished study is not kept for being a study");
            Equal(true, Whole(running), "a run written within the window is running: kept whole");
            Equal(true, Whole(unfinished), "a run of an unfinished study is kept whole");
            Equal(true, Whole(unreadable), "an unreadable study mark keeps the run");
            Equal(true, Whole(newest) && Whole(n7) && Whole(n8), "the newest three of the wing");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>Sets the write time of every file and folder under <paramref name="run"/>, and of the folder itself.</summary>
    private static void AgeEverything(string run, DateTime utc)
    {
        foreach (string entry in Directory.EnumerateFileSystemEntries(run, "*", SearchOption.AllDirectories).Prepend(run))
        {
            if (Directory.Exists(entry)) Directory.SetLastWriteTimeUtc(entry, utc); else File.SetLastWriteTimeUtc(entry, utc);
        }
    }

    private static void UnidentifiedAndForeign()
    {
        string root = NewRoot();
        try
        {
            string section = Make(root, Name(1), foil: null);   // the 2D section case stages no foil
            string foreign = Path.Combine(root, "notes-from-the-user");
            Directory.CreateDirectory(Path.Combine(foreign, "runs", "key", "100"));
            File.WriteAllBytes(Path.Combine(foreign, "runs", "key", "100", "U"), new byte[Heavy]);
            Make(root, Name(2)); Make(root, Name(3)); Make(root, Name(4)); string old = Make(root, Name(5, "bbbbbbbb"));
            CfdRunRetention.Apply(root, new CfdRetentionPolicy(KeepNewestPerWing: 3, CapBytes: 0), Later);
            Equal(true, Whole(section), "a run with no wing identity is kept whole");
            Equal(true, File.Exists(Path.Combine(foreign, "runs", "key", "100", "U")), "a folder this product did not name is never touched");
            Equal(true, Whole(old), "the newest of the wing by name");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void SecondPassNoOp()
    {
        string root = NewRoot();
        try
        {
            foreach (int d in Enumerable.Range(1, 5)) Make(root, Name(d));
            var policy = new CfdRetentionPolicy(KeepNewestPerWing: 3, CapBytes: 0);
            Equal(2, CfdRunRetention.Apply(root, policy, Later).Trimmed.Count, "first pass");
            var again = CfdRunRetention.Apply(root, policy, Later);
            Equal(0, again.Trimmed.Count, "second pass trims nothing");
            Equal<string?>(null, again.Statement, "and says nothing");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void FactoryTrimsInjectedRoot()
    {
        if (!OperatingSystem.IsWindows()) return;   // Create refuses off Windows before it builds anything
        string root = NewRoot();
        try
        {
            string runsRoot = Path.Combine(root, "runs");
            var runs = Enumerable.Range(1, 5).Select(d => Make(runsRoot, Name(d))).ToArray();
            var store = new SetupFactStore(Path.Combine(root, "setup"));
            store.Append(SetupFactEnvelope.ForSurvey(CfdSubstrateFactoryTests.Survey(true, new WslDistroInfo("cfdw-openfoam2512-arm64", "Stopped", 2, false))));
            var clock = new FixedClock(Later);
            var factory = new LocalCfdRunSubstrateFactory(store, runsRoot, "cfdw-openfoam2512-arm64", clock, new CfdRetentionPolicy(CapBytes: 0));
            var choice = factory.Create();
            Equal(true, choice.Qualified, "qualified");
            Equal(true, Trimmed(runs[0]) && Trimmed(runs[1]) && runs.Skip(2).All(Whole), "starting a run trimmed the injected root");
            Equal(true, choice.RetentionNote?.StartsWith("Freed ", StringComparison.Ordinal) ?? false, "the choice carries the size freed: " + choice.RetentionNote);
            Equal<string?>(null, factory.Create().RetentionNote, "the next run frees nothing and says nothing");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

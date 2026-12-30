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
        Check("Retention_FinishedPointOfARunningStudy_KeepsItsMesh", FinishedPointOfARunningStudy);
        Check("Retention_NoWingIdentity_OtherNames_AndLinks_AreNeverTouched", UnidentifiedAndForeign);
        Check("Retention_StillOverCap_SecondPassTrimsWingKeptRuns_FloorRunningStudyHold", SecondPassTrimsWingKept);
        Check("Retention_NestedRunsLayout_FoundAtItsDepth_FlowFolderNeverRemoved", NestedLayoutAndFlowFolder);
        Check("Retention_SecondPass_IsANoOp", SecondPassNoOp);
        Check("CfdSubstrateFactory_Create_TrimsAnInjectedRoot_AndCarriesTheNote", FactoryTrimsInjectedRoot);
        Check("CfdSubstrateFactory_Create_RecordsWhatItTrimmed_BesideTheNewRunFolder", FactoryRecordsTrims);
    }

    private static string NewRoot() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cfdw-retention-" + Guid.NewGuid().ToString("N"))).FullName;

    private static string Name(int day, string tail = "aaaaaaaa") => $"202601{day:00}T000000Z-{tail}";

    /// <summary>One run folder as the product writes it: staged foil, mesh, a field per rank and per time, logs, manifest, results, the bundle.</summary>
    private static string Make(string root, string name, string? foil = "wing-A", bool nested = false)
    {
        string caseDir = nested ? Path.Combine(root, name, "runs", "runs", "key") : Path.Combine(root, name, "runs", "key");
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
        Put("100/U", Heavy / 32);
        Put("postProcessing/flowField/100/near_U.xy", Heavy / 32);   // the velocity sample, reduced into the bundle (Ruling 335)
        Put("log.simpleFoam", Light);
        Put("cfdw-manifest.json", Light);
        Put("postProcessing/forceCoeffs/0/coefficient.dat", Light);
        Put("flow/bundle.json", Light);
        Put(".home/.OpenFOAM/2512/controlDict", Light);
        return Path.Combine(root, name);
    }

    /// <summary>The case folder of a run folder made by <see cref="Make"/>, at either depth the product has produced.</summary>
    private static string Case(string run) => Directory.Exists(Path.Combine(run, "runs", "runs", "key")) ? Path.Combine(run, "runs", "runs", "key") : Path.Combine(run, "runs", "key");

    private static bool Whole(string run) => Directory.Exists(Path.Combine(Case(run), "constant", "polyMesh"))
        && Directory.Exists(Path.Combine(Case(run), "processor0")) && Directory.Exists(Path.Combine(Case(run), "100"))
        && Directory.Exists(Path.Combine(Case(run), "postProcessing", "flowField"));

    private static bool KeepsTheRest(string run) => new[] { "log.simpleFoam", "cfdw-manifest.json", "postProcessing/forceCoeffs/0/coefficient.dat",
            "flow/bundle.json", ".home/.OpenFOAM/2512/controlDict", "constant/cfdw/wing.foil" }
        .All(rel => File.Exists(Path.Combine(Case(run), rel.Replace('/', Path.DirectorySeparatorChar))));

    private static bool Trimmed(string run) => KeepsTheRest(run) && !Directory.Exists(Path.Combine(Case(run), "constant", "polyMesh"))
        && !Directory.Exists(Path.Combine(Case(run), "processor0")) && !Directory.Exists(Path.Combine(Case(run), "processor1"))
        && !Directory.Exists(Path.Combine(Case(run), "0")) && !Directory.Exists(Path.Combine(Case(run), "100"))
        && !Directory.Exists(Path.Combine(Case(run), "postProcessing", "flowField"));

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
            CfdRunRetention.Apply(root, new CfdRetentionPolicy(KeepNewestPerWing: 3, CapBytes: 5 * 1230 - 1024), Later);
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

    /// <summary>P8 (Ruling 378): a point that has ended keeps its mesh while its study has others to solve; once the study is over it is a run like any other.</summary>
    private static void FinishedPointOfARunningStudy()
    {
        string root = NewRoot();
        try
        {
            string point = Make(root, Name(1));
            foreach (int day in new[] { 2, 3, 4 }) Make(root, Name(day));
            var store = new CfdWorkbench.Analysis.Studio.StudioStudyStore(root);
            var def = StudioStudyStoreTests.Definition();
            using var hold = store.Create(def, DateTimeOffset.UnixEpoch);
            CfdWorkbench.Analysis.Studio.StudioStudyMark.Write(point, def.StudyId, 0, finished: true);
            CfdRunRetention.Apply(root, new CfdRetentionPolicy(CapBytes: 0), Later);
            Equal(true, Whole(point), "the study has points left");
            hold.Append(new CfdWorkbench.Analysis.Studio.StudioStudyFact(0, CfdWorkbench.Analysis.Studio.StudioStudyFactKind.Abandoned, DateTimeOffset.UnixEpoch));
            CfdRunRetention.Apply(root, new CfdRetentionPolicy(CapBytes: 0), Later);
            Equal(true, Trimmed(point), "the study is over");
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
            CfdRunRetention.Apply(root, new CfdRetentionPolicy(KeepNewestPerWing: 3, CapBytes: 4 * 1230 + 1224 - 1024), Later);
            Equal(true, Whole(section), "a run with no wing identity is kept whole");
            Equal(true, File.Exists(Path.Combine(foreign, "runs", "key", "100", "U")), "a folder this product did not name is never touched");
            Equal(true, Whole(old), "the newest of the wing by name");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>Ruling 335: kept-per-wing runs are trimmed too while the root is above the cap, down to the floor, never a run in progress or in an unfinished study.</summary>
    private static void SecondPassTrimsWingKept()
    {
        string root = NewRoot();
        try
        {
            // Six runs of six different wings (each the newest of its wing), then a running one and an unfinished study.
            var runs = Enumerable.Range(1, 6).Select(d => Make(root, Name(d), foil: "wing-" + d)).ToArray();
            string study = Make(root, Name(7), foil: "wing-7"), running = Make(root, Name(8), foil: "wing-8"), floor1 = Make(root, Name(9), foil: "wing-9");
            string floor2 = Make(root, Name(10), foil: "wing-10"), floor3 = Make(root, Name(11), foil: "wing-11");
            File.WriteAllText(Path.Combine(study, "runs", "key", CfdRunRetention.StudyMarkerFile), "{\"finished\":false}");
            foreach (string run in runs.Append(study).Append(floor1).Append(floor2).Append(floor3)) AgeEverything(run, DateTime.UtcNow.AddDays(-30));
            var report = CfdRunRetention.Apply(root, new CfdRetentionPolicy(KeepNewestPerWing: 3, CapBytes: 0), DateTimeOffset.UtcNow);
            Equal(true, runs.All(Trimmed), "every run kept only as its wing's newest is trimmed, oldest first");
            Equal(true, report.Trimmed.All(t => t.WingKept), "and reported as such");
            Equal(true, Whole(study) && Whole(running), "an unfinished study and a running run are kept whole");
            Equal(true, Whole(floor1) && Whole(floor2) && Whole(floor3), "the newest 3 overall are the floor");
            string statement = report.Statement ?? "";
            Equal(true, statement.Contains("newest of their wing were trimmed too", StringComparison.Ordinal)
                && statement.Contains("Still above the limit: the 3 newest runs", StringComparison.Ordinal), "the statement: " + statement);

            // Under the cap after the first pass, the second pass does not start.
            string root2 = NewRoot();
            try
            {
                var a = Enumerable.Range(1, 5).Select(d => Make(root2, Name(d), foil: "wing-" + d)).ToArray();
                foreach (string run in a) AgeEverything(run, DateTime.UtcNow.AddDays(-30));
                CfdRunRetention.Apply(root2, new CfdRetentionPolicy(KeepNewestPerWing: 3, CapBytes: 1_000_000), DateTimeOffset.UtcNow);
                Equal(true, a.All(Whole), "under the cap nothing is trimmed, wing-kept runs included");
            }
            finally { Directory.Delete(root2, recursive: true); }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>The case is found at either depth the product has produced, and the flow bundle's folder (<c>flow/</c>) is never heavy.</summary>
    private static void NestedLayoutAndFlowFolder()
    {
        string root = NewRoot();
        try
        {
            string flat = Make(root, Name(1)), nested = Make(root, Name(2), nested: true);
            Make(root, Name(3)); Make(root, Name(4)); Make(root, Name(5));
            CfdRunRetention.Apply(root, new CfdRetentionPolicy(KeepNewestPerWing: 3, CapBytes: 0), Later);
            Equal(true, Trimmed(flat), "the flat layout is trimmed");
            Equal(true, Directory.Exists(Path.Combine(root, Name(2), "runs", "runs", "key")) && Trimmed(nested), "the nested layout (runs/runs/key) is trimmed at its real depth");
            Equal(true, File.Exists(Path.Combine(Case(flat), "flow", "bundle.json")) && File.Exists(Path.Combine(Case(nested), "flow", "bundle.json")),
                "flow/ is never removed");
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
            store.Append(SetupFactEnvelope.ForSurvey(CfdSubstrateFactoryTests.Survey(true, new WslDistroInfo(RouteCatalogue.WslDistroName, "Stopped", 2, false))));
            var clock = new FixedClock(Later);
            var factory = new LocalCfdRunSubstrateFactory(store, runsRoot, RouteCatalogue.WslDistroName, clock, new CfdRetentionPolicy(CapBytes: 0));
            var choice = factory.Create();
            Equal(true, choice.Qualified, "qualified");
            Equal(true, Trimmed(runs[0]) && Trimmed(runs[1]) && runs.Skip(2).All(Whole), "starting a run trimmed the injected root");
            Equal(true, choice.RetentionNote?.StartsWith("Freed ", StringComparison.Ordinal) ?? false, "the choice carries the size freed: " + choice.RetentionNote);
            Equal<string?>(null, factory.Create().RetentionNote, "the next run frees nothing and says nothing");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>
    /// Ruling 338: a start that trimmed earlier runs writes one line beside the new run's folder naming the folders it trimmed and the
    /// statement the stream shows, so the deletion leaves a record; a start that trimmed nothing writes none.
    /// </summary>
    private static void FactoryRecordsTrims()
    {
        if (!OperatingSystem.IsWindows()) return;   // Create refuses off Windows before it builds anything
        string root = NewRoot();
        try
        {
            string runsRoot = Path.Combine(root, "runs");
            for (int d = 1; d <= 5; d++) Make(runsRoot, Name(d));
            var store = new SetupFactStore(Path.Combine(root, "setup"));
            store.Append(SetupFactEnvelope.ForSurvey(CfdSubstrateFactoryTests.Survey(true, new WslDistroInfo(RouteCatalogue.WslDistroName, "Stopped", 2, false))));
            var factory = new LocalCfdRunSubstrateFactory(store, runsRoot, RouteCatalogue.WslDistroName, new FixedClock(Later), new CfdRetentionPolicy(CapBytes: 0));
            string[] Notes() => Directory.GetFiles(runsRoot, "*-" + LocalCfdRunSubstrateFactory.RetentionNoteFile);
            int foldersBefore = Directory.GetDirectories(runsRoot).Length;

            var choice = factory.Create();
            var notes = Notes();
            Equal(1, notes.Length, "one record beside the new run's folder");
            Equal(foldersBefore, Directory.GetDirectories(runsRoot).Length, "and no folder made before the run stages (Ruling 335's floor counts folders)");
            string[] lines = File.ReadAllLines(notes.Single());
            Equal(1, lines.Length, "one line in " + LocalCfdRunSubstrateFactory.RetentionNoteFile);
            string line = lines.FirstOrDefault() ?? "";
            Equal(true, line.Contains(Name(1), StringComparison.Ordinal) && line.Contains(Name(2), StringComparison.Ordinal) && !line.Contains(Name(3), StringComparison.Ordinal),
                "the line names the trimmed folders and only them: " + line);
            Equal(true, choice.RetentionNote is { } said && line.EndsWith(said, StringComparison.Ordinal), "and carries the statement the stream shows: " + line);

            Equal<string?>(null, factory.Create().RetentionNote, "the next start trims nothing");
            Equal(1, Notes().Length, "and records nothing");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

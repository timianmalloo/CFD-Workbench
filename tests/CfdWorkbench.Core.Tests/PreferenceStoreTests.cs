using System.Text;
using CfdWorkbench.Core;
using CfdWorkbench.Persistence;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

// Track P1 named checks for the preference store (docs/design/app-shell.md §4, §9).
internal static class PreferenceStoreTests
{
    internal static void Run()
    {
        Check("PrefStore_OneHeldHandle_OwnerBeforeDacl", () =>
        {
            if (!OperatingSystem.IsWindows()) return;
            string directory = LayoutFileTests.Root();
            Directory.CreateDirectory(directory);
            var calls = new List<(string Call, nint Handle)>();
            bool secured;
            WindowsNative.DirectorySecurityCalls = calls;
            try { secured = WindowsNative.EnsurePrivateDirectory(directory); }
            finally { WindowsNative.DirectorySecurityCalls = null; }
            Equal(true, secured);
            Equal("open,owner-accepted,dacl", string.Join(',', calls.Select(call => call.Call)));
            Equal(1, calls.Select(call => call.Handle).Distinct().Count());
            AssertPrivateDirectory(directory);
        });
        Check("PrefStore_OwnerProbeThrows_SessionOnlyNoWrite", () =>
        {
            foreach (Exception error in new Exception[] { new System.Security.SecurityException(), new ArgumentException(), new InvalidOperationException() })
            {
                string root = LayoutFileTests.Root();
                Directory.CreateDirectory(root);
                int stores = 0;
                var prefs = new PreferenceStore(root, () => { stores++; return new ProjectStore(); }, _ => throw error);
                Equal(true, Wait(prefs.LoadLayoutAsync(LayoutFileTests.Panes(), default)).SessionOnly);
                Equal(true, Wait(prefs.LoadRecentAsync(default)).SessionOnly);
                Equal(true, Wait(prefs.LoadTextSizeAsync(default)).SessionOnly);
                Equal(true, Wait(prefs.LoadUnitsAsync(default)).SessionOnly);
                Equal(true, Wait(prefs.LoadCombViewAsync(default)).SessionOnly);
                Equal("session-only", Wait(prefs.SaveTextSizeAsync(125, default)).Outcome);
                Equal(0, stores);
                Equal(0, Directory.GetFileSystemEntries(root).Length);
            }
        });
        Check("LayoutLoad_Absent_ReturnsPresets", Absent);
        Check("Rollback_V2UnknownTopLevel_BytesUnchanged", () => Rollback("v2-unknown-top.json"));
        Check("Rollback_V2UnknownWorkspaceMember_BytesUnchanged", () => Rollback("v2-unknown-workspace.json"));
        Check("Rollback_V2Oversized_BytesUnchanged", () => Rollback("v2-oversized.json"));
        Check("LayoutLoad_ReadError_NeverWrites", ReadError);
        Check("PrefStore_Unsupported_SessionOnly", Unsupported);
        Check("PrefStore_SymlinkedDirectory_SessionOnly", Symlink);
        Check("PrefsSave_LayoutAndRecentConcurrent_BothKept", Concurrent);
        Check("LayoutSave_ClaimBusyHashSame_RetriesOnce", Busy);
        Check("LayoutSave_Conflict_MergesChangedWorkspaceOnly", Conflict);
        Check("LayoutSave_TwoQueuedSaves_UnionOfChangedWorkspaces", Union);
        Check("LayoutSave_StaleClaim_SessionOnlyNamesClaim", Stale);
        Check("Recent_Conflict_ReappliesAdd", RecentConflict);
        Check("Recent_ClearFails_ReportedNotCleared", ClearFails);
        Check("Recent_Clear_NoFileContainsMarkerPath", ClearErases);
        Check("Recent_Remove_KeepsEveryOtherEntry", RemoveKeepsOthers);
        Check("Recent_RemoveWriteFails_ListUnchanged", RemoveFails);
        Check("StoreContract_CancelBeforePublish_DocCancelled", CancelContract);
        Check("PrefStore_TextSize_Absent_Is100", TextSizeAbsent);
        Check("PrefStore_TextSize_RoundTrip", TextSizeRoundTrip);
        Check("PrefStore_TextSize_ValueError_ThatMemberDefaults_BytesUnchanged", () => OrSessionOnly(() => TextSizeUnreadable(ValueErrors)));
        Check("PrefStore_TextSize_StructureError_WholeFileDefaults_BytesUnchanged", () => OrSessionOnly(() => TextSizeUnreadable(StructureErrors)));
        Check("Rollback_TextSizeV2_NewerVersionIsStructureClass_BytesUnchanged", TextSizeFuture);
        Check("PrefStore_TextSize_PriorRoot_LayoutAndRecentUntouched", TextSizePriorRoot);
        Check("PrefStore_TextSize_SessionOnlyOrUnreadable_NeverWrites", TextSizeSessionOnly);
        Check("PrefStore_TextSize_FileSystemException_FailedNotThrown", TextSizeFileSystemException);
        Check("PrefStore_TextSize_LoadAndSaveSerialized_NoStaleHash", TextSizeLoadSerialized);
        Check("PrefStore_TextSize_SerializeOutOfSet_Throws", TextSizeSerializeOutOfSet);
        Check("PrefStore_DirectoryLink_WindowsBranchUsesJunction", DirectoryLinkWindowsBranch);
        Check("PrefStore_ExistingInheritedFolder_BecomesPrivateOnSave", ExistingFolderTightened);
        Check("PrefStore_ForeignOwnedFolder_LeftUnchanged", ForeignOwnerLeftUnchanged);
        Check("PrefStore_ForeignOwnedFolder_LoadIsSessionOnly_NoWrite", ForeignOwnerLoad);
        Check("PrefStore_NewFolder_PrivateAtCreation", NewFolderPrivateAtCreation);
        Check("Recent_Accepts_BothCfdwAndLegacyCfdwJson_RejectsPlainJson", () =>
        {
            string winPrefix = OperatingSystem.IsWindows() ? @"C:\Foils\" : "/foils/";
            Equal(true, RecentList.Accepts(winPrefix + "wing.cfdw"));
            Equal(true, RecentList.Accepts(winPrefix + "wing.cfdw.json"));
            Equal(true, RecentList.Accepts(winPrefix + "wing.foil"));
            Equal(false, RecentList.Accepts(winPrefix + "wing.json"));
            Equal(false, RecentList.Accepts(winPrefix + "wing.txt"));

            var list = RecentList.Apply([], new RecentOp.Add(winPrefix + "wing.cfdw"));
            list = RecentList.Apply(list, new RecentOp.Add(winPrefix + "legacy.cfdw.json"));
            Equal(2, list.Count);
            var reparsed = RecentList.Parse(RecentList.Serialize(list));
            Equal(2, reparsed.Entries.Count);
            Equal(winPrefix + "legacy.cfdw.json", reparsed.Entries[0].Path);
            Equal(winPrefix + "wing.cfdw", reparsed.Entries[1].Path);
        });
        Check("PrefStore_WorkbenchAuditLog_AppendsScrubsSecretsAndFiltersQueries", () =>
        {
            string root = LayoutFileTests.Root();
            Directory.CreateDirectory(root);
            string logPath = Path.Combine(root, "audit", "workbench-audit.jsonl");
            var store = new WorkbenchAuditLogStore(logPath);
            string syntheticHome = string.Concat("C:", "\\", "Users", "\\", "sample");

            var e1 = CfdWorkbench.Core.Studio.StudioRecords.CreateAuditEntry(
                sessionId: "11111111-1111-1111-1111-111111111111",
                sequence: store.NextSequence(),
                area: "studio",
                action: "council.run",
                outcome: "infeasible",
                summary: $"Failed with token sk-secretTokenValue1234567890 from {syntheticHome}\\foils\\wing.cfdw",
                errorCode: "COUNCIL-ALL-VETOED",
                durationMs: 125.4,
                promptOrCommand: "/wing council rider=90",
                findings: ["tip-lift negative at 22 kn"]);
            Equal(true, store.TryAppend(e1));

            string wslHome = string.Concat("/mnt/c/", "Users", "/sample");
            string nixHome = string.Concat("/", "home", "/sample");
            var e2 = CfdWorkbench.Core.Studio.StudioRecords.CreateAuditEntry(
                sessionId: "11111111-1111-1111-1111-111111111111",
                sequence: store.NextSequence(),
                area: "sweeps",
                action: "sweep.run",
                outcome: "completed",
                summary: $"Completed 12-case velocity sweep at {wslHome}/runs and {nixHome}/foam.");
            Equal(true, store.TryAppend(e2));

            // Inject a torn/corrupted JSONL line between valid entries to verify Query skips torn lines safely.
            File.AppendAllText(logPath, "{\"eventId\":\"torn-line-missing-closing-brace\n", Encoding.UTF8);

            string rawDisk = File.ReadAllText(logPath, Encoding.UTF8);
            Equal(false, rawDisk.Contains("sk-secretTokenValue", StringComparison.Ordinal));
            Equal(false, rawDisk.Contains(syntheticHome, StringComparison.OrdinalIgnoreCase));
            Equal(false, rawDisk.Contains(wslHome, StringComparison.OrdinalIgnoreCase));
            Equal(false, rawDisk.Contains(nixHome, StringComparison.OrdinalIgnoreCase));
            Equal(true, rawDisk.Contains("[REDACTED_SECRET]", StringComparison.Ordinal));
            Equal(true, rawDisk.Contains("[REDACTED_HOME]", StringComparison.Ordinal));

            var all = store.Query();
            Equal(2, all.Count);

            // Verify unisolated shared OS roots (e.g. %LOCALAPPDATA% or drive root directly without a dedicated private subdirectory) fail closed without touching shared DACLs.
            string sharedAppDataRoot = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(sharedAppDataRoot))
            {
                string unisolatedSharedFile = Path.Combine(sharedAppDataRoot, $"cfdw-unisolated-audit-{Guid.NewGuid():N}.jsonl");
                var unisolatedStore = new WorkbenchAuditLogStore(unisolatedSharedFile);
                Equal(false, unisolatedStore.TryAppend(e1));
                Equal(false, File.Exists(unisolatedSharedFile));
            }
            string? driveRoot = Path.GetPathRoot(root);
            if (!string.IsNullOrWhiteSpace(driveRoot))
            {
                string unisolatedDriveFile = Path.Combine(driveRoot, $"cfdw-unisolated-root-{Guid.NewGuid():N}.jsonl");
                Equal(false, new WorkbenchAuditLogStore(unisolatedDriveFile).TryAppend(e1));
            }

            // Verify symlinked/junction parent directory is refused by both TryAppend and Query.
            if (OperatingSystem.IsWindows())
            {
                string targetDir = Path.Combine(root, "real-target");
                Directory.CreateDirectory(targetDir);
                string junctionDir = Path.Combine(root, "linked-audit");
                using var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junctionDir}\" \"{targetDir}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
                mklink?.WaitForExit(5000);
                if (Directory.Exists(junctionDir))
                {
                    var linkedStore = new WorkbenchAuditLogStore(Path.Combine(junctionDir, "workbench-audit.jsonl"));
                    Equal(false, linkedStore.TryAppend(e2));
                    Equal(0, linkedStore.Query().Count);
                }
            }

            var filtered = store.Query(new WorkbenchAuditQuery(Area: "studio", Outcome: "infeasible"));
            Equal(1, filtered.Count);
            Equal("COUNCIL-ALL-VETOED", filtered[0].ErrorCode);

            string human = WorkbenchAuditLogStore.FormatHumanReport(filtered, "test-audit");
            Equal(true, human.Contains("COUNCIL-ALL-VETOED", StringComparison.Ordinal));
            string json = WorkbenchAuditLogStore.SerializeJsonReport(filtered, logPath);
            Equal(true, json.Contains("\"format\": \"cfdw-workbench-audit/1\"", StringComparison.Ordinal));
        });
        Check("PrefStore_UnitPreferences_DefaultOmittedInBytes_NonDefaultRoundTrips", () =>
        {
            string defaultJson = Encoding.UTF8.GetString(DisplayPreferences.Serialize(100));
            Equal(false, defaultJson.Contains("forceUnit", StringComparison.Ordinal));
            Equal(false, defaultJson.Contains("speedUnit", StringComparison.Ordinal));

            var defaultParsed = DisplayPreferences.Parse(Encoding.UTF8.GetBytes(defaultJson));
            Equal(DisplayPreferences.ForceMass, defaultParsed.ForceUnit);
            Equal(DisplayPreferences.SpeedKnots, defaultParsed.SpeedUnit);

            byte[] customBytes = DisplayPreferences.Serialize(
                125,
                units: DisplayPreferences.Imperial,
                forceUnit: DisplayPreferences.ForceNewtons,
                speedUnit: DisplayPreferences.SpeedMetersPerSecond);
            var customParsed = DisplayPreferences.Parse(customBytes);
            Equal(125, customParsed.TextSize);
            Equal(DisplayPreferences.Imperial, customParsed.Units);
            Equal(DisplayPreferences.ForceNewtons, customParsed.ForceUnit);
            Equal(DisplayPreferences.SpeedMetersPerSecond, customParsed.SpeedUnit);
            Equal(false, customParsed.NeverWrite);

            var invalidValue = DisplayPreferences.Parse("""{"format":"cfdw-display","version":1,"textSize":125,"forceUnit":"stones","speedUnit":"mps"}"""u8);
            Equal(125, invalidValue.TextSize);
            Equal(DisplayPreferences.ForceMass, invalidValue.ForceUnit);
            Equal(DisplayPreferences.SpeedMetersPerSecond, invalidValue.SpeedUnit);
            Equal(true, invalidValue.NeverWrite);
            Equal("DISPLAY-SCHEMA", invalidValue.Codes[0]);

            OrSessionOnly(() =>
            {
                string root = LayoutFileTests.Root();
                var store = Prefs(root);
                var saved = Wait(store.SaveUnitPreferencesAsync(
                    DisplayPreferences.Imperial,
                    DisplayPreferences.ForceNewtons,
                    DisplayPreferences.SpeedMetersPerSecond,
                    CancellationToken.None));
                Equal("saved", saved.Outcome);

                var reopened = Prefs(root);
                var loaded = Wait(reopened.LoadUnitPreferencesAsync(CancellationToken.None));
                Equal("restored", loaded.Outcome);
                Equal(DisplayPreferences.Imperial, loaded.Units);
                Equal(DisplayPreferences.ForceNewtons, loaded.ForceUnit);
                Equal(DisplayPreferences.SpeedMetersPerSecond, loaded.SpeedUnit);
            });
        });
        Check("PrefStore_StudioSidePaneWidth_DefaultOmitted_ClampedAndRoundTrips", StudioSidePaneWidthTests);
        RunView();
    }

    private static void DirectoryLinkWindowsBranch()
    {
        // Each half runs only on the host whose branch it exercises (TEST-FOREIGN-OS-BRANCH); the other half is not assessed here.
        if (OperatingSystem.IsWindows())
        {
            System.Diagnostics.ProcessStartInfo? seen = null;
            string link = Path.Combine(LayoutFileTests.Root(), "prefs");
            Equal(false, TestLinks.TryDirectoryLink(link, "/real", windows: true, info => { seen = info; return 1; }));
            Equal(false, seen is null);
            Equal("cmd.exe", seen!.FileName);
            Equal("/c|mklink|/J|" + link + "|/real", string.Join('|', seen.ArgumentList));
            Equal(false, Directory.Exists(link));
        }
        else Console.WriteLine("NOT ASSESSED directory-link: the junction command is checked on a Windows host only");
    }

    private static void Absent()
    {
        string root = LayoutFileTests.Root();
        var store = new PreferenceStore(root, () => new ProjectStore());
        var load = Wait(store.LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None));
        Equal("preset-first-run", load.Outcome);
        Equal(0, load.Codes.Count);
        Equal(false, load.NeverWrite);
        Equal(false, load.SessionOnly);
        Equal(true, load.DiskSha256 is null);
        LayoutFileTests.AssertPresets(load.Layout);
        Equal(false, File.Exists(Path.Combine(root, "layout", "layout.json")));
        var save = Wait(store.SaveLayoutAsync(() => load.Layout, new HashSet<string>(["planform"]), CancellationToken.None));
        Equal("saved", save.Outcome);
        Equal(true, save.PublicationKnown);
        Equal(true, save.DurabilityConfirmed);
        Equal(false, save.Retried);
        string directory = Path.Combine(root, "layout");
        string file = Path.Combine(directory, "layout.json");
        AssertOwnerOnly(directory, true);
        AssertOwnerOnly(file, false);
        var again = Wait(store.LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None));
        Equal("restored", again.Outcome);
        LayoutFileTests.AssertPresets(again.Layout);
    }

    private static void Rollback(string fixture)
    {
        string root = LayoutFileTests.Root();
        string directory = Path.Combine(root, "layout");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "layout.json");
        var original = File.ReadAllBytes(LayoutFileTests.Fixture(fixture));
        File.WriteAllBytes(path, original);
        var store = new PreferenceStore(root, () => new ProjectStore());
        var load = Wait(store.LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None));
        Equal(true, load.NeverWrite);
        Has(load.Codes, "LAYOUT-VERSION");
        var mutated = LayoutCodec.Presets(WorkspaceId.Review, LayoutFileTests.Panes());
        for (int point = 0; point < 3; point++)
        {
            var save = Wait(store.SaveLayoutAsync(() => mutated, new HashSet<string>(["planform"]), CancellationToken.None));
            Equal(false, save.PublicationKnown);
            Equal("never-write", save.Outcome);
        }
        if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(original))
            throw new InvalidOperationException(fixture + " bytes changed");
    }

    private static void ReadError()
    {
        foreach (var code in new[] { "DOC-IO", "DOC-SIZE", "DOC-CONFLICT" })
        {
            string root = LayoutFileTests.Root();
            string directory = Path.Combine(root, "layout");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "layout.json");
            File.WriteAllBytes(path, [1, 2, 3]);
            var fake = new CodeStore(code);
            var store = new PreferenceStore(root, () => fake);
            var load = Wait(store.LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None));
            Equal(true, load.NeverWrite);
            Equal(true, load.SessionOnly);
            Has(load.Codes, "LAYOUT-SCHEMA");
            Has(load.Codes, code);
            LayoutFileTests.AssertPresets(load.Layout);
            var save = Wait(store.SaveLayoutAsync(() => load.Layout, new HashSet<string>(["planform"]), CancellationToken.None));
            Equal(false, save.PublicationKnown);
            Equal(0, fake.Saves);
            Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(new byte[] { 1, 2, 3 }));
        }
    }

    private static void Unsupported()
    {
        string root = LayoutFileTests.Root();
        string directory = Path.Combine(root, "layout");
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, "layout.json"), [9]);
        var fake = new CodeStore("DOC-UNSUPPORTED-PERSISTENCE");
        var denied = new PreferenceStore(root, () => fake);
        var load = Wait(denied.LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None));
        Equal(true, load.SessionOnly);
        Equal("session-only", load.Outcome);
        Has(load.Codes, "LAYOUT-SESSION-ONLY");
        Has(load.Codes, "DOC-UNSUPPORTED-PERSISTENCE");
        var save = Wait(denied.SaveLayoutAsync(() => load.Layout, new HashSet<string>(["planform"]), CancellationToken.None));
        Equal("session-only", save.Outcome);
        Equal(0, fake.Saves);
        var real = Wait(new PreferenceStore(LayoutFileTests.Root(), () => new ProjectStore()).LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None));
        Equal(false, real.SessionOnly);
        Equal("preset-first-run", real.Outcome);
    }

    private static void Symlink()
    {
        string real = LayoutFileTests.Root();
        string link = Path.Combine(LayoutFileTests.Root(), "prefs");
        if (!TestLinks.TryDirectoryLink(link, real)) return;
        var store = new PreferenceStore(link, () => new ProjectStore());
        var load = Wait(store.LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None));
        Equal(true, load.SessionOnly);
        Equal("session-only", load.Outcome);
        Has(load.Codes, "LAYOUT-SESSION-ONLY");
        var save = Wait(store.SaveLayoutAsync(() => load.Layout, new HashSet<string>(["planform"]), CancellationToken.None));
        Equal("session-only", save.Outcome);
        Equal(false, save.PublicationKnown);
        Equal(false, File.Exists(Path.Combine(real, "layout", "layout.json")));
    }

    private static void Concurrent()
    {
        string root = LayoutFileTests.Root();
        var store = new PreferenceStore(root, () => new ProjectStore());
        Wait(store.LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None));
        var layout = LayoutCodec.Presets(WorkspaceId.Precision, LayoutFileTests.Panes());
        const string path = "/abs/concurrent-kept.foil";
        var layoutSave = store.SaveLayoutAsync(() => layout, new HashSet<string>(["precision"]), CancellationToken.None);
        var recentSave = store.UpdateRecentAsync(new RecentOp.Add(path), CancellationToken.None);
        if (!Task.WaitAll([layoutSave, recentSave], TimeSpan.FromSeconds(5))) throw new TimeoutException("concurrent saves");
        Equal("saved", layoutSave.Result.Outcome);
        Equal("saved", recentSave.Result.Outcome);
        var loaded = Wait(store.LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None));
        Equal(WorkspaceId.Precision, loaded.Layout.Active);
        var recent = Wait(store.LoadRecentAsync(CancellationToken.None));
        Equal(path, recent.Entries.Single().Path);
        Equal(true, File.Exists(Path.Combine(root, "layout", "layout.json")));
        Equal(true, File.Exists(Path.Combine(root, "recent", "recent.json")));
    }

    private static void Busy()
    {
        var script = new Script();
        string root = LayoutFileTests.Root();
        var store = new PreferenceStore(root, () => new ScriptStore(script));
        Wait(store.LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None));
        Wait(store.SaveLayoutAsync(() => Sizes(201, 202, 203), new HashSet<string>(["planform", "precision", "review"]), CancellationToken.None));
        script.Trap = Trap.Busy;
        script.ArmedSaves = 0;
        var save = Wait(store.SaveLayoutAsync(() => Sizes(300, 202, 203), new HashSet<string>(["planform"]), CancellationToken.None));
        Equal(true, save.Retried);
        Equal("saved", save.Outcome);
        Equal(true, save.PublicationKnown);
        Equal(300d, Left(Read(root), WorkspaceId.Planform));
    }

    private static void Conflict()
    {
        var script = new Script();
        string root = LayoutFileTests.Root();
        var store = new PreferenceStore(root, () => new ScriptStore(script));
        Wait(store.LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None));
        Wait(store.SaveLayoutAsync(() => Sizes(201, 202, 203), new HashSet<string>(["planform", "precision", "review"]), CancellationToken.None));
        script.External = LayoutCodec.Serialize(Sizes(201, 202, 333));
        script.ArmedSaves = 0;
        script.Trap = Trap.Replace;
        var save = Wait(store.SaveLayoutAsync(() => Sizes(300, 202, 203), new HashSet<string>(["planform"]), CancellationToken.None));
        Equal(true, save.Retried);
        Equal("saved", save.Outcome);
        var final = Read(root);
        Equal(300d, Left(final, WorkspaceId.Planform));
        Equal(202d, Left(final, WorkspaceId.Precision));
        Equal(333d, Left(final, WorkspaceId.Review));
    }

    private static void Union()
    {
        var script = new Script();
        string root = LayoutFileTests.Root();
        var store = new PreferenceStore(root, () => new ScriptStore(script));
        Wait(store.LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None));
        Wait(store.SaveLayoutAsync(() => Sizes(201, 202, 203), new HashSet<string>(["planform", "precision", "review"]), CancellationToken.None));
        script.External = LayoutCodec.Serialize(Sizes(201, 202, 333));
        script.ArmedSaves = 0;
        script.Trap = Trap.Replace;
        var box = new LayoutDocument[1];
        box[0] = Sizes(300, 202, 203);
        using var entered = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        // The gate is free, so the snapshot runs on the caller. Park it on the pool so this thread can release it.
        var first = Task.Run(() => store.SaveLayoutAsync(() =>
        {
            entered.Set();
            if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("snapshot");
            return box[0];
        }, new HashSet<string>(["planform"]), CancellationToken.None));
        if (!entered.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("entered");
        box[0] = Sizes(300, 310, 203);
        var second = store.SaveLayoutAsync(() => box[0], new HashSet<string>(["precision"]), CancellationToken.None);
        release.Set();
        if (!Task.WaitAll([first, second], TimeSpan.FromSeconds(5))) throw new TimeoutException("queued saves");
        Equal("saved", first.Result.Outcome);
        Equal(true, first.Result.Retried);
        bool found = false;
        foreach (var image in script.Published)
        {
            var document = LayoutCodec.Parse(image, LayoutFileTests.Panes()).Document;
            if (Left(document, WorkspaceId.Planform) == 300d && Left(document, WorkspaceId.Precision) == 310d && Left(document, WorkspaceId.Review) == 333d)
                found = true;
        }
        Equal(true, found);
    }

    private static void Stale()
    {
        string root = LayoutFileTests.Root();
        var store = new PreferenceStore(root, () => new ProjectStore());
        Wait(store.LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None));
        Wait(store.SaveLayoutAsync(() => Sizes(201, 202, 203), new HashSet<string>(["planform"]), CancellationToken.None));
        string claim = Path.Combine(root, "layout", ".cfd-writer.claim");
        File.WriteAllBytes(claim, [1]);
        var save = Wait(store.SaveLayoutAsync(() => Sizes(300, 202, 203), new HashSet<string>(["planform"]), CancellationToken.None));
        Equal("claim-held", save.Outcome);
        Equal(true, save.Retried);
        Equal(claim, save.ClaimPath);
        Equal(201d, Left(Read(root), WorkspaceId.Planform));
        var again = Wait(store.SaveLayoutAsync(() => Sizes(310, 202, 203), new HashSet<string>(["planform"]), CancellationToken.None));
        Equal("claim-held", again.Outcome);
        Equal(claim, again.ClaimPath);
        Equal(201d, Left(Read(root), WorkspaceId.Planform));
    }

    private static void RecentConflict()
    {
        var script = new Script();
        string root = LayoutFileTests.Root();
        var store = new PreferenceStore(root, () => new ScriptStore(script));
        Wait(store.UpdateRecentAsync(new RecentOp.Add("/abs/b.foil"), CancellationToken.None));
        Wait(store.UpdateRecentAsync(new RecentOp.Add("/abs/c.foil"), CancellationToken.None));
        // Adds prepend, so the file is c then b. The conflict replaces it with d.
        script.External = RecentList.Serialize([new RecentEntry("/abs/d.foil")]);
        script.ArmedSaves = 0;
        script.Trap = Trap.Replace;
        var save = Wait(store.UpdateRecentAsync(new RecentOp.Add("/abs/a.foil"), CancellationToken.None));
        Equal(true, save.Retried);
        Equal("saved", save.Outcome);
        var recent = Wait(store.LoadRecentAsync(CancellationToken.None));
        Equal(2, recent.Entries.Count);
        Equal("/abs/a.foil", recent.Entries[0].Path);
        Equal("/abs/d.foil", recent.Entries[1].Path);
    }

    private static void ClearFails()
    {
        string root = LayoutFileTests.Root();
        string directory = Path.Combine(root, "recent");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "recent.json");
        var original = File.ReadAllBytes(LayoutFileTests.Fixture("recent-v2.json"));
        File.WriteAllBytes(path, original);
        var store = new PreferenceStore(root, () => new ProjectStore());
        var save = Wait(store.UpdateRecentAsync(new RecentOp.Clear(), CancellationToken.None));
        Equal("Recent list not cleared", save.Outcome);
        Equal("LAYOUT-VERSION", save.Code);
        Equal(false, save.PublicationKnown);
        if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(original))
            throw new InvalidOperationException("recent v2 bytes changed");
    }

    private static void RemoveKeepsOthers()
    {
        string root = LayoutFileTests.Root();
        var store = new PreferenceStore(root, () => new ProjectStore());
        foreach (string path in new[] { "/abs/a.foil", "/abs/b.foil", "/abs/c.foil" })
            Equal("saved", Wait(store.UpdateRecentAsync(new RecentOp.Add(path), CancellationToken.None)).Outcome);
        // Adds prepend, so the list is c, b, a. Removing b keeps c then a, in order, in one write.
        var save = Wait(store.UpdateRecentAsync(new RecentOp.Remove("/abs/b.foil"), CancellationToken.None));
        Equal("saved", save.Outcome);
        var recent = Wait(store.LoadRecentAsync(CancellationToken.None));
        Equal("/abs/c.foil,/abs/a.foil", string.Join(",", recent.Entries.Select(entry => entry.Path)));
    }

    private static void RemoveFails()
    {
        string root = LayoutFileTests.Root();
        var seed = new PreferenceStore(root, () => new ProjectStore());
        Wait(seed.UpdateRecentAsync(new RecentOp.Add("/abs/a.foil"), CancellationToken.None));
        Wait(seed.UpdateRecentAsync(new RecentOp.Add("/abs/b.foil"), CancellationToken.None));
        string path = Path.Combine(root, "recent", "recent.json");
        byte[] before = File.ReadAllBytes(path);
        var failing = new PreferenceStore(root, () => new SaveFailStore());
        var save = Wait(failing.UpdateRecentAsync(new RecentOp.Remove("/abs/a.foil"), CancellationToken.None));
        Equal("failed", save.Outcome);
        Equal("DOC-IO", save.Code);
        if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(before))
            throw new InvalidOperationException("recent bytes changed after a failed Remove");
        var recent = Wait(seed.LoadRecentAsync(CancellationToken.None));
        Equal("/abs/b.foil,/abs/a.foil", string.Join(",", recent.Entries.Select(entry => entry.Path)));
    }

    private static void ClearErases()
    {
        const string marker = "P1_RECENT_MARKER_7f3a";
        string path = "/abs/" + marker + ".foil";
        string root = LayoutFileTests.Root();
        var store = new PreferenceStore(root, () => new ProjectStore());
        var add = Wait(store.UpdateRecentAsync(new RecentOp.Add(path), CancellationToken.None));
        Equal("saved", add.Outcome);
        Equal(true, Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(root, "recent", "recent.json"))).Contains(marker, StringComparison.Ordinal));
        var clear = Wait(store.UpdateRecentAsync(new RecentOp.Clear(), CancellationToken.None));
        Equal("saved", clear.Outcome);
        var recent = Wait(store.LoadRecentAsync(CancellationToken.None));
        Equal(0, recent.Entries.Count);
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file).Contains(marker, StringComparison.Ordinal))
                throw new InvalidOperationException("name " + file);
            if (Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains(marker, StringComparison.Ordinal))
                throw new InvalidOperationException("bytes " + file);
        }
    }

    private static void CancelContract()
    {
        CancelReal();
        CancelFake();
    }

    private static void CancelReal()
    {
        string root = LayoutFileTests.Root();
        string directory = Path.Combine(root, "layout");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "layout.json");
        var original = "seed-layout"u8.ToArray();
        File.WriteAllBytes(path, original);
        var cts = new CancellationTokenSource();
        var store = new PreferenceStore(root, () => new ProjectStore(new StoreHooks
        {
            OnStage = stage => { if (stage == StoreStage.BeforePublish) cts.Cancel(); }
        }));
        var load = Wait(store.LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None));
        Equal(false, load.NeverWrite);
        var save = Wait(store.SaveLayoutAsync(() => LayoutCodec.Presets(WorkspaceId.Planform, LayoutFileTests.Panes()), new HashSet<string>(["planform"]), cts.Token));
        Equal("DOC-CANCELLED", save.Code);
        Equal("cancelled", save.Outcome);
        Equal(false, save.PublicationKnown);
        Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(original));
    }

    private static void CancelFake()
    {
        string root = LayoutFileTests.Root();
        string directory = Path.Combine(root, "layout");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "layout.json");
        var original = "seed-layout"u8.ToArray();
        File.WriteAllBytes(path, original);
        var cts = new CancellationTokenSource();
        string hash = Identity.Sha256(original);
        var store = new PreferenceStore(root, () => new CancelStore(cts, original, hash));
        Wait(store.LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None));
        var save = Wait(store.SaveLayoutAsync(() => LayoutCodec.Presets(WorkspaceId.Planform, LayoutFileTests.Panes()), new HashSet<string>(["planform"]), cts.Token));
        Equal("DOC-CANCELLED", save.Code);
        Equal(false, save.PublicationKnown);
        Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(original));
    }

    private static LayoutDocument Sizes(double planform, double precision, double review)
    {
        var document = LayoutCodec.Presets(WorkspaceId.Planform, LayoutFileTests.Panes());
        return new LayoutDocument(document.Active, document.Workspaces.Select(workspace => workspace.Id switch
        {
            WorkspaceId.Planform => LeftSize(workspace, planform),
            WorkspaceId.Precision => LeftSize(workspace, precision),
            _ => LeftSize(workspace, review)
        }).ToArray());
    }

    private static WorkspaceLayout LeftSize(WorkspaceLayout workspace, double size)
    {
        var regions = workspace.Regions.Select(region => region.Id == RegionId.Left ? region with { Size = size } : region).ToArray();
        return workspace with { Regions = regions };
    }

    private static LayoutDocument Read(string root) =>
        LayoutCodec.Parse(File.ReadAllBytes(Path.Combine(root, "layout", "layout.json")), LayoutFileTests.Panes()).Document;

    private static double Left(LayoutDocument document, WorkspaceId id) =>
        document.Workspaces.Single(workspace => workspace.Id == id).Regions.Single(region => region.Id == RegionId.Left).Size;

    // ---------------- the Text size (DN-5): cfdw-display v1, one value per installation user ----------------

    private static PreferenceStore Prefs(string root) => new(root, () => new ProjectStore());

    private static string DisplayFile(string root, byte[] image)
    {
        string directory = Path.Combine(root, "display");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "display.json");
        File.WriteAllBytes(path, image);
        return path;
    }

    private static void TextSizeAbsent()
    {
        string root = LayoutFileTests.Root();
        var load = Wait(Prefs(root).LoadTextSizeAsync(CancellationToken.None));
        Equal(100, load.Percent);
        Equal("absent", load.Outcome);
        Equal(0, load.Codes.Count);
        Equal(false, load.NeverWrite);
        Equal(false, Directory.Exists(Path.Combine(root, "display")));
    }

    private static void TextSizeRoundTrip()
    {
        string root = LayoutFileTests.Root();
        foreach (int size in new[] { 150, 200, 125, 100 })
        {
            var store = Prefs(root);
            Wait(store.LoadTextSizeAsync(CancellationToken.None));
            var save = Wait(store.SaveTextSizeAsync(size, CancellationToken.None));
            Equal("saved", save.Outcome);
            Equal(true, save.DurabilityConfirmed);
            var again = Wait(Prefs(root).LoadTextSizeAsync(CancellationToken.None));
            Equal("restored", again.Outcome);
            Equal(size, again.Percent);
            Equal(0, again.Codes.Count);
        }
        string directory = Path.Combine(root, "display");
        AssertOwnerOnly(directory, true);
        AssertOwnerOnly(Path.Combine(directory, "display.json"), false);
        // Two instances on one root: the later choice wins after one conflict retry.
        var first = Prefs(root);
        var second = Prefs(root);
        Wait(first.LoadTextSizeAsync(CancellationToken.None));
        Wait(second.LoadTextSizeAsync(CancellationToken.None));
        Equal("saved", Wait(first.SaveTextSizeAsync(125, CancellationToken.None)).Outcome);
        var late = Wait(second.SaveTextSizeAsync(150, CancellationToken.None));
        Equal("saved", late.Outcome);
        Equal(true, late.Retried);
        Equal(150, Wait(Prefs(root).LoadTextSizeAsync(CancellationToken.None)).Percent);
        var rejected = Wait(first.SaveTextSizeAsync(175, CancellationToken.None));
        Equal("rejected", rejected.Outcome);
        Equal("DISPLAY-SCHEMA", rejected.Code);
    }

    // Value class (Ruling 206 L4): the document is sound and one member is bad; that member alone reads its default.
    private static readonly string[] ValueErrors =
    [
        """{"format":"cfdw-display","version":1,"textSize":175}""",
        """{"format":"cfdw-display","version":1,"textSize":0}""",
        """{"format":"cfdw-display","version":1,"textSize":150.0}""",
        """{"format":"cfdw-display","version":1,"textSize":"150"}"""
    ];

    // Structure class (L2): the document cannot be trusted as a whole; every setting reads its default.
    private static readonly string[] StructureErrors =
    [
        """{"format":"cfdw-display","version":1}""",
        """{"format":"cfdw-display","version":1,"textSize":150,"textSize":200}""",
        """{"format":"cfdw-display","version":1,"textSize":150,"theme":"dark"}""",
        """{"format":"cfdw-layout","version":1,"textSize":150}""",
        """{"format":"cfdw-display","version":0,"textSize":150}""",
        "﻿{\"format\":\"cfdw-display\",\"version\":1,\"textSize\":150}",
        """{"format":"cfdw-display","version":1,"textSize":15""",
        "\u0001\u0002 not json"
    ];

    private static void TextSizeUnreadable(string[] images)
    {
        foreach (var text in images)
        {
            try
            {
                var original = Encoding.UTF8.GetBytes(text);
                string root = LayoutFileTests.Root();
                string path = DisplayFile(root, original);
                var store = Prefs(root);
                var load = Wait(store.LoadTextSizeAsync(CancellationToken.None));
                Equal(100, load.Percent);
                Equal(true, load.NeverWrite);
                Has(load.Codes, "DISPLAY-SCHEMA");
                Equal("never-write", Wait(store.SaveTextSizeAsync(150, CancellationToken.None)).Outcome);
                Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(original));
            }
            catch (Exception error)
            {
                throw new InvalidOperationException(text + ": " + error.Message, error);
            }
        }
    }

    private static void TextSizeFuture()
    {
        string root = LayoutFileTests.Root();
        var original = Encoding.UTF8.GetBytes("""{"format":"cfdw-display","version":2,"textSize":175,"theme":"dark"}""");
        string path = DisplayFile(root, original);
        var store = Prefs(root);
        var load = Wait(store.LoadTextSizeAsync(CancellationToken.None));
        Equal(100, load.Percent);
        Equal(true, load.NeverWrite);
        Has(load.Codes, "LAYOUT-VERSION");
        Equal("never-write", Wait(store.SaveTextSizeAsync(150, CancellationToken.None)).Outcome);
        Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(original));
    }

    private static void TextSizePriorRoot()
    {
        // A root written before the display document existed: layout and Recent load as before and keep their bytes
        // when the Text size is saved beside them (expand-only; nothing migrates or rewrites them).
        string root = LayoutFileTests.Root();
        string layoutPath = Path.Combine(root, "layout", "layout.json");
        string recentPath = Path.Combine(root, "recent", "recent.json");
        Directory.CreateDirectory(Path.Combine(root, "layout"));
        File.WriteAllBytes(layoutPath, File.ReadAllBytes(LayoutFileTests.Fixture("example-v1.json")));
        var seed = Prefs(root);
        Wait(seed.LoadRecentAsync(CancellationToken.None));
        Equal("saved", Wait(seed.UpdateRecentAsync(new RecentOp.Add("/abs/prior.foil"), CancellationToken.None)).Outcome);
        var layoutBytes = File.ReadAllBytes(layoutPath);
        var recentBytes = File.ReadAllBytes(recentPath);
        var store = Prefs(root);
        Equal("restored", Wait(store.LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None)).Outcome);
        Equal(1, Wait(store.LoadRecentAsync(CancellationToken.None)).Entries.Count);
        Equal(100, Wait(store.LoadTextSizeAsync(CancellationToken.None)).Percent);
        Equal("saved", Wait(store.SaveTextSizeAsync(200, CancellationToken.None)).Outcome);
        Equal(true, File.ReadAllBytes(layoutPath).AsSpan().SequenceEqual(layoutBytes));
        Equal(true, File.ReadAllBytes(recentPath).AsSpan().SequenceEqual(recentBytes));
        var reopened = Prefs(root);
        Equal("restored", Wait(reopened.LoadLayoutAsync(LayoutFileTests.Panes(), CancellationToken.None)).Outcome);
        Equal(200, Wait(reopened.LoadTextSizeAsync(CancellationToken.None)).Percent);
    }

    private static void TextSizeSessionOnly()
    {
        string real = LayoutFileTests.Root();
        string link = Path.Combine(LayoutFileTests.Root(), "prefs");
        if (!TestLinks.TryDirectoryLink(link, real)) return;
        var store = Prefs(link);
        var load = Wait(store.LoadTextSizeAsync(CancellationToken.None));
        Equal(100, load.Percent);
        Equal(true, load.SessionOnly);
        Has(load.Codes, "LAYOUT-SESSION-ONLY");
        Equal("session-only", Wait(store.SaveTextSizeAsync(150, CancellationToken.None)).Outcome);
        Equal(false, Directory.Exists(Path.Combine(real, "display")));
        // A store that cannot persist (session-only) or cannot read the file (never-write) writes nothing.
        string root = LayoutFileTests.Root();
        DisplayFile(root, [9]);
        foreach (var (code, outcome) in new[] { ("DOC-UNSUPPORTED-PERSISTENCE", "session-only"), ("DOC-IO", "never-write") })
        {
            var fake = new CodeStore(code);
            var denied = new PreferenceStore(root, () => fake);
            var refused = Wait(denied.LoadTextSizeAsync(CancellationToken.None));
            Equal(100, refused.Percent);
            Equal(outcome, refused.Outcome);
            Equal(outcome, Wait(denied.SaveTextSizeAsync(150, CancellationToken.None)).Outcome);
            Equal(0, fake.Saves);
        }
        // No file yet and a store without persistence (Windows today): the first save makes the session session-only.
        var unsupported = new CodeStore("DOC-UNSUPPORTED-PERSISTENCE");
        var fresh = new PreferenceStore(LayoutFileTests.Root(), () => unsupported);
        Equal("absent", Wait(fresh.LoadTextSizeAsync(CancellationToken.None)).Outcome);
        Equal("session-only", Wait(fresh.SaveTextSizeAsync(150, CancellationToken.None)).Outcome);
        Equal("session-only", Wait(fresh.SaveTextSizeAsync(200, CancellationToken.None)).Outcome);
        Equal(1, unsupported.Saves);
    }

    /// <summary>Another writer changes the file while a save holds it. POSIX writes in place; on Windows the store's handle
    /// refuses a new write open (sharing), so another instance changes the file the way it publishes: by a replacing rename.</summary>
    private static void ExternalWrite(string path, byte[] bytes)
    {
        if (OperatingSystem.IsWindows()) WindowsProjectStoreTests.ExternalReplace(path, bytes);
        else File.WriteAllBytes(path, bytes);
    }

    /// <summary>Owner-only: mode bits on POSIX; on Windows the private owner/DACL the store sets when it creates the file.
    /// A directory made by System.IO carries no Windows claim.</summary>
    private static void AssertOwnerOnly(string path, bool directory)
    {
        if (!OperatingSystem.IsWindows()) Equal(Mode(path), directory ? UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            : UnixFileMode.UserRead | UnixFileMode.UserWrite);
        else if (!directory) WindowsProjectStoreTests.AssertPrivateFile(path);
        else AssertPrivateDirectory(path);
    }

    /// <summary>The directory carries the store's private policy: protected DACL, owner the current user, one allow ACE for the
    /// current user, no inherited ACE. Prints the measured summary first so a failure shows the numbers.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void AssertPrivateDirectory(string path)
    {
        Console.WriteLine("PREF-DIR-ACL " + WindowsProjectStoreTests.DirectoryAclSummary(path));
        using var handle = WindowsNative.OpenFixtureDirectory(path);
        var descriptor = new System.Security.AccessControl.RawSecurityDescriptor(WindowsNative.ReadOwnerAndDacl(handle));
        var expected = new System.Security.AccessControl.RawSecurityDescriptor(WindowsNative.PrivateDescriptor());
        Equal(true, (descriptor.ControlFlags & System.Security.AccessControl.ControlFlags.DiscretionaryAclProtected) != 0);
        Equal(expected.Owner!.Value, descriptor.Owner!.Value);
        Equal(1, descriptor.DiscretionaryAcl?.Count ?? 0);
        var ace = (System.Security.AccessControl.CommonAce)descriptor.DiscretionaryAcl![0];
        Equal(expected.Owner!.Value, ace.SecurityIdentifier.Value);
        Equal(false, (ace.AceFlags & System.Security.AccessControl.AceFlags.Inherited) != 0);
        // winnt.h: ACCESS_ALLOWED_ACE_TYPE 0x0, FILE_ALL_ACCESS 0x1F01FF, OBJECT_INHERIT_ACE 0x1 | CONTAINER_INHERIT_ACE 0x2.
        Equal(System.Security.AccessControl.AceType.AccessAllowed, ace.AceType);
        Equal(0x1F01FF, ace.AccessMask);
        Equal(System.Security.AccessControl.AceFlags.ObjectInherit | System.Security.AccessControl.AceFlags.ContainerInherit, ace.AceFlags);
    }

    /// <summary>A folder an earlier build made with System.IO carries the profile's inherited ACL; the next save makes it private.</summary>
    private static void ExistingFolderTightened()
    {
        if (!OperatingSystem.IsWindows()) { Console.WriteLine("NOT ASSESSED existing-folder: the inherited DACL is a Windows fact"); return; }
        string root = LayoutFileTests.Root(), directory = Path.Combine(root, "display");
        Directory.CreateDirectory(directory);
        Equal(false, WindowsProjectStoreTests.DirectoryAclSummary(directory).Contains("private_policy=True"));
        var store = Prefs(root);
        Wait(store.LoadTextSizeAsync(CancellationToken.None));
        Equal("saved", Wait(store.SaveTextSizeAsync(150, CancellationToken.None)).Outcome);
        AssertOwnerOnly(directory, true);
        Equal(150, Wait(Prefs(root).LoadTextSizeAsync(CancellationToken.None)).Percent);
    }

    /// <summary>A new folder is private from the moment it exists: nothing runs after the create that could repair it.</summary>
    private static void NewFolderPrivateAtCreation()
    {
        if (!OperatingSystem.IsWindows()) { Console.WriteLine("NOT ASSESSED new-folder: the creation-time descriptor is a Windows fact"); return; }
        string root = LayoutFileTests.Root(), directory = Path.Combine(root, "display");
        Directory.CreateDirectory(root);
        Equal(true, WindowsNative.EnsurePrivateDirectory(directory));
        AssertOwnerOnly(directory, true);
    }

    /// <summary>A folder owned by someone else is left as it is and reported (false); the system folder is owned by the OS, not the user.</summary>
    private static void ForeignOwnerLoad()
    {
        if (!OperatingSystem.IsWindows()) { Console.WriteLine("NOT ASSESSED foreign-owner load: Windows owner probe"); return; }
        // Existing system folder: a real foreign owner, no elevation or ownership mutation.
        string foreign = Environment.GetFolderPath(Environment.SpecialFolder.System);
        string before = ForeignDacl(foreign);
        int stores = 0;
        var prefs = new PreferenceStore(foreign, () => { stores++; return new ProjectStore(); });
        var layout = Wait(prefs.LoadLayoutAsync(LayoutFileTests.Panes(), default));
        Equal(true, layout.SessionOnly);
        Equal(true, Wait(prefs.LoadRecentAsync(default)).SessionOnly);
        Equal(true, Wait(prefs.LoadTextSizeAsync(default)).SessionOnly);
        Equal(true, Wait(prefs.LoadUnitsAsync(default)).SessionOnly);
        Equal(true, Wait(prefs.LoadCombViewAsync(default)).SessionOnly);
        Equal("session-only", Wait(prefs.SaveLayoutAsync(() => layout.Layout, new HashSet<string>(["planform"]), default)).Outcome);
        Equal("session-only", Wait(prefs.SaveTextSizeAsync(125, default)).Outcome);
        Equal("session-only", Wait(prefs.SaveUnitsAsync(DisplayPreferences.Imperial, default)).Outcome);
        Equal("session-only", Wait(prefs.SaveCombViewAsync(5, 64, true, default)).Outcome);
        Equal(0, stores);
        Equal(before, ForeignDacl(foreign));
    }

    private static void ForeignOwnerLeftUnchanged()
    {
        if (!OperatingSystem.IsWindows()) { Console.WriteLine("NOT ASSESSED foreign-owner: ownership by another account is a Windows fact"); return; }
        string foreign = Environment.GetFolderPath(Environment.SpecialFolder.System);
        string before = ForeignDacl(foreign);
        Equal(false, WindowsNative.EnsurePrivateDirectory(foreign));
        Equal(before, ForeignDacl(foreign));
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static string ForeignDacl(string path)
    {
        using var handle = WindowsNative.OpenFixtureDirectory(path);
        return WindowsNative.ReadOwnerAndDacl(handle);
    }

    private static UnixFileMode Mode(string path)
    {
        if (OperatingSystem.IsWindows()) return 0;
        return File.GetUnixFileMode(path) & (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute);
    }

    private static void Has(IReadOnlyList<string> codes, string code)
    {
        if (!codes.Contains(code)) throw new InvalidOperationException("missing " + code + " [" + string.Join(",", codes) + "]");
    }

    private static T Wait<T>(Task<T> task)
    {
        if (!task.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("preference operation");
        return task.GetAwaiter().GetResult();
    }

    private enum Trap { None, Busy, Replace }

    private sealed class Script
    {
        internal Trap Trap;
        internal byte[] External = [];
        internal int ArmedSaves;
        internal List<byte[]> Published = [];
    }

    private sealed class ScriptStore(Script script) : IProjectStore
    {
        public void Dispose() { }
        public async Task<ReadResult> ReadAsync(string path, CancellationToken cancellation = default)
        {
            using var store = new ProjectStore();
            return await store.ReadAsync(path, cancellation);
        }
        public async Task<SaveResult> SaveAsync(string path, SaveRequest request, CancellationToken cancellation = default)
        {
            bool trap;
            Trap mode;
            lock (script)
            {
                trap = script.Trap != Trap.None && script.ArmedSaves == 0;
                if (script.Trap != Trap.None) script.ArmedSaves++;
                mode = script.Trap;
            }
            if (trap && mode == Trap.Busy)
            {
                string claim = Path.Combine(Path.GetDirectoryName(path)!, ".cfd-writer.claim");
                File.WriteAllBytes(claim, [1]);
                using var busy = new ProjectStore();
                var blocked = await busy.SaveAsync(path, request, cancellation);
                File.Delete(claim);
                return blocked;
            }
            StoreHooks? hooks = trap && mode == Trap.Replace
                ? new StoreHooks { OnStage = stage => { if (stage == StoreStage.BeforePublish) ExternalWrite(path, script.External); } }
                : null;
            using var store = hooks is null ? new ProjectStore() : new ProjectStore(hooks);
            var result = await store.SaveAsync(path, request, cancellation);
            if (result.Code == "OK") lock (script) script.Published.Add(request.Image.ToArray());
            return result;
        }
    }

    private static void TextSizeFileSystemException()
    {
        // A file-system exception below the store (not a ContractError) is a failed/DOC-IO outcome, never a throw.
        string root = LayoutFileTests.Root();
        DisplayFile(root, Encoding.UTF8.GetBytes("""{"format":"cfdw-display","version":1,"textSize":150}"""));
        var load = Wait(new PreferenceStore(root, () => new ThrowStore()).LoadTextSizeAsync(CancellationToken.None));
        Equal(100, load.Percent);
        Equal("failed", load.Outcome);
        Has(load.Codes, "DOC-IO");
        Equal(true, load.NeverWrite);
        var save = Wait(new PreferenceStore(LayoutFileTests.Root(), () => new ThrowStore()).SaveTextSizeAsync(150, CancellationToken.None));
        Equal("failed", save.Outcome);
        Equal("DOC-IO", save.Code);
    }

    private static void TextSizeLoadSerialized()
    {
        // A save issued while the startup read is in flight waits for it, so the read cannot leave a stale hash behind.
        string root = LayoutFileTests.Root();
        Equal("saved", Wait(Prefs(root).SaveTextSizeAsync(125, CancellationToken.None)).Outcome);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = new HeldReadStore(release);
        var store = new PreferenceStore(root, () => held);
        var load = store.LoadTextSizeAsync(CancellationToken.None);
        var save = store.SaveTextSizeAsync(150, CancellationToken.None);
        save.Wait(TimeSpan.FromMilliseconds(100));
        release.SetResult();
        Equal(125, Wait(load).Percent);
        var first = Wait(save);
        Equal("saved", first.Outcome);
        Equal(false, first.Retried);
        var second = Wait(store.SaveTextSizeAsync(200, CancellationToken.None));
        Equal("saved", second.Outcome);
        Equal(false, second.Retried);
        Equal(200, Wait(Prefs(root).LoadTextSizeAsync(CancellationToken.None)).Percent);
    }

    private static void TextSizeSerializeOutOfSet()
    {
        // One rule for the set: the writer refuses an out-of-set value rather than writing a different one.
        bool threw = false;
        try { DisplayPreferences.Serialize(175); }
        catch (ArgumentOutOfRangeException) { threw = true; }
        Equal(true, threw);
        Equal(150, DisplayPreferences.Parse(DisplayPreferences.Serialize(150)).TextSize);
    }

    /// <summary>Every read and save throws an <see cref="IOException"/>, as a failing file system would.</summary>
    private sealed class ThrowStore : IProjectStore
    {
        public void Dispose() { }
        public Task<SaveResult> SaveAsync(string path, SaveRequest request, CancellationToken cancellation = default) =>
            Task.FromException<SaveResult>(new IOException("disk"));
        public Task<ReadResult> ReadAsync(string path, CancellationToken cancellation = default) =>
            Task.FromException<ReadResult>(new IOException("disk"));
    }

    /// <summary>Reads and saves through a real store; the first read returns only after <paramref name="release"/>.</summary>
    private sealed class HeldReadStore(TaskCompletionSource release) : IProjectStore
    {
        private int reads;
        public void Dispose() { }
        public async Task<ReadResult> ReadAsync(string path, CancellationToken cancellation = default)
        {
            using var inner = new ProjectStore();
            var read = await inner.ReadAsync(path, cancellation).ConfigureAwait(false);
            if (Interlocked.Increment(ref reads) == 1) await release.Task.ConfigureAwait(false);
            return read;
        }
        public async Task<SaveResult> SaveAsync(string path, SaveRequest request, CancellationToken cancellation = default)
        {
            using var inner = new ProjectStore();
            return await inner.SaveAsync(path, request, cancellation).ConfigureAwait(false);
        }
    }

    private sealed class CodeStore(string code) : IProjectStore
    {
        public int Saves;
        public void Dispose() { }
        public Task<SaveResult> SaveAsync(string path, SaveRequest request, CancellationToken cancellation = default)
        {
            Saves++;
            return Task.FromResult(new SaveResult(code, null, false, false));
        }
        public Task<ReadResult> ReadAsync(string path, CancellationToken cancellation = default) =>
            Task.FromException<ReadResult>(new ContractError(code));
    }

    /// <summary>Reads through the real store; every save fails with <c>DOC-IO</c> and publishes nothing.</summary>
    private sealed class SaveFailStore : IProjectStore
    {
        private readonly ProjectStore inner = new();
        public void Dispose() => inner.Dispose();
        public Task<ReadResult> ReadAsync(string path, CancellationToken cancellation = default) => inner.ReadAsync(path, cancellation);
        public Task<SaveResult> SaveAsync(string path, SaveRequest request, CancellationToken cancellation = default) =>
            Task.FromResult(new SaveResult("DOC-IO", null, false, false));
    }

    private sealed class CancelStore(CancellationTokenSource cts, byte[] image, string hash) : IProjectStore
    {
        public void Dispose() { }
        public Task<ReadResult> ReadAsync(string path, CancellationToken cancellation = default) =>
            Task.FromResult(new ReadResult(image, hash));
        public Task<SaveResult> SaveAsync(string path, SaveRequest request, CancellationToken cancellation = default)
        {
            cts.Cancel();
            return Task.FromResult(new SaveResult("DOC-CANCELLED", null, false, false));
        }
    }

    // Track PRF: the rail comb view in display.json (docs/design/view-preferences.md section 8). Ring: fast; file I/O on a temp folder.

    internal static void RunView()
    {
        Check("PrefStore_Comb_Absent_AutoAnd32_Hidden", ViewAbsent);
        Check("PrefStore_Comb_RoundTrip_EveryStep_DefaultsNotWritten", () => OrSessionOnly(ViewRoundTrip));
        Check("PrefStore_Comb_SaveDoesNotResetTextSizeOrUnits_AndTheReverse", () => OrSessionOnly(ViewMerge));
        Check("PrefStore_Comb_ValueError_ThatMemberDefaults_OthersKept_BytesUnchanged", () => OrSessionOnly(ViewValueError));
        Check("PrefStore_Comb_StructureError_WholeFileDefaults_BytesUnchanged", () => OrSessionOnly(ViewStructureError));
        Check("PrefStore_Comb_NewerVersion_WholeFileDefaults_NeverOverwritten", () => OrSessionOnly(ViewNewerVersion));
        Check("PrefStore_Comb_OldFileNewBuild_NoRewriteOnLoad", () => OrSessionOnly(ViewOldFile));
        Check("PrefStore_Comb_Atomic_FaultBeforePublish_PreviousBytesKept_NoTemp", () => OrSessionOnly(ViewAtomic));
        Check("PrefStore_Comb_TwoInstances_LaterWinsPerMember_Retried", () => OrSessionOnly(ViewTwoInstances));
        Check("PrefStore_Comb_UnsupportedOrLinked_SessionOnly_NoThrow", ViewSessionOnly);
        Check("PrefStore_DisplayCodec_Serialize_OutOfSetComb_Throws", ViewSerializeOutOfSet);
        Check("PrefStore_DisplayCodec_ValueError_TextSizeUnitsBadOthersKept", ViewParseValueClass);
        Check("PrefStore_DisplayCodec_StudioLayout_RoundTrip_DefaultsOmitted_OutOfRangeThrows", StudioLayoutCodec);
        Check("PrefStore_DisplayCodec_StudioLayout_ValueFault_MemberDefaults_OthersKept_UnknownStillStructure", StudioLayoutValueFault);
        Check("PrefStore_StudioLayout_SaveClampsRatio_KeepsOtherMembers_Restores", () => OrSessionOnly(StudioLayoutSaveLoad));
        Check("PrefStore_Display_ConcurrentLoaders_EachReadsThePersistedValues", () => OrSessionOnly(DisplayConcurrentLoaders));
        Check("PrefStore_Comb_UnsupportedStore_SessionOnly_NoFile_NoError", () =>
        {
            var unsupported = new CodeStore("DOC-UNSUPPORTED-PERSISTENCE");
            ViewUnsupportedSessionOnly(() => unsupported);
            Equal(1, unsupported.Saves);   // the first save learns the store is unsupported; the rest never reach it
        });
    }

    // Ruling 206 O2 / 207: where ProjectStore.Supported() is false (a platform with no store, for example Linux) the view
    // settings last the session only. A check that expects a restart to restore them asserts that designed behaviour instead.
    // The host decides by asking the real store, never by an OS flag (TEST-FOREIGN-OS-BRANCH); a host that reports
    // unsupported takes the session-only branch.
    private static readonly Lazy<bool> storeSupported = new(() =>
    {
        using var store = new ProjectStore();
        string code = store.SaveAsync(Path.Combine(LayoutFileTests.Root(), "support-probe"),
            new SaveRequest([1], null, Guid.NewGuid().ToString("D"))).GetAwaiter().GetResult().Code;
        if (code == "OK") return true;
        if (code != "DOC-UNSUPPORTED-PERSISTENCE") throw new InvalidOperationException("store support probe: " + code);
        Console.WriteLine("NOT ASSESSED view-settings persistence: this host has no project store (Ruling 206 O2); the session-only behaviour is asserted instead");
        return false;
    });

    private static void OrSessionOnly(Action persists)
    {
        if (storeSupported.Value) persists();
        else ViewUnsupportedSessionOnly(() => new ProjectStore());
    }

    /// <summary>The designed behaviour without a store: values held for the session, no file written, a restart reads the defaults, an
    /// existing file cannot be read and is left as it is, and nothing throws.</summary>
    private static void ViewUnsupportedSessionOnly(Func<IProjectStore> factory)
    {
        string root = LayoutFileTests.Root();
        var store = new PreferenceStore(root, factory);
        var load = Wait(store.LoadCombViewAsync(CancellationToken.None));
        Equal("absent", load.Outcome);
        Equal(true, load.Scale is null);
        Equal(32, load.Density);
        Equal(false, load.Visible);
        Equal("session-only", Wait(store.SaveCombViewAsync(5, 64, true, CancellationToken.None)).Outcome);
        Equal("session-only", Wait(store.SaveTextSizeAsync(150, CancellationToken.None)).Outcome);
        Equal("session-only", Wait(store.SaveUnitsAsync(DisplayPreferences.Imperial, CancellationToken.None)).Outcome);
        Equal(0, Directory.GetFiles(root, "*", SearchOption.AllDirectories).Length);
        // A restart finds nothing: the defaults.
        var restart = Wait(new PreferenceStore(root, factory).LoadCombViewAsync(CancellationToken.None));
        Equal("absent", restart.Outcome);
        Equal(true, restart.Scale is null);
        Equal(32, restart.Density);
        Equal(false, restart.Visible);
        // A file that exists but cannot be read through the store: the defaults for the session, and the file is left as it is.
        string other = LayoutFileTests.Root();
        var original = Encoding.UTF8.GetBytes("""{"format":"cfdw-display","version":1,"textSize":150,"combScale":5,"combDensity":64,"combVisible":true}""");
        string path = DisplayFile(other, original);
        var unreadable = new PreferenceStore(other, factory);
        var seen = Wait(unreadable.LoadCombViewAsync(CancellationToken.None));
        Equal("session-only", seen.Outcome);
        Equal(true, seen.SessionOnly);
        Equal(true, seen.Scale is null);
        Equal(32, seen.Density);
        Equal(false, seen.Visible);
        Equal("session-only", Wait(unreadable.SaveCombViewAsync(10, 16, false, CancellationToken.None)).Outcome);
        Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(original));
    }

    private static string ViewText(string root) => File.ReadAllText(Path.Combine(root, "display", "display.json"));

    private static void ViewAbsent()
    {
        string root = LayoutFileTests.Root();
        var load = Wait(Prefs(root).LoadCombViewAsync(CancellationToken.None));
        Equal(true, load.Scale is null);
        Equal(32, load.Density);
        Equal(false, load.Visible);
        Equal("absent", load.Outcome);
        Equal(0, load.Codes.Count);
        Equal(false, Directory.Exists(Path.Combine(root, "display")));
    }

    private static void ViewRoundTrip()
    {
        string root = LayoutFileTests.Root();
        foreach (double scale in DisplayPreferences.CombScales)
            foreach (int density in DisplayPreferences.CombDensities)
                foreach (bool visible in new[] { false, true })
                {
                    var store = Prefs(root);
                    Wait(store.LoadCombViewAsync(CancellationToken.None));
                    var save = Wait(store.SaveCombViewAsync(scale, density, visible, CancellationToken.None));
                    Equal("saved", save.Outcome);
                    var again = Wait(Prefs(root).LoadCombViewAsync(CancellationToken.None));
                    Equal("restored", again.Outcome);
                    Equal(scale, again.Scale!.Value);
                    Equal(density, again.Density);
                    Equal(visible, again.Visible);
                }
        var auto = Prefs(root);
        Wait(auto.LoadCombViewAsync(CancellationToken.None));
        Equal("saved", Wait(auto.SaveCombViewAsync(null, 32, false, CancellationToken.None)).Outcome);
        string text = ViewText(root);
        Equal(false, text.Contains("combScale") || text.Contains("combDensity") || text.Contains("combVisible"));
        var back = Wait(Prefs(root).LoadCombViewAsync(CancellationToken.None));
        Equal(true, back.Scale is null);
        Equal(32, back.Density);
        Equal(false, back.Visible);
        Equal("saved", Wait(auto.SaveCombViewAsync(5, 64, true, CancellationToken.None)).Outcome);
        Equal(true, ViewText(root).Contains("\"combScale\": 5,") && ViewText(root).Contains("\"combDensity\": 64") && ViewText(root).Contains("\"combVisible\": true"));
        var rejected = Wait(auto.SaveCombViewAsync(3, 32, false, CancellationToken.None));
        Equal("rejected", rejected.Outcome);
        Equal("DISPLAY-SCHEMA", rejected.Code);
        Equal("rejected", Wait(auto.SaveCombViewAsync(5, 48, false, CancellationToken.None)).Outcome);
    }

    private static void ViewMerge()
    {
        string root = LayoutFileTests.Root();
        var first = Prefs(root);
        Wait(first.LoadTextSizeAsync(CancellationToken.None));
        Wait(first.SaveTextSizeAsync(150, CancellationToken.None));
        Wait(first.SaveUnitsAsync(DisplayPreferences.Imperial, CancellationToken.None));
        // A fresh store (a restart) saves only the comb: Text size and units stay.
        var second = Prefs(root);
        Wait(second.LoadCombViewAsync(CancellationToken.None));
        Equal("saved", Wait(second.SaveCombViewAsync(10, 128, true, CancellationToken.None)).Outcome);
        var read = DisplayPreferences.Parse(File.ReadAllBytes(Path.Combine(root, "display", "display.json")));
        Equal(150, read.TextSize);
        Equal(DisplayPreferences.Imperial, read.Units);
        Equal(10.0, read.CombScale!.Value);
        Equal(128, read.CombDensity);
        Equal(true, read.CombVisible);
        // The reverse: a Text size change keeps the comb.
        var third = Prefs(root);
        Wait(third.LoadTextSizeAsync(CancellationToken.None));
        Equal("saved", Wait(third.SaveTextSizeAsync(200, CancellationToken.None)).Outcome);
        var after = DisplayPreferences.Parse(File.ReadAllBytes(Path.Combine(root, "display", "display.json")));
        Equal(200, after.TextSize);
        Equal(DisplayPreferences.Imperial, after.Units);
        Equal(10.0, after.CombScale!.Value);
        Equal(128, after.CombDensity);
        Equal(true, after.CombVisible);
        // A comb save issued before the startup read finished still keeps the file's Text size.
        var fourth = Prefs(root);
        var save = fourth.SaveCombViewAsync(null, 16, false, CancellationToken.None);
        Equal("saved", Wait(save).Outcome);
        Equal(200, DisplayPreferences.Parse(File.ReadAllBytes(Path.Combine(root, "display", "display.json"))).TextSize);
    }

    private static void ViewValueError()
    {
        const string head = """{"format":"cfdw-display","version":1,"textSize":150,"units":"imperial",""";
        (string Tail, double? Scale, int Density, bool Visible)[] cases =
        [
            ("\"combScale\":3,\"combDensity\":64,\"combVisible\":true}", null, 64, true),
            ("\"combScale\":\"5\",\"combDensity\":64,\"combVisible\":true}", null, 64, true),
            ("\"combScale\":5.5,\"combDensity\":64,\"combVisible\":true}", null, 64, true),
            ("\"combScale\":null,\"combDensity\":64,\"combVisible\":true}", null, 64, true),
            ("\"combScale\":5,\"combDensity\":48,\"combVisible\":true}", 5, 32, true),
            ("\"combScale\":5,\"combDensity\":\"64\",\"combVisible\":true}", 5, 32, true),
            ("\"combScale\":5,\"combDensity\":64.0,\"combVisible\":true}", 5, 32, true),
            ("\"combScale\":5,\"combDensity\":64,\"combVisible\":\"yes\"}", 5, 64, false),
            ("\"combScale\":5,\"combDensity\":64,\"combVisible\":1}", 5, 64, false)
        ];
        foreach (var (tail, scale, density, visible) in cases)
        {
            try
            {
                var original = Encoding.UTF8.GetBytes(head + tail);
                string root = LayoutFileTests.Root();
                string path = DisplayFile(root, original);
                var store = Prefs(root);
                var load = Wait(store.LoadCombViewAsync(CancellationToken.None));
                Equal(scale, load.Scale);
                Equal(density, load.Density);
                Equal(visible, load.Visible);
                Equal(true, load.NeverWrite);
                Has(load.Codes, "DISPLAY-SCHEMA");
                var text = Wait(Prefs(root).LoadTextSizeAsync(CancellationToken.None));
                Equal(150, text.Percent);
                var units = Wait(Prefs(root).LoadUnitsAsync(CancellationToken.None));
                Equal(DisplayPreferences.Imperial, units.Units);
                Equal("never-write", Wait(store.SaveCombViewAsync(10, 16, true, CancellationToken.None)).Outcome);
                Equal("never-write", Wait(store.SaveTextSizeAsync(200, CancellationToken.None)).Outcome);
                Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(original));
            }
            catch (Exception error)
            {
                throw new InvalidOperationException(tail + ": " + error.Message, error);
            }
        }
    }

    private static void ViewStructureError()
    {
        string[] images =
        [
            """{"format":"cfdw-display","version":1,"textSize":150,"combScale":5,"combScale":10}""",
            """{"format":"cfdw-display","version":1,"textSize":150,"combScale":5,"combTheme":"dark"}""",
            """{"format":"cfdw-layout","version":1,"textSize":150,"combScale":5}""",
            """{"format":"cfdw-display","version":0,"textSize":150,"combScale":5}""",
            """{"format":"cfdw-display","combScale":5}""",
            "﻿{\"format\":\"cfdw-display\",\"version\":1,\"textSize\":150,\"combScale\":5}",
            """{"format":"cfdw-display","version":1,"textSize":150,"combScale":5""",
            "\u0001\u0002 not json",
            """{"format":"cfdw-display","version":1,"textSize":150,"pad":"%""" + new string('x', 4200) + "\"}"
        ];
        foreach (var text in images)
        {
            try
            {
                var original = Encoding.UTF8.GetBytes(text);
                string root = LayoutFileTests.Root();
                string path = DisplayFile(root, original);
                var store = Prefs(root);
                var load = Wait(store.LoadCombViewAsync(CancellationToken.None));
                Equal(true, load.Scale is null);
                Equal(32, load.Density);
                Equal(false, load.Visible);
                Equal(true, load.NeverWrite);
                Has(load.Codes, "DISPLAY-SCHEMA");
                Equal(100, Wait(Prefs(root).LoadTextSizeAsync(CancellationToken.None)).Percent);
                Equal("never-write", Wait(store.SaveCombViewAsync(10, 16, true, CancellationToken.None)).Outcome);
                Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(original));
            }
            catch (Exception error)
            {
                throw new InvalidOperationException(text[..Math.Min(60, text.Length)] + ": " + error.Message, error);
            }
        }
    }

    private static void ViewNewerVersion()
    {
        string root = LayoutFileTests.Root();
        var original = Encoding.UTF8.GetBytes("""{"format":"cfdw-display","version":2,"textSize":150,"combScale":5,"combDensity":64,"combVisible":true}""");
        string path = DisplayFile(root, original);
        string before = Identity.Sha256(original);
        var store = Prefs(root);
        var load = Wait(store.LoadCombViewAsync(CancellationToken.None));
        Equal(true, load.Scale is null);
        Equal(32, load.Density);
        Equal(false, load.Visible);
        Equal(true, load.NeverWrite);
        Has(load.Codes, "LAYOUT-VERSION");
        Equal("never-write", Wait(store.SaveCombViewAsync(10, 16, true, CancellationToken.None)).Outcome);
        Equal("never-write", Wait(store.SaveCombViewAsync(null, 32, false, CancellationToken.None)).Outcome);
        Equal(before, Identity.Sha256(File.ReadAllBytes(path)));
    }

    private static void ViewOldFile()
    {
        string root = LayoutFileTests.Root();
        var original = Encoding.UTF8.GetBytes("""{"format":"cfdw-display","version":1,"textSize":125}""");
        string path = DisplayFile(root, original);
        var load = Wait(Prefs(root).LoadCombViewAsync(CancellationToken.None));
        Equal(true, load.Scale is null);
        Equal(32, load.Density);
        Equal(false, load.Visible);
        Equal("restored", load.Outcome);
        Equal(false, load.NeverWrite);
        Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(original));
    }

    private static void ViewAtomic()
    {
        string root = LayoutFileTests.Root();
        var seeded = Prefs(root);
        Wait(seeded.LoadTextSizeAsync(CancellationToken.None));
        Equal("saved", Wait(seeded.SaveCombViewAsync(5, 64, true, CancellationToken.None)).Outcome);
        string path = Path.Combine(root, "display", "display.json");
        var original = File.ReadAllBytes(path);
        var cts = new CancellationTokenSource();
        var store = new PreferenceStore(root, () => new ProjectStore(new StoreHooks
        {
            OnStage = stage => { if (stage == StoreStage.BeforePublish) cts.Cancel(); }
        }));
        Wait(store.LoadCombViewAsync(CancellationToken.None));
        var save = Wait(store.SaveCombViewAsync(10, 16, false, cts.Token));
        Equal("cancelled", save.Outcome);
        Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(original));
        Equal(0, Directory.GetFiles(Path.Combine(root, "display"), ".cfd-*.tmp").Length);
        // A clean retry replaces the whole document.
        var retry = Prefs(root);
        Wait(retry.LoadCombViewAsync(CancellationToken.None));
        Equal("saved", Wait(retry.SaveCombViewAsync(10, 16, false, CancellationToken.None)).Outcome);
        Equal(0, Directory.GetFiles(Path.Combine(root, "display"), ".cfd-*.tmp").Length);
        var read = Wait(Prefs(root).LoadCombViewAsync(CancellationToken.None));
        Equal(10.0, read.Scale!.Value);
        Equal(16, read.Density);
    }

    private static void ViewTwoInstances()
    {
        string root = LayoutFileTests.Root();
        var first = Prefs(root);
        var second = Prefs(root);
        Wait(first.LoadCombViewAsync(CancellationToken.None));
        Wait(second.LoadCombViewAsync(CancellationToken.None));
        Equal("saved", Wait(first.SaveTextSizeAsync(125, CancellationToken.None)).Outcome);
        var late = Wait(second.SaveCombViewAsync(20, 128, true, CancellationToken.None));
        Equal("saved", late.Outcome);
        Equal(true, late.Retried);
        var read = DisplayPreferences.Parse(File.ReadAllBytes(Path.Combine(root, "display", "display.json")));
        Equal(125, read.TextSize);
        Equal(20.0, read.CombScale!.Value);
        Equal(128, read.CombDensity);
    }

    private static void ViewSessionOnly()
    {
        string real = LayoutFileTests.Root();
        string link = Path.Combine(LayoutFileTests.Root(), "prefs");
        if (!TestLinks.TryDirectoryLink(link, real)) return;
        var store = Prefs(link);
        var load = Wait(store.LoadCombViewAsync(CancellationToken.None));
        Equal(true, load.SessionOnly);
        Equal("session-only", Wait(store.SaveCombViewAsync(5, 64, true, CancellationToken.None)).Outcome);
        Equal(false, Directory.Exists(Path.Combine(real, "display")));
    }

    private static void ViewSerializeOutOfSet()
    {
        foreach (var bad in new Action[]
        {
            () => DisplayPreferences.Serialize(100, combScale: 3),
            () => DisplayPreferences.Serialize(100, combDensity: 48)
        })
        {
            bool threw = false;
            try { bad(); }
            catch (ArgumentOutOfRangeException) { threw = true; }
            Equal(true, threw);
        }
        var round = DisplayPreferences.Parse(DisplayPreferences.Serialize(125, DisplayPreferences.Metric, 0.5, 16, true));
        Equal(0.5, round.CombScale!.Value);
        Equal(16, round.CombDensity);
        Equal(true, round.CombVisible);
        Equal(false, round.NeverWrite);
    }

    private static void StudioLayoutCodec()
    {
        string plain = Encoding.UTF8.GetString(DisplayPreferences.Serialize(100));
        Equal(false, plain.Contains("studioSplitRatio") || plain.Contains("studioPromptLayout"));
        var defaults = DisplayPreferences.Parse(DisplayPreferences.Serialize(100));
        Equal(DisplayPreferences.DefaultStudioSplitRatio, defaults.StudioSplitRatio);
        Equal(DisplayPreferences.PromptLayoutInline, defaults.StudioPromptLayout);
        var round = DisplayPreferences.Parse(DisplayPreferences.Serialize(125, studioSplitRatio: 0.6, studioPromptLayout: DisplayPreferences.PromptLayoutDocked));
        Equal(0.6, round.StudioSplitRatio);
        Equal(DisplayPreferences.PromptLayoutDocked, round.StudioPromptLayout);
        Equal(125, round.TextSize);
        Equal(false, round.NeverWrite);
        foreach (var bad in new Action[]
        {
            () => DisplayPreferences.Serialize(100, studioSplitRatio: 0.2),
            () => DisplayPreferences.Serialize(100, studioSplitRatio: 0.8),
            () => DisplayPreferences.Serialize(100, studioSplitRatio: double.NaN),
            () => DisplayPreferences.Serialize(100, studioPromptLayout: "floating")
        })
        {
            bool threw = false;
            try { bad(); }
            catch (ArgumentOutOfRangeException) { threw = true; }
            Equal(true, threw);
        }
        Equal(0.25, DisplayPreferences.ClampStudioSplitRatio(0.1));
        Equal(0.75, DisplayPreferences.ClampStudioSplitRatio(0.9));
        Equal(DisplayPreferences.DefaultStudioSplitRatio, DisplayPreferences.ClampStudioSplitRatio(double.NaN));
    }

    private static void StudioLayoutValueFault()
    {
        var bad = DisplayPreferences.Parse("""{"format":"cfdw-display","version":1,"textSize":150,"combDensity":64,"studioSplitRatio":0.9,"studioPromptLayout":"docked"}"""u8);
        Equal(150, bad.TextSize);
        Equal(64, bad.CombDensity);
        Equal(DisplayPreferences.DefaultStudioSplitRatio, bad.StudioSplitRatio);
        Equal(DisplayPreferences.PromptLayoutDocked, bad.StudioPromptLayout);
        Equal(true, bad.NeverWrite);
        Equal("DISPLAY-SCHEMA", bad.Codes[0]);
        var wrongType = DisplayPreferences.Parse("""{"format":"cfdw-display","version":1,"textSize":125,"studioSplitRatio":0.5,"studioPromptLayout":7}"""u8);
        Equal(125, wrongType.TextSize);
        Equal(0.5, wrongType.StudioSplitRatio);
        Equal(DisplayPreferences.PromptLayoutInline, wrongType.StudioPromptLayout);
        Equal("DISPLAY-SCHEMA", wrongType.Codes[0]);
        // A repeated member and a missing textSize stay whole-file structure faults: every member reads its default.
        var repeated = DisplayPreferences.Parse("""{"format":"cfdw-display","version":1,"textSize":150,"studioSplitRatio":0.5,"studioSplitRatio":0.6}"""u8);
        Equal(100, repeated.TextSize);
        Equal(DisplayPreferences.DefaultStudioSplitRatio, repeated.StudioSplitRatio);
        Equal(true, repeated.NeverWrite);
        var noText = DisplayPreferences.Parse("""{"format":"cfdw-display","version":1,"studioPromptLayout":"docked"}"""u8);
        Equal(DisplayPreferences.PromptLayoutInline, noText.StudioPromptLayout);
        Equal(true, noText.NeverWrite);
    }

    private static void StudioLayoutSaveLoad()
    {
        string root = LayoutFileTests.Root();
        var absent = Wait(Prefs(root).LoadStudioLayoutAsync(CancellationToken.None));
        Equal("absent", absent.Outcome);
        Equal(DisplayPreferences.DefaultStudioSplitRatio, absent.SplitRatio);
        Equal(DisplayPreferences.PromptLayoutInline, absent.PromptLayout);
        var store = Prefs(root);
        Wait(store.LoadStudioLayoutAsync(CancellationToken.None));
        Equal("saved", Wait(store.SaveTextSizeAsync(150, CancellationToken.None)).Outcome);
        Equal("saved", Wait(store.SaveStudioLayoutAsync(0.9, DisplayPreferences.PromptLayoutDocked, CancellationToken.None)).Outcome);
        var again = Wait(Prefs(root).LoadStudioLayoutAsync(CancellationToken.None));
        Equal("restored", again.Outcome);
        Equal(0.75, again.SplitRatio);
        Equal(DisplayPreferences.PromptLayoutDocked, again.PromptLayout);
        Equal(150, Wait(Prefs(root).LoadTextSizeAsync(CancellationToken.None)).Percent);
        Equal("rejected", Wait(store.SaveStudioLayoutAsync(0.5, "floating", CancellationToken.None)).Outcome);
        Equal("saved", Wait(store.SaveStudioLayoutAsync(DisplayPreferences.DefaultStudioSplitRatio, DisplayPreferences.PromptLayoutInline, CancellationToken.None)).Outcome);
        string text = ViewText(root);
        Equal(false, text.Contains("studioSplitRatio") || text.Contains("studioPromptLayout"));
        Equal(true, text.Contains("\"textSize\": 150"));
    }

    /// <summary>
    /// The four startup readers of one display file (Text size, units, comb, Studio layout) run at once, as ShellHost starts them:
    /// every one reads the persisted values, never another reader's reset defaults (join ring, epoch 88).
    /// </summary>
    private static void DisplayConcurrentLoaders()
    {
        string root = LayoutFileTests.Root();
        byte[] image = Encoding.UTF8.GetBytes("""{"format":"cfdw-display","version":1,"textSize":150,"units":"imperial","combDensity":64,"combVisible":true,"studioSplitRatio":0.55,"studioPromptLayout":"docked"}""");
        DisplayFile(root, image);

        // Any loader entering LoadDisplayAsync (including a cancelled caller that never acquires `gate`, or a fourth startup loader
        // racing another loader's post-gate return under CPU co-load) must never clobber another in-flight loader's parsed values.
        var fastResult = Task.FromResult(new ReadResult(image, "sha-concurrent-display"));
        var fastStore = new PreferenceStore(root, () => new GatedReadStore(() => fastResult));
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        using (var done = new CancellationTokenSource())
        {
            var preCanceled = new CancellationToken(canceled: true);
            var churn = Task.Run(async () =>
            {
                while (!done.IsCancellationRequested)
                {
                    try { await fastStore.LoadStudioLayoutAsync(preCanceled).ConfigureAwait(false); }
                    catch (OperationCanceledException) { }
                }
            });
            try
            {
                Task.WaitAll(
                    Task.Run(async () =>
                    {
                        for (int i = 0; i < 100; i++)
                        {
                            var t = await fastStore.LoadTextSizeAsync(CancellationToken.None);
                            if (t.Percent != 150) failures.Add($"fast text {t.Percent} ({t.Outcome})");
                        }
                    }),
                    Task.Run(async () =>
                    {
                        for (int i = 0; i < 100; i++)
                        {
                            var u = await fastStore.LoadUnitsAsync(CancellationToken.None);
                            if (u.Units != DisplayPreferences.Imperial) failures.Add($"fast units {u.Units} ({u.Outcome})");
                        }
                    }),
                    Task.Run(async () =>
                    {
                        for (int i = 0; i < 100; i++)
                        {
                            var c = await fastStore.LoadCombViewAsync(CancellationToken.None);
                            if (c.Density != 64 || !c.Visible) failures.Add($"fast comb {c.Density}/{c.Visible} ({c.Outcome})");
                        }
                    }),
                    Task.Run(async () =>
                    {
                        for (int i = 0; i < 100; i++)
                        {
                            var s = await fastStore.LoadStudioLayoutAsync(CancellationToken.None);
                            if (s.SplitRatio != 0.55 || s.PromptLayout != DisplayPreferences.PromptLayoutDocked) failures.Add($"fast studio {s.SplitRatio}/{s.PromptLayout} ({s.Outcome})");
                        }
                    }));
            }
            finally
            {
                done.Cancel();
                churn.Wait();
            }
        }

        // Real ProjectStore stress across 100 concurrent 4-loader bursts (LoadTextSize, LoadUnits, LoadCombView, LoadStudioLayout).
        var realStore = Prefs(root);
        Task.WaitAll(
            Task.Run(async () =>
            {
                for (int i = 0; i < 100; i++)
                {
                    var t = await realStore.LoadTextSizeAsync(CancellationToken.None);
                    if (t.Percent != 150) failures.Add($"text {t.Percent} ({t.Outcome})");
                }
            }),
            Task.Run(async () =>
            {
                for (int i = 0; i < 100; i++)
                {
                    var u = await realStore.LoadUnitsAsync(CancellationToken.None);
                    if (u.Units != DisplayPreferences.Imperial) failures.Add($"units {u.Units} ({u.Outcome})");
                }
            }),
            Task.Run(async () =>
            {
                for (int i = 0; i < 100; i++)
                {
                    var c = await realStore.LoadCombViewAsync(CancellationToken.None);
                    if (c.Density != 64 || !c.Visible) failures.Add($"comb {c.Density}/{c.Visible} ({c.Outcome})");
                }
            }),
            Task.Run(async () =>
            {
                for (int i = 0; i < 100; i++)
                {
                    var s = await realStore.LoadStudioLayoutAsync(CancellationToken.None);
                    if (s.SplitRatio != 0.55 || s.PromptLayout != DisplayPreferences.PromptLayoutDocked) failures.Add($"studio {s.SplitRatio}/{s.PromptLayout} ({s.Outcome})");
                }
            }));
        Equal(0, failures.Count);
    }

    private sealed class GatedReadStore(Func<Task<ReadResult>> onRead) : IProjectStore
    {
        public void Dispose() { }
        public Task<ReadResult> ReadAsync(string path, CancellationToken cancellation = default) => onRead();
        public Task<SaveResult> SaveAsync(string path, SaveRequest request, CancellationToken cancellation = default) =>
            Task.FromResult(new SaveResult("DOC-IO", null, false, false));
    }

    private static void StudioSidePaneWidthTests()
    {
        // Default 300 px is omitted so existing serialized bytes remain 100% unchanged.
        string defaultJson = Encoding.UTF8.GetString(DisplayPreferences.Serialize(100));
        Equal(false, defaultJson.Contains("studioSidePaneWidth", StringComparison.Ordinal));
        string explicitDefaultJson = Encoding.UTF8.GetString(DisplayPreferences.Serialize(100, studioSidePaneWidth: DisplayPreferences.DefaultStudioSidePaneWidth));
        Equal(defaultJson, explicitDefaultJson);

        var defaultParsed = DisplayPreferences.Parse(Encoding.UTF8.GetBytes(defaultJson));
        Equal(DisplayPreferences.DefaultStudioSidePaneWidth, defaultParsed.StudioSidePaneWidth);
        Equal(false, defaultParsed.NeverWrite);

        // Clamping helper bounds [220, 760] and defaults non-finite inputs to 300.
        Equal(DisplayPreferences.MinStudioSidePaneWidth, DisplayPreferences.ClampStudioSidePaneWidth(120.0));
        Equal(DisplayPreferences.MaxStudioSidePaneWidth, DisplayPreferences.ClampStudioSidePaneWidth(920.0));
        Equal(DisplayPreferences.DefaultStudioSidePaneWidth, DisplayPreferences.ClampStudioSidePaneWidth(double.NaN));
        Equal(DisplayPreferences.DefaultStudioSidePaneWidth, DisplayPreferences.ClampStudioSidePaneWidth(double.PositiveInfinity));
        Equal(440.0, DisplayPreferences.ClampStudioSidePaneWidth(440.0));

        // Out-of-range values throw on Serialize.
        foreach (double badWidth in new[] { 180.0, 820.0, double.NaN })
        {
            bool threw = false;
            try { DisplayPreferences.Serialize(100, studioSidePaneWidth: badWidth); }
            catch (ArgumentOutOfRangeException) { threw = true; }
            Equal(true, threw);
        }

        // Non-default width serializes and round-trips cleanly.
        byte[] customBytes = DisplayPreferences.Serialize(
            125,
            studioSplitRatio: 0.45,
            studioPromptLayout: DisplayPreferences.PromptLayoutDocked,
            studioSidePaneWidth: 440.0);
        string customJson = Encoding.UTF8.GetString(customBytes);
        Equal(true, customJson.Contains("\"studioSidePaneWidth\": 440", StringComparison.Ordinal));
        var customParsed = DisplayPreferences.Parse(customBytes);
        Equal(125, customParsed.TextSize);
        Equal(0.45, customParsed.StudioSplitRatio);
        Equal(DisplayPreferences.PromptLayoutDocked, customParsed.StudioPromptLayout);
        Equal(440.0, customParsed.StudioSidePaneWidth);
        Equal(false, customParsed.NeverWrite);

        // Value-class fault on studioSidePaneWidth defaults only that member while preserving sound siblings.
        var valueFault = DisplayPreferences.Parse(
            """{"format":"cfdw-display","version":1,"textSize":150,"studioSplitRatio":0.5,"studioSidePaneWidth":999}"""u8);
        Equal(150, valueFault.TextSize);
        Equal(0.5, valueFault.StudioSplitRatio);
        Equal(DisplayPreferences.DefaultStudioSidePaneWidth, valueFault.StudioSidePaneWidth);
        Equal(true, valueFault.NeverWrite);
        Equal("DISPLAY-SCHEMA", valueFault.Codes[0]);

        // PreferenceStore round-trip, preservation across 3-arg saves, clamping, and default omission.
        OrSessionOnly(() =>
        {
            string root = LayoutFileTests.Root();
            var absent = Wait(Prefs(root).LoadStudioLayoutAsync(CancellationToken.None));
            Equal("absent", absent.Outcome);
            Equal(DisplayPreferences.DefaultStudioSidePaneWidth, absent.SidePaneWidth);

            var store = Prefs(root);
            Wait(store.LoadStudioLayoutAsync(CancellationToken.None));
            Equal("saved", Wait(store.SaveStudioLayoutAsync(0.48, DisplayPreferences.PromptLayoutDocked, CancellationToken.None, sidePaneWidth: 460.0)).Outcome);

            var loaded = Wait(Prefs(root).LoadStudioLayoutAsync(CancellationToken.None));
            Equal("restored", loaded.Outcome);
            Equal(0.48, loaded.SplitRatio);
            Equal(DisplayPreferences.PromptLayoutDocked, loaded.PromptLayout);
            Equal(460.0, loaded.SidePaneWidth);

            // Calling 3-arg SaveStudioLayoutAsync (sidePaneWidth: null) preserves previously persisted side-pane width.
            var reopened = Prefs(root);
            Wait(reopened.LoadStudioLayoutAsync(CancellationToken.None));
            Equal("saved", Wait(reopened.SaveStudioLayoutAsync(0.42, DisplayPreferences.PromptLayoutInline, CancellationToken.None)).Outcome);
            var afterSplitOnly = Wait(Prefs(root).LoadStudioLayoutAsync(CancellationToken.None));
            Equal(0.42, afterSplitOnly.SplitRatio);
            Equal(460.0, afterSplitOnly.SidePaneWidth);

            // Clamping on save above MaxStudioSidePaneWidth.
            Equal("saved", Wait(reopened.SaveStudioLayoutAsync(0.42, DisplayPreferences.PromptLayoutInline, CancellationToken.None, sidePaneWidth: 980.0)).Outcome);
            Equal(DisplayPreferences.MaxStudioSidePaneWidth, Wait(Prefs(root).LoadStudioLayoutAsync(CancellationToken.None)).SidePaneWidth);

            // Resetting to default 300 omits studioSidePaneWidth from display.json.
            Equal("saved", Wait(reopened.SaveStudioLayoutAsync(DisplayPreferences.DefaultStudioSplitRatio, DisplayPreferences.PromptLayoutInline, CancellationToken.None, sidePaneWidth: DisplayPreferences.DefaultStudioSidePaneWidth)).Outcome);
            string diskJson = ViewText(root);
            Equal(false, diskJson.Contains("studioSidePaneWidth", StringComparison.Ordinal));
        });
    }

    private static void ViewParseValueClass()
    {
        var bad = DisplayPreferences.Parse("""{"format":"cfdw-display","version":1,"textSize":175,"units":"furlongs","combDensity":64}"""u8);
        Equal(100, bad.TextSize);
        Equal(DisplayPreferences.Metric, bad.Units);
        Equal(64, bad.CombDensity);
        Equal(true, bad.NeverWrite);
        Equal("DISPLAY-SCHEMA", bad.Codes[0]);
    }
}

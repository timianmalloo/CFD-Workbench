using System.Runtime.InteropServices;
using CfdWorkbench.Persistence;
using CfdWorkbench.Core;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

internal static class ProjectStoreTests
{
    internal static void Run()
    {
        // Windows runs its own cases first, then every portable case below.
        if (OperatingSystem.IsWindows()) WindowsProjectStoreTests.Run();
        else { Console.WriteLine("NOT ASSESSED native persistence primitives on this platform"); return; }
        foreach (var (name, action) in new[] { ("Open", "store.read"), ("Save", "store.save"),
            ("Clear", "store.clear"), ("ReadOrigin", "store.read-origin") })
            Check("Store_Operation_" + name, () =>
            {
                string root = Root(), path = Path.Combine(root, "operation.cfdw.json");
                try
                {
                    using var session = new AuthoringSession(); using var store = new ProjectStore(session);
                    Equal("OK", Save(store, path, new([1, 2, 3], null, Id())).Code);
                    var read = store.ReadAsync(path).GetAwaiter().GetResult();
                    _ = store.ClearUnfinishedSaveAsync(path).GetAwaiter().GetResult();
                    var events = session.ReadLocalEvents();
                    var rows = events.Where(row => row.Action == action).ToArray();
                    Equal(1, rows.Length);
                    Equal(action, rows[0].Operation);
                    Equal(true, rows[0].DurationMilliseconds >= 0);
                    Equal(true, rows[0].TraceId is not null);
                    if (action == "store.read-origin")
                    {
                        Equal(read.Origin.ToString(), rows[0].Outcome);
                        Equal(events.Single(row => row.Action == "store.read").TraceId, rows[0].TraceId);
                        Equal<int?>(null, rows[0].InputBytes); Equal<int?>(null, rows[0].OutputBytes);
                    }
                    Equal(false, System.Text.Json.JsonSerializer.Serialize(rows).Contains(root, StringComparison.Ordinal));
                }
                finally { Directory.Delete(root, true); }
            });
        Check("Store_CreateReadAndDefensiveImage", () =>
        {
            string path = Path.Combine(Root(), "project.cfdw"); byte[] image = [1, 2, 3];
            var request = new SaveRequest(image, null, Id()); image[0] = 9; request.Image[0] = 8;
            var store = new ProjectStore(); var saved = Save(store, path, request); Equal("OK", saved.Code);
            Equal(true, saved.PublicationKnown); Equal(true, saved.DurabilityConfirmed);
            var read = store.ReadAsync(path).GetAwaiter().GetResult(); Equal(true, read.Image.AsSpan().SequenceEqual(new byte[] { 1, 2, 3 }));
            read.Image[0] = 7; Equal((byte)1, read.Image[0]); Equal(saved.PublishedSha256, read.DiskSha256);
            Equal(1, Directory.GetFiles(Path.GetDirectoryName(path)!).Length);
        });
        Check("Store_CreateCollision_PreservesCompetingBytes", () =>
        {
            string path = Path.Combine(Root(), "project"); File.WriteAllBytes(path, [7, 8]);
            Equal("DOC-CONFLICT", Save(new(), path, new([1, 2], null, Id())).Code);
            Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(new byte[] { 7, 8 }));
        });
        Check("Store_Overwrite_ExactTokenAndHeldReader", () =>
        {
            string path = Path.Combine(Root(), "project"); File.WriteAllBytes(path, [7, 8]); var store = new ProjectStore();
            using var old = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            string hash = Identity.Sha256([7, 8]);
            Equal("DOC-CONFLICT", Save(store, path, new([1, 2], Identity.Sha256([0]), Id())).Code);
            var result = Save(store, path, new([1, 2], hash, Id())); Equal("OK", result.Code);
            Equal(7, old.ReadByte()); Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(new byte[] { 1, 2 }));
        });
        Check("Store_CancelBeforePublication_PreservesOriginal", () =>
        {
            string path = Path.Combine(Root(), "project"); File.WriteAllBytes(path, [7]);
            var result = new ProjectStore().SaveAsync(path, new([1], Identity.Sha256([7]), Id()), new(true)).GetAwaiter().GetResult();
            Equal("DOC-CANCELLED", result.Code); Equal(false, result.PublicationKnown); Equal((byte)7, File.ReadAllBytes(path)[0]);
        });
        Check("Store_FlushOccursAfterOwnedEntryCleanup", () =>
        {
            string root = Root(), path = Path.Combine(root, "project"); File.WriteAllBytes(path, [7]); bool observed = false;
            var store = new ProjectStore(new StoreHooks { OnStage = stage => { if (stage == StoreStage.BeforeDirectoryFlush) { observed = true; Equal(1, Directory.GetFiles(root).Length); } } });
            Equal("OK", Save(store, path, new([1], Identity.Sha256([7]), Id())).Code); Equal(true, observed);
        });
        Check("Store_EquivalentCaseAlias_CannotAcquireSecondWriterClaim", () =>
        {
            string root = Root(), path = Path.Combine(root, "project"), alias = Path.Combine(root, "PROJECT"); File.WriteAllBytes(path, [7]);
            Equal(true, File.Exists(alias));
            using var claimed = new ManualResetEventSlim(); using var release = new ManualResetEventSlim(); bool secondClaim = false;
            var first = new ProjectStore(new StoreHooks { OnStage = stage => { if (stage == StoreStage.ClaimCreated) { claimed.Set(); Equal(true, release.Wait(TimeSpan.FromSeconds(5))); } } });
            Task<SaveResult> pending = first.SaveAsync(path, new([1], Identity.Sha256([7]), Id()));
            try
            {
                Equal(true, claimed.Wait(TimeSpan.FromSeconds(5)));
                var second = new ProjectStore(new StoreHooks { OnStage = stage => { if (stage == StoreStage.ClaimCreated) secondClaim = true; } });
                var result = Save(second, alias, new([2], Identity.Sha256([7]), Id()));
                Equal(false, secondClaim); Equal("DOC-CONFLICT", result.Code);
            }
            finally { release.Set(); _ = pending.GetAwaiter().GetResult(); }
        });
        Check("Store_RealCompetingCreators_ExactlyOneCompleteImage", () =>
        {
            string path = Path.Combine(Root(), "project"); using var barrier = new Barrier(2);
            var hooks = new StoreHooks { OnStage = stage => { if (stage == StoreStage.BeforePublish) Equal(true, barrier.SignalAndWait(TimeSpan.FromSeconds(5))); } };
            Task<SaveResult> a = new ProjectStore(hooks).SaveAsync(path, new([1, 1], null, Id()));
            Task<SaveResult> b = new ProjectStore(hooks).SaveAsync(path, new([2, 2], null, Id()));
            Task.WaitAll(a, b); Equal(1, new[] { a.Result, b.Result }.Count(x => x.Code == "OK"));
            Equal(1, new[] { a.Result, b.Result }.Count(x => x.Code == "DOC-CONFLICT"));
            byte[] image = File.ReadAllBytes(path); Equal(2, image.Length); Equal(image[0], image[1]);
            Equal(1, Directory.GetFiles(Path.GetDirectoryName(path)!).Length);
        });
        Check("Store_CollidedTempAndClaim_AreNeverDeleted", () =>
        {
            string root = Root(), path = Path.Combine(root, "project"), operation = Id();
            string temp = Path.Combine(root, ProjectStore.TempName(operation)); File.WriteAllBytes(temp, [9]);
            Equal("DOC-CONFLICT", Save(new(), path, new([1], null, operation)).Code); Equal((byte)9, File.ReadAllBytes(temp)[0]); Equal(false, File.Exists(path));
            File.WriteAllBytes(path, [7]); string claim = Path.Combine(root, ProjectStore.ClaimName()); File.WriteAllBytes(claim, [8]);
            Equal("DOC-CONFLICT", Save(new(), path, new([1], Identity.Sha256([7]), Id())).Code);
            Equal((byte)8, File.ReadAllBytes(claim)[0]); Equal((byte)7, File.ReadAllBytes(path)[0]);
        });
        Check("Store_PartialWriteAndInjectedDiskFull_KeepOriginal", () =>
        {
            string path = Path.Combine(Root(), "project"); File.WriteAllBytes(path, [7]);
            var store = new ProjectStore(new StoreHooks { WriteFragment = 2, FailWriteAfter = 2 });
            Equal("DOC-DISK-FULL", Save(store, path, new([1, 2, 3, 4, 5], Identity.Sha256([7]), Id())).Code);
            Equal((byte)7, File.ReadAllBytes(path)[0]); Equal(1, Directory.GetFiles(Path.GetDirectoryName(path)!).Length);
            Equal("OK", Save(new(new StoreHooks { WriteFragment = 2 }), path, new([1, 2, 3, 4, 5], Identity.Sha256([7]), Id())).Code);
            Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(new byte[] { 1, 2, 3, 4, 5 }));
        });
        Check("Store_PrepublicationFaultStages_OldImageAndOwnedCleanup", () =>
        {
            foreach (StoreStage fault in new[] { StoreStage.ParentOpened, StoreStage.ClaimCreated, StoreStage.TempCreated, StoreStage.Writing, StoreStage.FileFlushed, StoreStage.BeforePublish })
            {
                string root = Root(), path = Path.Combine(root, "project"); File.WriteAllBytes(path, [7]);
                var store = new ProjectStore(new StoreHooks { OnStage = stage => { if (stage == fault) throw new IOException("private details"); } });
                var result = Save(store, path, new([1, 2], Identity.Sha256([7]), Id())); Equal("DOC-IO", result.Code);
                Equal(false, result.PublicationKnown); Equal((byte)7, File.ReadAllBytes(path)[0]); Equal(1, Directory.GetFiles(root).Length);
            }
        });
        Check("Store_PostpublicationFault_IsExplicitCompleteNewUncertainty", () =>
        {
            foreach (StoreStage fault in new[] { StoreStage.Published, StoreStage.BeforeDirectoryFlush })
            {
                string path = Path.Combine(Root(), "project"); File.WriteAllBytes(path, [7]);
                var store = new ProjectStore(new StoreHooks { OnStage = stage => { if (stage == fault) throw new IOException("private details"); } });
                var result = Save(store, path, new([1, 2], Identity.Sha256([7]), Id())); Equal("DOC-SAVE-UNCERTAIN", result.Code);
                Equal(true, result.PublicationKnown); Equal(false, result.DurabilityConfirmed);
                Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(new byte[] { 1, 2 }));
            }
        });
        Check("Store_CancellationAtPublication_ResolvesCompleteNew", () =>
        {
            string path = Path.Combine(Root(), "project"); using var cancellation = new CancellationTokenSource();
            var store = new ProjectStore(new StoreHooks { OnStage = stage => { if (stage == StoreStage.Published) cancellation.Cancel(); } });
            var result = store.SaveAsync(path, new([1, 2], null, Id()), cancellation.Token).GetAwaiter().GetResult();
            Equal("OK", result.Code); Equal(true, result.PublicationKnown); Equal(true, result.DurabilityConfirmed);
        });
        Check("Store_SaveReopenSession_UsesExactDiskToken", () =>
        {
            using var session = new AuthoringSession(); session.Open(FoilSourceTests.Example, Id(), true);
            string path = Path.Combine(Root(), "project.cfdw"); byte[] captured = session.SaveImage(); var store = new ProjectStore();
            var result = Save(store, path, new(captured, null, Id())); Equal("OK", result.Code); session.AcknowledgeSaved(captured);
            var read = store.ReadAsync(path).GetAwaiter().GetResult(); using var reopened = new AuthoringSession(); reopened.Reopen(read.Image);
            Equal(session.Snapshot().AcceptedId, reopened.Snapshot().AcceptedId); Equal(Identity.Sha256(captured), read.DiskSha256);
        });
        Check("Store_ActualIoTelemetry_IsSessionBoundAndRedacted", () =>
        {
            using var session = new AuthoringSession(); using var store = new ProjectStore(session);
            string path = Path.Combine(Root(), "PRIVATE-PATH-NAME");
            Equal("OK", Save(store, path, new([1, 2, 3], null, Id())).Code);
            _ = store.ReadAsync(path).GetAwaiter().GetResult();
            var events = session.ReadLocalEvents();
            var save = events.Single(item => item.Action == "store.save"); Equal("store.save", save.Operation);
            Equal(3, save.InputBytes); Equal(3, save.OutputBytes); Equal("OK", save.Outcome); Equal(true, save.DurationMilliseconds >= 0);
            Equal(true, save.TraceId is not null); Equal(null, save.Generation); Equal(null, save.Evaluator);
            Equal(true, events.Any(item => item.Operation == "store.read" && item.Action == "store.read" && item.OutputBytes == 3));
            Equal(false, System.Text.Json.JsonSerializer.Serialize(events).Contains("PRIVATE-PATH-NAME", StringComparison.Ordinal));
            session.Dispose(); Equal(0, store.ReadLocalEvents().Count);
        });
        Check("Store_ReservedAsciiNamespace_RejectsCaseAliases", () =>
        {
            string root = Root(); using var store = new ProjectStore();
            foreach (string name in new[] { ".cfd-writer.claim", ".CFD-WRITER.CLAIM", ".cFd-" + Id() + ".TMP" })
            { Equal("DOC-UNSUPPORTED-PERSISTENCE", Save(store, Path.Combine(root, name), new([1], null, Id())).Code); }
            Equal(0, Directory.GetFiles(root).Length);
        });
        Check("Store_DirectoryClaim_ContendsAcrossNamesAndParentAliases", () =>
        {
            string root = Root(), parent = Path.Combine(root, "Parent"); Directory.CreateDirectory(parent);
            string firstPath = Path.Combine(parent, "one"), secondPath = Path.Combine(root, "PARENT", "two"); File.WriteAllBytes(firstPath, [7]); File.WriteAllBytes(secondPath, [8]);
            using var claimed = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
            using var first = new ProjectStore(new StoreHooks { OnStage = stage => { if (stage == StoreStage.ClaimCreated) { claimed.Set(); Equal(true, release.Wait(TimeSpan.FromSeconds(5))); } } });
            var pending = first.SaveAsync(firstPath, new([1], Identity.Sha256([7]), Id()));
            try { Equal(true, claimed.Wait(TimeSpan.FromSeconds(5))); Equal("DOC-CONFLICT", Save(new(), secondPath, new([2], Identity.Sha256([8]), Id())).Code); }
            finally { release.Set(); Equal("OK", pending.GetAwaiter().GetResult().Code); }
            Equal((byte)8, File.ReadAllBytes(secondPath)[0]);
        });
        Check("Store_StandaloneRingBounded_CloseDiscards_RefusesNewIo", () =>
        {
            string path = Path.Combine(Root(), "project"); var store = new ProjectStore();
            for (int i = 0; i < 260; i++) Equal("DOC-CANCELLED", store.SaveAsync(path, new([1], null, Id()), new(true)).GetAwaiter().GetResult().Code);
            Equal(256, store.ReadLocalEvents().Count); Equal(true, store.ReadLocalEvents().All(e => e.Outcome == "DOC-CANCELLED" && e.PublicationKnown == false));
            store.Dispose(); Equal(0, store.ReadLocalEvents().Count); Equal("DOC-CLOSED", Save(store, path, new([1], null, Id())).Code);
            Refuses("DOC-CLOSED", () => store.ReadAsync(path).GetAwaiter().GetResult()); Equal(0, store.ReadLocalEvents().Count);
        });
        Check("Store_InjectedDispose_DoesNotCloseCallerSession", () =>
        {
            using var session = new AuthoringSession(); session.Open(FoilSourceTests.Example, Id(), true); var store = new ProjectStore(session);
            store.Dispose(); Equal(true, session.Snapshot().Source.Length > 0); Equal(true, session.ReadLocalEvents().Count > 0);
        });
        Check("Store_InFlightDispose_KeepsTruthfulPublication_NoOwnedEvents", () =>
        {
            string path = Path.Combine(Root(), "project"); using var reached = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
            var store = new ProjectStore(new StoreHooks { OnStage = stage => { if (stage == StoreStage.Published) { reached.Set(); Equal(true, release.Wait(TimeSpan.FromSeconds(5))); } } });
            var pending = store.SaveAsync(path, new([1, 2], null, Id()));
            try { Equal(true, reached.Wait(TimeSpan.FromSeconds(5))); store.Dispose(); }
            finally { release.Set(); }
            var result = pending.GetAwaiter().GetResult(); Equal("OK", result.Code); Equal(true, result.PublicationKnown); Equal(true, result.DurabilityConfirmed);
            Equal(0, store.ReadLocalEvents().Count); Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(new byte[] { 1, 2 }));
        });
        Check("Store_PublicationIoFailure_IsUncertainNotFalselyUnsaved", () =>
        {
            string path = Path.Combine(Root(), "project"); File.WriteAllBytes(path, [7]);
            using var store = new ProjectStore(new StoreHooks { PublicationError = 5 });
            var result = Save(store, path, new([1, 2], Identity.Sha256([7]), Id()));
            Equal("DOC-SAVE-UNCERTAIN", result.Code); Equal(false, result.PublicationKnown); Equal(false, result.DurabilityConfirmed);
            Equal((byte)7, File.ReadAllBytes(path)[0]);
        });
        Check("Store_ReadBack_DocumentBetweenOldAndNewCap_Opens", () =>
        {
            string path = Path.Combine(Root(), "mid"); byte[] mid = new byte[9_000_000]; mid[^1] = 7; // above Ruling 258's 8,000,000, below the cap
            File.WriteAllBytes(path, mid);
            using var store = new ProjectStore(); var read = store.ReadAsync(path).GetAwaiter().GetResult();
            Equal(mid.Length, read.Image.Length); Equal((byte)7, read.Image[^1]);
        });
        Check("Store_ReadCapAndRelativePaths_RefuseWithoutMutation", () =>
        {
            string root = Root(), path = Path.Combine(root, "large");
            using (var file = File.Create(path)) file.SetLength(NativeProject.MaxBytes + 1L);
            using var store = new ProjectStore(); Refuses("DOC-SIZE", () => store.ReadAsync(path).GetAwaiter().GetResult());
            Equal("DOC-UNSUPPORTED-PERSISTENCE", Save(store, "relative", new([1], null, Id())).Code);
            Equal("DOC-UNSUPPORTED-PERSISTENCE", Save(store, root + "/../project", new([1], null, Id())).Code);
        });
        // A3a STO (ADR-0011 §6): the first -1 → -2 save keeps the -1 bytes as <name>.v1.bak, flushed before the publish.
        Check("Backup_V1Bak_TodayReaderByteEqual", () =>
        {
            string root = Root(), path = Path.Combine(root, "wing.cfdw"), backup = Path.Combine(root, ProjectStore.BackupName("wing.cfdw"));
            using var session = RunSession();
            using var store = new ProjectStore(session);
            byte[] one = session.SaveImage();
            var created = Save(store, path, new(one, null, Id())); Equal("OK", created.Code); session.AcknowledgeSaved(one);
            Equal(false, File.Exists(backup));
            session.RecordRun(SampleRun(session, 2.0, 3));
            byte[] two = session.SaveImage(); Equal("cfdw-project-2", NativeProject.FormatOf(two));
            var upgraded = Save(store, path, new(two, created.PublishedSha256, Id())); Equal("OK", upgraded.Code);
            Equal(true, File.ReadAllBytes(backup).AsSpan().SequenceEqual(one));
            Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(two));
            Equal(true, store.ReadLocalEvents().Any(e => e.Action == "store.backup" && e.Outcome == "OK" && e.DurabilityConfirmed == true));
            // Today's reader opens the backup, and it round-trips byte for byte.
            using (var reader = new AuthoringSession()) { reader.Reopen(File.ReadAllBytes(backup)); Equal(true, reader.SaveImage().AsSpan().SequenceEqual(one)); }
            // -2 → -2 writes no backup; a -1 file whose backup already exists keeps that backup untouched.
            session.AcknowledgeSaved(two); session.RecordRun(SampleRun(session, 3.0, 3)); byte[] three = session.SaveImage();
            Equal("OK", Save(store, path, new(three, upgraded.PublishedSha256, Id())).Code);
            Equal(true, File.ReadAllBytes(backup).AsSpan().SequenceEqual(one));
            string other = Path.Combine(root, "other.cfdw"), otherBackup = Path.Combine(root, ProjectStore.BackupName("other.cfdw"));
            File.WriteAllBytes(other, one); File.WriteAllBytes(otherBackup, [9]);
            Equal("OK", Save(store, other, new(two, Identity.Sha256(one), Id())).Code);
            Equal(true, File.ReadAllBytes(otherBackup).AsSpan().SequenceEqual(new byte[] { 9 }));
            Equal(4, Directory.GetFiles(root).Length);
        });
        // SWP-1 T5 (Ruling 271 DR-SWP-1): runless queued sweep transitions -1 -> -2 and writes byte-equal .v1.bak.
        Check("Backup_V1Bak_RunlessSweep_FormatProject2", () =>
        {
            string root = Root(), path = Path.Combine(root, "sweep.cfdw.json"), backup = Path.Combine(root, ProjectStore.BackupName("sweep.cfdw.json"));
            using var session = RunSession();
            using var store = new ProjectStore(session);
            byte[] v1 = session.SaveImage(); Equal("cfdw-project-1", NativeProject.FormatOf(v1));
            var created = Save(store, path, new(v1, null, Id())); Equal("OK", created.Code); session.AcknowledgeSaved(v1);
            Equal(false, File.Exists(backup));
            var exp = SweepStoreTests.MakeCartesianExperiment(session, [5.144444444444445, 7.202222222222222, 9.26], [0.0, 2.0, 4.0, 6.0], queued: true);
            session.RecordExperiment(exp);
            byte[] v2 = session.SaveImage(); Equal("cfdw-project-2", NativeProject.FormatOf(v2));
            var upgraded = Save(store, path, new(v2, created.PublishedSha256, Id())); Equal("OK", upgraded.Code);
            Equal(true, File.Exists(backup));
            Equal(true, File.ReadAllBytes(backup).AsSpan().SequenceEqual(v1));
            Equal(true, File.ReadAllBytes(path).AsSpan().SequenceEqual(v2));
        });
        // FM-11: a run at the strip cap stays inside the document limit (NativeProject.MaxBytes), and one strip past the cap is refused. The cap is
        // the spec's 2,048 written as a literal, so raising RunRecord.MaxStrips turns this red.
        Check("Store_SizeAtStripCap_UnderDocLimit", () =>
        {
            using var session = RunSession();
            Refuses("DOC-RUN-STRIPS", () => session.RecordRun(SampleRun(session, 1.0, 2049)));
            session.RecordRun(SampleRun(session, 2.0, 2048));
            byte[] image = session.SaveImage();
            Console.WriteLine("STORE-SIZE 2048 strips " + image.Length + " bytes of " + NativeProject.MaxBytes);
            Equal(true, image.Length <= NativeProject.MaxBytes);
            string path = Path.Combine(Root(), "cap.cfdw");
            using var store = new ProjectStore();
            Equal("OK", Save(store, path, new(image, null, Id())).Code);
            using var reader = new AuthoringSession();
            reader.Reopen(store.ReadAsync(path).GetAwaiter().GetResult().Image);
            Equal(2048, reader.ReadRuns().Runs.Single().Run.Strips.Count);
        });
        // Ruling 258: a document of exactly NativeProject.MaxBytes saves and reopens byte for byte; one byte over is refused
        // with DOC-SIZE on save and on open and the file on disk keeps its bytes. The body reads the constant only.
        if (OperatingSystem.IsWindows()) Check("Store_DocumentAtCap_OpensAndSaves_OneByteOverRefusedIntact", DocumentAtCap);
        Check("Store_OldBuildFixtures_TodaysReaderOutcomesPinned", OldBuildFixturesThroughTodaysReader);
    }

    // Method: n full 2,048-strip runs (each a distinct operating point), then one last run with the largest strip count that
    // fits, and a free-text pad (the unavailable reason of its first strip, one byte per character) that lands the canonical
    // image on exactly MaxBytes. The pad is measured, never guessed: the image length is asserted before use.
    // The build reads the one constant (Ruling 263 rules 32,000,000).
    // Measurement only: CFD_MEASURE_CAP_BYTES builds a document below the cap (see DocumentAtCap).
    private static int RuledCap => int.TryParse(Environment.GetEnvironmentVariable("CFD_MEASURE_CAP_BYTES"), out int bytes) ? bytes : NativeProject.MaxBytes;
    internal static byte[] BuildAtCapImage(out int fullRuns, out int lastStrips, out int pad, out Func<int, AuthoringSession> withPad)
    {
        int cap = RuledCap;
        int Length(int runs, int strips, int padding)
        {
            using var probe = RunSession();
            for (int i = 0; i < runs; i++) probe.RecordRun(SampleRun(probe, 1.0 + i, 2048));
            if (strips > 0) probe.RecordRun(SampleRun(probe, 1.0 + runs, strips, true, padding));
            return probe.SaveImage().Length;
        }
        int empty = Length(0, 0, 0), one = Length(1, 0, 0), perFull = one - empty;
        int small = Length(0, 1, 0), twenty = Length(0, 21, 0), perStrip = (twenty - small) / 20;
        int runs = (cap - empty) / perFull; // full runs that fit with room left for the last, partial run
        int strips = Math.Min(2048, (cap - empty - runs * perFull) / perStrip - 3);
        int len0 = Length(runs, strips, 0);
        while (len0 > cap) { strips -= 3; len0 = Length(runs, strips, 0); }
        int slack = cap - len0;
        fullRuns = runs; lastStrips = strips; pad = slack;
        withPad = padding =>
        {
            var session = RunSession();
            try
            {
                for (int i = 0; i < runs; i++) session.RecordRun(SampleRun(session, 1.0 + i, 2048));
                session.RecordRun(SampleRun(session, 1.0 + runs, strips, true, padding));
                return session;
            }
            catch { session.Dispose(); throw; }
        };
        using var built = withPad(slack);
        return built.SaveImage();
    }

    private static void DocumentAtCap()
    {
        Equal(32_000_000, NativeProject.MaxBytes); // Ruling 263: the one number, pinned here once as a literal
        byte[] image = BuildAtCapImage(out int fullRuns, out int lastStrips, out int pad, out var withPad);
        Equal(RuledCap, image.Length);
        if (Environment.GetEnvironmentVariable("CFD_MEASURE_CAP_WRITE") is { } measureFile) File.WriteAllBytes(measureFile, image);
        if (RuledCap != NativeProject.MaxBytes) { Console.WriteLine($"STORE-CAP-DOC bytes={image.Length} (measurement size, below the cap: the at-cap steps are not run)"); return; }
        Console.WriteLine($"STORE-CAP-DOC bytes={image.Length} fullRuns={fullRuns} lastRunStrips={lastStrips} pad={pad}");
        // One free-text byte more is refused at the session's size preflight, and the session keeps its image.
        Refuses("DOC-SIZE", () => withPad(pad + 1).Dispose());
        string root = Root(), path = Path.Combine(root, "cap.cfdw");
        using var store = new ProjectStore();
        var saved = Save(store, path, new(image, null, Id())); Equal("OK", saved.Code);
        var read = store.ReadAsync(path).GetAwaiter().GetResult();
        Equal(true, read.Image.AsSpan().SequenceEqual(image)); Equal(saved.PublishedSha256, read.DiskSha256);
        using (var reader = new AuthoringSession()) { reader.Reopen(read.Image); Equal(true, reader.SaveImage().AsSpan().SequenceEqual(image)); }
        string before = Identity.Sha256(File.ReadAllBytes(path));
        byte[] overImage = [.. image, (byte)'\n'];
        Equal(NativeProject.MaxBytes + 1, overImage.Length);
        Refuses("DOC-SIZE", () => _ = new SaveRequest(overImage, before, Id()));
        Refuses("DOC-SIZE", () => NativeProject.Read(overImage));
        string overPath = Path.Combine(root, "over.cfdw"); File.WriteAllBytes(overPath, overImage);
        Refuses("DOC-SIZE", () => store.ReadAsync(overPath).GetAwaiter().GetResult());
        Equal(before, Identity.Sha256(File.ReadAllBytes(path))); Equal(NativeProject.MaxBytes, (int)new FileInfo(path).Length);
        Equal(true, File.ReadAllBytes(overPath).AsSpan().SequenceEqual(overImage));
        Equal(2, Directory.GetFiles(root).Length);
    }

    // Every committed old-build project fixture through today's native reader (A3a STO, Data & Persistence condition C2):
    // RespectRequiredConstructorParameters now applies to every -1 document, so each must open or refuse exactly as pinned.
    // A new fixture without a pin fails here, so it cannot slip past the reader unread.
    // Pinned 2026-10-04; identical with RespectRequiredConstructorParameters off (the pre-STO reader). e1/e2 are the
    // per-surface open row of m12c case (e): an Unsupported revision is refused at reopen admission (m12c receipt).
    private static readonly Dictionary<string, string> OldBuildFixtureOutcomes = new(StringComparer.Ordinal)
    {
        ["a3a-old-build/one-run.cfdw.json"] = "OPEN cfdw-project-2",
        ["fr359-old-build/studio-with-wing.cfdw.json"] = "OPEN cfdw-project-2",
        ["m12b-old-build/span-drag-nudge-only.cfdw.json"] = "OPEN cfdw-project-1",
        ["m12c-old-build/fixtures/c1-section-receipt.cfdw.json"] = "OPEN cfdw-project-1",
        ["m12c-old-build/fixtures/c2-section-receipt-row.cfdw.json"] = "OPEN cfdw-project-1",
        ["m12c-old-build/fixtures/d0-section-recovery-no-row.cfdw.json"] = "OPEN cfdw-project-1",
        ["m12c-old-build/fixtures/d1-section-recovery.cfdw.json"] = "OPEN cfdw-project-1",
        ["m12c-old-build/fixtures/d2-section-recovery-row.cfdw.json"] = "OPEN cfdw-project-1",
        ["m12c-old-build/fixtures/e1-open-per-surface.cfdw.json"] = "DSL-NOT-ASSESSED",
        ["m12c-old-build/fixtures/e2-open-per-surface-row.cfdw.json"] = "DSL-NOT-ASSESSED",
        ["swp-old-build/one-sweep.cfdw.json"] = "OPEN cfdw-project-2",
        ["xpa-old-build/mixed-spacing.cfdw.json"] = "OPEN cfdw-project-1",
    };

    private static void OldBuildFixturesThroughTodaysReader()
    {
        string proof = Path.Combine(PlacementTests.RepoRoot(), "docs", "proof");
        var fixtures = Directory.EnumerateFiles(proof, "*.cfdw.json", SearchOption.AllDirectories)
            .Where(path => Path.GetRelativePath(proof, path).Split(Path.DirectorySeparatorChar)[0].EndsWith("-old-build", StringComparison.Ordinal))
            .OrderBy(path => path, StringComparer.Ordinal).ToArray();
        var observed = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in fixtures)
        {
            string name = Path.GetRelativePath(proof, path).Replace(Path.DirectorySeparatorChar, '/');
            byte[] image = File.ReadAllBytes(path);
            using var reader = new AuthoringSession();
            try { reader.Reopen(image); observed[name] = "OPEN " + NativeProject.FormatOf(image); }
            catch (ContractError error) { observed[name] = error.Code; }
            Console.WriteLine("OLD-BUILD-FIXTURE " + name + " " + observed[name]);
        }
        Equal(true, fixtures.Length > 0);
        Equal(string.Join("; ", OldBuildFixtureOutcomes.OrderBy(item => item.Key, StringComparer.Ordinal).Select(item => item.Key + " " + item.Value)),
              string.Join("; ", observed.Select(item => item.Key + " " + item.Value)));
    }

    // Readiness tier (design area3-analysis.md §18.6): never spawned by run-tests.sh.
    internal static void RunReadiness()
    {
        // FM-11 / STRIDE DoS: 10⁵ strips is far past the document limit; the size preflight and the reader refuse it.
        Check("Store_HundredThousandStrips_RefusedDocSize", () =>
        {
            using var session = RunSession();
            var run = SampleRun(session, 2.0, 100_000, seal: false);
            var envelope = session.Envelope() with { Format = RunRecord.Format(1), Analysis = new AnalysisRecords([run], [], []) };
            Refuses("DOC-SIZE", () => NativeProject.Preflight(envelope, NativeProject.MaxBytes));
            byte[] image = NativeProject.Encode(envelope);
            Console.WriteLine("STORE-SIZE 100000 strips " + image.Length + " bytes");
            Refuses("DOC-SIZE", () => NativeProject.Read(image));
            Refuses("DOC-RUN-STRIPS", () => session.RecordRun(run));
            if (!OperatingSystem.IsWindows()) return;
            string path = Path.Combine(Root(), "huge.cfdw"); File.WriteAllBytes(path, image);
            using var store = new ProjectStore(); Refuses("DOC-SIZE", () => store.ReadAsync(path).GetAwaiter().GetResult());
        });
    }

    private static AuthoringSession RunSession()
    {
        var session = new AuthoringSession(); session.Open(FoilSource.NewDefault(), Id(), true); return session;
    }

    // A run row on the session's accepted revision with full-precision strip values (the document-size worst case).
    private static AnalysisRun SampleRun(AuthoringSession session, double alphaDeg, int strips, bool seal = true, int pad = 0)
    {
        var snapshot = session.Snapshot();
        var profiles = FoilSource.Parse(snapshot.Source).Authored().Assignments.Select(a => a.ProfileIdentity).ToArray();
        var inputs = new RunInputs(snapshot.AcceptedId, snapshot.SurfaceHash, profiles, "cfdw-cv/2", "rule-a/1");
        var settings = new RunSettings(64, 4, "cosine", "uniform", 20, "freestream", 1e-9, "cfdw.vlm-strip/1", null, [2, 4], "smooth", 0.3);
        var water = new WaterRecord(15, 35.16504, 1026.021, 1.18831e-6, 1705.1, "ITTC 7.5-02-01-03 Rev 03", new string('a', 64));
        var op = new OperatingPoint(10, 101325, null, "frame-origin", alphaDeg, null);
        var method = new RunMethod("cfdw.vlm-strip", "1.0.0", 1);
        string settingsHash = RunRecord.SettingsHash(settings);
        var unavailable = new StripValue(null, "no polar method installed");
        var rows = Enumerable.Range(0, strips).Select(j => new StripLoad(j, Math.Sin(j + 0.1), Math.Cos(j + 0.2), Math.PI / (j + 3),
            Math.Sqrt(j + 2.0), -Math.Sin(j + 0.3) / 7, Math.Cos(j + 0.4) / 9, 421_337.123456789 + j, Math.Tanh(j + 0.5), unavailable,
            unavailable, -Math.Sin(j + 0.6), Math.Cos(j + 0.7) / 3, 41.987654321012345 + j, Math.Sin(j + 0.8) / 11, -Math.Cos(j + 0.9) / 13,
            Math.Sin(j + 1.1) / 17, -Math.Exp(-j - 1.3))).ToArray();
        // The pad is spread over the first strips, 2,000 characters each, so no line nears the 4 kB line cap.
        for (int row = 0, left = pad; left > 0; row++, left -= 2000)
            rows[row] = rows[row] with { CdNcrit2 = new StripValue(null, "no polar method installed" + new string('x', Math.Min(left, 2000))) };
        var run = new AnalysisRun(Id(), RunRecord.Key(inputs, water, op, method, settingsHash), new string('0', 64), new RunOutcome.Completed(),
            "vlm-strip", method, settings, settingsHash, inputs, water, op, new RunReference(0.12, 1.0, 0.12, "frame-origin", "body"), 0.01,
            rows, 123.456789, new RunPlatform("osx", "arm64", "10.0"), new RunDiagnostics(1.2345678901234567e-13, 42.123456789012345));
        return seal ? run with { ContentHash = RunRecord.ContentHash(run) } : run;
    }

    private static string Id() => Guid.NewGuid().ToString("D");
    private static string Root()
    {
        return TestTemp.NewDirectory("store-");
    }
    private static SaveResult Save(ProjectStore store, string path, SaveRequest request) => store.SaveAsync(path, request).GetAwaiter().GetResult();
}

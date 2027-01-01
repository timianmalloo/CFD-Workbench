using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Threading;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// The local app record (FR-006, docs/design/local-app-record.md). A crash, a kill and two writers are real child processes: the failure
/// probe of <see cref="SelfLaunchTests"/> with <see cref="AppRecord.FolderVariable"/> set to a scratch folder.
/// </summary>
internal static class AppRecordTests
{
    private const string Hold = "=hold", OnDispatcher = "=dispatcher", Task_ = "=unobserved", Many = "=many", Cost = "=cost", Fault = "=fault";
    private const string Watch = "=watch", Held = "=held", ReadOnly = "=readonly";
    private const int ManyLines = 300;

    // A check that hangs is a red, not a wait: a writer that never returns once held a run for 12 hours. The limit is under
    // the harness's own 120 s for a child process, so that the check is named.
    private static readonly TimeSpan CheckLimit = TimeSpan.FromSeconds(60);

    private static void Check(string name, Action body) => DesktopChecks.Check(name, () =>
    {
        var run = Task.Factory.StartNew(body, TaskCreationOptions.LongRunning);
        if (Task.WaitAny([run], CheckLimit) < 0)
            throw new TimeoutException($"hung: not done within {CheckLimit.TotalSeconds:0} s; its thread cannot be stopped and still runs");
        run.GetAwaiter().GetResult();
    });

    internal static void Run()
    {
        Check("AppRecord_PlantedCrash_LeavesOneLineWithTypeAndFrames", PlantedCrash);
        Check("AppRecord_CrashOfTheProductEntry_LeavesOneLine", ProductCrash);
        Check("AppRecord_DispatcherCrash_LeavesOneLineOnTheUiThread", DispatcherCrash);
        Check("AppRecord_UnobservedTask_LeavesALineAndTheAppEndsNormally", UnobservedTask);
        Check("AppRecord_KilledApp_IsSaidOnceAtTheNextStart", KilledApp);
        Check("AppRecord_TwoProcesses_LoseNoLine", TwoProcesses);
        Check("AppRecord_Cap_KeepsTwoSmallFilesAndTheNewestLine", Cap);
        Check("AppRecord_LockedOlderFile_KeepsTheBudgetWithTwoWriters", LockedOlderFile);
        Check("AppRecord_LargeBatchAndForeignFiles_KeepTheBudget", LargeBatch);
        Check("AppRecord_FailingAnywhere_LeavesTheAppAsWithoutIt", FailingAnywhere);
        Check("AppRecord_SwitchThatCannotBeRead_WritesNothing", UnreadableSwitch);
        Check("AppRecord_SessionThatCannotBeJudged_IsNotCalledLost", UnknownSession);
        Check("AppRecord_ProductCodes_AreThoseOfTheSource", () => CodesOfTheSource());
        Check("AppRecord_CleanEndThatCannotBeWritten_IsUnknownNotLost", UnwrittenEnd);
        Check("AppRecord_LiveSessionsStart_IsWrittenAgainAfterRotation", StartAfterRotation);
        Check("AppRecord_NamesMadeAtRunTime_AreNotKept", RunTimeNames);
        Check("AppRecord_OffFile_StopsTheWriting", Off);
        Check("AppRecord_TextValues_AreCodesOnly", CodesOnly);
        Check("AppRecord_AFoilNameAsCodeOrLastEvent_IsNotKept", FoilNameIsNotKept);
        Check("AppRecord_ReviewAndSmokeStarts_KeepNone", ReviewKeepsNone);
    }

    // ---- the child's side ----

    /// <summary>The parent named a folder for the record; without one the older probes stay as they were.</summary>
    internal static bool IsProbe => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(AppRecord.FolderVariable));

    /// <summary>The child's whole life, through the same entry as the product's Main. It never returns.</summary>
    internal static void Probe(string mode)
    {
        string[] parts = mode.Split(':');
        var fault = parts[0] == Fault ? FaultAt(parts[1], parts[2]) : null;
        AppRecording.Run(Environment.GetEnvironmentVariable, record => Act(parts[^1], record, fault), fault);
        Environment.Exit(0);
    }

    /// <summary>Makes the record fail, stall for five seconds or stand still, at one boundary, each time it gets there. The queue holds for the first line, so that the
    /// record starts and its later callers meet the fault.</summary>
    private static Action<string> FaultAt(string at, string how)
    {
        int seen = 0;
        return name =>
        {
            if (name != at || (at == "queue" && Interlocked.Increment(ref seen) == 1)) return;
            Console.WriteLine("REACHED " + at);
            Console.Out.Flush();
            if (how == "stand") Thread.Sleep(Timeout.Infinite);
            if (how == "stall") { Thread.Sleep(5_000); return; }
            throw new OutOfMemoryException("planted at " + at);
        };
    }

    private static void Act(string mode, AppRecord? record, Action<string>? boundary)
    {
        if (mode == Watch)
        {
            AppBuilder.Configure<App>().UsePlatformDetect().AfterSetup(_ => AppRecording.WatchDispatcher(record, boundary)).SetupWithoutStarting();
            return;
        }
        if (mode == "end") { Thread.Sleep(200); return; }
        if (mode == "crash") { Thread.Sleep(200); throw new InvalidOperationException("the app's own"); }
        if (mode == "task") { AbandonFailedTask(); Collect(); return; }
        if (record is null) throw new InvalidOperationException("the probe has no record");
        if (mode == Hold)
        {
            record.Flush();
            Console.WriteLine("HOLDING");
            Thread.Sleep(Timeout.Infinite);
        }
        if (mode == OnDispatcher)
        {
            AppBuilder.Configure<App>().UsePlatformDetect().AfterSetup(_ => AppRecording.WatchDispatcher(record)).SetupWithoutStarting();
            Dispatcher.UIThread.Post(() => throw new InvalidOperationException("dispatcher"));
            Dispatcher.UIThread.MainLoop(CancellationToken.None);
        }
        if (mode is Held or ReadOnly)
        {
            record.Flush();
            string file = Path.Combine(Environment.GetEnvironmentVariable(AppRecord.FolderVariable)!, AppRecord.FileName);
            // A second window that holds the file, or a file that cannot be written, at the moment of a clean end.
            FileStream? other = mode == Held ? new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read) : null;
            if (mode == ReadOnly) File.SetAttributes(file, FileAttributes.ReadOnly);
            record.Dispose();
            GC.KeepAlive(other);
            Environment.Exit(0);
        }
        if (mode == Task_)
        {
            AbandonFailedTask();
            Collect();
            record.Dispose();
            Environment.Exit(0);
        }
        if (mode == Many)
        {
            // Both writers wait for each other and then write in turns, or a late start on a loaded machine shares nothing.
            string folder = Environment.GetEnvironmentVariable(AppRecord.FolderVariable)!;
            File.WriteAllText(Path.Combine(folder, "ready-" + Environment.ProcessId), "");
            if (!SpinWait.SpinUntil(() => Directory.GetFiles(folder, "ready-*").Length == 2, 30_000)) throw new TimeoutException("one writer");
            for (int i = 0; i < ManyLines; i++)
            {
                record.Write(new AppRecordLine { Event = "probe.many" });
                if (i % 5 != 4) continue;
                record.Flush();
                Thread.Sleep(1);
            }
            record.Dispose();
            Environment.Exit(0);
        }
        if (mode == Cost) MeasureCost(record);
        throw new InvalidOperationException(mode);
    }

    private static void Collect()
    {
        for (int i = 0; i < 50; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); Thread.Sleep(10); }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AbandonFailedTask()
    {
        var task = Task.Run(() => throw new NotSupportedException("nobody reads this"));
        ((IAsyncResult)task).AsyncWaitHandle.WaitOne();
    }

    /// <summary>
    /// What the UI thread pays in slice 1, for docs/proof/local-app-record/measure.py: starting a record, queueing a line, ending it.
    /// Lines are paced so that the background task writes beside them, as in the app.
    /// </summary>
    private static void MeasureCost(AppRecord record)
    {
        record.Dispose();
        string folder = Environment.GetEnvironmentVariable(AppRecord.FolderVariable)!;
        double[] starts = new double[30], ends = new double[30];
        for (int i = 0; i < starts.Length; i++)
        {
            long at = Stopwatch.GetTimestamp();
            var one = new AppRecord(folder);
            starts[i] = Stopwatch.GetElapsedTime(at).TotalMicroseconds;
            Thread.Sleep(30);
            at = Stopwatch.GetTimestamp();
            one.Dispose();
            ends[i] = Stopwatch.GetElapsedTime(at).TotalMicroseconds;
        }
        using var busy = new AppRecord(folder);
        double[] writes = new double[5000];
        for (int i = 0; i < writes.Length; i++)
        {
            long at = Stopwatch.GetTimestamp();
            busy.Write(new AppRecordLine { Event = "probe.cost", Code = "DOC-EMPTY" });
            writes[i] = Stopwatch.GetElapsedTime(at).TotalMicroseconds;
            if (i % 10 == 9) Thread.Sleep(1);
            if (i % 250 == 249) Thread.Sleep(1100);
        }
        foreach (var (name, values) in new[] { ("start", starts), ("write", writes), ("end", ends) })
        {
            Array.Sort(values);
            Console.WriteLine(FormattableString.Invariant(
                $"MEASURE app_record {name} n={values.Length} p50_us={values[values.Length / 2]:0.0} p95_us={values[(int)(values.Length * .95)]:0.0} max_us={values[^1]:0.0}"));
        }
        busy.Dispose();
        Environment.Exit(0);
    }

    // ---- the checks ----

    private static void PlantedCrash()
    {
        string folder = NewFolder(), marker = "CFDW PRIVATE " + Guid.NewGuid().ToString("N");
        Equal(StartupFailure.ExitCode, RunChild(Child("=" + marker, folder)), "exit code");
        var lines = Read(folder);
        var crash = Single(lines, "app.crash");
        Equal("System.InvalidOperationException", crash.ExceptionType, "type");
        Equal("ui", crash.Thread, "thread");
        Equal(App.AppVersion, Single(lines, "session.start").AppVersion, "the version of the product");
        True(crash.Frames is { Count: > 0 } && crash.Frames.Any(frame => frame.Contains("+IL_", StringComparison.Ordinal)), "frames: " + string.Join(" | ", crash.Frames ?? []));
        True(crash.Frames!.All(frame => frame != AppRecord.Unlisted), "every frame passes the code pattern: " + string.Join(" | ", crash.Frames!));
        Single(lines, "session.start");
        True(lines.All(line => line.Event != "session.end"), "a crash is the end");
        foreach (string file in Directory.GetFiles(folder))
            True(!File.ReadAllText(file).Contains(marker, StringComparison.Ordinal), "the message is not in " + Path.GetFileName(file));
    }

    // The product's own Main: a review selector it refuses is an unhandled exception before any window.
    private static void ProductCrash()
    {
        string folder = NewFolder();
        var info = new ProcessStartInfo("dotnet") { UseShellExecute = false };
        info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "CfdWorkbench.Desktop.dll"));
        info.Environment["CFDW_REVIEW_MODE"] = "2";
        info.Environment[AppRecord.FolderVariable] = folder;
        Equal(StartupFailure.ExitCode, RunChild(info), "exit code");
        var crash = Single(Read(folder), "app.crash");
        Equal("System.ArgumentException", crash.ExceptionType, "type");
        True(crash.Frames!.Any(frame => frame.StartsWith("CfdWorkbench.Desktop.NativeReviewOptions.Parse+IL_", StringComparison.Ordinal)),
            "the frame names the method: " + string.Join(" | ", crash.Frames!));
        True(!File.ReadAllText(Path.Combine(folder, AppRecord.FileName)).Contains("must be 1", StringComparison.Ordinal), "the message is not kept");
    }

    private static void DispatcherCrash()
    {
        string folder = NewFolder();
        Equal(StartupFailure.ExitCode, RunChild(Child(OnDispatcher, folder)), "exit code");
        var crash = Single(Read(folder), "app.crash");
        Equal("System.InvalidOperationException", crash.ExceptionType, "type");
        Equal("ui", crash.Thread, "thread");
    }

    private static void UnobservedTask()
    {
        string folder = NewFolder();
        Equal(0, RunChild(Child(Task_, folder)), "exit code");
        var lines = Read(folder);
        Equal("System.NotSupportedException", Single(lines, "task.unobserved").ExceptionType, "type");
        var end = Single(lines, "session.end");
        Equal(2L, end.Written, "written");
        Equal(0L, end.Dropped, "dropped");
        Equal(0L, end.Failed, "failed");
    }

    private static void KilledApp()
    {
        string folder = NewFolder();
        var info = Child(Hold, folder);
        info.RedirectStandardOutput = true;
        using var child = Process.Start(info)!;
        try
        {
            string? said;
            do said = child.StandardOutput.ReadLine(); while (said is not null and not "HOLDING");
            Equal("HOLDING", said, "the child holds");
            using (var beside = new AppRecord(folder)) beside.Flush();
            True(Read(folder).All(line => line.Event != "session.lost"), "a session that runs is not lost");
        }
        finally { child.Kill(entireProcessTree: true); child.WaitForExit(); }
        using (var next = new AppRecord(folder)) next.Flush();
        using (var later = new AppRecord(folder)) later.Flush();
        var lines = Read(folder);
        string killed = lines.First(line => line.Event == "session.start").Session!;
        Equal(killed, Single(lines, "session.lost").LostSession, "the lost session");
    }

    private static void TwoProcesses()
    {
        string folder = NewFolder();
        using var first = Process.Start(Child(Many, folder))!;
        using var second = Process.Start(Child(Many, folder))!;
        foreach (var child in new[] { first, second })
        {
            True(child.WaitForExit(60_000), "the writer ended");
            Equal(0, child.ExitCode, "exit code");
        }
        var lines = Read(folder);
        foreach (var session in lines.GroupBy(line => line.Session))
            Equal(ManyLines, session.Count(line => line.Event == "probe.many"), "lines of one writer");
        Equal(2, lines.Select(line => line.Session).Distinct().Count(), "writers");
        var ends = lines.Where(line => line.Event == "session.end").ToArray();
        Equal(2, ends.Length, "ends");
        True(ends.All(end => end is { Dropped: 0, Failed: 0 }), "nothing dropped or failed");
        // The two must have written in turns, or the check proves nothing about sharing.
        True(lines.Zip(lines.Skip(1)).Count(pair => pair.First.Session != pair.Second.Session) > 2, "the writers overlapped");
    }

    private static void Cap()
    {
        string folder = NewFolder();
        const int cap = 4096;
        using (var record = new AppRecord(folder, null, cap))
            for (int i = 0; i < 200; i++) { record.Write(new AppRecordLine { Event = "probe.cap" }); record.Flush(); }
        var files = new DirectoryInfo(folder).GetFiles();
        Equal(2, files.Length, "files");
        True(files.All(file => file.Length is > 0 and <= cap), "each at most the cap: " + string.Join(", ", files.Select(file => file.Length)));
        var end = JsonSerializer.Deserialize<AppRecordLine>(File.ReadLines(Path.Combine(folder, AppRecord.FileName)).Last(), Json)!;
        Equal("session.end", end.Event, "the newest line");
        Equal(201L, end.Written, "written");
    }

    /// <summary>One budget over both files: each at most the cap.</summary>
    private static void WithinBudget(string folder, long cap, string when)
    {
        var files = new DirectoryInfo(folder).GetFiles("app-record*");
        True(files.All(file => file.Length <= cap) && files.Length <= 2, $"{when}: {string.Join(", ", files.Select(file => file.Name + " " + file.Length))}, each at most {cap}");
    }

    private static void LockedOlderFile()
    {
        string folder = NewFolder(), older = Path.Combine(folder, AppRecord.PreviousFileName);
        const int cap = 4096;
        void Fill(AppRecord record, int lines)
        {
            for (int i = 0; i < lines; i++) { record.Write(new AppRecordLine { Event = "probe.cap" }); record.Flush(); }
        }
        using var first = new AppRecord(folder, null, cap);
        using var second = new AppRecord(folder, null, cap);
        Fill(first, 60);
        True(File.Exists(older), "there is an older file to lock");
        // A program that lets nobody read the older file, and one that only refuses its replacement, as a scanner does.
        foreach (var share in new[] { FileShare.None, FileShare.Read })
        {
            byte[] kept = File.ReadAllBytes(older);
            using (new FileStream(older, FileMode.Open, FileAccess.Read, share))
            {
                Task.WaitAll(Task.Run(() => Fill(first, 150)), Task.Run(() => Fill(second, 150)));
                WithinBudget(folder, cap, "while the older file is held, sharing " + share);
                // One at a time too: the next write empties a file over the cap, so a look at the end would not see it.
                for (int i = 0; i < 40; i++)
                {
                    Fill(first, 1);
                    WithinBudget(folder, cap, "line by line while the older file is held, sharing " + share);
                }
            }
            True(File.ReadAllBytes(older).SequenceEqual(kept), "the held file is as it was, sharing " + share);
        }
        Task.WaitAll(Task.Run(() => Fill(first, 150)), Task.Run(() => Fill(second, 150)));
        WithinBudget(folder, cap, "after the lock");
        first.Dispose();
        var end = JsonSerializer.Deserialize<AppRecordLine>(File.ReadLines(Path.Combine(folder, AppRecord.FileName)).Last(), Json)!;
        Equal("session.end", end.Event, "the writing goes on after the lock");
        True(end.Failed > 0, "the lines that were not written are counted");
    }

    private static void LargeBatch()
    {
        const int cap = 4096;
        string folder = NewFolder();
        using (var record = new AppRecord(folder, null, cap))
        {
            for (int i = 0; i < 400; i++) record.Write(new AppRecordLine { Event = "probe.batch" });
            record.Flush();
            WithinBudget(folder, cap, "after one batch of 400 lines");
            True(Read(folder).Any(line => line.Event == "probe.batch"), "the batch is written, in parts");
        }
        WithinBudget(folder, cap, "at the end");
        foreach (string name in new[] { AppRecord.FileName, AppRecord.PreviousFileName })
        {
            folder = NewFolder();
            File.WriteAllText(Path.Combine(folder, name), string.Concat(Enumerable.Repeat("{}\n", 5 * cap)));
            using (var record = new AppRecord(folder, null, cap)) record.Flush();
            WithinBudget(folder, cap, "after opening beside a large " + name);
            Equal("session.start,session.end", string.Join(",", Read(folder).Select(line => line.Event)), "the lines are written");
        }
    }

    // The property: with the record failing at any point, the exit code and the words on stderr are those of the app without a record,
    // and a record that stalls or stands holds the app's end for its half second and no more.
    private static void FailingAnywhere()
    {
        (int Exit, string Error, string Output, TimeSpan After) Of(string mode, bool record)
        {
            var info = record ? Child(mode, NewFolder()) : SelfLaunch.StartInfo(SelfLaunchTests.FailureProbe);
            info.RedirectStandardError = info.RedirectStandardOutput = true;
            using var child = Process.Start(info)!;
            var error = child.StandardError.ReadToEndAsync();
            var output = new System.Text.StringBuilder();
            long reached = 0;
            child.OutputDataReceived += (_, e) =>
            {
                if (e.Data is null) return;
                output.AppendLine(e.Data);
                if (reached == 0 && e.Data.StartsWith("REACHED ", StringComparison.Ordinal)) reached = Stopwatch.GetTimestamp();
            };
            child.BeginOutputReadLine();
            if (!child.WaitForExit(30_000)) { child.Kill(entireProcessTree: true); throw new TimeoutException(mode + " did not exit"); }
            child.WaitForExit();   // the output has drained
            var after = reached == 0 ? TimeSpan.Zero : Stopwatch.GetElapsedTime(reached);
            return (child.ExitCode, error.Result, output.ToString(), after);
        }
        var without = Of("", record: false);
        Equal(StartupFailure.ExitCode, without.Exit, "a crash without a record");
        var watching = Of(Watch, record: true);
        Equal(0, watching.Exit, "a start that watches the dispatcher");
        string[] everywhere = ["create", "loop", "thread", "switch", "folder", "open", "append"];
        var cases = everywhere.SelectMany(at => new[] { (at, "throw", "end"), (at, "throw", "crash") })
            .Concat([("queue", "throw", "task"), ("describe", "throw", "task"), ("describe", "throw", "crash"), ("event", "throw", "crash"),
                ("close", "throw", "end"), ("watch", "throw", Watch)])
            .Concat([("folder", "stand", "end"), ("folder", "stand", "crash"), ("describe", "stand", "crash")])
            .Concat([("event", "stall", "crash"), ("thread", "stall", "crash"), ("thread", "stall", "end"), ("describe", "stall", "crash")]).ToArray();
        var wrong = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = 4 }, one =>
        {
            var (at, how, act) = one;
            var with = Of($"{Fault}:{at}:{how}:{act}", record: true);
            int exit = act == "crash" ? without.Exit : 0;
            string error = act == "crash" ? without.Error : act == Watch ? watching.Error : "";
            if (with.Exit != exit || with.Error != error) wrong.Add($"{at}/{how}/{act}: exit {with.Exit}, expected {exit}; stderr {with.Error.Trim().Split('\n')[0]}");
            else if (!with.Output.Contains("REACHED " + at, StringComparison.Ordinal)) wrong.Add($"{at}/{how}/{act}: the fault was not reached");
            else if (how != "throw" && with.After > TimeSpan.FromSeconds(3.5)) wrong.Add($"{at}/{how}/{act}: the app's end took {with.After.TotalSeconds:0.0} s");
        });
        True(wrong.IsEmpty, string.Join(" | ", wrong.Order(StringComparer.Ordinal)));
    }

    private static void UnwrittenEnd()
    {
        foreach (string mode in new[] { Held, ReadOnly })
        {
            string folder = NewFolder(), file = Path.Combine(folder, AppRecord.FileName);
            Equal(0, RunChild(Child(mode, folder)), "exit code");
            File.SetAttributes(file, FileAttributes.Normal);
            True(Read(folder).All(line => line.Event != "session.end"), mode + ": the end was not written, or the check proves nothing");
            using (var next = new AppRecord(folder)) next.Flush();
            var lines = Read(folder);
            Equal(lines[0].Session, Single(lines, "session.unknown").LostSession, mode + ": the session");
            True(lines.All(line => line.Event != "session.lost"), mode + ": a clean end is not a loss");
        }
    }

    private static void StartAfterRotation()
    {
        string folder = NewFolder();
        const int cap = 4096;
        using var quiet = new AppRecord(folder, null, cap);
        quiet.Flush();
        using var busy = new AppRecord(folder, null, cap);
        for (int i = 0; i < 300; i++) { busy.Write(new AppRecordLine { Event = "probe.cap" }); busy.Flush(); }
        var held = new[] { AppRecord.PreviousFileName, AppRecord.FileName }
            .SelectMany(name => File.ReadAllLines(Path.Combine(folder, name))).Select(text => JsonSerializer.Deserialize<AppRecordLine>(text, Json)!);
        True(held.Any(line => line.Event == "session.start" && line.Session == quiet.Session), "the live session's start is still in the record");
        WithinBudget(folder, cap, "with the start written again");

        // Start lines that something else put in the old file: only one of this record's own shape is copied.
        folder = NewFolder();
        string Start(char session, string rest) => "{\"v\":1,\"atUtc\":\"2026-12-31T00:00:00+00:00\",\"session\":\"" + new string(session, 32) +
            "\",\"seq\":1,\"event\":\"session.start\"" + rest + "}\n";
        using (var record = new AppRecord(folder, null, cap))
        {
            record.Flush();
            File.WriteAllText(Path.Combine(folder, AppRecord.PreviousFileName), Start('a', ",\"appVersion\":\"Alice\"") +
                Start('b', ",\"frames\":[\"Wing.Alice+IL_0000\"]") + Start('c', ",\"appVersion\":\"0.1.0\""));
            for (int i = 0; i < 40; i++) { record.Write(new AppRecordLine { Event = "probe.cap" }); record.Flush(); }
        }
        string all = File.ReadAllText(Path.Combine(folder, AppRecord.PreviousFileName)) + File.ReadAllText(Path.Combine(folder, AppRecord.FileName));
        True(all.Contains(new string('c', 32), StringComparison.Ordinal), "a start line of the record's shape is copied");
        True(!all.Contains("Alice", StringComparison.Ordinal), "a foreign name is not copied");
        Equal(2L, Single(Read(folder), "session.end").Dropped, "the lines that were not copied are counted");
    }

    private static void UnreadableSwitch()
    {
        string folder = NewFolder();
        using (var record = new AppRecord(folder, null, AppRecord.MaxBytes, at => { if (at == "switch") throw new UnauthorizedAccessException(); }))
        { record.Flush(); record.Crash(new InvalidOperationException()); }
        Equal(0, Directory.GetFileSystemEntries(folder).Length, "files in the folder");
    }

    private static void UnknownSession()
    {
        string folder = NewFolder(), noStart = new('a', 32), nothing = new('b', 32), gone = new('c', 32), unmarked = new('d', 32);
        string Start(string session, string rest) => "{\"v\":1,\"atUtc\":\"2026-12-31T00:00:00+00:00\",\"session\":\"" + session + "\",\"seq\":1,\"event\":\"session.start\"" + rest + "}\n";
        string dead = ",\"processId\":" + int.MaxValue + ",\"processStartUtc\":\"2026-12-31T00:00:00+00:00\"";
        File.WriteAllText(Path.Combine(folder, AppRecord.FileName),
            Start(noStart, ",\"processId\":" + Environment.ProcessId) + Start(nothing, "") + Start(gone, dead) + Start(unmarked, dead));
        File.WriteAllText(Path.Combine(folder, AppRecord.MarkerPrefix + gone), "");
        using (var record = new AppRecord(folder)) record.Flush();
        var lines = Read(folder);
        Equal(gone, Single(lines, "session.lost").LostSession, "the session that is known to be gone");
        Equal(unmarked, Single(lines, "session.unknown").LostSession, "the session with no marker");
        Equal(0, Directory.GetFiles(folder, AppRecord.MarkerPrefix + "*").Length, "no marker is left");
    }

    // A code that is not in the list would be written as unlisted, so the list is held to the source, both ways.
    private static void CodesOfTheSource([CallerFilePath] string self = "")
    {
        string src = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, "..", "..", "src"));
        var texts = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                !Path.GetFileName(file).StartsWith("AppRecord", StringComparison.Ordinal))
            .Select(File.ReadAllText).ToArray();
        var thrown = new System.Text.RegularExpressions.Regex("""(?:new ContractError\(\s*|Guard\.Require\([^;]*?,\s*)"([A-Z0-9]+)-[^"]*"\s*[,)]""");
        var families = texts.SelectMany(text => thrown.Matches(text).Select(match => match.Groups[1].Value)).ToHashSet(StringComparer.Ordinal);
        var shape = new System.Text.RegularExpressions.Regex("\"([A-Z0-9]+(?:-[A-Z0-9]+)+)\"");
        var codes = texts.SelectMany(text => shape.Matches(text).Select(match => match.Groups[1].Value))
            .Where(code => code.Length <= 48 && families.Contains(code.Split('-')[0])).ToHashSet(StringComparer.Ordinal);
        True(codes.Count > 400, $"the scan finds the codes: {codes.Count}");
        Equal("", string.Join(", ", codes.Except(AppRecord.ProductCodes).Order(StringComparer.Ordinal)), "codes to add to AppRecordCodes.cs");
        Equal("", string.Join(", ", AppRecord.ProductCodes.Except(codes).Order(StringComparer.Ordinal)), "codes that the source no longer has");
    }

    // Names of compiled code are fixed by the build. Only code made at run time could carry a person's words, so it has no name here.
    private static void RunTimeNames()
    {
        const string foil = "Orca";
        var module = System.Reflection.Emit.AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(foil), System.Reflection.Emit.AssemblyBuilderAccess.Run).DefineDynamicModule(foil);
        var type = module.DefineType(foil + "Error", TypeAttributes.Public, typeof(Exception));
        type.DefineDefaultConstructor(MethodAttributes.Public);
        var error = type.CreateType();
        var thrower = new System.Reflection.Emit.DynamicMethod(foil + "Method", typeof(void), Type.EmptyTypes);
        var il = thrower.GetILGenerator();
        il.Emit(System.Reflection.Emit.OpCodes.Newobj, error.GetConstructor(Type.EmptyTypes)!);
        il.Emit(System.Reflection.Emit.OpCodes.Throw);
        string folder = NewFolder();
        using (var record = new AppRecord(folder))
            try { thrower.CreateDelegate<Action>()(); }
            catch (Exception caught) { record.Crash(caught); }
        var crash = Single(Read(folder), "app.crash");
        Equal(AppRecord.Unlisted, crash.ExceptionType, "the type");
        True(crash.Frames!.Any(frame => frame.StartsWith(AppRecord.Unlisted + "+IL_", StringComparison.Ordinal)), "the frame: " + string.Join(" | ", crash.Frames!));
        True(!File.ReadAllText(Path.Combine(folder, AppRecord.FileName)).Contains(foil, StringComparison.Ordinal), "the name is not in the record");

        // A compiled type of neither the product, .NET nor the UI toolkit, and text that a caller hands in as a type or a frame.
        folder = NewFolder();
        using (var record = new AppRecord(folder))
        {
            record.Write(new AppRecordLine { Event = "probe.names", ExceptionType = "Wing.Alice", CauseType = "Orca", Frames = ["Wing.Alice+IL_0000"] });
            record.Crash(new Xunit.Sdk.XunitException("x"));
        }
        var written = Single(Read(folder), "probe.names");
        Equal("unlisted unlisted unlisted", $"{written.ExceptionType} {written.CauseType} {written.Frames![0]}", "a caller's names");
        Equal(AppRecord.Unlisted, Single(Read(folder), "app.crash").ExceptionType, "a type of another assembly");

        // An assembly that takes a name of the product's, and did not come from the product's files.
        var built = new System.Reflection.Emit.PersistedAssemblyBuilder(new AssemblyName("CfdWorkbench.Alice"), typeof(object).Assembly);
        var alice = built.DefineDynamicModule("CfdWorkbench.Alice").DefineType("CfdWorkbench.Alice.AliceError", TypeAttributes.Public, typeof(Exception));
        alice.DefineDefaultConstructor(MethodAttributes.Public);
        alice.CreateType();
        using var bytes = new MemoryStream();
        built.Save(bytes);
        folder = NewFolder();
        using (var record = new AppRecord(folder))
            record.Crash(Activator.CreateInstance(Assembly.Load(bytes.ToArray()).GetType("CfdWorkbench.Alice.AliceError", throwOnError: true)!));
        Equal(AppRecord.Unlisted, Single(Read(folder), "app.crash").ExceptionType, "a type that only takes the product's name");
    }

    private static void Off()
    {
        string folder = NewFolder();
        File.WriteAllText(Path.Combine(folder, AppRecord.OffFileName), "");
        using (var record = new AppRecord(folder)) { record.Flush(); record.Crash(new InvalidOperationException()); }
        Equal(1, Directory.GetFileSystemEntries(folder).Length, "only the switch is in the folder");

        File.Delete(Path.Combine(folder, AppRecord.OffFileName));
        using (var record = new AppRecord(folder))
        {
            record.Flush();
            File.WriteAllText(Path.Combine(folder, AppRecord.OffFileName), "");
            record.Write(new AppRecordLine { Event = "probe.after" });
            record.Flush();
        }
        Equal("session.start", string.Join(",", Read(folder).Select(line => line.Event)), "no line after the switch");
    }

    // Every text property, by reflection, so that a property added later cannot skip the rule.
    private static void CodesOnly()
    {
        const string text = @"my brief D:\Work\someone\wing.foil";
        string folder = NewFolder();
        var line = new AppRecordLine { Event = text, Frames = [text] };
        var properties = typeof(AppRecordLine).GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(p => p.PropertyType == typeof(string)).ToArray();
        foreach (var property in properties) property.SetValue(line, text);
        using (var record = new AppRecord(folder)) { record.Write(line); record.Flush(); }
        string written = File.ReadAllText(Path.Combine(folder, AppRecord.FileName));
        True(!written.Contains("brief", StringComparison.Ordinal) && !written.Contains("someone", StringComparison.Ordinal), "no text value got through: " + written);
        // The session is stamped by the record, so it is the one text property that is not the planted text.
        Equal(properties.Length - 1 + 1, written.Split(AppRecord.Unlisted).Length - 1, "each text property and the frame became the mark");
        var known = typeof(AppRecordLine).GetProperties().Where(p => p.PropertyType != typeof(string)).Select(p => Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType)
            .Where(type => type != typeof(int) && type != typeof(long) && type != typeof(DateTimeOffset) && type != typeof(IReadOnlyList<string>));
        True(!known.Any(), "every other property is a number, a time or the frames");
    }

    // One plain word passes the general pattern, and a ContractError takes any string as its code.
    private static void FoilNameIsNotKept()
    {
        const string foil = "Moustache";
        AppRecordLine Crash(string code, Func<string?> lastEvent)
        {
            string folder = NewFolder();
            using (var record = new AppRecord(folder, lastEvent)) record.Crash(new CfdWorkbench.Core.ContractError(code));
            True(!File.ReadAllText(Path.Combine(folder, AppRecord.FileName)).Contains(foil, StringComparison.OrdinalIgnoreCase), "the foil's name is not in the record");
            return Single(Read(folder), "app.crash");
        }
        Equal(AppRecord.Unlisted, Crash(foil, () => null).Code, "a name as the code");
        Equal(AppRecord.Unlisted, Crash(foil.ToUpperInvariant(), () => null).Code, "a name in capitals as the code");
        foreach (string name in new[] { "BELL-200", "Orca.foil", "ORCA.FOIL", "bell-200", "WING-ALICE", "DOC-ORCA" })
            Equal(AppRecord.Unlisted, Crash(name, () => null).Code, name + " as the code");
        Equal(AppRecord.Unlisted, Crash("DOC-" + new string('A', 45), () => null).Code, "a code of 49 characters");
        foreach (string name in new[] { foil, "BELL-200", "Orca.foil", "orca.foil" })
            Equal(AppRecord.Unlisted, Crash("DOC-EMPTY", () => name).LastEvent, name + " as the last event");
        var real = Crash("DOC-EMPTY", () => "gesture.end");
        Equal("DOC-EMPTY gesture.end", real.Code + " " + real.LastEvent, "a real code and event are kept");
        Equal("ASSISTANT-HTTP-429", Crash("ASSISTANT-HTTP-429", () => null).Code, "the one code with a number");
        var broken = Crash("DOC-EMPTY", () => throw new InvalidOperationException(foil));
        Equal("DOC-EMPTY ", broken.Code + " " + broken.LastEvent, "a reader that fails does not cost the line");
    }

    private static void ReviewKeepsNone()
    {
        Equal(null, AppRecord.ProductFolder(name => name == "CFDW_REVIEW_MODE" ? "1" : null), "review");
        Equal(null, AppRecord.ProductFolder(name => name == "CFDW_STARTUP_SMOKE" ? "1" : null), "smoke");
        Equal("named", AppRecord.ProductFolder(name => name == AppRecord.FolderVariable ? "named" : "1"), "a named folder");
        True(AppRecord.ProductFolder(_ => null)!.EndsWith(Path.Combine("CFD Workbench", "app-record"), StringComparison.Ordinal), "the app's own folder");
    }

    // ---- helpers ----

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static string NewFolder() => TestTemp.NewDirectory("cfdw-app-record-");

    private static ProcessStartInfo Child(string mode, string folder)
    {
        var info = SelfLaunch.StartInfo(SelfLaunchTests.FailureProbe + mode);
        info.Environment[AppRecord.FolderVariable] = folder;
        return info;
    }

    private static int RunChild(ProcessStartInfo info)
    {
        using var child = Process.Start(info)!;
        if (child.WaitForExit(60_000)) return child.ExitCode;
        child.Kill(entireProcessTree: true);
        throw new TimeoutException(string.Join(' ', info.ArgumentList) + " did not exit within 60 s");
    }

    private static List<AppRecordLine> Read(string folder)
    {
        string path = Path.Combine(folder, AppRecord.FileName);
        True(File.Exists(path), "the record exists");
        return File.ReadAllLines(path).Select(text => JsonSerializer.Deserialize<AppRecordLine>(text, Json)!).ToList();
    }

    private static AppRecordLine Single(List<AppRecordLine> lines, string name)
    {
        var found = lines.Where(line => line.Event == name).ToArray();
        return found.Length == 1 ? found[0] : throw new InvalidOperationException($"{found.Length} lines of {name}, expected 1, in: {string.Join(",", lines.Select(line => line.Event))}");
    }

    private static void True(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    private static void Equal<T>(T expected, T actual, string what) =>
        True(EqualityComparer<T>.Default.Equals(expected, actual), $"{what}: expected {expected}, got {actual}");
}

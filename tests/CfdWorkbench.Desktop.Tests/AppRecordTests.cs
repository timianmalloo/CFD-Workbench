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
    private const string Hold = "=hold", OnDispatcher = "=dispatcher", Task_ = "=unobserved", Many = "=many", Cost = "=cost";
    private const int ManyLines = 300;

    internal static void Run()
    {
        DesktopChecks.Check("AppRecord_PlantedCrash_LeavesOneLineWithTypeAndFrames", PlantedCrash);
        DesktopChecks.Check("AppRecord_CrashOfTheProductEntry_LeavesOneLine", ProductCrash);
        DesktopChecks.Check("AppRecord_DispatcherCrash_LeavesOneLineOnTheUiThread", DispatcherCrash);
        DesktopChecks.Check("AppRecord_UnobservedTask_LeavesALineAndTheAppEndsNormally", UnobservedTask);
        DesktopChecks.Check("AppRecord_KilledApp_IsSaidOnceAtTheNextStart", KilledApp);
        DesktopChecks.Check("AppRecord_TwoProcesses_LoseNoLine", TwoProcesses);
        DesktopChecks.Check("AppRecord_Cap_KeepsTwoSmallFilesAndTheNewestLine", Cap);
        DesktopChecks.Check("AppRecord_OffFile_StopsTheWriting", Off);
        DesktopChecks.Check("AppRecord_TextValues_AreCodesOnly", CodesOnly);
        DesktopChecks.Check("AppRecord_ReviewAndSmokeStarts_KeepNone", ReviewKeepsNone);
    }

    // ---- the child's side ----

    /// <summary>The probe child's record; null when the parent named no folder, so the older probes stay as they were.</summary>
    internal static AppRecord? ProbeRecord() =>
        string.IsNullOrEmpty(Environment.GetEnvironmentVariable(AppRecord.FolderVariable)) ? null : AppRecording.Start(Environment.GetEnvironmentVariable);

    /// <summary>What the child does before it throws; a mode that ends normally exits here.</summary>
    internal static void Probe(string argument, AppRecord record)
    {
        string mode = argument[SelfLaunchTests.FailureProbe.Length..];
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
        if (mode == Task_)
        {
            AbandonFailedTask();
            for (int i = 0; i < 50; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); Thread.Sleep(10); }
            record.Dispose();
            Environment.Exit(0);
        }
        if (mode == Many)
        {
            for (int i = 0; i < ManyLines; i++)
            {
                record.Write(new AppRecordLine { Event = "probe.many" });
                if (i % 5 == 4) record.Flush();
            }
            record.Dispose();
            Environment.Exit(0);
        }
        if (mode == Cost) MeasureCost(record);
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
            var one = new AppRecord(folder, "0.1.0");
            starts[i] = Stopwatch.GetElapsedTime(at).TotalMicroseconds;
            Thread.Sleep(30);
            at = Stopwatch.GetTimestamp();
            one.Dispose();
            ends[i] = Stopwatch.GetElapsedTime(at).TotalMicroseconds;
        }
        using var busy = new AppRecord(folder, "0.1.0");
        double[] writes = new double[5000];
        for (int i = 0; i < writes.Length; i++)
        {
            long at = Stopwatch.GetTimestamp();
            busy.Write(new AppRecordLine { Event = "probe.cost", Code = "OK" });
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
        True(crash.Frames is { Count: > 0 } && crash.Frames.Any(frame => frame.Contains("+IL_", StringComparison.Ordinal)), "frames: " + string.Join(" | ", crash.Frames ?? []));
        True(crash.Frames!.All(frame => frame != AppRecord.NotACode), "every frame passes the code pattern: " + string.Join(" | ", crash.Frames!));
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
            using (var beside = new AppRecord(folder, "0.1.0")) beside.Flush();
            True(Read(folder).All(line => line.Event != "session.lost"), "a session that runs is not lost");
        }
        finally { child.Kill(entireProcessTree: true); child.WaitForExit(); }
        using (var next = new AppRecord(folder, "0.1.0")) next.Flush();
        using (var later = new AppRecord(folder, "0.1.0")) later.Flush();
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
        using (var record = new AppRecord(folder, "0.1.0", maxBytes: cap))
            for (int i = 0; i < 200; i++) { record.Write(new AppRecordLine { Event = "probe.cap" }); record.Flush(); }
        var files = new DirectoryInfo(folder).GetFiles();
        Equal(2, files.Length, "files");
        True(files.All(file => file.Length is > 0 and <= cap), "each at most the cap: " + string.Join(", ", files.Select(file => file.Length)));
        var end = JsonSerializer.Deserialize<AppRecordLine>(File.ReadLines(Path.Combine(folder, AppRecord.FileName)).Last(), Json)!;
        Equal("session.end", end.Event, "the newest line");
        Equal(201L, end.Written, "written");
    }

    private static void Off()
    {
        string folder = NewFolder();
        File.WriteAllText(Path.Combine(folder, AppRecord.OffFileName), "");
        using (var record = new AppRecord(folder, "0.1.0")) { record.Flush(); record.Crash(new InvalidOperationException()); }
        Equal(1, Directory.GetFileSystemEntries(folder).Length, "only the switch is in the folder");

        File.Delete(Path.Combine(folder, AppRecord.OffFileName));
        using (var record = new AppRecord(folder, "0.1.0"))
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
        using (var record = new AppRecord(folder, "0.1.0")) { record.Write(line); record.Flush(); }
        string written = File.ReadAllText(Path.Combine(folder, AppRecord.FileName));
        True(!written.Contains("brief", StringComparison.Ordinal) && !written.Contains("someone", StringComparison.Ordinal), "no text value got through: " + written);
        // The session is stamped by the record, so it is the one text property that is not the planted text.
        Equal(properties.Length - 1 + 1, written.Split(AppRecord.NotACode).Length - 1, "each text property and the frame became the mark");
        var known = typeof(AppRecordLine).GetProperties().Where(p => p.PropertyType != typeof(string)).Select(p => Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType)
            .Where(type => type != typeof(int) && type != typeof(long) && type != typeof(DateTimeOffset) && type != typeof(IReadOnlyList<string>));
        True(!known.Any(), "every other property is a number, a time or the frames");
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

using Avalonia.Controls;
using Avalonia.Threading;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Wave 6 Track T4 Desktop persistence checks wired under <c>--wave6-ux</c>:
/// verifies clean native <c>.cfdw</c> saves, <see cref="RecentList"/> acceptance and persistence,
/// <c>"project"/"save"</c> audit log recording without dirtying the saved document, and full
/// <see cref="StudioSessionRecord"/> (<c>Turns</c>, <c>Decisions</c>, <c>AuditEntries</c>) round-trips
/// across both <c>.cfdw</c> and legacy <c>.cfdw.json</c>.
/// </summary>
public static class Wave6CfdwPersistenceTests
{
    public static void Run()
    {
        DesktopChecks.Check(
            "Wave6T4_Desktop_SaveCfdw_CleanExtension_RecentList_AuditLog_CleanIsDirty",
            CheckSaveCfdwRecentAuditAndCleanIsDirty);
        DesktopChecks.Check(
            "Wave6T4_Desktop_OpenAsync_RoundTrips_CfdwAndLegacyCfdwJson_WithStudioTurnsDecisionsAndAuditEntries",
            CheckRoundTripStudioSessionAcrossCfdwAndLegacyJson);
    }

    private static void CheckSaveCfdwRecentAuditAndCleanIsDirty()
    {
        string workDir = TestTemp.NewDirectory("wave6-t4-desktop-save-");
        string prefsDir = Path.Combine(workDir, "prefs");
        string auditLogPath = Path.Combine(workDir, "desktop-audit.jsonl");
        string cfdwPath = Path.Combine(workDir, "wing.cfdw");
        string legacyPath = Path.Combine(workDir, "wing.cfdw.json");
        string plainJsonPath = Path.Combine(workDir, "wing.json");
        string? prevAuditEnv = Environment.GetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable);

        try
        {
            Environment.SetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable, auditLogPath);

            // 1. Save native .cfdw via WorkbenchController.SaveAsync: clean extension, IsDirty == false, audit recorded.
            using var controller = new WorkbenchController();
            DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open example", TimeSpan.FromSeconds(15));
            controller.ApplySpan("930");
            if (!controller.IsDirty)
                throw new InvalidOperationException("Editing span must mark the document IsDirty before save.");

            var saveResult = PumpResult(controller.SaveAsync(cfdwPath), "save wing.cfdw", TimeSpan.FromSeconds(15));
            if (saveResult.Code != "OK" || !saveResult.DurabilityConfirmed)
                throw new InvalidOperationException($"SaveAsync(wing.cfdw) failed: {saveResult}");
            if (!File.Exists(cfdwPath))
                throw new InvalidOperationException($"Expected saved file at '{cfdwPath}'.");
            if (File.Exists(cfdwPath + ".json"))
                throw new InvalidOperationException($"Native .cfdw save must not create '{cfdwPath}.json'.");
            if (!string.Equals(controller.NativePath, cfdwPath, StringComparison.Ordinal))
                throw new InvalidOperationException($"Controller.NativePath expected '{cfdwPath}', got '{controller.NativePath}'.");
            if (controller.IsDirty)
                throw new InvalidOperationException("Controller.IsDirty must be false immediately after SaveAsync (project/save audit must not dirty document).");

            var saveAudits = controller.AuditLog.Query(new WorkbenchAuditQuery(
                Area: "project",
                Action: "save",
                Outcome: "saved"));
            if (saveAudits.Count == 0 || !saveAudits.Any(e => StudioRecords.JoinChunks(e.SummaryLines).Contains("wing.cfdw", StringComparison.Ordinal)))
                throw new InvalidOperationException($"Expected 'project'/'save' audit entry for wing.cfdw in '{auditLogPath}', found {saveAudits.Count}.");

            // 2. Plain .json save is refused with DOC-TYPE.
            bool refusedPlainJson = false;
            try
            {
                _ = PumpResult(controller.SaveAsync(plainJsonPath), "save plain.json", TimeSpan.FromSeconds(5));
            }
            catch (ContractError err) when (err.Code == "DOC-TYPE")
            {
                refusedPlainJson = true;
            }
            catch (AggregateException agg) when (agg.InnerException is ContractError err && err.Code == "DOC-TYPE")
            {
                refusedPlainJson = true;
            }
            if (!refusedPlainJson || File.Exists(plainJsonPath))
                throw new InvalidOperationException("SaveAsync must refuse plain .json with DOC-TYPE and write nothing.");

            // 3. RecentList accepts .cfdw & .cfdw.json, rejects plain .json, and updates via PreferenceStore + ShellHost.
            if (!RecentList.Accepts(cfdwPath) || !RecentList.Accepts(legacyPath) || RecentList.Accepts(plainJsonPath))
                throw new InvalidOperationException("RecentList.Accepts failed for .cfdw / .cfdw.json / plain .json.");

            var prefs = new PreferenceStore(prefsDir, () => new ProjectStore());
            var prefSave = PumpResult(prefs.UpdateRecentAsync(new RecentOp.Add(cfdwPath), CancellationToken.None), "add recent", TimeSpan.FromSeconds(10));
            if (prefSave.Outcome != "saved")
                throw new InvalidOperationException($"PreferenceStore.UpdateRecentAsync failed: {prefSave.Outcome}");

            var loadedRecent = PumpResult(prefs.LoadRecentAsync(CancellationToken.None), "load recent", TimeSpan.FromSeconds(10));
            if (!loadedRecent.Entries.Any(e => string.Equals(e.Path, cfdwPath, StringComparison.Ordinal)))
                throw new InvalidOperationException("PreferenceStore did not persist wing.cfdw in RecentList.");

            using var hostController = new WorkbenchController();
            var host = new ShellHost(hostController, prefs);
            IReadOnlyList<RecentEntry>? seenRecent = null;
            host.RecentLoaded += entries => seenRecent = entries;
            var window = new Window { Content = host, Width = 1024, Height = 700 };
            try
            {
                window.Show();
                Settle(window);
                DesktopChecks.PumpToCompletion(host.OpenFileAsync(cfdwPath), "shell open wing.cfdw", TimeSpan.FromSeconds(15));
                // The list is published after the open has ended: wait for it, with a bound (red twice on 2026-12-30).
                for (var since = System.Diagnostics.Stopwatch.StartNew(); since.Elapsed < TimeSpan.FromSeconds(10) && seenRecent?.Any(e => string.Equals(e.Path, cfdwPath, StringComparison.Ordinal)) != true; Thread.Sleep(10))
                    Settle(window);
                Settle(window);
                if (seenRecent is null || !seenRecent.Any(e => string.Equals(e.Path, cfdwPath, StringComparison.Ordinal)))
                    throw new InvalidOperationException("ShellHost did not publish wing.cfdw through RecentLoaded.");
                if (hostController.IsDirty)
                    throw new InvalidOperationException("Reopened wing.cfdw must start clean (IsDirty == false).");
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable, prevAuditEnv);
            if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
        }
    }

    private static void CheckRoundTripStudioSessionAcrossCfdwAndLegacyJson()
    {
        string workDir = TestTemp.NewDirectory("wave6-t4-desktop-roundtrip-");
        string auditLogPath = Path.Combine(workDir, "roundtrip-audit.jsonl");
        string cfdwPath = Path.Combine(workDir, "studio-roundtrip.cfdw");
        string legacyPath = Path.Combine(workDir, "studio-roundtrip.cfdw.json");
        string? prevAuditEnv = Environment.GetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable);

        // Build synthetic sensitive strings at runtime so source-tree PII/secret guards stay clean.
        string fakeSecret = string.Concat("sk-", "roundtrip-secret9876543210abcd");
        string fakeUserPath = Path.Combine("C:" + Path.DirectorySeparatorChar, "Users", "sample-desktop", "draft.cfdw");

        try
        {
            Environment.SetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable, auditLogPath);

            string expectedSessionId;
            using (var writer = new WorkbenchController())
            {
                DesktopChecks.PumpToCompletion(writer.OpenExampleAsync(), "open example", TimeSpan.FromSeconds(15));
                var snap = writer.ActiveSession.Snapshot();
                expectedSessionId = Guid.NewGuid().ToString("D");

                var turn1 = StudioRecords.CreateTurn("user", "Design a 90 kg surf wing", acceptedId: snap.AcceptedId, surfaceHash: snap.SurfaceHash);
                var turn2 = StudioRecords.CreateTurn("assistant", "Proposed surf-balanced-02 with 11.8% root t/c", acceptedId: snap.AcceptedId, surfaceHash: snap.SurfaceHash);
                var initialStudio = StudioRecords.FinalizeSession(new StudioSessionRecord(
                    SessionId: expectedSessionId,
                    Title: "Wave 6 Round-Trip Session",
                    CreatedUtc: DateTimeOffset.UtcNow,
                    FoilReqs: [],
                    SimReqs: [],
                    Turns: [turn1, turn2],
                    ProofFacts: [],
                    ContentHash: ""));
                writer.ActiveSession.RecordStudioSession(initialStudio);

                var decision = StudioRecords.CreateDecision(
                    decisionKind: "council",
                    outcome: "completed",
                    prompt: "Evaluate 90 kg surf foil tradeoffs",
                    rationale: "Selected balanced candidate after washout repair.",
                    selectedCandidateSlug: "surf-balanced-02",
                    selectedArchetype: "surf-allround",
                    acceptedId: snap.AcceptedId,
                    surfaceHash: snap.SurfaceHash,
                    feasibleCount: 2,
                    evaluatedCount: 3,
                    participatingProviders: ["Anthropic", "OpenAiCompatible"],
                    standingVetoes: ["monitor 24 kn tip Cp"],
                    appliedRepairs: ["added -0.5 deg tip washout"]);
                writer.ActiveSession.AppendStudioDecision(decision);

                _ = writer.RecordAudit(
                    area: "council",
                    action: "council.run",
                    outcome: "completed",
                    summary: $"Council completed for {fakeUserPath} with token {fakeSecret}",
                    durationMs: 320.4,
                    promptOrCommand: "/wing council --preset wingfoil-surf",
                    findings: ["selected surf-balanced-02"],
                    persistInProjectSession: true);

                var saveNative = PumpResult(writer.SaveAsync(cfdwPath), "save native .cfdw", TimeSpan.FromSeconds(15));
                if (saveNative.Code != "OK" || writer.IsDirty)
                    throw new InvalidOperationException($"Native .cfdw save failed or left IsDirty={writer.IsDirty}: {saveNative}");

                var saveLegacy = PumpResult(writer.SaveAsync(legacyPath), "save legacy .cfdw.json", TimeSpan.FromSeconds(15));
                if (saveLegacy.Code != "OK" || writer.IsDirty)
                    throw new InvalidOperationException($"Legacy .cfdw.json save failed or left IsDirty={writer.IsDirty}: {saveLegacy}");
            }

            foreach (string path in new[] { cfdwPath, legacyPath })
            {
                using var reader = new WorkbenchController();
                var outcome = PumpResult(reader.OpenAsync(path), $"reopen {Path.GetFileName(path)}", TimeSpan.FromSeconds(15));
                if (outcome is not OpenOutcome.Opened)
                    throw new InvalidOperationException($"OpenAsync('{Path.GetFileName(path)}') failed: {outcome}");
                if (reader.IsDirty)
                    throw new InvalidOperationException($"Reopened '{Path.GetFileName(path)}' must not be IsDirty.");
                if (!string.Equals(reader.NativePath, path, StringComparison.Ordinal))
                    throw new InvalidOperationException($"NativePath mismatch after reopen: '{reader.NativePath}' vs '{path}'.");

                var studio = reader.ActiveSession.ReadStudioSession()
                    ?? throw new InvalidOperationException($"StudioSessionRecord missing after reopening '{Path.GetFileName(path)}'.");
                if (!StudioRecords.VerifySessionHash(studio))
                    throw new InvalidOperationException($"StudioSessionRecord hash invalid after reopening '{Path.GetFileName(path)}'.");
                if (studio.SessionId != expectedSessionId)
                    throw new InvalidOperationException($"SessionId mismatch: '{studio.SessionId}' vs '{expectedSessionId}'.");
                if (studio.Turns.Count != 2)
                    throw new InvalidOperationException($"Expected 2 Studio turns after reopen, got {studio.Turns.Count}.");

                var decisions = studio.Decisions ?? [];
                if (decisions.Count != 1 ||
                    decisions[0].DecisionKind != "council" ||
                    decisions[0].Outcome != "completed" ||
                    decisions[0].SelectedCandidateSlug != "surf-balanced-02" ||
                    decisions[0].StandingVetoes?.Count != 1 ||
                    decisions[0].AppliedRepairs?.Count != 1)
                {
                    throw new InvalidOperationException($"Decisions did not round-trip intact in '{Path.GetFileName(path)}'.");
                }

                var audits = studio.AuditEntries ?? [];
                if (audits.Count != 1 || audits[0].Area != "council" || audits[0].Action != "council.run")
                    throw new InvalidOperationException($"AuditEntries did not round-trip intact in '{Path.GetFileName(path)}'.");
                string summary = StudioRecords.JoinChunks(audits[0].SummaryLines);
                if (summary.Contains(fakeSecret, StringComparison.OrdinalIgnoreCase) ||
                    summary.Contains(fakeUserPath, StringComparison.OrdinalIgnoreCase) ||
                    !summary.Contains("[REDACTED_SECRET]", StringComparison.Ordinal) ||
                    !summary.Contains("[REDACTED_HOME]", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"Persisted audit entry failed scrubbing check: '{summary}'.");
                }
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable, prevAuditEnv);
            if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
        }
    }

    private static T PumpResult<T>(Task<T> task, string label, TimeSpan timeout)
    {
        DesktopChecks.PumpToCompletion(task, label, timeout);
        return task.GetAwaiter().GetResult();
    }

    private static void Settle(Window window)
    {
        for (int i = 0; i < 8; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }
}

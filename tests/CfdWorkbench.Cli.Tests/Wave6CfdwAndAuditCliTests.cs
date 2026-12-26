using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Cli;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Persistence;

/// <summary>
/// Wave 6 Track T4 CLI tests:
/// - Native <c>.cfdw</c> parity and 100% legacy <c>.cfdw.json</c> backward compatibility across every CLI verb
///   (<c>seed</c>, <c>inspect</c>, <c>sweep</c>, <c>optimize</c>, <c>results</c>, <c>cfd-run</c>, <c>export</c>,
///   <c>notebook</c>, <c>studio</c>) with plain <c>.json</c> rejected (<c>DOC-TYPE</c>).
/// - <c>cfd-workbench studio audit</c> over embedded <c>.cfdw</c>/<c>.cfdw.json</c> entries, disk <c>--log</c> /
///   <c>CFDW_AUDIT_LOG_PATH</c>, <c>--include-disk</c> merge, all filter flags, and zero secret/PII leakage.
/// - <c>cfd-workbench studio inspect</c> reporting <c>decisionCount</c>, <c>latestDecision</c>, and <c>auditEntryCount</c>.
/// </summary>
internal static class Wave6CfdwAndAuditCliTests
{
    private static readonly Regex Lab01BannedRegex = new(
        @"(?i)(?<![A-Za-z0-9-])(?:optimized|best|recommended|validated|certified|cavitation-free|ventilation-safe)(?![A-Za-z0-9-])",
        RegexOptions.CultureInvariant);

    public static async Task<int> RunAsync()
    {
        int failures = 0;
        failures += await RunOne("Wave6T4_AllCliVerbs_NativeCfdw_AndLegacyCfdwJson_Parity_AndPlainJsonRefusal", TestAllVerbsCfdwParityAndRefusalAsync);
        failures += await RunOne("Wave6T4_StudioInspect_ReportsDecisionsAndAuditEntries_AndPreservesAcrossCmd", TestStudioInspectDecisionsAndAuditEntriesAsync);
        failures += await RunOne("Wave6T4_StudioAudit_EmbeddedCfdw_DiskLog_Merge_Filters_AndZeroPii", TestStudioAuditEmbeddedDiskMergeAndFiltersAsync);
        failures += await RunOne("Wave6T4_CfdRunStructured_RoundedTipWing_MatchesFlatTipLoftReferenceStl", TestCfdRunStructuredRoundedTipReferenceStlAsync);
        return failures;
    }

    private static async Task<int> RunOne(string name, Func<Task> check)
    {
        try
        {
            await check();
            Console.WriteLine("PASS " + name);
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAIL {name} {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static async Task TestAllVerbsCfdwParityAndRefusalAsync()
    {
        string workDir = TestTemp.NewDirectory("wave6-t4-cli-verbs-");
        var host = new AnalysisHost(new CliFakeWing(), CliFakeWing.Water);
        try
        {
            // 1. Usage strings advertise native .cfdw (never legacy .cfdw.json).
            var usageOut = new StringWriter();
            int usageExit = await Cli.RunAsync(["--help"], usageOut);
            if (usageExit != 2) throw new Exception($"Expected exit 2 for --help, got {usageExit}");
            string mainUsage = usageOut.ToString();
            if (!mainUsage.Contains(".cfdw", StringComparison.Ordinal) || mainUsage.Contains(".cfdw.json", StringComparison.Ordinal))
                throw new Exception($"Main CLI usage must advertise .cfdw (not .cfdw.json):\n{mainUsage}");
            if (!mainUsage.Contains("studio cmd|parse-foilreq|compile-simreq|inspect|audit", StringComparison.Ordinal))
                throw new Exception($"Main CLI usage missing studio audit:\n{mainUsage}");

            foreach (var (label, usage) in new[]
            {
                ("StudioVerb.Usage", StudioVerb.Usage),
                ("NotebookVerb.Usage", NotebookVerb.Usage),
                ("ResultsVerb.Usage", ResultsVerb.Usage),
                ("ExportVerb.Usage", ExportVerb.Usage),
                ("CfdRunVerb.Usage", CfdRunVerb.Usage)
            })
            {
                if (!usage.Contains(".cfdw", StringComparison.Ordinal) || usage.Contains(".cfdw.json", StringComparison.Ordinal))
                    throw new Exception($"{label} must advertise .cfdw (not .cfdw.json):\n{usage}");
            }

            // 2. Every verb works end-to-end with native .cfdw AND legacy .cfdw.json.
            foreach (var (tag, ext) in new[] { ("native", NativeProject.Extension), ("legacy", NativeProject.LegacyExtension) })
            {
                string seededPath = Path.Combine(workDir, $"wing-{tag}{ext}");
                string sweptPath = Path.Combine(workDir, $"swept-{tag}{ext}");
                string optPath = Path.Combine(workDir, $"opt-{tag}{ext}");
                string studioPath = Path.Combine(workDir, $"studio-{tag}{ext}");
                string nbPath = Path.Combine(workDir, $"nb-{tag}{ext}");

                // seed -> exact output path (no .json appended to .cfdw)
                var seedOut = new StringWriter();
                int exit = await Cli.RunAsync(["seed", "--preset", "wingfoil-surf", "--acknowledge-flagged", "--out", seededPath], seedOut);
                if (exit != 0) throw new Exception($"[{tag}] seed failed ({exit}): {seedOut}");
                if (!File.Exists(seededPath)) throw new Exception($"[{tag}] seed did not create {seededPath}");
                if (ext == NativeProject.Extension && File.Exists(seededPath + ".json"))
                    throw new Exception($"[{tag}] seed unexpectedly created {seededPath}.json");
                string seedHash;
                using (var doc = JsonDocument.Parse(seedOut.ToString()))
                    seedHash = doc.RootElement.GetProperty("surfaceHash").GetString()!;

                // inspect --json and inspect --runs
                var inspectOut = new StringWriter();
                exit = await Cli.RunAsync(["inspect", seededPath, "--json"], inspectOut);
                if (exit != 0) throw new Exception($"[{tag}] inspect --json failed ({exit}): {inspectOut}");
                using (var doc = JsonDocument.Parse(inspectOut.ToString()))
                {
                    if (doc.RootElement.GetProperty("definitionHash").GetString() != seedHash)
                        throw new Exception($"[{tag}] inspect definitionHash mismatch");
                }
                var runsOut = new StringWriter();
                exit = await Cli.RunAsync(["inspect", seededPath, "--runs"], runsOut);
                if (exit != 0) throw new Exception($"[{tag}] inspect --runs failed ({exit}): {runsOut}");

                // sweep preview, sweep run, inspect --sweeps
                const string gridJson = "{\"speedsMs\":[6.0],\"anglesDeg\":[2.0]}";
                var sweepPrevOut = new StringWriter();
                exit = await Cli.RunAsync(["sweep", "preview", seededPath, "--grid", gridJson], sweepPrevOut, CancellationToken.None, host);
                if (exit != 0) throw new Exception($"[{tag}] sweep preview failed ({exit}): {sweepPrevOut}");

                var sweepRunOut = new StringWriter();
                exit = await Cli.RunAsync(["sweep", "run", seededPath, "--grid", gridJson, "--out", sweptPath], sweepRunOut, CancellationToken.None, host);
                if (exit != 0) throw new Exception($"[{tag}] sweep run failed ({exit}): {sweepRunOut}");
                if (!File.Exists(sweptPath)) throw new Exception($"[{tag}] sweep run did not create {sweptPath}");

                var inspectSweepsOut = new StringWriter();
                exit = await Cli.RunAsync(["inspect", sweptPath, "--sweeps"], inspectSweepsOut, CancellationToken.None, host);
                if (exit != 0) throw new Exception($"[{tag}] inspect --sweeps failed ({exit}): {inspectSweepsOut}");
                using (var doc = JsonDocument.Parse(inspectSweepsOut.ToString()))
                {
                    if (doc.RootElement.GetProperty("sweeps").GetArrayLength() != 1)
                        throw new Exception($"[{tag}] expected 1 sweep in {sweptPath}");
                }

                // optimize preview, optimize run, inspect --optimizations
                const string optSpec = "{\"maxEvaluations\":2}";
                var optPrevOut = new StringWriter();
                exit = await Cli.RunAsync(["optimize", "preview", seededPath, "--spec", optSpec], optPrevOut, CancellationToken.None, host);
                if (exit != 0) throw new Exception($"[{tag}] optimize preview failed ({exit}): {optPrevOut}");

                var optRunOut = new StringWriter();
                exit = await Cli.RunAsync(["optimize", "run", seededPath, "--spec", optSpec, "--out", optPath], optRunOut, CancellationToken.None, host);
                if (exit != 0) throw new Exception($"[{tag}] optimize run failed ({exit}): {optRunOut}");
                if (!File.Exists(optPath)) throw new Exception($"[{tag}] optimize run did not create {optPath}");

                var inspectOptOut = new StringWriter();
                exit = await Cli.RunAsync(["inspect", optPath, "--optimizations"], inspectOptOut);
                if (exit != 0) throw new Exception($"[{tag}] inspect --optimizations failed ({exit}): {inspectOptOut}");
                using (var doc = JsonDocument.Parse(inspectOptOut.ToString()))
                {
                    if (doc.RootElement.GetProperty("optimizationCount").GetInt32() != 1)
                        throw new Exception($"[{tag}] expected 1 optimization in {optPath}");
                }

                // results inspect & results candidates
                var resInspectOut = new StringWriter();
                exit = await Cli.RunAsync(["results", "inspect", sweptPath, "--json"], resInspectOut);
                if (exit != 0) throw new Exception($"[{tag}] results inspect failed ({exit}): {resInspectOut}");

                var resCandOut = new StringWriter();
                exit = await Cli.RunAsync(["results", "candidates", sweptPath, "--json"], resCandOut);
                if (exit != 0) throw new Exception($"[{tag}] results candidates failed ({exit}): {resCandOut}");

                // cfd-run status & cfd-run emit
                var cfdStatusOut = new StringWriter();
                exit = await Cli.RunAsync(["cfd-run", "status", seededPath, "--json"], cfdStatusOut);
                if (exit != 0) throw new Exception($"[{tag}] cfd-run status failed ({exit}): {cfdStatusOut}");

                string emitDir = Path.Combine(workDir, $"emit-{tag}");
                var cfdEmitOut = new StringWriter();
                exit = await Cli.RunAsync(["cfd-run", "emit", seededPath, "--backend", "openfoam", "--out", emitDir, "--json"], cfdEmitOut);
                if (exit != 0) throw new Exception($"[{tag}] cfd-run emit failed ({exit}): {cfdEmitOut}");

                // export from .cfdw / .cfdw.json + clean .cfdw extension stripping on --out
                string datOutPath = Path.Combine(workDir, $"exported-{tag}.dat");
                var exportOut = new StringWriter();
                exit = await Cli.RunAsync(["export", seededPath, "--format", "dat", "--out", datOutPath], exportOut);
                if (exit != 0 || !File.Exists(datOutPath))
                    throw new Exception($"[{tag}] export dat failed ({exit}): {exportOut}");

                if (ext == NativeProject.Extension)
                {
                    string forcedBase = Path.Combine(workDir, "strip-target.cfdw");
                    var forcedDatOut = new StringWriter();
                    exit = await Cli.RunAsync(["export", seededPath, "--format", "dat", "--out", forcedBase], forcedDatOut);
                    if (exit != 0 || !File.Exists(Path.Combine(workDir, "strip-target.dat")))
                        throw new Exception($"export --out strip-target.cfdw did not strip to strip-target.dat ({exit}): {forcedDatOut}");

                    var forcedStepOut = new StringWriter();
                    exit = await Cli.RunAsync(["export", seededPath, "--format", "step", "--out", forcedBase], forcedStepOut);
                    if (exit != 0 || !File.Exists(Path.Combine(workDir, "strip-target.step")))
                        throw new Exception($"export --out strip-target.cfdw did not strip to strip-target.step ({exit}): {forcedStepOut}");
                }

                // notebook inspect & validate
                await WriteNotebookProjectAsync(nbPath);
                var nbInspectOut = new StringWriter();
                exit = await Cli.RunAsync(["notebook", "inspect", nbPath, "--json"], nbInspectOut);
                if (exit != 0) throw new Exception($"[{tag}] notebook inspect failed ({exit}): {nbInspectOut}");
                var nbValidateOut = new StringWriter();
                exit = await Cli.RunAsync(["notebook", "validate", nbPath, "--json"], nbValidateOut);
                if (exit != 0) throw new Exception($"[{tag}] notebook validate failed ({exit}): {nbValidateOut}");
                using (var doc = JsonDocument.Parse(nbValidateOut.ToString()))
                {
                    if (!doc.RootElement.GetProperty("valid").GetBoolean())
                        throw new Exception($"[{tag}] notebook validate expected valid=true: {nbValidateOut}");
                }

                // studio cmd & studio inspect
                var studioCmdOut = new StringWriter();
                exit = await Cli.RunAsync(["studio", "cmd", seededPath, "--exec", "/edit washout -0.4deg", "--out", studioPath, "--json"], studioCmdOut);
                if (exit != 0 || !File.Exists(studioPath))
                    throw new Exception($"[{tag}] studio cmd failed ({exit}): {studioCmdOut}");

                var studioInspectOut = new StringWriter();
                exit = await Cli.RunAsync(["studio", "inspect", studioPath, "--json"], studioInspectOut);
                if (exit != 0) throw new Exception($"[{tag}] studio inspect failed ({exit}): {studioInspectOut}");
                using (var doc = JsonDocument.Parse(studioInspectOut.ToString()))
                {
                    if (!doc.RootElement.GetProperty("hasStudio").GetBoolean() || !doc.RootElement.GetProperty("valid").GetBoolean())
                        throw new Exception($"[{tag}] studio inspect expected hasStudio=true & valid=true: {studioInspectOut}");
                }
            }

            // 3. Plain .json is rejected with DOC-TYPE (exit 2) across every project-accepting verb.
            string badJson = Path.Combine(workDir, "plain.json");
            await File.WriteAllTextAsync(badJson, "{}");
            var refusalCases = new (string Label, string[] Args)[]
            {
                ("inspect --json", ["inspect", badJson, "--json"]),
                ("inspect --runs", ["inspect", badJson, "--runs"]),
                ("inspect --sweeps", ["inspect", badJson, "--sweeps"]),
                ("inspect --optimizations", ["inspect", badJson, "--optimizations"]),
                ("results inspect", ["results", "inspect", badJson, "--json"]),
                ("results candidates", ["results", "candidates", badJson, "--json"]),
                ("cfd-run status", ["cfd-run", "status", badJson, "--json"]),
                ("export", ["export", badJson, "--format", "dat", "--out", Path.Combine(workDir, "nope.dat")]),
                ("notebook inspect", ["notebook", "inspect", badJson, "--json"]),
                ("studio inspect", ["studio", "inspect", badJson, "--json"]),
                ("studio audit", ["studio", "audit", badJson, "--json"])
            };
            foreach (var (label, args) in refusalCases)
            {
                var sw = new StringWriter();
                int exit = await Cli.RunAsync(args, sw, CancellationToken.None, host);
                if (exit != 2 || !sw.ToString().Contains("DOC-TYPE", StringComparison.Ordinal))
                    throw new Exception($"Plain .json must fail DOC-TYPE (exit 2) on '{label}', got exit={exit}: {sw}");
            }
        }
        finally
        {
            if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
        }
    }

    private static async Task TestStudioInspectDecisionsAndAuditEntriesAsync()
    {
        string workDir = TestTemp.NewDirectory("wave6-t4-studio-inspect-");
        string cfdwPath = Path.Combine(workDir, "council-history.cfdw");
        try
        {
            using (var session = new AuthoringSession())
            {
                session.Seed(new SetupSeedRequest("wingfoil-surf", AcknowledgeAllFlagged: true), Guid.NewGuid().ToString("D"));
                var snap = session.Snapshot();
                string sessionId = Guid.NewGuid().ToString("D");

                var d1 = StudioRecords.CreateDecision(
                    decisionKind: "goal-seek",
                    outcome: "infeasible",
                    prompt: "Target 90 kg rider, 650 cm2 wing, 10 kn takeoff",
                    rationale: "Initial envelope was tight at 10 kn takeoff.",
                    selectedCandidateSlug: "surf-low-ar-01",
                    selectedArchetype: "surf-carve",
                    acceptedId: snap.AcceptedId,
                    surfaceHash: snap.SurfaceHash,
                    feasibleCount: 0,
                    evaluatedCount: 4,
                    standingVetoes: ["takeoff Cl exceeded margin"],
                    appliedRepairs: ["increased area to 780 cm2"]);
                var d2 = StudioRecords.CreateDecision(
                    decisionKind: "council",
                    outcome: "completed",
                    prompt: "Re-run council after area relaxation to 780 cm2",
                    rationale: "Three seats converged with zero standing vetoes.",
                    selectedCandidateSlug: "surf-balanced-02",
                    selectedArchetype: "surf-allround",
                    acceptedId: snap.AcceptedId,
                    surfaceHash: snap.SurfaceHash,
                    feasibleCount: 3,
                    evaluatedCount: 4,
                    participatingProviders: ["Anthropic", "OpenAiCompatible", "GoogleGemini"],
                    standingVetoes: ["tip washout watch at 22 kn"],
                    appliedRepairs: ["added -0.5 deg tip washout", "thickened root t/c to 11.8%"]);

                session.AppendStudioDecision(d1, "Wave 6 Council Session");
                session.AppendStudioDecision(d2, "Wave 6 Council Session");
                session.AppendStudioAuditEntry(StudioRecords.CreateAuditEntry(
                    sessionId: sessionId,
                    sequence: 1,
                    area: "council",
                    action: "council.run",
                    outcome: "completed",
                    summary: "Council selected surf-balanced-02.",
                    acceptedId: snap.AcceptedId,
                    surfaceHash: snap.SurfaceHash));
                session.AppendStudioAuditEntry(StudioRecords.CreateAuditEntry(
                    sessionId: sessionId,
                    sequence: 2,
                    area: "studio",
                    action: "studio.edit",
                    outcome: "applied",
                    summary: "Applied tip washout adjustment.",
                    acceptedId: snap.AcceptedId,
                    surfaceHash: snap.SurfaceHash));

                byte[] image = session.SaveImage();
                using var store = new ProjectStore(session);
                var save = await store.SaveAsync(cfdwPath, new SaveRequest(image, null, Guid.NewGuid().ToString("D")));
                if (save.Code != "OK") throw new Exception($"Save failed: {save.Code}");
            }

            // 1. JSON studio inspect reports decisionCount, latestDecision, and auditEntryCount.
            var jsonOut = new StringWriter();
            int exit = await Cli.RunAsync(["studio", "inspect", cfdwPath, "--json"], jsonOut);
            if (exit != 0) throw new Exception($"studio inspect --json failed ({exit}): {jsonOut}");
            using (var doc = JsonDocument.Parse(jsonOut.ToString()))
            {
                var root = doc.RootElement;
                if (root.GetProperty("decisionCount").GetInt32() != 2)
                    throw new Exception($"Expected decisionCount=2: {jsonOut}");
                if (root.GetProperty("auditEntryCount").GetInt32() != 2)
                    throw new Exception($"Expected auditEntryCount=2: {jsonOut}");
                var latest = root.GetProperty("latestDecision");
                if (latest.GetProperty("decisionKind").GetString() != "council" ||
                    latest.GetProperty("outcome").GetString() != "completed" ||
                    latest.GetProperty("selectedCandidateSlug").GetString() != "surf-balanced-02" ||
                    latest.GetProperty("standingVetoes").GetArrayLength() != 1 ||
                    latest.GetProperty("appliedRepairs").GetArrayLength() != 2)
                {
                    throw new Exception($"Unexpected latestDecision payload: {latest}");
                }
            }

            // 2. Human studio inspect prints decision & audit summary and is LAB-01 clean.
            var humanOut = new StringWriter();
            exit = await Cli.RunAsync(["studio", "inspect", cfdwPath], humanOut);
            if (exit != 0) throw new Exception($"studio inspect human failed ({exit}): {humanOut}");
            string humanText = humanOut.ToString();
            if (!humanText.Contains("Decisions: 2", StringComparison.Ordinal) ||
                !humanText.Contains("surf-balanced-02", StringComparison.Ordinal) ||
                !humanText.Contains("Audit entries: 2", StringComparison.Ordinal))
            {
                throw new Exception($"Human studio inspect missing decisions/audit summary:\n{humanText}");
            }
            if (!Lab01CopyLint.CheckText(humanText).Passed || Lab01BannedRegex.IsMatch(humanText))
                throw new Exception($"Human studio inspect tripped LAB-01:\n{humanText}");

            // 3. Running studio cmd on the project preserves existing Decisions and AuditEntries.
            var cmdOut = new StringWriter();
            exit = await Cli.RunAsync(["studio", "cmd", cfdwPath, "--exec", "/edit washout -0.2deg", "--out", cfdwPath, "--json"], cmdOut);
            if (exit != 0) throw new Exception($"studio cmd on project with decisions failed ({exit}): {cmdOut}");

            var postCmdInspect = new StringWriter();
            exit = await Cli.RunAsync(["studio", "inspect", cfdwPath, "--json"], postCmdInspect);
            if (exit != 0) throw new Exception($"post-cmd studio inspect failed ({exit}): {postCmdInspect}");
            using (var doc = JsonDocument.Parse(postCmdInspect.ToString()))
            {
                var root = doc.RootElement;
                if (root.GetProperty("decisionCount").GetInt32() != 2 ||
                    root.GetProperty("auditEntryCount").GetInt32() != 2 ||
                    root.GetProperty("turnCount").GetInt32() != 1)
                {
                    throw new Exception($"studio cmd dropped Decisions or AuditEntries: {postCmdInspect}");
                }
            }
        }
        finally
        {
            if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
        }
    }

    private static async Task TestStudioAuditEmbeddedDiskMergeAndFiltersAsync()
    {
        string workDir = TestTemp.NewDirectory("wave6-t4-studio-audit-");
        string cfdwPath = Path.Combine(workDir, "audit-wing.cfdw");
        string legacyPath = Path.Combine(workDir, "audit-wing.cfdw.json");
        string diskLogPath = Path.Combine(workDir, "workbench-audit.jsonl");
        string? prevAuditEnv = Environment.GetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable);

        // Assemble synthetic secrets and user-profile paths at runtime so source-tree PII/secret scanners stay clean.
        string fakeSecret1 = string.Concat("sk-", "live-testsecret1234567890abcd");
        string fakeSecret2 = string.Concat("AIza", "SyFakeAuditKey1234567890abcdef");
        string fakeUserPath1 = Path.Combine("C:" + Path.DirectorySeparatorChar, "Users", "sample-auditor", "private.cfdw");
        string fakeUserPath2 = Path.Combine("C:" + Path.DirectorySeparatorChar, "Users", "other-rider", "wing.cfdw");
        string sessionAlpha = Guid.NewGuid().ToString("D");
        string sessionBeta = Guid.NewGuid().ToString("D");

        try
        {
            // 1. Create a .cfdw and legacy .cfdw.json with 3 embedded audit entries.
            byte[] projectImage;
            using (var session = new AuthoringSession())
            {
                session.Seed(new SetupSeedRequest("wingfoil-surf", AcknowledgeAllFlagged: true), Guid.NewGuid().ToString("D"));
                var snap = session.Snapshot();
                var t0 = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);

                session.AppendStudioAuditEntry(WorkbenchAuditLogStore.ScrubEntry(StudioRecords.CreateAuditEntry(
                    sessionId: sessionAlpha,
                    sequence: 1,
                    area: "studio",
                    action: "studio.seed",
                    outcome: "completed",
                    summary: $"Seeded surf wing from {fakeUserPath1} using token {fakeSecret1}",
                    acceptedId: snap.AcceptedId,
                    surfaceHash: snap.SurfaceHash,
                    durationMs: 42.5,
                    promptOrCommand: "/seed wingfoil-surf",
                    timestampUtc: t0)));

                session.AppendStudioAuditEntry(WorkbenchAuditLogStore.ScrubEntry(StudioRecords.CreateAuditEntry(
                    sessionId: sessionAlpha,
                    sequence: 2,
                    area: "council",
                    action: "council.run",
                    outcome: "failed",
                    summary: "Council veto on high-speed cavitation pocket at 25 kn.",
                    acceptedId: snap.AcceptedId,
                    surfaceHash: snap.SurfaceHash,
                    errorCode: "WING-COUNCIL-VETO",
                    durationMs: 1250.0,
                    promptOrCommand: "/wing council --preset wingfoil-surf",
                    findings: ["cavitation margin below floor at 25 kn"],
                    timestampUtc: t0.AddMinutes(1))));

                session.AppendStudioAuditEntry(WorkbenchAuditLogStore.ScrubEntry(StudioRecords.CreateAuditEntry(
                    sessionId: sessionAlpha,
                    sequence: 3,
                    area: "project",
                    action: "save",
                    outcome: "saved",
                    summary: "Saved project audit-wing.cfdw.",
                    acceptedId: snap.AcceptedId,
                    surfaceHash: snap.SurfaceHash,
                    timestampUtc: t0.AddMinutes(2))));

                projectImage = session.SaveImage();
                using var store = new ProjectStore(session);
                var s1 = await store.SaveAsync(cfdwPath, new SaveRequest(projectImage, null, Guid.NewGuid().ToString("D")));
                var s2 = await store.SaveAsync(legacyPath, new SaveRequest(projectImage, null, Guid.NewGuid().ToString("D")));
                if (s1.Code != "OK" || s2.Code != "OK") throw new Exception($"Save failed: {s1.Code}/{s2.Code}");
            }

            // 2. Append 2 entries into a temp disk audit log (with synthetic secret + Windows user path).
            var diskStore = new WorkbenchAuditLogStore(diskLogPath);
            var tDisk = new DateTimeOffset(2026, 12, 26, 10, 5, 0, TimeSpan.Zero);
            diskStore.TryAppend(StudioRecords.CreateAuditEntry(
                sessionId: sessionBeta,
                sequence: 10,
                area: "cfd-run",
                action: "run.preflight",
                outcome: "failed",
                summary: $"Speed refused for {fakeUserPath2} (key {fakeSecret2})",
                errorCode: "CFD-SETUP-SPEED",
                durationMs: 12.3,
                findings: ["cavitation screening speed limit exceeded"],
                timestampUtc: tDisk));
            diskStore.TryAppend(StudioRecords.CreateAuditEntry(
                sessionId: sessionBeta,
                sequence: 11,
                area: "shell",
                action: "units.changed",
                outcome: "applied",
                summary: "Display units set to Imperial (lb, kn).",
                timestampUtc: tDisk.AddSeconds(30)));

            // 3. Embedded .cfdw JSON & human output (zero secret/PII leakage).
            var embJson = new StringWriter();
            int exit = await Cli.RunAsync(["studio", "audit", cfdwPath, "--json"], embJson);
            if (exit != 0) throw new Exception($"studio audit .cfdw --json failed ({exit}): {embJson}");
            string embJsonText = embJson.ToString();
            AssertZeroSecretsOrPii(embJsonText, fakeSecret1, fakeSecret2, fakeUserPath1, fakeUserPath2);
            using (var doc = JsonDocument.Parse(embJsonText))
            {
                var root = doc.RootElement;
                if (root.GetProperty("format").GetString() != WorkbenchAuditLogStore.FormatName)
                    throw new Exception($"Unexpected audit JSON format: {embJsonText}");
                if (root.GetProperty("count").GetInt32() != 3)
                    throw new Exception($"Expected 3 embedded entries, got: {embJsonText}");
            }

            var embHuman = new StringWriter();
            exit = await Cli.RunAsync(["studio", "audit", cfdwPath], embHuman);
            if (exit != 0) throw new Exception($"studio audit .cfdw human failed ({exit}): {embHuman}");
            string embHumanText = embHuman.ToString();
            AssertZeroSecretsOrPii(embHumanText, fakeSecret1, fakeSecret2, fakeUserPath1, fakeUserPath2);
            if (!embHumanText.Contains("audit-wing.cfdw", StringComparison.Ordinal) ||
                !embHumanText.Contains("[WING-COUNCIL-VETO]", StringComparison.Ordinal) ||
                !embHumanText.Contains("[REDACTED_SECRET]", StringComparison.Ordinal) ||
                !embHumanText.Contains("[REDACTED_HOME]", StringComparison.Ordinal))
            {
                throw new Exception($"Embedded human audit output missing expected markers:\n{embHumanText}");
            }

            // 4. Legacy .cfdw.json works identically.
            var legacyOut = new StringWriter();
            exit = await Cli.RunAsync(["studio", "audit", legacyPath, "--json"], legacyOut);
            if (exit != 0) throw new Exception($"studio audit .cfdw.json failed ({exit}): {legacyOut}");
            using (var doc = JsonDocument.Parse(legacyOut.ToString()))
            {
                if (doc.RootElement.GetProperty("count").GetInt32() != 3)
                    throw new Exception($"Expected 3 entries from legacy .cfdw.json: {legacyOut}");
            }

            // 5. --include-disk --log merges embedded + disk entries (3 + 2 = 5).
            var mergedOut = new StringWriter();
            exit = await Cli.RunAsync(["studio", "audit", cfdwPath, "--include-disk", "--log", diskLogPath, "--json"], mergedOut);
            if (exit != 0) throw new Exception($"studio audit --include-disk failed ({exit}): {mergedOut}");
            AssertZeroSecretsOrPii(mergedOut.ToString(), fakeSecret1, fakeSecret2, fakeUserPath1, fakeUserPath2);
            using (var doc = JsonDocument.Parse(mergedOut.ToString()))
            {
                if (doc.RootElement.GetProperty("count").GetInt32() != 5)
                    throw new Exception($"Expected 5 merged entries, got: {mergedOut}");
            }

            // 6. Disk-only --log <temp.jsonl> (human & JSON) and CFDW_AUDIT_LOG_PATH default query.
            var diskJson = new StringWriter();
            exit = await Cli.RunAsync(["studio", "audit", "--log", diskLogPath, "--json"], diskJson);
            if (exit != 0) throw new Exception($"studio audit --log --json failed ({exit}): {diskJson}");
            AssertZeroSecretsOrPii(diskJson.ToString(), fakeSecret1, fakeSecret2, fakeUserPath1, fakeUserPath2);
            using (var doc = JsonDocument.Parse(diskJson.ToString()))
            {
                if (doc.RootElement.GetProperty("count").GetInt32() != 2)
                    throw new Exception($"Expected 2 disk entries, got: {diskJson}");
            }

            var diskHuman = new StringWriter();
            exit = await Cli.RunAsync(["studio", "audit", "--log", diskLogPath], diskHuman);
            if (exit != 0) throw new Exception($"studio audit --log human failed ({exit}): {diskHuman}");
            AssertZeroSecretsOrPii(diskHuman.ToString(), fakeSecret1, fakeSecret2, fakeUserPath1, fakeUserPath2);

            Environment.SetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable, diskLogPath);
            var envOut = new StringWriter();
            exit = await Cli.RunAsync(["studio", "audit", "--json"], envOut);
            if (exit != 0) throw new Exception($"studio audit via CFDW_AUDIT_LOG_PATH failed ({exit}): {envOut}");
            using (var doc = JsonDocument.Parse(envOut.ToString()))
            {
                if (doc.RootElement.GetProperty("count").GetInt32() != 2)
                    throw new Exception($"Expected 2 entries via env var, got: {envOut}");
            }

            // 7. Filter flags: --area, --action, --outcome, --error, --contains, --session, --tail.
            await AssertAuditCount(["studio", "audit", cfdwPath, "--area", "council", "--json"], 1, "area=council");
            await AssertAuditCount(["studio", "audit", cfdwPath, "--action", "seed", "--json"], 1, "action=seed");
            await AssertAuditCount(["studio", "audit", cfdwPath, "--outcome", "failed", "--json"], 1, "outcome=failed");
            await AssertAuditCount(["studio", "audit", cfdwPath, "--error", "WING-COUNCIL-VETO", "--json"], 1, "error=WING-COUNCIL-VETO");
            await AssertAuditCount(["studio", "audit", cfdwPath, "--include-disk", "--log", diskLogPath, "--contains", "cavitation", "--json"], 2, "contains=cavitation");
            await AssertAuditCount(["studio", "audit", cfdwPath, "--include-disk", "--log", diskLogPath, "--session", sessionBeta, "--json"], 2, "session=beta");
            await AssertAuditCount(["studio", "audit", cfdwPath, "--tail", "1", "--json"], 1, "tail=1");

            // Invalid --tail refused with exit 2.
            var badTail = new StringWriter();
            exit = await Cli.RunAsync(["studio", "audit", cfdwPath, "--tail", "0", "--json"], badTail);
            if (exit != 2 || !badTail.ToString().Contains("STUDIO-AUDIT-USAGE", StringComparison.Ordinal))
                throw new Exception($"Expected exit 2 STUDIO-AUDIT-USAGE for --tail 0, got {exit}: {badTail}");
        }
        finally
        {
            Environment.SetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable, prevAuditEnv);
            if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
        }
    }

    private static async Task AssertAuditCount(string[] args, int expectedCount, string label)
    {
        var sw = new StringWriter();
        int exit = await Cli.RunAsync(args, sw);
        if (exit != 0) throw new Exception($"[{label}] exited {exit}: {sw}");
        using var doc = JsonDocument.Parse(sw.ToString());
        int actual = doc.RootElement.GetProperty("count").GetInt32();
        if (actual != expectedCount)
            throw new Exception($"[{label}] expected count={expectedCount}, got {actual}: {sw}");
    }

    private static void AssertZeroSecretsOrPii(string text, params string[] forbidden)
    {
        foreach (string item in forbidden)
        {
            if (text.Contains(item, StringComparison.OrdinalIgnoreCase))
                throw new Exception($"Audit output leaked sensitive token '{item}':\n{text}");
        }
    }

    private static async Task WriteNotebookProjectAsync(string path)
    {
        var reqDoc = FoilReqParser.Parse("""
            foilreq "1.0" {
              brief { discipline: wingfoil-surf; skill: advanced; }
              rider { mass: 90 kg @stated; }
              water { kind: salt @defaulted; temp: 15 C @defaulted; depth_ref: 0.45 m @stated; }
              envelope { max_span: <= 950 mm hard @stated; target_ar: ~ 10.2 soft(0.85) @stated; }
            }
            """).Document!;
        var reqVer = NotebookRecords.CreateRequirementVersion(reqDoc, "v1.0");
        var turn = new NotebookTurnRecord(
            Guid.NewGuid().ToString("D"),
            DateTimeOffset.UtcNow,
            "user-prompt",
            reqVer.ReqVersionId,
            null,
            NotebookRecords.ChunkText("Start surf foil"));
        var nbSession = NotebookRecords.FinalizeSession(new NotebookSessionRecord(
            SessionId: Guid.NewGuid().ToString("D"),
            Title: "Wave 6 CLI Parity Notebook",
            CreatedUtc: DateTimeOffset.UtcNow,
            Requirements: [reqVer],
            Turns: [turn],
            Candidates: [],
            Handoffs: [],
            ContentHash: ""));

        using var session = new AuthoringSession();
        session.Open(Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), true);
        session.RecordNotebookSession(nbSession);
        byte[] image = session.SaveImage();
        using var store = new ProjectStore(session);
        var save = await store.SaveAsync(path, new SaveRequest(image, null, Guid.NewGuid().ToString("D")));
        if (save.Code != "OK") throw new Exception($"Could not write notebook test project '{path}': {save.Code}");
    }

    private static async Task TestCfdRunStructuredRoundedTipReferenceStlAsync()
    {
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-wave6-rounded-cli-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            string projPath = Path.Combine(dir, "rounded-wing.cfdw");
            using (var session = new AuthoringSession())
            {
                session.Open(Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), true);
                var tipRes = session.SetTipCap(Guid.NewGuid().ToString("D"), "rounded", 1.0);
                if (!tipRes.Committed) throw new Exception($"SetTipCap failed: {tipRes.Code}");

                var (structModel, structStl) = CfdRunVerb.BuildRunModel(
                    session, 3.0, 7.0, CfdWorkbench.Core.CfdRun.MeshGenerator.Structured, new CfdRunVerb.WaterChoice(35.0, 15.0));
                var expectedRef = CfdWorkbench.Analysis.CfdRun.CfdCasePipelineService.BuildStructuredReferenceWingStl(session);
                var fullRounded = CfdWorkbench.Analysis.CfdRun.CfdCasePipelineService.BuildWingStl(session);

                if (!structStl.Bytes.AsSpan().SequenceEqual(expectedRef.Bytes))
                    throw new Exception("CfdRunVerb.BuildRunModel(Structured) did not match BuildStructuredReferenceWingStl bytes");
                if (structStl.Bytes.AsSpan().SequenceEqual(fullRounded.Bytes))
                    throw new Exception("Expected rounded BuildWingStl to differ from flat-loft structured reference STL");
                double expectedHalfSpan = Placement.TipOf(session.Snapshot().Source).HalfSpanMeters;
                if (Math.Abs(structModel.Bounds.MaxY - expectedHalfSpan) > 1e-4)
                    throw new Exception($"Expected structured Bounds.MaxY == halfSpan ({expectedHalfSpan}), got {structModel.Bounds.MaxY}");

                byte[] image = session.SaveImage();
                using var store = new ProjectStore(session);
                var save = await store.SaveAsync(projPath, new SaveRequest(image, null, Guid.NewGuid().ToString("D")));
                if (save.Code != "OK") throw new Exception($"Save failed: {save.Code}");
            }

            string emitDir = Path.Combine(dir, "emitted-structured");
            var sw = new StringWriter();
            int exit = await Cli.RunAsync(["cfd-run", "emit", projPath, "--backend", "openfoam", "--mesher", "structured", "--out", emitDir, "--json"], sw);
            if (exit != 0) throw new Exception($"cfd-run emit --mesher structured failed ({exit}): {sw}");
            if (!File.Exists(Path.Combine(emitDir, "system", "structuredMeshDict")))
                throw new Exception("cfd-run emit --mesher structured did not write system/structuredMeshDict");
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }
}

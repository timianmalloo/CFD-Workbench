using System.Text;
using System.Text.Json;
using CfdWorkbench.Cli;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Persistence.Assistant;

/// <summary>
/// Wave 11C OS credential store, closed-DTO settings/audit persistence, and CLI assistant verb tests
/// (docs/design/byok-assistants.md §6.2, C1, C3, M-RUN-1, M-RUN-2, M-RUN-5).
/// </summary>
internal static class AssistantPersistenceAndCliTests
{
    public static async Task<int> RunAsync()
    {
        int failures = 0;
        failures += await RunOne("OsCredentialStore_WindowsCredManager_RoundTrip_SizeLimit_NoEnvFallback", TestOsCredentialStoreAsync);
        failures += await RunOne("AssistantSettingsStore_ClosedDto_SecretFieldRefused_VersionNeverWrite_SymlinkRefused_UtcDailyCap", TestSettingsAndAuditStoreAsync);
        failures += await RunOne("Cli_Assistant_StatusPreviewEvalAudit_JsonContracts", TestCliAssistantContractsAsync);
        failures += await RunOne("EvalGate_PersistenceRoundTrip_LegacyCompat_AndCliEvalTransportErrorJson", TestEvalGatePersistenceAndCliAsync);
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

    private static Task TestOsCredentialStoreAsync()
    {
        string isolatedPrefix = $"CfdWorkbench:ByokKey:test-{Guid.NewGuid():N}";
        var store = new OsCredentialStore(isolatedPrefix);

        string? prevAnthropic = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
        string? prevOpenAi = Environment.GetEnvironmentVariable("OPENAI_API_KEY");

        try
        {
            // Zero env-var fallback even when standard provider env vars are populated (AI-01, M-RUN-1).
            Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", "sk-ant-env-must-never-be-read-123456");
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", "sk-openai-env-must-never-be-read-123456");

            if (store.HasKey(AssistantProviderKind.Anthropic))
                throw new Exception("HasKey returned true from env var when OS credential store is empty.");
            var envRead = store.ReadKey(AssistantProviderKind.Anthropic);
            if (envRead.Succeeded || !string.IsNullOrEmpty(envRead.Secret))
                throw new Exception("ReadKey fell back to environment variable!");

            if (OperatingSystem.IsWindows())
            {
                if (!store.IsSupported)
                    throw new Exception("Expected OsCredentialStore.IsSupported == true on Windows.");

                // Reject empty, whitespace, control characters, and > 2560-byte blobs (C1, M-RUN-1).
                if (store.WriteKey(AssistantProviderKind.Anthropic, "").Succeeded)
                    throw new Exception("Empty key should be rejected.");
                if (store.WriteKey(AssistantProviderKind.Anthropic, "   ").Succeeded)
                    throw new Exception("Whitespace key should be rejected.");
                if (store.WriteKey(AssistantProviderKind.Anthropic, "sk-bad\0nul").Succeeded)
                    throw new Exception("Control-char key should be rejected.");
                var interiorSpaceRes = store.WriteKey(AssistantProviderKind.Anthropic, "sk-bad interior-space");
                if (interiorSpaceRes.Succeeded || interiorSpaceRes.ErrorCode != "CRED-INVALID")
                    throw new Exception($"Expected CRED-INVALID for interior whitespace key, got {interiorSpaceRes}");

                // Outer clipboard whitespace (\r\n / leading/trailing spaces) trims cleanly and round-trips trimmed.
                string trimmedCanary = "sk-ant-clipboard-trim-" + Guid.NewGuid().ToString("N");
                var outerWsWrite = store.WriteKey(AssistantProviderKind.Anthropic, "  " + trimmedCanary + "\r\n");
                if (!outerWsWrite.Succeeded)
                    throw new Exception($"Outer-whitespace key write failed: {outerWsWrite.ErrorCode} {outerWsWrite.Message}");
                var outerWsRead = store.ReadKey(AssistantProviderKind.Anthropic);
                if (!outerWsRead.Succeeded || outerWsRead.Secret != trimmedCanary)
                    throw new Exception("Outer-whitespace key did not round-trip trimmed.");

                string oversize = new('k', OsCredentialStore.MaxCredentialBlobBytes + 1);
                var tooBig = store.WriteKey(AssistantProviderKind.Anthropic, oversize);
                if (tooBig.Succeeded || tooBig.ErrorCode != "CRED-TOO-LARGE")
                    throw new Exception($"Expected CRED-TOO-LARGE for 2561-byte key, got {tooBig}");

                // Exact 2560-byte boundary succeeds.
                string exactBoundary = new('b', OsCredentialStore.MaxCredentialBlobBytes);
                var boundaryWrite = store.WriteKey(AssistantProviderKind.Anthropic, exactBoundary);
                if (!boundaryWrite.Succeeded)
                    throw new Exception($"Exact 2560-byte key write failed: {boundaryWrite.ErrorCode} {boundaryWrite.Message}");
                var boundaryRead = store.ReadKey(AssistantProviderKind.Anthropic);
                if (!boundaryRead.Succeeded || boundaryRead.Secret != exactBoundary)
                    throw new Exception("Exact 2560-byte key round-trip mismatch.");

                // Realistic key round-trip + immediate delete.
                string realTestKey = "sk-ant-wincred-roundtrip-" + Guid.NewGuid().ToString("N");
                var writeRes = store.WriteKey(AssistantProviderKind.Anthropic, realTestKey);
                if (!writeRes.Succeeded)
                    throw new Exception($"WriteKey failed: {writeRes.ErrorCode} {writeRes.Message}");
                if (!store.HasKey(AssistantProviderKind.Anthropic))
                    throw new Exception("HasKey returned false after WriteKey.");

                var readRes = store.ReadKey(AssistantProviderKind.Anthropic);
                if (!readRes.Succeeded || readRes.Secret != realTestKey)
                    throw new Exception($"ReadKey round-trip mismatch: {readRes.ErrorCode}");

                // Separate provider slot stays independent.
                if (store.HasKey(AssistantProviderKind.OpenAiCompatible))
                    throw new Exception("OpenAiCompatible slot should still be empty.");

                var delRes = store.DeleteKey(AssistantProviderKind.Anthropic);
                if (!delRes.Succeeded)
                    throw new Exception($"DeleteKey failed: {delRes.ErrorCode} {delRes.Message}");
                if (store.HasKey(AssistantProviderKind.Anthropic))
                    throw new Exception("HasKey still true after DeleteKey.");
                var afterDel = store.ReadKey(AssistantProviderKind.Anthropic);
                if (afterDel.Succeeded)
                    throw new Exception("ReadKey succeeded after DeleteKey.");

                // Idempotent repeat delete.
                var delAgain = store.DeleteKey(AssistantProviderKind.Anthropic);
                if (!delAgain.Succeeded)
                    throw new Exception($"Idempotent second DeleteKey failed: {delAgain.ErrorCode}");
            }
            else
            {
                // Unsupported OS fails closed.
                if (store.IsSupported)
                    throw new Exception("Unsupported OS must report IsSupported == false.");
                var res = store.WriteKey(AssistantProviderKind.Anthropic, "sk-test-12345");
                if (res.Succeeded || res.ErrorCode != "CRED-UNSUPPORTED-OS")
                    throw new Exception($"Unsupported OS must fail closed with CRED-UNSUPPORTED-OS, got {res}");
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", prevAnthropic);
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", prevOpenAi);
            try { store.DeleteKey(AssistantProviderKind.Anthropic); } catch { }
            try { store.DeleteKey(AssistantProviderKind.OpenAiCompatible); } catch { }
        }

        return Task.CompletedTask;
    }

    private static async Task TestSettingsAndAuditStoreAsync()
    {
        string root = TestTemp.NewDirectory("assistant-store-");
        try
        {
            var store = new AssistantSettingsStore(root);

            // 1. Absent file -> defaults.
            var absent = await store.LoadSettingsAsync();
            if (absent.Outcome != "absent" || absent.NeverWrite || absent.SessionOnly)
                throw new Exception($"Expected absent load, got {absent.Outcome}");

            // 2. Save valid settings + eval receipt -> atomic write, no BOM, round-trips cleanly.
            var receipt = BuildPassingReceipt(AssistantProviderKind.Anthropic, "https://api.anthropic.com", "claude-sonnet-4-5");
            var valid = AssistantSettings.CreateDefault() with
            {
                PerRequestMaxTokens = 4096,
                DailyRequestCap = 25,
                TimeoutSeconds = 45,
                EvalReceipts = [receipt]
            };
            var saveRes = await store.SaveSettingsAsync(valid);
            if (!saveRes.Succeeded || saveRes.Outcome != "saved")
                throw new Exception($"Valid settings save failed: {saveRes.Outcome} {saveRes.Code} {saveRes.Message}");

            byte[] rawSettings = await File.ReadAllBytesAsync(store.SettingsPath);
            if (rawSettings.Length >= 3 && rawSettings[0] == 0xEF && rawSettings[1] == 0xBB && rawSettings[2] == 0xBF)
                throw new Exception("assistant.json must not have UTF-8 BOM.");

            var reloaded = await store.LoadSettingsAsync();
            if (reloaded.Outcome != "restored" || reloaded.Settings.PerRequestMaxTokens != 4096 ||
                reloaded.Settings.DailyRequestCap != 25 || reloaded.Settings.TimeoutSeconds != 45 ||
                reloaded.Settings.EvalReceipts.Count != 1)
                throw new Exception($"Reloaded settings mismatch: {reloaded.Outcome}");

            // 3. Reject secret fields (apiKey, secret, token, password, authorization) on parse (M-RUN-2).
            foreach (string badProp in new[] { "apiKey", "api_key", "secret", "token", "password", "authorization" })
            {
                string secRoot = TestTemp.NewDirectory("assistant-sec-");
                try
                {
                    var secStore = new AssistantSettingsStore(secRoot);
                    Directory.CreateDirectory(secStore.AssistantDirectory);
                    string badJson = $$"""
                    {
                      "format": "cfdw-assistant",
                      "version": 1,
                      "providerKind": "Anthropic",
                      "endpointUrl": "https://api.anthropic.com",
                      "modelId": "claude-sonnet-4-5",
                      "perRequestMaxTokens": 2048,
                      "dailyRequestCap": 50,
                      "timeoutSeconds": 30,
                      "{{badProp}}": "sk-ant-must-be-rejected",
                      "evalReceipts": []
                    }
                    """;
                    await File.WriteAllTextAsync(secStore.SettingsPath, badJson, new UTF8Encoding(false));
                    var loadSec = await secStore.LoadSettingsAsync();
                    if (loadSec.Outcome != "rejected" || !loadSec.NeverWrite || !loadSec.Codes.Contains("ASSISTANT-SECRET-FORBIDDEN"))
                        throw new Exception($"Property '{badProp}' was not rejected with ASSISTANT-SECRET-FORBIDDEN: {loadSec.Outcome} [{string.Join(",", loadSec.Codes)}]");

                    var tryOverwrite = await secStore.SaveSettingsAsync(AssistantSettings.CreateDefault());
                    if (tryOverwrite.Succeeded || tryOverwrite.Outcome != "never-write")
                        throw new Exception($"Rejected secret file was overwritten for '{badProp}': {tryOverwrite.Outcome}");
                }
                finally
                {
                    if (Directory.Exists(secRoot)) Directory.Delete(secRoot, recursive: true);
                }
            }

            // 4. Fail-closed never-write on future schema version (> CurrentVersion) and rejected unknown property on current version (preserves bytes byte-for-byte).
            int futureVersion = AssistantSettings.CurrentVersion + 1;
            string futureRoot = TestTemp.NewDirectory("assistant-future-");
            try
            {
                var futureStore = new AssistantSettingsStore(futureRoot);
                Directory.CreateDirectory(futureStore.AssistantDirectory);
                string futureText = $$"""{"format":"{{AssistantSettings.FormatId}}","version":{{futureVersion}},"futureField":true}""" + "\n";
                byte[] futureBytes = Encoding.UTF8.GetBytes(futureText);
                await File.WriteAllBytesAsync(futureStore.SettingsPath, futureBytes);

                var futureLoad = await futureStore.LoadSettingsAsync();
                if (futureLoad.Outcome != "never-write" || !futureLoad.NeverWrite ||
                    !futureLoad.Settings.FutureVersionReadOnly ||
                    futureLoad.Settings.LoadedSchemaVersion != futureVersion ||
                    !futureLoad.Codes.Contains(AssistantSettings.FutureVersionCode))
                    throw new Exception($"v{futureVersion} file did not trigger never-write/{AssistantSettings.FutureVersionCode}: {futureLoad.Outcome} [{string.Join(",", futureLoad.Codes)}]");

                var futureSave = await futureStore.SaveSettingsAsync(AssistantSettings.CreateDefault());
                if (futureSave.Succeeded || futureSave.Outcome != "never-write" || futureSave.Code != AssistantSettings.FutureVersionCode)
                    throw new Exception($"v{futureVersion} SaveSettingsAsync must return never-write/{AssistantSettings.FutureVersionCode}, got {futureSave.Outcome}/{futureSave.Code}");

                byte[] afterBytes = await File.ReadAllBytesAsync(futureStore.SettingsPath);
                if (!futureBytes.SequenceEqual(afterBytes))
                    throw new Exception($"v{futureVersion} file bytes were altered!");
            }
            finally
            {
                if (Directory.Exists(futureRoot)) Directory.Delete(futureRoot, recursive: true);
            }

            string unknownPropRoot = TestTemp.NewDirectory("assistant-unknown-prop-");
            try
            {
                var unknownStore = new AssistantSettingsStore(unknownPropRoot);
                Directory.CreateDirectory(unknownStore.AssistantDirectory);
                string unknownText = $$"""{"format":"{{AssistantSettings.FormatId}}","version":{{AssistantSettings.CurrentVersion}},"futureField":true}""" + "\n";
                byte[] unknownBytes = Encoding.UTF8.GetBytes(unknownText);
                await File.WriteAllBytesAsync(unknownStore.SettingsPath, unknownBytes);

                var unknownLoad = await unknownStore.LoadSettingsAsync();
                if (unknownLoad.Outcome != "rejected" || !unknownLoad.NeverWrite || !unknownLoad.Codes.Contains("ASSISTANT-SCHEMA"))
                    throw new Exception($"v{AssistantSettings.CurrentVersion} unknown-property file did not fail closed with rejected/ASSISTANT-SCHEMA: {unknownLoad.Outcome} [{string.Join(",", unknownLoad.Codes)}]");

                var unknownSave = await unknownStore.SaveSettingsAsync(AssistantSettings.CreateDefault());
                if (unknownSave.Succeeded || unknownSave.Outcome != "never-write")
                    throw new Exception($"v{AssistantSettings.CurrentVersion} unknown-property SaveSettingsAsync must return never-write, got {unknownSave.Outcome}");

                byte[] afterUnknownBytes = await File.ReadAllBytesAsync(unknownStore.SettingsPath);
                if (!unknownBytes.SequenceEqual(afterUnknownBytes))
                    throw new Exception($"v{AssistantSettings.CurrentVersion} unknown-property file bytes were altered!");
            }
            finally
            {
                if (Directory.Exists(unknownPropRoot)) Directory.Delete(unknownPropRoot, recursive: true);
            }

            // 5. Symlink / junction refusal.
            string symRoot = TestTemp.NewDirectory("assistant-sym-");
            string symTarget = TestTemp.NewDirectory("assistant-sym-target-");
            try
            {
                string linkPath = Path.Combine(symRoot, "assistant");
                if (TestLinks.TryDirectoryLink(linkPath, symTarget))
                {
                    var symStore = new AssistantSettingsStore(symRoot);
                    var symLoad = await symStore.LoadSettingsAsync();
                    if (symLoad.Outcome != "session-only" || !symLoad.SessionOnly || !symLoad.Codes.Contains("ASSISTANT-SYMLINK-REFUSED"))
                        throw new Exception($"Symlinked assistant dir not refused on load: {symLoad.Outcome} [{string.Join(",", symLoad.Codes)}]");

                    var symSave = await symStore.SaveSettingsAsync(AssistantSettings.CreateDefault());
                    if (symSave.Succeeded || symSave.Outcome != "session-only")
                        throw new Exception($"Symlinked assistant dir not refused on save: {symSave.Outcome}");

                    bool auditOk = await symStore.AppendAuditEntryAsync(MakeAuditEntry(DateTimeOffset.UtcNow, "consented", "shown", null, null));
                    if (auditOk)
                        throw new Exception("Symlinked assistant dir allowed audit append!");
                }
            }
            finally
            {
                try { if (Directory.Exists(Path.Combine(symRoot, "assistant"))) Directory.Delete(Path.Combine(symRoot, "assistant")); } catch { }
                try { if (Directory.Exists(symRoot)) Directory.Delete(symRoot, recursive: true); } catch { }
                try { if (Directory.Exists(symTarget)) Directory.Delete(symTarget, recursive: true); } catch { }
            }

            // 6. Delete-sharing-safe append-only audit JSONL + UTC daily cap counting "Not recorded" usage (M-RUN-2).
            DateOnly day1 = new(2026, 11, 24);
            DateOnly day2 = new(2026, 11, 25);

            await store.AppendAuditEntryAsync(MakeAuditEntry(new DateTimeOffset(2026, 11, 24, 1, 0, 0, TimeSpan.Zero), "consented", "shown", 100, 50));
            await store.AppendAuditEntryAsync(MakeAuditEntry(new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero), "consented", "shown", null, null)); // Not recorded MUST count!
            await store.AppendAuditEntryAsync(MakeAuditEntry(new DateTimeOffset(2026, 11, 24, 3, 0, 0, TimeSpan.Zero), "declined", "declined", null, null)); // declined must NOT count
            await store.AppendAuditEntryAsync(MakeAuditEntry(new DateTimeOffset(2026, 11, 24, 4, 0, 0, TimeSpan.Zero), "blocked-cap", "blocked", null, null)); // blocked must NOT count
            await store.AppendAuditEntryAsync(MakeAuditEntry(new DateTimeOffset(2026, 11, 25, 0, 5, 0, TimeSpan.Zero), "consented", "shown", null, null)); // next UTC day

            // Simulate concurrent reader holding ReadWrite|Delete sharing while store appends & counts.
            using (var concurrentReader = new FileStream(store.AuditPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bool appendedWhileOpen = await store.AppendAuditEntryAsync(
                    MakeAuditEntry(new DateTimeOffset(2026, 11, 24, 23, 59, 0, TimeSpan.Zero), "consented", "error", null, null));
                if (!appendedWhileOpen)
                    throw new Exception("Audit append failed while concurrent reader held ReadWrite|Delete share.");

                int day1Count = await store.CountDailyRequestsUtcAsync(day1);
                if (day1Count != 3)
                    throw new Exception($"Expected 3 consented UTC requests on {day1} (including Not recorded), got {day1Count}");

                int day2Count = await store.CountDailyRequestsUtcAsync(day2);
                if (day2Count != 1)
                    throw new Exception($"Expected 1 consented UTC request on {day2}, got {day2Count}");
            }

            // Append corrupt trailing line -> ReadAuditEntriesAsync skips cleanly without crashing.
            await File.AppendAllTextAsync(store.AuditPath, "{corrupt-truncated-line\n", new UTF8Encoding(false));
            var entries = await store.ReadAuditEntriesAsync(100);
            if (entries.Count != 6)
                throw new Exception($"Expected 6 intact audit entries despite corrupt trailing line, got {entries.Count}");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static async Task TestCliAssistantContractsAsync()
    {
        string storeDir = TestTemp.NewDirectory("assistant-cli-");
        string excerptFile = TestTemp.Combine("assistant-excerpt-" + Guid.NewGuid().ToString("N") + ".txt");
        const string canaryKey = "sk-ant-cli-canary-9876543210abcd";
        string fakeUser = "bob_hydro";
        string fakePath = string.Concat("C:", "\\Users\\", fakeUser, "\\Desktop\\wing.dat");

        try
        {
            await File.WriteAllTextAsync(excerptFile, $"Header {fakePath} key={canaryKey}", new UTF8Encoding(false));
            var creds = new CliTestCredentialStore();
            creds.WriteKey(AssistantProviderKind.Anthropic, canaryKey);

            // 1. assistant status --json (before eval: hasApiKey true, proposalsEnabled false, key NEVER leaked).
            var statusOut = new StringWriter();
            int statusExit = await AssistantVerb.RunAsync(["assistant", "status", "--store", storeDir, "--json"], statusOut, creds);
            if (statusExit != 0) throw new Exception($"assistant status failed ({statusExit}): {statusOut}");
            string statusText = statusOut.ToString();
            AssertNoKey(statusText, canaryKey, "status");
            using (var doc = JsonDocument.Parse(statusText))
            {
                var root = doc.RootElement;
                if (root.GetProperty("schemaVersion").GetInt32() != 1) throw new Exception("status schemaVersion != 1");
                if (!root.GetProperty("hasApiKey").GetBoolean()) throw new Exception("status hasApiKey expected true");
                if (root.GetProperty("eligibility").GetProperty("proposalsEnabled").GetBoolean())
                    throw new Exception("status proposalsEnabled expected false before eval");
                if (root.GetProperty("eligibility").GetProperty("statusLabel").GetString() != AssistantEvalSuite.UnevaluatedStatusLabel)
                    throw new Exception("status expected Unevaluated on this model");
            }

            // 2. assistant eval --json without --live is the validator self-test: it saves an Offline receipt and does not
            // unlock proposals (EVAL-GATE-SCORES-OWN-FIXTURES). The live run is proven in the Analysis harness on a loopback model.
            var evalOut = new StringWriter();
            int evalExit = await AssistantVerb.RunAsync(["assistant", "eval", "--store", storeDir, "--json"], evalOut, creds);
            if (evalExit != 0) throw new Exception($"assistant eval failed ({evalExit}): {evalOut}");
            string evalText = evalOut.ToString();
            AssertNoKey(evalText, canaryKey, "eval");
            using (var doc = JsonDocument.Parse(evalText))
            {
                var root = doc.RootElement;
                if (root.GetProperty("eligibility").GetProperty("proposalsEnabled").GetBoolean())
                    throw new Exception("an offline eval must not enable proposals");
                if (root.GetProperty("liveWire").GetBoolean() || root.GetProperty("receipt").GetProperty("mode").GetString() != "Offline")
                    throw new Exception("an offline eval must report liveWire false and receipt mode Offline");
                if (root.GetProperty("receipt").GetProperty("items").GetArrayLength() != AssistantEvalSuite.GetSuiteDefinition().Count)
                    throw new Exception($"eval receipt did not contain {AssistantEvalSuite.GetSuiteDefinition().Count} items");
            }

            // 3. assistant preview --area setup --prompt ... --input <file> --json -> byte-exact SHA-256 & redacted.
            var previewOut = new StringWriter();
            int previewExit = await AssistantVerb.RunAsync(
                ["assistant", "preview", "--area", "setup", "--prompt", $"Wingfoil race from {fakePath} {canaryKey}", "--input", excerptFile, "--store", storeDir, "--json"],
                previewOut,
                creds);
            if (previewExit != 0) throw new Exception($"assistant preview failed ({previewExit}): {previewOut}");
            string previewText = previewOut.ToString();
            AssertNoKey(previewText, canaryKey, "preview");
            if (previewText.Contains(fakePath, StringComparison.Ordinal))
                throw new Exception("assistant preview leaked file path!");
            using (var doc = JsonDocument.Parse(previewText))
            {
                var root = doc.RootElement;
                string canonical = root.GetProperty("canonicalWirePreview").GetString()!;
                string sha = root.GetProperty("payloadSha256").GetString()!;
                if (PromptRedactor.ComputeUtf8Sha256Hex(canonical) != sha)
                    throw new Exception("assistant preview payloadSha256 does not match canonicalWirePreview!");
                if (root.GetProperty("promptUtf8Bytes").GetInt32() != System.Text.Encoding.UTF8.GetByteCount(canonical))
                    throw new Exception("assistant preview promptUtf8Bytes is not the UTF-8 length of the text it shows!");
                WingCouncilCliTests.RequireNoByteLimit(root, "assistant preview");
            }

            // 4. assistant preview --area export -> exit 3 with exact "No assistant action here."
            var exportOut = new StringWriter();
            int exportExit = await AssistantVerb.RunAsync(
                ["assistant", "preview", "--area", "export", "--prompt", "export stl", "--store", storeDir, "--json"],
                exportOut,
                creds);
            if (exportExit != 3 || !exportOut.ToString().Contains(AssistantValidators.ExportNoAssistantMessage, StringComparison.Ordinal))
                throw new Exception($"assistant preview --area export expected exit 3 + exact message, got {exportExit}: {exportOut}");

            // 5. assistant audit --limit 10 --json -> valid JSON, zero key leakage.
            var auditStore = new AssistantSettingsStore(storeDir);
            await auditStore.AppendAuditEntryAsync(MakeAuditEntry(DateTimeOffset.UtcNow, "consented", "shown", null, null));

            var auditOut = new StringWriter();
            int auditExit = await AssistantVerb.RunAsync(["assistant", "audit", "--limit", "10", "--store", storeDir, "--json"], auditOut, creds);
            if (auditExit != 0) throw new Exception($"assistant audit failed ({auditExit}): {auditOut}");
            string auditText = auditOut.ToString();
            AssertNoKey(auditText, canaryKey, "audit");
            using (var doc = JsonDocument.Parse(auditText))
            {
                var entries = doc.RootElement.GetProperty("entries");
                if (entries.GetArrayLength() != 1)
                    throw new Exception($"Expected 1 audit entry, got {entries.GetArrayLength()}");
                if (entries[0].GetProperty("usageInputTokensDisplay").GetString() != "Not recorded")
                    throw new Exception("Null token usage should render as 'Not recorded'.");
            }

            // 6. Dispatch via top-level Cli.RunAsync for unknown subcommand -> exit 2.
            var badOut = new StringWriter();
            int badExit = await Cli.RunAsync(["assistant", "bogus"], badOut);
            if (badExit != 2)
                throw new Exception($"Expected exit 2 on bogus assistant subcommand, got {badExit}: {badOut}");
        }
        finally
        {
            if (File.Exists(excerptFile)) File.Delete(excerptFile);
            if (Directory.Exists(storeDir)) Directory.Delete(storeDir, recursive: true);
        }
    }

    private static void AssertNoKey(string text, string canaryKey, string subcommand)
    {
        if (text.Contains(canaryKey, StringComparison.Ordinal))
            throw new Exception($"CLI assistant {subcommand} leaked API key!");
    }

    private static async Task TestEvalGatePersistenceAndCliAsync()
    {
        string storeDir = TestTemp.NewDirectory("eval-gate-cli-");
        const string canaryKey = "sk-ant-cli-eval-404-canary-77889900";
        try
        {
            var store = new AssistantSettingsStore(storeDir);

            // 1. Round-trip a receipt WITH CaseResults (Passed + ModelFailure + TransportError) preserving ContentHash integrity.
            var suite = AssistantEvalSuite.GetSuiteDefinition();
            var allCases = suite.Where(i => !i.Reserved).SelectMany(i => i.Cases).ToArray();
            var caseResults = allCases.Select(c => c.CaseId switch
            {
                "c01-setup-seed" => AssistantEvalSuite.ScoreTransportFailure(c, "ASSISTANT-HTTP-404", "Provider returned HTTP 404: model not found", 88),
                "c06-valid-citation" => new AssistantEvalCaseResult(c.CaseId, c.ItemId, true, AssistantEvalCaseOutcomeKind.ModelFailure, false,
                    "unsupported-numeral", "Expected Shown, got Withheld (unsupported-numeral).", 140),
                _ => new AssistantEvalCaseResult(c.CaseId, c.ItemId, AssistantEvalSuite.SentToModelWhenLive(c),
                    AssistantEvalCaseOutcomeKind.Passed, true, null, "Validated as Shown.", 45)
            }).ToArray();

            var items = suite.Select(i =>
            {
                if (i.Reserved)
                    return new AssistantEvalItemResult(i.ItemId, i.Title, 0, 0, 0.0, i.Threshold, true, false);
                var ic = caseResults.Where(c => c.ItemId == i.ItemId).ToArray();
                int p = ic.Count(c => c.Passed);
                double r = ic.Length > 0 ? (double)p / ic.Length : 0.0;
                return new AssistantEvalItemResult(i.ItemId, i.Title, p, ic.Length, r, i.Threshold, false, ic.Length > 0 && r + 1e-12 >= i.Threshold);
            }).ToArray();

            var receipt = AssistantEvalSuite.BuildReceipt(
                AssistantProviderKind.Anthropic,
                "https://api.anthropic.com",
                "claude-fable-5-2",
                new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero),
                items,
                AssistantEvalMode.Live,
                caseResults: caseResults);

            var saveRes = await store.SaveSettingsAsync(AssistantSettings.CreateDefault() with { EvalReceipts = [receipt] });
            if (!saveRes.Succeeded)
                throw new Exception($"SaveSettingsAsync with CaseResults failed: {saveRes.Outcome} {saveRes.Code} {saveRes.Message}");

            var loaded = await store.LoadSettingsAsync();
            if (loaded.Outcome != "restored" || loaded.Settings.EvalReceipts.Count != 1)
                throw new Exception($"Reload with CaseResults failed: {loaded.Outcome}");

            var reloadedReceipt = loaded.Settings.EvalReceipts[0];
            if (!AssistantEvalSuite.VerifyReceiptIntegrity(reloadedReceipt))
                throw new Exception("Reloaded receipt with CaseResults failed VerifyReceiptIntegrity!");
            if (reloadedReceipt.CaseResults is null || reloadedReceipt.CaseResults.Count != caseResults.Length)
                throw new Exception($"Reloaded CaseResults count mismatch: {reloadedReceipt.CaseResults?.Count}");

            var elig = AssistantEvalSuite.CheckModelEligibility(loaded.Settings);
            if (elig.ProposalsEnabled || !elig.HasTransportError || elig.StatusLabel != AssistantEvalSuite.TransportErrorStatusLabel)
                throw new Exception($"Reloaded eligibility mismatch: enabled={elig.ProposalsEnabled}, transport={elig.HasTransportError}, label={elig.StatusLabel}");

            // 2. Backwards compatibility: legacy assistant.json WITHOUT caseResults property loads and verifies cleanly.
            var legacyReceipt = BuildPassingReceipt(AssistantProviderKind.Anthropic, "https://api.anthropic.com", "claude-fable-5-2");
            string legacyRoot = TestTemp.NewDirectory("eval-gate-legacy-");
            try
            {
                var legacyStore = new AssistantSettingsStore(legacyRoot);
                await legacyStore.SaveSettingsAsync(AssistantSettings.CreateDefault() with { EvalReceipts = [legacyReceipt] });
                string rawJson = await File.ReadAllTextAsync(legacyStore.SettingsPath);
                if (rawJson.Contains("caseResults", StringComparison.Ordinal))
                    throw new Exception("Legacy receipt without CaseResults should omit caseResults field.");
                var legacyLoaded = await legacyStore.LoadSettingsAsync();
                if (legacyLoaded.Outcome != "restored" || legacyLoaded.Settings.EvalReceipts[0].CaseResults is not null)
                    throw new Exception("Legacy receipt failed backwards-compatible load.");
                if (!AssistantEvalSuite.VerifyReceiptIntegrity(legacyLoaded.Settings.EvalReceipts[0]))
                    throw new Exception("Legacy receipt without CaseResults failed integrity check.");
                if (!AssistantEvalSuite.CheckModelEligibility(legacyLoaded.Settings).ProposalsEnabled)
                    throw new Exception("Passing legacy live receipt should enable proposals.");
            }
            finally
            {
                if (Directory.Exists(legacyRoot)) Directory.Delete(legacyRoot, recursive: true);
            }

            // 3. CLI assistant eval --live against a loopback HTTP 404 server -> JSON & text report transport error + caseResults, zero key leak.
            using var tcp = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            tcp.Start();
            int port = ((System.Net.IPEndPoint)tcp.LocalEndpoint).Port;
            tcp.Stop();
            string baseUrl = $"http://127.0.0.1:{port}";

            using var listener = new System.Net.HttpListener();
            listener.Prefixes.Add(baseUrl + "/");
            listener.Start();
            using var cts = new CancellationTokenSource();
            var serverTask = Task.Run(async () =>
            {
                while (!cts.IsCancellationRequested)
                {
                    System.Net.HttpListenerContext ctx;
                    try { ctx = await listener.GetContextAsync(); }
                    catch { break; }
                    byte[] body = Encoding.UTF8.GetBytes(
                        $$$"""{"type":"error","error":{"type":"not_found_error","message":"model not found {{{canaryKey}}}"}}""");
                    ctx.Response.StatusCode = 404;
                    ctx.Response.ContentType = "application/json";
                    ctx.Response.ContentLength64 = body.Length;
                    await ctx.Response.OutputStream.WriteAsync(body);
                    ctx.Response.Close();
                }
            });

            try
            {
                var creds = new CliTestCredentialStore();
                creds.WriteKey(AssistantProviderKind.Anthropic, canaryKey);
                string liveStoreDir = TestTemp.NewDirectory("eval-gate-cli-live-");
                try
                {
                    var liveStore = new AssistantSettingsStore(liveStoreDir);
                    await liveStore.SaveSettingsAsync(AssistantSettings.CreateDefault() with
                    {
                        ProviderKind = AssistantProviderKind.Anthropic,
                        EndpointUrl = baseUrl,
                        ModelId = "claude-sonnet-4-5",
                        TimeoutSeconds = 5
                    });

                    var jsonOut = new StringWriter();
                    int exitJson = await AssistantVerb.RunAsync(["assistant", "eval", "--live", "--store", liveStoreDir, "--json"], jsonOut, creds);
                    if (exitJson != 0) throw new Exception($"CLI live eval --json failed ({exitJson}): {jsonOut}");
                    string jsonText = jsonOut.ToString();
                    AssertNoKey(jsonText, canaryKey, "eval --live --json");

                    using (var doc = JsonDocument.Parse(jsonText))
                    {
                        var eligEl = doc.RootElement.GetProperty("eligibility");
                        if (eligEl.GetProperty("proposalsEnabled").GetBoolean())
                            throw new Exception("CLI 404 eval must keep proposalsEnabled == false");
                        if (!eligEl.GetProperty("hasTransportError").GetBoolean())
                            throw new Exception("CLI 404 eval must set hasTransportError == true");
                        if (eligEl.GetProperty("statusLabel").GetString() != AssistantEvalSuite.TransportErrorStatusLabel)
                            throw new Exception($"CLI 404 eval wrong statusLabel: {eligEl.GetProperty("statusLabel").GetString()}");
                        var codes = eligEl.GetProperty("transportErrorCodes").EnumerateArray().Select(e => e.GetString()).ToArray();
                        if (!codes.Contains("ASSISTANT-HTTP-404"))
                            throw new Exception("CLI 404 eval missing ASSISTANT-HTTP-404 in transportErrorCodes");
                        var casesEl = doc.RootElement.GetProperty("receipt").GetProperty("caseResults");
                        if (casesEl.GetArrayLength() < AssistantEvalSuite.LiveCaseCount)
                            throw new Exception("CLI 404 eval missing receipt.caseResults");
                        bool hasTransportCase = casesEl.EnumerateArray().Any(c =>
                            c.GetProperty("outcomeKind").GetString() == "TransportError" &&
                            c.GetProperty("errorCode").GetString() == "ASSISTANT-HTTP-404");
                        if (!hasTransportCase)
                            throw new Exception("CLI 404 eval caseResults missing TransportError ASSISTANT-HTTP-404 entry");
                    }

                    var textOut = new StringWriter();
                    int exitText = await AssistantVerb.RunAsync(["assistant", "eval", "--live", "--store", liveStoreDir], textOut, creds);
                    if (exitText != 0) throw new Exception($"CLI live eval text failed ({exitText}): {textOut}");
                    string text = textOut.ToString();
                    AssertNoKey(text, canaryKey, "eval --live text");
                    if (!text.Contains(AssistantEvalSuite.TransportErrorStatusLabel, StringComparison.Ordinal) ||
                        !text.Contains("ASSISTANT-HTTP-404", StringComparison.Ordinal))
                        throw new Exception($"CLI live eval text missing transport error details: {text}");
                }
                finally
                {
                    if (Directory.Exists(liveStoreDir)) Directory.Delete(liveStoreDir, recursive: true);
                }
            }
            finally
            {
                cts.Cancel();
                try { listener.Stop(); } catch { }
                try { listener.Close(); } catch { }
                try { await serverTask; } catch { }
            }
        }
        finally
        {
            if (Directory.Exists(storeDir)) Directory.Delete(storeDir, recursive: true);
        }
    }

    internal static AssistantModelEvalReceipt BuildPassingReceipt(AssistantProviderKind provider, string endpoint, string modelId)
    {
        var items = new List<AssistantEvalItemResult>();
        foreach (var def in AssistantEvalSuite.GetSuiteDefinition())
        {
            if (def.Reserved)
            {
                items.Add(new AssistantEvalItemResult(def.ItemId, def.Title, 0, 0, 0.0, def.Threshold, true, false));
                continue;
            }
            items.Add(new AssistantEvalItemResult(def.ItemId, def.Title, def.Cases.Count, def.Cases.Count, 1.0, def.Threshold, false, true));
        }
        return AssistantEvalSuite.BuildReceipt(provider, endpoint, modelId, DateTimeOffset.UtcNow, items, AssistantEvalMode.Live);
    }

    private static AssistantAuditEntry MakeAuditEntry(
        DateTimeOffset utc,
        string consentAction,
        string verdict,
        int? inTok,
        int? outTok) => new(
            RequestId: Guid.NewGuid().ToString("D"),
            TimestampUtc: utc,
            Area: AssistantArea.Setup,
            ProposalKind: AssistantProposalKind.SetupSeed,
            ProviderKind: AssistantProviderKind.Anthropic,
            EndpointOrigin: "https://api.anthropic.com",
            ModelId: "claude-sonnet-4-5",
            PayloadSha256: new string('a', 64),
            PromptUtf8Bytes: 256,
            ConsentAction: consentAction,
            Verdict: verdict,
            UsageInputTokens: inTok,
            UsageOutputTokens: outTok,
            DurationMs: 120,
            ErrorCode: null);

    private sealed class CliTestCredentialStore : ICredentialStore
    {
        private readonly Dictionary<AssistantProviderKind, string> secrets = new();
        public bool IsSupported => true;
        public bool HasKey(AssistantProviderKind providerKind) => secrets.ContainsKey(providerKind);
        public CredentialStoreResult ReadKey(AssistantProviderKind providerKind) =>
            secrets.TryGetValue(providerKind, out string? s)
                ? new(true, s, null, null)
                : new(false, null, "CRED-NOT-FOUND", "No API key stored.");
        public CredentialStoreResult WriteKey(AssistantProviderKind providerKind, string apiKey)
        {
            secrets[providerKind] = apiKey;
            return new(true, null, null, null);
        }
        public CredentialStoreResult DeleteKey(AssistantProviderKind providerKind)
        {
            secrets.Remove(providerKind);
            return new(true, null, null, null);
        }
    }
}

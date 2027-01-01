using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.Studio;
using CfdWorkbench.Tests.Shared;
using static CfdWorkbench.Desktop.Tests.ExportTests;
using static CfdWorkbench.Desktop.Tests.StudioVerdictTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>Each figure belongs to one question: the wing, the brief and the point that it was worked out for. What a surface shows or a file holds answers the question on the screen, or nothing.</summary>
internal static class StudioVerdictQuestionTests
{
    private const string First = "/wing brief 90 kg rider, 10 to 18 kn, water 22 °C", Other = "/wing brief 80 kg rider, cruise 12 kn, water 15 °C", ByFlags = "/wing brief --speeds-kn 16";

    /// <summary>What tells one question from another on every surface.</summary>
    private sealed record Asked(double Knots, double Celsius, double Kilograms);

    private static readonly Asked OfFirst = new(13.5, 22, 90), OfOther = new(12, 15, 80), OfFlags = new(16, 22, 90);

    public static void Run()
    {
        // One table, in parts so that no check takes a large share of the limit of a suite.
        foreach (var (part, acts) in Acts.Chunk(3).Index())
            DesktopChecks.Check($"StudioVerdict_EachSurfaceAnswersTheQuestionOnTheScreen_{part + 1}", () => EachAct(acts));
        DesktopChecks.Check("StudioVerdict_TheAssistantIsAskedAndAnswersForOneQuestion", Assistant);
        StudioVerdictCells.Run();
    }

    private static readonly (string Name, Action<WorkbenchController, StudioWorkspaceView, Action<Asked?, string>> Walk)[] Acts =
    [
        ("edit, then undo", (controller, studio, look) =>
        {
            look(OfFirst, "before the edit");
            Do(studio, "/edit tip-chord 44mm");
            look(OfFirst, "after the edit");
            Require(studio.ExecuteUndo(), "undo");
            look(OfFirst, "after the undo");
        }),
        ("another speed by flags, then the cached brief", (controller, studio, look) =>
        {
            Do(studio, ByFlags);
            look(OfFlags, "after the flags");
            Do(studio, "/wing brief --speeds-kn 12");
            look(OfFlags with { Knots = 12 }, "after other flags");
            Do(studio, ByFlags);
            look(OfFlags, "after the cached brief");
        }),
        ("another brief", (controller, studio, look) =>
        {
            Do(studio, Other);
            look(OfOther, "after the other brief");
            Do(studio, First);
            look(OfFirst, "after the first brief came back");
        }),
        ("a kit weight beside the rider's", (controller, studio, look) =>
        {
            Do(studio, "/wing brief --mass-kg 90 --kit-kg 8 --speeds-kn 16");
            Require(Math.Abs(studio.ActiveWingBrief!.LoadN - 98 * GoalStateVersion.StandardGravity) < 1e-6, "the compiled brief carries 98 kg");
            look(OfFlags with { Kilograms = 98 }, "after the kit");
        }),
        ("another wing", (controller, studio, look) =>
        {
            Do(studio, "/seed surf --acknowledge-flagged");
            look(null, "after another seed");
            string hash = controller.Inspection!.Authored.Binding.SurfaceHash!;
            Require(studio.LatestLocalEvaluation?.SurfaceHash == hash && studio.Viewport.Bundle?.Provenance.SurfaceHash == hash, "the verdict and the preview are of the other wing");
        }),
        ("close", (controller, studio, look) =>
        {
            Do(studio, "/edit tip-chord 44mm");
            controller.CloseFoil();
            studio.SyncFromController();
            StudioDesktopTests.WaitIdle(controller, studio);
            Require(studio is { LatestLocalEvaluation: null, LatestNarrative: null, Viewport.Bundle: null } && Texts(studio, "VerdictGoalRows").Length == 0 && Texts(studio, "VerdictActionsPanel").Length == 0, "a closed wing leaves no figure");
        }),
        ("two requests, the first superseded", (controller, studio, look) =>
        {
            StudioWorkspaceView.ForgetVerdicts();
            Do(studio, Other);
            var superseded = studio.ExecuteCommandAsync("/verdict --offline");
            Do(studio, ByFlags);
            var outcome = Wait(superseded);
            Require(!outcome.Succeeded && !outcome.ReceiptLine.Contains("Updated", StringComparison.Ordinal), "a superseded /verdict says: " + outcome.ReceiptLine);
            look(OfFlags with { Kilograms = 80, Celsius = 15 }, "after the second request");
            outcome = Wait(studio.ExecuteCommandAsync("/verdict --offline"));
            Require(outcome.Succeeded, "a /verdict that stands: " + outcome.ReceiptLine);
        }),
        ("the older answer comes last", (controller, studio, look) =>
        {
            StudioWorkspaceView.ForgetVerdicts();
            using var gate = new ManualResetEventSlim();
            int asked = 0;
            var older = Task.CompletedTask;
            studio.WorkVerdict = (request, another, _) =>
            {
                if (Interlocked.Increment(ref asked) == 1) gate.Wait(TimeSpan.FromSeconds(30));
                return StudioLocalPoint.Work(request, another);   // it does not hear that it was cancelled
            };
            Do(studio, Other);
            older = studio.VerdictWork;
            Do(studio, First);
            for (var clock = Stopwatch.StartNew(); studio.IsWorkingOutVerdict && clock.Elapsed.TotalSeconds < 30; Thread.Sleep(2)) Dispatcher.UIThread.RunJobs();
            gate.Set();
            for (var clock = Stopwatch.StartNew(); !older.IsCompleted && clock.Elapsed.TotalSeconds < 30; Thread.Sleep(2)) Dispatcher.UIThread.RunJobs();
            look(OfFirst, "after the older answer");
        }),
        ("a decision keeps the figures of its own act", (controller, studio, look) =>
        {
            StudioWorkspaceView.ForgetVerdicts();
            Do(studio, "/edit tip-chord 44mm");
            Do(studio, ByFlags);
            look(OfFlags, "after the flags");
            var edit = controller.ActiveSession.ReadStudioSession()!.Decisions!.Last(d => d.DecisionKind == "edit");
            double? speed = edit.KeyMetrics?.FirstOrDefault(m => m.Name == "Speed")?.Value;
            Require(speed is null || Math.Abs(speed.Value - OfFirst.Knots) < 0.05, $"the edit at {OfFirst.Knots} kn holds the figures at {speed} kn");
            Require(speed is not null || string.Join("\n", StudioExplainBuilder.DecisionLines(edit)).Contains("not computed", StringComparison.Ordinal), "a decision without figures says nothing about them");
        }),
        ("a decision gets its figures when the run ends", (controller, studio, look) =>
        {
            StudioWorkspaceView.ForgetVerdicts();
            Do(studio, "/edit tip-chord 44mm");
            look(OfFirst, "after the edit");
            var edit = controller.ActiveSession.ReadStudioSession()!.Decisions!.Last(d => d.DecisionKind == "edit");
            Require(edit.KeyMetrics?.Any(m => m.Name == "Speed" && Math.Abs(m.Value - OfFirst.Knots) < 0.05) == true, "the edit has the figures of its own point");
            Require(edit.KeyMetrics!.All(m => m.Name != "Takeoff"), "the lowest speed is not a takeoff speed");
            foreach (StudioExplainScalarFact[] older in new StudioExplainScalarFact[][] { [new("Lift", 883, "N", "local"), new("Takeoff", 8, "kn", "local")], [new("Speed", 13.5, "kn", "local"), new("Takeoff", 8, "kn", "local")] })
            {
                string stored = string.Join("\n", StudioExplainBuilder.DecisionLines(edit with { KeyMetrics = older }));
                Require(stored.Contains("Takeoff 8 kn, by an earlier method", StringComparison.Ordinal) && !stored.Contains("Lowest speed 8", StringComparison.Ordinal), "a takeoff estimate of an older project: " + stored);
            }
        }),
        ("a refusal", (controller, studio, look) => Fails(controller, studio, new ContractError("STU-LOCAL-INPUT", "The accepted foil does not parse."), "The accepted foil does not parse.")),
        ("an error that nobody expected", (controller, studio, look) => Fails(controller, studio, new InvalidOperationException("index 7 of 3"), null)),
    ];

    private static void Fails(WorkbenchController controller, StudioWorkspaceView studio, Exception error, string? reason)
    {
        StudioWorkspaceView.ForgetVerdicts();
        studio.WorkVerdict = (_, _, _) => throw error;
        Do(studio, Other);
        var outcome = Wait(studio.ExecuteCommandAsync("/verdict --offline"));
        StudioDesktopTests.WaitIdle(controller, studio);
        Require(!outcome.Succeeded && !outcome.ReceiptLine.Contains("Updated", StringComparison.Ordinal), "a failed /verdict says: " + outcome.ReceiptLine);
        Require(reason is null || outcome.ReceiptLine.Contains(reason, StringComparison.Ordinal), "the reason: " + outcome.ReceiptLine);
        string shown = string.Join("\n", Texts(studio, "VerdictSurface"));
        Require(!shown.Contains("Open or seed", StringComparison.Ordinal) && shown.Contains("could not be worked out", StringComparison.Ordinal), "the surface after a failure: " + shown);
        Require(studio.LatestLocalEvaluation is null && studio.Viewport.Bundle is null, "no figure of the older brief stands after a failure");
        studio.WorkVerdict = StudioLocalPoint.Work;
        outcome = Wait(studio.ExecuteCommandAsync("/verdict --offline"));
        Require(outcome.Succeeded, "asked again, it stands: " + outcome.ReceiptLine);
    }

    private static void EachAct(IEnumerable<(string Name, Action<WorkbenchController, StudioWorkspaceView, Action<Asked?, string>> Walk)> acts)
    {
        var wrong = new List<string>();
        foreach (var (name, walk) in acts)
        {
            int before = wrong.Count;
            try
            {
                WithSeed("90 kg rider, 10 to 18 kn, water 22 °C", (controller, studio) =>
                {
                    studio.SetRightSurface(StudioRightSurface.Verdict);
                    walk(controller, studio, (asked, when) =>
                    {
                        if (asked is not null) wrong.AddRange(Strangers(studio, asked, settled: false).Select(w => $"{name}, {when}, at once: {w}"));
                        StudioDesktopTests.WaitIdle(controller, studio);
                        if (asked is not null) wrong.AddRange(Strangers(studio, asked, settled: true).Select(w => $"{name}, {when}: {w}"));
                    });
                });
            }
            catch (Exception error) when (error is InvalidOperationException or TimeoutException) { wrong.Add($"{name}: {error.Message}"); }
            Console.WriteLine($"ROW {name}: {(wrong.Count == before ? "ok" : $"{wrong.Count - before} wrong")}");
        }
        Require(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>The surfaces that answer another question than the one on the screen. Before the verdict stands a surface may show nothing; settled, it shows the answer.</summary>
    private static IEnumerable<string> Strangers(StudioWorkspaceView studio, Asked asked, bool settled)
    {
        Dispatcher.UIThread.RunJobs();
        string Kn(double v) => FormattableString.Invariant($"{v:0.##} kn");
        var wrong = new List<string>();
        void Look(string surface, string shown, bool answers)
        {
            if (shown.Length == 0 ? settled : !answers) wrong.Add($"{surface} shows \"{shown}\" for {asked}");
        }
        string Of(string name) => string.Join("\n", Texts(studio, name));
        string line = studio.FindControl<TextBlock>("VerdictPointText") is { IsVisible: true, Text: { } text } ? text : "";
        string load = FormattableString.Invariant($"carries {asked.Kilograms:0.##} kg");
        Look("the point line", line, line.StartsWith(Kn(asked.Knots), StringComparison.Ordinal) && line.EndsWith(FormattableString.Invariant($"{asked.Celsius} °C"), StringComparison.Ordinal) && line.Contains(load, StringComparison.Ordinal));
        string rows = Of("VerdictGoalRows");
        Look("the rows", rows, rows.Contains(load, StringComparison.Ordinal));
        string actions = Of("VerdictActionsPanel");
        Look("the actions", actions, studio.LatestNarrative is { } told && told.ProposedNextActions.All(a => actions.Contains(a.Title, StringComparison.Ordinal)));
        string card = Of("RevisionScorecardPanel"), newtons = FormattableString.Invariant($"{asked.Kilograms * GoalStateVersion.StandardGravity:0} N");
        if (settled) Look("the scorecard", card, card.Contains($"(load {newtons})", StringComparison.Ordinal));
        else if (card.Contains("(load ", StringComparison.Ordinal)) Look("the scorecard", card, card.Contains($"(load {newtons})", StringComparison.Ordinal));
        var flow = studio.Viewport.Bundle;
        Look("the preview", flow is null ? "" : FormattableString.Invariant($"{flow.Provenance.SpeedMps / DisciplinePresets.KnotsToMps:0.##} kn, {flow.Provenance.WaterRhoKgPerM3:0.00} kg/m3"),
            flow is not null && Math.Abs(flow.Provenance.SpeedMps / DisciplinePresets.KnotsToMps - asked.Knots) < 0.02 && Math.Abs(flow.Provenance.WaterRhoKgPerM3 - WaterTable.At(asked.Celsius, OperatingPoints.SaltSalinityGPerKg).Rho) < 0.01);
        if (studio.LatestLocalEvaluation is { Point: { } at } local)
            Look("the verdict", Kn(at.SpeedKn), Math.Abs(at.SpeedKn - asked.Knots) < 0.05 && Math.Abs(at.Load!.Newtons - asked.Kilograms * GoalStateVersion.StandardGravity) < 0.01);
        else if (settled) wrong.Add("no verdict stands");
        if (!settled) return wrong;
        studio.SetRightSurface(StudioRightSurface.Table);
        string table = Of("TableComparisonRows");
        Look("the table", table, table.Contains(FormattableString.Invariant($"Local: {studio.LatestLocalEvaluation?.GlideLd:0.0}, drag"), StringComparison.Ordinal) && table.Contains(FormattableString.Invariant($"{studio.LatestLocalEvaluation?.TakeoffKnots:0.0} kn"), StringComparison.Ordinal));
        studio.SetRightSurface(StudioRightSurface.Verdict);
        string told2 = Do(studio, "/analyze").ReceiptLine;
        Look("/analyze", told2, told2.Contains($"Accepted foil at {Kn(asked.Knots)}", StringComparison.Ordinal) && told2.Contains(line, StringComparison.Ordinal));
        return wrong;
    }

    /// <summary>A request to the assistant holds the figures of one question. When that is no longer the one on the screen, nothing is sent, and an answer that stands or arrives is not shown for another.</summary>
    private static void Assistant()
    {
        int requests = 0;
        using var hold = new SemaphoreSlim(0);
        bool wait = false;
        using var server = LoopbackServer.Start(async ctx =>
        {
            using (var reader = new StreamReader(ctx.Request.InputStream, System.Text.Encoding.UTF8)) await reader.ReadToEndAsync();
            Interlocked.Increment(ref requests);
            if (Volatile.Read(ref wait)) await hold.WaitAsync(TimeSpan.FromSeconds(30));
            await LoopbackServer.WriteJsonAsync(ctx.Response, 200, LoopbackReply.AnthropicText("{\"kind\":\"contextual-qa\",\"text\":\"The wing glides well at its cruise speed.\",\"citations\":[\"kb:analysis-cavitation-screen\"]}").Body);
        });
        WithSeed("90 kg rider, 10 to 18 kn, water 22 °C", (controller, studio) =>
        {
            const string prose = "The wing glides well at its cruise speed.";
            var provider = new ProviderProfile(AssistantProviderKind.Anthropic, true, server.BaseUrl, FrontierModelId.DefaultFor(AssistantProviderKind.Anthropic));
            var items = AssistantEvalSuite.GetSuiteDefinition().Select(d => d.Reserved ? new AssistantEvalItemResult(d.ItemId, d.Title, 0, 0, 0.0, d.Threshold, true, false)
                : new AssistantEvalItemResult(d.ItemId, d.Title, d.Cases.Count, d.Cases.Count, 1.0, d.Threshold, false, true)).ToArray();
            Require(controller.Assistant.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-verdict-loopback-key").Succeeded, "the key");
            Require(Wait(controller.Assistant.SaveSettingsAsync(new AssistantSettings(AssistantSettings.FormatId, AssistantSettings.CurrentVersion, [provider], AssistantProviderKind.Anthropic, [], AssistantProviderKind.Anthropic,
                [AssistantEvalSuite.BuildReceipt(provider.ProviderKind, provider.EndpointUrl, provider.FrontierModelId, DateTimeOffset.UtcNow, items, AssistantEvalMode.Live)]))).Succeeded, "the settings");
            var card = studio.FindControl<Border>("ByokConsentCard")!;
            var send = studio.FindControl<Button>("ByokConsentSendButton")!;
            string Summary() => studio.FindControl<TextBlock>("VerdictSummaryText")!.Text ?? "";
            void Idle() => StudioDesktopTests.WaitIdle(controller, studio);
            void Ask(string command = "/verdict")
            {
                Do(studio, command);
                Idle();
                Require(card.IsVisible, command + " asks for consent");
            }
            void Confirm()
            {
                send.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, send));
                StudioDesktopTests.WaitIdle(controller, studio);
            }
            void PumpUntil(Func<bool> met) { for (var clock = Stopwatch.StartNew(); !met() && clock.Elapsed.TotalSeconds < 20; Thread.Sleep(2)) Dispatcher.UIThread.RunJobs(); }
            var wrong = new List<string>();
            void Want(bool condition, string message) { if (!condition) wrong.Add(message); }

            var flow = StudioDesktopTests.BuildSampleFlowBundle(controller.Inspection!.Authored.Binding.SurfaceHash!);
            studio.LoadFlowBundle(flow);
            Ask();
            Confirm();
            Require(Summary() == prose && requests == 1, $"the summary of the assistant stands after {requests} requests: {Summary()}");
            studio.SetRightSurface(StudioRightSurface.Verdict);
            studio.LoadFlowBundle(flow with { ContentHash = new string('d', 64), Provenance = flow.Provenance with { RunId = "run-studio-other", SpeedMps = 9 } });
            Idle();
            Want(Summary() != prose, "the summary of one solved point stands for another");
            studio.LoadFlowBundle(flow);
            Idle();
            Want(Summary() == prose, "the summary is there again with its own point");

            foreach (string command in new[] { "/verdict", "/explain tip" })
            {
                foreach (var (name, change) in new (string, Action)[]
                {
                    ("another solved point", () => studio.LoadFlowBundle(flow with { ContentHash = Guid.NewGuid().ToString("N").PadRight(64, 'e') })),
                    ("another speed", () => Do(studio, studio.ActiveWingBrief!.OperatingTargets.Count == 1 && studio.ActiveWingBrief.OperatingTargets[0].SpeedKn == 16 ? "/wing brief --speeds-kn 12" : ByFlags)),
                })
                {
                    Ask(command);
                    int before = requests;
                    change();
                    Confirm();
                    Want(requests == before && !card.IsVisible, $"{command}, then {name}: {requests - before} requests were sent, the card is {(card.IsVisible ? "open" : "closed")}");

                    if (name == "another speed") continue;   // no command is taken while a request is out
                    Ask(command);
                    Volatile.Write(ref wait, true);
                    send.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, send));
                    PumpUntil(() => studio.IsSubmittingCommand && Volatile.Read(ref requests) > before);
                    string stream = studio.StreamText;
                    change();
                    Volatile.Write(ref wait, false);
                    hold.Release();
                    Idle();
                    Want(!studio.StreamText[stream.Length..].Contains(prose, StringComparison.Ordinal) && Summary() != prose, $"{command}, sent, then {name}: the answer stands for the new question");
                }
            }
            Require(wrong.Count == 0, string.Join("\n", wrong));
        });
    }
}

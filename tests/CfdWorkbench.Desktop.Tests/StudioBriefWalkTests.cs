using System.Globalization;
using System.Text.Json;
using CfdWorkbench.Analysis.WingDesign;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Notebook;
using CfdWorkbench.Desktop.Studio;
using static CfdWorkbench.Desktop.Tests.ExportTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// CN r4, step 0: no brief is changed in silence. One walk over the whole path of a brief, from the typed text to the compiled
/// brief, the consent, the packet and the stored document. Each stated value is found unchanged, or the receipt names it.
/// </summary>
public static class StudioBriefWalkTests
{
    /// <summary>One stated value: the words as typed, and the value in SI (speeds in kn). Null: nothing in the brief can hold it.</summary>
    private sealed record Stated(string Words, string Field, double? Value);

    private sealed record Brief(string Text, double[] Speeds, params Stated[] Values);

    private const double G = 9.80665;

    private static Brief[] Briefs() =>
    [
        new(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Self())!, "..", "fixtures", "wing-brief", "human-prompt-2026-12-30.txt")), [10, 20],
            new("90kg", "load", 98 * G), new("22 degree Celsius", "water", 22), new("under 950mm", "span", 0.95), new("around 115mm", "root", 0.115),
            new("above 8.5", "", null), new("no more than 11", "", null), new("700cm2", "", null), new("900 cm2", "", null), new("less than 20%", "taper", 0.20),
            new("85L", "", null), new("15kts to 25kts", "", null)),
        new("90 kg rider, span under 940 mm, area 800 cm2, speeds 10, 14 and 22 kn, tip chord 15% of root", [10, 14, 22],
            new("90 kg", "load", 90 * G), new("940 mm", "span", 0.94), new("800 cm2", "area", 0.08), new("15%", "taper", 0.15)),
        new("85kg rider, 11 kg kit, speeds 10, 16, 22 kn, max span 1050 mm, area 1050 cm2", [10, 16, 22],
            new("85kg", "load", 96 * G), new("1050 mm", "span", 1.05), new("1050 cm2", "area", 0.105)),
        new("80 kg rider, foil at 8, 12, 16 and 20 kn, span 900 mm, area 850 cm2", [8, 12, 16, 20],
            new("80 kg", "load", 80 * G), new("900 mm", "span", 0.9), new("850 cm2", "area", 0.085)),
        new("95 kg rider, 10 to 20 kn, area 1200 cm2, span 1.05 m", [10, 20],
            new("95 kg", "load", 95 * G), new("1.05 m", "span", 1.05), new("1200 cm2", "area", 0.12)),
        new("90 kg rider, 12 kn, area 900 cm2, span 950 mm", [12],
            new("90 kg", "load", 90 * G), new("950 mm", "span", 0.95), new("900 cm2", "area", 0.09)),
        new("90,5 kg rider, 6,5 kg kit, speeds 9,5 to 19,5 kn, span under 0,95 m, area 800 cm2", [9.5, 19.5],
            new("90,5 kg", "load", 97 * G), new("0,95 m", "span", 0.95), new("800 cm2", "area", 0.08)),
        new("fresh water at 18 °C, 75 kg rider, depth 0.6 m, area 900 cm2, span 1000 mm, 9 to 17 kn", [9, 17],
            new("75 kg", "load", 75 * G), new("18 °C", "water", 18), new("0.6 m", "depth", 0.6), new("1000 mm", "span", 1.0), new("900 cm2", "area", 0.09)),
        new("90 kg rider, AR 9, 10 to 20 kn, area 800 cm2", [10, 20],
            new("90 kg", "load", 90 * G), new("AR 9", "ar", 9), new("800 cm2", "area", 0.08)),
        new("90 kg rider, root chord 115 mm, 950 mm span, 10, 15 and 20 kn", [10, 15, 20],
            new("90 kg", "load", 90 * G), new("115 mm", "root", 0.115), new("950 mm", "span", 0.95)),
        new("90 kg rider, span between 900 mm and 1 m, area between 700 and 900 cm2, root thickness 13 %, 10 to 25 kn", [10, 25],
            new("90 kg", "load", 90 * G), new("900 mm", "", null), new("1 m", "span", 1.0), new("700", "", null), new("900 cm2", "", null), new("13 %", "thickness", 13))
    ];

    private static string Self([System.Runtime.CompilerServices.CallerFilePath] string self = "") => self;

    public static void Run()
    {
        DesktopChecks.Check("WingBrief_NothingStatedChangesInSilence", NothingInSilence);
        DesktopChecks.Check("WingBrief_AddedSpeedIsMarked", AddedSpeedIsMarked);
        DesktopChecks.Check("WingBrief_NotAssessedSpeedNamesItsCause", NotAssessedNamesItsCause);
        DesktopChecks.Check("WingBrief_LowTaperStays", LowTaperStays);
        foreach (var (name, act) in Paths)
            DesktopChecks.Check("WingBrief_RefusedBriefChangesNothing_" + name, () => RefusedChangesNothing(act));
        DesktopChecks.Check("WingBrief_RefusedBriefChangesNothing_restart", RefusedChangesNothingAfterRestart);
        DesktopChecks.Check("WingBrief_OldProjectTakesTheLastWords", () => OldProject(wordsLast: true));
        DesktopChecks.Check("WingBrief_OldProjectTakesTheLastWords_command", () => OldProject(wordsLast: false));
    }

    private static void NothingInSilence()
    {
        var wrong = new List<string>();
        int n = 0;
        foreach (var brief in Briefs())
        {
            string name = $"brief {++n}";
            StudioWingCouncilTests.InGreenfieldStudio((controller, studio) =>
            {
                StudioWingCouncilTests.SeedThreeEvaluatedProviders(controller.Assistant);
                // The test prompt goes through the real council. The others share one baseline, which is no part of a brief.
                if (n > 1) studio.MultiModelRigorCouncil = PacketOnly.Value;
                // A slash command is one line.
                var outcome = Wait(studio.ExecuteCommandAsync("/wing brief " + brief.Text.ReplaceLineEndings(" ")));
                if (!outcome.Succeeded || studio.ActiveWingBrief is not { } compiled)
                {
                    wrong.Add($"{name}: refused: {outcome.ReceiptLine}");
                    return;
                }
                string receipt = outcome.ReceiptLine;
                double[] speeds = [.. compiled.OperatingTargets.Select(t => t.SpeedKn)];
                foreach (double kn in brief.Speeds)
                    if (!speeds.Contains(kn)) wrong.Add($"{name}: the stated {kn:0.##} kn is gone, computed at {string.Join(", ", speeds)}");
                foreach (var stated in brief.Values)
                {
                    if (Same(Compiled(compiled, stated.Field), stated.Value) || Named(receipt, stated.Words)) continue;
                    wrong.Add($"{name}: \"{stated.Words}\" became {Compiled(compiled, stated.Field)?.ToString("0.####", CultureInfo.InvariantCulture) ?? "nothing"} and the receipt does not name it");
                }

                // The consent and its packet.
                Wait(studio.ExecuteCommandAsync("/wing council"));
                StudioDesktopTests.WaitIdle(controller, studio);
                if (studio.GetLogicalDescendants().OfType<CouncilConsentCard>().SingleOrDefault() is not { } card) { wrong.Add($"{name}: no consent is asked"); return; }
                card.ShowPacketButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, card.ShowPacketButton));
                StudioDesktopTests.WaitIdle(controller, studio);
                string packetText = card.PacketPreviewBox.Text!;
                using var packet = JsonDocument.Parse(packetText);
                var fields = packet.RootElement.GetProperty("brief");
                double[] sent = [.. fields.GetProperty("operatingTargets").EnumerateArray().Select(t => t.GetProperty("speedKn").GetDouble())];
                if (!sent.SequenceEqual(speeds)) wrong.Add($"{name}: the packet has the speeds {string.Join(", ", sent)}, the brief {string.Join(", ", speeds)}");
                foreach (var (key, value) in new[] { ("loadN", compiled.LoadN), ("depthM", compiled.DepthM), ("maxSpanM", compiled.MaxSpanM), ("targetAreaM2", compiled.TargetAreaM2) })
                    if (Math.Abs(fields.GetProperty(key).GetDouble() / value - 1) > 5e-4) wrong.Add($"{name}: the packet has another {key}");

                // The stored document says what the brief says.
                var document = studio.ActiveFoilReq!;
                foreach (var (field, stored) in new[]
                {
                    ("span", Metres(document.FindConstraint("max_span")?.Quantity)), ("taper", document.FindConstraint("taper")?.Quantity?.Value),
                    ("water", document.Water.Temp.Value), ("depth", Metres(document.Water.DepthRef))
                })
                    if (brief.Values.FirstOrDefault(v => v.Field == field) is { } value && !Same(stored, value.Value))
                        wrong.Add($"{name}: \"{value.Words}\" is stored as {stored?.ToString("0.####", CultureInfo.InvariantCulture) ?? "nothing"}");
            });
        }
        Require(wrong.Count == 0, $"{wrong.Count} stated values change in silence:\n  " + string.Join("\n  ", wrong));
    }

    private static readonly Lazy<PacketOnlyCouncil> PacketOnly = new(() => new());

    /// <summary>The real packet of each brief over one measured baseline. The baseline costs 18 s in Debug and does not depend on the words.</summary>
    private sealed class PacketOnlyCouncil : IMultiModelRigorCouncil
    {
        private readonly CouncilContextPacketBuilder builder;
        private readonly WingStrategyReport baseline;
        private readonly WingGoalSeekReport measured;

        public PacketOnlyCouncil()
        {
            var envelopes = new CatalogEnvelopeEvaluator();
            builder = new(envelopes);
            var brief = WingBriefCompiler.Compile(new WingBriefRequest("downwind", 1050, null, null, [9.5, 14, 19.5]));
            baseline = new OfflineWingStrategist(envelopes).Strategize(brief, candidateCount: 2);
            measured = new GoalSeekCouncilMeasurer().Measure(new WingGoalSeekRequest(brief, baseline with { Candidates = [baseline.Candidates[0]] }, 1, 300, 42), default);
        }

        public Task<CouncilBatchConsent> PreviewAsync(WingDesignBrief brief, IReadOnlyList<CouncilSeatSpec> seats, AssistantProviderKind coordinator, int seed, CouncilMode mode, CancellationToken ct) =>
            Task.FromResult(new CouncilBatchConsent("walk", builder.Build(brief, baseline, measured, seed, mode, CouncilStageTemplates.Versions, ct), seats, coordinator, CouncilStageTemplates.Versions, mode));

        public Task<WingCouncilReport> RunAsync(CouncilBatchConsent accepted, IProgress<CouncilProgressUpdate>? progress = null, CancellationToken ct = default) =>
            throw new InvalidOperationException("The walk sends nothing.");
    }

    /// <summary>The receipt names a value when one of its lines holds the words as typed and says what became of them.</summary>
    private static bool Named(string receipt, string words) => receipt.Split('\n').Any(line =>
        line.StartsWith("Stated", StringComparison.Ordinal) && line.Contains(words, StringComparison.Ordinal));

    private static double? Compiled(WingDesignBrief b, string field) => field switch
    {
        "load" => b.LoadN, "span" => b.MaxSpanM, "area" => b.TargetAreaM2, "ar" => b.AspectRatio, "taper" => b.EstimatedTaper,
        "depth" => b.DepthM, "water" => b.Water.TemperatureC, "root" => b.EstimatedRootChordM, "thickness" => b.TargetRootThicknessPercent, _ => null
    };

    private static bool Same(double? actual, double? expected) => actual is { } a && expected is { } e && Math.Abs(a - e) <= 1e-9 * Math.Max(1, Math.Abs(e));

    private static double? Metres(CfdWorkbench.Core.Notebook.FoilReqQty? q) => q is not null && q.TryToMeters(out double m) ? m : null;

    /// <summary>Ruling 417: at 22 °C the test prompt is computed at 10, 15 (added) and 20 kn.</summary>
    private static void AddedSpeedIsMarked() => StudioWingCouncilTests.InGreenfieldStudio((_, studio) =>
    {
        string receipt = Wait(studio.ExecuteCommandAsync("/wing brief " + Briefs()[0].Text.ReplaceLineEndings(" "))).ReceiptLine;
        double[] speeds = [.. studio.ActiveWingBrief!.OperatingTargets.Select(t => t.SpeedKn)];
        Require(speeds.SequenceEqual([10.0, 15.0, 20.0]), "the speeds are 10, 15 and 20 kn: " + string.Join(", ", speeds));
        string[] lines = receipt.Split('\n');
        Require(lines.Any(l => l.Contains("15", StringComparison.Ordinal) && l.Contains("added by Workbench", StringComparison.Ordinal)), "15 kn is marked as added: " + receipt);
        Require(!lines.Any(l => l.Contains("added by Workbench", StringComparison.Ordinal) && (l.TrimStart().StartsWith("10", StringComparison.Ordinal) || l.TrimStart().StartsWith("20", StringComparison.Ordinal))),
            "a stated speed is not: " + receipt);
    });

    /// <summary>A root of 115 mm at 20 kn in 22 °C water is above the range of the section data. The speed stays, and the cause is said.</summary>
    private static void NotAssessedNamesItsCause() => StudioWingCouncilTests.InGreenfieldStudio((_, studio) =>
    {
        string receipt = Wait(studio.ExecuteCommandAsync(
            "/wing brief 90kg rider in 22 degree Celsius sea water --speeds-kn 10,15,20 --max-span-m 0.93 --area-cm2 895.70625 --taper 0.35")).ReceiptLine;
        double[] speeds = [.. studio.ActiveWingBrief!.OperatingTargets.Select(t => t.SpeedKn)];
        Require(speeds.SequenceEqual([10.0, 15.0, 20.0]), "the typed speeds stay: " + string.Join(", ", speeds));
        Require(receipt.Split('\n').Any(l => l.Contains("20", StringComparison.Ordinal) && l.Contains("not assessed", StringComparison.Ordinal) && l.Contains("Reynolds", StringComparison.Ordinal)),
            "20 kn reads not assessed with its cause: " + receipt);
    });

    private static void LowTaperStays() => StudioWingCouncilTests.InGreenfieldStudio((_, studio) =>
    {
        string receipt = Wait(studio.ExecuteCommandAsync("/wing brief 90 kg rider, area 600 cm2, span under 950mm, tip chord 3% of root, speeds 10, 14, 18 kn")).ReceiptLine;
        Require(studio.ActiveWingBrief!.EstimatedTaper == 0.03, $"the stated 3 % stays: {studio.ActiveWingBrief.EstimatedTaper}");
        Require(receipt.Contains("tip", StringComparison.OrdinalIgnoreCase) && receipt.Contains("the tip is under the checked range", StringComparison.Ordinal), "and the tip's Reynolds number is said to be under the range: " + receipt);
    });

    // Each of these passes the gate for the water and fails a later limit, or cannot be read.
    private static readonly string[] Refused =
    [
        "80 kg rider in sea water at 25 °C, span under 700 mm, area 1200 cm2, AR above 10",
        "80 kg rider in sea water at 25 °C, span under 700 m, area 900 cm2",
        "80 kg rider in sea water at 25 °C, span under 1,000 m",
        "80 kg rider in sea water at 25 °C, area under 9 cm2"
    ];

    private static readonly (string Name, Func<WorkbenchController, StudioWorkspaceView, string, string?> Act)[] Paths =
    [
        ("command", (_, studio, text) => Wait(studio.ExecuteCommandAsync("/wing brief " + text)).RefusalCode),
        ("run", (controller, studio, text) => { var o = Wait(studio.ExecuteCommandAsync("/wing run " + text)); StudioDesktopTests.WaitIdle(controller, studio); return o.RefusalCode; }),
        ("council", (controller, studio, text) => { var o = Wait(studio.ExecuteCommandAsync("/wing council " + text)); StudioDesktopTests.WaitIdle(controller, studio); return o.RefusalCode; }),
        ("free_text", (controller, studio, text) =>
        {
            var o = Wait(studio.ExecuteCommandAsync("Create a new wing for an " + text));
            StudioDesktopTests.WaitIdle(controller, studio);
            return o.RefusalCode;
        }),
        ("question", (_, studio, text) => { studio.SetUxState(StudioUxState.Grilling); return Wait(studio.ExecuteCommandAsync(text)).RefusalCode; }),
        ("edit_question", (_, studio, text) =>
        {
            Require(Wait(studio.ExecuteCommandAsync("make the span wider")).Succeeded && studio.FindControl<Border>("EditGrillCard")!.IsVisible, "Setup: a question is open");
            return Wait(studio.ExecuteCommandAsync(text)).RefusalCode;
        }),
        ("other_goal", (_, studio, text) =>
        {
            StudioCommandOutcome? last = null;
            studio.OnCommandExecuted += o => last = o;
            studio.FindControl<InfeasibleGrillCard>("StudioInfeasibleGrillCard")!.OnAdjustmentCommitted!(new InfeasibleGrillAdjustment("Other goal", [], null!, "/wing brief", [], text));
            return last?.RefusalCode;
        }),
        ("notebook_answer", (controller, _, text) => InNotebook(controller, notebook =>
            notebook.AnswerActiveGrill(null, text) ? null : notebook.FindControl<TextBlock>("GrillErrorText")!.Text)),
        ("notebook_other_goal", (controller, _, text) => InNotebook(controller, notebook =>
        {
            var card = notebook.FindControl<InfeasibleGrillCard>("NotebookInfeasibleGrillCard")!;
            string? said = null;
            card.OnStatusReported += report => said = report.Text;
            card.OnAdjustmentCommitted!(new InfeasibleGrillAdjustment("Other goal", [], null!, "/wing brief", [], text));
            return said;
        }))
    ];

    /// <summary>The Notebook writes its answers into the stored brief of the Studio. It shows its refusal and has no code.</summary>
    private static string? InNotebook(WorkbenchController controller, Func<NotebookWorkspaceView, string?> act)
    {
        var notebook = new NotebookWorkspaceView();
        var window = new Window { Content = notebook, Width = 1024, Height = 700 };
        try
        {
            notebook.Bind(controller);
            notebook.ApplyPreviewState(NotebookWorkspaceState.Grill);
            Require(notebook.CurrentGrillState?.ActiveQuestion is not null, "Setup: the Notebook asks a question");
            var doc = notebook.CurrentDocument;
            string? said = act(notebook);
            return ReferenceEquals(doc, notebook.CurrentDocument) ? said : null;
        }
        finally { window.Close(); }
    }

    private const string Accepted = "/wing brief 90kg rider in fresh water at 18 °C, span 930 mm, area 900 cm2, 10 to 18 kn";

    private static void RefusedChangesNothing(Func<WorkbenchController, StudioWorkspaceView, string, string?> act)
    {
        var wrong = new List<string>();
        // One Studio for the four texts: a refused one leaves it as it was, which is what this checks.
        StudioWingCouncilTests.InGreenfieldStudio((controller, studio) =>
        {
            Require(Wait(studio.ExecuteCommandAsync("/seed wingfoil-race")).Succeeded, "Setup: /seed");
            foreach (string text in Refused)
            {
                Require(Wait(studio.ExecuteCommandAsync(Accepted)).Succeeded, "Setup: the accepted brief");
                var before = State(controller, studio);
                string? code = act(controller, studio, text);
                var after = State(controller, studio);
                if (code is null || after != before) wrong.Add($"\"{text}\": code {code ?? "none"}; {before} became {after}");
                // What stands is still the accepted brief, in words and in numbers.
                Require(Wait(studio.ExecuteCommandAsync("/wing brief --depth-m 0.5")).Succeeded, "the accepted brief compiles again");
                if (studio.ActiveWingBrief!.Water is not { SalinityGPerKg: 0, TemperatureC: 18 } || studio.ActiveWingBrief.RawUserPrompt?.StartsWith("90kg rider in fresh water", StringComparison.Ordinal) != true)
                    wrong.Add($"\"{text}\": the next brief has the water {studio.ActiveWingBrief.Water.TemperatureC} °C and the words {JsonSerializer.Serialize(studio.ActiveWingBrief.RawUserPrompt)}");
            }
        });
        Require(wrong.Count == 0, "a refused brief changes words, numbers or documents:\n  " + string.Join("\n  ", wrong));
    }

    private static (string? Words, string? Brief, string? Wing, int Versions, string Version, int Document) State(WorkbenchController controller, StudioWorkspaceView studio)
    {
        var stored = controller.ActiveSession.ReadStudioSession()!.FoilReqs;
        return (studio.ActiveWingBrief?.RawUserPrompt, studio.ActiveWingBrief?.BriefBlake3, controller.ActiveSession.CurrentAcceptedId, stored.Count, stored[^1].ReqVersionId,
            System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(studio.ActiveFoilReq));
    }

    /// <summary>The refused words stand in the history as refused. A reopened project must not take them for the brief.</summary>
    private static void RefusedChangesNothingAfterRestart()
    {
        string folder = Directory.CreateTempSubdirectory("cfdw-refused-").FullName;
        try
        {
            string path = Path.Combine(folder, "refused.cfdw.json");
            StudioWingCouncilTests.InGreenfieldStudio((controller, studio) =>
            {
                Require(Wait(studio.ExecuteCommandAsync("/seed wingfoil-race")).Succeeded, "Setup: /seed");
                Require(Wait(studio.ExecuteCommandAsync(Accepted)).Succeeded, "Setup: the accepted brief");
                Wait(studio.ExecuteCommandAsync("/wing brief " + Refused[0]));
                Equal("OK", Wait(controller.SaveAsync(path)).Code);
            });
            StudioWingCouncilTests.InGreenfieldStudio((controller, studio) =>
            {
                Require(Wait(controller.OpenAsync(path)) is OpenOutcome.Opened, "Setup: reopen");
                studio.BindController(controller);
                Require(Wait(studio.ExecuteCommandAsync("/wing brief --depth-m 0.5")).Succeeded, "the reopened brief compiles");
                Require(studio.ActiveWingBrief!.Water is { SalinityGPerKg: 0, TemperatureC: 18 } && studio.ActiveWingBrief.RawUserPrompt?.StartsWith("90kg rider in fresh water", StringComparison.Ordinal) == true,
                    $"the reopened project holds the accepted brief: {studio.ActiveWingBrief.Water.TemperatureC} °C, {JsonSerializer.Serialize(studio.ActiveWingBrief.RawUserPrompt)}");
            });
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    /// <summary>A project from before the words had a turn of their own reopens with the words that stood last (read of CN, m4).</summary>
    private static void OldProject(bool wordsLast)
    {
        string folder = Directory.CreateTempSubdirectory("cfdw-old-").FullName;
        try
        {
            string path = Path.Combine(folder, "old.cfdw.json");
            const string command = "90kg rider, span under 940 mm, round the leading tip corner", typed = "85 kg rider with 9 kg kit, cruise at 15 kn";
            string? live = null;
            StudioWingCouncilTests.InGreenfieldStudio((controller, studio) =>
            {
                Require(Wait(studio.ExecuteCommandAsync("/seed downwind")).Succeeded, "Setup: /seed");
                foreach (string text in wordsLast ? new[] { "/wing brief " + command, typed } : [typed, "/wing brief " + command])
                {
                    Wait(studio.ExecuteCommandAsync(text));
                    StudioDesktopTests.WaitIdle(controller, studio);
                }
                Wait(studio.ExecuteCommandAsync("/wing brief"));
                live = studio.ActiveWingBrief?.RawUserPrompt;
                Equal(wordsLast ? typed : command, live, "Setup: the live words");
                var stored = controller.ActiveSession.ReadStudioSession()!;
                controller.ActiveSession.RecordStudioSession(StudioRecords.FinalizeSession(stored with
                {
                    Turns = stored.Turns.Where(t => t.Kind != StudioRecords.BriefWordsKind).ToArray()
                }));
                Equal("OK", Wait(controller.SaveAsync(path)).Code);
            });
            StudioWingCouncilTests.InGreenfieldStudio((controller, studio) =>
            {
                Require(Wait(controller.OpenAsync(path)) is OpenOutcome.Opened, "Setup: reopen");
                studio.BindController(controller);
                Require(Wait(studio.ExecuteCommandAsync("/wing brief")).Succeeded, "the reopened brief compiles");
                Equal(live, studio.ActiveWingBrief?.RawUserPrompt, "the reopened words");
            });
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.LiveGpu;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.Analysis;
using CfdWorkbench.Desktop.Results;
using CfdWorkbench.Desktop.Studio;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>Ruling 385 D3 and D4: which numbers the Live GPU tier writes, with which words, and where they never go.</summary>
public static partial class LiveGpuStudioDesktopTests
{
    private const string EstimateWords = "steady CPU vortex-lattice estimate, deep water, no stall";
    private const string ScreenOnly = "screen only, not a prediction; may read too safe";

    /// <summary>A quantity of the flow with a number written after it.</summary>
    private static readonly Regex FlowNumber = new(@"(\b(Cl|CL|Cd|CD|Cp|Cf,x|L/D|V_?crit|Lift|Drag|Resultant|Crossflow|critical speed|[Rr]eversal|[Ss]eparation)\b|Γ_core\||σ/\(-Cp\))[^·;\n]*?\d", RegexOptions.Compiled);
    private static readonly Regex BannedWord = new(@"\b(attached|clear|Residuals)\b", RegexOptions.Compiled);

    /// <summary>What is wrong with a line of the tier: a banned word, or a number of the flow without its words in the same string.</summary>
    private static string? Fault(string text)
    {
        if (BannedWord.Match(text) is { Success: true } word) return $"the word '{word.Value}'";
        string said = Regex.Replace(text, @"Cf,x (<=|>|≤) 0", "");
        return FlowNumber.IsMatch(said) && !said.Contains(EstimateWords + " (not from the GPU flow)", StringComparison.Ordinal) && !said.Contains("screen", StringComparison.OrdinalIgnoreCase)
            ? "a number of the flow without its words" : null;
    }

    private static readonly string[] PresetChips = ["FlowPresetVelocityForcesChip", "FlowPresetPressureSepChip", "FlowPresetStreamlinesSliceChip", "FlowPresetTipVorticesChip", "FlowPresetCavitationChip"];
    private static readonly string[] SliceChips = ["Slice2DModeVelocityChip", "Slice2DModePressureChip", "Slice2DModeStreamlinesChip", "Slice2DModeVorticityChip", "Slice2DModeCavitationChip"];
    private static readonly string[] ResultsButtons = ["ResultsPresetSurfacePressureButton", "ResultsPresetVelocityForcesButton", "ResultsPresetStreamlinesSliceButton", "ResultsPresetWingtipVorticesButton", "ResultsPresetCavitationButton"];

    private static void RunNumbers()
    {
        DesktopChecks.Check("StudioLiveGpu_OutsideTheEstimatesRange_ShowsNoLiftCriticalSpeedOrMinCp", CheckOutsideRange);
        DesktopChecks.Check("StudioLiveGpu_EveryNumber_CarriesItsWordsInTheSameString", CheckEveryNumberCarriesItsWords);
        DesktopChecks.Check("StudioLiveGpu_Results_NoLiftOrDrag_AndANullReadsNotRecorded", CheckResultsCoefficients);
        DesktopChecks.Check("StudioLiveGpu_StoredSession_HoldsOnlyTheLabelledSteadyLift", CheckStoredSession);
        DesktopChecks.Check("StudioLiveGpu_SolvedRun_KeepsItsCoefficientsAndResidualsChart", CheckSolvedRunKeepsItsNumbers);
        DesktopChecks.Check("StudioLiveGpu_SolvedSlice_SaysOfThisRun_AndShowsNoEstimateAsSolved", CheckSolvedSlice);
        DesktopChecks.Check("StudioLiveGpu_Guard_Assistant_GetsNoLiveGpuRow", CheckAssistantGetsNoLiveGpuRow);
        DesktopChecks.Check("StudioLiveGpu_Guard_CouncilContext_HoldsNoLiveGpuReceipt", CheckCouncilContextHoldsNoReceipt);
        DesktopChecks.Check("StudioLiveGpu_Guard_RecordsExportsCompareAndGates_DoNotNameTheTier", CheckNoOtherReaderNamesTheTier);
    }

    private static void OnStudio(Action<WorkbenchController, StudioWorkspaceView, Window> body)
    {
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView
        {
            Width = 1360,
            Height = 860,
            LiveGpuOptionsOverride = CompactTestOptions,
            SectionSolverFactory = (_, _) => Task.FromResult<(StudioFlowCharts.LocalSectionSolver?, string?)>((null, null))
        };
        var window = new Window { Content = studio, Width = 1360, Height = 860 };
        try
        {
            window.Show();
            studio.BindController(controller);
            WaitIdle(controller, window);
            PumpTask(studio.ExecuteCommandAsync("/seed wingfoil-freeride"));
            WaitIdle(controller, window);
            body(controller, studio, window);
        }
        finally
        {
            window.Close();
        }
    }

    private static string Status(StudioWorkspaceView studio) => PumpTask(studio.ExecuteCommandAsync("/visualize status")).ReceiptLine;

    private static void At(StudioWorkspaceView studio, WorkbenchController controller, Window window, double alpha, double pitch, double yaw)
    {
        studio.FindControl<Slider>("LiveGpuAlphaSlider")!.Value = alpha;
        studio.FindControl<Slider>("LiveGpuPitchSlider")!.Value = pitch;
        studio.FindControl<Slider>("LiveGpuYawSlider")!.Value = yaw;
        PumpTask(studio.PumpLiveGpuFrameOnceAsync());
        WaitIdle(controller, window);
    }

    /// <summary>Every line that the tier writes at the point now shown: the strip, the slice card, the table, the five 3D presets and the five 2D modes.</summary>
    private static List<string> TierText(WorkbenchController controller, StudioWorkspaceView studio, Window window)
    {
        var said = new List<string>();
        foreach (string name in new[] { "LiveGpuHudText", "SliceMetricsText", "LiveCurvesPointText", "SectionCpStateText" })
            said.Add(studio.FindControl<TextBlock>(name)?.Text ?? "");
        said.AddRange(studio.FindControl<StudioLiveCurvesView>("LiveCurves")!.Charts.Where(c => c.IsVisible).Select(c => c.Model).OfType<ChartModel>()
            .SelectMany(m => m.Plots.SelectMany(p => new[] { p.Title, p.XTitle, p.YTitle }.Concat(p.Series.Select(s => s.Name))).Append(m.Title).Append(m.Legend)));
        foreach (string name in PresetChips)
        {
            Click(studio.FindControl<ToggleButton>(name)!);
            WaitIdle(controller, window);
            RenderViewport(studio.Viewport);
            said.AddRange(studio.Viewport.LastDrawnText);
        }
        if (studio.Viewport.Bundle is { } bundle) said.AddRange(bundle.HotspotPins.Select(p => $"{p.Title}: {p.Detail}"));
        studio.SetRightSurface(StudioRightSurface.Table);
        WaitIdle(controller, window);
        said.AddRange(studio.FindControl<Panel>("TableSliceRows")!.Children.Select(row => string.Join(" ", row.GetSelfAndLogicalDescendants().OfType<TextBlock>().Select(t => t.Text))));
        studio.SetRightSurface(StudioRightSurface.Flow3D);
        Click(studio.FindControl<Button>("VisualizeSlice2DButton")!);
        WaitIdle(controller, window);
        foreach (string name in SliceChips)
        {
            Click(studio.FindControl<ToggleButton>(name)!);
            WaitIdle(controller, window);
            RenderSlice2D(studio.Slice2DCanvas);
            said.AddRange(studio.Slice2DCanvas.LastDrawnText);
        }
        Click(studio.FindControl<Button>("VisualizeSlice2DButton")!);
        WaitIdle(controller, window);
        return [.. said.Where(t => t.Length > 0).Distinct()];

        static void Click(Button button)
        {
            if (button is ToggleButton toggle) toggle.IsChecked = true;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
        }
    }

    private static void CheckOutsideRange() => OnStudio((controller, studio, window) =>
    {
        PumpTask(studio.ExecuteCommandAsync("/visualize 18kn 4deg"));
        // The range is the effective angle, -4 to +6 with its ends, and no yaw at all.
        foreach (var (alpha, pitch, yaw, shown) in new[]
        {
            (4.0, 0.0, 0.0, true), (-4.0, 0.0, 0.0, true), (6.0, 0.0, 0.0, true), (4.0, 2.0, 0.0, true),
            (-4.5, 0.0, 0.0, false), (6.5, 0.0, 0.0, false), (4.0, 2.5, 0.0, false), (4.0, 0.0, 0.5, false),
        })
        {
            At(studio, controller, window, alpha, pitch, yaw);
            string status = Status(studio);
            bool has = Regex.IsMatch(status, @"CL -?\d\.\d\d, " + EstimateWords);
            if (has != shown || (!shown && Regex.IsMatch(status, @"\bC[Ll]\b")))
                throw new InvalidOperationException($"at {alpha} + {pitch} deg and {yaw} deg yaw the lift estimate is {(shown ? "shown with its words" : "not shown")}: {status}");
        }
        foreach (var (alpha, yaw) in new[] { (8.0, 0.0), (4.0, 5.0) })
        {
            At(studio, controller, window, alpha, 0.0, yaw);
            var tier = TierText(controller, studio, window);
            // The strip and the 2D slice each say that the yaw is not in the pressure, and only while there is a yaw.
            string strip = studio.FindControl<TextBlock>("LiveGpuHudText")!.Text ?? "";
            const string words = "yaw is not in the pressure";
            var places = new[] { ("the strip", strip.Contains(words, StringComparison.Ordinal)), ("the slice", tier.Any(t => t != strip && t.Contains(words, StringComparison.Ordinal))) };
            if (places.Where(p => p.Item2 != (yaw != 0.0)).Select(p => p.Item1).ToArray() is { Length: > 0 } wrong)
                throw new InvalidOperationException($"at {yaw} deg yaw the words '{words}' are {(yaw != 0.0 ? "missing" : "shown")} in {string.Join(" and ", wrong)}: {strip}");
            var said = tier.Append(Status(studio)).Append(PumpTask(studio.ExecuteCommandAsync("/analyze")).ReceiptLine.Split('\n').Single(l => l.StartsWith("Live GPU", StringComparison.Ordinal))).ToArray();
            var numbers = said.Where(t => FlowNumber.IsMatch(t.Replace("Cf,x > 0", "", StringComparison.Ordinal)) && !t.Contains(" not shown: ", StringComparison.Ordinal)).ToArray();
            if (numbers.Length > 0 || !said.Any(t => t.Contains("not shown", StringComparison.Ordinal)))
                throw new InvalidOperationException($"at {alpha} deg and {yaw} deg yaw the tier prints no lift, critical speed or minimum Cp, and says so: {string.Join(" | ", numbers)}");
        }
    });

    private static void CheckEveryNumberCarriesItsWords() => OnStudio((controller, studio, window) =>
    {
        PumpTask(studio.ExecuteCommandAsync("/visualize 18kn 4deg"));
        At(studio, controller, window, 4.0, 0.0, 0.0);
        var said = TierText(controller, studio, window);
        said.Add(Status(studio));
        said.AddRange(PumpTask(studio.ExecuteCommandAsync("/analyze")).ReceiptLine.Split('\n').Where(l => l.StartsWith("Live GPU", StringComparison.Ordinal)));
        said.AddRange(ResultsText(controller, studio.LatestLiveGpuFrame!.Bundle));
        foreach (string line in said) Console.WriteLine("INFO tier text: " + line);
        var faults = said.Select(t => (Text: t, Why: Fault(t))).Where(f => f.Why is not null).Select(f => $"{f.Why} in '{f.Text}'").Distinct().ToArray();
        if (faults.Length > 0) throw new InvalidOperationException($"{faults.Length} lines of the tier: {string.Join(" | ", faults)}");
        var scales = said.Where(t => Regex.IsMatch(t, @"\d\.\d+x|\d\.\d (calm|core)")).ToArray();
        if (scales.Length > 0 || !said.Contains("Local speed, colours only, no scale: slow .. fast") || !said.Contains("Shear & crossflow swirl, colours only, no scale: calm .. core"))
            throw new InvalidOperationException("the colour bars of a live slice have words and no number: " + string.Join(" | ", scales));
        string recovery = LiveGpuEstimate.Reversal(true, true), none = LiveGpuEstimate.Reversal(true, false);
        if (recovery != "screen: steep pressure recovery, flow may separate; not a prediction" || none != "screen: no steep pressure recovery flagged; not a check for separation")
            throw new InvalidOperationException($"the screen says what it looks at, the pressure recovery: {recovery} | {none}");
        string tip = ToolTip.GetTip(studio.FindControl<ToggleButton>("Slice2DModePressureChip")!) as string ?? "";
        var reversal = said.Append(LiveGpuEstimate.Reversal(false, false)).Append(tip).Where(t => t.Contains("reversal", StringComparison.OrdinalIgnoreCase)).Concat(TierSources().SelectMany(ReversalLiterals)).ToArray();
        if (reversal.Length > 0) throw new InvalidOperationException("no string of the tier names a reversal: " + string.Join(" | ", reversal));
        var core = said.Where(t => t.Contains("Γ_core", StringComparison.Ordinal)).ToArray();
        const string ribbons = "Tip vortex ribbons, qualitative preview";
        if (core.Length > 0 || new[] { ribbons, "Wingtip Vortices · " + ribbons, "Range: " + ribbons }.Any(t => !said.Contains(t)))
            throw new InvalidOperationException("the tip vortex has its words and no core circulation in the viewer and in Results: " + string.Join(" | ", core));
        if (!said.Any(t => Regex.IsMatch(t, @"critical speed \d+ kn at \d+ cm depth, " + Regex.Escape(ScreenOnly))))
            throw new InvalidOperationException("the critical speed is shown in whole knots with its depth and the screen words");
        if (said.Where(t => t.Contains("D'", StringComparison.Ordinal)).ToArray() is { Length: > 0 } drags || !said.Any(t => t.Contains("Quarter-chord L' vectors", StringComparison.Ordinal)))
            throw new InvalidOperationException("the tier has no drag arrow, so no text names one: " + string.Join(" | ", said.Where(t => t.Contains("L'", StringComparison.Ordinal))));
        if (!said.Contains("density change between frames"))
            throw new InvalidOperationException("the density chart is named for what it is");

        // The strings no test renders: the literals of the tier's own files. The formatter's parts are joined to their words inside it and rendered above.
        if (SourceFaults("x", "Set($\"min Cp {cp:0.00} at the nose\");").Count != 1 || SourceFaults("x", "Set(\"attached boundary layer\");").Count != 1)
            throw new InvalidOperationException("the scan finds a planted bad string");
        var bad = TierSources().Where(f => !f.EndsWith("LiveGpuEstimate.cs", StringComparison.Ordinal)).SelectMany(f => SourceFaults(Path.GetFileName(f), File.ReadAllText(f))).ToArray();
        if (bad.Length > 0) throw new InvalidOperationException("source strings of the tier: " + string.Join(" | ", bad));
    });

    /// <summary>The source files that belong to the tier alone.</summary>
    private static string[] TierSources()
    {
        string root = Path.GetFullPath(Path.Combine(SourceDirectory(), "..", "..", "src"));
        return [.. Directory.GetFiles(Path.Combine(root, "CfdWorkbench.Analysis", "LiveGpu"), "*.cs"),
            .. new[] { "StudioWorkspaceView.LiveGpu.cs", "StudioSlice2DViewportControl.cs", "StudioLiveCurvesView.cs" }.Select(f => Path.Combine(root, "CfdWorkbench.Desktop", "Studio", f))];
    }

    /// <summary>The literals of a file that name a reversal; an inserted value and the pin's internal kind are no text that anybody reads.</summary>
    private static IEnumerable<string> ReversalLiterals(string file) =>
        File.ReadLines(file).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)).SelectMany(l => Regex.Matches(l, @"""(?:[^""\\]|\\.)*""").Select(m => Regex.Replace(m.Value, @"\{[^{}]*\}", "")))
            .Where(s => s.Contains("reversal", StringComparison.OrdinalIgnoreCase) && s != "\"shear_reversal\"").Select(s => Path.GetFileName(file) + " " + s);

    /// <summary>Ruling 385 D4: with a Live GPU bundle in the place of a solved one, the assistant's evidence and the verdict hold no 3D number.</summary>
    private static void CheckAssistantGetsNoLiveGpuRow() => OnStudio((controller, studio, window) =>
    {
        PumpTask(studio.ExecuteCommandAsync("/visualize 18kn 4deg"));
        At(studio, controller, window, 4.0, 0.0, 0.0);
        studio.LoadFlowBundle(studio.LatestLiveGpuFrame!.Bundle);
        PumpTask(studio.ExecuteCommandAsync("/analyze"));
        WaitIdle(controller, window);
        var rows = StudioOrchestrator.BuildLedger(studio.LatestLocalEvaluation, studio.ActiveFreshFlowBundle(), null);
        var simulated = rows.Where(f => f.Source == "3D simulation").Select(f => $"{f.Name} {f.Value}").ToArray();
        if (rows.Count == 0 || simulated.Length > 0)
            throw new InvalidOperationException($"the assistant's evidence has {rows.Count} rows and none from the Live GPU frame: {string.Join(" | ", simulated)}");
    });

    /// <summary>Ruling 385 D4 and Ruling 413 D7: the council's prior context counts the turns of the session and holds none of their text: no receipt,
    /// so no labelled steady lift, and no command or words of the person.</summary>
    private static void CheckCouncilContextHoldsNoReceipt() => OnStudio((controller, studio, window) =>
    {
        PumpTask(studio.ExecuteCommandAsync("/visualize 18kn 4deg"));
        At(studio, controller, window, 4.0, 0.0, 0.0);
        string receipt = Status(studio);
        PumpTask(studio.ExecuteCommandAsync("/analyze"));
        WaitIdle(controller, window);
        // One escaping for both sides, or a degree sign in a leaked line would hide it.
        static string Json(object? value) => JsonSerializer.Serialize(value);
        var turns = StudioRecords.Transcript(controller.ActiveSession.ReadStudioSession()!).ToArray();
        var texts = turns.SelectMany(t => new[] { StudioRecords.JoinChunks(t.BodyLines), t.ReceiptSummary ?? "" }).Append(receipt)
            .SelectMany(text => text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)).Distinct().ToArray();
        var prior = studio.PriorContext();
        string context = Json(prior);
        if (!receipt.Contains(EstimateWords, StringComparison.Ordinal) || !texts.Contains("/visualize status") || prior is not { PriorTurnCount: > 0 } || prior.PriorTurnCount != turns.Length)
            throw new InvalidOperationException($"the case is set up: the receipt holds the estimate, and the context counts the {turns.Length} turns that hold the command: {receipt} | {context}");
        if (texts.FirstOrDefault(line => context.Contains(Json(line)[1..^1], StringComparison.Ordinal)) is { } leaked)
            throw new InvalidOperationException($"the council's context holds text of the session, '{leaked}': {context}");
    });

    /// <summary>Ruling 385 D4: no code of these readers names the tier or a flow bundle, so none can take a number from it. A new name here is a new path: give it a check of its own.</summary>
    private static void CheckNoOtherReaderNamesTheTier()
    {
        string root = Path.GetFullPath(Path.Combine(SourceDirectory(), "..", "..", "src"));
        var readers = new (string Reader, string[] Paths)[]
        {
            ("run record", ["CfdWorkbench.Core/CfdRun", "CfdWorkbench.Analysis/CfdRun"]),
            ("optimisation record and optimiser input", ["CfdWorkbench.Core/OptimizationRecord.cs", "CfdWorkbench.Analysis/Optimization"]),
            ("export and the command line", ["CfdWorkbench.Analysis/Export", "CfdWorkbench.Cli", "CfdWorkbench.Persistence", "CfdWorkbench.Desktop/ExportDialog.axaml.cs"]),
            ("Compare", ["CfdWorkbench.Analysis/Compare.cs", "CfdWorkbench.Desktop/Analysis", "CfdWorkbench.Desktop/Notebook"]),
            ("gates and decision records", ["CfdWorkbench.Core/Studio/StudioProofAndNarrative.cs", "CfdWorkbench.Desktop/Studio/StudioWorkspaceView.Session.cs"]),
        };
        var names = new Regex(@"LiveGpu|LiveSlice|FlowArtifactBundle|FlowBundle|\.Bundle\b");
        if (new[] { "ActiveFlowBundle()", "view.Bundle", "viewport.Bundle?.Cl" }.Any(s => !names.IsMatch(s)) || names.IsMatch("x.Bundles"))
            throw new InvalidOperationException("the scan knows a flow bundle by its name and by a member named Bundle");
        const string solvedFlowPath = "flowBundle = c.Selected?.FlowBundle";   // the study list writes where a solved run's flow is stored: a path, not a flow
        var found = new List<string>();
        foreach (var (reader, paths) in readers)
            foreach (string path in paths.Select(p => Path.Combine(root, p)))
            {
                var files = Directory.Exists(path) ? Directory.GetFiles(path, "*.cs", SearchOption.AllDirectories).Where(f => !f.Split(Path.DirectorySeparatorChar).Contains("obj")).ToArray() : [path];
                if (files.Length == 0) throw new InvalidOperationException($"{path} holds no source to read");
                found.AddRange(files.Where(f => names.IsMatch(File.ReadAllText(f).Replace(solvedFlowPath, "", StringComparison.Ordinal))).Select(f => $"{reader}: {Path.GetFileName(f)}"));
            }
        if (found.Count > 0) throw new InvalidOperationException("a new path from the Live GPU tier: " + string.Join(" | ", found));
    }

    private static string SourceDirectory([CallerFilePath] string self = "") => Path.GetDirectoryName(self)!;

    /// <summary>The literals that hold a banned word, or a coefficient, force, speed or place with a number format and no words. A line for another tier says so with <c>IsLiveGpu ?</c>, or is in the rest of a statement that gives Live GPU the empty string.</summary>
    private static List<string> SourceFaults(string file, string source)
    {
        var literal = new Regex(@"\$?""(?:[^""\\]|\\.)*""");
        var format = new Regex(@"(\b(Cl|CL|Cd|CD|Cp|Cf,x|L/D|V_?crit|Lift|Drag|Resultant|Crossflow|critical speed|reversal|separation)\b|Γ_core)[^""{]*\{");
        var found = new List<string>();
        string[] lines = source.Split('\n');
        bool otherTier = false;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            otherTier |= line.Contains("IsLiveGpu ? \"\" :", StringComparison.Ordinal);
            bool skip = otherTier || line.StartsWith("//", StringComparison.Ordinal) || line.Contains("IsLiveGpu ?", StringComparison.Ordinal);
            otherTier &= !line.EndsWith(';');
            if (skip) continue;
            foreach (Match m in literal.Matches(line))
                if (BannedWord.IsMatch(m.Value) || (m.Value[0] == '$' && format.IsMatch(m.Value) && !m.Value.Contains("steady CPU vortex-lattice estimate", StringComparison.Ordinal) && !m.Value.Contains("screen", StringComparison.OrdinalIgnoreCase)))
                    found.Add($"{file}:{i + 1} {m.Value}");
        }
        return found;
    }

    /// <summary>What Results writes for a bundle: per preset the header, the range line, the notes and the legend.</summary>
    private static List<string> ResultsText(WorkbenchController controller, FlowArtifactBundle bundle)
    {
        var view = new ResultsWorkspaceView { Width = 1280, Height = 800, FlowBundleOverride = bundle };
        var window = new Window { Content = view, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            view.Bind(controller);
            WaitIdle(controller, window);
            var canvas = view.FindControl<ResultsFieldCanvas>("FieldCanvas")!;
            var said = new List<string>();
            foreach (string name in ResultsButtons)
            {
                var button = view.FindControl<Button>(name)!;
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
                WaitIdle(controller, window);
                RenderResultsCanvas(canvas);
                said.Add(canvas.LastPresetHeader ?? "");
                said.Add($"{(bundle.IsLiveGpuSimulation ? "Cp legend" : "legend")} {canvas.LastLegendMinLabel} .. {canvas.LastLegendMaxLabel}");
                foreach (string text in new[] { "ProvRangeText", "ProvSourceRunText", "ProvAssociationText", "ProvEvidenceLabelText", "ResultsLiveGpuSnapshotNoteText" })
                    said.Add(view.FindControl<TextBlock>(text)?.Text ?? "");
            }
            return [.. said.Where(t => t.Length > 0).Distinct()];
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckResultsCoefficients() => OnStudio((controller, studio, window) =>
    {
        PumpTask(studio.ExecuteCommandAsync("/visualize 18kn 4deg"));
        At(studio, controller, window, 4.0, 0.0, 0.0);
        var live = studio.LatestLiveGpuFrame!.Bundle;
        var said = ResultsText(controller, live);
        if (said.Any(t => Regex.IsMatch(t, @"\bC[LD]\b")) || !said.Any(t => t.Contains("qualitative preview", StringComparison.Ordinal)))
            throw new InvalidOperationException("Results writes no lift or drag line for a Live GPU bundle, and calls it a qualitative preview: " + string.Join(" | ", said));
        var none = ResultsText(controller, live with { IsLiveGpuSimulation = false, Cl = null, Cd = null, MinCp = null, MinVCritKnots = null, CavitationPockets = [] });
        foreach (string line in new[] { "CL not recorded · CD not recorded", "min Cp not recorded", "min V_crit not recorded" })
            if (!none.Any(t => t.Contains(line, StringComparison.Ordinal)))
                throw new InvalidOperationException($"a missing value reads '{line}', never 0: {string.Join(" | ", none)}");
    });

    private static void CheckStoredSession() => OnStudio((controller, studio, window) =>
    {
        PumpTask(studio.ExecuteCommandAsync("/visualize 18kn 4deg"));
        At(studio, controller, window, 4.0, 0.0, 0.0);
        Status(studio);
        PumpTask(studio.ExecuteCommandAsync("/analyze"));
        WaitIdle(controller, window);
        string stored = string.Join("\n", controller.ActiveSession.ReadStudioSession()!.Turns.Select(t => string.Concat(t.BodyLines) + " " + JsonSerializer.Serialize(t, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })));
        int labelled = Regex.Matches(stored, @"\bCL -?\d\.\d\d, " + EstimateWords).Count, all = Regex.Matches(stored, @"(?<!\(wing )\bC[Ll]\b").Count; // "(wing CL" is the lift that the brief asks for, in the walkthrough
        if (Regex.IsMatch(stored, @"\bC[dD]\b") || labelled < 2 || labelled != all || !stored.Contains("not to scale along the span", StringComparison.Ordinal))
            throw new InvalidOperationException($"the stored session holds the labelled steady Cl alone ({labelled} of {all}) and the grid's limit: {stored}");
    });

    /// <summary>Ruling 414, items 5 and 6: a slice of a solved run gives the run's own point, and what is made or estimated does not stand as solved.</summary>
    private static void CheckSolvedSlice() => OnStudio((controller, studio, window) =>
    {
        PumpTask(studio.ExecuteCommandAsync("/visualize 18kn 4deg"));
        At(studio, controller, window, 4.0, 0.0, 0.0);
        var live = studio.LatestLiveGpuFrame!.Bundle;
        byte[] source = controller.ActiveSession.Snapshot().Source;
        var faults = new List<string>();
        foreach (bool reversed in new[] { true, false })
        {
            var solved = live with
            {
                IsLiveGpuSimulation = false, SpanForceVectors = null,
                SurfaceSamples = [.. live.SurfaceSamples.Select(s => s with { CfX = reversed && s.XOverC > 0.8 ? -0.001 : 0.003 })]
            };
            var slice = new StudioSlice2DViewportControl { Snapshot = LiveSlice2DSynthesizer.Build(source, 0.38, solved)! };
            foreach (var mode in Enum.GetValues<Slice2DVisualizationMode>())
            {
                slice.VisualizationMode = mode;
                var stats = RenderSlice2D(slice);
                string said = string.Join(" | ", slice.LastDrawnText);
                Console.WriteLine($"INFO solved slice, {mode}: {said}");
                void Want(bool holds, string what) { if (!holds) faults.Add($"{mode}: {what}"); }
                Want(said.Contains("3D OpenFOAM RANS section slice", StringComparison.Ordinal), "the solved badge");
                Want(said.Contains("Speed 18.0 kn and AoA +4.0° of this run", StringComparison.Ordinal) && said.Contains("Inflow 18.0 kn · α +4.0°, of this run", StringComparison.Ordinal), "item 5: the point is the run's");
                Want(!said.Contains("Pitch", StringComparison.OrdinalIgnoreCase) && !said.Contains("yaw", StringComparison.OrdinalIgnoreCase), "item 5: no pitch and no yaw, which the run does not record");
                Want(!Regex.IsMatch(said, @"\bDrag\b|\bCd\b|L/D|Resultant|Crossflow [-\d]") && stats.ForceVectorCount == 1, "item 6: no drag, Cd, L/D, resultant or crossflow");
                Want(said.Contains("Section lift ", StringComparison.Ordinal), "item 6: the lift from the wall pressure stays");
                Want(slice.LastDrawnText.Count(t => t.Contains("colours only, no scale: ", StringComparison.Ordinal)) == 1 && !Regex.IsMatch(said, @"\d\.\d+x|\d\.\d (calm|core)"), "item 6: the colour bar has colours only");
                Want(said.Contains(reversed ? "the wall shear turns against the flow here" : "the wall shear stays with the flow here", StringComparison.Ordinal) && !said.Contains("pressure recovery", StringComparison.Ordinal), "item 6: the solved wall shear is no screen");
            }
        }
        if (faults.Count > 0) throw new InvalidOperationException($"{faults.Count} faults of a solved slice: " + string.Join("; ", faults.Distinct()));
    });

    private static void CheckSolvedRunKeepsItsNumbers() => OnStudio((controller, studio, window) =>
    {
        PumpTask(studio.ExecuteCommandAsync("/visualize 18kn 4deg"));
        At(studio, controller, window, 4.0, 0.0, 0.0);
        var solved = studio.LatestLiveGpuFrame!.Bundle with { IsLiveGpuSimulation = false, Cl = 0.5, Cd = 0.02 };
        TierText(controller, studio, window);
        PumpTask(studio.ExecuteCommandAsync("/visualize stop"));
        var viewport = new StudioFlowViewportControl { Bundle = solved };
        viewport.VisualizationPreset = FlowVisualizationPreset.VelocityVectorsAndForces;
        RenderViewport(viewport);
        if (!viewport.LastDrawnText.Contains("CL +0.500 · CD 0.0200 · L/D 25.0 (3D RANS)"))
            throw new InvalidOperationException("the viewer keeps a solved run's CL, CD and L/D: " + string.Join(" | ", viewport.LastDrawnText));
        var results = ResultsText(controller, solved);
        if (!results.Contains("Range: CL +0.500 · CD 0.0200"))
            throw new InvalidOperationException("Results keeps a solved run's CL and CD");
        viewport.VisualizationPreset = FlowVisualizationPreset.WingtipVortices;
        RenderViewport(viewport);
        if (!viewport.LastDrawnText.Any(t => Regex.IsMatch(t, @"^\|Γ_core\| = \d\.\d{4} m²/s \(core circulation, Q > 0\)$")) || !results.Any(t => Regex.IsMatch(t, @"^Range: \|Γ_core\| = \d\.\d{4} m²/s \(core circulation\)$")))
            throw new InvalidOperationException("a solved run keeps its core circulation: " + string.Join(" | ", viewport.LastDrawnText.Concat(results)));
        var line = new FlowSeriesLine("Ux", [1], [0.1]);
        var charts = StudioFlowCharts.LiveCurves(new FlowRunSeries([line], line, line), StudioFlowCharts.LiveLabel);
        if (charts.Count != 3 || charts[0].Title != "Residuals" || charts[0].Plots[0].YTitle != "log10 initial residual")
            throw new InvalidOperationException("a solved run keeps its Residuals, Cl and Cd charts");
    });
}

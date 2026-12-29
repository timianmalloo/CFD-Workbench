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
    private const string EstimateWords = "steady estimate, deep water, no stall";
    private const string ScreenOnly = "screen only, not a prediction; may read too safe";

    /// <summary>A quantity of the flow with a number written after it.</summary>
    private static readonly Regex FlowNumber = new(@"(\b(Cl|CL|Cd|CD|Cp|Cf,x|L/D|V_?crit|Lift|Drag|Resultant|Crossflow|critical speed|[Rr]eversal|[Ss]eparation)\b|Γ_core\||σ/\(-Cp\))[^·;\n]*?\d", RegexOptions.Compiled);
    private static readonly Regex BannedWord = new(@"\b(attached|clear|Residuals)\b", RegexOptions.Compiled);

    /// <summary>What is wrong with a line of the tier: a banned word, or a number of the flow without its words in the same string.</summary>
    private static string? Fault(string text)
    {
        if (BannedWord.Match(text) is { Success: true } word) return $"the word '{word.Value}'";
        string said = Regex.Replace(text, @"Cf,x (<=|>|≤) 0", "");
        return FlowNumber.IsMatch(said) && !said.Contains("steady estimate", StringComparison.Ordinal) && !said.Contains("screen", StringComparison.OrdinalIgnoreCase)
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
            bool has = Regex.IsMatch(status, @"Cl -?\d\.\d\d, " + EstimateWords);
            if (has != shown || (!shown && Regex.IsMatch(status, @"\bCl\b")))
                throw new InvalidOperationException($"at {alpha} + {pitch} deg and {yaw} deg yaw the lift estimate is {(shown ? "shown with its words" : "not shown")}: {status}");
        }
        foreach (var (alpha, yaw) in new[] { (8.0, 0.0), (4.0, 5.0) })
        {
            At(studio, controller, window, alpha, 0.0, yaw);
            var said = TierText(controller, studio, window).Append(Status(studio)).Append(PumpTask(studio.ExecuteCommandAsync("/analyze")).ReceiptLine.Split('\n').Single(l => l.StartsWith("Live GPU", StringComparison.Ordinal))).ToArray();
            var numbers = said.Where(t => FlowNumber.IsMatch(t.Replace("Cf,x > 0", "", StringComparison.Ordinal)) && !t.Contains("Γ_core", StringComparison.Ordinal) && !t.Contains(" not shown: ", StringComparison.Ordinal)).ToArray();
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
        if (!said.Any(t => Regex.IsMatch(t, @"critical speed \d+ kn at \d+ cm depth, " + Regex.Escape(ScreenOnly))))
            throw new InvalidOperationException("the critical speed is shown in whole knots with its depth and the screen words");
        if (!said.Any(t => t.Contains("density change per step", StringComparison.Ordinal)))
            throw new InvalidOperationException("the density chart is named for what it is");

        // The strings no test renders: the literals of the tier's own files. The formatter's parts are joined to their words inside it and rendered above.
        if (SourceFaults("x", "Set($\"min Cp {cp:0.00} at the nose\");").Count != 1 || SourceFaults("x", "Set(\"attached boundary layer\");").Count != 1)
            throw new InvalidOperationException("the scan finds a planted bad string");
        string root = Path.GetFullPath(Path.Combine(SourceDirectory(), "..", "..", "src"));
        var files = Directory.GetFiles(Path.Combine(root, "CfdWorkbench.Analysis", "LiveGpu"), "*.cs").Where(f => !f.EndsWith("LiveGpuEstimate.cs", StringComparison.Ordinal))
            .Concat(new[] { "StudioWorkspaceView.LiveGpu.cs", "StudioSlice2DViewportControl.cs", "StudioLiveCurvesView.cs" }.Select(f => Path.Combine(root, "CfdWorkbench.Desktop", "Studio", f)));
        var bad = files.SelectMany(f => SourceFaults(Path.GetFileName(f), File.ReadAllText(f))).ToArray();
        if (bad.Length > 0) throw new InvalidOperationException("source strings of the tier: " + string.Join(" | ", bad));
    });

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
                if (BannedWord.IsMatch(m.Value) || (m.Value[0] == '$' && format.IsMatch(m.Value) && !m.Value.Contains("steady estimate", StringComparison.Ordinal) && !m.Value.Contains("screen", StringComparison.OrdinalIgnoreCase)))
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
        int labelled = Regex.Matches(stored, @"\bCl -?\d\.\d\d, " + EstimateWords).Count, all = Regex.Matches(stored, @"\bCl\b").Count;
        if (Regex.IsMatch(stored, @"\bC[dD]\b") || labelled < 2 || labelled != all || !stored.Contains("not to scale along the span", StringComparison.Ordinal))
            throw new InvalidOperationException($"the stored session holds the labelled steady Cl alone ({labelled} of {all}) and the grid's limit: {stored}");
    });

    private static void CheckSolvedRunKeepsItsNumbers() => OnStudio((controller, studio, window) =>
    {
        PumpTask(studio.ExecuteCommandAsync("/visualize 18kn 4deg"));
        At(studio, controller, window, 4.0, 0.0, 0.0);
        var solved = studio.LatestLiveGpuFrame!.Bundle with { IsLiveGpuSimulation = false, Cl = 0.5, Cd = 0.02 };
        PumpTask(studio.ExecuteCommandAsync("/visualize stop"));
        var viewport = new StudioFlowViewportControl { Bundle = solved };
        viewport.VisualizationPreset = FlowVisualizationPreset.VelocityVectorsAndForces;
        RenderViewport(viewport);
        if (!viewport.LastDrawnText.Contains("CL +0.500 · CD 0.0200 · L/D 25.0 (3D RANS)"))
            throw new InvalidOperationException("the viewer keeps a solved run's CL, CD and L/D: " + string.Join(" | ", viewport.LastDrawnText));
        if (!ResultsText(controller, solved).Contains("Range: CL +0.500 · CD 0.0200"))
            throw new InvalidOperationException("Results keeps a solved run's CL and CD");
        var line = new FlowSeriesLine("Ux", [1], [0.1]);
        var charts = StudioFlowCharts.LiveCurves(new FlowRunSeries([line], line, line), StudioFlowCharts.LiveLabel);
        if (charts.Count != 3 || charts[0].Title != "Residuals" || charts[0].Plots[0].YTitle != "log10 initial residual")
            throw new InvalidOperationException("a solved run keeps its Residuals, Cl and Cd charts");
    });
}

using System.Globalization;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Desktop.CfdRun;

/// <summary>A run's case label and its Cl and Cd lines; a null line is not shown.</summary>
public sealed record CaseReadout(string CaseLabel, string? ClLine, string? CdLine);

/// <summary>
/// Plain-words Area 5 Run workspace copy constants (DESIGN.md COPY-816..832 proposed).
/// LAB-01 compliant: never emits a bare "Converged" string without all three parts; zero shell commands.
/// </summary>
public static class RunCopy
{
    public const string WorkspaceTitle = "CFD Run Pipeline";                                                // COPY-816
    public const string QueueHeading = "Run queue & history";                                               // COPY-817
    public const string EmptyQueueNote = "No CFD runs recorded yet. Queue a case from Experiment or run a sample when a solver is ready."; // COPY-818
    public const string PipelineHeading = "Pipeline status";                                                // COPY-819
    public const string MeshGateHeading = "Mesh quality gate";                                              // COPY-820
    public const string ResidualsHeading = "Residuals & force coefficients";                                // COPY-821
    public const string OfflineAssistantHeading = "Failure diagnostics & case diff (offline)";              // COPY-822
    public const string OfflineNoKeyNotice = "No API key configured — deterministic offline diagnostics and typed case-diff validation work without network calls."; // COPY-823

    public const string RunButton = "Run";                                                                  // COPY-824
    public const string CancelButton = "Cancel";                                                            // COPY-825
    public const string RetrySampleButton = "Retry sample";                                                 // COPY-826
    public const string SetUpSolverButton = "Set up a solver";                                              // COPY-827
    public const string ExplainFailureButton = "Explain this failure";                                      // COPY-828
    public const string PreviewCaseDiffButton = "Preview case diff";                                        // COPY-829

    public const string SolverReadyBadge = "Solver: Ready";                                                 // COPY-830
    public const string SolverNotReadyBadge = "Solver: Not ready";                                          // COPY-830
    public const string ScreenOnlyNotice = "Mesh screen only — not the y+ gate (awaiting stationary field)."; // COPY-831
    public const string NoRunSelectedNote = "Select a CFD run from the queue to inspect its state, mesh gate, and residuals."; // COPY-832

    // FR-009 (track R): Run runs the chosen case through the solver Solver setup found.
    public const string SolverFoundBadge = "Solver: found by Solver setup · its build is checked when a run starts"; // COPY-1023

    public const string SectionCaseChoice = "2D section (root station)";                                    // COPY-1058
    public const string WingCaseChoice = "3D wing (half model)";                                            // COPY-1059
    public const string ExecutionRoute = "Run uses OpenFOAM on CPU (WSL 2).";
    public const string SolverTimeAdvice = "Advisory comparison: use the solver-time CLI report for calibrated timings on the matching machine and workload.";
    public const string RunResourcesUnavailable = "Measured wall time: unavailable · CPU time: unavailable";
    public const string SectionCaseNote = "One cell deep, at the Analysis conditions. Estimated wall time: about 5 minutes."; // COPY-1060
    public static string WingCaseNote { get; } =
        $"The half wing at the Analysis speed, angle and water; the depth is not used. Estimated wall time: {SolveTimeEstimate.Words} on 16 processor cores. The screen stays on while it runs. Checked on the example wing from 6 to 30 knots, at 3° in salt water at 15 °C. It leaves out cavitation, which can start near the upper speeds. Other wings, angles or warmer water can fail the mesh check in the first minutes or the near-wall check at the end."; // COPY-1061

    public static string RunResources(CfdRunResources resources)
    {
        string cells = resources.Cells?.ToString("N0", CultureInfo.InvariantCulture) ?? "unavailable";
        string cpu = resources.CpuSeconds is { } seconds
            ? string.Create(CultureInfo.InvariantCulture, $"{seconds:0.0} s") : "unavailable";
        return string.Create(CultureInfo.InvariantCulture,
            $"Measured wall time: {resources.WallMs / 1000.0:0.0} s · CPU time: {cpu} · Cells: {cells} · {resources.Ranks} rank(s)");
    }

    public const string StopRunTitle = "A CFD run is in progress";                                          // COPY-1064
    public const string StopRunBody = "The run saves its result in this foil. If you close the foil now, the run stops and there is no result."; // COPY-1065
    public const string StopRunButton = "Stop the run";                                                     // COPY-1066
    public const string KeepRunningButton = "Keep running";                                                 // COPY-1067
    public const string AlreadyRunning = "A simulation is already running. Stop it, or wait for it to end, before you start another.";
    public const string StoppingRun = "Stopping the CFD run…";                                              // COPY-1069

    /// <summary>What the running case is doing. The coefficients are the last iteration's, and the line says they are no result.</summary>
    public static string Progress(CfdRunProgress now, TimeSpan elapsed)
    {
        ArgumentNullException.ThrowIfNull(now);
        string time = elapsed.TotalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)elapsed.TotalHours} h {elapsed.Minutes} min")
            : string.Create(CultureInfo.InvariantCulture, $"{(int)elapsed.TotalMinutes} min");
        string state = CfdRunStateMachine.DisplayString(now.State);
        return now.Iteration is { } iteration
            ? string.Create(CultureInfo.InvariantCulture,
                $"{state} · iteration {iteration} of at most {now.MaxIterations} · lift coefficient {now.Cl:0.0000}, drag coefficient {now.Cd:0.00000} at this iteration, not a result · {time}") // COPY-1062
            : $"{state} · {time}";                                                                          // COPY-1063
    }

    public const string NotComparedWithReference =
        "Not compared with the reference: the run did not converge or did not pass the mesh gate.";       // COPY-1032

    /// <summary>What a 3D wing run is, and what it leaves out; shown on every one, whatever its state.</summary>
    public const string WingCaseLabel =
        "3D wing case - the wing alone, half of it with a mirror plane; no water surface, no cavitation, fully turbulent, one mesh. Coefficients are the whole wing's, on its planform area. No independent reference."; // COPY-1068

    /// <summary>The lens label of a 2D-section run (Ruling 317; CFD lens): never the wing.</summary>
    /// <param name="station">The record's station name: "Root", "Tip" or "Station n" (StationNames.Of).</param>
    public static string SectionCaseLabel(string station, double twistDegrees = 0.0) =>
        $"2D section case - {(station.StartsWith("Station ", StringComparison.Ordinal) ? station.ToLowerInvariant() : station.ToLowerInvariant() + " station")}, one cell deep, one mesh. Not the wing." // COPY-1024
        + (twistDegrees == 0.0 ? "" : string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $" Flow angle is the case alpha; the station's {twistDegrees:0.#}° twist is not applied."));                 // COPY-1033

    /// <summary>One coefficient against its independent reference, with the signed deviation and the band fixed before the run.</summary>
    public static string ReferenceLine(string coefficient, string value, string reference, string source, double deviation, double band, bool inBand) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{coefficient} {value} · reference {reference} ({source}) · {deviation * 100:+0.00;-0.00;0.00} % · {(inBand ? "inside" : "outside")} the ±{band * 100:0.#} % band"); // COPY-1025

    public const string NoSectionReference = "No independent reference for this case, so no deviation is shown."; // COPY-1026

    /// <summary>
    /// A run's readout, the same on every surface that shows it (the Run area, the guided CFD check). A wing run has its label alone.
    /// A 2D-section run has the lens label, and
    /// the Cl line only when the run has coefficients (its deviation, or why none is shown), and the Cd line only when
    /// <see cref="CfdSectionReferences.Compare"/> returns a comparison (CFD lens C1, C2). A record that fails its hash
    /// (<paramref name="intact"/> false) shows no coefficient line: its numbers are not the run's.
    /// </summary>
    public static CaseReadout CaseReadoutOf(CfdRunRecord run, bool intact)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (run.Section is not { } section) return new CaseReadout(WingCaseLabel, null, null);
        string label = SectionCaseLabel(section.Station, section.TwistDegrees);
        if (!intact || run.ResidualSummary is null) return new CaseReadout(label, null, null);
        if (run.IsSu2) return new CaseReadout(label, CfdRunStateMachine.Su2ResultLimits, null);
        var comparison = CfdSectionReferences.Compare(run);
        if (comparison is null)
            return new CaseReadout(label, CfdSectionReferences.IsComparable(run) ? NoSectionReference : NotComparedWithReference, null);
        // Enough digits that the shown value reproduces the shown deviation (CFD lens F6).
        var invariant = CultureInfo.InvariantCulture;
        var reference = comparison.Reference;
        return new CaseReadout(label,
            ReferenceLine("Cl", comparison.Cl.ToString("0.00000", invariant), reference.Cl.ToString("G4", invariant), reference.Source,
                comparison.ClDeviation, reference.ClBandFraction, comparison.ClInBand),
            ReferenceLine("Cd", comparison.Cd.ToString("0.0000000", invariant), reference.Cd.ToString("G4", invariant), reference.Source,
                comparison.CdDeviation, reference.CdBandFraction, comparison.CdInBand));
    }

    /// <summary>Shown in Run when the water temperature typed in Analysis cannot be read as a valid ITTC temperature (FR-365).</summary>
    public static string UnreadableWaterTemperature(string typedText)
    {
        string shown = string.IsNullOrWhiteSpace(typedText) ? "(blank)" : $"\"{typedText}\"";
        return $"The water temperature typed in Analysis ({shown}) cannot be read. Enter a valid temperature (0 to 50 °C) in Analysis before starting a run.";
    }

    /// <summary>Why Run cannot start the solver, and what to do, in plain words.</summary>
    public static string Refusal(CfdSubstrateRefusal refusal) => refusal switch
    {
        CfdSubstrateRefusal.NotWindows =>
            "CFD runs need Windows: the solver runs in WSL, which only Windows has.",                                          // COPY-1027
        CfdSubstrateRefusal.NotSurveyed =>
            "This computer has not been checked for a solver yet. Open Solver setup to check it, then press Run again.",      // COPY-1028
        CfdSubstrateRefusal.WslUnavailable =>
            "WSL is not working on this computer, so the solver cannot start. Open Solver setup to turn it on.",              // COPY-1029
        CfdSubstrateRefusal.NotAsTested =>
            "The Linux the solver was tested in has changed or cannot be checked. Open Solver setup to test it, then press Run again.", // COPY-2780
        CfdSubstrateRefusal.DistroMissing =>
            "The OpenFOAM solver for WSL is not on this computer. Open Solver setup to set it up, then press Run again.",     // COPY-1030
        _ =>
            "The OpenFOAM solver is in WSL 1, and it needs WSL 2. Open Solver setup to move it to WSL 2."                    // COPY-1031
    };

    // FR-117 (Ruling 344 item 5): the runs folder, chosen in the app and remembered as the product's runs root.
    public const string ChangeRunsFolderButton = "Change runs folder…";                                     // COPY-1292
    public const string UseDefaultRunsFolderButton = "Use the default folder";                              // COPY-1293
    public const string RunsFolderPickerTitle = "Choose the folder to keep CFD runs in";                    // COPY-1298
    private const string PreviousRunsRetention = "Runs in the previous folder stay untouched on disk. Select that folder again to reopen them or include them in automatic pruning above 20 GB.";
    private const string CurrentRunsRetention = "In the selected folder the newest 3 runs per wing are kept whole. Above 20 GB, older runs lose their heavy mesh, processor, and time files oldest-first, while run records, logs, and flow bundles stay.";
    public const string RunsFolderBackToDefault = "New runs are kept in the default folder again. " + PreviousRunsRetention + " " + CurrentRunsRetention; // COPY-1299
    public const string RunsFolderUnreadable = "The runs folder you chose could not be read back, so runs are kept in the default folder. Choose the folder again."; // COPY-1297

    /// <summary>The folder runs go to now, and whether it is the default one.</summary>
    public static string RunsFolderShown(string folder, bool isDefault) =>
        isDefault ? $"Runs are kept in {folder} (the default folder)." : $"Runs are kept in {folder}."; // COPY-1290, COPY-1291

    /// <summary>After a folder is chosen: new runs go there, runs already made stay where they are, and Ruling 333 D6's retention rule applies (FR-125).</summary>
    public static string RunsFolderChanged(string folder) =>
        $"New runs are kept in {folder}. {PreviousRunsRetention} {CurrentRunsRetention}"; // COPY-1294

    /// <summary>The choice could not be written: nothing changed.</summary>
    public static string RunsFolderNotSaved(string reason) =>
        $"The runs folder was not changed: {reason}"; // COPY-1300
}

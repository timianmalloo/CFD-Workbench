using System.Globalization;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Desktop.CfdRun;

/// <summary>A 2D-section run's lens label and its Cl and Cd lines; a null line is not shown.</summary>
public sealed record SectionCaseReadout(string CaseLabel, string? ClLine, string? CdLine);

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

    // FR-009 (track R): Run runs the 2D-section case of the root station through the solver Solver setup found.
    public const string SolverFoundBadge = "Solver: found by Solver setup · its build is checked when a run starts"; // COPY-1023

    /// <summary>The lens label of a 2D-section run (Ruling 317; CFD lens): never the wing.</summary>
    /// <param name="station">The record's station name: "Root", "Tip" or "Station n" (StationNames.Of).</param>
    public const string NotComparedWithReference =
        "Not compared with the reference: the run did not converge or did not pass the mesh gate.";       // COPY-1032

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
    /// A 2D-section run's readout, the same on every surface that shows it (the Run area, the guided CFD check): the lens label, and
    /// the Cl line only when the run has coefficients (its deviation, or why none is shown), and the Cd line only when
    /// <see cref="CfdSectionReferences.Compare"/> returns a comparison (CFD lens C1, C2). A record that fails its hash
    /// (<paramref name="intact"/> false) shows no coefficient line: its numbers are not the run's. Null for a run that is not a section case.
    /// </summary>
    public static SectionCaseReadout? SectionCaseReadoutOf(CfdRunRecord run, bool intact)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (run.Section is not { } section) return null;
        string label = SectionCaseLabel(section.Station, section.TwistDegrees);
        if (!intact || run.ResidualSummary is null) return new SectionCaseReadout(label, null, null);
        var comparison = CfdSectionReferences.Compare(run);
        if (comparison is null)
            return new SectionCaseReadout(label, CfdSectionReferences.IsComparable(run) ? NoSectionReference : NotComparedWithReference, null);
        // Enough digits that the shown value reproduces the shown deviation (CFD lens F6).
        var invariant = CultureInfo.InvariantCulture;
        var reference = comparison.Reference;
        return new SectionCaseReadout(label,
            ReferenceLine("Cl", comparison.Cl.ToString("0.00000", invariant), reference.Cl.ToString("G4", invariant), reference.Source,
                comparison.ClDeviation, reference.ClBandFraction, comparison.ClInBand),
            ReferenceLine("Cd", comparison.Cd.ToString("0.0000000", invariant), reference.Cd.ToString("G4", invariant), reference.Source,
                comparison.CdDeviation, reference.CdBandFraction, comparison.CdInBand));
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
        CfdSubstrateRefusal.DistroMissing =>
            "The OpenFOAM solver for WSL is not on this computer. Open Solver setup to set it up, then press Run again.",     // COPY-1030
        _ =>
            "The OpenFOAM solver is in WSL 1, and it needs WSL 2. Open Solver setup to move it to WSL 2."                    // COPY-1031
    };
}

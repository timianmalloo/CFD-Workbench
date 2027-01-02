using System.Globalization;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// What a person agreed to who asked for the solve of a squared tip (Ruling 436): this wing, by its surface hash, meshed this far (m) from its
/// drawing, the distance that was shown. It covers nothing else: another wing, or another distance, is asked about again.
/// </summary>
public sealed record SquaredTipConsent(string SurfaceHash, double MaxMeters)
{
    /// <summary>The distance is shown to a tenth of a millimetre, and a mesh with a thinner first cell moves it by less.</summary>
    public const double ToleranceMeters = 0.1e-3;

    /// <summary>What the start control offers for this wing; null for one that needs no asking.</summary>
    public static SquaredTipConsent? Offer(string surfaceHash, CfdShapeDeviation? shape) =>
        WingShapeRule.NeedsAsking(shape) ? new SquaredTipConsent(surfaceHash, WingShapeRule.Worst(shape)!.MaxMeters) : null;

    /// <summary>The consent that a stored run was solved with, for a Retry of it: only an intact record gives one, and a refused run gave none.</summary>
    public static SquaredTipConsent? Of(StoredCfdRun stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        return stored.Integrity == CfdRecordIntegrity.Intact && WingShapeRule.Accepted(stored.Run) && stored.Run.Events[^1].Code != WingShapeRule.RefusalCode
            ? Offer(stored.Run.Inputs.SurfaceHash, stored.Run.ShapeDeviation) : null;
    }

    public bool Covers(string surfaceHash, CfdShapeDeviation? shape) =>
        string.Equals(SurfaceHash, surfaceHash, StringComparison.Ordinal) && WingShapeRule.Worst(shape) is { } worst && Math.Abs(worst.MaxMeters - MaxMeters) <= ToleranceMeters;
}

/// <summary>
/// What a run may say when the meshed wall is not the drawn wing (FR-200, Ruling 436). The sizes are defaults without a source: one paired solve
/// would set them. They are read here and stored nowhere, so a new size changes no record.
/// </summary>
public static class WingShapeRule
{
    public const double FlagMeters = 0.3e-3, ComparisonMeters = 1e-3, UnaskedSolveMeters = 3e-3;

    /// <summary>The failure of a wing whose tip the mesh would square off by more than <see cref="UnaskedSolveMeters"/>.</summary>
    public const string RefusalCode = "CFD-TIP-SQUARED";

    /// <summary>On a run's first event, or on its second where the first holds a setup note: a person asked for the solve of the squared tip.</summary>
    public const string AcceptedCode = "CFD-TIP-SQUARED-ACCEPTED";

    /// <summary>The flag of <c>/solve confirm</c>, <c>/solve sweep</c> and <c>cfd-run run</c> by which a person asks for it, with the millimetres that the refusal named.</summary>
    public const string AcceptedFlag = "--squared-tip";

    public const string AcceptedReason = "A person chose to solve the squared tip.";

    /// <summary>The largest of the regions; null when nothing was measured.</summary>
    public static CfdShapeRegion? Worst(CfdShapeDeviation? shape) => shape?.Regions.MaxBy(r => r.MaxMeters);

    /// <summary>A value that the measure cannot tell from a limit counts as over it: from 0.25, 0.95 and 2.95 mm on.</summary>
    private static bool Over(double meters, double limit) => meters > limit - WingShapeDeviation.SamplingMarginMeters;

    public static bool Flagged(CfdShapeDeviation? shape) => Worst(shape) is { } worst && Over(worst.MaxMeters, FlagMeters);

    public static bool NeedsAsking(CfdShapeDeviation? shape) => Worst(shape) is { } worst && Over(worst.MaxMeters, UnaskedSolveMeters);

    /// <summary>Whether a quantity local to the tip (a tip pressure, the tip vortex, the load of the last strips) may be stated.</summary>
    public static bool StatesTipQuantities(CfdShapeDeviation? shape) => Worst(shape) is { } worst && !Over(worst.MaxMeters, ComparisonMeters);

    /// <summary>Whether a wing measured at <paramref name="known"/> would stand over another of the sizes if it were as far as <paramref name="possible"/> somewhere.</summary>
    internal static bool CouldPass(double known, double possible) =>
        new[] { FlagMeters, ComparisonMeters, UnaskedSolveMeters }.Any(size => !Over(known, size) && Over(possible, size));

    public static bool Accepted(CfdRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Events.Take(2).Any(e => e.Code == AcceptedCode);
    }

    /// <summary>Why a wing meshed so is not solved with this consent, or null when it is: a consent that names another wing or distance is refused also where none is needed.</summary>
    public static string? SolveRefusal(string surfaceHash, CfdShapeDeviation? shape, SquaredTipConsent? consent) =>
        consent is null ? NeedsAsking(shape) ? WingShapeCopy.Refusal(shape!) : null
        : consent.Covers(surfaceHash, shape) ? null : WingShapeCopy.ConsentDiffers(consent, surfaceHash, shape);

    /// <summary>
    /// Why the results of two different wings are not compared, or null when they may be. Each is its label and its deviation. Two wings whose
    /// largest deviation is the same missing cap are alike in what is wrong, so they may be compared, but no wing is above
    /// <see cref="UnaskedSolveMeters"/> (Ruling 436 D1).
    /// </summary>
    public static string? ComparisonRefusal((string Label, CfdShapeDeviation? Shape) a, (string Label, CfdShapeDeviation? Shape) b)
    {
        if (Worst(a.Shape) is not { } first || Worst(b.Shape) is not { } second) return WingShapeCopy.NotComparedUnknown;
        if (a.Shape!.Mesher != b.Shape!.Mesher) return WingShapeCopy.NotComparedMeshers;
        double larger = Math.Max(first.MaxMeters, second.MaxMeters);
        if (!Over(larger, ComparisonMeters)) return null;
        if (!Over(larger, UnaskedSolveMeters) && first.Region == WingShapeDeviation.Cap && second.Region == WingShapeDeviation.Cap && a.Shape.CapRatio == b.Shape.CapRatio
            && Math.Abs(first.MaxMeters - second.MaxMeters) <= FlagMeters) return null;
        var (label, shape) = first.MaxMeters >= second.MaxMeters ? a : b;
        return WingShapeCopy.NotCompared(label, shape!);
    }
}

/// <summary>The words of <see cref="WingShapeRule"/> (DESIGN.md COPY-2058 to COPY-2067, COPY-2069 to COPY-2072 and COPY-2075).</summary>
public static class WingShapeCopy
{
    public const string NotRecorded = "Deviation from the design not recorded."; // COPY-2060

    public const string NotComparedUnknown = "Not compared: deviation from the design not recorded."; // COPY-2065

    public const string NotComparedMeshers = "Not compared: the two runs were meshed by different meshers."; // COPY-2066

    public const string ConvergedOnMeshedShape = "Converged on the meshed shape, not the design: "; // COPY-2063

    private static string Millimetres(CfdShapeRegion worst) => (worst.MaxMeters * 1000).ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>What a run was solved on, or null for a wall within <see cref="WingShapeRule.FlagMeters"/>.</summary>
    public static string? Line(CfdShapeDeviation? shape, bool computedAfter = false)
    {
        if (WingShapeRule.Worst(shape) is not { } worst) return NotRecorded;
        if (!WingShapeRule.Flagged(shape)) return null;
        string what = worst.Region == WingShapeDeviation.Cap ? "with an open tip," : worst.Region != WingShapeDeviation.Inboard ? "on a squared tip," : "on a shape"; // COPY-2058, COPY-2064, COPY-2067
        return $"Solved {what} {Millimetres(worst)} mm from the design{(computedAfter ? " (computed after the run)" : "")}."; // COPY-2059
    }

    public static string NotCompared(string label, CfdShapeDeviation shape) // COPY-2061
    {
        string line = Line(shape) ?? NotRecorded;
        return $"Not compared: {label} was {char.ToLowerInvariant(line[0])}{line[1..]}";
    }

    /// <summary>The refusal, and what to do.</summary>
    public static string Refusal(CfdShapeDeviation shape) => // COPY-2062
        $"Not solved: the mesh would square off this tip, {Millimetres(WingShapeRule.Worst(shape)!)} mm from the design. The result would be for another shape. Choose a wider tip, or choose Solve with a squared tip.";

    /// <summary>The person agreed to another wing or another distance than the one about to be meshed.</summary>
    public static string ConsentDiffers(SquaredTipConsent consent, string surfaceHash, CfdShapeDeviation? shape) => // COPY-2071
        string.Create(CultureInfo.InvariantCulture, $"Not solved: you agreed to a squared tip {consent.MaxMeters * 1000:0.0} mm from your design, and ")
        + (consent.SurfaceHash != surfaceHash ? "the wing has changed since." : WingShapeRule.Worst(shape) is { } worst ? $"this mesh is {Millimetres(worst)} mm from it." : "no squared tip was found on it.")
        + " Look at the wing again before you start.";

    /// <summary>Shown while the meshed tip is compared with the drawn one, a few seconds.</summary>
    public const string Measuring = "Comparing the meshed tip with your design…"; // COPY-2075

    /// <summary>Shown at one old run when its off-thread tip comparison fails; other runs are unaffected.</summary>
    public static string ComparisonFailed(string? reason = null) =>
        string.IsNullOrWhiteSpace(reason)
            ? "Could not compare the meshed tip with your design."
            : $"Could not compare the meshed tip with your design: {reason.Trim().TrimEnd('.')}.";

    /// <summary>In place of Converged where the deviation of a wing's run is not recorded and cannot be worked out.</summary>
    public const string ConvergedDeviationUnknown = "Converged; the tip was not compared with the design: "; // COPY-2072

    /// <summary>The start control's name while the open wing needs asking; it stands in place of the plain one.</summary>
    public static string SolveSquared(CfdShapeDeviation shape) => $"Solve with a squared tip, {Millimetres(WingShapeRule.Worst(shape)!)} mm from your design"; // COPY-2069

    /// <summary>The Studio's setup card in place of its plain line, while the open wing needs asking.</summary>
    public static string SetupSquared(CfdShapeDeviation shape) => // COPY-2070
        $"Simulation setup is complete. The mesh would square off this tip, {Millimetres(WingShapeRule.Worst(shape)!)} mm from your design, so the result is for another shape. Click the button below to solve it, or click any slot chip to adjust.";
}

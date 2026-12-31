using System.Globalization;

namespace CfdWorkbench.Core.CfdRun;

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

    /// <summary>The flag of <c>/solve confirm</c> and of <c>cfd-run run</c> by which a person asks for it.</summary>
    public const string AcceptedFlag = "--squared-tip";

    public const string AcceptedReason = "A person chose to solve the squared tip.";

    /// <summary>The largest of the regions; null when nothing was measured.</summary>
    public static CfdShapeRegion? Worst(CfdShapeDeviation? shape) => shape?.Regions.MaxBy(r => r.MaxMeters);

    /// <summary>A value that the measure cannot tell from a limit counts as over it.</summary>
    private static bool Over(double meters, double limit) => meters > limit - WingShapeDeviation.ResolutionMeters;

    public static bool Flagged(CfdShapeDeviation? shape) => Worst(shape) is { } worst && Over(worst.MaxMeters, FlagMeters);

    public static bool NeedsAsking(CfdShapeDeviation? shape) => Worst(shape) is { } worst && Over(worst.MaxMeters, UnaskedSolveMeters);

    /// <summary>Whether a quantity local to the tip (a tip pressure, the tip vortex, the load of the last strips) may be stated.</summary>
    public static bool StatesTipQuantities(CfdShapeDeviation? shape) => Worst(shape) is { } worst && !Over(worst.MaxMeters, ComparisonMeters);

    public static bool Accepted(CfdRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Events.Take(2).Any(e => e.Code == AcceptedCode);
    }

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

/// <summary>The words of <see cref="WingShapeRule"/> (DESIGN.md COPY-2058 to COPY-2067, COPY-2069 and COPY-2070).</summary>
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

    /// <summary>The start control's name while the open wing needs asking; it stands in place of the plain one.</summary>
    public static string SolveSquared(CfdShapeDeviation shape) => $"Solve with a squared tip, {Millimetres(WingShapeRule.Worst(shape)!)} mm from your design"; // COPY-2069

    /// <summary>The Studio's setup card in place of its plain line, while the open wing needs asking.</summary>
    public static string SetupSquared(CfdShapeDeviation shape) => // COPY-2070
        $"Simulation setup is complete. The mesh would square off this tip, {Millimetres(WingShapeRule.Worst(shape)!)} mm from your design, so the result is for another shape. Click the button below to solve it, or click any slot chip to adjust.";
}

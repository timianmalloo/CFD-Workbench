using CfdWorkbench.Core;

namespace CfdWorkbench.Analysis;

/// <summary>Analysis and brief authoring share the same checked ITTC table.</summary>
public static class WaterTable
{
    public const string Source = IttcWater.Source;
    public const string OutsideReason = IttcWater.OutsideReason;
    public const string FailedCheckReason = IttcWater.FailedCheckReason;

    public static WaterRecord At(double temperatureC, double salinityGPerKg) =>
        IttcWater.At(temperatureC, salinityGPerKg);
}

using System.Globalization;

namespace CfdWorkbench.Core.Studio;

/// <summary>
/// FR-215: how long one structured 3D wing point takes on 16 processor cores. The one place the product states it: every sentence and
/// every total is made from <see cref="MinutesPerPoint"/>. Measured: run 124e7361 (18 knots, 3°, 1 h 59 min by its own record;
/// docs/proof/studio-live-solve/README.md). Other recorded points took 1 h 42 min to 2 h 23 min, so it is an estimate, not a limit.
/// </summary>
public static class SolveTimeEstimate
{
    public const int MinutesPerPoint = 120;

    /// <summary>"about n hours".</summary>
    public static string Words { get; } = string.Create(CultureInfo.InvariantCulture, $"about {MinutesPerPoint / 60.0:0.#} hours");

    /// <summary>When <paramref name="points"/> points started one after another at <paramref name="start"/> should end.</summary>
    public static DateTime Finish(DateTime start, int points) => start.AddMinutes((double)MinutesPerPoint * points);
}

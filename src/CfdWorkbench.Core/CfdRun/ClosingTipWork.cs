using System.Globalization;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// The work of one closing-tip mesh: its processors (all of them, unless it is told otherwise), and the looks for a cancel. Every loop over nodes, cells or cuts takes its parts through here, so a
/// cancel is heard after one part of each processor at the most. <paramref name="looked"/> gets the number of each look, for a check that counts them.
/// </summary>
internal sealed class ClosingTipWork(CancellationToken cancellation = default, Action<int>? looked = null, int? processors = null)
{
    /// <summary>The nodes or cells of one part, and the cuts of one: a cut is a column of thousands of nodes.</summary>
    public const int Part = 16_384, Cuts = 2;

    private readonly ParallelOptions options = new() { CancellationToken = cancellation, MaxDegreeOfParallelism = processors ?? Environment.ProcessorCount };
    private int looks;

    public CancellationToken Cancellation => cancellation;

    public void Look()
    {
        cancellation.ThrowIfCancellationRequested();
        int number = Interlocked.Increment(ref looks);
        looked?.Invoke(number);
    }

    /// <summary>For a loop that goes one by one: looks at the first of each part.</summary>
    public void LookAt(int k)
    {
        if (k % Part == 0) Look();
    }

    /// <summary>Does it for 0 to <paramref name="count"/>, part by part on all processors. What it does for one may not hang on another.</summary>
    public void Each(int count, Action<int> take, int part = Part) => Parallel.For(0, (count + part - 1) / part, options, p =>
    {
        Look();
        int end = (int)Math.Min(count, (long)(p + 1) * part);
        for (int k = p * part; k < end; k++) take(k);
    });

    /// <summary>
    /// Refuses a list that is longer than an array may be, before its length is made an integer: a first cell of 1e-13 m asks for 1e13 cells. Counts come
    /// as floating-point numbers, in which no product of them runs over; one that is no number is refused too.
    /// </summary>
    public static void RequireRoom(double entries, double firstCell)
    {
        if (!(entries <= Array.MaxLength))
            throw new ContractError("CFD-FIRST-CELL-INVALID", string.Create(CultureInfo.InvariantCulture, $"The closing-tip mesher makes no mesh with a first cell height of {firstCell / 2e3:0.0e+0} m: it asks for more cells than one mesh can hold. Choose a larger first cell or a smaller domain."));
    }
}

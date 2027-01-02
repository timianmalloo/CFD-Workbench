using CfdWorkbench.Core.Assistant;

namespace CfdWorkbench.Analysis.Assistant;

public enum PaidWorkKind { Council, Evaluation, Request }

/// <param name="Sent">Requests that left this window.</param>
/// <param name="Measured">Dollars by reported usage.</param>
/// <param name="Open">The most that the requests without a reported usage can cost: those still out, and those that reported none.</param>
/// <param name="Unpriced">Requests without a reported usage whose model has no price on file.</param>
public sealed record PaidCost(int Sent, decimal Measured, bool MeasuredIsAtMost, decimal Open, int Unpriced);

/// <summary>One piece of paid work of one window: what runs, what it cost until now, and how it is stopped. Each request is counted where
/// it leaves, so no other window and no earlier run is in the sum.</summary>
public sealed class PaidWork : IDisposable
{
    private readonly object gate = new();
    private readonly CancellationTokenSource stop;
    private readonly Action<PaidWork> ended;
    private readonly TaskCompletionSource end = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private PaidCost cost = new(0, 0, false, 0, 0);

    internal PaidWork(PaidWorkKind kind, AssistantProviderKind provider, string modelId, int models, CancellationTokenSource stop, Action<PaidWork> ended) =>
        (Kind, Provider, ModelId, Models, this.stop, this.ended) = (kind, provider, modelId, models, stop, ended);

    public PaidWorkKind Kind { get; }
    public AssistantProviderKind Provider { get; }
    public string ModelId { get; }
    public int Models { get; }
    /// <summary>Completes when the work is over and what it gave is where it belongs.</summary>
    public Task Ended => end.Task;
    public PaidCost Cost { get { lock (gate) return cost; } }

    /// <param name="most">The most that the request can cost; null when its model has no price.</param>
    public void Sent(decimal? most)
    {
        lock (gate)
            cost = cost with { Sent = cost.Sent + 1, Open = cost.Open + (most ?? 0), Unpriced = cost.Unpriced + (most == null ? 1 : 0) };
    }

    /// <summary>A request that <see cref="Sent"/> counted reported its usage.</summary>
    public void Settled(decimal? most, decimal dollars, bool isAtMost)
    {
        lock (gate)
            cost = cost with
            {
                Measured = cost.Measured + dollars, MeasuredIsAtMost = cost.MeasuredIsAtMost || isAtMost,
                Open = cost.Open - (most ?? 0), Unpriced = cost.Unpriced - (most == null ? 1 : 0)
            };
    }

    public void Stop()
    {
        try { stop.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    public void Dispose()
    {
        ended(this);
        end.TrySetResult();
    }
}

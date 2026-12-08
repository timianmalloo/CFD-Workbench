namespace CfdWorkbench.Desktop;

/// <summary>
/// The accepted-state reads of one gesture frame's broadcast (track Q, a Ruling 292 follow-up). A moving drag frame changes only
/// the draft, and its session update runs before the scope opens, so inside the frame's synchronous broadcast every pane reads
/// each kind of session state once and all panes see one view. Outside a scope every read goes to the session, as before.
/// Staleness rule: a write from another thread that lands during a frame's broadcast is shown by the next broadcast, which
/// that write's own completion posts. UI thread only.
/// </summary>
public sealed class FrameReads
{
    private readonly Dictionary<string, object?> values = new(StringComparer.Ordinal);
    private bool open;

    /// <summary>Opens the scope for one broadcast; disposing it drops every value read inside it.</summary>
    public Scope Begin()
    {
        values.Clear();
        open = true;
        return new Scope(this);
    }

    /// <summary>The value of <paramref name="read"/> under <paramref name="key"/>: read once inside a scope, every time outside one.
    /// A read that throws stores nothing, so the next caller reads (and throws) again.</summary>
    public T Read<T>(string key, Func<T> read)
    {
        if (!open) return read();
        if (values.TryGetValue(key, out var value)) return (T)value!;
        var result = read();
        values[key] = result;
        return result;
    }

    public readonly struct Scope(FrameReads owner) : IDisposable
    {
        public void Dispose()
        {
            owner.open = false;
            owner.values.Clear();
        }
    }
}

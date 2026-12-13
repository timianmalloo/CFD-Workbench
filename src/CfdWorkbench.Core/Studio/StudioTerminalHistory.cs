namespace CfdWorkbench.Core.Studio;

/// <summary>Result of one Up/Down shell history navigation step.</summary>
public sealed record StudioHistoryNavigation(bool Handled, string Text, int CaretIndex);

/// <summary>
/// Pure zero-I/O bounded ring buffer for CFD Studio terminal prompt history,
/// supporting line-aware Up/Down navigation (first/last line or <c>forceHistory</c> for Alt+Up/Down),
/// in-progress <see cref="DraftStash"/> preservation, and recoverable <see cref="EscStash"/> restoration.
/// </summary>
/// <remarks>
/// Method names deliberately avoid <c>ArchitectureTests.cs</c> banned names/prefixes
/// (<c>ProfileAt</c>, <c>Cancel</c>, <c>Undo</c>, <c>Redo</c>, <c>Begin*</c>, <c>Update*</c>, <c>Apply*</c>).
/// </remarks>
public sealed class StudioTerminalHistory
{
    private readonly int capacity;
    private readonly List<string> entries = [];
    private int cursor = -1;
    private string? draftStash;
    private string? escStash;

    public StudioTerminalHistory(int capacity = 128)
    {
        if (capacity < 1)
            throw new ArgumentOutOfRangeException(nameof(capacity), "History capacity must be at least 1.");
        this.capacity = capacity;
    }

    public int Count => entries.Count;
    public int Capacity => capacity;
    public bool HasEscStash => !string.IsNullOrEmpty(escStash);
    public string? DraftStash => draftStash;
    public string? EscStash => escStash;
    public bool IsBrowsingHistory => cursor >= 0;

    public void RecordSubmitted(string? text)
    {
        cursor = -1;
        draftStash = null;
        escStash = null;

        string normalized = NormalizeLineEndings(text).Trim();
        if (string.IsNullOrEmpty(normalized))
            return;

        if (entries.Count > 0 && string.Equals(entries[^1], normalized, StringComparison.Ordinal))
            return;

        entries.Add(normalized);
        while (entries.Count > capacity)
            entries.RemoveAt(0);
    }

    public string StashOnEscape(string? currentText)
    {
        if (!string.IsNullOrEmpty(currentText))
            escStash = NormalizeLineEndings(currentText);

        cursor = -1;
        draftStash = null;
        return "";
    }

    public void NotifyUserEdited()
    {
        cursor = -1;
        draftStash = null;
    }

    public StudioHistoryNavigation NavigatePrevious(string? currentText, int caretIndex, bool forceHistory = false)
    {
        string text = currentText ?? "";
        int clampedCaret = Math.Clamp(caretIndex, 0, text.Length);
        if (!forceHistory && !IsOnFirstLine(text, clampedCaret))
            return new StudioHistoryNavigation(false, text, clampedCaret);

        // Recoverable Esc stash restores first on an empty prompt before walking submitted history.
        if (cursor == -1 && string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(escStash))
        {
            string restored = escStash;
            escStash = null;
            return new StudioHistoryNavigation(true, restored, restored.Length);
        }

        if (entries.Count == 0)
            return new StudioHistoryNavigation(false, text, clampedCaret);

        if (cursor == -1)
        {
            draftStash = text;
            cursor = entries.Count - 1;
        }
        else if (cursor > 0)
        {
            cursor--;
        }

        string selected = entries[cursor];
        return new StudioHistoryNavigation(true, selected, selected.Length);
    }

    public StudioHistoryNavigation NavigateNext(string? currentText, int caretIndex, bool forceHistory = false)
    {
        string text = currentText ?? "";
        int clampedCaret = Math.Clamp(caretIndex, 0, text.Length);
        if (!forceHistory && !IsOnLastLine(text, clampedCaret))
            return new StudioHistoryNavigation(false, text, clampedCaret);

        if (cursor == -1)
            return new StudioHistoryNavigation(false, text, clampedCaret);

        if (cursor < entries.Count - 1)
        {
            cursor++;
            string selected = entries[cursor];
            return new StudioHistoryNavigation(true, selected, selected.Length);
        }

        string restoredDraft = draftStash ?? "";
        cursor = -1;
        draftStash = null;
        return new StudioHistoryNavigation(true, restoredDraft, restoredDraft.Length);
    }

    public static bool IsOnFirstLine(string? text, int caretIndex)
    {
        if (string.IsNullOrEmpty(text))
            return true;
        int clamped = Math.Clamp(caretIndex, 0, text.Length);
        ReadOnlySpan<char> before = text.AsSpan(0, clamped);
        return before.IndexOfAny('\n', '\r') < 0;
    }

    public static bool IsOnLastLine(string? text, int caretIndex)
    {
        if (string.IsNullOrEmpty(text))
            return true;
        int clamped = Math.Clamp(caretIndex, 0, text.Length);
        ReadOnlySpan<char> after = text.AsSpan(clamped);
        return after.IndexOfAny('\n', '\r') < 0;
    }

    private static string NormalizeLineEndings(string? text) =>
        string.IsNullOrEmpty(text)
            ? ""
            : text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
}

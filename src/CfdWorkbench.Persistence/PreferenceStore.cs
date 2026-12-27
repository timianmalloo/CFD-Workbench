using System.Buffers;
using System.Text.Json;
using CfdWorkbench.Core;

namespace CfdWorkbench.Persistence;

public sealed record LayoutLoad(LayoutDocument Layout, string Outcome, IReadOnlyList<string> Codes,
    int DroppedPanes, int Clamped, bool NeverWrite, bool SessionOnly, string? DiskSha256);

public sealed record RecentLoad(IReadOnlyList<RecentEntry> Entries, string Outcome, IReadOnlyList<string> Codes,
    bool NeverWrite, bool SessionOnly, string? DiskSha256);

public sealed record PrefSave(string Outcome, string? Code, bool PublicationKnown, bool DurabilityConfirmed, bool Retried, string? ClaimPath);

public sealed record TextSizeLoad(int Percent, string Outcome, IReadOnlyList<string> Codes, bool NeverWrite, bool SessionOnly, string? DiskSha256);

public sealed record UnitsLoad(string Units, string Outcome, IReadOnlyList<string> Codes, bool NeverWrite, bool SessionOnly, string? DiskSha256);

/// <summary>Full unit-preference triple (<c>units</c>, <c>forceUnit</c>, <c>speedUnit</c>) read from <c>cfdw-display</c> v1 (Wave 6 #1).</summary>
public sealed record UnitPreferencesLoad(string Units, string ForceUnit, string SpeedUnit, string Outcome, IReadOnlyList<string> Codes, bool NeverWrite, bool SessionOnly, string? DiskSha256);

public sealed record CombViewLoad(double? Scale, int Density, bool Visible, string Outcome, IReadOnlyList<string> Codes, bool NeverWrite, bool SessionOnly, string? DiskSha256);

/// <summary>Studio's prompt/viewer split ratio, prompt layout ("inline" or "docked"), and side-pane width as read from <c>cfdw-display</c>, with the load outcome.</summary>
public sealed record StudioLayoutLoad(double SplitRatio, string PromptLayout, string Outcome, IReadOnlyList<string> Codes, bool NeverWrite, bool SessionOnly, string? DiskSha256, double SidePaneWidth = DisplayPreferences.DefaultStudioSidePaneWidth);

/// <summary>
/// <c>cfdw-display</c> version 1 (DN-5): the view settings of one installation user. <c>textSize</c> is a whole percent in
/// <see cref="TextSizes"/>. Optional members, each absent meaning its default: <c>units</c> ("metric" or "imperial"; Ruling 121),
/// <c>combScale</c> (a gain in <see cref="CombScales"/>; absent is Auto), <c>combDensity</c> (in <see cref="CombDensities"/>;
/// absent is 32) and <c>combVisible</c> (the plan Curvature comb on; absent is off) (Rulings 205-207), <c>studioSplitRatio</c> (Studio's
/// prompt-pane share in [0.25, 0.75]; absent is 0.38) and <c>studioPromptLayout</c> ("inline" or "docked"; absent is inline) (Ruling 356
/// STU-SPLIT, STU-STREAM). The ladders are owned
/// here; the rail comb derives from them.
/// <para>
/// Two classes of fault, both never-write (the file is kept byte for byte, Ruling 206). A <b>structure</b> fault affects the
/// whole file: not JSON, a BOM, over <see cref="MaxBytes"/>, the wrong format, a version other than 1, a repeated or unknown
/// member, or no <c>textSize</c>. Every setting reads its default. A newer version is the same, and is never overwritten.
/// A <b>value</b> fault affects only its member: a known member of the wrong type or outside its set reads its own default
/// and every sound member keeps its value; the reader reports <c>DISPLAY-SCHEMA</c>.
/// </para>
/// <see cref="Parse"/> never throws. <see cref="Serialize"/> keeps one rule for the set: it throws on an out-of-set value.
/// </summary>
public static class DisplayPreferences
{
    public const string FormatName = "cfdw-display";
    public const int CurrentVersion = 1;
    public const int MaxBytes = 4 * 1024;
    public const int DefaultTextSize = 100;
    public const int DefaultCombDensity = 32;
    public const string Metric = "metric";
    public const string Imperial = "imperial";
    public static readonly IReadOnlyList<int> TextSizes = [100, 125, 150, 200];
    /// <summary>The rail comb's fixed gains, "30 px = N per metre" (the 1-2-5 ladder).</summary>
    public static readonly IReadOnlyList<double> CombScales = [0.5, 1, 2, 5, 10, 20, 50, 100, 200];
    public static readonly IReadOnlyList<int> CombDensities = [16, 32, 64, 128];
    public const double DefaultStudioSplitRatio = 0.38;
    public const double MinStudioSplitRatio = 0.25;
    public const double MaxStudioSplitRatio = 0.75;
    public const double DefaultStudioSidePaneWidth = 300.0;
    public const double MinStudioSidePaneWidth = 220.0;
    public const double MaxStudioSidePaneWidth = 760.0;
    public const string PromptLayoutInline = "inline";
    public const string PromptLayoutDocked = "docked";
    public const string ForceMass = "mass";
    public const string ForceNewtons = "newtons";
    public const string SpeedKnots = "knots";
    public const string SpeedMetersPerSecond = "mps";

    /// <summary>The split ratio a save writes: clamped to [0.25, 0.75]; a non-finite ratio is the default.</summary>
    public static double ClampStudioSplitRatio(double ratio) =>
        double.IsFinite(ratio) ? Math.Clamp(ratio, MinStudioSplitRatio, MaxStudioSplitRatio) : DefaultStudioSplitRatio;

    /// <summary>The Studio side-pane width a save writes: clamped to [220, 760]; a non-finite width is the default (300).</summary>
    public static double ClampStudioSidePaneWidth(double width) =>
        double.IsFinite(width) ? Math.Clamp(width, MinStudioSidePaneWidth, MaxStudioSidePaneWidth) : DefaultStudioSidePaneWidth;

    private static bool InStudioRange(double ratio) => double.IsFinite(ratio) && ratio >= MinStudioSplitRatio && ratio <= MaxStudioSplitRatio;
    private static bool InStudioSidePaneWidthRange(double width) => double.IsFinite(width) && width >= MinStudioSidePaneWidth && width <= MaxStudioSidePaneWidth;

    public sealed record DisplayParse(int TextSize, IReadOnlyList<string> Codes, bool NeverWrite, string Units = Metric,
        double? CombScale = null, int CombDensity = DefaultCombDensity, bool CombVisible = false,
        double StudioSplitRatio = DefaultStudioSplitRatio, string StudioPromptLayout = PromptLayoutInline,
        string ForceUnit = ForceMass, string SpeedUnit = SpeedKnots,
        double StudioSidePaneWidth = DefaultStudioSidePaneWidth);

    public static DisplayParse Parse(ReadOnlySpan<byte> bytes)
    {
        try
        {
            bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            var peek = LayoutCodec.Peek(bom ? bytes[3..] : bytes);
            if (!peek.Failed && peek.Format == FormatName && peek.Version is > CurrentVersion)
                return new DisplayParse(DefaultTextSize, ["LAYOUT-VERSION"], true);
            if (bom || bytes.Length > MaxBytes || peek.Failed || peek.Format != FormatName || peek.Version != CurrentVersion)
                return Unreadable();
            using var doc = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 2 });
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in doc.RootElement.EnumerateObject())
                if (property.Name is not ("format" or "version" or "textSize" or "units" or "combScale" or "combDensity" or "combVisible"
                        or "studioSplitRatio" or "studioPromptLayout" or "forceUnit" or "speedUnit" or "studioSidePaneWidth")
                    || !names.Add(property.Name)) return Unreadable();
            if (!doc.RootElement.TryGetProperty("textSize", out var value)) return Unreadable();
            bool valueFault = false;
            int size = DefaultTextSize;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int named) && TextSizes.Contains(named)) size = named;
            else valueFault = true;
            string units = Metric;
            if (doc.RootElement.TryGetProperty("units", out var unitsValue))
            {
                string? text = unitsValue.ValueKind == JsonValueKind.String ? unitsValue.GetString() : null;
                if (text is Metric or Imperial) units = text;
                else valueFault = true;
            }
            double? scale = null;
            if (doc.RootElement.TryGetProperty("combScale", out var scaleValue))
            {
                if (scaleValue.ValueKind == JsonValueKind.Number && scaleValue.TryGetDouble(out double gain) && CombScales.Contains(gain)) scale = gain;
                else valueFault = true;
            }
            int density = DefaultCombDensity;
            if (doc.RootElement.TryGetProperty("combDensity", out var densityValue))
            {
                if (densityValue.ValueKind == JsonValueKind.Number && densityValue.TryGetInt32(out int teeth) && CombDensities.Contains(teeth)) density = teeth;
                else valueFault = true;
            }
            bool visible = false;
            if (doc.RootElement.TryGetProperty("combVisible", out var visibleValue))
            {
                if (visibleValue.ValueKind is JsonValueKind.True or JsonValueKind.False) visible = visibleValue.GetBoolean();
                else valueFault = true;
            }
            double split = DefaultStudioSplitRatio;
            if (doc.RootElement.TryGetProperty("studioSplitRatio", out var splitValue))
            {
                if (splitValue.ValueKind == JsonValueKind.Number && splitValue.TryGetDouble(out double share) && InStudioRange(share)) split = share;
                else valueFault = true;
            }
            string layout = PromptLayoutInline;
            if (doc.RootElement.TryGetProperty("studioPromptLayout", out var layoutValue))
            {
                string? text = layoutValue.ValueKind == JsonValueKind.String ? layoutValue.GetString() : null;
                if (text is PromptLayoutInline or PromptLayoutDocked) layout = text;
                else valueFault = true;
            }
            string forceUnit = ForceMass;
            if (doc.RootElement.TryGetProperty("forceUnit", out var forceValue))
            {
                string? text = forceValue.ValueKind == JsonValueKind.String ? forceValue.GetString() : null;
                if (text is ForceMass or ForceNewtons) forceUnit = text;
                else valueFault = true;
            }
            string speedUnit = SpeedKnots;
            if (doc.RootElement.TryGetProperty("speedUnit", out var speedValue))
            {
                string? text = speedValue.ValueKind == JsonValueKind.String ? speedValue.GetString() : null;
                if (text is SpeedKnots or SpeedMetersPerSecond) speedUnit = text;
                else valueFault = true;
            }
            double sidePaneWidth = DefaultStudioSidePaneWidth;
            if (doc.RootElement.TryGetProperty("studioSidePaneWidth", out var sideWidthValue))
            {
                if (sideWidthValue.ValueKind == JsonValueKind.Number && sideWidthValue.TryGetDouble(out double px) && InStudioSidePaneWidthRange(px))
                    sidePaneWidth = px;
                else
                    valueFault = true;
            }
            return new DisplayParse(size, valueFault ? ["DISPLAY-SCHEMA"] : [], valueFault, units, scale, density, visible, split, layout, forceUnit, speedUnit, sidePaneWidth);
        }
        catch (Exception)
        {
            return Unreadable();
        }
    }

    /// <summary>
    /// The document for the given settings. Written only when not default: <c>units</c> when imperial, <c>combScale</c> unless Auto
    /// (null), <c>combDensity</c> unless 32, <c>combVisible</c> only when true, <c>studioSplitRatio</c> unless 0.38, <c>studioPromptLayout</c>
    /// unless inline, <c>forceUnit</c> unless mass, <c>speedUnit</c> unless knots. An out-of-set value is a caller defect and throws.
    /// </summary>
    public static byte[] Serialize(int textSize, string units = Metric, double? combScale = null, int combDensity = DefaultCombDensity, bool combVisible = false,
        double studioSplitRatio = DefaultStudioSplitRatio, string studioPromptLayout = PromptLayoutInline,
        string forceUnit = ForceMass, string speedUnit = SpeedKnots,
        double studioSidePaneWidth = DefaultStudioSidePaneWidth)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(InStudioRange(studioSplitRatio), true, nameof(studioSplitRatio));
        ArgumentOutOfRangeException.ThrowIfNotEqual(InStudioSidePaneWidthRange(studioSidePaneWidth), true, nameof(studioSidePaneWidth));
        ArgumentOutOfRangeException.ThrowIfNotEqual(studioPromptLayout is PromptLayoutInline or PromptLayoutDocked, true, nameof(studioPromptLayout));
        ArgumentOutOfRangeException.ThrowIfNotEqual(forceUnit is ForceMass or ForceNewtons, true, nameof(forceUnit));
        ArgumentOutOfRangeException.ThrowIfNotEqual(speedUnit is SpeedKnots or SpeedMetersPerSecond, true, nameof(speedUnit));
        ArgumentOutOfRangeException.ThrowIfNotEqual(units is Metric or Imperial, true, nameof(units));
        ArgumentOutOfRangeException.ThrowIfNotEqual(TextSizes.Contains(textSize), true, nameof(textSize));
        ArgumentOutOfRangeException.ThrowIfNotEqual(combScale is null || CombScales.Contains(combScale.Value), true, nameof(combScale));
        ArgumentOutOfRangeException.ThrowIfNotEqual(CombDensities.Contains(combDensity), true, nameof(combDensity));
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteString("format", FormatName);
            writer.WriteNumber("version", CurrentVersion);
            writer.WriteNumber("textSize", textSize);
            if (units == Imperial) writer.WriteString("units", units);
            if (combScale is { } gain) writer.WriteNumber("combScale", gain);
            if (combDensity != DefaultCombDensity) writer.WriteNumber("combDensity", combDensity);
            if (combVisible) writer.WriteBoolean("combVisible", true);
            if (studioSplitRatio != DefaultStudioSplitRatio) writer.WriteNumber("studioSplitRatio", studioSplitRatio);
            if (studioPromptLayout != PromptLayoutInline) writer.WriteString("studioPromptLayout", studioPromptLayout);
            if (forceUnit != ForceMass) writer.WriteString("forceUnit", forceUnit);
            if (speedUnit != SpeedKnots) writer.WriteString("speedUnit", speedUnit);
            if (Math.Abs(studioSidePaneWidth - DefaultStudioSidePaneWidth) > 1e-6) writer.WriteNumber("studioSidePaneWidth", studioSidePaneWidth);
            writer.WriteEndObject();
        }
        return buffer.WrittenSpan.ToArray();
    }

    private static DisplayParse Unreadable() => new(DefaultTextSize, ["DISPLAY-SCHEMA"], true);
}

/// <summary>Installation preferences under <paramref name="root"/>/<c>layout</c>, <c>recent</c> (§4) and <c>display</c> (DN-5).</summary>
public sealed class PreferenceStore(string root, Func<IProjectStore> storeFactory)
{
    private Func<string, bool> ownerProbe = WindowsOwner;
    internal PreferenceStore(string root, Func<IProjectStore> storeFactory, Func<string, bool> ownerProbe) : this(root, storeFactory) => this.ownerProbe = ownerProbe;
    private static bool WindowsOwner(string path) => !OperatingSystem.IsWindows() || WindowsNative.OwnedByCurrentUser(path);
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly object sync = new();
    private readonly HashSet<string> pending = new(StringComparer.Ordinal);
    private IReadOnlySet<string> registered = new HashSet<string>(StringComparer.Ordinal);
    private string? layoutHash;
    private string? recentHash;
    private WorkspaceId? lastActive;
    private bool layoutNeverWrite;
    private bool recentNeverWrite;
    private bool layoutSession;
    private bool recentSession;
    private bool layoutHeld;
    private bool recentHeld;
    private string? layoutBlock;
    private string? recentBlock;
    private string? displayHash;
    private bool displayNeverWrite;
    private bool displaySession;
    private bool displayHeld;
    private string? displayBlock;
    private int textSizeWanted = DisplayPreferences.DefaultTextSize;
    private string unitsWanted = DisplayPreferences.Metric;
    private string forceUnitWanted = DisplayPreferences.ForceMass;
    private string speedUnitWanted = DisplayPreferences.SpeedKnots;
    private bool textSizeSet, unitsSet, forceUnitSet, speedUnitSet;
    private double? combScaleWanted;
    private int combDensityWanted = DisplayPreferences.DefaultCombDensity;
    private bool combVisibleWanted;
    private bool combSet;
    private double studioSplitWanted = DisplayPreferences.DefaultStudioSplitRatio;
    private string studioLayoutWanted = DisplayPreferences.PromptLayoutInline;
    private bool studioSet;
    private double studioSidePaneWidthWanted = DisplayPreferences.DefaultStudioSidePaneWidth;
    private bool studioSidePaneWidthSet;

    private string LayoutDir => Path.Combine(root, "layout");
    private string RecentDir => Path.Combine(root, "recent");
    private string LayoutPath => Path.Combine(LayoutDir, "layout.json");
    private string RecentPath => Path.Combine(RecentDir, "recent.json");
    private string DisplayDir => Path.Combine(root, "display");
    private string DisplayPath => Path.Combine(DisplayDir, "display.json");
    private static string Claim(string directory) => Path.Combine(directory, ".cfd-writer.claim");

    public async Task<LayoutLoad> LoadLayoutAsync(IReadOnlySet<string> registeredPanes, CancellationToken ct)
    {
        registered = registeredPanes ?? new HashSet<string>(StringComparer.Ordinal);
        var presets = LayoutCodec.Presets(WorkspaceId.Planform, registered);
        if (UnsafeForLoad(root) || UnsafeForLoad(LayoutDir))
        {
            layoutSession = true;
            lastActive = presets.Active;
            return new LayoutLoad(presets, "session-only", ["LAYOUT-SESSION-ONLY"], 0, 0, true, true, null);
        }
        if (!File.Exists(LayoutPath))
        {
            lastActive = presets.Active;
            layoutHash = null;
            return new LayoutLoad(presets, "preset-first-run", [], 0, 0, false, false, null);
        }
        var (read, error) = await Read(LayoutPath, ct).ConfigureAwait(false);
        if (error is not null) return LayoutReadFailed(presets, error);
        var parsed = LayoutCodec.Parse(read!.Image, registered);
        lastActive = parsed.Document.Active;
        if (parsed.NeverWrite)
        {
            layoutNeverWrite = true;
            layoutBlock = parsed.Codes.Count == 0 ? "LAYOUT-VERSION" : parsed.Codes[0];
            return new LayoutLoad(parsed.Document, "never-write", parsed.Codes, parsed.DroppedPanes, parsed.Clamped, true, true, read.DiskSha256);
        }
        layoutHash = read.DiskSha256;
        string outcome = parsed.Codes.Contains("LAYOUT-SCHEMA") ? "preset-fallback" : "restored";
        return new LayoutLoad(parsed.Document, outcome, parsed.Codes, parsed.DroppedPanes, parsed.Clamped, false, false, read.DiskSha256);
    }

    public async Task<PrefSave> SaveLayoutAsync(Func<LayoutDocument> snapshot, IReadOnlySet<string> changedWorkspaces, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        lock (sync)
        {
            if (changedWorkspaces is not null)
                foreach (var id in changedWorkspaces)
                    if (!string.IsNullOrEmpty(id)) pending.Add(id);
        }
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (Linked(root) || Linked(LayoutDir) || layoutSession) return Session();
            if (layoutNeverWrite) return new PrefSave("never-write", layoutBlock ?? "LAYOUT-VERSION", false, false, false, null);
            if (layoutHeld) return new PrefSave("claim-held", "DOC-CONFLICT", false, false, false, Claim(LayoutDir));
            if (!EnsureDir(LayoutDir)) { layoutSession = true; return Session(); }
            var snap = snapshot();
            string[] mine;
            lock (sync) mine = pending.ToArray();
            var image = LayoutCodec.Serialize(snap);
            var first = await Write(LayoutPath, image, layoutHash, ct).ConfigureAwait(false);
            if (first.Code == "OK")
            {
                CommitLayout(snap, first, mine);
                return Saved(first, false);
            }
            if (first.Code != "DOC-CONFLICT") return Failed(first);
            return await ResolveLayout(snap, mine, image, ct).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }

    public async Task<RecentLoad> LoadRecentAsync(CancellationToken ct)
    {
        if (UnsafeForLoad(root) || UnsafeForLoad(RecentDir))
        {
            recentSession = true;
            return new RecentLoad([], "session-only", ["LAYOUT-SESSION-ONLY"], true, true, null);
        }
        if (!File.Exists(RecentPath))
        {
            recentHash = null;
            return new RecentLoad([], "absent", [], false, false, null);
        }
        var (read, error) = await Read(RecentPath, ct).ConfigureAwait(false);
        if (error is not null) return RecentReadFailed(error);
        var parsed = RecentList.Parse(read!.Image);
        if (parsed.NeverWrite)
        {
            recentNeverWrite = true;
            recentBlock = parsed.Codes.Count == 0 ? "LAYOUT-VERSION" : parsed.Codes[0];
            return new RecentLoad([], "never-write", parsed.Codes, true, true, read.DiskSha256);
        }
        recentHash = read.DiskSha256;
        return new RecentLoad(parsed.Entries, parsed.Codes.Count == 0 ? "restored" : "preset-fallback", parsed.Codes, false, false, read.DiskSha256);
    }

    public async Task<PrefSave> UpdateRecentAsync(RecentOp op, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(op);
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (Linked(root) || Linked(RecentDir) || recentSession) return Session();
            if (recentHeld) return new PrefSave(op is RecentOp.Clear ? "Recent list not cleared" : "claim-held", "DOC-CONFLICT", false, false, false, Claim(RecentDir));
            if (op is RecentOp.Add add && !RecentList.Accepts(add.Path))
                return new PrefSave("rejected", "RECENT-SCHEMA", false, false, false, null);
            if (recentNeverWrite)
                return new PrefSave(op is RecentOp.Clear ? "Recent list not cleared" : "never-write", recentBlock ?? "LAYOUT-VERSION", false, false, false, null);
            if (!EnsureDir(RecentDir)) { recentSession = true; return Session(); }
            var (entries, hash, blocked) = await CurrentRecent(ct).ConfigureAwait(false);
            if (blocked is not null)
                return op is RecentOp.Clear ? new PrefSave("Recent list not cleared", blocked.Code, false, false, false, null) : blocked;
            var image = RecentList.Serialize(RecentList.Apply(entries, op));
            var first = await Write(RecentPath, image, hash, ct).ConfigureAwait(false);
            if (first.Code == "OK")
            {
                recentHash = first.PublishedSha256;
                return Saved(first, false);
            }
            if (first.Code != "DOC-CONFLICT") return op is RecentOp.Clear ? NotCleared(first.Code, false) : Failed(first);
            return await ResolveRecent(op, image, hash, ct).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }

    private async Task<PrefSave> ResolveLayout(LayoutDocument snap, string[] mine, byte[] image, CancellationToken ct)
    {
        var (read, error) = await Read(LayoutPath, ct).ConfigureAwait(false);
        if (error is not null || read is null)
        {
            layoutNeverWrite = true;
            layoutBlock = error ?? "DOC-IO";
            return new PrefSave("never-write", layoutBlock, false, false, true, null);
        }
        var peek = LayoutCodec.Peek(read.Image);
        if (!peek.Failed && peek.Format == LayoutDocument.FormatName && peek.Version is > LayoutDocument.CurrentVersion)
        {
            layoutNeverWrite = true;
            layoutBlock = "LAYOUT-VERSION";
            return new PrefSave("never-write", "LAYOUT-VERSION", false, false, false, null);
        }
        if (read.DiskSha256 == layoutHash)
        {
            var retry = await Write(LayoutPath, image, layoutHash, ct).ConfigureAwait(false);
            if (retry.Code == "OK")
            {
                CommitLayout(snap, retry, mine);
                return Saved(retry, true);
            }
            return HoldLayout();
        }
        var parsed = LayoutCodec.Parse(read.Image, registered);
        if (parsed.NeverWrite || parsed.Codes.Contains("LAYOUT-SCHEMA"))
        {
            layoutNeverWrite = true;
            layoutBlock = parsed.Codes.Count == 0 ? "LAYOUT-SCHEMA" : parsed.Codes[0];
            return new PrefSave("never-write", layoutBlock, false, false, true, null);
        }
        var merged = Merge(parsed.Document, snap, mine);
        var retryMerge = await Write(LayoutPath, LayoutCodec.Serialize(merged), read.DiskSha256, ct).ConfigureAwait(false);
        if (retryMerge.Code == "OK")
        {
            CommitLayout(merged, retryMerge, mine);
            return Saved(retryMerge, true);
        }
        return HoldLayout();
    }

    private async Task<PrefSave> ResolveRecent(RecentOp op, byte[] image, string? hash, CancellationToken ct)
    {
        var (read, error) = await Read(RecentPath, ct).ConfigureAwait(false);
        if (error is not null || read is null)
            return op is RecentOp.Clear ? NotCleared(error ?? "DOC-IO", true) : HoldRecent(error);
        var parsed = RecentList.Parse(read.Image);
        if (parsed.NeverWrite)
        {
            recentNeverWrite = true;
            recentBlock = parsed.Codes.Count == 0 ? "LAYOUT-VERSION" : parsed.Codes[0];
            return new PrefSave(op is RecentOp.Clear ? "Recent list not cleared" : "never-write", recentBlock, false, false, false, null);
        }
        if (read.DiskSha256 == hash)
        {
            var retry = await Write(RecentPath, image, hash, ct).ConfigureAwait(false);
            if (retry.Code == "OK") { recentHash = retry.PublishedSha256; return Saved(retry, true); }
            return op is RecentOp.Clear ? NotCleared(retry.Code, true) : HoldRecent(retry.Code);
        }
        var reapplied = RecentList.Serialize(RecentList.Apply(parsed.Entries, op));
        var second = await Write(RecentPath, reapplied, read.DiskSha256, ct).ConfigureAwait(false);
        if (second.Code == "OK") { recentHash = second.PublishedSha256; return Saved(second, true); }
        return op is RecentOp.Clear ? NotCleared(second.Code, true) : HoldRecent(second.Code);
    }

    private async Task<(IReadOnlyList<RecentEntry> Entries, string? Hash, PrefSave? Blocked)> CurrentRecent(CancellationToken ct)
    {
        if (!File.Exists(RecentPath)) return ([], null, null);
        var (read, error) = await Read(RecentPath, ct).ConfigureAwait(false);
        if (error is not null)
        {
            if (SessionOnlyCode(error)) recentSession = true;
            else { recentNeverWrite = true; recentBlock = error; }
            return ([], null, new PrefSave("never-write", error, false, false, false, null));
        }
        var parsed = RecentList.Parse(read!.Image);
        if (parsed.NeverWrite)
        {
            recentNeverWrite = true;
            recentBlock = parsed.Codes.Count == 0 ? "LAYOUT-VERSION" : parsed.Codes[0];
            return ([], read.DiskSha256, new PrefSave("never-write", recentBlock, false, false, false, null));
        }
        recentHash = read.DiskSha256;
        return (parsed.Entries, read.DiskSha256, null);
    }

    private LayoutDocument Merge(LayoutDocument disk, LayoutDocument ours, IReadOnlyList<string> changed)
    {
        var want = new HashSet<WorkspaceId>();
        foreach (var name in changed)
            if (LayoutCodec.TryWorkspace(name, out var id)) want.Add(id);
        var map = new Dictionary<WorkspaceId, WorkspaceLayout>();
        foreach (var workspace in disk.Workspaces) map[workspace.Id] = workspace;
        foreach (var workspace in ours.Workspaces)
            if (want.Contains(workspace.Id)) map[workspace.Id] = workspace;
        bool switched = lastActive is WorkspaceId prior && ours.Active != prior;
        var active = switched ? ours.Active : disk.Active;
        if (!map.ContainsKey(active)) map[active] = LayoutCodec.Preset(active, registered);
        var list = new List<WorkspaceLayout>();
        foreach (var id in new[] { WorkspaceId.Planform, WorkspaceId.Precision, WorkspaceId.Review })
            if (map.TryGetValue(id, out var workspace)) list.Add(workspace);
        return new LayoutDocument(active, list);
    }

    private void CommitLayout(LayoutDocument document, SaveResult result, IReadOnlyList<string> mine)
    {
        layoutHash = result.PublishedSha256;
        lastActive = document.Active;
        lock (sync)
            foreach (var id in mine) pending.Remove(id);
    }

    private LayoutLoad LayoutReadFailed(LayoutDocument presets, string error)
    {
        lastActive = presets.Active;
        if (SessionOnlyCode(error))
        {
            layoutSession = true;
            return new LayoutLoad(presets, "session-only", ["LAYOUT-SESSION-ONLY", error], 0, 0, true, true, null);
        }
        layoutNeverWrite = true;
        layoutBlock = error;
        return new LayoutLoad(presets, "never-write", ["LAYOUT-SCHEMA", error], 0, 0, true, true, null);
    }

    private RecentLoad RecentReadFailed(string error)
    {
        if (SessionOnlyCode(error))
        {
            recentSession = true;
            return new RecentLoad([], "session-only", ["LAYOUT-SESSION-ONLY", error], true, true, null);
        }
        recentNeverWrite = true;
        recentBlock = error;
        return new RecentLoad([], "never-write", ["RECENT-SCHEMA", error], true, true, null);
    }

    private PrefSave HoldLayout()
    {
        layoutHeld = true;
        return new PrefSave("claim-held", "DOC-CONFLICT", false, false, true, Claim(LayoutDir));
    }

    private PrefSave HoldRecent(string? code)
    {
        recentHeld = true;
        return new PrefSave("claim-held", code ?? "DOC-CONFLICT", false, false, true, Claim(RecentDir));
    }

    private static PrefSave NotCleared(string? code, bool retried) =>
        new("Recent list not cleared", code, false, false, retried, null);

    private static PrefSave Saved(SaveResult result, bool retried) =>
        new("saved", null, result.PublicationKnown, result.DurabilityConfirmed, retried, null);

    private static PrefSave Failed(SaveResult result) =>
        new(result.Code == "DOC-CANCELLED" ? "cancelled" : "failed", result.Code, result.PublicationKnown, result.DurabilityConfirmed, false, null);

    private static bool SessionOnlyCode([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? code) => code is "DOC-UNSUPPORTED-PERSISTENCE" or "DOC-UNSUPPORTED-PLATFORM" or "DOC-NOT-A-FILE";
    private static PrefSave Session() => new("session-only", "LAYOUT-SESSION-ONLY", false, false, false, null);

    private async Task<SaveResult> Write(string path, byte[] image, string? expected, CancellationToken ct)
    {
        var store = storeFactory();
        try
        {
            return await store.SaveAsync(path, new SaveRequest(image, expected, Guid.NewGuid().ToString("D")), ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new SaveResult("DOC-CANCELLED", null, false, false);
        }
        catch (ContractError error)
        {
            return new SaveResult(error.Code, null, false, false);
        }
        finally
        {
            if (store is IDisposable disposable) disposable.Dispose();
        }
    }

    private async Task<(ReadResult? Read, string? Error)> Read(string path, CancellationToken ct)
    {
        var store = storeFactory();
        try
        {
            return (await store.ReadAsync(path, ct).ConfigureAwait(false), null);
        }
        catch (OperationCanceledException)
        {
            return (null, "DOC-CANCELLED");
        }
        catch (ContractError error)
        {
            return (null, error.Code);
        }
        finally
        {
            if (store is IDisposable disposable) disposable.Dispose();
        }
    }

    /// <summary>
    /// Reads the Text size. Holds the store gate, so a save issued meanwhile waits and never races the hash. A file-system
    /// exception is a <c>failed</c>/<c>DOC-IO</c> outcome at 100 % and the file is not rewritten this session.
    /// </summary>
    public async Task<TextSizeLoad> LoadTextSizeAsync(CancellationToken ct) => (await LoadDisplayAsync(ct).ConfigureAwait(false)).Text;

    private static readonly DisplayPreferences.DisplayParse DefaultParse = new(DisplayPreferences.DefaultTextSize, [], false);

    /// <summary>
    /// One read of the display file under the store gate, returning the outcome and the parse together: every reader gets its own
    /// values, never a field another concurrent reader reset (join ring, epoch 88). A path that read no sound file returns every default.
    /// </summary>
    private async Task<(TextSizeLoad Text, DisplayPreferences.DisplayParse Parse)> LoadDisplayAsync(CancellationToken ct)
    {
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try { return await LoadDisplayCore(ct).ConfigureAwait(false); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            displayNeverWrite = true;
            displayBlock = "DOC-IO";
            return (new TextSizeLoad(DisplayPreferences.DefaultTextSize, "failed", ["DOC-IO"], true, true, null), DefaultParse);
        }
        finally { gate.Release(); }
    }

    private async Task<(TextSizeLoad Text, DisplayPreferences.DisplayParse Parse)> LoadDisplayCore(CancellationToken ct)
    {
        const int fallback = DisplayPreferences.DefaultTextSize;
        if (UnsafeForLoad(root) || UnsafeForLoad(DisplayDir))
        {
            displaySession = true;
            return (new TextSizeLoad(fallback, "session-only", ["LAYOUT-SESSION-ONLY"], true, true, null), DefaultParse);
        }
        if (!File.Exists(DisplayPath))
        {
            displayHash = null;
            return (new TextSizeLoad(fallback, "absent", [], false, false, null), DefaultParse);
        }
        var (read, error) = await Read(DisplayPath, ct).ConfigureAwait(false);
        if (SessionOnlyCode(error))
        {
            displaySession = true;
            return (new TextSizeLoad(fallback, "session-only", ["LAYOUT-SESSION-ONLY", error], true, true, null), DefaultParse);
        }
        if (error is not null)
        {
            displayNeverWrite = true;
            displayBlock = error;
            return (new TextSizeLoad(fallback, "never-write", ["DISPLAY-SCHEMA", error], true, true, null), DefaultParse);
        }
        var parsed = DisplayPreferences.Parse(read!.Image);
        if (parsed.NeverWrite)
        {
            displayNeverWrite = true;
            displayBlock = parsed.Codes[0];
            // A value fault keeps the sound members (Ruling 206 L4); a structure fault parses to every default.
            return (new TextSizeLoad(parsed.TextSize, "never-write", parsed.Codes, true, true, read.DiskSha256), parsed);
        }
        displayHash = read.DiskSha256;
        lock (sync)
        {
            if (!textSizeSet) textSizeWanted = parsed.TextSize;
            if (!unitsSet) unitsWanted = parsed.Units;
            if (!forceUnitSet) forceUnitWanted = parsed.ForceUnit;
            if (!speedUnitSet) speedUnitWanted = parsed.SpeedUnit;
            if (!combSet) (combScaleWanted, combDensityWanted, combVisibleWanted) = (parsed.CombScale, parsed.CombDensity, parsed.CombVisible);
            if (!studioSet) (studioSplitWanted, studioLayoutWanted) = (parsed.StudioSplitRatio, parsed.StudioPromptLayout);
            if (!studioSidePaneWidthSet) studioSidePaneWidthWanted = parsed.StudioSidePaneWidth;
        }
        return (new TextSizeLoad(parsed.TextSize, "restored", [], false, false, read.DiskSha256), parsed);
    }

    /// <summary>
    /// Writes the Text size. Saves queued behind one another write the latest requested value, so a slow earlier save
    /// cannot overwrite a later choice. One value, whole document: on a conflict the latest choice here wins after one
    /// re-read and retry. If another writer still holds the claim, the outcome is <c>claim-held</c> and every later save
    /// in this session is <c>claim-held</c> too (session-only). A file-system exception is <c>failed</c>/<c>DOC-IO</c>.
    /// </summary>
    public async Task<PrefSave> SaveTextSizeAsync(int percent, CancellationToken ct)
    {
        if (!DisplayPreferences.TextSizes.Contains(percent)) return new PrefSave("rejected", "DISPLAY-SCHEMA", false, false, false, null);
        lock (sync) { textSizeWanted = percent; textSizeSet = true; }
        return await SaveDisplayAsync(ct).ConfigureAwait(false);
    }

    private async Task<PrefSave> SaveDisplayAsync(CancellationToken ct)
    {
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (Linked(root) || Linked(DisplayDir) || displaySession) return Session();
            if (displayNeverWrite) return new PrefSave("never-write", displayBlock ?? "DISPLAY-SCHEMA", false, false, false, null);
            if (displayHeld) return new PrefSave("claim-held", "DOC-CONFLICT", false, false, false, Claim(DisplayDir));
            if (!EnsureDir(DisplayDir)) { displaySession = true; return Session(); }
            var image = DisplayImage();
            var first = await Write(DisplayPath, image, displayHash, ct).ConfigureAwait(false);
            if (first.Code == "OK")
            {
                displayHash = first.PublishedSha256;
                return Saved(first, false);
            }
            if (SessionOnlyCode(first.Code))
            {
                displaySession = true;
                return Session();
            }
            if (first.Code != "DOC-CONFLICT") return Failed(first);
            return await ResolveDisplay(ct).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new PrefSave("failed", "DOC-IO", false, false, false, null);
        }
        finally { gate.Release(); }
    }

    private async Task<PrefSave> ResolveDisplay(CancellationToken ct)
    {
        var (read, error) = await Read(DisplayPath, ct).ConfigureAwait(false);
        if (error is not null || read is null)
        {
            displayNeverWrite = true;
            displayBlock = error ?? "DOC-IO";
            return new PrefSave("never-write", displayBlock, false, false, true, null);
        }
        var parsed = DisplayPreferences.Parse(read.Image);
        if (parsed.NeverWrite)
        {
            displayNeverWrite = true;
            displayBlock = parsed.Codes[0];
            return new PrefSave("never-write", displayBlock, false, false, true, null);
        }
        lock (sync)
        {
            // A value this session never set keeps what the file holds (a save issued before the startup read finished).
            if (!textSizeSet) textSizeWanted = parsed.TextSize;
            if (!unitsSet) unitsWanted = parsed.Units;
            if (!forceUnitSet) forceUnitWanted = parsed.ForceUnit;
            if (!speedUnitSet) speedUnitWanted = parsed.SpeedUnit;
            if (!combSet) (combScaleWanted, combDensityWanted, combVisibleWanted) = (parsed.CombScale, parsed.CombDensity, parsed.CombVisible);
            if (!studioSet) (studioSplitWanted, studioLayoutWanted) = (parsed.StudioSplitRatio, parsed.StudioPromptLayout);
            if (!studioSidePaneWidthSet) studioSidePaneWidthWanted = parsed.StudioSidePaneWidth;
        }
        var retry = await Write(DisplayPath, DisplayImage(), read.DiskSha256, ct).ConfigureAwait(false);
        if (retry.Code == "OK")
        {
            displayHash = retry.PublishedSha256;
            return Saved(retry, true);
        }
        if (retry.Code != "DOC-CONFLICT") return Failed(retry);
        displayHeld = true;
        return new PrefSave("claim-held", "DOC-CONFLICT", false, false, true, Claim(DisplayDir));
    }

    private byte[] DisplayImage()
    {
        lock (sync) return DisplayPreferences.Serialize(textSizeWanted, unitsWanted, combScaleWanted, combDensityWanted, combVisibleWanted, studioSplitWanted, studioLayoutWanted, forceUnitWanted, speedUnitWanted, studioSidePaneWidthWanted);
    }

    /// <summary>
    /// Reads the display units ("metric" or "imperial", Ruling 121) from the same <c>cfdw-display</c> file as the Text size, with
    /// the same outcomes. A file without the key, an absent file and an unreadable file (an unknown value included) all read
    /// metric; an unreadable file is never rewritten.
    /// </summary>
    public async Task<UnitsLoad> LoadUnitsAsync(CancellationToken ct)
    {
        var load = await LoadDisplayAsync(ct).ConfigureAwait(false);
        return new UnitsLoad(load.Parse.Units, load.Text.Outcome, load.Text.Codes, load.Text.NeverWrite, load.Text.SessionOnly, load.Text.DiskSha256);
    }

    /// <summary>Reads the full unit-preference triple (<c>units</c>, <c>forceUnit</c>, <c>speedUnit</c>) from <c>cfdw-display</c>.</summary>
    public async Task<UnitPreferencesLoad> LoadUnitPreferencesAsync(CancellationToken ct)
    {
        var load = await LoadDisplayAsync(ct).ConfigureAwait(false);
        return new UnitPreferencesLoad(
            load.Parse.Units,
            load.Parse.ForceUnit,
            load.Parse.SpeedUnit,
            load.Text.Outcome,
            load.Text.Codes,
            load.Text.NeverWrite,
            load.Text.SessionOnly,
            load.Text.DiskSha256);
    }

    /// <summary>Writes the display units beside the Text size, with the outcomes and the latest-choice-wins rule of <see cref="SaveTextSizeAsync"/>.</summary>
    public async Task<PrefSave> SaveUnitsAsync(string units, CancellationToken ct)
    {
        if (units is not (DisplayPreferences.Metric or DisplayPreferences.Imperial)) return new PrefSave("rejected", "DISPLAY-SCHEMA", false, false, false, null);
        lock (sync) { unitsWanted = units; unitsSet = true; }
        return await SaveDisplayAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Writes the full unit-preference triple (<c>units</c>, <c>forceUnit</c>, <c>speedUnit</c>) beside the other display settings.</summary>
    public async Task<PrefSave> SaveUnitPreferencesAsync(string units, string forceUnit, string speedUnit, CancellationToken ct)
    {
        if (units is not (DisplayPreferences.Metric or DisplayPreferences.Imperial) ||
            forceUnit is not (DisplayPreferences.ForceMass or DisplayPreferences.ForceNewtons) ||
            speedUnit is not (DisplayPreferences.SpeedKnots or DisplayPreferences.SpeedMetersPerSecond))
            return new PrefSave("rejected", "DISPLAY-SCHEMA", false, false, false, null);
        lock (sync)
        {
            unitsWanted = units;
            forceUnitWanted = forceUnit;
            speedUnitWanted = speedUnit;
            unitsSet = true;
            forceUnitSet = true;
            speedUnitSet = true;
        }
        return await SaveDisplayAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads the plan rail comb's scale (null is Auto), density and on/off from the same <c>cfdw-display</c> file, with the outcomes of
    /// <see cref="LoadTextSizeAsync"/>. An absent member, an absent file and an unreadable file read Auto, 32 and off; a value fault
    /// defaults its own member only. A file that is not sound is never rewritten.
    /// </summary>
    public async Task<CombViewLoad> LoadCombViewAsync(CancellationToken ct)
    {
        var load = await LoadDisplayAsync(ct).ConfigureAwait(false);
        var parse = load.Parse;
        return new CombViewLoad(parse.CombScale, parse.CombDensity, parse.CombVisible, load.Text.Outcome, load.Text.Codes, load.Text.NeverWrite, load.Text.SessionOnly, load.Text.DiskSha256);
    }

    /// <summary>
    /// Writes the comb's scale (null is Auto), density and on/off beside the other display settings: members this session never set keep
    /// what the file held, so a comb change never resets Text size or units. Outcomes and the latest-choice-wins rule as <see cref="SaveTextSizeAsync"/>.
    /// </summary>
    public async Task<PrefSave> SaveCombViewAsync(double? scale, int density, bool visible, CancellationToken ct)
    {
        if ((scale is { } gain && !DisplayPreferences.CombScales.Contains(gain)) || !DisplayPreferences.CombDensities.Contains(density))
            return new PrefSave("rejected", "DISPLAY-SCHEMA", false, false, false, null);
        lock (sync) { (combScaleWanted, combDensityWanted, combVisibleWanted, combSet) = (scale, density, visible, true); }
        return await SaveDisplayAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads Studio's split ratio, prompt layout, and side-pane width from the same <c>cfdw-display</c> file, with the outcomes of <see cref="LoadTextSizeAsync"/>.
    /// An absent member, an absent file and an unreadable file read 0.38, inline, and 300; a value fault defaults its own member only.
    /// </summary>
    public async Task<StudioLayoutLoad> LoadStudioLayoutAsync(CancellationToken ct)
    {
        var load = await LoadDisplayAsync(ct).ConfigureAwait(false);
        var parse = load.Parse;
        return new StudioLayoutLoad(parse.StudioSplitRatio, parse.StudioPromptLayout, load.Text.Outcome, load.Text.Codes, load.Text.NeverWrite, load.Text.SessionOnly, load.Text.DiskSha256, parse.StudioSidePaneWidth);
    }

    /// <summary>
    /// Writes Studio's split ratio (clamped to [0.25, 0.75]), prompt layout, and optional side-pane width (clamped to [220, 760]) beside the
    /// other display settings; members this session never set keep what the file held. An unknown layout is <c>rejected</c>/<c>DISPLAY-SCHEMA</c>.
    /// Outcomes as <see cref="SaveTextSizeAsync"/>.
    /// </summary>
    public async Task<PrefSave> SaveStudioLayoutAsync(double splitRatio, string promptLayout, CancellationToken ct, double? sidePaneWidth = null)
    {
        if (promptLayout is not (DisplayPreferences.PromptLayoutInline or DisplayPreferences.PromptLayoutDocked))
            return new PrefSave("rejected", "DISPLAY-SCHEMA", false, false, false, null);
        double clamped = DisplayPreferences.ClampStudioSplitRatio(splitRatio);
        double? clampedWidth = sidePaneWidth.HasValue ? DisplayPreferences.ClampStudioSidePaneWidth(sidePaneWidth.Value) : null;
        lock (sync)
        {
            (studioSplitWanted, studioLayoutWanted, studioSet) = (clamped, promptLayout, true);
            if (clampedWidth is { } w)
            {
                studioSidePaneWidthWanted = w;
                studioSidePaneWidthSet = true;
            }
        }
        return await SaveDisplayAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Makes the folder private (0700 on POSIX; the private DACL on Windows, new or already there). False on Windows when the
    /// folder is owned by someone else: it is left unchanged and the caller treats preferences as session-only.</summary>
    private static bool EnsureDir(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            return WindowsNative.EnsurePrivateDirectory(path);
        }
        Directory.CreateDirectory(path);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return true;
    }

    // Read-only admission: never tighten an ACL while loading. A failed owner probe fails closed.
    private bool UnsafeForLoad(string path)
    {
        try
        {
            return Linked(path) || Directory.Exists(path) && !ownerProbe(path);
        }
        catch (Exception) { return true; }
    }

    private static bool Linked(string path)
    {
        if (!Directory.Exists(path) && !File.Exists(path)) return false;
        return File.ResolveLinkTarget(path, returnFinalTarget: false) is not null;
    }
}

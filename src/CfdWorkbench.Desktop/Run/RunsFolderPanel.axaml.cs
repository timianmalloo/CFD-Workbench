using Avalonia;
using Avalonia.Automation;
using Avalonia.VisualTree;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CfdWorkbench.Analysis;

namespace CfdWorkbench.Desktop.CfdRun;

/// <summary>
/// The runs folder where a run is set up (FR-117): the folder runs go to now, a refusal when OpenFOAM cannot name it (checked when the
/// panel is shown, so a setup that cannot start is not confirmed first; Ruling 345 item 4), and a choice of another folder that is
/// checked when chosen and remembered as the product's runs root (<see cref="RunsFolderSetting"/>). One control, hosted by the Run area
/// and by Studio's simulation setup, so both show the same folder and the same refusal.
/// </summary>
public partial class RunsFolderPanel : UserControl
{
    public RunsFolderPanel()
    {
        InitializeComponent();
        ChangeFolderButton.Content = RunCopy.ChangeRunsFolderButton;
        AutomationProperties.SetName(ChangeFolderButton, RunCopy.ChangeRunsFolderButton);
        UseDefaultFolderButton.Content = RunCopy.UseDefaultRunsFolderButton;
        AutomationProperties.SetName(UseDefaultFolderButton, RunCopy.UseDefaultRunsFolderButton);
        ChangeFolderButton.Click += (_, _) => CurrentChange = ChangeAsync();
        UseDefaultFolderButton.Click += (_, _) => UseDefault();
        AttachedToVisualTree += (_, _) => { WatchAncestors(); Refresh(); };
        DetachedFromVisualTree += (_, _) => UnwatchAncestors();
        Refresh();
    }

    private readonly List<Visual> watched = [];

    /// <summary>A host shows the panel by showing a card around it (Studio's setup card): each time it is shown it reads the folder again.</summary>
    private void WatchAncestors()
    {
        UnwatchAncestors();
        for (var v = this.GetVisualParent(); v is not null; v = v.GetVisualParent())
        {
            v.PropertyChanged += OnAncestorChanged;
            watched.Add(v);
        }
    }

    private void UnwatchAncestors()
    {
        foreach (var v in watched) v.PropertyChanged -= OnAncestorChanged;
        watched.Clear();
    }

    private void OnAncestorChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && e.NewValue is true && IsEffectivelyVisible) Refresh();
    }

    /// <summary>The remembered choice; null reads the product's (<see cref="RunsFolderSetting.Product"/>), as every run does.</summary>
    public RunsFolderSetting? Setting { get; set; }

    /// <summary>A check's folder picker; null opens the system's. Returns null when the person cancels.</summary>
    public Func<Task<string?>>? PickFolderOverride { get; set; }

    /// <summary>The change Change runs folder started (the picker, then the check); a check awaits it.</summary>
    public Task? CurrentChange { get; private set; }

    /// <summary>Raised after a new folder is remembered or the default is taken again.</summary>
    public event Action<string>? FolderChanged;

    public string ShownFolderText => FolderText.Text ?? "";
    public string? ShownRefusal => FolderRefusalBanner.IsVisible ? FolderRefusalText.Text : null;
    public string? ShownStatus => FolderStatusText.IsVisible ? FolderStatusText.Text : null;

    private RunsFolderSetting Current => Setting ?? RunsFolderSetting.Product();

    /// <summary>Reads the folder again and shows it, with the refusal when OpenFOAM cannot name it.</summary>
    public void Refresh()
    {
        RunsFolderState state;
        try { state = Current.Read(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { state = new RunsFolderState(Current.DefaultFolder, true, e.GetType().Name); }
        FolderText.Text = RunCopy.RunsFolderShown(state.Folder, state.IsDefault);
        UseDefaultFolderButton.IsVisible = !state.IsDefault;
        string? refused = RunSetupRefusals.RunsFolderRefusal(state.Folder, RunsFolderChoice.ProductRoot)
            ?? (!state.IsDefault ? RunSetupRefusals.MissingChosenRunsFolderRefusal(state.Folder)?.Message : null);
        ShowRefusal(refused ?? (state.Problem is null ? null : RunCopy.RunsFolderUnreadable));
    }

    /// <summary>Opens the folder picker and remembers the folder chosen, unless it is refused; a cancelled pick changes nothing.</summary>
    public async Task ChangeAsync()
    {
        string? picked = await PickFolderAsync();
        if (picked is null) return;
        Choose(picked);
    }

    /// <summary>Remembers <paramref name="folder"/>, or shows why it is refused and keeps the folder as it was.</summary>
    public string? Choose(string folder)
    {
        string? refused;
        try { refused = Current.Choose(folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { refused = RunCopy.RunsFolderNotSaved(e.Message); }
        if (refused is not null)
        {
            Refresh();
            ShowRefusal(refused);
            ShowStatus(null);
            return refused;
        }
        Refresh();
        ShowStatus(RunCopy.RunsFolderChanged(Current.Read().Folder));
        FolderChanged?.Invoke(Current.Read().Folder);
        return null;
    }

    private void UseDefault()
    {
        try { Current.UseDefault(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ShowStatus(RunCopy.RunsFolderNotSaved(e.Message)); return; }
        Refresh();
        ShowStatus(RunCopy.RunsFolderBackToDefault);
        FolderChanged?.Invoke(Current.Read().Folder);
    }

    private async Task<string?> PickFolderAsync()
    {
        if (PickFolderOverride is not null) return await PickFolderOverride();
        if (TopLevel.GetTopLevel(this) is not { } top) return null;
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = RunCopy.RunsFolderPickerTitle, AllowMultiple = false });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    private void ShowRefusal(string? text)
    {
        FolderRefusalBanner.IsVisible = text is not null;
        FolderRefusalText.Text = text ?? "";
    }

    private void ShowStatus(string? text)
    {
        FolderStatusText.IsVisible = text is not null;
        FolderStatusText.Text = text ?? "";
    }
}

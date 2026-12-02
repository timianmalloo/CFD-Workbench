using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using CfdWorkbench.Core;

namespace CfdWorkbench.Desktop;

/// <summary>Owns the save attempt so a LIB refusal stays beside Name with focus still in the field.</summary>
public partial class SaveSectionDialog : Window
{
    private readonly Func<string, Task> save;
    private readonly Control? returnFocus;
    private readonly Func<bool> storeAdmitted;
    private bool saving;

    public string? SavedName { get; private set; }

    public SaveSectionDialog(WorkbenchController controller, Func<string, Task> save, Control? returnFocus = null,
        Func<bool>? storeAdmitted = null)
    {
        this.save = save;
        this.returnFocus = returnFocus;
        this.storeAdmitted = storeAdmitted ?? CfdWorkbench.Persistence.ProjectStore.PlatformAdmitted;
        InitializeComponent();
        string source = controller.SourceChip ?? "Source not recorded";
        var mode = controller.Section;
        ProvenanceLine.Text = "Provenance: " + source;
        var raw = mode is null ? null : FoilSource.Parse(mode.Draft.Bytes).Profile(mode.Draft.Profile)?.Provenance;
        var rights = Provenance.Parse(raw).Rights;
        int points = mode is null ? 0 : Sections.View(mode.Draft.Bytes, mode.Draft.Assignment, SurfaceSide.Upper, "display", 0).Points.Count;
        RightsLine.Text = $"Rights: {rights.ToString().ToUpperInvariant()} · What is saved: {points} points per surface · its own t/c";
        SaveButton.Click += async (_, _) => await SaveAsync();
        CancelButton.Click += (_, _) => Close();
        NameBox.KeyDown += async (_, args) =>
        {
            if (args.Key is not (Key.Enter or Key.Return)) return;
            args.Handled = true;
            await SaveAsync();
        };
        AddHandler(KeyDownEvent, (_, args) =>
        {
            if (args.Key != Key.Escape || saving) return;
            args.Handled = true;
            Close();
        }, RoutingStrategies.Tunnel);
        Opened += (_, _) =>
        {
            MaxHeight = DialogChrome.BoundedMaxHeight(Owner as Window);
            NameBox.Focus();
        };
        Closed += (_, _) => returnFocus?.Focus();
    }

    public async Task SaveAsync()
    {
        if (saving) return;
        string name = NameBox.Text?.Trim() ?? "";
        if (name.Length == 0)
        {
            ShowError("Name the section to save it.");
            return;
        }
        saving = true;
        SaveButton.IsEnabled = false;
        SaveButton.Content = "Saving…";
        ClearError();
        try
        {
            await save(name);
            SavedName = name;
            SavedRegion.Text = $"Saved “{name}” to My sections";
            SavedRegion.IsVisible = true;
            Close(name);
        }
        catch (ContractError error)
        {
            string copy = error.Code switch
            {
                "LIB-NAME-EMPTY" => "Name the section to save it.",
                "LIB-NAME-DUPLICATE" => $"“{name}” is already in My sections. Choose another name.",
                "LIB-SECTION-INVALID" => "Fix the crossing before saving this section.",
                "LIB-CLAIM-HELD" => "Another save is in progress. Try again in a moment.",
                "LIB-IO" => "Couldn't save to My sections: the file couldn't be written. Nothing was saved.",
                "DOC-UNSUPPORTED-PERSISTENCE" or "DOC-UNSUPPORTED-PLATFORM" => CfdWorkbench.Analysis.Labels.SectionSaveUnavailableFor(storeAdmitted()),
                "DOC-SAVE-UNCERTAIN" => "CFD Workbench couldn't confirm whether this section was saved. Check My sections before trying again.",
                // COPY-203 (approved — Ruling 82): preserve exact approved fallback copy.
                _ => $"Couldn't finish saving this section ({error.Code}). Check My sections before trying again."
            };
            ShowError(copy, nameInvalid: error.Code.StartsWith("LIB-NAME-", StringComparison.Ordinal));
        }
        finally
        {
            saving = false;
            SaveButton.IsEnabled = true;
            SaveButton.Content = "Save";
        }
    }

    // Only a refusal of the name marks the field invalid; a store or library failure is not the name's fault, so it
    // speaks through the assertive SaveError region alone.
    private void ShowError(string copy, bool nameInvalid = true)
    {
        SaveError.Text = copy;
        SaveError.IsVisible = true;
        if (nameInvalid)
        {
            SetInvalid(true);
            AutomationProperties.SetItemStatus(NameBox, "invalid");
            AutomationProperties.SetHelpText(NameBox, copy);
        }
        NameBox.Focus();
    }

    private void ClearError()
    {
        SaveError.IsVisible = false;
        SetInvalid(false);
        NameBox.ClearValue(AutomationProperties.ItemStatusProperty);
        NameBox.ClearValue(AutomationProperties.HelpTextProperty);
    }

    // The stated error and the drawn one move together (class STATE-IN-AUTOMATION-TREE-ONLY).
    private void SetInvalid(bool invalid)
    {
        NameBox.Classes.Set("invalid", invalid);
        NameRing.Classes.Set("invalid", invalid);
    }
}

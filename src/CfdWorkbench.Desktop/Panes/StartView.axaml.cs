using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using CfdWorkbench.Core;

namespace CfdWorkbench.Desktop.Panes;

public partial class StartView : UserControl
{
    private Control? originatingControl;
    public event Action<string>? RecentRequested;
    public event Action? LocateRequested;
    public event Action? OpenAnotherRequested;
    public event Action? TryAgainRequested;
    public event Action? RemoveRecentRequested;
    public event Action? AcceptIdsRequested;
    public Control? SelectedRecentControl => RecentListBox.SelectedItem as Control;

    public StartView()
    {
        InitializeComponent();
        CadHelp.AddScrollTips(this);

        AlertDismissButton.Click += (_, _) => DismissAlert();
        AlertLocateButton.Click += (_, _) => LocateRequested?.Invoke();
        AlertOpenAnotherButton.Click += (_, _) => OpenAnotherRequested?.Invoke();
        AlertTryAgainButton.Click += (_, _) => TryAgainRequested?.Invoke();
        AlertRemoveRecentButton.Click += (_, _) => RemoveRecentRequested?.Invoke();
        AlertAcceptIdsButton.Click += (_, _) => AcceptIdsRequested?.Invoke();
        OpenCancelButton.Click += (_, _) => CancelOpening();
        RecentListBox.DoubleTapped += (_, _) => RequestSelectedRecent();
        RecentListBox.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter) return;
            RequestSelectedRecent();
            args.Handled = true;
        };
    }

    private void RequestSelectedRecent()
    {
        if (RecentListBox.SelectedItem is ListBoxItem item && (item.Tag as string ?? item.Content as string) is { } path)
            RecentRequested?.Invoke(path);
    }

    public static string FormatRecentLabel(string path)
    {
        string file = Path.GetFileName(path);
        string? parent = Path.GetFileName(Path.GetDirectoryName(path));
        return string.IsNullOrEmpty(parent) ? file : $"{file} — {parent}";
    }

    public void PopulateRecent(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0)
        {
            RecentSection.IsVisible = false;
            RecentListBox.ItemsSource = null;
        }
        else
        {
            RecentSection.IsVisible = true;
            RecentListBox.ItemsSource = paths.Select(p =>
            {
                var item = new ListBoxItem
                {
                    Content = FormatRecentLabel(p),
                    Tag = p,
                    [Avalonia.Automation.AutomationProperties.NameProperty] = $"{Path.GetFileName(p)}, {Path.GetFileName(Path.GetDirectoryName(p))}",
                    [Avalonia.Automation.AutomationProperties.HelpTextProperty] = p
                };
                ToolTip.SetTip(item, p);
                return item;
            }).ToList();
        }
    }

    public void ShowOpening(string fileName, Control? origin = null)
    {
        originatingControl = origin;
        OpeningText.Text = $"Opening {fileName}…";
        CardsPanel.IsEnabled = false;
        OpeningPanel.IsVisible = true;
        OpenCancelButton.Focus();
    }

    public void CancelOpening()
    {
        OpeningPanel.IsVisible = false;
        CardsPanel.IsEnabled = true;
        (originatingControl ?? StartNewButton).Focus();
    }

    public void HideOpening()
    {
        OpeningPanel.IsVisible = false;
        CardsPanel.IsEnabled = true;
    }

    /// <summary>The approved open sentence (COPY-103, 125 to 130) and, on a second line, the code that fired (COPY-424, Ruling 155).</summary>
    public static string FailureMessage(OpenFailure failure, string fileName) => FailureMessage(failure, fileName, OperatingSystem.IsWindows());

    /// <summary>The same message for a named platform: a sentence that differs by system is a pure mapping, so a check can run both.</summary>
    public static string FailureMessage(OpenFailure failure, string fileName, bool windows) =>
        Sentence(failure, fileName, windows) + "\n" + CfdWorkbench.Analysis.Labels.OpenCodeLine(failure.Code);

    private static string Sentence(OpenFailure failure, string fileName, bool windows) => failure switch
    {
        OpenFailure.Missing => CfdWorkbench.Analysis.Labels.OpenGone,
        OpenFailure.AccessDenied => CfdWorkbench.Analysis.Labels.OpenAccessDenied(windows),
        OpenFailure.Changed => CfdWorkbench.Analysis.Labels.OpenChanged,
        OpenFailure.Unreadable => "It couldn't be read from the disk. The file hasn't been changed.",
        OpenFailure.NotRecognised => "It isn't a foil or project file that CFD Workbench can read, or it is damaged. The file hasn't been changed.",
        OpenFailure.UnsupportedLocation => CfdWorkbench.Analysis.Labels.OpenUnavailable(windows) +
            (windows && failure.UnsupportedReason == "non-ntfs" ? CfdWorkbench.Analysis.Labels.DriveRemedy(failure.Path) : ""),
        OpenFailure.UnsupportedPlatform => CfdWorkbench.Analysis.Labels.OpenUnsupportedPlatform,
        OpenFailure.NotAFile => CfdWorkbench.Analysis.Labels.OpenNotAFile,
        OpenFailure.CloudOnly => CfdWorkbench.Analysis.Labels.OpenCloudOnly,
        OpenFailure.TooLarge => $"It is larger than CFD Workbench can open ({(fileName.EndsWith(".foil", StringComparison.Ordinal) ? "1 MiB" : CfdWorkbench.Core.NativeProject.MaxBytes / 1_000_000 + " MB")}). The file hasn't been changed.",
        OpenFailure.UnknownContent => "It contains parts this version doesn't understand. The file hasn't been changed. A newer version of CFD Workbench may open it.",
        OpenFailure.Newer => "It was saved by a newer version of CFD Workbench. The file hasn't been changed.",
        _ => "It isn't a foil or project file that CFD Workbench can read, or it is damaged. The file hasn't been changed."
    };

    public void ShowAlert(string fileName, OpenFailure failure, bool fromRecent = false, bool isMissingFixture = false)
    {
        AlertTitle.Text = $"“{fileName}” didn't open.";
        AlertLocateButton.IsVisible = false;
        AlertOpenAnotherButton.IsVisible = false;
        AlertTryAgainButton.IsVisible = false;
        AlertRemoveRecentButton.IsVisible = false;
        AlertNewFoilButton.IsVisible = false;
        AlertAcceptIdsButton.IsVisible = false;

        if (isMissingFixture)
        {
            AlertMessage.Text = "The built-in example is missing or damaged. Nothing was overwritten.";
            AlertNewFoilButton.IsVisible = true;
            AlertOpenAnotherButton.IsVisible = true;
            AlertPanel.IsVisible = true;
            AlertNewFoilButton.Focus();
            return;
        }

        AlertMessage.Text = FailureMessage(failure, fileName);
        switch (failure)
        {
            case OpenFailure.Missing:
                AlertLocateButton.IsVisible = true;
                AlertOpenAnotherButton.IsVisible = true;
                if (fromRecent) AlertRemoveRecentButton.IsVisible = true;
                break;
            case OpenFailure.Unreadable:
            case OpenFailure.Changed:
                AlertTryAgainButton.IsVisible = true;
                AlertOpenAnotherButton.IsVisible = true;
                break;
            default:
                AlertOpenAnotherButton.IsVisible = true;
                break;
        }

        AlertPanel.IsVisible = true;
        if (AlertLocateButton.IsVisible) AlertLocateButton.Focus();
        else if (AlertTryAgainButton.IsVisible) AlertTryAgainButton.Focus();
        else if (AlertOpenAnotherButton.IsVisible) AlertOpenAnotherButton.Focus();
        else AlertDismissButton.Focus();
    }

    public void ShowImportAlert(string title, string message, bool showAcceptIds)
    {
        AlertTitle.Text = title;
        AlertMessage.Text = message;
        AlertLocateButton.IsVisible = false;
        AlertTryAgainButton.IsVisible = false;
        AlertNewFoilButton.IsVisible = false;
        AlertOpenAnotherButton.IsVisible = false;
        AlertRemoveRecentButton.IsVisible = false;
        AlertAcceptIdsButton.IsVisible = showAcceptIds;
        AlertPanel.IsVisible = true;
        if (showAcceptIds) AlertAcceptIdsButton.Focus();
        else AlertDismissButton.Focus();
    }

    public void DismissAlert()
    {
        AlertPanel.IsVisible = false;
        StartNewButton.Focus();
    }
}

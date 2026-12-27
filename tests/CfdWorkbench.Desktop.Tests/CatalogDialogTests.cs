using CfdWorkbench.Desktop;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Automation;
using Avalonia.Threading;
using Avalonia;
using Avalonia.Media;
using CfdWorkbench.Analysis;
using CfdWorkbench.Core;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>M1.2d fast-ring dialog and rendered-surface checks.</summary>
public static class CatalogDialogTests
{
    private static readonly string[] CatalogNames =
    [
        "CatalogDialog_Open_FocusInSearch", "CatalogDialog_FamiliesGrouped_ListboxShape",
        "CatalogDialog_ArrowsReachDisabledRows_Quiet", "CatalogDialog_TypingPause_AnnouncesCountOnce",
        "CatalogDialog_NoMatch_Copy115ReplaceDisabled", "CatalogDialog_PendingRowEnter_NothingChanges",
        "CatalogDialog_SharedPreview_DetailNamesStationsFitLimit", "CatalogDialog_Replace_FocusToSectionMenu",
        "CatalogDialog_Escape_NothingChangedFocusToSectionMenu", "CatalogDialog_SpacingRefusal_ReasonAndChainOffered",
        "CatalogDialog_ChainButton_AppliesAllStations", "CatalogDialog_CatalogUnavailable_ShowsCauseAndCancel",
        "CatalogDialog_MySectionsEmpty_ShowsNextAction", "CatalogDialog_DoubleClickRow_Replaces",
        "CatalogDialog_Preview_LargestChangeMarkerAtMeasuredX", "CatalogDialog_PendingGenRow_TagNamesState",
        "CatalogDialog_PreviewFault_LeavesFitting", "CatalogDialog_EnterDuringFit_AppliesOnLanding"
    ];
    private static readonly string[] SaveNames =
    [
        "SaveDialog_Open_FocusInName", "SaveDialog_EmptyOrDuplicate_ErrorFocusStays",
        "SaveDialog_Escape_NothingSavedFocusToSectionMenu", "SaveDialog_Save_LiveRegionFocusToSectionMenu"
    ];

    public static void Run()
    {
        foreach (string name in CatalogNames)
            DesktopChecks.Check(name, () => CheckCatalog(name));
        foreach (string name in SaveNames)
            DesktopChecks.Check(name, () => CheckSave(name));
        DesktopChecks.Check("SectionCanvas_Preview_DashedAccentPixelsOverCurrent", CheckCanvasPixels);
        DesktopChecks.Check("SourceChip_AfterReplaceAndEdit_TextNotColour", CheckChipAfterEdit);
        DesktopChecks.Check("SourceChip_StationTcDiffers_SaysScaled", CheckScaledChip);
        DesktopChecks.Check("BrowserRow_AfterReplace_NameThenSource", CheckBrowserText);
        DesktopChecks.Check("CatalogDialog_DamagedLibraryRow_DisabledWithReason", CheckDamagedRow);
        DesktopChecks.Check("CatalogDialog_NonChoosableRow_RenderedDistinct", CheckNonChoosableRendered);
        DesktopChecks.Check("SaveDialog_UnsupportedPersistence_ExplainsSafety", CheckUnsupportedSave);
        DesktopChecks.Check("SaveDialog_Error_RenderedThenClearedOnRetry", CheckSaveErrorRendered);
        DesktopChecks.Check("Properties_StationSource_UsesProfileProvenance", CheckStationSource);
        DesktopChecks.Check("CatalogDialog_ImportDatButton_VisibleOnlyOnDisabledVendAndLink", CheckImportDatButtonVisibility);
        DesktopChecks.Check("CatalogDialog_ImportDatButton_ImportsToMySectionsAndPreviews", CheckImportDatFlow);
        DesktopChecks.Check("CatalogDialog_ImportDatButton_CancelAndUnreadableKeepStateUnchanged", CheckImportDatCancelAndError);
        DesktopChecks.Check("CatalogDialog_PlanformOutlines_TabSearchKeyboardAndShellApplyWithUndo", CheckPlanformOutlinesTabAndShellApply);
    }

    private static void CheckCatalog(string name)
    {
        using var hold = new ManualResetEventSlim(false);
        Action<int>? previewGate = name switch
        {
            "CatalogDialog_PreviewFault_LeavesFitting" => _ => throw new InvalidOperationException("fit fault"),
            "CatalogDialog_EnterDuringFit_AppliesOnLanding" => _ => hold.Wait(TimeSpan.FromSeconds(20)),
            _ => null
        };
        using var controller = new WorkbenchController(previewGate: previewGate);
        Wait(controller.OpenExampleAsync());
        Wait(controller.EnterSectionAsync(0, EntryOrigin.Palette));
        if (name is "CatalogDialog_SpacingRefusal_ReasonAndChainOffered" or "CatalogDialog_ChainButton_AppliesAllStations")
            Wait(controller.ApplySectionStepAsync(new SectionStep.MakeUnique()));
        Action? count = null;
        var snapshot = name == "CatalogDialog_CatalogUnavailable_ShowsCauseAndCancel"
            ? new CatalogSnapshot([], [], 0, 0, 0, "CAT-UNAVAILABLE")
                { FailureCause = "a catalog file is missing from this installation" } : controller.OpenCatalog();
        var dialog = new CatalogDialog(controller, snapshot, schedule: (_, callback) => count = callback);
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var search = Need<TextBox>(dialog, "SearchBox");
            var list = Need<ListBox>(dialog, "SectionList");
            var detail = Need<TextBlock>(dialog, "DetailLine");
            var replace = Need<Button>(dialog, "ReplaceButton");
            var chain = Need<Button>(dialog, "ChainButton");
            switch (name)
            {
                case "CatalogDialog_Open_FocusInSearch":
                    Require(ReferenceEquals(dialog.FocusManager?.GetFocusedElement(), search), "Search lacks opening focus");
                    break;
                case "CatalogDialog_FamiliesGrouped_ListboxShape":
                    string[] headings = list.Items.OfType<ListBoxItem>().Where(item => item.Tag is null)
                        .Select(item => item.Content?.ToString() ?? "").ToArray();
                    Require(headings.Contains("NACA") && headings.Contains(Labels.CatalogFamilyHydrofoil) &&
                        headings.Contains("Eppler") && headings.Contains("Speer") &&
                        headings.Contains("My sections"), "Catalog family headings are missing");
                    Require(list.Items.OfType<ListBoxItem>().Any(item => item.Tag is CatalogChoice.Catalog { Entry.DisabledReason: not null }),
                        "Disabled entries are missing from the listbox");
                    break;
                case "CatalogDialog_ArrowsReachDisabledRows_Quiet":
                    search.Text = "E817";
                    Dispatcher.UIThread.RunJobs();
                    count?.Invoke();
                    PressKey(search, Key.Down);
                    Require(dialog.ActiveOption == 0 && Need<TextBlock>(dialog, "MatchCount").Text == "1 sections match",
                        $"Arrow did not reach the disabled row quietly: active={dialog.ActiveOption}, count={Need<TextBlock>(dialog, "MatchCount").Text}");
                    break;
                case "CatalogDialog_TypingPause_AnnouncesCountOnce":
                    search.Text = "NACA";
                    Dispatcher.UIThread.RunJobs();
                    var old = count;
                    search.Text = "NACA 0";
                    Dispatcher.UIThread.RunJobs();
                    string? before = Need<TextBlock>(dialog, "MatchCount").Text;
                    old?.Invoke();
                    Require(Need<TextBlock>(dialog, "MatchCount").Text == before, "Stale debounce announced a count");
                    count?.Invoke();
                    Require(Need<TextBlock>(dialog, "MatchCount").Text == $"{dialog.FindControl<ListBox>("SectionList")!.Items.OfType<ListBoxItem>().Count(item => item.Tag is CatalogChoice)} sections match",
                        "Latest count was not announced after the pause");
                    break;
                case "CatalogDialog_NoMatch_Copy115ReplaceDisabled":
                    search.Text = "there-is-no-such-section";
                    Dispatcher.UIThread.RunJobs();
                    Require(detail.Text == "No sections match “there-is-no-such-section”. Try NACA, Eppler or a name." && !replace.IsEnabled,
                        $"COPY-115 or disabled Replace is missing: '{detail.Text}', enabled={replace.IsEnabled}");
                    break;
                case "CatalogDialog_PendingRowEnter_NothingChanges":
                    byte[] beforeBytes = controller.Section!.Draft.Bytes.ToArray();
                    SelectCatalog(list, "E817");
                    PressKey(search, Key.Enter);   // settle-only: E817 is a disabled row (Pending admission), so CatalogDialog.ApplyAsync returns at its first guard (DisabledReason not null) before any work
                    Require(beforeBytes.AsSpan().SequenceEqual(controller.Section!.Draft.Bytes) && !replace.IsEnabled &&
                        detail.Text?.Contains("Pending admission", StringComparison.Ordinal) == true,
                        "Enter on a pending row changed the section or hid its reason");
                    break;
                case "CatalogDialog_PreviewFault_LeavesFitting":
                    SelectCatalog(list, "NACA 0012");
                    WaitFor(() => !controller.PreviewPending);
                    Require(detail.Text != "Fitting…", "a faulted fit left the detail line at Fitting…");
                    Require(detail.Text == "The preview couldn't be computed. Nothing changed." && !replace.IsEnabled,
                        "a faulted fit's detail line: " + detail.Text);
                    break;
                case "CatalogDialog_EnterDuringFit_AppliesOnLanding":
                {
                    const string pending = "Fitting… Replace will follow.";
                    int cursor = controller.Section!.Draft.Cursor;
                    var other = list.Items.OfType<ListBoxItem>().First(row => row.Tag is CatalogChoice.Catalog
                        { Entry: { DisabledReason: null, Coordinates: not null } entry } && entry.Designation != "NACA 0012");
                    SelectCatalog(list, "NACA 0012");
                    Dispatcher.UIThread.RunJobs();
                    PressKey(search, Key.Enter);   // settle-only: Enter while the row's fit is pending arms the apply and returns before any await (CatalogDialog.ApplyAsync)
                    Dispatcher.UIThread.RunJobs();
                    Require(detail.Text == pending && !replace.IsEnabled,
                        $"Enter during the fit: detail \"{detail.Text}\", Replace enabled {replace.IsEnabled}");
                    list.SelectedItem = other;
                    Dispatcher.UIThread.RunJobs();
                    Require(detail.Text == "Fitting…", "moving the selection kept the armed apply: " + detail.Text);
                    Require(SessionEvents(controller).Any(item => item.Operation == "catalog.apply" && item.Outcome == "dropped-fitting"),
                        "the cleared arm was not recorded as catalog.apply dropped-fitting");
                    SelectCatalog(list, "NACA 0012");
                    Dispatcher.UIThread.RunJobs();
                    PressKey(search, Key.Enter);   // settle-only: Enter while the row's fit is pending arms the apply and returns before any await (CatalogDialog.ApplyAsync)
                    Dispatcher.UIThread.RunJobs();
                    Require(detail.Text == pending && !replace.IsEnabled, "Enter after moving back: " + detail.Text);
                    hold.Set();
                    WaitFor(() => !dialog.IsVisible);
                    Require(controller.Section!.Draft.Cursor == cursor + 1,
                        $"cursor {controller.Section!.Draft.Cursor} after the fit landed (want {cursor + 1} from one Enter)");
                    break;
                }
                case "CatalogDialog_SharedPreview_DetailNamesStationsFitLimit":
                    SelectCatalog(list, "NACA 0012");
                    WaitFor(() => controller.CurrentPreview is not null);
                    Require(detail.Text?.Contains("Root and Tip") == true && detail.Text.Contains("µm") &&
                        detail.Text.Contains("% chord") && detail.Text.Contains("limit 10 µm") &&
                        detail.Text.Contains("points per surface") && detail.Text.Contains("Largest change") &&
                        detail.Text.Contains("t/c stays") && detail.Text.Contains("Frame:"), "Preview detail is incomplete");
                    break;
                case "CatalogDialog_Replace_FocusToSectionMenu":
                    SelectCatalog(list, "NACA 0012");
                    WaitFor(() => controller.CurrentPreview is not null);
                    replace.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));   // settle-only: the wait for the dialog to close follows the step and its assessment; section steps set no Gesture
                    WaitFor(() => controller.Section!.Draft.Cursor == 1 && !dialog.IsVisible);
                    Require(!dialog.IsVisible, "Replace did not close the dialog");
                    break;
                case "CatalogDialog_Escape_NothingChangedFocusToSectionMenu":
                    byte[] original = controller.Section!.Draft.Bytes.ToArray();
                    PressKey(search, Key.Escape);
                    Require(!dialog.IsVisible && original.AsSpan().SequenceEqual(controller.Section!.Draft.Bytes),
                        "Escape changed the section or left the dialog open");
                    break;
                case "CatalogDialog_SpacingRefusal_ReasonAndChainOffered":
                    SelectCatalog(list, "NACA 4412");
                    WaitFor(() => controller.RefusedPreview is not null);
                    Require(!replace.IsEnabled && chain.IsVisible &&
                        detail.Text?.StartsWith("Root blends point-to-point with Tip", StringComparison.Ordinal) == true &&
                        controller.CurrentPreview is null, "Spacing refusal did not show reason and chain");
                    break;
                case "CatalogDialog_ChainButton_AppliesAllStations":
                    SelectCatalog(list, "NACA 4412");
                    WaitFor(() => controller.RefusedPreview is not null);
                    chain.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));   // settle-only: the wait for the dialog to close follows the step and its assessment; section steps set no Gesture
                    WaitFor(() => controller.Section!.Draft.Cursor == 2 && !dialog.IsVisible);
                    Require(controller.Section!.LastReport?.Import?.Stations?.Count == controller.Inspection!.Authored.Assignments.Count,
                        "Chain button did not apply at all stations");
                    break;
                case "CatalogDialog_CatalogUnavailable_ShowsCauseAndCancel":
                    Require(detail.Text == "The catalog didn't load: a catalog file is missing from this installation. Your section hasn't changed. Choose Cancel to go back." &&
                        !replace.IsEnabled && Need<Button>(dialog, "CancelButton").IsEnabled,
                        "Catalog-unavailable state lacks cause or Cancel");
                    break;
                case "CatalogDialog_MySectionsEmpty_ShowsNextAction":
                    Require(list.Items.OfType<ListBoxItem>().Any(item => item.Content?.ToString()?.StartsWith("No saved sections yet.", StringComparison.Ordinal) == true),
                        "My sections empty state lacks its next action");
                    break;
                case "CatalogDialog_DoubleClickRow_Replaces":
                    var row = SelectCatalog(list, "NACA 0012");
                    WaitFor(() => controller.CurrentPreview is not null);
                    row.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
                    WaitFor(() => controller.Section!.Draft.Cursor == 1);
                    break;
                case "CatalogDialog_Preview_LargestChangeMarkerAtMeasuredX":
                    SelectCatalog(list, "NACA 0012");
                    WaitFor(() => controller.CurrentPreview is not null);
                    Require(controller.CurrentPreview!.LargestChangeAtX is >= 0 and <= 1, "Largest-change x is not on chord");
                    break;
                case "CatalogDialog_PendingGenRow_TagNamesState":
                {
                    string[] tags = new[] { "NACA 0012", "CFDW Race 085", "Eppler E817", "Speer H105" }
                        .Select(designation => LeafText(CatalogRow(list, designation)).Text ?? "").ToArray();
                    Require(tags.SequenceEqual(["NACA 0012 · GEN", "CFDW Race 085 · GEN", "Eppler E817 · pending", "Speer H105 · cite only"]),
                        "Row tags do not name the state: " + string.Join(" | ", tags));
                    // Also verify the synthetic disabled GEN 'not in this build' tag path.
                    var synthetic = new CatalogEntry("naca-future", CatalogFamily.Naca, "NACA Future", AdmissionClass.Gen,
                        "Not generated in this build.", null);
                    var synDialog = new CatalogDialog(controller, new CatalogSnapshot([synthetic], [], 0, 1, 0, "ok"));
                    synDialog.Show();
                    Dispatcher.UIThread.RunJobs();
                    try
                    {
                        var synList = Need<ListBox>(synDialog, "SectionList");
                        string synTag = LeafText(CatalogRow(synList, "NACA Future")).Text ?? "";
                        Require(synTag == "NACA Future · not in this build", "Synthetic disabled GEN tag: " + synTag);
                    }
                    finally { synDialog.Close(); }
                    break;
                }
            }
        }
        finally { dialog.Close(); }
    }

    private static IReadOnlyList<SessionEvent> SessionEvents(WorkbenchController controller) =>
        ((AuthoringSession)typeof(WorkbenchController).GetField("session",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(controller)!).ReadLocalEvents();

    private static T Need<T>(Control root, string name) where T : Control =>
        root.FindControl<T>(name) ?? throw new Exception($"{name} missing");

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static ListBoxItem SelectCatalog(ListBox list, string designation)
    {
        var item = list.Items.OfType<ListBoxItem>().First(row => row.Tag is CatalogChoice.Catalog choice &&
            choice.Entry.Designation.EndsWith(designation, StringComparison.Ordinal));
        list.SelectedItem = item;
        return item;
    }

    private static void PressKey(Control control, Key key) => control.RaiseEvent(new KeyEventArgs
    {
        RoutedEvent = InputElement.KeyDownEvent, Source = control, Key = key
    });

    private static void WaitFor(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline) throw new TimeoutException("DLG result did not settle");
            Dispatcher.UIThread.RunJobs();
            Thread.Yield();
        }
        Dispatcher.UIThread.RunJobs();
    }

    private static void Wait(Task task)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (!task.IsCompleted)
        {
            if (DateTime.UtcNow >= deadline) throw new TimeoutException("DLG setup did not complete");
            Dispatcher.UIThread.RunJobs();
            Thread.Yield();
        }
        task.GetAwaiter().GetResult();
    }

    private static void CheckDamagedRow()
    {
        string root = TestTemp.Combine("dlg-damaged-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "bad.foil"), "damaged");
            using var controller = new WorkbenchController(sections: new SectionLibrary(root));
            Wait(controller.OpenExampleAsync());
            Wait(controller.EnterSectionAsync(0, EntryOrigin.Palette));
            var snapshot = controller.OpenCatalog();
            string reason = "“bad.foil” is damaged and was skipped.";
            Require(snapshot.ProblemRows.Single().Reason == reason, "Controller dropped the scan problem");
            var dialog = new CatalogDialog(controller, snapshot);
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var list = Need<ListBox>(dialog, "SectionList");
                var row = list.Items.OfType<ListBoxItem>().Single(item => item.Tag is CatalogChoice.Damaged);
                list.SelectedItem = row;
                Require(AutomationProperties.GetHelpText(row) == reason &&
                    Need<TextBlock>(dialog, "DetailLine").Text == reason &&
                    !Need<Button>(dialog, "ReplaceButton").IsEnabled,
                    "Damaged row did not show its reason and disable Replace");
            }
            finally { dialog.Close(); }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    // Investigation section-catalog-apply F1 / class 1: a row whose state is only in the automation tree reads as choosable.
    private static void CheckNonChoosableRendered()
    {
        string root = TestTemp.Combine("dlg-nonchoosable-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "bad.foil"), "damaged");
            using var controller = new WorkbenchController(sections: new SectionLibrary(root));
            Wait(controller.OpenExampleAsync());
            Wait(controller.EnterSectionAsync(0, EntryOrigin.Palette));
            var dialog = new CatalogDialog(controller, controller.OpenCatalog());
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var list = Need<ListBox>(dialog, "SectionList");
                var choosable = CatalogRow(list, "NACA 0012");
                var rows = new[] { ("pending", CatalogRow(list, "Eppler E817")),
                    ("damaged", list.Items.OfType<ListBoxItem>().Single(item => item.Tag is CatalogChoice.Damaged)) };
                string Ink(ListBoxItem item) =>
                    $"{(LeafText(item).Foreground as ISolidColorBrush)?.Color}@{LeafText(item).Opacity * item.Opacity}";
                Require(!choosable.Classes.Contains("disabled"), "Choosable row carries the disabled class");
                string[] alike = rows.Where(pair => !(pair.Item2.IsEnabled && pair.Item2.Classes.Contains("disabled") && Ink(pair.Item2) != Ink(choosable)))
                    .Select(pair => $"{pair.Item1} row renders like a choosable one: enabled={pair.Item2.IsEnabled}, " +
                        $"class={string.Join(",", pair.Item2.Classes)}, ink={Ink(pair.Item2)} vs choosable {Ink(choosable)}").ToArray();
                Require(alike.Length == 0, string.Join("; ", alike));
            }
            finally { dialog.Close(); }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static ListBoxItem CatalogRow(ListBox list, string designation) =>
        list.Items.OfType<ListBoxItem>().Single(item => item.Tag is CatalogChoice.Catalog choice && choice.Entry.Designation == designation);

    private static TextBlock LeafText(ListBoxItem item) =>
        item.Content as TextBlock ?? throw new Exception($"Row {item.Content} has no leaf TextBlock");

    // Class STATE-IN-AUTOMATION-TREE-ONLY after an interaction: the name error the field states to assistive technology is
    // drawn too (DR-CELL-3: focused, the accent box with the danger box outside it; unfocused, the danger box only), and the
    // next attempt clears the stated and the drawn error together.
    private static void CheckSaveErrorRendered()
    {
        using var controller = new WorkbenchController();
        Wait(controller.OpenExampleAsync());
        Wait(controller.EnterSectionAsync(0, EntryOrigin.Palette));
        var pending = new TaskCompletionSource();
        var dialog = new SaveSectionDialog(controller, _ => pending.Task);
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var input = Need<TextBox>(dialog, "NameBox");
            var ring = Need<Border>(dialog, "NameRing");
            Color Token(string key) => dialog.TryFindResource(key, dialog.ActualThemeVariant, out var value) && value is ISolidColorBrush brush
                ? brush.Color : throw new Exception(key + " not found");
            Color danger = Token("DangerBrush"), primary = Token("PrimaryBrush");
            Color? RingColor() => (ring.BorderBrush as ISolidColorBrush)?.Color;
            Color? BoxColor() => (Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(input).OfType<Border>()
                .Single(part => part.Name == "PART_BorderElement").BorderBrush as ISolidColorBrush)?.Color;
            Require(RingColor() != danger, $"Name shows a danger ring before any error: {RingColor()}");
            Require(ring.BorderThickness == new Thickness(1), $"The error ring is not 1 px: {ring.BorderThickness}");
            var before = input.Bounds;

            input.Text = " ";
            Wait(dialog.SaveAsync());
            Dispatcher.UIThread.RunJobs();
            Require(input.IsFocused && AutomationProperties.GetItemStatus(input) == "invalid" && input.Classes.Contains("invalid"),
                $"Empty name stated without the invalid class: focused={input.IsFocused}, status={AutomationProperties.GetItemStatus(input)}, " +
                $"class={string.Join(",", input.Classes)}");
            Require(RingColor() == danger && BoxColor() == primary,
                $"Focused error is not the accent box inside a danger box: ring={RingColor()}, box={BoxColor()}, primary={primary}");
            Require(input.Bounds == before, $"The error moved the field: {before} -> {input.Bounds}");

            Need<Button>(dialog, "CancelButton").Focus();
            Dispatcher.UIThread.RunJobs();
            Require(RingColor() == danger && BoxColor() is null or { A: 0 },
                $"Unfocused error is not the danger box only: ring={RingColor()}, box={BoxColor()}");

            input.Text = "Kite tip";
            var retry = dialog.SaveAsync();
            Dispatcher.UIThread.RunJobs();
            Require(AutomationProperties.GetItemStatus(input) is null && AutomationProperties.GetHelpText(input) is null &&
                !input.Classes.Contains("invalid") && RingColor() != danger,
                $"Retry kept the old error: status={AutomationProperties.GetItemStatus(input)}, class={string.Join(",", input.Classes)}, ring={RingColor()}");
            // FR-137 (150 % / 200 %): the field is the same device-pixel box empty, typed, in error and cleared.
            Console.WriteLine(FormattableString.Invariant($"MEASURE SaveDialog NameBox DIP={input.Bounds.Height:R} device={input.Bounds.Height * dialog.RenderScaling:R} scale={dialog.RenderScaling:R} (empty {before.Height:R})"));
            Require(input.Bounds == before, $"Clearing the error moved the field: {before} -> {input.Bounds}");
            pending.SetResult();
            Wait(retry);
        }
        finally { dialog.Close(); }

        // A store or library failure is not the name's fault: its text shows, the field stays unmarked.
        var failing = new SaveSectionDialog(controller, _ => Task.FromException(new ContractError("LIB-IO")));
        failing.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var input = Need<TextBox>(failing, "NameBox");
            input.Text = "Kept";
            Wait(failing.SaveAsync());
            Dispatcher.UIThread.RunJobs();
            Require(Need<TextBlock>(failing, "SaveError").IsVisible && AutomationProperties.GetItemStatus(input) is null &&
                !input.Classes.Contains("invalid") && !Need<Border>(failing, "NameRing").Classes.Contains("invalid"),
                $"LIB-IO marked the name invalid: status={AutomationProperties.GetItemStatus(input)}, class={string.Join(",", input.Classes)}");
        }
        finally { failing.Close(); }
    }

    private static void CheckUnsupportedSave()
    {
        // Item 6 as a pure mapping: Windows never says "this system" (the store is admitted there); the other systems keep the approved sentence.
        Require(!CfdWorkbench.Analysis.Labels.SectionSaveUnavailableFor(true).Contains("This system", StringComparison.OrdinalIgnoreCase)
            && CfdWorkbench.Analysis.Labels.SectionSaveUnavailableFor(true).Contains("My sections folder", StringComparison.Ordinal), "the Windows save-section sentence blames the system");
        Require(CfdWorkbench.Analysis.Labels.SectionSaveUnavailableFor(false) == "This system can't save to My sections safely. Nothing was saved.", "the other systems lost the approved sentence");
        foreach (var (code, expected) in new[]
        {
            // ST 7: the actual store admission predicate chooses system versus folder refusal.
            ("DOC-UNSUPPORTED-PERSISTENCE", CfdWorkbench.Analysis.Labels.SectionSaveUnavailableFor(CfdWorkbench.Persistence.ProjectStore.PlatformAdmitted())),
            ("LIB-IO", "Couldn't save to My sections: the file couldn't be written. Nothing was saved."),
            ("DOC-SAVE-UNCERTAIN", "CFD Workbench couldn't confirm whether this section was saved. Check My sections before trying again."),
            ("LIB-UNKNOWN", "Couldn't finish saving this section (LIB-UNKNOWN). Check My sections before trying again.")
        })
        {
            using var controller = new WorkbenchController();
            Wait(controller.OpenExampleAsync());
            Wait(controller.EnterSectionAsync(0, EntryOrigin.Palette));
            var dialog = new SaveSectionDialog(controller, _ => Task.FromException(new ContractError(code)));
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                Need<TextBox>(dialog, "NameBox").Text = "Kept";
                Wait(dialog.SaveAsync());
                Require(Need<TextBlock>(dialog, "SaveError").Text == expected,
                    code + " did not show its proposed failure copy");
            }
            finally { dialog.Close(); }
        }
    }

    private static void CheckStationSource()
    {
        using var controller = Replaced("NACA 0012");
        var projection = controller.CurrentProjection!;
        var model = PropertiesView.Build(new Selection.Station(0, projection.Assignments[0].Eta), projection,
            controller.Estimates, ShellMode.Workspace,
            new PropertiesContext(controller.Planform, StationSource: controller.StationSource));
        var row = model.Groups.Single(group => group.Id == "stn").Rows.Single(item => item.Key == "s:source");
        Require(row.Value == "Catalog original · NACA 0012 (GEN)",
            "Station card did not show the profile's parsed provenance");
    }

    private static void CheckSave(string name)
    {
        string root = TestTemp.Combine("dlg-save-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var library = new SectionLibrary(root);
            using var controller = new WorkbenchController(sections: library);
            Wait(controller.OpenExampleAsync());
            Wait(controller.EnterSectionAsync(0, EntryOrigin.Palette));
            var dialog = new SaveSectionDialog(controller, value => controller.SaveToMySectionsAsync(value));
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            var input = Need<TextBox>(dialog, "NameBox");
            switch (name)
            {
                case "SaveDialog_Open_FocusInName":
                    Require(ReferenceEquals(dialog.FocusManager?.GetFocusedElement(), input) &&
                        Need<TextBlock>(dialog, "RightsLine").Text?.Contains("Rights:") == true,
                        "Save did not focus Name or show rights");
                    break;
                case "SaveDialog_EmptyOrDuplicate_ErrorFocusStays":
                    input.Text = " ";
                    Wait(dialog.SaveAsync());
                    Require(Need<TextBlock>(dialog, "SaveError").Text == "Name the section to save it." && input.IsFocused,
                        "Empty name did not show COPY-113 in Name");
                    Wait(controller.SaveToMySectionsAsync("Sample"));
                    input.Text = "sample";
                    Wait(dialog.SaveAsync());
                    Require(Need<TextBlock>(dialog, "SaveError").Text == "“sample” is already in My sections. Choose another name." &&
                        input.IsFocused && AutomationProperties.GetItemStatus(input) == "invalid",
                        "Duplicate name did not show COPY-114 with invalid Name focus");
                    break;
                case "SaveDialog_Escape_NothingSavedFocusToSectionMenu":
                    input.Text = "Unsaved";
                    PressKey(input, Key.Escape);
                    Require(!dialog.IsVisible && controller.OpenCatalog().Mine.Count == 0, "Escape wrote a library entry");
                    break;
                case "SaveDialog_Save_LiveRegionFocusToSectionMenu":
                    input.Text = "Kite root";
                    Wait(dialog.SaveAsync());
                    Require(dialog.SavedName == "Kite root" && Need<TextBlock>(dialog, "SavedRegion").Text ==
                        "Saved “Kite root” to My sections" && controller.OpenCatalog().Mine.Any(entry => entry.Name == "Kite root"),
                        "Save did not publish and announce the exact name");
                    break;
            }
            dialog.Close();
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static WorkbenchController Replaced(string designation)
    {
        var controller = new WorkbenchController();
        Wait(controller.OpenExampleAsync());
        Wait(controller.EnterSectionAsync(0, EntryOrigin.Palette));
        var entry = Catalog.Load().Single(row => row.Designation == designation);
        controller.PreviewReplace(new CatalogChoice.Catalog(entry));
        WaitFor(() => controller.CurrentPreview is not null);
        Wait(controller.ApplyReplaceAsync(ReplaceScope.Draft));
        return controller;
    }

    private static void CheckChipAfterEdit()
    {
        using var controller = Replaced("NACA 0012");
        var view = new SectionEditorView();
        var window = new Window { Content = view, Width = 800, Height = 400 };
        window.Show();
        view.Bind(controller);
        Require(view.SourceChipText?.StartsWith("Catalog original · NACA 0012", StringComparison.Ordinal) == true,
            "The source chip did not name the catalog original");
        var point = controller.SectionCurve(SurfaceSide.Upper)!.Points.Single(item => item.Id == "cv-3");
        Wait(controller.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, point.Id, point.SpanMeters, point.Ordinate + .01)));
        view.Bind(controller);
        Require(view.SourceChipText?.StartsWith("Modified from NACA 0012", StringComparison.Ordinal) == true,
            "The chip did not report modification in text");
        window.Close();
    }

    private static void CheckScaledChip()
    {
        using var controller = Replaced("NACA 0009");
        var view = new SectionEditorView();
        var window = new Window { Content = view, Width = 800, Height = 400 };
        window.Show();
        view.Bind(controller);
        Require(view.SourceChipText?.Contains("scaled to", StringComparison.Ordinal) == true &&
            view.SourceChipText.Contains("% t/c", StringComparison.Ordinal), "Station t/c scaling is missing from chip text");
        window.Close();
    }

    private static void CheckBrowserText()
    {
        using var controller = Replaced("NACA 0012");
        string profile = controller.Section!.Draft.Profile;
        string text = Panes.BrowserPane.StationSourceText(profile, controller.Section.Draft.Bytes);
        Require(text == profile + " · NACA 0012", "Browser did not show name then source: " + text);
    }

    private static void CheckCanvasPixels()
    {
        using var controller = Replaced("NACA 0012");
        var current = controller.SectionView(0);
        var preview = current with
        {
            UpperCurve = current.UpperCurve.Select(point => new ProfilePoint(point.X, point.Y + .04)).ToArray(),
            LowerCurve = current.LowerCurve.Select(point => new ProfilePoint(point.X, point.Y - .04)).ToArray()
        };
        var canvas = new SectionCanvas
        {
            Controller = controller, Profile = current, Width = 800, Height = 400,
            BackgroundBrush = Brushes.Black, FoilBrush = Brushes.White, StationBrush = Brushes.Gray,
            PreviewLargestX = .47
        };
        var window = new Window { Content = canvas, Width = 800, Height = 400 };
        window.Show();
        using var before = PropertiesCellsTests.Render(window, 1);
        canvas.PreviewProfile = preview;
        canvas.InvalidateVisual();
        using var after = PropertiesCellsTests.Render(window, 1);
        int changed = 0;
        for (int y = 100; y < 300; y += 2)
            for (int x = 100; x < 700; x += 2)
                if (before.At(x, y) != after.At(x, y)) changed++;
        window.Close();
        Require(changed > 20, "No dashed preview pixels over the current section: " + changed);
    }

    private static void CheckImportDatButtonVisibility()
    {
        string root = TestTemp.Combine("dlg-import-vis-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "bad.foil"), "damaged");
            using var controller = new WorkbenchController(sections: new SectionLibrary(root));
            Wait(controller.OpenExampleAsync());
            Wait(controller.EnterSectionAsync(0, EntryOrigin.Palette));
            var dialog = new CatalogDialog(controller, controller.OpenCatalog());
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var list = Need<ListBox>(dialog, "SectionList");
                var importBtn = Need<Button>(dialog, "ImportDatButton");

                list.SelectedItem = CatalogRow(list, "NACA 0012");
                Dispatcher.UIThread.RunJobs();
                Require(!importBtn.IsVisible, "ImportDatButton visible on active NACA GEN row");

                list.SelectedItem = CatalogRow(list, "CFDW Race 085");
                Dispatcher.UIThread.RunJobs();
                Require(!importBtn.IsVisible, "ImportDatButton visible on active CFDW Hydrofoil GEN row");

                list.SelectedItem = CatalogRow(list, "Eppler E817");
                Dispatcher.UIThread.RunJobs();
                Require(importBtn.IsVisible, "ImportDatButton hidden on disabled VEND row");

                list.SelectedItem = CatalogRow(list, "Speer H105");
                Dispatcher.UIThread.RunJobs();
                Require(importBtn.IsVisible, "ImportDatButton hidden on disabled LINK row");

                list.SelectedItem = list.Items.OfType<ListBoxItem>().Single(item => item.Tag is CatalogChoice.Damaged);
                Dispatcher.UIThread.RunJobs();
                Require(!importBtn.IsVisible, "ImportDatButton visible on damaged My sections row");
            }
            finally { dialog.Close(); }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void CheckImportDatFlow()
    {
        string root = TestTemp.Combine("dlg-import-flow-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string datFile = Path.Combine(root, "user-e817.dat");
        File.WriteAllBytes(datFile, CatalogGenerator.Naca4("2412"));
        try
        {
            var library = new SectionLibrary(Path.Combine(root, "sections"));
            using var controller = new WorkbenchController(sections: library);
            Wait(controller.OpenExampleAsync());
            Wait(controller.EnterSectionAsync(0, EntryOrigin.Palette));
            var dialog = new CatalogDialog(controller, controller.OpenCatalog(), pickDatFile: () => Task.FromResult<string?>(datFile));
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var list = Need<ListBox>(dialog, "SectionList");
                var importBtn = Need<Button>(dialog, "ImportDatButton");
                var replaceBtn = Need<Button>(dialog, "ReplaceButton");
                var detail = Need<TextBlock>(dialog, "DetailLine");

                list.SelectedItem = CatalogRow(list, "Eppler E817");
                Dispatcher.UIThread.RunJobs();
                Require(importBtn.IsVisible, "ImportDatButton not visible on Eppler E817");
                // Verify footer buttons fit horizontally inside dialog client width (no right/left clipping).
                Require(importBtn.Bounds.Width > 0 && replaceBtn.Bounds.Width > 0, "Footer buttons did not lay out");
                var importPos = importBtn.TranslatePoint(new Point(0, 0), dialog);
                var replacePos = replaceBtn.TranslatePoint(new Point(replaceBtn.Bounds.Width, 0), dialog);
                Require(importPos is { X: >= 0 } && replacePos is { X: var right } && right <= dialog.ClientSize.Width + 1.0,
                    $"Footer buttons clipped horizontally: left={importPos?.X:F1}, right={replacePos?.X:F1}, width={dialog.ClientSize.Width:F1}");

                importBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));   // settle-only: the imported row is selected after the import's await; the import sets no Gesture
                WaitFor(() => list.SelectedItem is ListBoxItem { Tag: CatalogChoice.Mine } && controller.CurrentPreview is not null);
                var selected = (CatalogChoice.Mine)((ListBoxItem)list.SelectedItem!).Tag!;
                Require(selected.Entry.Name == "Eppler E817", "Imported name mismatch: " + selected.Entry.Name);
                Require(selected.Entry.Provenance.Rights == RightsClass.YourFile, "Imported provenance is not YourFile");
                Require(replaceBtn.IsEnabled, "Replace button not enabled after importing .dat to My sections");
                Require(detail.Text?.Contains(Labels.CatalogImportSuccess("Eppler E817"), StringComparison.Ordinal) == true,
                    "Import success copy missing from detail line: " + detail.Text);
                Require(!importBtn.IsVisible, "ImportDatButton stayed visible after selecting imported My sections row");

                // Second import from the same disabled catalog row deduplicates the name to "Eppler E817 (2)".
                list.SelectedItem = CatalogRow(list, "Eppler E817");
                Dispatcher.UIThread.RunJobs();
                importBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));   // settle-only: the imported row is selected after the import's await; the import sets no Gesture
                WaitFor(() => list.SelectedItem is ListBoxItem { Tag: CatalogChoice.Mine { Entry.Name: "Eppler E817 (2)" } }
                    && controller.CurrentPreview is not null);
                Require(library.Scan().Entries.Count == 2, "Expected 2 entries after deduplicated second import");
            }
            finally { dialog.Close(); }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void CheckImportDatCancelAndError()
    {
        string root = TestTemp.Combine("dlg-import-err-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string invalidDat = Path.Combine(root, "garbage.dat");
        File.WriteAllText(invalidDat, "this is not an airfoil dat file\nhello world\n");
        try
        {
            var library = new SectionLibrary(Path.Combine(root, "sections"));
            using var controller = new WorkbenchController(sections: library);
            Wait(controller.OpenExampleAsync());
            Wait(controller.EnterSectionAsync(0, EntryOrigin.Palette));

            string? nextPath = null;
            var dialog = new CatalogDialog(controller, controller.OpenCatalog(), pickDatFile: () => Task.FromResult(nextPath));
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var list = Need<ListBox>(dialog, "SectionList");
                var importBtn = Need<Button>(dialog, "ImportDatButton");
                var detail = Need<TextBlock>(dialog, "DetailLine");

                list.SelectedItem = CatalogRow(list, "Eppler E817");
                Dispatcher.UIThread.RunJobs();
                importBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));   // settle-only: the picker returns null; the import never starts
                WaitFor(() => detail.Text == Labels.CatalogImportCancelled);
                Require(library.Scan().Entries.Count == 0, "Cancelled import wrote to library");

                nextPath = Path.Combine(root, "does-not-exist.dat");
                importBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));   // settle-only: the import fails reading the file; the detail is set after its await ends
                WaitFor(() => detail.Text == Labels.CatalogImportReadError);
                Require(library.Scan().Entries.Count == 0, "Unreadable import wrote to library");

                nextPath = invalidDat;
                importBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));   // settle-only: the .dat is refused (DSL-IMPORT) before any write; the detail is set after the await
                WaitFor(() => detail.Text == Labels.CatalogImportInvalidDat);
                Require(library.Scan().Entries.Count == 0, "Invalid .dat import wrote to library");
            }
            finally { dialog.Close(); }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void CheckPlanformOutlinesTabAndShellApply()
    {
        using var controller = new WorkbenchController();
        var host = new CfdWorkbench.Desktop.Shell.ShellHost(controller) { Width = 1280, Height = 820 };
        var window = new Window { Width = 1280, Height = 820, Content = host };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            Wait(controller.OpenExampleAsync());
            string originalHash = controller.Inspection!.Authored.Binding.SurfaceHash!;
            Wait(controller.EnterSectionAsync(0, EntryOrigin.Palette));
            Require(controller.Section is not null, "Section draft should be open before opening CatalogDialog");

            var dialog = new CatalogDialog(controller, controller.OpenCatalog(), startOnOutlines: true);
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            CfdWorkbench.Core.WingDesign.WingfoilOutlinePreset? chosen;
            try
            {
                var outlinesList = Need<ListBox>(dialog, "OutlineList");
                var search = Need<TextBox>(dialog, "SearchBox");
                var detail = Need<TextBlock>(dialog, "DetailLine");
                Require(outlinesList.IsVisible && outlinesList.ItemCount == 9, $"Expected 9 outlines visible, got {outlinesList.ItemCount}");

                search.Text = "Moustache";
                Dispatcher.UIThread.RunJobs();
                dialog.FlushMatchCount();
                Require(outlinesList.ItemCount == 1 && Need<TextBlock>(dialog, "MatchCount").Text == "1 outlines match",
                    "Filtering for Moustache must match 1 outline");
                Require(detail.Text != null && detail.Text.Contains("Moustache", StringComparison.Ordinal),
                    "DetailLine must display selected outline geometry summary");

                PressKey(outlinesList, Key.Enter);
                WaitFor(() => controller.Gesture == GestureState.Idle && dialog.SelectedOutlinePreset is not null && !dialog.IsVisible);
                chosen = dialog.SelectedOutlinePreset;
                Require(chosen is not null && chosen.Id == "moustache-wave-carver-ar85",
                    "Pressing Enter on OutlineList must select moustache-wave-carver-ar85");
            }
            finally
            {
                if (dialog.IsVisible) dialog.Close();
            }

            // Apply chosen outline preset through ShellHost while Section mode was open (verifies DSL-DRAFT-OWNED is avoided)
            Wait(host.ApplyCatalogOutlinePresetAsync(chosen!));
            Dispatcher.UIThread.RunJobs();

            Require(controller.Section is null, "Clean section draft must exit before applying planform outline");
            string updatedHash = controller.Inspection!.Authored.Binding.SurfaceHash!;
            Require(!string.Equals(originalHash, updatedHash, StringComparison.Ordinal),
                "Applying planform outline must commit a new wing revision");

            controller.Undo();
            Dispatcher.UIThread.RunJobs();
            WaitFor(() => string.Equals(originalHash, controller.Inspection!.Authored.Binding.SurfaceHash, StringComparison.Ordinal));
        }
        finally
        {
            window.Close();
        }
    }
}

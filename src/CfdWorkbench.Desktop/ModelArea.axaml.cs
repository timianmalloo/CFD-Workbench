using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Core;
using CfdWorkbench.Desktop.Panes;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Persistence;
using System.Globalization;

namespace CfdWorkbench.Desktop;

public enum ModelAreaMode { Views, Section }

public partial class ModelArea : UserControl
{
    /// <summary>Each view of Four views needs at least this much; below it the model area shows One view.</summary>
    public static readonly Size MinimumFourViewSize = new(320, 240);

    // DR-VIEW-1: a view is its slot inside a 1 px frame; the gutter (spacing.view-gutter) separates frames.
    private const double FrameThickness = 1;

    private WorkbenchController? controller;
    private bool controllerSubscribed;
    private bool detachingFromVisualTree;
    private bool foilOpen;
    private string? addCurve;
    private Control? addFocusReturn;

    public ModelAreaMode Mode { get; private set; } = ModelAreaMode.Views;

    private Panel? bandHome;
    private int bandIndex;

    /// <summary>
    /// The one conditions band sits above the Plan, and above the Section document while that is open (Ruling 125, mockup B and C).
    /// It is moved, never copied, so Evaluate and Find α act on the same state from either document.
    /// </summary>
    public void PlaceBand(bool inSectionDocument)
    {
        var band = AnalysisConditionsBand;
        if (inSectionDocument)
        {
            if (band.Parent is not Panel home) return;
            bandHome = home;
            bandIndex = home.Children.IndexOf(band);
            home.Children.Remove(band);
            SectionBandHost.Content = band;
        }
        else if (bandHome is not null && ReferenceEquals(band.Parent, SectionBandHost))
        {
            SectionBandHost.Content = null;
            bandHome.Children.Insert(Math.Min(bandIndex, bandHome.Children.Count), band);
        }
    }

    public event Action? ConfigureKeyRequested;

    public Assistant.AssistantPromptBar CadAssistantBarView => CadAssistantBar;
    public Assistant.GuidedAssistantSidebar GuidedSidebarView => GuidedSidebar;
    public bool TooltipsEnabled => GuidedSidebar.TooltipsEnabled;

    private bool guidedSidebarWired;
    private string? lastGuidedStarterId;
    private CfdWorkbench.Core.Assistant.GeometryEditDraftSpec? lastGuidedDraft;
    private CfdWorkbench.Analysis.Assistant.PreparedAssistantCall? lastGuidedPreparedCall;

    public CfdWorkbench.Analysis.Assistant.PreparedAssistantCall? LastGuidedPreparedCall => lastGuidedPreparedCall;

    public void ToggleGuidedSidebar(bool? open = null)
    {
        GuidedSidebar.IsVisible = open ?? !GuidedSidebar.IsVisible;
        NavGuidedAssistantButton.Classes.Set("active", GuidedSidebar.IsVisible);
        RefreshAssistantStatus();
    }

    public void ToggleCadAssistantBar()
    {
        CadAssistantBar.IsVisible = !CadAssistantBar.IsVisible;
        NavCadAssistantButton.Classes.Set("active", CadAssistantBar.IsVisible);
        RefreshAssistantStatus();
    }

    public void RefreshAssistantStatus()
    {
        CadAssistantBar.RefreshStatus(controller?.Assistant);
        if (controller is not null && controller.Inspection is not null)
        {
            var snap = controller.ActiveSession.Snapshot();
            var ctx = CfdWorkbench.Core.Assistant.GuidedNextActionEngine.InspectContext(
                snap.Source, snap.AcceptedId, snap.SurfaceHash);
            var hints = CfdWorkbench.Core.Assistant.GuidedNextActionEngine.BuildNextActions(ctx);
            var tooltips = CfdWorkbench.Core.Assistant.GuidedNextActionEngine.BuildTooltipCards(ctx, hints);
            GuidedSidebar.RefreshStatus(controller.Assistant, ctx, hints, tooltips);
        }
        else
        {
            GuidedSidebar.RefreshStatus(controller?.Assistant);
        }
        if (controller?.IsNotebook == true)
            NotebookWorkspace.RefreshAssistantStatus();
    }

    public ModelArea()
    {
        InitializeComponent();
        CadAssistantBar.Configure(
            Assistant.AssistantCopy.CadEntryTitle,
            "Preview change",
            "Describe a shape change (e.g., narrow tip chord by 2 mm)…",
            "Preview CAD geometry change");
        CadAssistantBar.ConfigureKeyRequested += () => ConfigureKeyRequested?.Invoke();
        CadAssistantBar.PromptSubmitted += prompt => _ = HandleCadAssistantSubmitAsync(prompt);
        WireGuidedSidebarHandlers();
        AnalysisConditionsBand.EvaluateRequested += (op, water) =>
        {
            if (controller is not null) _ = controller.EvaluateAnalysisAsync(op, water);
        };
        AnalysisConditionsBand.CancelRequested += () => controller?.CancelAnalysis();
        AddPointApplyButton.Click += async (_, _) => await ApplyAddPointAsync();
        AddPointCancelButton.Click += (_, _) => CancelAddPoint();
        AddPointTextBox.KeyDown += async (_, args) =>
        {
            if (args.Key is Key.Enter or Key.Return)
            {
                args.Handled = true;
                await ApplyAddPointAsync();
            }
            else if (args.Key == Key.Escape)
            {
                args.Handled = true;
                CancelAddPoint();
            }
        };
        AddStationTextBox.TextChanged += (_, _) =>
        {
            if (!settingStationText && controller is not null && !string.IsNullOrWhiteSpace(AddStationTextBox.Text)) controller.PlaceSliceTyped(AddStationTextBox.Text);
        };
        AddStationTextBox.KeyDown += (_, args) =>
        {
            if (args.Key is Key.Enter or Key.Return)
            {
                args.Handled = true;
                PromoteFromEntry();
            }
            else if (args.Key == Key.Escape)
            {
                args.Handled = true;
                controller?.ClearSlice();
                CloseAddStation();
            }
        };
        RebuildPopoverView.PreviewChanged += preview => PlanCanvas.RebuildPreview = preview;
        Gutter = ViewArrangementGrid.ColumnSpacing;

        DismissAlertBandButton.Click += (_, _) => AlertBand.IsVisible = false;
        WireToast();
        PlanCanvas.RenderFailed += _ =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                PlanRenderErrorText.Text = "Plan couldn't render.";
                PlanRenderErrorBand.IsVisible = true;
            }, DispatcherPriority.Background);
        };
        PlanCanvas.RenderRecovered += () => PlanRenderErrorBand.IsVisible = false;
        CombPlateControl.DisclosureHost = CombDisclosure;
        CombPlateControl.Canvas = PlanCanvas;
        PlanCanvas.TabToPlate = CombPlateControl.FocusFirst;
        // The Tracing strip is one persistent TextBlock: the text is set in place, polite for point walking and selection, quiet for the pointer.
        PlanCanvas.TracingChanged += (text, announce) =>
        {
            if (PlanTracingStrip.Text != text) PlanTracingStrip.Text = text;
            Avalonia.Automation.AutomationProperties.SetLiveSetting(PlanTracingStrip,
                announce ? Avalonia.Automation.AutomationLiveSetting.Polite : Avalonia.Automation.AutomationLiveSetting.Off);
        };
        CombPlateControl.Refreshed += PlaceCombPlate;
        PlanSlot.SizeChanged += (_, _) => PlaceCombPlate();
        // A text that wraps differently or a note that appears changes the plate's height after its content was set: place it again
        // once layout has run. The margin is only written when the place changes, so this settles.
        CombPlateControl.LayoutUpdated += (_, _) => PlaceCombPlate();
        PlanRenderTryAgainButton.Click += (_, _) => PlanCanvas.RetryRender();

        foreach (var (renderer, band, retry) in new[]
        {
            (ThreeDRenderer, ThreeDRenderErrorBand, ThreeDRenderTryAgainButton),
            (SideRenderer, SideRenderErrorBand, SideRenderTryAgainButton),
            (FrontRenderer, FrontRenderErrorBand, FrontRenderTryAgainButton)
        })
        {
            renderer.RenderFailed += _ => Dispatcher.UIThread.Post(() =>
            {
                band.IsVisible = true;
                if (ReferenceEquals(renderer, ThreeDRenderer)) ThreeDDrawing.IsVisible = false;
            }, DispatcherPriority.Background);
            renderer.RenderRecovered += () =>
            {
                band.IsVisible = false;
                if (ReferenceEquals(renderer, ThreeDRenderer)) ThreeDDrawing.IsVisible = controller?.Surface is null;
            };
            retry.Click += (_, _) =>
            {
                renderer.RetryRender();
                controller?.RefreshSurface();
            };
        }
        (oneViewPicker, backItem, backSeparator) = WireOneViewPicker();
        foreach (var (label, view) in Labels())
        {
            label.Click += (_, _) => { if (controller is not null) controller.TargetView = view; };
            label.DoubleTapped += (_, args) =>
            {
                controller?.ToggleOneView(view);
                args.Handled = true;
            };
            label.AddHandler(KeyDownEvent, (_, args) =>
            {
                if (controller is null) return;
                // DR-VIEW-10: in One view the plate is the picker; Return and ↓ open it (Space is the Button's own click).
                if (label.Flyout is { } picker)
                {
                    if (args.Key is not (Key.Return or Key.Down)) return;
                    picker.ShowAt(label);
                    args.Handled = true;
                    return;
                }
                if (args.Key != Key.Return) return;
                controller.ToggleOneView(view);
                args.Handled = true;
            }, RoutingStrategies.Tunnel);
        }
        WireNavbar();
        // A view shown by a layout change gets its size only after that layout pass; its first camera fits then.
        ViewArrangementGrid.SizeChanged += (_, _) => Refresh();
        // The caption plate sits right of the axis triad (the approved mockup); View3d owns both positions.
        ThreeDCaptionStack.Margin = View3d.CaptionMargin;
        // The navbar's place follows the model area and its own width (its menus name the layout and display).
        PlanContent.SizeChanged += (_, _) => FitCaption();
        Navbar.SizeChanged += (_, _) => FitCaption();
        ThreeDView.Renderer = ThreeDRenderer;
        // A drag frame redraws only the 3D view (its live camera); the controller takes the camera at release.
        ThreeDView.LiveCameraChanged += () =>
        {
            ThreeDRenderer.Camera = ThreeDView.CurrentCamera;
            if (controller is not null) ThreeDLabel.Content = PlateText(ThreeDTitle(controller));
        };
        foreach (var renderer in new[] { ThreeDRenderer, SideRenderer, FrontRenderer })
            renderer.SizeChanged += (_, _) => Refresh();
        // Re-entering a document tab re-attaches the same controller: refresh so the views ask for a mesh again.
        AttachedToVisualTree += (_, _) =>
        {
            WireGuidedSidebarHandlers();
            Bind();
            Refresh();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            detachingFromVisualTree = true;
            try
            {
                UnwireGuidedSidebarHandlers();
                if (controller is not null) controller.SurfaceWanted = false;
            }
            finally
            {
                detachingFromVisualTree = false;
            }
        };
    }

    /// <summary>The controller this area draws; the shell hands it to the Plan canvas, and the area follows it.</summary>
    public WorkbenchController? Controller => controller;

    public TextBox AddPointInput => AddPointTextBox;

    public RebuildPopover RebuildPanel => RebuildPopoverView;
    public CombPlate CombPlate => CombPlateControl;

    /// <summary>The Tracing strip: one persistent element whose text is set in place.</summary>
    public TextBlock TracingStrip => PlanTracingStrip;

    public void BeginRebuild(string curve, Control? focusReturn = null)
    {
        if (controller?.IsAnalysis == true) { controller.ReportPointInfo(WorkbenchController.AnalysisPointRefusal); return; }
        RebuildPopoverView.Open(controller ?? throw new InvalidOperationException("No foil is open."), curve, focusReturn ?? PlanCanvas);
    }

    public void BeginAddPoint(PointView selected, Control? focusReturn = null)
    {
        if (controller?.IsAnalysis == true) { controller.ReportPointInfo(WorkbenchController.AnalysisPointRefusal); return; }
        if (controller?.CurveFor(selected.Curve) is not { } curve) return;
        addCurve = selected.Curve;
        addFocusReturn = focusReturn ?? PlanCanvas;
        AddPointTextBox.Text = Quantity.TypedLength(DefaultAddEta(curve, selected.Index) * controller.Planform!.HalfSpanMeters);
        AddPointError.IsVisible = false;
        AddPointPanel.IsVisible = true;
        AddPointTextBox.Focus();
        AddPointTextBox.SelectAll();
    }

    private bool settingStationText;
    private Control? stationFocusReturn;

    public TextBox AddStationInput => AddStationTextBox;

    /// <summary><c>station.add</c> (design 5.2, Place (keyboard)): the η entry opens focused on the slice; typing moves the slice live.</summary>
    public void BeginAddStation(Control? focusReturn = null)
    {
        if (controller is null) return;
        controller.BeginAddStation();
        if (controller.Selection is not Selection.Slice) return;
        stationFocusReturn = focusReturn ?? PlanCanvas;
        settingStationText = true;
        AddStationTextBox.Text = controller.SliceEntryText;
        settingStationText = false;
        AddStationPanel.IsVisible = true;
        AddStationTextBox.Focus();
        AddStationTextBox.SelectAll();
    }

    private void PromoteFromEntry()
    {
        if (controller is null) return;
        CloseAddStation();
        _ = controller.PromoteSliceAsync();
    }

    private void CloseAddStation()
    {
        AddStationPanel.IsVisible = false;
        stationFocusReturn?.Focus();
    }

    public async Task ApplyAddPointAsync()
    {
        if (controller is null || addCurve is null || controller.Planform is not { } plan) return;
        var references = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["span"] = 2 * plan.HalfSpanMeters,
            ["root_chord"] = Planform.Probe(plan, 0).ChordMeters,
            ["tip_chord"] = Planform.Probe(plan, 1).ChordMeters
        };
        if (!UnitEntry.TryParse(AddPointTextBox.Text, UnitFamily.Length, references, out var entry) ||
            entry.Value < 0 || entry.Value > plan.HalfSpanMeters * 1000)
        {
            AddPointError.Text = "Enter a position from root to tip in millimetres.";
            AddPointError.IsVisible = true;
            AddPointTextBox.Focus();
            return;
        }
        string curve = addCurve;
        CancelAddPoint(restoreFocus: false);
        var outcome = await controller.ApplyPointCommandAsync(new PointCommand.AddPoint(curve, entry.Value / (plan.HalfSpanMeters * 1000)));
        if (outcome is CommitOutcome.Committed && controller.Selection is Selection.Points { Items: [var point] } &&
            point.Curve is "leading" or "trailing") PlanCanvas.FocusPoint(point);
        else addFocusReturn?.Focus();
    }

    private void CancelAddPoint(bool restoreFocus = true)
    {
        AddPointPanel.IsVisible = false;
        addCurve = null;
        AddPointError.IsVisible = false;
        if (restoreFocus) addFocusReturn?.Focus();
    }

    private static double DefaultAddEta(CurveView curve, int index)
    {
        var knots = curve.Knots;
        double greville = (knots[index + 1] + knots[index + 2] + knots[index + 3]) / 3;
        int span = 3;
        while (span + 1 < curve.Points.Count && knots[span + 1] <= greville) span++;
        double t = (knots[span] + knots[span + 1]) / 2;
        var values = new double[4];
        for (int j = 0; j < 4; j++) values[j] = curve.Points[span - 3 + j].Eta;
        for (int level = 1; level <= 3; level++)
            for (int j = 3; j >= level; j--)
            {
                int at = span - 3 + j;
                double length = knots[at + 4 - level] - knots[at];
                double alpha = length == 0 ? 0 : (t - knots[at]) / length;
                values[j] = (1 - alpha) * values[j - 1] + alpha * values[j];
            }
        return values[3];
    }

    public void ShowFoilOpen(bool isOpen)
    {
        StartCardView.IsVisible = !isOpen;
        foilOpen = isOpen;
        Bind();
        Refresh();
    }

    // The gutter is the spacing.view-gutter token the XAML gives the grid; ApplyLayout drops it where a layout has no neighbour.
    private double Gutter { get; }

    /// <summary>The arrangement actually shown: Four views falls back to One view when a view, inside its frame and past the gutter, is under 320 × 240.</summary>
    public ViewLayout EffectiveLayout
    {
        get
        {
            var chosen = controller?.Layout ?? ViewLayout.Plan3d;
            var size = ViewArrangementGrid.Bounds.Size;
            double chrome = 2 * FrameThickness;
            if (chosen.Arrangement == ViewArrangement.Four && size.Width > 0 &&
                ((size.Width - Gutter) / 2 - chrome < MinimumFourViewSize.Width || (size.Height - Gutter) / 2 - chrome < MinimumFourViewSize.Height))
                return ViewLayout.One(controller?.TargetView ?? SingleView.Plan);
            return chosen;
        }
    }

    private IEnumerable<(Button Label, SingleView View)> Labels() =>
    [
        (PlanLabel, SingleView.Plan), (ThreeDLabel, SingleView.ThreeD), (SideLabel, SingleView.Side), (FrontLabel, SingleView.Front)
    ];

    // ---------------- the One-view picker (DR-VIEW-10, NS-7) ----------------
    // In One view the shown view's plate opens Plan / 3D / Side / Front. A choice writes the same controller state the
    // View menu and the label double-click write (Layout, TargetView); there is no second layout implementation.

    // DR-VIEW-11: the first item, set apart by a separator, goes back to the layout chosen before One view.
    private readonly MenuFlyout oneViewPicker;
    private readonly MenuItem backItem;
    private readonly Separator backSeparator;
    private bool oneView;

    private static readonly (SingleView View, string Title)[] PickerRows =
        [(SingleView.Plan, "Plan"), (SingleView.ThreeD, "3D"), (SingleView.Side, "Side"), (SingleView.Front, "Front")];

    private (MenuFlyout Picker, MenuItem Back, Separator Separator) WireOneViewPicker()
    {
        var picker = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft, FlyoutPresenterClasses = { "navbar-menu" } };
        var back = new MenuItem { Header = "↩ Back" };
        back.Click += (_, _) => GoBack();
        var separator = new Separator();
        picker.Items.Add(back);
        picker.Items.Add(separator);
        foreach (var (view, title) in PickerRows)
        {
            var item = new MenuItem { Header = title, Tag = view, ToggleType = MenuItemToggleType.Radio, GroupName = "one-view" };
            item.Click += (_, _) => ShowAlone(view);
            picker.Items.Add(item);
        }
        return (picker, back, separator);
    }

    // The plate double-click's toggle: from One view of the shown view back to the arrangement before it.
    private void GoBack()
    {
        oneViewPicker.Hide();
        if (controller is not { Layout.Arrangement: ViewArrangement.One } current) return;
        current.ToggleOneView(current.Layout.Single);
        Labels().Single(item => item.View == ViewCommands.Target(current, null)).Label.Focus();
    }

    // A layout's name is its View ▸ Views row title, so the picker and the menus say the same thing.
    private static string LayoutTitle(ViewArrangement arrangement) =>
        CommandTable.Rows.Single(row => row.Id == (arrangement == ViewArrangement.Four ? "view.layout-four" : "view.layout-plan3d")).Title;

    private void ShowAlone(SingleView view)
    {
        oneViewPicker.Hide();
        if (controller is null) return;
        // The target view is the one a Four-views fallback shows; a chosen One view takes the view as well.
        controller.TargetView = view;
        if (controller.Layout.Arrangement == ViewArrangement.One) controller.Layout = ViewLayout.One(view);
        // Focus follows to the shown plate, so the keyboard can open the picker again (the old plate is hidden).
        Labels().Single(item => item.View == view).Label.Focus();
    }

    /// <summary>A plate's text: in One view it leads with ▾, where trimming never reaches it.</summary>
    private string PlateText(string title) => oneView ? "▾ " + title : title;

    private void Bind()
    {
        var next = PlanCanvas.Controller;
        if (ReferenceEquals(next, controller))
        {
            if (controller is not null && this.IsAttachedToVisualTree()) SubscribeController(controller);
            return;
        }
        if (controller is not null)
        {
            UnsubscribeController(controller);
            controller.SurfaceWanted = false;
        }
        controller = next;
        ThreeDView.Controller = controller;
        if (controller is not null && this.IsAttachedToVisualTree()) SubscribeController(controller);
        SideElevation.Controller = controller;
        FrontElevation.Controller = controller;
        CombPlateControl.Controller = controller;
    }

    private void SubscribeController(WorkbenchController source)
    {
        if (controllerSubscribed) return;
        source.Changed += OnControllerChanged;
        source.SectionChanged += OnControllerChanged;
        source.LayersChanged += RefreshLayerNames;
        source.CombChanged += OnCombChanged;
        controllerSubscribed = true;
    }

    private void UnsubscribeController(WorkbenchController source)
    {
        if (!controllerSubscribed) return;
        source.Changed -= OnControllerChanged;
        source.SectionChanged -= OnControllerChanged;
        source.LayersChanged -= RefreshLayerNames;
        source.CombChanged -= OnCombChanged;
        controllerSubscribed = false;
    }

    // The comb plate's place (design section 6, C11): the corner of the viewport that covers no rail, tooth, point or chip.
    private void OnCombChanged() => RefreshLayerNames();

    private void PlaceCombPlate()
    {
        CombPlateControl.SetWidth(PlanCanvas.Bounds.Width);
        if (!CombPlateControl.IsVisible || PlanCanvas.Bounds.Width <= 0) return;
        var spot = PlanCanvas.ClearRect(CombPlateControl.PreferredSize(PlanCanvas.Bounds.Width));
        var next = new Thickness(spot.X, spot.Y, 0, 0);
        if (CombPlateControl.Margin != next) CombPlateControl.Margin = next;
    }

    private ShellHost? showHost;

    // §5.2 Show: the strip's Show asks the section editor to frame what a blocker names. The host is found, not passed,
    // as the Properties pane finds it (S-4: ShellHost stays PNL's); the subscription lives exactly as long as the attachment.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (controller is not null) SubscribeController(controller);
        showHost = this.FindAncestorOfType<ShellHost>();
        if (showHost is not null) showHost.SectionShowRequested += FrameSectionBlocker;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (controller is not null) UnsubscribeController(controller);
        if (showHost is not null) showHost.SectionShowRequested -= FrameSectionBlocker;
        showHost = null;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Show: frames a blocker's chord range, or else the point it names, on the section canvas.</summary>
    public void FrameSectionBlocker(PointRef? point, (double X0, double X1)? range)
    {
        if (Mode != ModelAreaMode.Section) return;
        var canvas = SectionModeEditor.ModeCanvas;
        if (point is not null) canvas.SelectedVertex = (point.Curve, point.VertexId);
        if (range is { } at) canvas.FrameRange(at.X0, at.X1);
        else canvas.FitSelection();
        canvas.Focus();
    }

    /// <summary>
    /// F-24: routes Shift+Tab and second Escape from PropertiesPane back to the active CAD editor by mode and curve
    /// (SectionModeEditor.ModeCanvas in Section mode, SideElevation for twist, FrontElevation for dihedral/thickness,
    /// otherwise PlanCanvas).
    /// </summary>
    public bool FocusActiveEditor(PointRef? target = null)
    {
        var active = target ?? (controller?.Selection is Selection.Points { Items: [var first, ..] } ? first : null);
        if (Mode == ModelAreaMode.Section || (SectionModeEditor.IsVisible && active is { Curve: "upper" or "lower" }))
        {
            var canvas = SectionModeEditor.ModeCanvas;
            if (active is { Curve: "upper" or "lower" }) canvas.SelectedVertex = (active.Curve, active.VertexId);
            return canvas.Focus();
        }
        if (active is { Curve: "twist" } && SideElevation.IsEffectivelyVisible)
        {
            SideElevation.FocusPoint(active);
            return SideElevation.IsFocused;
        }
        if (active is { Curve: "dihedral" or "thickness" } && FrontElevation.IsEffectivelyVisible)
        {
            FrontElevation.FocusPoint(active);
            return FrontElevation.IsFocused;
        }
        if (PlanCanvas.IsEffectivelyVisible)
        {
            if (active is { Curve: "leading" or "trailing" })
            {
                PlanCanvas.FocusPoint(active);
                return PlanCanvas.IsFocused;
            }
            if (PlanCanvas.FocusSelectedPoint()) return true;
            return PlanCanvas.Focus();
        }
        return false;
    }

    private void OnControllerChanged()
    {
        if (Dispatcher.UIThread.CheckAccess()) Refresh();
        else Dispatcher.UIThread.Post(Refresh, DispatcherPriority.Background);
    }

    private bool refreshing;

    private void Refresh()
    {
        // Fitting a first camera writes it back to the controller, which raises Changed into this method again.
        if (controller is null || refreshing || detachingFromVisualTree) return;
        if (AddStationPanel.IsVisible && controller.Selection is not Selection.Slice) AddStationPanel.IsVisible = false;   // × or another selection ends the entry
        refreshing = true;
        try { RefreshViews(controller); }
        finally { refreshing = false; }
    }

    public Sweeps.SweepsWorkspaceView SweepsView => SweepsWorkspace;
    public Setup.SetupWorkspaceView SetupView => SetupWorkspace;
    public CfdRun.RunWorkspaceView RunView => RunWorkspace;
    public Results.ResultsWorkspaceView ResultsView => ResultsWorkspace;
    public Notebook.NotebookWorkspaceView NotebookView => NotebookWorkspace;

    private void RefreshViews(WorkbenchController controller)
    {
        AnalysisConditionsBand.IsVisible = foilOpen && controller.IsAnalysis;
        AnalysisConditionsBand.ReferenceChordMeters = controller.Estimates?.MeanChordMeters;
        AnalysisConditionsBand.Units = controller.AnalysisUnits;
        AnalysisConditionsBand.ShowRunState(controller.AnalysisState);
        AnalysisConditionsBand.RefreshDerived();
        var analysis = controller.AnalysisView;
        RefreshLayerNames();
        HistoricalBannerText.Text = analysis.Banner;
        HistoricalBanner.IsVisible = foilOpen && !controller.IsSweeps && !controller.IsSetup && !controller.IsRun && !controller.IsResults && !controller.IsNotebook && analysis.Banner is not null;
        PreviewHiddenBanner.IsVisible = foilOpen && controller.IsAnalysis && controller.Draft is not null;
        showHost?.StatusStrip.ShowAnalysisState(controller.AnalysisState);
        controller.Sweeps.SetDisplayUnits(controller.AnalysisUnits);
        controller.Sweeps.CheckPreviewFreshness();
        bool showSweepItem = foilOpen && (controller.IsSweeps || controller.Sweeps.IsRunning || controller.Sweeps.Experiments.Count > 0);
        showHost?.StatusStrip.ShowSweepState(controller.Sweeps.StatusStripText, showSweepItem, controller.Sweeps.IsRunning, controller.Sweeps.CancelRun);
        controller.Setup.RefreshFromSession(notify: false);
        bool showSetupItem = controller.IsSetup || controller.Setup.HasSetupOrActive;
        showHost?.StatusStrip.ShowSetupState(controller.Setup.StatusStripText, showSetupItem);
        Mode = controller.IsSetup || controller.IsAnalysis || controller.IsSweeps || controller.IsRun || controller.IsResults || controller.IsNotebook || controller.Section is null ? ModelAreaMode.Views : ModelAreaMode.Section;
        StartCardView.IsVisible = !foilOpen && !controller.IsSetup && !controller.IsRun && !controller.IsResults && !controller.IsNotebook;
        PlanContent.IsVisible = (foilOpen || controller.IsSetup || controller.IsRun || controller.IsResults || controller.IsNotebook) && Mode == ModelAreaMode.Views;
        ViewArrangementGrid.IsVisible = foilOpen && !controller.IsSweeps && !controller.IsSetup && !controller.IsRun && !controller.IsResults && !controller.IsNotebook;
        Navbar.IsVisible = ViewArrangementGrid.IsVisible && Mode == ModelAreaMode.Views;
        bool inCadViews = ViewArrangementGrid.IsVisible && !controller.IsAnalysis && Mode == ModelAreaMode.Views;
        if (!inCadViews && CadAssistantBar.IsVisible)
        {
            CadAssistantBar.IsVisible = false;
            NavCadAssistantButton.Classes.Set("active", false);
        }
        if (!inCadViews && GuidedSidebar.IsVisible)
        {
            GuidedSidebar.IsVisible = false;
            NavGuidedAssistantButton.Classes.Set("active", false);
        }
        SweepsWorkspace.IsVisible = foilOpen && controller.IsSweeps;
        SetupWorkspace.IsVisible = controller.IsSetup;
        RunWorkspace.IsVisible = controller.IsRun;
        ResultsWorkspace.IsVisible = controller.IsResults;
        NotebookWorkspace.IsVisible = controller.IsNotebook;
        if (foilOpen && controller.IsSweeps)
        {
            SweepsWorkspace.Bind(controller.Sweeps);
            SweepsWorkspace.ExperimentSetup.RefreshAssistantStatus(controller.Assistant);
        }
        if (controller.IsSetup) SetupWorkspace.Bind(controller.Setup, () => controller.EnterCad(), controller.Assistant);
        if (controller.IsRun) RunWorkspace.Bind(controller, showHost?.IsSolverReady == true);
        if (controller.IsResults) ResultsWorkspace.Bind(controller);
        if (controller.IsNotebook) NotebookWorkspace.Bind(controller);
        RefreshAssistantStatus();
        SectionModeEditor.IsVisible = foilOpen && Mode == ModelAreaMode.Section;
        SectionModeEditor.Bind(controller);
        if (Mode == ModelAreaMode.Section)
        {
            controller.SurfaceWanted = false;
            return;
        }
        var layout = EffectiveLayout;
        ApplyLayout(layout);
        bool attached = TopLevel.GetTopLevel(this) is not null;
        controller.SurfaceWanted = attached && foilOpen &&
            (layout.Shows(SingleView.ThreeD) || layout.Shows(SingleView.Side) || layout.Shows(SingleView.Front));
        if (!foilOpen) return;

        var surface = controller.Surface;
        bool certified = controller.Inspection?.Geometry.Status == GeometryStatus.Certified;
        double? selectedEta = controller.Selection is Selection.Station station ? station.Eta : null;
        string suffix = (certified ? "" : " · not checked") + (controller.SurfaceBehind ? " · Updating…" : "");

        ThreeDDrawing.IsVisible = surface is null && !ThreeDRenderErrorBand.IsVisible;
        ThreeDNote.Text = controller.SurfaceNote;
        ThreeDNote.IsVisible = controller.SurfaceNote is not null;
        foreach (var (renderer, view) in new[] { (ThreeDRenderer, SingleView.ThreeD), (SideRenderer, SingleView.Side), (FrontRenderer, SingleView.Front) })
        {
            renderer.Surface = surface;
            renderer.Display = controller.DisplayFor(view);
            renderer.SelectedEta = selectedEta;
            renderer.Dimmed = !certified;
            renderer.Camera = CameraFor(view, renderer.Bounds.Size, surface);
        }
        ThreeDRenderer.Camera = ThreeDView.CurrentCamera ?? ThreeDRenderer.Camera;
        ThreeDView.Refresh();
        oneView = layout.Arrangement == ViewArrangement.One;
        if (!oneView) oneViewPicker.Hide();
        foreach (var item in oneViewPicker.Items.OfType<MenuItem>().Where(item => item.Tag is SingleView))
            item.IsChecked = oneView && (SingleView)item.Tag! == layout.Single;
        // A Four-views fallback (no room for four) is not a chosen One view, so it has no layout to go back to.
        backItem.IsVisible = backSeparator.IsVisible = controller.Layout.Arrangement == ViewArrangement.One;
        backItem.Header = "↩ Back to " + LayoutTitle(controller.ArrangementBeforeOne);
        // The plate of the view that Display ▾, zoom and fit act on carries the station underline (the mockup's aria-pressed).
        var target = ViewCommands.Target(controller, null);
        foreach (var (label, view) in Labels())
        {
            string title = view switch
            {
                SingleView.ThreeD => ThreeDTitle(controller),
                SingleView.Side => "Side · from starboard" + suffix,
                SingleView.Front => "Front · looking aft" + suffix,
                _ => "Plan" + (certified ? "" : " · not checked")
            };
            label.Content = PlateText(title);
            label.Flyout = oneView ? oneViewPicker : null;
            label.Classes.Set("target", view == target);
            Avalonia.Automation.AutomationProperties.SetName(label, title + " view label. " +
                (oneView ? "Return or Down Arrow chooses the view to show." : "Double-click or Return shows this view alone."));
        }
        FitLabels();
        RefreshNavbar(controller);
        FitCaption();
    }

    private void RefreshLayerNames()
    {
        var layers = controller?.IsAnalysis == true ? controller.AnalysisView.Layers.Where(l => l.Visible).Select(l => l.Id).ToHashSet() : [];
        Avalonia.Automation.AutomationProperties.SetName(PlanCanvas,
            layers.Contains("plan-gamma") ? "Plan view with Γ loading strips; strip values in the strips table"
            : controller is { CombVisible: true, IsAnalysis: false } ? RailComb.CanvasName : "Plan view");
        Avalonia.Automation.AutomationProperties.SetName(SideElevation,
            layers.Contains("depth-band") ? "Side view with free surface and tip depth; values in the conditions table" : "Side view");
        Avalonia.Automation.AutomationProperties.SetName(FrontElevation,
            layers.Contains("depth-band") ? "Front view with free surface and tip depth; values in the conditions table" : "Front view");
    }

    // The 3D caption sits right of the axis triad at the view's bottom; the navbar floats over the views at the bottom
    // centre. The caption stops short of the navbar or, with too little room beside it, rises above it.
    private const double CaptionNavbarGap = 8, MinimumCaptionWidth = 160;

    private void FitCaption()
    {
        var margin = View3d.CaptionMargin;
        double maxWidth = double.PositiveInfinity;
        if (ThreeDSlot.Bounds.Width > 0 && Navbar.IsVisible && Navbar.Bounds.Width > 0 && Navbar.TranslatePoint(default, ThreeDSlot) is { } bar)
        {
            double left = margin.Left, right = ThreeDSlot.Bounds.Width - margin.Right;
            bool besideSlot = bar.Y >= ThreeDSlot.Bounds.Height || bar.Y + Navbar.Bounds.Height <= 0;
            if (!besideSlot && bar.X < right && bar.X + Navbar.Bounds.Width > left)
            {
                if (bar.X - CaptionNavbarGap - left >= MinimumCaptionWidth) maxWidth = bar.X - CaptionNavbarGap - left;
                else margin = new Thickness(margin.Left, margin.Top, margin.Right, ThreeDSlot.Bounds.Height - bar.Y + CaptionNavbarGap);
            }
        }
        ThreeDCaptionStack.MaxWidth = maxWidth;
        ThreeDCaptionStack.Margin = margin;
    }

    // V3D (§11.1): the 3D title and the cube row (Home and the cube, DR-VIEW-9) share the top of the view. The title keeps
    // the room left of the cube row and trims; below View3d.MinimumCubeWidth the cube hides first and the title takes the
    // row. Every other plate stays inside its view.
    private void FitLabels()
    {
        foreach (var (label, view) in Labels())
        {
            if (label.Parent is not Control slot || slot.Bounds.Width <= 0) continue;
            double inset = label.Margin.Left;
            double right = view == SingleView.ThreeD && ThreeDView.CubeVisible ? View3d.CubeRowReserve + inset : inset;
            label.MaxWidth = Math.Max(label.MinWidth, slot.Bounds.Width - inset - right);
        }
    }

    // ---------------- the navbar (§11.7: v10's Fit and Views ▾, plus Display ▾ and Fit Selection) ----------------
    // Each control is a CommandTable row run through the shell's view-command runner, the path the View menu takes
    // (NativeMenuBuilder → ShellHost.RunCommand); its radio state, enablement and reason come from ViewCommands, as the
    // menu's do. No second implementation of any view verb lives here.

    private const string FitId = "view.fit", FitSelectionId = "view.fit-selection";

    private IEnumerable<(Button Button, string Menu)> NavMenus() =>
        [(NavViewsButton, ViewCommands.ViewsMenu), (NavDisplayButton, ViewCommands.DisplayMenu)];

    private static IEnumerable<MenuItem> NavItems(Button button) => ((MenuFlyout)button.Flyout!).Items.OfType<MenuItem>();

    private void WireNavbar()
    {
        foreach (var (button, menu) in NavMenus())
        {
            var items = ((MenuFlyout)button.Flyout!).Items;
            foreach (var row in CommandTable.Rows.Where(row => row.Menu == menu))
            {
                var item = new MenuItem { Header = row.Title, Tag = row.Id, ToggleType = MenuItemToggleType.Radio, GroupName = menu };
                item.Click += (_, _) => RunViewCommand(row.Id);
                items.Add(item);
            }
        }
        NavFitButton.Click += (_, _) => RunViewCommand(FitId);
        NavFitSelectionButton.Click += (_, _) => RunViewCommand(FitSelectionId);
        NavCadAssistantButton.Click += (_, _) => ToggleCadAssistantBar();
        NavGuidedAssistantButton.Click += (_, _) => ToggleGuidedSidebar();
    }

    // The menu bar's call: the shell runs the row, or reports why it cannot in the strip.
    private void RunViewCommand(string id)
    {
        if (this.FindAncestorOfType<ShellHost>() is { } host) _ = host.RunCommand(id);
    }

    private void RefreshNavbar(WorkbenchController controller)
    {
        foreach (var (button, menu) in NavMenus())
        {
            string? chosen = null;
            foreach (var item in NavItems(button))
            {
                var id = (string)item.Tag!;
                item.IsChecked = ViewCommands.IsChecked(id, controller) == true;
                item.IsEnabled = ViewCommands.CanRun(id, controller);
                if (item.IsChecked) chosen = (string?)item.Header;
            }
            button.Content = $"{menu} ▾ {chosen}";
            Avalonia.Automation.AutomationProperties.SetName(button, $"{menu}: {chosen}");
            ShowReason(button, ViewCommands.DisabledReason((string)NavItems(button).First().Tag!, controller));
        }
        ShowReason(NavFitButton, ViewCommands.DisabledReason(FitId, controller));
        ShowReason(NavFitSelectionButton, ViewCommands.DisabledReason(FitSelectionId, controller));
        bool showCadAssistant = foilOpen && !controller.IsAnalysis;
        NavCadAssistantButton.IsVisible = showCadAssistant;
        NavCadAssistantSeparator.IsVisible = showCadAssistant;
        NavCadAssistantButton.IsEnabled = showCadAssistant;
        NavCadAssistantButton.Classes.Set("active", CadAssistantBar.IsVisible);
        ToolTip.SetTip(NavCadAssistantButton, Assistant.AssistantCopy.CadEntryTitle);
        NavGuidedAssistantButton.IsVisible = showCadAssistant;
        NavGuidedAssistantButton.IsEnabled = showCadAssistant;
        NavGuidedAssistantButton.Classes.Set("active", GuidedSidebar.IsVisible);
        ToolTip.SetTip(NavGuidedAssistantButton, Assistant.GuidedAssistantCopy.SidebarTitle);

        // A control that cannot run is disabled and says why (UI-DEAD-CONTROL); the style shows the tip while disabled.
        static void ShowReason(Button button, string? reason)
        {
            button.IsEnabled = reason is null;
            ToolTip.SetTip(button, reason);
            Avalonia.Automation.AutomationProperties.SetHelpText(button, reason);
        }
    }

    /// <summary>"3D · Iso", "3D · Free · az 212° · el 24°", with "· wireframe" and the view's state suffixes.</summary>
    private string ThreeDTitle(WorkbenchController controller)
    {
        bool certified = controller.Inspection?.Geometry.Status == GeometryStatus.Certified;
        return "3D · " + (ThreeDView.CurrentCamera?.Title ?? "Iso") +
            (controller.DisplayFor(SingleView.ThreeD) == DisplayMode.Wireframe ? " · wireframe" : "") +
            (certified ? "" : " · not checked") + (controller.SurfaceBehind ? " · Updating…" : "");
    }

    // The first mesh fits the named camera to the view's own size; later meshes keep the user's camera.
    private ViewCamera? CameraFor(SingleView view, Size size, SurfaceView? surface)
    {
        if (controller is null) return null;
        var current = view == SingleView.ThreeD ? controller.Camera3d : controller.CameraFor(view);
        if (current is not null || surface is null || size.Width <= 0 || size.Height <= 0) return current;
        // Both halves: the port half is the starboard mesh mirrored in y.
        var minimum = new Point3(surface.MinimumX, -surface.MaximumY, surface.MinimumZ);
        var maximum = new Point3(surface.MaximumX, surface.MaximumY, surface.MaximumZ);
        // DR-VIEW-3: each elevation fits itself (its band, with room for its chips and plates).
        var fitted = view is SingleView.Side or SingleView.Front
            ? ElevationView.Fitted(view, minimum, maximum, size)
            : ViewCamera.Named(NamedCamera.Iso, minimum, maximum, size);
        if (view == SingleView.ThreeD) controller.Camera3d = fitted;
        else controller.SetCameraFor(view, fitted);
        return fitted;
    }

    private void ApplyLayout(ViewLayout layout)
    {
        var grid = ViewArrangementGrid;
        bool four = layout.Arrangement == ViewArrangement.Four;
        bool one = layout.Arrangement == ViewArrangement.One;
        grid.ColumnDefinitions[0].Width = new GridLength(four ? 1 : 2, GridUnitType.Star);
        grid.ColumnDefinitions[1].Width = one ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        grid.RowDefinitions[1].Height = four ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        // One view is a frame with no gutter; a zero-size track would still be charged one.
        grid.ColumnSpacing = one ? 0 : Gutter;
        grid.RowSpacing = four ? Gutter : 0;
        foreach (var (frame, view, row, column) in new (Control, SingleView, int, int)[]
        {
            (PlanFrame, SingleView.Plan, 0, 0), (ThreeDFrame, SingleView.ThreeD, 0, 1),
            (SideFrame, SingleView.Side, 1, 0), (FrontFrame, SingleView.Front, 1, 1)
        })
        {
            frame.IsVisible = layout.Shows(view);
            Grid.SetRow(frame, one ? 0 : row);
            Grid.SetColumn(frame, one ? 0 : column);
        }
    }

    public void ShowAlertBand(string message, bool showAcceptIds = false, bool showResumeRecovery = false)
    {
        AlertBandText.Text = message;
        BandLocateButton.IsVisible = false;
        BandTryAgainButton.IsVisible = false;
        BandOpenAnotherButton.IsVisible = false;
        BandRemoveRecentButton.IsVisible = false;
        AcceptIdsButton.IsVisible = showAcceptIds;
        ResumeRecoveryButton.IsVisible = showResumeRecovery;
        DiscardRecoveryButton.IsVisible = showResumeRecovery;
        DismissAlertBandButton.IsVisible = !showAcceptIds && !showResumeRecovery;
        AlertBand.IsVisible = true;
        if (showAcceptIds) AcceptIdsButton.Focus();
        else if (showResumeRecovery) ResumeRecoveryButton.Focus();
        else DismissAlertBandButton.Focus();
    }

    public void ShowOpenFailure(string fileName, OpenFailure failure, bool fromRecent)
    {
        ShowAlertBand($"“{fileName}” didn't open. {StartView.FailureMessage(failure, fileName)}");
        DismissAlertBandButton.IsVisible = false;
        BandLocateButton.IsVisible = failure is OpenFailure.Missing;
        BandTryAgainButton.IsVisible = failure is OpenFailure.Unreadable or OpenFailure.Changed;
        BandOpenAnotherButton.IsVisible = failure is not OpenFailure.Newer;
        BandRemoveRecentButton.IsVisible = fromRecent && failure is OpenFailure.Missing;
        Dispatcher.UIThread.Post(() =>
        {
            if (BandLocateButton.IsVisible) BandLocateButton.Focus();
            else if (BandTryAgainButton.IsVisible) BandTryAgainButton.Focus();
            else if (BandOpenAnotherButton.IsVisible) BandOpenAnotherButton.Focus();
        }, DispatcherPriority.Input);
    }

    // ---------------- warning toast (DR-STATUS-1; DESIGN.md §4 Toast; docs/reviews/ui-status-bar.md §2.4) ----------------
    // simplify: one toast slot owned by the model area; upgrade to a shell-level toast host only if a second document type
    // needs warnings.

    private readonly DispatcherTimer toastHold = new();
    private bool toastHovered;

    /// <summary>How long a toast stays (motion.toast-hold, 8000 ms); a check sets it short.</summary>
    public TimeSpan ToastHold
    {
        get => toastHold.Interval;
        set => toastHold.Interval = value;
    }

    public bool ToastOpen => WarningToast.IsVisible;

    /// <summary>Where Esc inside the toast returns focus: the element that had focus before focus entered the toast.</summary>
    public IInputElement? ToastReturnFocus { get; set; }

    private void WireToast()
    {
        ToastHold = TimeSpan.FromMilliseconds(Token("ToastHoldMilliseconds", 8000));
        ToastIcon.Data = Avalonia.Media.Geometry.Parse(Shell.StatusStrip.IconWarning);
        toastHold.Tick += (_, _) => CloseToast();
        ToastDismissButton.Click += (_, _) => CloseToast();
        WarningToast.PointerEntered += (_, _) => { toastHovered = true; UpdateToastHold(); };
        WarningToast.PointerExited += (_, _) => { toastHovered = false; UpdateToastHold(); };
        WarningToast.PropertyChanged += (_, change) =>
        {
            if (change.Property == IsKeyboardFocusWithinProperty) UpdateToastHold();
        };
        WarningToast.AddHandler(KeyDownEvent, (_, args) =>
        {
            if (args.Key != Key.Escape) return;
            args.Handled = true;
            CloseToast();
        });
        ModelRoot.SizeChanged += (_, _) => FitToast();
    }

    /// <summary>
    /// Opens the toast, or replaces its text and restarts the hold when one is open (one at a time). It takes no focus:
    /// focus stays in the field or view that made the change.
    /// </summary>
    public void ShowToast(string text)
    {
        if (!WarningToast.IsVisible)
            ToastReturnFocus = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        ToastText.Text = text;
        FitToast();
        WarningToast.IsVisible = true;
        toastHold.Stop();
        UpdateToastHold();
    }

    /// <summary>Closes the toast; with focus inside it, focus returns where it came from.</summary>
    public void CloseToast()
    {
        if (!WarningToast.IsVisible) return;
        bool focusInside = WarningToast.IsKeyboardFocusWithin;
        toastHold.Stop();
        toastHovered = false;
        WarningToast.IsVisible = false;
        if (!focusInside) return;
        if (ToastReturnFocus is Control { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } origin && origin.Focus()) return;
        PlanCanvas.Focus();
    }

    // The hold runs only while the pointer is off the toast and focus is outside it; leaving restarts it in full.
    private void UpdateToastHold()
    {
        bool paused = toastHovered || WarningToast.IsKeyboardFocusWithin;
        if (!WarningToast.IsVisible || paused) toastHold.Stop();
        else if (!toastHold.IsEnabled) toastHold.Start();
    }

    // Width {spacing.toast-w} or the model area less 2 × {spacing.toast-inset}, whichever is smaller.
    private void FitToast()
    {
        double room = ModelRoot.Bounds.Width > 0
            ? ModelRoot.Bounds.Width - WarningToast.Margin.Left - WarningToast.Margin.Right : double.PositiveInfinity;
        WarningToast.Width = Math.Max(0, Math.Min(Token("ToastWidth", 420), room));
    }

    /// <summary>DN-5: the toast's prop type scales with Text size, as the strip's does.</summary>
    public void ApplyTextScale(double scale)
    {
        foreach (var key in new[] { "PropFontSize", "PropLineHeight" })
            WarningToast.Resources[key] = Token(key, 0) * scale;
    }

    private static double Token(string key, double fallback) =>
        Application.Current?.TryFindResource(key, out var value) == true && value is double number ? number : fallback;

    private async Task HandleCadAssistantSubmitAsync(string prompt)
    {
        if (controller is null || controller.Inspection is null) return;

        async Task<(CfdWorkbench.Analysis.Assistant.AssistantPreviewResult Preview, CfdWorkbench.Core.Assistant.AssistantValidationInput? ValidationInput)> PrepareForCurrentRevisionAsync()
        {
            if (controller is null || controller.Inspection is null)
            {
                return (new CfdWorkbench.Analysis.Assistant.AssistantPreviewResult(
                    Allowed: false,
                    BlockKind: CfdWorkbench.Analysis.Assistant.AssistantGateBlockKind.SettingsError,
                    BlockCode: "DOC-CLOSED",
                    Message: "Open or seed a foil first.",
                    Prepared: null,
                    Eligibility: null,
                    DailyUsedUtc: 0,
                    DailyCap: 0), null);
            }
            string? currentAcceptedId = controller.Inspection.Authored.Binding.AcceptedId;
            var context = new CfdWorkbench.Core.Assistant.AssistantValidationInput(
                CfdWorkbench.Core.Assistant.AssistantArea.Cad,
                CfdWorkbench.Core.Assistant.AssistantProposalKind.GeometryEdit,
                CurrentAcceptedId: currentAcceptedId);
            var prep = await controller.Assistant.PreparePreviewAsync(
                new CfdWorkbench.Analysis.Assistant.AssistantPreviewRequest(
                    CfdWorkbench.Core.Assistant.AssistantArea.Cad,
                    CfdWorkbench.Core.Assistant.AssistantProposalKind.GeometryEdit,
                    "Propose typed geometry edits on the current accepted revision. Never emit raw coordinates or meshes.",
                    prompt,
                    ValidationContext: context));
            if (!prep.Allowed || prep.Prepared is null)
                return (prep, null);
            return (prep, context with { ProposalId = prep.Prepared.RequestId });
        }

        var (preview, valInput) = await PrepareForCurrentRevisionAsync();
        if (!preview.Allowed || preview.Prepared is null || valInput is null)
        {
            CadAssistantBar.ShowFeedback(preview.Message ?? Assistant.AssistantCopy.NoKeyNotice);
            return;
        }

        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            var dlg = new Assistant.AssistantConsentPreviewDialog(
                controller.Assistant,
                preview.Prepared,
                valInput,
                currentAcceptedIdProvider: () => controller.Inspection?.Authored.Binding.AcceptedId,
                onRefreshOverCurrentRevision: async () =>
                {
                    var (nextPreview, nextValInput) = await PrepareForCurrentRevisionAsync();
                    if (!nextPreview.Allowed || nextPreview.Prepared is null || nextValInput is null)
                    {
                        CadAssistantBar.ShowFeedback(nextPreview.Message ?? Assistant.AssistantCopy.NoKeyNotice);
                        return null;
                    }
                    return (nextPreview.Prepared, nextValInput);
                })
            {
                RequestedThemeVariant = owner.ActualThemeVariant
            };
            await dlg.ShowDialog(owner);
            if (dlg.EditPromptRequested)
            {
                CadAssistantBar.FocusPrompt();
                return;
            }
            if (dlg.Accepted && dlg.ExecutionResult?.Validation?.GeometryEdit is { } edit)
            {
                var commit = await controller.ApplyAssistantGeometryEditAsync(edit);
                CadAssistantBar.ShowFeedback(commit is CommitOutcome.Committed c
                    ? c.Report
                    : (commit as CommitOutcome.Refused)?.Copy ?? "Geometry edit not applied.");
            }
        }
    }

    public void HideAlertBand()
    {
        AlertBand.IsVisible = false;
    }

    private void WireGuidedSidebarHandlers()
    {
        if (guidedSidebarWired) return;
        guidedSidebarWired = true;
        GuidedSidebar.ConfigureKeyRequested += OnGuidedConfigureKeyRequested;
        GuidedSidebar.CollapseRequested += OnGuidedCollapseRequested;
        GuidedSidebar.TooltipsToggled += OnGuidedTooltipsToggled;
        GuidedSidebar.AskSubmitted += OnGuidedAskSubmitted;
        GuidedSidebar.EditPromptSubmitted += OnGuidedEditPromptSubmitted;
        GuidedSidebar.StarterEditRequested += OnGuidedStarterEditRequested;
        GuidedSidebar.HoldPolicyChanged += OnGuidedHoldPolicyChanged;
        GuidedSidebar.ApplyPreviewRequested += OnGuidedApplyPreviewRequested;
        GuidedSidebar.InspectPayloadRequested += OnGuidedInspectPayloadRequested;
        GuidedSidebar.DiscardPreviewRequested += OnGuidedDiscardPreviewRequested;
        GuidedSidebar.RefreshDriftRequested += OnGuidedRefreshDriftRequested;
        GuidedSidebar.FeasibleRepairRequested += OnGuidedFeasibleRepairRequested;
        GuidedSidebar.UndoLastAiEditRequested += OnGuidedUndoLastAiEditRequested;
        GuidedSidebar.OpenNotebookRequested += OnGuidedOpenNotebookRequested;
        GuidedSidebar.OpenControlRequested += OnGuidedOpenControlRequested;
    }

    private void UnwireGuidedSidebarHandlers()
    {
        if (!guidedSidebarWired) return;
        guidedSidebarWired = false;
        GuidedSidebar.ConfigureKeyRequested -= OnGuidedConfigureKeyRequested;
        GuidedSidebar.CollapseRequested -= OnGuidedCollapseRequested;
        GuidedSidebar.TooltipsToggled -= OnGuidedTooltipsToggled;
        GuidedSidebar.AskSubmitted -= OnGuidedAskSubmitted;
        GuidedSidebar.EditPromptSubmitted -= OnGuidedEditPromptSubmitted;
        GuidedSidebar.StarterEditRequested -= OnGuidedStarterEditRequested;
        GuidedSidebar.HoldPolicyChanged -= OnGuidedHoldPolicyChanged;
        GuidedSidebar.ApplyPreviewRequested -= OnGuidedApplyPreviewRequested;
        GuidedSidebar.InspectPayloadRequested -= OnGuidedInspectPayloadRequested;
        GuidedSidebar.DiscardPreviewRequested -= OnGuidedDiscardPreviewRequested;
        GuidedSidebar.RefreshDriftRequested -= OnGuidedRefreshDriftRequested;
        GuidedSidebar.FeasibleRepairRequested -= OnGuidedFeasibleRepairRequested;
        GuidedSidebar.UndoLastAiEditRequested -= OnGuidedUndoLastAiEditRequested;
        GuidedSidebar.OpenNotebookRequested -= OnGuidedOpenNotebookRequested;
        GuidedSidebar.OpenControlRequested -= OnGuidedOpenControlRequested;
    }

    private void OnGuidedConfigureKeyRequested() => ConfigureKeyRequested?.Invoke();
    private void OnGuidedCollapseRequested() => ToggleGuidedSidebar(open: false);
    private void OnGuidedTooltipsToggled(bool enabled)
    {
        if (!enabled && GuidedSidebar.ActivePreview is null)
            GuidedOverlayLegend.IsVisible = false;
    }

    private void OnGuidedAskSubmitted(string question) => _ = HandleGuidedAskAsync(question);
    private void OnGuidedEditPromptSubmitted(string prompt) => _ = HandleGuidedEditAsync(prompt);

    private void OnGuidedOpenControlRequested(string targetControlId)
    {
        if (controller is null) return;
        if (targetControlId.StartsWith("Analysis.", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(targetControlId, "rail:analysis", StringComparison.OrdinalIgnoreCase))
        {
            if (!controller.IsAnalysis) controller.ToggleAnalysis();
        }
        else if (targetControlId.StartsWith("Experiment.", StringComparison.OrdinalIgnoreCase) ||
                 targetControlId.StartsWith("Sweeps.", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(targetControlId, "rail:experiment", StringComparison.OrdinalIgnoreCase))
        {
            controller.EnterSweeps();
        }
        else if (targetControlId.StartsWith("Export.", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(targetControlId, "rail:export", StringComparison.OrdinalIgnoreCase))
        {
            RunViewCommand("file.export");
        }
        else
        {
            ShowToast($"Control location: {targetControlId}");
        }
    }

    private void OnGuidedStarterEditRequested(string starterId)
    {
        if (controller is null || controller.Inspection is null) return;
        lastGuidedStarterId = starterId;
        lastGuidedPreparedCall = null;
        var snap = controller.ActiveSession.Snapshot();
        var plan = CfdWorkbench.Core.Assistant.GuidedAssistantCompiler.BuildStarterPlan(starterId, snap.AcceptedId);
        lastGuidedDraft = plan;
        var guidedSvc = new CfdWorkbench.Analysis.Assistant.GuidedAssistantService(controller.Assistant.Service);
        bool runPhysics = string.Equals(starterId, "earlier-takeoff", StringComparison.OrdinalIgnoreCase);
        var preview = guidedSvc.CompileOfflineStarterPreview(
            starterId, snap.Source, snap.AcceptedId, snap.AcceptedId, computeLocalPhysicsPreview: runPhysics);
        ShowGuidedOverlayForPreview(preview, snap.AcceptedId);
        GuidedSidebar.ShowCadEditPreview(preview);
    }

    private void OnGuidedHoldPolicyChanged(CfdWorkbench.Core.Assistant.ArHoldPolicy policy)
    {
        if (controller is null || controller.Inspection is null || lastGuidedDraft is null) return;
        var snap = controller.ActiveSession.Snapshot();
        var preview = CfdWorkbench.Core.Assistant.GuidedAssistantCompiler.CompilePreview(
            snap.Source, lastGuidedDraft.BaseAcceptedId, snap.AcceptedId, lastGuidedDraft, policy);
        ShowGuidedOverlayForPreview(preview, snap.AcceptedId);
        GuidedSidebar.ShowCadEditPreview(preview);
    }

    private void OnGuidedApplyPreviewRequested(CfdWorkbench.Core.Assistant.CadEditPreview preview) =>
        _ = HandleGuidedApplyAsync(preview);

    internal Assistant.AssistantConsentPreviewDialog? BuildGuidedPayloadInspectorDialog(
        CfdWorkbench.Core.Assistant.CadEditPreview preview)
    {
        if (controller is null || controller.Inspection is null) return null;
        var prepared = lastGuidedPreparedCall;
        if (prepared is null)
        {
            var snap = controller.ActiveSession.Snapshot();
            var ctx = CfdWorkbench.Core.Assistant.GuidedNextActionEngine.InspectContext(
                snap.Source, snap.AcceptedId, snap.SurfaceHash);
            string sharedContext = CfdWorkbench.Analysis.Assistant.GuidedAssistantService.BuildWingSharedContext(ctx, null);
            var valInput = new CfdWorkbench.Core.Assistant.AssistantValidationInput(
                CfdWorkbench.Core.Assistant.AssistantArea.Cad,
                CfdWorkbench.Core.Assistant.AssistantProposalKind.GeometryEdit,
                CurrentAcceptedId: snap.AcceptedId,
                SharedContextText: sharedContext);
            string promptText = string.IsNullOrWhiteSpace(lastGuidedStarterId)
                ? "Conversational CAD edit preview"
                : $"Starter edit: {lastGuidedStarterId}";
            var req = new CfdWorkbench.Analysis.Assistant.AssistantPreviewRequest(
                CfdWorkbench.Core.Assistant.AssistantArea.Cad,
                CfdWorkbench.Core.Assistant.AssistantProposalKind.GeometryEdit,
                CfdWorkbench.Analysis.Assistant.GuidedAssistantService.CadEditSystemPrompt,
                promptText,
                Excerpts: [new CfdWorkbench.Core.Assistant.UntrustedExcerpt("wing-context", "wing:1", sharedContext)],
                KnowledgeQuery: promptText,
                ValidationContext: valInput);
            prepared = controller.Assistant.Service.BuildOfflinePreview(req, controller.Assistant.CurrentSettings);
            lastGuidedPreparedCall = prepared;
        }
        return Assistant.AssistantConsentPreviewDialog.CreateReadOnlyInspector(prepared);
    }

    private async void OnGuidedInspectPayloadRequested(CfdWorkbench.Core.Assistant.CadEditPreview preview)
    {
        var dlg = BuildGuidedPayloadInspectorDialog(preview);
        if (dlg is null) return;
        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            dlg.RequestedThemeVariant = owner.ActualThemeVariant;
            await dlg.ShowDialog(owner);
        }
    }

    private void OnGuidedDiscardPreviewRequested()
    {
        lastGuidedDraft = null;
        lastGuidedPreparedCall = null;
        GuidedOverlayLegend.IsVisible = false;
    }

    private void OnGuidedRefreshDriftRequested()
    {
        if (controller is null || controller.Inspection is null) return;
        var snap = controller.ActiveSession.Snapshot();
        if (lastGuidedDraft is not null)
        {
            lastGuidedDraft = lastGuidedDraft with { BaseAcceptedId = snap.AcceptedId, BaseDriftDetected = false, AcceptAllowed = true };
            var preview = CfdWorkbench.Core.Assistant.GuidedAssistantCompiler.CompilePreview(
                snap.Source, snap.AcceptedId, snap.AcceptedId, lastGuidedDraft);
            ShowGuidedOverlayForPreview(preview, snap.AcceptedId);
            GuidedSidebar.ShowCadEditPreview(preview);
        }
        else if (lastGuidedStarterId is not null)
        {
            OnGuidedStarterEditRequested(lastGuidedStarterId);
        }
    }

    private void OnGuidedFeasibleRepairRequested(CfdWorkbench.Core.Assistant.GeometryEditDraftSpec repair)
    {
        if (controller is null || controller.Inspection is null) return;
        var snap = controller.ActiveSession.Snapshot();
        lastGuidedDraft = repair;
        var preview = CfdWorkbench.Core.Assistant.GuidedAssistantCompiler.CompilePreview(
            snap.Source, repair.BaseAcceptedId, snap.AcceptedId, repair);
        ShowGuidedOverlayForPreview(preview, snap.AcceptedId);
        GuidedSidebar.ShowCadEditPreview(preview);
    }

    private void OnGuidedUndoLastAiEditRequested()
    {
        controller?.Undo();
        GuidedOverlayLegend.IsVisible = false;
        RefreshAssistantStatus();
    }

    private void OnGuidedOpenNotebookRequested()
    {
        controller?.EnterNotebook();
    }

    private void ShowGuidedOverlayForPreview(CfdWorkbench.Core.Assistant.CadEditPreview preview, string acceptedId)
    {
        if (preview.Succeeded)
        {
            GuidedOverlayLegend.Text = Assistant.GuidedAssistantCopy.CanvasOverlayLegend(acceptedId);
            GuidedOverlayLegend.IsVisible = true;
        }
        else
        {
            GuidedOverlayLegend.IsVisible = false;
        }
    }

    private async Task HandleGuidedApplyAsync(CfdWorkbench.Core.Assistant.CadEditPreview preview)
    {
        if (controller is null || controller.Inspection is null) return;
        string prevId = controller.Inspection.Authored.Binding.AcceptedId ?? "";
        var outcome = await controller.ApplyGuidedEditPreviewAsync(preview);
        if (outcome is CommitOutcome.Committed committed)
        {
            GuidedOverlayLegend.IsVisible = false;
            lastGuidedDraft = null;
            GuidedSidebar.ShowAppliedStatus(committed.AcceptedId, prevId);
            RefreshAssistantStatus();
        }
        else if (outcome is CommitOutcome.Refused refused)
        {
            ShowToast(refused.Copy);
        }
    }

    internal async Task<Assistant.AssistantConsentPreviewDialog?> PrepareGuidedEditConsentDialogAsync(string prompt)
    {
        if (controller is null || controller.Inspection is null) return null;

        async Task<(CfdWorkbench.Analysis.Assistant.AssistantPreviewResult Preview, CfdWorkbench.Core.Assistant.AssistantValidationInput? ValidationInput)> PrepareGuidedForCurrentRevisionAsync()
        {
            if (controller is null || controller.Inspection is null)
            {
                return (new CfdWorkbench.Analysis.Assistant.AssistantPreviewResult(
                    Allowed: false,
                    BlockKind: CfdWorkbench.Analysis.Assistant.AssistantGateBlockKind.SettingsError,
                    BlockCode: "DOC-CLOSED",
                    Message: "Open or seed a foil first.",
                    Prepared: null,
                    Eligibility: null,
                    DailyUsedUtc: 0,
                    DailyCap: 0), null);
            }

            var snap = controller.ActiveSession.Snapshot();
            var ctx = CfdWorkbench.Core.Assistant.GuidedNextActionEngine.InspectContext(
                snap.Source, snap.AcceptedId, snap.SurfaceHash);
            var guidedSvc = new CfdWorkbench.Analysis.Assistant.GuidedAssistantService(controller.Assistant.Service);
            var prep = await guidedSvc.PrepareCadEditAsync(prompt, ctx);
            if (!prep.Allowed || prep.Prepared is null)
                return (prep, null);

            lastGuidedPreparedCall = prep.Prepared;
            string sharedContext = CfdWorkbench.Analysis.Assistant.GuidedAssistantService.BuildWingSharedContext(ctx, null);
            var valInput = new CfdWorkbench.Core.Assistant.AssistantValidationInput(
                CfdWorkbench.Core.Assistant.AssistantArea.Cad,
                CfdWorkbench.Core.Assistant.AssistantProposalKind.GeometryEdit,
                ProposalId: prep.Prepared.RequestId,
                CurrentAcceptedId: snap.AcceptedId,
                SharedContextText: sharedContext);
            return (prep, valInput);
        }

        var (preview, valInput) = await PrepareGuidedForCurrentRevisionAsync();
        if (!preview.Allowed || preview.Prepared is null || valInput is null)
        {
            GuidedSidebar.ShowEditRefusal(preview.Message ?? Assistant.AssistantCopy.NoKeyNotice, preview.BlockCode);
            return null;
        }

        return new Assistant.AssistantConsentPreviewDialog(
            controller.Assistant,
            preview.Prepared,
            valInput,
            currentAcceptedIdProvider: () => controller.Inspection?.Authored.Binding.AcceptedId,
            onRefreshOverCurrentRevision: async () =>
            {
                var (nextPreview, nextValInput) = await PrepareGuidedForCurrentRevisionAsync();
                if (!nextPreview.Allowed || nextPreview.Prepared is null || nextValInput is null)
                {
                    GuidedSidebar.ShowEditRefusal(nextPreview.Message ?? Assistant.AssistantCopy.NoKeyNotice, nextPreview.BlockCode);
                    return null;
                }
                return (nextPreview.Prepared, nextValInput);
            });
    }

    internal CfdWorkbench.Core.Assistant.CadEditPreview? ApplyGuidedConsentExecutionResult(
        CfdWorkbench.Analysis.Assistant.AssistantExecutionResult? execResult)
    {
        if (controller is null || controller.Inspection is null) return null;
        if (execResult?.Validation is not { } val)
            return null;

        if (val.Verdict != CfdWorkbench.Core.SolverSetup.AssistantVerdict.Shown || val.GeometryEdit is not { } draftSpec)
        {
            GuidedSidebar.ShowEditRefusal(
                val.Message ?? execResult.ErrorMessage ?? "Geometry edit proposal was refused.",
                val.Reason ?? execResult.ErrorCode);
            return null;
        }

        var latestSnap = controller.ActiveSession.Snapshot();
        lastGuidedDraft = draftSpec;
        lastGuidedStarterId = null;
        var preview = CfdWorkbench.Core.Assistant.GuidedAssistantCompiler.CompilePreview(
            latestSnap.Source, draftSpec.BaseAcceptedId, latestSnap.AcceptedId, draftSpec);
        if (preview.Succeeded && preview.CandidateSourceBytes is not null &&
            draftSpec.Operations.Any(o => o.Kind == CfdWorkbench.Core.Assistant.GeometryEditOpKind.TuneSectionProfile))
        {
            var guidedSvc = new CfdWorkbench.Analysis.Assistant.GuidedAssistantService(controller.Assistant.Service);
            var physics = guidedSvc.ComputeLocalPhysicsPreview(latestSnap.Source, preview.CandidateSourceBytes);
            var mergedDisclosures = preview.Disclosures.Concat(physics.Disclosures).Distinct(StringComparer.Ordinal).ToArray();
            preview = preview with { PhysicsPreview = physics, Disclosures = mergedDisclosures };
        }

        ShowGuidedOverlayForPreview(preview, latestSnap.AcceptedId);
        GuidedSidebar.ShowCadEditPreview(preview);
        return preview;
    }

    private async Task HandleGuidedEditAsync(string prompt)
    {
        var dlg = await PrepareGuidedEditConsentDialogAsync(prompt);
        if (dlg is null) return;

        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            dlg.RequestedThemeVariant = owner.ActualThemeVariant;
            await dlg.ShowDialog(owner);
            if (dlg.EditPromptRequested)
            {
                GuidedSidebar.FocusEditPrompt();
                return;
            }
            if (dlg.Accepted)
                ApplyGuidedConsentExecutionResult(dlg.ExecutionResult);
        }
    }

    private async Task HandleGuidedAskAsync(string question)
    {
        if (controller is null || controller.Inspection is null) return;
        var snap = controller.ActiveSession.Snapshot();
        var ctx = CfdWorkbench.Core.Assistant.GuidedNextActionEngine.InspectContext(snap.Source, snap.AcceptedId, snap.SurfaceHash);
        var guidedSvc = new CfdWorkbench.Analysis.Assistant.GuidedAssistantService(controller.Assistant.Service);
        var prep = await guidedSvc.PrepareContextualQaAsync(question, ctx, null);
        if (!prep.Allowed || prep.Prepared is null)
        {
            GuidedSidebar.ShowQaResult(null, withheld: true, withheldReason: prep.Message ?? Assistant.AssistantCopy.NoKeyNotice);
            return;
        }

        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            string sharedContext = CfdWorkbench.Analysis.Assistant.GuidedAssistantService.BuildWingSharedContext(ctx, null);
            var valInput = new CfdWorkbench.Core.Assistant.AssistantValidationInput(
                CfdWorkbench.Core.Assistant.AssistantArea.Cad,
                CfdWorkbench.Core.Assistant.AssistantProposalKind.ContextualQa,
                CurrentAcceptedId: snap.AcceptedId,
                SharedContextText: sharedContext,
                FallbackText: Assistant.GuidedAssistantCopy.WithheldNotice);

            var dlg = new Assistant.AssistantConsentPreviewDialog(controller.Assistant, prep.Prepared, valInput)
            {
                RequestedThemeVariant = owner.ActualThemeVariant
            };
            await dlg.ShowDialog(owner);
            if (dlg.ExecutionResult?.Validation is { } val)
            {
                bool withheld = val.Verdict != CfdWorkbench.Core.SolverSetup.AssistantVerdict.Shown;
                GuidedSidebar.ShowQaResult(val.ContextualQa, withheld, withheld ? val.Reason : null);
            }
        }
    }
}

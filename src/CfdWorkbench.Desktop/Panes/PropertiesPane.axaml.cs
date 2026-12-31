using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Core;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop.Panes;

/// <summary>
/// The field nudge (DR-UID-2) ships disabled until its VoiceOver trace passes and its caret chords are ruled (B7).
/// It stays off on Windows until a Narrator/UIA pass exists (B8), whatever <see cref="Enabled"/> says.
/// </summary>
public static class PropertiesFieldNudge
{
    public static bool Enabled { get; set; }
    public static bool OnWindows { get; set; } = OperatingSystem.IsWindows();
    public static bool Active => Enabled && !OnWindows;
}

/// <summary>
/// The Properties pane as a property sheet in structure B, Premiere Pro Effect Controls (DR-CELL-1;
/// docs/reviews/ui-property-grid-cells.md §5). It renders <see cref="PropertiesModel"/> generically: a selection identity,
/// twirl groups and label | value | unit rows, with the Wing pinned at the foot (DR-UID-5). Editors persist per row key so a
/// re-render never moves focus (UI-C).
/// </summary>
public partial class PropertiesPane : UserControl
{
    private const double WingShare = 0.55;     // DR-UID-5: the Wing keeps at most 55 % of the pane's height
    private bool analysisLayout;   // A3a: in Analysis the Wing is read-only context and follows the groups inside one scroll (the mockup's dock)
    private const double StackedFrom = 1.5;    // DN-5: at 150 % text and above the value drops under its label

    /// <summary>The size tokens one Text size multiplier scales (DN-5; DESIGN.md typography.prop-text-scale).</summary>
    public static readonly IReadOnlyList<string> ScaledTokens =
    [
        "PropFontSize", "PropLineHeight", "PropNoteSize", "PropNoteLineHeight", "PropTitleSize", "PropTitleLineHeight",
        "PropHeadHeight", "PropRowReadOnlyHeight", "PropRowInputHeight", "PropEditBoxHeight", "PropValueMinWidth", "PropUnitWidth"
    ];

    private const string ChevronClosed = "M3,1 L7,5 L3,9";
    private const string ChevronOpen = "M1,3 L5,7 L9,3";
    private const string DisclosureClosed = "M0,0 L3,2.5 L0,5 Z";   // the definitions link's ▸ / ▾
    private const string DisclosureOpen = "M0,0 L5,0 L2.5,3 Z";
    private const string IconError = "M5.5,0.5 A5,5 0 1 1 5.49,0.5 Z M3.5,3.5 L7.5,7.5 M7.5,3.5 L3.5,7.5";
    private const string IconWarning = "M5.5,0.75 L10.5,10 L0.5,10 Z M5.5,4 L5.5,7 M5.5,8.25 L5.5,8.75";
    private const string IconInfo = "M5.5,0.5 A5,5 0 1 1 5.49,0.5 Z M5.5,5 L5.5,8 M5.5,3 L5.5,3.5";
    private const string IconReport = "M1.5,6 L4.5,9 L9.5,2.5";
    private const string LockGlyph = "M3,5 L3,3.5 A2,2 0 0 1 7,3.5 L7,5 M2,5 L8,5 L8,9.5 L2,9.5 Z";

    private readonly Dictionary<string, TextBox> pooledInputs;
    private readonly Dictionary<string, RowView> rows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextBlock> subheads = new(StringComparer.Ordinal);
    private readonly Dictionary<string, GroupView> groupViews = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SectionView> sectionViews = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<TextBlock>> noteViews = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> collapsed = new(StringComparer.Ordinal) { ["rail"] = true, ["ana-conditions"] = true };
    private readonly Dictionary<TextBox, RowView> inputOwners = [];
    private readonly Dictionary<TextBox, string> shown = [];
    private readonly Dictionary<TextBox, (EditCue Cue, Border Ring)> cues = [];
    private readonly Dictionary<string, RowMessage> messages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Text, string Error)> errors = new(StringComparer.Ordinal);
    // Ruling 96: the legal value a refused typed chord offers as "Use <value>". Applied only by a click, never by the refusal.
    private readonly Dictionary<string, string> useValues = new(StringComparer.Ordinal);
    // Ruling 111 (9): the value row's Set to / Move by mode resets to the row default when the selection changes and stays while it is kept.
    private GroupValueMode groupMode = GroupValueMode.SetTo;
    private readonly EnumField typeField;
    private readonly EnumField kindField;
    // The section mode's third enum (Station t/c, §11.4) and Wave 13A Tip pickers, pooled by row key so focus survives a re-render.
    private readonly ComboBox intentControl = new() { Name = "StationTcControl" };
    private readonly EnumField intentField;
    private readonly Dictionary<string, EnumField> enumFields;

    private WorkbenchController? boundController;
    private string selectionKey = "";
    private int holds;
    private bool bindPending;
    private bool rendering;
    private bool syncingChoice;
    private bool resumingRecovery;
    private double textScale = 1;
    private NudgeRun? run;
    private string? copyTarget;
    private PropertiesModel? shownModel;
    private string? lastAvailability;
    private readonly HashSet<Control> pendingControls = [];
    private readonly Dictionary<(string Text, FontFamily Family, FontStyle Style, FontWeight Weight, double Size), double> longestWordCache = [];

    /// <summary>The most recent in-flight asynchronous commit task, or a completed task (F-21).</summary>
    public Task Pending { get; private set; } = Task.CompletedTask;

    private void TrackPending(Task task) => Pending = task;

    public PropertiesPane()
    {
        InitializeComponent();
        CadHelp.AddScrollTips(this);
        WingHelp.Children.Add(CadHelp.Explain("cad.aspect-ratio"));
        foreach (var (label, topic) in new[]
        {
            ("Wingspan", "cad.span"), ("Planform area", "cad.projected-area"), ("Taper", "cad.taper-ratio"),
            ("Sweep", "cad.quarter-chord-sweep"), ("Elevation", "cad.anhedral-dihedral"),
            ("Twist", "cad.washout-twist"), ("Thickness", "section.thickness-ratio")
        })
        {
            var group = new DockPanel();
            group.Children.Add(new TextBlock { Text = label, Classes = { "prop-label" }, VerticalAlignment = VerticalAlignment.Center });
            CadHelp.AddToHeader(group, topic);
            EstimateHelp.Children.Add(group);
        }
        var tipLeRadiusInput = new TextBox { Name = "TipLeRadiusInput" };
        var tipTeRadiusInput = new TextBox { Name = "TipTeRadiusInput" };
        var tipCapRatioInput = new TextBox { Name = "TipCapRatioInput" };
        var tipLeCornerInput = new TextBox { Name = "TipLeCornerInput" };
        var tipTeCornerInput = new TextBox { Name = "TipTeCornerInput" };
        var tipCornerChordInput = new TextBox { Name = "TipCornerChordInput" };
        foreach (var extraBox in new[] { tipLeRadiusInput, tipTeRadiusInput, tipCapRatioInput, tipLeCornerInput, tipTeCornerInput, tipCornerChordInput })
        {
            extraBox.Classes.Add("prop-b");
            FieldPool.Children.Add(extraBox);
        }
        pooledInputs = new Dictionary<string, TextBox>(StringComparer.Ordinal)
        {
            ["w:span"] = SpanInput,
            ["w:root"] = RootChordInput,
            ["w:tip"] = TipChordInput,
            ["p:from"] = PointSpanInput,
            ["p:aft"] = PointAftInput,
            ["h:angle"] = HandleAngleInput,
            ["h:length"] = HandleLengthInput,
            ["tip:le-radius"] = tipLeRadiusInput,
            ["tip:te-radius"] = tipTeRadiusInput,
            ["tip:cap-ratio"] = tipCapRatioInput,
            ["tip:le-corner"] = tipLeCornerInput,
            ["tip:corner-chord"] = tipCornerChordInput,
            ["tip:te-corner"] = tipTeCornerInput
        };
        foreach (var box in pooledInputs.Values)
        {
            box.IsEnabled = false;
            WireCue(box);
        }
        typeField = new EnumField(TypeControl, "p:type|Choice", "Type");
        kindField = new EnumField(KindControl, "t:kind|KindList", "Tangent kind");
        intentField = new EnumField(intentControl, "sec:intent|Choice", "Station t/c");
        intentControl.Classes.Add("prop-b");
        FieldPool.Children.Add(intentControl);

        var tipLeTangentControl = new ComboBox { Name = "TipLeTangentControl" };
        var tipTeTangentControl = new ComboBox { Name = "TipTeTangentControl" };
        var tipCapControl = new ComboBox { Name = "TipCapControl" };
        var tipCornerShapeControl = new ComboBox { Name = "TipCornerShapeControl" };
        foreach (var extraCombo in new[] { tipLeTangentControl, tipTeTangentControl, tipCapControl, tipCornerShapeControl })
        {
            extraCombo.Classes.Add("prop-b");
            FieldPool.Children.Add(extraCombo);
        }
        enumFields = new Dictionary<string, EnumField>(StringComparer.Ordinal)
        {
            ["p:type"] = typeField,
            ["t:kind"] = kindField,
            ["sec:intent"] = intentField,
            ["tip:le-tangent"] = new EnumField(tipLeTangentControl, "tip:le-tangent|Choice", TipCopy.LeTangentLabel),
            ["tip:te-tangent"] = new EnumField(tipTeTangentControl, "tip:te-tangent|Choice", TipCopy.TeTangentLabel),
            ["tip:cap"] = new EnumField(tipCapControl, "tip:cap|Choice", TipCopy.CapLabel),
            ["tip:corner-shape"] = new EnumField(tipCornerShapeControl, "tip:corner-shape|Choice", TipCopy.CornerShapeLabel)
        };

        TryAgainButton.Click += (_, _) =>
        {
            ErrorPanel.IsVisible = false;
            if (boundController != null) Bind(boundController);
        };
        HowMeasuredButton.Click += (_, _) =>
        {
            // PG-31: a disclosure whose checked state is its expanded state.
            EstimateHelp.IsVisible = HowMeasuredBody.IsVisible = !HowMeasuredBody.IsVisible;
            HowMeasuredButton.IsChecked = HowMeasuredBody.IsVisible;
            HowMeasuredChevron.Data = Shape(HowMeasuredBody.IsVisible ? DisclosureOpen : DisclosureClosed);
        };
        RecoveryApplyButton.Click += (_, _) => TrackPending(ApplyRecoveryAsync());
        RecoveryDiscardButton.Click += (_, _) => boundController?.DiscardRecovery();
        IdentityCrumbLink.Click += (_, _) => GoToCrumb();

        foreach (var field in enumFields.Values)
        {
            var box = field.Box;
            box.SelectionChanged += (_, _) => OnEnumSelectionChanged(field);
            box.DropDownClosed += (_, _) => OnEnumDropDownClosed(field);
            box.AddHandler(KeyDownEvent, (_, e) => OnEnumKeyDown(field, e), RoutingStrategies.Tunnel);
            box.LostFocus += (_, _) => DropPending(field);
            box.TemplateApplied += (_, e) => FitEnumTemplate(e.NameScope);
        }

        AddHandler(KeyDownEvent, OnPaneKeyDown, RoutingStrategies.Bubble);
        AddHandler(KeyDownEvent, OnShiftTabFromFirstValue, RoutingStrategies.Tunnel);
        // PG-25: a row the pointer chose is the Copy target only until focus moves.
        AddHandler(GotFocusEvent, (_, _) => copyTarget = null, RoutingStrategies.Bubble, handledEventsToo: true);
        SizeChanged += (_, _) => FitToPane();
    }

    /// <summary>
    /// Every report the pane makes for the status strip (DR-STATUS-1): type, kind, nudge value, echoes, the chord fit
    /// warning, the angle-run stop, a dropped pending value, "Selected …" and estimate availability. A field error is not
    /// reported: it stays under its field, where its assertive message line speaks it.
    /// </summary>
    public event Action<StatusReport>? Reported;

    /// <summary>The Station group's "Edit section…" link (COPY-172, CAD-20): the shell opens the section editor.</summary>
    public event Action? EditSectionRequested;

    /// <summary>The selected curve group's Rebuild link opens its measured preview.</summary>
    public event Action<string>? RebuildRequested;

    /// <summary>A section step the pane asks the shell to apply (Station t/c; the shell reports it or its refusal).</summary>
    public event Func<SectionStep, Task>? SectionStepRequested;

    /// <summary>Where the Copy command writes; null writes to the window's clipboard.</summary>
    public Func<string, Task>? ClipboardWriter { get; set; }

    /// <summary>The Text size multiplier the pane is drawn at (DN-5): 1, 1.25, 1.5 or 2.</summary>
    public double TextScale => textScale;

    /// <summary>The model the pane last drew (the rendered checks read its rows).</summary>
    public PropertiesModel? ShownModel => shownModel;

    public void FocusTypeValue() => PointSpanInput.Focus();

    // DR-NAV-1: the pane's first value is where Tab from a selected Plan point lands (Type for a point), and the one value
    // Shift+Tab leaves to go back to that point.
    private Control? FirstValue() => this.GetVisualDescendants().OfType<InputElement>()
        .FirstOrDefault(item => item is TextBox or ComboBox && item.Focusable && item.IsEffectivelyVisible && item.IsEffectivelyEnabled) as Control;

    /// <summary>DR-NAV-1: focuses the pane's first value, as Tab from a selected Plan point does.</summary>
    public bool FocusFirstValue() => (GroupValueBox() ?? FirstValue()) is { } value && value.Focus(NavigationMethod.Tab);

    /// <summary>Ruling 111 (10): for several points on one curve the group's value row is where focus goes, not From root.</summary>
    private Control? GroupValueBox() =>
        shownModel?.Blocks.SelectMany(group => group.Rows).Any(row => row.Key == "p:aft" && row.Group) == true &&
        PointAftInput is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } box ? box : null;

    // The pane sees Shift+Tab before its first value does, and asks ModelArea to focus the active editor by mode/curve (F-24).
    private void OnShiftTabFromFirstValue(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.Tab || !e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
        if (boundController?.Selection is not Selection.Points) return;
        if (!ReferenceEquals(TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement(), FirstValue())) return;
        if (this.FindAncestorOfType<ShellHost>()?.ModelView.FocusActiveEditor() == true) e.Handled = true;
    }

    public void ShowRenderFailure(bool foilOpen)
    {
        ErrorText.Text = "Properties couldn't be shown." + (foilOpen ? " Your foil hasn't changed." : "");
        ErrorPanel.IsVisible = true;
    }

    /// <summary>
    /// DN-5: one multiplier scales every Prop type and row token. The pane writes base × scale into its own resources, so
    /// the styles' DynamicResource reads follow; at 150 % and above the rows stack.
    /// </summary>
    public void ApplyTextScale(double scale)
    {
        textScale = scale;
        foreach (var key in ScaledTokens) Resources[key] = BaseToken(key) * scale;
        var padding = Application.Current?.TryFindResource("PropEditPadding", out var value) == true && value is Thickness thickness
            ? thickness : default;
        Resources["PropEditPadding"] = new Thickness(padding.Left, padding.Top * scale, padding.Right, padding.Bottom * scale);
        Resources["PropTextScale"] = scale;
        Classes.Set("prop-stacked", scale >= StackedFrom);
        foreach (var view in rows.Values) Layout(view);
        if (boundController is { } controller && ContentPanel.IsVisible) Bind(controller);
    }

    private static double BaseToken(string key) =>
        Application.Current?.TryFindResource(key, out var value) == true && value is double number ? number : 0;

    public void Bind(WorkbenchController controller, WingEstimates? projectedEstimates = null, [CallerMemberName] string caller = "")
    {
        Exception? failure = null;
        try { failure = BindNow(controller, projectedEstimates); }
        // The filter records an exception that escapes the bind (one thrown from its own catch) and never handles it.
        catch (Exception escaped) when (Diagnose(caller, controller, escaped, escaped: true)) { throw; }
        Diagnose(caller, controller, failure, escaped: false);
    }

    /// <summary>simplify: the shell's dock state for the CFDW_DIAG_PANES trace (the pane cannot find its shell while detached).</summary>
    public Func<string>? DockDiagnostic { get; set; }

    // simplify: the CFDW_DIAG_PANES trace (PaneDiagnostics); off unless the variable is set, removed once the cause is found.
    private bool Diagnose(string caller, WorkbenchController controller, Exception? failure, bool escaped)
    {
        PaneDiagnostics.Write(() =>
        {
            string line = $"pane.bind caller={caller} sel={PaneDiagnostics.Describe(controller.Selection)} section={controller.Section is not null} " +
                          $"content={ContentPanel.IsVisible} error={ErrorPanel.IsVisible} empty={EmptyPanel.IsVisible} holds={holds} " +
                          $"bindPending={bindPending} title=\"{shownModel?.Identity?.Title}\" rows={shownModel?.Groups.Sum(group => group.Rows.Count)} " +
                          $"pane={GetHashCode()} attached={this.GetVisualRoot() is not null} parent={this.GetVisualParent()?.GetType().Name ?? "none"} " +
                          $"{DockDiagnostic?.Invoke() ?? "dock=unknown"} visible={IsEffectivelyVisible} bounds={Bounds} blocks={BlocksPanel.Children.Count}";
            return failure is null ? line : $"{line} {(escaped ? "escaped " : "caught ")}{PaneDiagnostics.Describe(failure)}";
        });
        return false;
    }

    // The last bind's inputs and model, so landed tip-corner facts refresh the Tip group without a full bind (RefreshTipCorners).
    private (AcceptedInspection? Inspection, AuthoredProjection Authored, WingEstimates? Estimates, PropertiesContext Context,
        PropertiesModel Model)? lastBuild;

    /// <summary>
    /// The controller's TipCornersChanged: the facts of the accepted revision landed off the UI thread. Rebuilds only the Tip
    /// group from the last bind's inputs. A full bind here would read the planform through the session and record a
    /// <c>document.snapshot</c> after whatever the user did since (an export's write, for one). When the shown model is not of
    /// this revision, a bind is already due and that bind reads the facts.
    /// </summary>
    public void RefreshTipCorners(WorkbenchController controller)
    {
        if (!ReferenceEquals(controller, boundController) || controller.TipCorners is not { } corners) return;
        if (holds > 0)
        {
            bindPending = true;
            return;
        }
        if (lastBuild is not { } last || !ReferenceEquals(last.Inspection, controller.Inspection) || last.Context.Preview) return;
        if (PropertiesView.WithTipCorners(last.Model, last.Authored, last.Estimates, last.Context, corners) is not { } model) return;
        var context = last.Context with { TipCorners = corners };
        Render(model, controller, recovery: RecoveryPanel.IsVisible);
        lastBuild = last with { Context = context, Model = model };
    }

    private Exception? BindNow(WorkbenchController controller, WingEstimates? projectedEstimates)
    {
        boundController = controller;
        lastBuild = null;
        if (holds > 0)
        {
            bindPending = true;
            return null;
        }
        try
        {
            ErrorPanel.IsVisible = false;
            var authored = controller.CurrentProjection;
            if (authored is null)
            {
                EmptyPanel.IsVisible = true;
                ContentPanel.IsVisible = false;
                foreach (var box in pooledInputs.Values) box.IsEnabled = false;
                return null;
            }
            ResumeRecoveryIfNeeded(controller);
            var estimates = projectedEstimates ?? controller.Estimates;
            var plan = controller.Planform;
            var context = new PropertiesContext(
                plan,
                Preview: plan?.Basis == "preview" || estimates?.Basis == "preview",
                Checking: controller.Gesture == GestureState.Busy,
                NotChecked: controller.Inspection is { } inspection && inspection.Geometry.Status != GeometryStatus.Certified,
                Curves: controller.CurveFor,
                Frame: eta => StationFrameAt(controller, eta),
                Section: SectionContext.Of(controller),
                StationSource: controller.StationSource,
                Analysis: controller.IsAnalysis && controller.Inspection is not null ? controller.AnalysisView : null,
                Limit: controller.GestureLimit,
                GroupMode: groupMode,
                GroupHold: controller.GroupHold,
                Stations: controller.StationPanel,
                TipCorners: controller.TipCorners,
                ConditionsSummary: controller.IsAnalysis ? CfdWorkbench.Analysis.Labels.ConditionsSummary(
                    controller.AnalysisOperatingPoint.Speed, controller.AnalysisWater, controller.UnitPreferences) : null);
            string key = SelectionKey(controller.Selection);
            // Ruling 119 (fix 7): a refused entry is stale once a gesture starts; its message and typed text go.
            if (controller.Gesture is GestureState.Pressed or GestureState.Dragging or GestureState.Nudging && (errors.Count > 0 || useValues.Count > 0))
            {
                useValues.Clear();
                messages.Clear();
                errors.Clear();
            }
            if (key != selectionKey)
            {
                selectionKey = key;
                copyTarget = null;
                groupMode = GroupValueMode.SetTo;
                useValues.Clear();
                messages.Clear();
                errors.Clear();
                intentField.Pending = null;
                foreach (var field in enumFields.Values) field.Pending = null;
            }
            var model = PropertiesView.Build(controller.Selection, authored, estimates,
                controller.IsAnalysis ? ShellMode.Analysis : ShellMode.Workspace, context);
            EmptyPanel.IsVisible = false;
            ContentPanel.IsVisible = true;
            Render(model, controller);
            lastBuild = (controller.Inspection, authored, estimates, context, model);
            return null;
        }
        catch (Exception ex)
        {
            BlocksPanel.Children.Clear();
            ContentPanel.IsVisible = false;
            EmptyPanel.IsVisible = false;
            ShowRenderFailure(controller?.Inspection is not null);
            // The message names what failed; the type alone could not tell one render failure from another.
            ShellEvents.Record("shell.pane.render", "error", 0, "pane-bind", pane: "properties",
                exceptionType: ex.GetType().Name, exceptionMessage: ex.Message);
            return ex;
        }
    }

    /// <summary>Commits the Wing's Span field (COPY-106 / COPY-118 on refusal). Kept for the shell's edit routing.</summary>
    public bool CommitSpan()
    {
        var task = CommitSpanAsync();
        TrackPending(task);
        return task.IsCompletedSuccessfully && task.Result;
    }

    public Task<bool> CommitSpanAsync()
    {
        if (boundController is null) return Task.FromResult(false);
        // With no foil open the field still answers: the controller refuses, and the refusal is shown (COPY-145).
        string typed = SpanInput.Text ?? "";
        var view = rows.GetValueOrDefault("w:span|Input") ?? RenderRow(PropertiesView.SpanField(double.NaN), []);
        SpanInput.Text = typed;
        return CommitWingAsync(view, SpanInput);
    }

    /// <summary>The text the Copy command puts on the clipboard for a fact or estimate row (PG-20 / D2).</summary>
    public static string CopyText(PropertyRow row, bool withUnit) =>
        withUnit && row.Unit is { } unit && row.State is not (RowState.Mixed or RowState.Unavailable)
            ? (unit == "°" ? row.Value + "°" : row.Value + " " + unit)
            : row.Value;

    /// <summary>The copy text of any row: an enum copies its option's words, a number its value (with its unit).</summary>
    private static string RowCopyText(PropertyRow row, bool withUnit) => row.Kind is RowKind.Choice or RowKind.KindList
        ? row.Options?.FirstOrDefault(option => option.Value == row.Value)?.Text ?? row.Value
        : CopyText(row, withUnit);

    private static bool CopiesWithUnit(PropertyRow row) =>
        row.Unit is not null && row.State is not (RowState.Mixed or RowState.Unavailable) && row.Kind is not (RowKind.Choice or RowKind.KindList);

    // ---------------- rendering ----------------

    private void Render(PropertiesModel model, WorkbenchController controller, bool? recovery = null)
    {
        rendering = true;
        try
        {
            RenderIdentity(model.Identity);
            AlertBanner.IsVisible = model.Banner is not null;
            AlertBannerText.Text = model.Banner?.Text ?? "";
            recovery ??= controller.HasRecovery;   // RefreshTipCorners passes the shown state: it reads nothing through the session
            RecoveryPanel.IsVisible = recovery.Value;
            RecoveryBanner.IsVisible = recovery.Value;
            if (recovery.Value) RecoveryBanner.Text = "A recovered edit is open.";
            shownModel = model;
            PlaceWing(controller.IsAnalysis);
            AnalysisChip.IsVisible = model.TierChip is not null;
            AnalysisChipText.Text = model.TierChip ?? "";
            // COPY-160: a change in availability is reported once in the status strip, never on a re-render.
            if (model.AvailabilityStatus != lastAvailability && model.AvailabilityStatus is { } availability)
                Reported?.Invoke(new StatusReport(availability));
            lastAvailability = model.AvailabilityStatus;

            var used = new HashSet<Control>();
            var groupControls = new List<Control>();
            var groups = model.Groups;
            for (int index = 0; index < groups.Count; index++)
            {
                if (groups[index].Continues) continue;   // drawn inside the group before it
                var continued = groups.Skip(index + 1).TakeWhile(group => group.Continues).ToList();
                groupControls.Add(RenderGroup(groups[index], continued, used));
            }
            Sync(BlocksPanel, groupControls);
            if (model.Wing is { } wing) RenderWing(wing, used);
            // A pooled editor this selection does not show is neither enabled nor visible, wherever it was last placed.
            foreach (var control in pooledInputs.Values.Cast<Control>().Append(TypeControl).Append(KindControl).Append(intentControl).Concat(enumFields.Values.Select(field => (Control)field.Box)).Distinct().Where(control => !used.Contains(control)))
            {
                control.IsEnabled = false;
                control.IsVisible = false;
            }
            FitToPane();
        }
        finally { rendering = false; }
        // DN-6: after a commit re-renders, the focused row and its message line are brought into view again.
        if (FocusedRow() is { } focused) BringRowIntoView(focused);
    }

    private void RenderIdentity(SelectionIdentity? identity)
    {
        IdentityBlock.IsVisible = identity is not null;
        IdentityPanel.IsVisible = identity is not null;
        if (identity is null) return;
        IdentityTitle.Text = identity.Title;
        IdentityGlyphPath.Data = Shape(GlyphPath(identity.Glyph));
        IdentityGlyphPath.Classes.Set("filled", identity.Glyph is IdentityGlyph.Control or IdentityGlyph.Several);
        IdentityGlyphPath.StrokeDashArray = identity.Glyph == IdentityGlyph.Station ? [2, 2] : null;
        AutomationProperties.SetAccessibilityView(IdentityGlyphPath, AccessibilityView.Raw);
        bool link = identity.CrumbTarget is not null && identity.Crumb is not null;
        IdentityCrumbLink.IsVisible = link;
        IdentityCrumbLink.Content = link ? $"of {identity.Crumb} · Esc" : null;
        IdentityCrumbLink.Tag = identity.CrumbTarget;
        IdentityCrumb.IsVisible = !link && identity.Crumb is not null;
        IdentityCrumb.Text = link ? "" : identity.Crumb ?? "";
    }

    private Control RenderGroup(PropertyGroup group, IReadOnlyList<PropertyGroup> continued, HashSet<Control> used)
    {
        if (!groupViews.TryGetValue(group.Id, out var view))
            groupViews[group.Id] = view = CreateGroup(group.Id);
        view.Title.Text = group.Title;
        view.Summary.Text = group.Summary;
        bool expanded = !collapsed.GetValueOrDefault(group.Id);
        if (view.Expander.IsExpanded != expanded) view.Expander.IsExpanded = expanded;
        view.Summary.IsVisible = !expanded && group.Summary.Length > 0;
        view.Chevron.Data = Shape(expanded ? ChevronOpen : ChevronClosed);
        AutomationProperties.SetName(view.Expander, group.Title);
        AutomationProperties.SetHelpText(view.Expander, group.Summary);
        if (view.Header is { } header)
        {
            ToolTip.SetTip(header, $"Expand or collapse {group.Title} (Shift+F10 for copy options)");
            AutomationProperties.SetName(header, group.Title);
            AutomationProperties.SetHelpText(header, group.Summary);
        }
        var body = BodyControls(group, view.Body, used);
        foreach (var section in continued) body.Add(RenderSection(section, used));
        Sync(view.Body, body);
        RuleRows(view.Body);
        FillCopyMenu(view.Menu, [group, .. continued]);
        return view.Root;
    }

    /// <summary>B: the tangent rows continue the Point group under its twirl, after a half-strength rule (DR-CELL-1).</summary>
    private Control RenderSection(PropertyGroup group, HashSet<Control> used)
    {
        if (!sectionViews.TryGetValue(group.Id, out var section))
        {
            var body = new StackPanel { Name = Part("Section", group.Id) };
            body.Classes.Add("prop-body");
            var root = new StackPanel { Children = { RuleLine(), body } };
            sectionViews[group.Id] = section = new SectionView(root, body);
            WatchLead(body);
        }
        AutomationProperties.SetName(section.Body, group.Title);
        Sync(section.Body, BodyControls(group, section.Body, used));
        RuleRows(section.Body);
        return section.Root;
    }

    private List<Control> BodyControls(PropertyGroup group, StackPanel container, HashSet<Control> used)
    {
        var body = new List<Control>();
        // DR-CELL-4: the angle reference (the lead note) shows only while focus is in its group; it stays in the tree.
        var notes = Notes(group.Id, group.Lead is null ? group.Notes : [group.Lead, .. group.Notes],
            leadVisible: group.Lead is null ? null : container.IsKeyboardFocusWithin);
        if (group.Lead is not null) body.Add(notes[0]);
        bool underSubhead = false;
        foreach (var row in group.Rows)
        {
            if (row.Subhead is { } subhead)
            {
                if (!subheads.TryGetValue(row.Key, out var title))
                {
                    subheads[row.Key] = title = new TextBlock { Name = Part("Subhead", row.Key) };
                    title.Classes.Add("prop-subhead");
                }
                title.Text = subhead;
                body.Add(title);
                underSubhead = true;
            }
            var view = RenderRow(row, used);
            view.Root.Classes.Set("sub", underSubhead);
            body.Add(view.Outer);
        }
        body.AddRange(group.Lead is null ? notes : notes.Skip(1));
        return body;
    }

    /// <summary>B: a half-strength rule between two adjacent rows, none above the first row after a header or subhead.</summary>
    private void RuleRows(StackPanel body)
    {
        Control? previous = null;
        foreach (var child in body.Children)
        {
            if (child is Border { Tag: RowView view })
                view.Rule.IsVisible = previous is Border { Tag: RowView };
            if (child.IsVisible) previous = child;
        }
    }

    /// <summary>B's half-strength rule: 1 px of the line colour at 50 % (no extra theme brush; PG-11 keeps the brush set fixed).</summary>
    private static Border RuleLine()
    {
        var rule = new Border();
        rule.Classes.Add("prop-rule");
        AutomationProperties.SetAccessibilityView(rule, AccessibilityView.Raw);
        return rule;
    }

    private void WatchLead(StackPanel container) =>
        container.PropertyChanged += (_, change) =>
        {
            if (change.Property != IsKeyboardFocusWithinProperty) return;
            foreach (var note in container.Children.OfType<TextBlock>().Where(note => note.Classes.Contains("lead")))
                note.IsVisible = container.IsKeyboardFocusWithin;
        };

    private void RenderWing(PropertyGroup wing, HashSet<Control> used)
    {
        WingHeading.Text = wing.Title;
        WingChip.IsVisible = wing.Chip is not null;
        WingChipText.Text = wing.Chip switch
        {
            GroupChip.Preview => "≈ preview",
            GroupChip.Checking => "Checking…",
            GroupChip.Unavailable => "Unavailable",
            _ => ""
        };
        Sync(WingDimensions, wing.Rows.Where(row => row.Key.StartsWith("w:", StringComparison.Ordinal))
            .Select(row => (Control)RenderRow(row, used).Outer).ToList());
        Sync(WingEstimates, wing.Rows.Where(row => !row.Key.StartsWith("w:", StringComparison.Ordinal))
            .Select(row => (Control)RenderRow(row, used).Outer).ToList());
        RuleRows(WingDimensions);
        RuleRows(WingEstimates);
        // PG-27: the first Wing note stays attached (hidden while empty) so a change is only a text change.
        var notes = Notes("wing", wing.Notes.Count > 0 ? wing.Notes : [new RowMessage("", MessageKind.Info)], hideEmpty: true);
        foreach (var note in notes) AutomationProperties.SetLiveSetting(note, AutomationLiveSetting.Polite);   // live-region: Note_
        Sync(WingNotes, [.. notes]);
        WingHeader.ContextMenu ??= new ContextMenu { Name = "WingMenu" };
        FillCopyMenu(WingHeader.ContextMenu, [wing]);
    }

    // Each note's class and visibility are written once per render, to their final value: a lead note (leadVisible not null)
    // shows by focus, and with hideEmpty an empty note stays attached but hidden. Writing every note visible and then hiding
    // it again flipped it on each frame of a drag (track M).
    private List<TextBlock> Notes(string groupId, IReadOnlyList<RowMessage> notes, bool? leadVisible = null, bool hideEmpty = false)
    {
        if (!noteViews.TryGetValue(groupId, out var views)) noteViews[groupId] = views = [];
        while (views.Count < notes.Count)
        {
            var block = new TextBlock { Name = $"Note_{groupId}_{views.Count}" };
            block.Classes.Add("prop-note");
            views.Add(block);
        }
        for (int index = 0; index < notes.Count; index++)
        {
            if (views[index].Text != notes[index].Text) views[index].Text = notes[index].Text;
            bool lead = index == 0 && leadVisible is not null;
            views[index].Classes.Set("warning", notes[index].Kind == MessageKind.Warning);
            views[index].Classes.Set("lead", lead);
            views[index].IsVisible = lead ? leadVisible!.Value : !hideEmpty || notes[index].Text?.Length > 0;
        }
        return views.Take(notes.Count).ToList();
    }

    private RowView RenderRow(PropertyRow row, HashSet<Control> used)
    {
        string cacheKey = row.Key + "|" + row.Kind;
        if (!rows.TryGetValue(cacheKey, out var view)) rows[cacheKey] = view = CreateRow(row);
        view.Row = row;
        view.Label.Text = row.Label;
        bool hasError = errors.TryGetValue(row.Key, out var error);
        var held = messages.GetValueOrDefault(row.Key);
        var message = hasError ? new RowMessage(error.Error, MessageKind.Error) : held ?? row.Message;
        var state = hasError ? RowState.Error
            : message?.Kind == MessageKind.Warning && row.State == RowState.Normal ? RowState.Warning
            : row.State;
        view.Root.Classes.Set("warning", state == RowState.Warning);
        view.Root.Classes.Set("error", state == RowState.Error);
        view.Root.Classes.Set("unavailable", state == RowState.Unavailable);
        view.Description.Text = row.Description ?? "";
        // DR-STATUS-1: a commit warning's report is in the status strip; the row keeps its warning state only — the rail
        // and an icon whose tooltip (and the field's help text) carry the report.
        bool stateOnly = !hasError && held?.Kind == MessageKind.Warning;
        ShowMessage(view, stateOnly ? null : message);
        ShowStateIcon(view, stateOnly ? held!.Text : null);
        if (view.UseLink is { } useLink)
        {
            bool offered = hasError && useValues.ContainsKey(row.Key);
            useLink.IsVisible = offered;
            if (offered) useLink.Content = PropertyCopy.UseValue(useValues[row.Key]);
        }
        bool showUnit = row.State is not (RowState.Mixed or RowState.Unavailable);
        view.Unit.Text = showUnit ? row.Unit ?? "" : "";

        switch (row.Kind)
        {
            case RowKind.Input:
                RenderInput(view, row, hasError ? error.Text : null, used);
                break;
            case RowKind.Choice:
            case RowKind.KindList:
                var enumField = enumFields.TryGetValue(row.Key, out var pooledEnum)
                    ? pooledEnum : row.Kind == RowKind.KindList ? kindField : typeField;
                used.Add(enumField.Box);
                RenderEnum(enumField, view, row);
                break;
            case RowKind.Action:
                view.Link!.Content = row.Value;
                ToolTip.SetTip(view.Link, row.State == RowState.Unavailable && row.Description is { Length: > 0 }
                    ? row.Description : row.AutomationName ?? row.Value);
                AutomationProperties.SetName(view.Link, row.AutomationName ?? row.Value);
                // S1: a station verb that cannot run is disabled and carries its reason as the accessible description.
                view.Link.IsEnabled = row.State != RowState.Unavailable;
                AutomationProperties.SetHelpText(view.Link, row.Description);
                break;
            default:
                string text = row.Kind == RowKind.Estimate && row.State == RowState.Normal ? "≈ " + row.Value : row.Value;
                if (view.Value!.Text != text) view.Value.Text = text;
                view.Lock!.IsVisible = row.State == RowState.Locked;
                AutomationProperties.SetName(view.Root, row.SpokenText);
                // A fact takes no focus, so its description would never show under the row: the pointer brings it.
                ToolTip.SetTip(view.Root, row.DescriptionAlwaysVisible ? null : row.Description);
                AutomationProperties.SetHelpText(view.Root, row.HelperText);
                break;
        }
        ShowDescription(view);
        Layout(view);
        return view;
    }

    private void RenderInput(RowView view, PropertyRow row, string? invalidText, HashSet<Control> used)
    {
        var box = view.Input!;
        used.Add(box);
        RenderInline(view, row);
        inputOwners[box] = view;
        box.IsEnabled = true;
        box.IsVisible = true;
        SetError(box, invalidText is not null);
        AutomationProperties.SetName(box, row.AutomationName ?? row.Label);
        ToolTip.SetTip(box, $"Edit {row.AutomationName ?? row.Label} (Enter to apply, Esc to cancel)" + (row.HelperText is { } helper ? "\n" + helper : ""));
        AutomationProperties.SetHelpText(box, HelpText(view));
        string modelText = Quantity.ForField(row.Value);
        box.Watermark = row.Placeholder;
        if (invalidText is not null) return;   // keep what the user typed until Escape or the next commit
        if (run?.Box == box) return;            // a field run owns its text
        if (!box.IsKeyboardFocusWithin || !Dirty(box)) SetShown(box, modelText);
    }

    /// <summary>
    /// Design §3.6, DR-GM-2 C, as the mockup draws it (group-move-node-m.html, `.seg`): the value row of a group carries an inline
    /// Set to | Move by switch at row height, a thin outline and the active side lightly filled; the From root row, which allows
    /// Move by only, carries a "move by" tag. The slot sits in the label column against the field, before it in Tab order.
    /// </summary>
    private void RenderInline(RowView view, PropertyRow row)
    {
        if (row.ThicknessChoice is { } choice)
        {
            RenderThicknessInline(view, choice.Millimetres, choice.AllStations, choice.Station);
            return;
        }
        bool valueRow = row.Group && row.Axis == RowAxis.Value, spanRow = row.Group && row.Axis == RowAxis.Span;
        if (!valueRow && !spanRow)
        {
            if (view.Inline is not null) view.Inline.IsVisible = false;
            return;
        }
        if (view.Inline is null)
        {
            var inline = new Border { Name = Part(valueRow ? "GroupSwitch" : "GroupTag", row.Key), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            if (valueRow)
            {
                var setTo = new ToggleButton { Name = "GroupModeSetTo", Content = "Set to", Tag = GroupValueMode.SetTo };
                var moveBy = new ToggleButton { Name = "GroupModeMoveBy", Content = "Move by", Tag = GroupValueMode.MoveBy };
                foreach (var toggle in new[] { setTo, moveBy })
                {
                    toggle.Classes.Add("prop-seg");
                    toggle.Click += (_, _) => ChooseGroupMode((GroupValueMode)toggle.Tag!);
                }
                inline.Classes.Add("prop-seg-box");
                inline.Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { setTo, moveBy } };
                view.Modes = (setTo, moveBy);
            }
            else
            {
                var tag = new TextBlock { Text = GroupCopy.MoveByTag };
                tag.Classes.Add("prop-unit");
                AutomationProperties.SetAccessibilityView(tag, AccessibilityView.Raw);   // the field's name says "move all points by"
                inline.Child = tag;
            }
            inline.SizeChanged += (_, change) => { if (change.WidthChanged) Layout(view); };
            view.Inline = inline;
            view.Grid.Children.Insert(0, inline);
        }
        view.Inline.IsVisible = true;
        if (view.Modes is var (setToButton, moveByButton))
        {
            setToButton.IsChecked = row.EntryMode == GroupValueMode.SetTo;
            moveByButton.IsChecked = row.EntryMode == GroupValueMode.MoveBy;
            ToolTip.SetTip(setToButton, "Set every selected point to the same value");
            ToolTip.SetTip(moveByButton, "Move all selected points by the same amount");
            AutomationProperties.SetName(setToButton, "Set to");
            AutomationProperties.SetName(moveByButton, "Move by");
            AutomationProperties.SetHelpText(setToButton, row.Label + " entry mode");
            AutomationProperties.SetHelpText(moveByButton, row.Label + " entry mode");
        }
    }

    /// <summary>The station-thickness field's unit switch, its This station | All stations choice and its two steps (m12c §11.4.1), in the slot the group switch uses.</summary>
    private void RenderThicknessInline(RowView view, bool millimetres, bool allStations, string station)
    {
        if (view.Inline is null)
        {
            // Two switches of two: a toggle's Tag is the value it chooses, and the first of each pair is the one the app starts with.
            Border Switch(bool first, Func<bool, string> name, Func<bool, string> text, Action<bool> choose)
            {
                var pair = new StackPanel { Orientation = Orientation.Horizontal };
                foreach (bool value in new[] { first, !first })
                {
                    var toggle = new ToggleButton { Name = name(value), Content = text(value), Tag = value };
                    toggle.Classes.Add("prop-seg");
                    toggle.Click += (_, _) => choose(value);
                    pair.Children.Add(toggle);
                }
                var box = new Border { Child = pair };
                box.Classes.Add("prop-seg-box");
                return box;
            }
            var units = Switch(false, value => value ? "ThicknessUnitMillimetres" : "ThicknessUnitPercent", SectionThickness.Unit,
                value => ChooseThickness(controller => controller.SectionThicknessInMillimetres = value));
            var scopes = Switch(SectionThickness.AllStationsAtStart, value => value ? "ThicknessScopeAll" : "ThicknessScopeThis", SectionThickness.Scope,
                value => ChooseThickness(controller => controller.SectionThicknessAllStations = value));
            var steps = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            foreach (bool thicken in new[] { true, false })
            {
                var step = new Button { Name = "Thickness" + SectionThickness.Verb(thicken), Content = SectionThickness.Face(thicken), Tag = thicken,
                    Padding = new Thickness(8, 0), VerticalContentAlignment = VerticalAlignment.Center };
                step.Bind(MinHeightProperty, step.GetResourceObservable("PropRowInputHeight"));
                step.Bind(HeightProperty, step.GetResourceObservable("PropRowInputHeight"));
                step.Bind(FontSizeProperty, step.GetResourceObservable("PropFontSize"));
                step.Click += (_, _) => TrackPending(StepThicknessAsync(view, thicken));
                steps.Children.Add(step);
            }
            var inline = new Border { Name = Part("ThicknessInline", view.Row.Key), HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center, Child = new WrapPanel { ItemSpacing = 8, LineSpacing = 4, Children = { units, scopes, steps } } };   // a narrow pane puts the steps on their own line
            inline.SizeChanged += (_, change) => { if (change.WidthChanged) Layout(view); };
            view.Inline = inline;
            view.Grid.Children.Insert(0, inline);
        }
        foreach (var toggle in Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(view.Inline).OfType<ToggleButton>())
        {
            bool unit = toggle.Name!.StartsWith("ThicknessUnit", StringComparison.Ordinal);
            toggle.IsChecked = (bool)toggle.Tag! == (unit ? millimetres : allStations);
            ToolTip.SetTip(toggle, unit ? $"Show and enter the thickness in {toggle.Content}"
                : (bool)toggle.Tag ? "Change every station by the same amount" : "Change this station and hold the others");
        }
        foreach (var step in Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(view.Inline).OfType<Button>().Where(item => item is not ToggleButton))
        {
            string title = SectionThickness.StepTitle((bool)step.Tag!, millimetres, allStations, station);
            ToolTip.SetTip(step, title);
            AutomationProperties.SetName(step, title);
        }
    }

    private void ChooseThickness(Action<WorkbenchController> choose)
    {
        if (boundController is not { } controller) return;
        errors.Remove(SectionThickness.RowKey);
        messages.Remove(SectionThickness.RowKey);
        choose(controller);
        Bind(controller);
    }

    /// <summary>One press of Thicken or Thin. A press while a step applies waits in the controller's queue, so none is lost; a refusal shows at the field.</summary>
    private async Task StepThicknessAsync(RowView view, bool thicken)
    {
        if (boundController is not { Section: { } mode } controller) return;
        bool millimetres = controller.SectionThicknessInMillimetres;
        double chord = Sections.Facts(mode.Draft.Bytes, mode.Draft.Assignment).StationChordMeters;
        if (errors.Remove(view.Row.Key) && view.Input is { } box) box.Text = shown.GetValueOrDefault(box, Quantity.ForField(view.Row.Value));
        messages.Remove(view.Row.Key);
        string? refused = await ApplyThicknessAsync(controller, SectionThickness.Step(thicken, millimetres, controller.SectionThicknessAllStations, chord), chord, millimetres);
        if (refused is not null) messages[view.Row.Key] = new RowMessage(refused, MessageKind.Error);
        Bind(controller);
    }

    /// <summary>Applies a station-thickness step; a refusal comes back as its sentence.</summary>
    private async Task<string?> ApplyThicknessAsync(WorkbenchController controller, SectionStep.StationThickness step, double chord, bool millimetres)
    {
        using (Hold())
        {
            try { await controller.ApplySectionStepAsync(step); return null; }
            catch (ContractError error)
            {
                return SectionThickness.Refusal(error, SectionPoints.StationName(controller.CurrentProjection!, controller.Section!.Draft.Assignment), chord, millimetres);
            }
        }
    }

    /// <summary>A typed station thickness (m12c §11.4.1): a target, or a change when it starts with + or −. One step, or a refusal at the field.</summary>
    private async Task<bool> CommitThicknessAsync(RowView view, TextBox box)
    {
        // The field shows 0.01: Return on the text it shows is not an edit, or it would round the station's t/c.
        if (boundController is not { Section: { } mode } controller || !Dirty(box) || !pendingControls.Add(box)) return false;
        try
        {
            var facts = Sections.Facts(mode.Draft.Bytes, mode.Draft.Assignment);
            string typed = box.Text ?? "";
            if (SectionThickness.Parse(typed, view.Row.Label, facts.StationChordMeters, controller.SectionThicknessInMillimetres,
                controller.SectionThicknessAllStations, out var step, out bool millimetres, out var hint) is { } unread) return Refuse(view, box, unread);
            // While a step is applying the shown value is not the present one: Core decides then.
            if (controller.SectionStepPending || !StationThickness.AsksForPresent(facts.StationThicknessRatio, step!))
            {
                string? refused = await ApplyThicknessAsync(controller, step!, facts.StationChordMeters, millimetres);
                if (refused is not null)
                {
                    if (box.Text != typed) box.Text = typed;
                    return Refuse(view, box, refused);
                }
            }
            errors.Remove(view.Row.Key);
            if (hint is null) messages.Remove(view.Row.Key); else messages[view.Row.Key] = hint;
            MarkShown([view.Row.Key]);
            Bind(controller);
            return true;
        }
        finally { pendingControls.Remove(box); }
    }

    /// <summary>The inline warning icon beside the value (the mockup's state-only row); null hides it.</summary>
    private static void ShowStateIcon(RowView view, string? report)
    {
        if (report is null && view.StateIcon is null) return;
        if (view.StateIcon is null)
        {
            var icon = new Path { Name = Part("StateIcon", view.Row.Key), Data = Avalonia.Media.Geometry.Parse(IconWarning),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            icon.Classes.Add("prop-icon");
            icon.Classes.Add("warning");
            // Decoration for assistive technology: the field's help text carries the report.
            AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
            view.Grid.Children.Add(icon);
            view.StateIcon = icon;
        }
        var stateIcon = view.StateIcon;
        stateIcon.IsVisible = report is not null;
        ToolTip.SetTip(stateIcon, report);
        Grid.SetRow(stateIcon, Grid.GetRow(view.Cell));
        Grid.SetColumn(stateIcon, 0);
    }

    private static void ShowMessage(RowView view, RowMessage? message)
    {
        view.MessageBox.IsVisible = message is not null;
        string text = message?.Text ?? "";
        if (view.Message.Text != text) view.Message.Text = text;
        view.Message.Classes.Set("error", message?.Kind == MessageKind.Error);
        view.Message.Classes.Set("warning", message?.Kind == MessageKind.Warning);
        if (view.MessageIcon is { } icon && message is not null)
        {
            icon.Data = Shape(message.Kind switch
            {
                MessageKind.Error => IconError,
                MessageKind.Warning => IconWarning,
                MessageKind.Report => IconReport,
                MessageKind.Reason => LockGlyph,
                _ => IconInfo
            });
            icon.Classes.Set("error", message.Kind == MessageKind.Error);
            icon.Classes.Set("warning", message.Kind == MessageKind.Warning);
        }
        var live = message?.Kind == MessageKind.Error ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite;
        AutomationProperties.SetLiveSetting(view.MessageBox, live);   // live-region: Message_
        AutomationProperties.SetLiveSetting(view.Message, live);   // live-region: Message_
    }

    /// <summary>B: help shows under a row while it has keyboard focus, or always for a ruled authority line (COPY-159).</summary>
    private static void ShowDescription(RowView view) =>
        view.Description.IsVisible = view.Description.Text?.Length > 0 &&
                                     (view.Row.DescriptionAlwaysVisible || view.Root.IsKeyboardFocusWithin);

    private string HelpText(RowView view)
    {
        var row = view.Row;
        var parts = new List<string>();
        if (row.Nudge && PropertiesFieldNudge.Active && row.Unit is { } unit) parts.Add(PropertyCopy.NudgeHelp(unit));
        if (row.Description is { } description) parts.Add(description);
        if (row.Kind == RowKind.Input && row.HelperText is { } helper) parts.Add(helper);
        if (errors.TryGetValue(row.Key, out var error)) parts.Add(error.Error);
        else if ((messages.GetValueOrDefault(row.Key) ?? row.Message) is { } message) parts.Add(message.Text);
        return string.Join(" ", parts);
    }

    private RowView CreateRow(PropertyRow row)
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto") };
        var label = new TextBlock { Name = Part("Label", row.Key) };
        label.Classes.Add("prop-label");
        var unit = new TextBlock { Name = UnitName(row.Key), Margin = new Thickness(Token("PropColumnGap"), 0, 0, 0) };
        unit.Classes.Add("prop-unit");
        var description = new TextBlock { Name = Part("Description", row.Key), IsVisible = false };
        description.Classes.Add("prop-desc");
        Grid.SetRow(description, 2);
        Grid.SetColumnSpan(description, 3);
        TextBlock messageText;
        Border messageBox;
        // The Span field owns the pooled error line; the read-only Span of the section mode (COPY-122) gets its own.
        if (row.Key == "w:span" && row.Kind == RowKind.Input)
        {
            messageBox = Detach(SpanErrorPanel);
            messageText = SpanErrorText;
            messageBox.Child = null;
        }
        else
        {
            messageText = new TextBlock { Name = MessageName(row.Key) };
            messageText.Classes.Add("prop-message");
            messageBox = new Border { IsVisible = false };
        }
        // The state line: icon + text (DESIGN.md §12.0f: "always rail + icon + text"); the icon is decoration (Raw).
        var messageIcon = new Path { Name = Part("MessageIcon", row.Key) };
        messageIcon.Classes.Add("prop-icon");
        AutomationProperties.SetAccessibilityView(messageIcon, AccessibilityView.Raw);
        Grid.SetColumn(messageText, 1);
        var messageGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { messageIcon, messageText } };
        HyperlinkButton? useLink = null;
        if (row.Key is "w:root" or "w:tip" or "p:aft" or "p:from" or "tip:le-radius" or "tip:te-radius" or "tip:le-corner" or "tip:te-corner" && row.Kind == RowKind.Input)
        {
            useLink = new HyperlinkButton { Name = Part("UseLimit", row.Key), IsVisible = false };
            useLink.Classes.Add("prop-crumb");
            AutomationProperties.SetName(useLink, "Use the allowed limit");
            ToolTip.SetTip(useLink, "Replace this value with the allowed limit");
            useLink.Click += (_, _) => UseLimitValue(row.Key);
            Grid.SetColumn(useLink, 2);
            messageGrid.Children.Add(useLink);
        }
        messageBox.Child = messageGrid;
        Grid.SetRow(messageBox, 3);
        Grid.SetColumnSpan(messageBox, 3);
        var root = new Border { Child = grid, Name = Part("Row", row.Key) };
        root.Classes.Add("prop-row");
        var rule = RuleLine();
        var outer = new Border { Child = new StackPanel { Children = { rule, root } } };
        var view = new RowView(outer, root, grid, label, unit, description, messageBox, messageText) { Row = row, MessageIcon = messageIcon, Rule = rule, UseLink = useLink };
        outer.Tag = view;

        Control value;
        switch (row.Kind)
        {
            case RowKind.Input:
                var box = pooledInputs.TryGetValue(row.Key, out var pooled) ? Detach(pooled) : new TextBox { Name = Part("Input", row.Key) };
                box.Classes.Add("prop-b");
                WireInput(box);
                view.Input = box;
                value = box;
                AutomationProperties.SetAccessibilityView(label, AccessibilityView.Raw);
                AutomationProperties.SetAccessibilityView(unit, AccessibilityView.Raw);   // the name carries the unit (PG-01)
                break;
            case RowKind.Action:
                // CAD-20: the Station group's last row is a link, not a value (DR-CELL-5 solid underline).
                var link = new HyperlinkButton { Name = Part("Link", row.Key), HorizontalAlignment = HorizontalAlignment.Left };
                link.Classes.Add("prop-crumb");
                link.Click += (_, _) =>
                {
                    if (row.Key == "s:edit") EditSectionRequested?.Invoke();
                    else if (row.Key == "r:rebuild" && row.Target is { } target) RebuildRequested?.Invoke(target.Curve);
                    else if (row.Key is "sl:promote" or "stn:remove" or "stn:match" or "fly:apply" or "fly:cancel" or "fly:match") boundController?.RunStationAction(row.Key);
                };
                // The flyout's keys: Escape cancels and returns focus to the control that opened it (Promote, Remove station or Match the blend…); Return on a focused Apply applies (Button's own key).
                link.KeyDown += (_, args) =>
                {
                    if (args.Key != Key.Escape || row.Key is not ("fly:apply" or "fly:cancel" or "fly:match") || boundController is null) return;
                    string returnTo = boundController.FlyoutInvoker;
                    boundController.CancelFlyout();
                    args.Handled = true;
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => ContentPanel.GetVisualDescendants().OfType<HyperlinkButton>()
                        .FirstOrDefault(item => item.IsVisible && item.Content as string == returnTo)?.Focus());
                };
                view.Link = link;
                value = link;
                Grid.SetColumnSpan(link, 3);
                break;
            case RowKind.Choice:
                var choiceBox = enumFields.TryGetValue(row.Key, out var choiceField) ? choiceField.Box : TypeControl;
                value = Detach(choiceBox);
                view.Enum = choiceBox;
                AutomationProperties.SetAccessibilityView(label, AccessibilityView.Raw);
                if (row.Key == "p:type") description.Name = "PointHelper";
                break;
            case RowKind.KindList:
                value = Detach(KindControl);
                view.Enum = KindControl;
                AutomationProperties.SetAccessibilityView(label, AccessibilityView.Raw);
                label.Name = "TangentLabel";
                break;
            default:
                // DC-3 / FR-137: a fact's digits end where an input's do. An input's 5 DIP right inset is a 2 DIP border plus 3 DIP
                // padding, and the layout rounds those one at a time (150 %: 3 px + 4 px = 7 px). The style's single 5 DIP padding is
                // 7.5 px on a TextBlock, so the digits ended a device pixel (0.667 DIP) further right. The same 2 + 3 split on a Border
                // rounds the same way at every scale; the style's padding is cleared on the text (a local value beats the style).
                var text = new TextBlock { Name = ValueName(row.Key), Padding = default };
                text.Classes.Add("prop-value");
                var digitInset = new Border { BorderThickness = new Thickness(0, 0, 2, 0), Padding = new Thickness(0, 0, 3, 0), Child = text };
                var lockGlyph = new Path { Data = Avalonia.Media.Geometry.Parse(LockGlyph), IsVisible = false };
                lockGlyph.Classes.Add("prop-lock");
                var cell = new StackPanel { Children = { lockGlyph, digitInset } };
                cell.Classes.Add("prop-value-cell");
                view.Value = text;
                view.Lock = lockGlyph;
                value = cell;
                // PG-20 / D2: a fact is not a Tab stop; its container speaks one line and its parts are Raw (B9).
                foreach (var part in new Control[] { label, text, unit, description, lockGlyph, digitInset, cell })
                    AutomationProperties.SetAccessibilityView(part, AccessibilityView.Raw);
                AutomationProperties.SetAccessibilityView(root, AccessibilityView.Content);
                AutomationProperties.SetControlTypeOverride(root, AutomationControlType.Text);
                root.PointerPressed += (_, _) => copyTarget = row.Key + "|" + row.Kind;
                break;
        }
        view.Cell = value;
        // A wide value (an enum, or words rather than a number) sits right-aligned across the row; the label wraps short of it.
        view.Wide = row.Kind is RowKind.Choice or RowKind.KindList || row.Kind == RowKind.Fact && row.Unit is null && !row.Dimensionless;
        if (view.Wide)
        {
            value.SizeChanged += (_, _) => Layout(view);
            grid.SizeChanged += (_, change) => { if (change.WidthChanged) Layout(view); };
        }
        if (row.IsEditable)
        {
            // DR-DEN-1 / SC 2.5.8: the whole 24 px row is the target; a press on the label or the gap focuses the value.
            label.Cursor = new Cursor(StandardCursorType.Hand);
            root.AddHandler(PointerPressedEvent, (_, e) =>
            {
                if (view.Editor is not { IsEffectivelyEnabled: true } editor) return;
                editor.Focus(NavigationMethod.Pointer);
                e.Handled = true;
            }, RoutingStrategies.Bubble);
        }
        root.PropertyChanged += (_, change) =>
        {
            if (change.Property != IsKeyboardFocusWithinProperty) return;
            ShowDescription(view);
            if (view.Root.IsKeyboardFocusWithin) BringRowIntoView(view);
        };
        grid.Children.AddRange([label, value, unit, description, messageBox]);
        return view;
    }

    /// <summary>
    /// B's row: label (wraps, never trims) · value (right-aligned, at least 62 px) · unit (24 px). DC-1: while the text
    /// differs from the committed value the label column is Auto, the value takes the rest and the unit collapses.
    /// DN-5: at 150 % text and above the value drops under its label, still right-aligned.
    /// </summary>
    private void Layout(RowView view)
    {
        var grid = view.Grid;
        bool dirty = view.Input?.Classes.Contains("dirty") == true;
        double gap = Token("PropColumnGap");
        // A wide value that leaves its label less room than the label's longest word would wrap it a letter per line
        // ("Station t/c" beside "From the Thickness curve ▾" in a narrow pane): that row stacks, as DN-5 does at 150 %.
        bool stacked = textScale >= StackedFrom || view.Wide && !dirty && grid.Bounds.Width > 0 && view.Cell.Bounds.Width > 0 &&
            grid.Bounds.Width - view.Cell.Bounds.Width - 2 * gap < LongestWord(view.Label);
        double valueWidth = Token("PropValueMinWidth");
        double unitWidth = Token("PropUnitWidth") + gap;
        double height = Token(view.Row.IsEditable ? "PropRowInputHeight" : "PropRowReadOnlyHeight");
        // DC-1: the label keeps its one-line width (B: flex 0 0 auto); an Auto column beside a star one measured it at 0.
        if (dirty) view.Label.Measure(Size.Infinity);
        var columns = dirty
            ? new ColumnDefinitions { new(Math.Ceiling(view.Label.DesiredSize.Width), GridUnitType.Pixel), new(1, GridUnitType.Star) { MinWidth = valueWidth }, new(0, GridUnitType.Pixel) }
            // A wide value spans every column, so its row fixes the value column at 62 px to keep one value edge (F-1).
            : new ColumnDefinitions { new(1, GridUnitType.Star), view.Wide ? new(valueWidth, GridUnitType.Pixel) : new(GridLength.Auto) { MinWidth = valueWidth }, new(unitWidth, GridUnitType.Pixel) };
        if (!SameColumns(grid.ColumnDefinitions, columns)) grid.ColumnDefinitions = columns;
        // A wide text value wraps inside the row instead of running past its edge (Ruling 101 Q4, AUX-F8).
        if (view.Wide && view.Value is { } wide && grid.Bounds.Width > 0)
        {
            double room = Math.Max(valueWidth, grid.Bounds.Width - (view.Lock?.IsVisible == true ? view.Lock.Bounds.Width : 0));
            if (Math.Abs(wide.MaxWidth - room) > 0.5) wide.MaxWidth = room;
        }
        grid.RowDefinitions[0].MinHeight = stacked ? 0 : height;
        grid.RowDefinitions[1].MinHeight = stacked ? height : 0;
        Grid.SetRow(view.Label, 0);
        Grid.SetColumnSpan(view.Label, stacked ? 3 : 1);
        Grid.SetRow(view.Cell, stacked ? 1 : 0);
        Grid.SetColumn(view.Cell, view.Wide ? 0 : 1);
        Grid.SetColumnSpan(view.Cell, view.Wide ? 3 : 1);
        Grid.SetRow(view.Unit, stacked ? 1 : 0);
        Grid.SetColumn(view.Unit, 2);
        view.Unit.IsVisible = !dirty && !view.Wide;
        // A wide value reaches into the label column only by what the value and unit columns cannot hold.
        double inline = view.Inline is { IsVisible: true } slot && !dirty ? slot.Bounds.Width + gap : 0;
        // The slot shares the label's column; when the label's longest word would not fit beside it ("Thickness" in a narrow
        // pane), the slot drops to the line under the label, still in this row and right-aligned.
        bool below = !stacked && inline > 0 && grid.Bounds.Width > 0 && view.Cell.Bounds.Width > 0 &&
            grid.Bounds.Width - view.Cell.Bounds.Width - unitWidth - 2 * gap < LongestWord(view.Label) + inline;
        if (view.Inline is { } place)
        {
            // While the text is being typed the label column shrinks to the label; the slot waits (no flicker: it returns on commit).
            place.Opacity = dirty ? 0 : 1;
            place.IsHitTestVisible = !dirty;
            Grid.SetRow(place, stacked || below ? 1 : 0);
            Grid.SetColumn(place, 0);
            Grid.SetColumnSpan(place, below ? 3 : 1);
            if (place.Margin.Right != gap) place.Margin = new Thickness(0, 0, gap, 0);
            if (below) inline = 0;
        }
        if (below) grid.RowDefinitions[1].MinHeight = height;
        double reserve = 2 * gap + inline + (view.Wide && !stacked ? Math.Max(0, view.Cell.Bounds.Width - valueWidth - unitWidth) : 0);
        var margin = new Thickness(0, 0, stacked ? 0 : reserve, 0);
        if (view.Label.Margin != margin) view.Label.Margin = margin;
    }

    private double LongestWord(TextBlock label)
    {
        string text = label.Text ?? "";
        if (text.Length == 0) return 0;
        var key = (text, label.FontFamily, label.FontStyle, label.FontWeight, label.FontSize);
        if (longestWordCache.TryGetValue(key, out double cached)) return cached;
        var typeface = new Typeface(label.FontFamily, label.FontStyle, label.FontWeight);
        double max = text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => new FormattedText(word, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                typeface, Math.Max(CanvasTypography.MinimumFontSize, label.FontSize), null).WidthIncludingTrailingWhitespace)
            .DefaultIfEmpty(0).Max();
        longestWordCache[key] = max;
        return max;
    }

    private static bool SameColumns(ColumnDefinitions current, ColumnDefinitions wanted) =>
        current.Count == wanted.Count && current.Zip(wanted).All(pair =>
            pair.First.Width == pair.Second.Width && Math.Abs(pair.First.MinWidth - pair.Second.MinWidth) < 0.01);

    private RowView? FocusedRow() =>
        rows.Values.FirstOrDefault(view => view.Root.IsKeyboardFocusWithin && view.Outer.IsAttachedToVisualTree());

    /// <summary>DN-6 / CL-5: the focused row, with its help and message lines, is brought into view once laid out.</summary>
    private void BringRowIntoView(RowView view) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (view.Outer.IsAttachedToVisualTree()) view.Outer.BringIntoView();
        }, DispatcherPriority.Background);

    private void FillCopyMenu(ContextMenu menu, IReadOnlyList<PropertyGroup> groups)
    {
        // DN-3: no row context menus; the group header's menu copies the group, or one row with or without its unit.
        // An action row (Rebuild…, Edit section…) is a link, not a value: it has nothing to copy.
        var keys = Copyable(groups).Select(row => (row.Key, row.Label, CopiesWithUnit(row))).ToList();
        var signature = string.Join("|", keys.Select(key => key.Key + key.Item3));
        if (menu.Tag as string == signature) return;
        menu.Tag = signature;
        var ids = groups.Select(group => group.Id).ToHashSet(StringComparer.Ordinal);
        var items = new List<MenuItem>();
        var all = new MenuItem { Header = "Copy values" };
        ToolTip.SetTip(all, "Copy all values in this group");
        all.Click += (_, _) => CopyLines(CurrentGroups(ids));
        items.Add(all);
        foreach (var (key, label, withUnit) in keys)
        {
            var plain = new MenuItem { Header = $"Copy {label}" };
            ToolTip.SetTip(plain, $"Copy {label} without units");
            plain.Click += (_, _) => CopyRow(key, withUnit: false);
            items.Add(plain);
            if (!withUnit) continue;
            var united = new MenuItem { Header = $"Copy {label} with unit" };
            ToolTip.SetTip(united, $"Copy {label} including its unit");
            united.Click += (_, _) => CopyRow(key, withUnit: true);
            items.Add(united);
        }
        menu.ItemsSource = items;
    }

    private static IEnumerable<PropertyRow> Copyable(IReadOnlyList<PropertyGroup> groups) =>
        groups.SelectMany(group => group.Rows).Where(row => row.Kind is not RowKind.Action);

    private List<PropertyGroup> CurrentGroups(IReadOnlySet<string> ids) =>
        shownModel?.Blocks.Where(group => ids.Contains(group.Id)).ToList() ?? [];

    private void CopyRow(string key, bool withUnit)
    {
        var row = shownModel?.Blocks.SelectMany(group => group.Rows).FirstOrDefault(item => item.Key == key);
        if (row is null) return;
        Write(RowCopyText(row, withUnit));
    }

    private void Write(string text)
    {
        var write = ClipboardWriter ?? (value => TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(value) ?? Task.CompletedTask);
        _ = write(text);
    }

    private GroupView CreateGroup(string id)
    {
        var chevron = new Path { Name = Part("GroupChevron", id), Data = Avalonia.Media.Geometry.Parse(ChevronOpen) };
        chevron.Classes.Add("prop-chevron");
        var title = new TextBlock { Name = Part("GroupTitle", id), Margin = Thickness("PropTitleGap") };
        title.Classes.Add("prop-group-title");
        var summary = new TextBlock { Name = Part("GroupSummary", id) };
        summary.Classes.Add("prop-summary");
        // The summary sits at the right edge and truncates; the name never does (DESIGN.md §12.0f, property group).
        summary.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(title, 1);
        Grid.SetColumn(summary, 2);
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"), Children = { chevron, title, summary } };
        foreach (var part in new Control[] { chevron, title, summary })
            AutomationProperties.SetAccessibilityView(part, AccessibilityView.Raw);
        if (id == "tip")
        {
            var help = CadHelp.Explain("cad.tip-corners");
            header.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            Grid.SetColumn(help, 3);
            header.Children.Add(help);
        }
        var body = new StackPanel { Name = Part("Body", id) };
        body.Classes.Add("prop-body");
        WatchLead(body);
        var expander = new Expander
        {
            Name = Part("Group", id),
            Header = header,
            Content = body,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            ContentTransition = null   // PG-16 / B6: no native motion
        };
        expander.Classes.Add("prop-group");
        // PG-25 / DN-3: a header's menu (Shift+F10 or the menu key on a focused header) copies its group or one row.
        var menu = new ContextMenu { Name = Part("GroupMenu", id) };
        expander.ContextMenu = menu;
        var root = new Border { Child = expander, BorderThickness = Thickness("PropRuleBottom") };
        root.Bind(Border.BorderBrushProperty, root.GetResourceObservable("LineBrush"));
        var view = new GroupView(root, expander, chevron, title, summary, body, menu);
        expander.TemplateApplied += (_, args) =>
        {
            view.Header = args.NameScope.Find<ToggleButton>("ExpanderHeader")
                ?? expander.GetVisualDescendants().OfType<ToggleButton>().FirstOrDefault();
            if (view.Header is { } toggle)
            {
                ToolTip.SetTip(toggle, $"Expand or collapse {title.Text} (Shift+F10 for copy options)");
                AutomationProperties.SetName(toggle, title.Text);
                AutomationProperties.SetHelpText(toggle, summary.Text);
                toggle.TemplateApplied += (_, _) => StripMotion(toggle);
            }
            StripMotion(expander);
        };
        expander.Expanded += (_, _) => Toggled(id, view, expanded: true);
        expander.Collapsed += (_, _) => Toggled(id, view, expanded: false);
        return view;
    }

    private void Toggled(string id, GroupView view, bool expanded)
    {
        view.Chevron.Data = Shape(expanded ? ChevronOpen : ChevronClosed);
        if (rendering) return;
        collapsed[id] = !expanded;
        view.Summary.IsVisible = !expanded && view.Summary.Text?.Length > 0;
    }

    /// <summary>B6: no transition anywhere in a group's template (the Fluent chevron and content motion).</summary>
    private static void StripMotion(Control root)
    {
        root.Transitions = null;
        foreach (var visual in root.GetVisualDescendants().OfType<Animatable>())
            visual.Transitions = null;
    }

    private void FitToPane()
    {
        if (Bounds.Height > 0) WingBlock.MaxHeight = analysisLayout ? double.PositiveInfinity : Bounds.Height * WingShare;
    }

    /// <summary>
    /// CAD pins the Wing at the foot (DR-UID-5). Analysis shows result groups that need the height, so the Wing moves to the end of
    /// the one scrolling column, as the mockup's dock draws it, and its own scroll is off: one scrollbar, nothing clipped inside another.
    /// </summary>
    private void PlaceWing(bool inline)
    {
        if (analysisLayout == inline) return;
        analysisLayout = inline;
        (WingBlock.Parent as Panel)?.Children.Remove(WingBlock);
        if (inline) SelectionPanel.Children.Add(WingBlock);
        else
        {
            ContentPanel.Children.Add(WingBlock);
            Grid.SetRow(WingBlock, 1);
        }
        WingScroll.VerticalScrollBarVisibility = inline ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        SelectionScroll.AllowAutoHide = !inline;   // the one scroll shows its bar, so what is below the fold is never hidden
        FitToPane();
    }

    // One parsed geometry per path string. A render assigns the instance it assigned before, so an unchanged icon or chevron
    // raises no Data change (a fresh Geometry.Parse per render re-measured and repainted six paths on each drag frame, track M).
    private static readonly Dictionary<string, Avalonia.Media.Geometry> Shapes = new(StringComparer.Ordinal);

    private static Avalonia.Media.Geometry Shape(string path)
    {
        if (!Shapes.TryGetValue(path, out var geometry)) Shapes[path] = geometry = Avalonia.Media.Geometry.Parse(path);
        return geometry;
    }

    // A pane bound before it is attached reads the application's tokens; it re-reads them on its first render attached.
    private double Token(string key) =>
        (this.TryFindResource(key, out var value) || Application.Current?.TryFindResource(key, out value) == true) && value is double number
            ? number : 0;

    private Thickness Thickness(string key) =>
        (this.TryFindResource(key, out var value) || Application.Current?.TryFindResource(key, out value) == true) && value is Thickness thickness
            ? thickness : default;

    // ---------------- the editable value's template parts (CL-3 option A, DR-CELL-3) ----------------

    private void WireCue(TextBox box)
    {
        box.TemplateApplied += (_, e) =>
        {
            if (e.NameScope.Find<Border>("PART_BorderElement") is not { Parent: Panel panel } ||
                e.NameScope.Find<TextPresenter>("PART_TextPresenter") is not { } presenter) return;
            if (cues.TryGetValue(box, out var old)) panel.Children.RemoveAll([old.Cue, old.Ring]);
            // DR-CELL-3: a focused value in error keeps its accent box; the danger box is drawn 1 px outside it.
            var ring = new Border { Name = "PART_ErrorRing", IsHitTestVisible = false, IsVisible = false };
            ring.Classes.Add("prop-error-ring");
            var cue = new EditCue(box, presenter, Token("PropCueOffset"));
            cue.Bind(EditCue.StrokeProperty, cue.GetResourceObservable("PrimaryBrush"));
            panel.Children.Add(ring);
            panel.Children.Add(cue);
            cues[box] = (cue, ring);
            UpdateCue(box);
        };
        box.PropertyChanged += (_, change) =>
        {
            if (change.Property == IsFocusedProperty || change.Property == IsEnabledProperty) UpdateCue(box);
        };
        box.TextChanged += (_, _) =>
        {
            UpdateCue(box);
            UpdateDirty(box);
        };
    }

    private void SetError(TextBox box, bool error)
    {
        box.Classes.Set("error", error);
        UpdateCue(box);
    }

    /// <summary>The dotted underline shows at rest only; focus or an error replaces it with a box (SC 1.4.1, 2.4.7).</summary>
    private void UpdateCue(TextBox box)
    {
        if (!cues.TryGetValue(box, out var parts)) return;
        bool error = box.Classes.Contains("error");
        parts.Cue.IsVisible = !box.IsFocused && !error && !string.IsNullOrEmpty(box.Text);
        parts.Ring.IsVisible = box.IsFocused && error;
        parts.Cue.InvalidateVisual();
    }

    private void UpdateDirty(TextBox box)
    {
        if (!inputOwners.TryGetValue(box, out var view)) return;
        // A refused value keeps the 62 px box (the error state); only a fresh edit widens the field.
        bool dirty = box.IsEnabled && Dirty(box) && !RefusedAlready(view, box);
        if (box.Classes.Contains("dirty") == dirty) return;
        box.Classes.Set("dirty", dirty);
        Layout(view);
    }

    private static void FitEnumTemplate(INameScope scope)
    {
        // Fluent reserves a 32 px column for the drop-down glyph; B draws a small ▾ right after the text.
        if (scope.Find<PathIcon>("DropDownGlyph") is { Parent: Grid grid } && grid.ColumnDefinitions.Count == 2)
            grid.ColumnDefinitions = new ColumnDefinitions("*,Auto");
    }

    /// <summary>
    /// CL-3 option A: the dotted underline under an editable value's text, drawn inside the TextBox template. It is sized
    /// to the text (the presenter's layout, after right alignment and scrolling) and snapped to whole DIPs, so the 1 px line
    /// covers whole device pixels at 1× and 2×.
    /// </summary>
    public sealed class EditCue : Control
    {
        public static readonly StyledProperty<IBrush?> StrokeProperty = AvaloniaProperty.Register<EditCue, IBrush?>(nameof(Stroke));

        private readonly TextBox box;
        private readonly TextPresenter presenter;
        private readonly double offset;

        static EditCue() => AffectsRender<EditCue>(StrokeProperty);

        public EditCue(TextBox box, TextPresenter presenter, double offset)
        {
            this.box = box;
            this.presenter = presenter;
            this.offset = offset;
            Name = "PART_EditCue";
            IsHitTestVisible = false;
            presenter.LayoutUpdated += (_, _) => InvalidateVisual();
        }

        public IBrush? Stroke
        {
            get => GetValue(StrokeProperty);
            set => SetValue(StrokeProperty, value);
        }

        /// <summary>The underline as drawn, in this control's coordinates; null when there is no text to underline.</summary>
        public (Point Start, Point End)? Line()
        {
            string text = presenter.Text ?? box.Text ?? "";
            if (text.Length == 0 || TopLevel.GetTopLevel(this) is not { } root) return null;
            var layout = presenter.TextLayout;
            var rects = layout.HitTestTextRange(0, text.Length).ToList();
            if (rects.Count == 0) return null;
            double left = rects.Min(rect => rect.Left), right = rects.Max(rect => rect.Right);
            if (presenter.TranslatePoint(default, this) is not { } origin || this.TranslatePoint(default, root) is not { } absolute) return null;
            double start = origin.X + left, end = origin.X + right;
            if (presenter.FindAncestorOfType<ScrollViewer>() is { } viewer && viewer.TranslatePoint(default, this) is { } port)
            {
                start = Math.Max(start, port.X);
                end = Math.Min(end, port.X + viewer.Bounds.Width);
            }
            double x0 = Math.Round(absolute.X + start) - absolute.X;
            double x1 = Math.Round(absolute.X + end) - absolute.X;
            double top = Math.Round(absolute.Y + origin.Y + layout.Baseline + offset) - absolute.Y;
            return x1 > x0 ? (new Point(x0, top + 0.5), new Point(x1, top + 0.5)) : null;
        }

        public override void Render(DrawingContext context)
        {
            if (Stroke is not { } stroke || Line() is not { } line) return;
            context.DrawLine(new Pen(stroke, 1, new DashStyle([1, 1], 0)), line.Start, line.End);
        }
    }

    // ---------------- inputs: commit, refuse, escape, nudge ----------------

    private void WireInput(TextBox box)
    {
        // Tunnel: the field sees Return, Tab, Esc and the run arrows before TextBox moves the caret with them.
        box.AddHandler(KeyDownEvent, OnInputKeyDown, RoutingStrategies.Tunnel);
        box.AddHandler(KeyUpEvent, OnInputKeyUp, RoutingStrategies.Tunnel);
        box.LostFocus += OnInputLostFocus;
        if (!pooledInputs.ContainsValue(box)) WireCue(box);
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || !inputOwners.TryGetValue(box, out var view)) return;
        switch (e.Key)
        {
            case Key.Enter:
                e.Handled = true;
                TrackPending(CommitAsync(view, box));
                break;
            case Key.Tab:
                e.Handled = true;
                if (Dirty(box) && !RefusedAlready(view, box)) TrackPending(CommitAsync(view, box));
                var direction = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? NavigationDirection.Previous : NavigationDirection.Next;
                (TopLevel.GetTopLevel(this) as IInputRoot)?.KeyboardNavigationHandler?.Move(box, direction, e.KeyModifiers);
                break;
            case Key.Escape:
                e.Handled = true;
                Escape(view, box);
                break;
            case Key.Up or Key.Down when view.Row.Nudge && PropertiesFieldNudge.Active && !Dirty(box) && !errors.ContainsKey(view.Row.Key):
                e.Handled = true;
                if (view.Row.Key is "tip:le-corner" or "tip:te-corner") CornerNudgeStep(view, box, e.Key == Key.Up ? 1 : -1, e.KeyModifiers);
                else NudgeStep(view, box, e.Key == Key.Up ? 1 : -1, e.KeyModifiers);
                break;
        }
    }

    private void OnInputKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Up or Key.Down)) return;
        if (cornerRun is { } corner && ReferenceEquals(corner.Box, sender))
        {
            e.Handled = true;
            TrackPending(EndCornerRunAsync(commit: true));
            return;
        }
        if (run is not { } active || !ReferenceEquals(active.Box, sender)) return;
        e.Handled = true;
        TrackPending(EndRunAsync(GestureEnd.KeyUp));
    }

    private void OnInputLostFocus(object? sender, RoutedEventArgs e)
    {
        if (rendering || sender is not TextBox box || !inputOwners.TryGetValue(box, out var view)) return;
        if (run?.Box == box)
        {
            TrackPending(EndRunAsync(GestureEnd.KeyUp));
            return;
        }
        if (cornerRun?.Box == box)
        {
            TrackPending(EndCornerRunAsync(commit: true));
            return;
        }
        // UI-39: leaving a field commits it; focus goes where it was sent (pendingControls prevents double-commit after Tab).
        if (Dirty(box) && !RefusedAlready(view, box)) TrackPending(CommitAsync(view, box));
    }

    private bool RefusedAlready(RowView view, TextBox box) =>
        errors.TryGetValue(view.Row.Key, out var error) && error.Text == (box.Text ?? "");

    private void Escape(RowView view, TextBox box)
    {
        if (run?.Box == box)
        {
            TrackPending(EndRunAsync(GestureEnd.Escape));
            return;
        }
        if (cornerRun?.Box == box)
        {
            TrackPending(EndCornerRunAsync(commit: false));
            return;
        }
        if (Dirty(box) || errors.ContainsKey(view.Row.Key))
        {
            errors.Remove(view.Row.Key);
            box.Text = shown.GetValueOrDefault(box, Quantity.ForField(view.Row.Value));
            if (boundController is { } controller) Bind(controller);
            return;
        }
        // F-24: a second Escape returns focus via ModelArea by active mode/curve (§10.4).
        if (view.Row.Target is not null)
            this.FindAncestorOfType<ShellHost>()?.ModelView.FocusActiveEditor(view.Row.Target);
    }

    private Task<bool> CommitAsync(RowView view, TextBox box)
    {
        if (view.Row.Key.StartsWith("w:", StringComparison.Ordinal) || view.Row.Key == "tip:corner-chord") return CommitWingAsync(view, box);
        if (view.Row.Key.StartsWith("tip:", StringComparison.Ordinal)) return CommitTipInputAsync(view, box);
        if (view.Row.Group) return CommitGroupAsync(view, box);
        if (view.Row.Key == SectionThickness.RowKey) return CommitThicknessAsync(view, box);
        return CommitPointAsync(view, box);
    }

    private async Task<bool> CommitTipInputAsync(RowView view, TextBox box)
    {
        if (boundController is not { } controller || !pendingControls.Add(box)) return false;
        try
        {
            var row = view.Row;
            string typedText = box.Text ?? "";
            if (!Parse(view, box, Dimensions(), out double typed)) return false;
            CommitOutcome outcome;
            using (Hold())
            {
                try
                {
                    outcome = row.Key switch
                    {
                        "tip:le-radius" => await controller.ApplyTipRadiusAsync("leading", typed / 1000.0),
                        "tip:te-radius" => await controller.ApplyTipRadiusAsync("trailing", typed / 1000.0),
                        "tip:le-corner" => await controller.ApplyTipCornerRadiusAsync("leading", CornerMeters(typed)),
                        "tip:te-corner" => await controller.ApplyTipCornerRadiusAsync("trailing", CornerMeters(typed)),
                        "tip:cap-ratio" => await controller.ApplyTipCapAsync("rounded", typed),
                        _ => new CommitOutcome.Refused("DSL-TARGET", "Unsupported tip field.")
                    };
                }
                catch (Exception) { outcome = new CommitOutcome.Refused("DSL-NOT-ASSESSED", controller.Status); }
            }
            if (outcome is CommitOutcome.Committed committed)
            {
                errors.Remove(row.Key);
                messages.Remove(row.Key);
                useValues.Remove(row.Key);
                shown[box] = box.Text ?? "";
                Bind(controller);
                Reported?.Invoke(new StatusReport(committed.Report));
                return true;
            }
            var refused = (CommitOutcome.Refused)outcome;
            if (box.Text != typedText) box.Text = typedText;
            string? use = refused.Code is "DSL-TIP-RADIUS-BOUNDS" or WorkbenchController.TipCornerBoundsCode && refused.LimitMeters is { } limit && limit > 0
                ? $"{Quantity.TypedLength(limit)} mm" : null;
            return Refuse(view, box, refused.Copy, use);
        }
        finally { pendingControls.Remove(box); }
    }

    /// <summary>A typed corner radius in metres on the 0.01 mm grid that radii and their limits are typed and shown at, so "Use &lt;max&gt; mm" commits exactly Core's limit.</summary>
    private static double CornerMeters(double typedMillimetres) => Math.Round(typedMillimetres * 100) / 1e5;

    private void ChooseGroupMode(GroupValueMode mode)
    {
        if (groupMode == mode || boundController is not { } controller) return;
        groupMode = mode;
        errors.Remove("p:aft");
        useValues.Remove("p:aft");
        messages.Remove("p:aft");
        Bind(controller);
    }

    /// <summary>
    /// Design group-move §3.6, §3.7, Ruling 111 (9): one typed Set to or Move by for the selected points, as one undo step.
    /// A refusal keeps the typed text, names the cause (Core's words) and offers "Use <value>" by click only; a commit clears a
    /// Move by field to 0 and the row re-reads the shared or Mixed value.
    /// </summary>
    private async Task<bool> CommitGroupAsync(RowView view, TextBox box)
    {
        if (boundController is not { } controller || !pendingControls.Add(box)) return false;
        try
        {
            var row = view.Row;
            if (!Parse(view, box, Dimensions(), out double typed)) return false;
            bool span = row.Axis == RowAxis.Span;
            var mode = span ? GroupValueMode.MoveBy : groupMode;
            double amount = typed / PropertiesView.FieldScale[row.Family];
            string typedText = box.Text ?? "";
            CommitOutcome outcome;
            using (Hold())
            {
                try { outcome = await controller.ApplyGroupValueAsync(mode, span ? GroupValueAxis.Span : GroupValueAxis.Value, amount); }
                catch (Exception) { outcome = new CommitOutcome.Refused("DSL-NOT-ASSESSED", controller.Status); }
            }
            if (outcome is CommitOutcome.Committed)
            {
                errors.Remove(row.Key); messages.Remove(row.Key); useValues.Remove(row.Key);
                // Move by clears to 0, and so does Set to once it re-reads the shared value: the row shows the model's text again.
                shown[box] = box.Text = mode == GroupValueMode.MoveBy ? "0" : typedText;
                Bind(controller);
                return true;
            }
            var refused = (CommitOutcome.Refused)outcome;
            if (box.Text != typedText) box.Text = typedText;
            return Refuse(view, box, refused.Copy, UseOffer(refused, row, mode, typed, controller));
        }
        finally { pendingControls.Remove(box); }
    }

    /// <summary>The nearest legal value of a refused typed group entry (design §3.7, F-42): reads structured bounds on CommitOutcome.Refused.</summary>
    private static string? UseOffer(CommitOutcome.Refused refused, PropertyRow row, GroupValueMode mode, double typed, WorkbenchController controller)
    {
        if (mode == GroupValueMode.SetTo)
            return refused.Code == TipChord.RefusalCode && controller.Estimates is { } wing
                ? TipChord.FormatMm(TipChord.MinimumMeters(wing.RootChordMeters)) : null;
        if (refused.MaxMoveAmount is not double amount) return null;
        // Core words the amount in the field's own unit at two decimals, so the Use label and the message agree (Ruling 116, finding 11).
        return Quantity.WithUnit((typed < 0 ? Quantity.Minus.ToString() : "") + Quantity.Typed(amount), row.Unit ?? "");
    }

    private async Task<bool> CommitWingAsync(RowView view, TextBox box)
    {
        if (boundController is not { } controller || !pendingControls.Add(box)) return false;
        try
        {
            var row = view.Row;
            string typedText = box.Text ?? "";
            string text = typedText.Trim();
            if (text.Length == 0) return Refuse(view, box, PropertyCopy.NotANumber(row.Label));
            bool parsed = UnitEntry.TryParse(text, UnitFamily.Length, Dimensions(), out var entry);
            // Fast synchronous validation when the foil is certified: invalid or non-positive values refuse immediately without background work.
            if (controller.Inspection?.Geometry.Status == GeometryStatus.Certified && !controller.IsAnalysis && controller.Draft is null && controller.Gesture == GestureState.Idle)
            {
                if (!parsed) return Refuse(view, box, PropertyCopy.NotANumber(row.Label));
                if (entry.Value <= 0) return Refuse(view, box, PropertyCopy.NotPositive(row.Label));
            }
            CommitOutcome outcome;
            using (Hold())
            {
                Task<CommitOutcome> task = row.Key == "w:span"
                    ? controller.ApplySpanAsync(text)
                    : controller.ApplyChordAsync(row.Key switch { "w:root" => "root-chord", "tip:corner-chord" => "corner-chord", _ => "tip-chord" }, text);
                try { outcome = await task; }
                catch (Exception) { outcome = new CommitOutcome.Refused("DSL-NOT-ASSESSED", ""); }
            }
            if (outcome is CommitOutcome.Committed committed)
            {
                errors.Remove(row.Key);
                bool aboveLimit = committed.Report.Contains("above the limit", StringComparison.Ordinal);
                string? echo = parsed ? UnitEntry.Echo(text, entry with { Value = CommittedWingValue(row.Key, entry.Value) }, "mm") : null;
                // DR-STATUS-1 / DR-STATUS-3: the fit warning goes to the strip and the toast, the row keeps its state; an echo
                // goes to the strip.
                if (aboveLimit) messages[row.Key] = new RowMessage(committed.Report, MessageKind.Warning);
                else messages.Remove(row.Key);
                shown[box] = box.Text ?? "";
                Bind(controller);
                if (aboveLimit) Reported?.Invoke(new StatusReport(committed.Report, ReportKind.Warning, Toast: true));
                else if (echo is not null) Reported?.Invoke(new StatusReport(echo));
                return true;
            }
            string code = ((CommitOutcome.Refused)outcome).Code;
            // The commit's refresh re-binds the row to the accepted value; a refused typed entry keeps what was typed (Ruling 96).
            if (code is TipChord.RefusalCode or "DSL-UNIT" or "DSL-EDGES-CROSS" or "DSL-NOT-ASSESSED" && box.Text != typedText) box.Text = typedText;
            if (code == "DSL-TARGET" && row.Key == "w:tip")
            {
                messages[row.Key] = new RowMessage(PropertyCopy.TipCloses, MessageKind.Reason);
                return Refuse(view, box, PropertyCopy.TipCloses);
            }
            if (code == TipChord.RefusalCode && boundController?.Estimates is { } wing)
            {
                // Ruling 96: the refusal keeps what was typed, says what limits (root first when the root caused it), and offers
                // the legal value as a click. The text is Core's; the offer is the same one definition.
                string use = row.Key == "w:root"
                    ? TipChord.FormatMm(TipChord.MaximumRootMeters(wing.TipChordMeters, wing.RootChordMeters))
                    : TipChord.FormatMm(TipChord.MinimumMeters(wing.RootChordMeters));
                return Refuse(view, box, ((CommitOutcome.Refused)outcome).Copy, use);
            }
            return Refuse(view, box, code switch
            {
                "DSL-UNIT" => PropertyCopy.NotPositive(row.Label),
                "DSL-EDGES-CROSS" => "That would make the leading and trailing edges cross. Enter a different value.",
                "DSL-NOT-ASSESSED" => $"The new {row.Label.ToLowerInvariant()} couldn't be checked. {row.Label} is unchanged. Try again or enter a different value.",
                _ => PropertyCopy.NotANumber(row.Label)
            });
        }
        finally { pendingControls.Remove(box); }
    }

    /// <summary>The click on "Use <value>": types the offered legal value into the row and commits it as any typed entry.</summary>
    private void UseLimitValue(string key)
    {
        if (!useValues.TryGetValue(key, out string? value) || rows.GetValueOrDefault(key + "|" + RowKind.Input) is not { Input: { } box } view) return;
        box.Text = Quantity.ForField(value);   // the label shows "−", the field takes the typeable "-"
        errors.Remove(key);
        useValues.Remove(key);
        TrackPending(CommitAsync(view, box));
    }

    private double CommittedWingValue(string key, double typed)
    {
        var estimates = boundController?.Estimates;
        double? meters = key switch
        {
            "w:span" => estimates?.SpanMeters,
            "w:root" => estimates?.RootChordMeters,
            "w:tip" => estimates?.TipChordMeters,
            _ => null
        };
        return meters is double value ? value * 1000 : typed;
    }

    // ---------------- the section mode (§11.3–§11.4): one typed value is one step ----------------

    /// <summary>
    /// A typed x, y, handle angle or handle length of a section point: one step (§11.4). x takes % c or mm (converted at the
    /// edited station's chord and echoed in % in the strip); y refuses mm with its reason. A refusal is a field error at the
    /// field (UI-39) and makes no step.
    /// </summary>
    private async Task<bool> CommitSectionPointAsync(RowView view, TextBox box, WorkbenchController controller, PointRef target)
    {
        if (controller.Section is not { } mode || !pendingControls.Add(box)) return false;
        try
        {
            var curve = controller.SectionCurve(SectionPoints.Side(target.Curve));
            var point = curve?.Points.FirstOrDefault(item => item.Id == target.VertexId);
            if (curve is null || point is null) return false;
            double chord = Sections.Facts(mode.Draft.Bytes, mode.Draft.Assignment).StationChordMeters;
            double x = point.SpanMeters, y = point.Ordinate;
            string? echo = null;
            var row = view.Row;
            if (row.Axis is RowAxis.Span or RowAxis.Value)
            {
                string? refusal = SectionPoints.Parse(box.Text, row.Axis == RowAxis.Span, chord, out double fraction, out echo);
                if (refusal is not null) return Refuse(view, box, refusal);
                if (row.Axis == RowAxis.Span) x = fraction; else y = fraction;
            }
            else
            {
                var anchor = curve.Points.FirstOrDefault(item => Math.Abs(item.Index - point.Index) == 1 && item.Role == PointRole.Anchor);
                if (anchor is null) return false;
                if (!Parse(view, box, Dimensions(), out double typed)) return false;
                var (angle, length) = PropertiesView.SectionHandle(point, anchor);
                if (row.Axis == RowAxis.Angle) angle = typed;
                else length = typed / 1000 / chord;
                (x, y) = PropertiesView.SectionHandleAt(anchor, angle, length);
            }
            string? refused;
            using (Hold())
            {
                try { refused = await SectionPoints.CommitAsync(controller, target, x, y); }
                catch (Exception) { refused = "This change couldn't be checked, so it wasn't applied. Nothing changed."; }
            }
            if (refused is not null) return Refuse(view, box, refused);
            errors.Remove(row.Key);
            messages.Remove(row.Key);
            MarkShown([row.Key]);
            Bind(controller);
            if (echo is not null) Reported?.Invoke(new StatusReport(echo));
            return true;
        }
        finally { pendingControls.Remove(box); }
    }

    /// <summary>Type · both surfaces (Ruling 60): one step that sets the type on both surfaces.</summary>
    private Task CommitSectionTypeAsync(Control guard, PointRef target, string value) =>
        RunSectionStepAsync(guard, "p:type", new SectionStep.SetType(SectionPoints.Side(target.Curve), target.VertexId, value == "anchor"));

    /// <summary>Kind · both surfaces: one step. A Fixed angle keeps the tail handle's present angle.</summary>
    private Task CommitSectionKindAsync(Control guard, PointRef target, TangentKind kind)
    {
        if (boundController is not { } controller) return Task.CompletedTask;
        double? angle = null;
        if (kind == TangentKind.Angle && controller.SectionCurve(SectionPoints.Side(target.Curve)) is { } curve &&
            curve.Points.FirstOrDefault(item => item.Id == target.VertexId) is { } anchor && anchor.Index + 1 < curve.Points.Count)
            angle = PropertiesView.SectionHandle(curve.Points[anchor.Index + 1], anchor).AngleDegrees;
        return RunSectionStepAsync(guard, "t:kind", new SectionStep.SetTangent(SectionPoints.Side(target.Curve), target.VertexId, kind, angle, null));
    }

    /// <summary>Station t/c (§11.4): From the Thickness curve, or From this section.</summary>
    private Task CommitIntentAsync(Control guard, string value) =>
        RunSectionStepAsync(guard, "sec:intent", new SectionStep.Thickness(value == "source" ? ThicknessIntent.UseSource : ThicknessIntent.KeepCurrent));

    private async Task RunSectionStepAsync(Control guard, string key, SectionStep step)
    {
        if (boundController is not { } controller || !pendingControls.Add(guard)) return;
        try
        {
            if (SectionStepRequested is { } shell)
            {
                using (Hold()) await shell(step);
            }
            else
            {
                using (Hold())
                {
                    try { await controller.ApplySectionStepAsync(step); }
                    catch (ContractError error)
                    {
                        string reason = error.Reason is { Length: > 0 } r ? r : "This change couldn't be applied.";
                        messages[key] = new RowMessage($"{reason} Nothing changed.", MessageKind.Error);
                    }
                }
            }
            Bind(controller);
        }
        finally { pendingControls.Remove(guard); }
    }


    private async Task<bool> CommitPointAsync(RowView view, TextBox box)
    {
        if (boundController is not { } controller || view.Row.Target is not { } target) return false;
        if (target.Curve is "upper" or "lower") return await CommitSectionPointAsync(view, box, controller, target);
        if (!pendingControls.Add(box)) return false;
        try
        {
            Func<string, CurveView?> curves = controller.CurveFor;
            if (PropertiesView.Find(curves, target) is not { } point) return false;
            var dims = Dimensions();
            var echoes = new Dictionary<string, string>(StringComparer.Ordinal);
            var committedKeys = new List<string> { view.Row.Key };
            (double Span, double Aft) destination;
            RowMessage? hint = null;
            if (view.Row.Axis is RowAxis.Span or RowAxis.Value)
            {
                // One intent, one undo row: a dirty From root and value of the same point commit together.
                double span = point.SpanMeters, value = point.Ordinate;
                foreach (var field in PositionFields(target))
                {
                    if (field.Input is not { } input) continue;
                    bool include = field == view || input.IsEnabled && Dirty(input);
                    if (!include) continue;
                    if (!Parse(field, input, dims, out double typed)) return false;
                    (span, value) = field.Row.Axis == RowAxis.Span ? (typed / PropertiesView.FieldScale[UnitFamily.Length], value)
                        : (span, typed / PropertiesView.FieldScale[field.Row.Family]);
                    if (!committedKeys.Contains(field.Row.Key)) committedKeys.Add(field.Row.Key);
                    if (UnitEntry.TryParse(input.Text, field.Row.Family, dims, out var entry))
                    {
                        if (UnitEntry.Echo(input.Text!, entry, field.Row.Unit ?? "") is { } echo) echoes[field.Row.Key] = echo;
                        hint ??= UnitEntry.Hint(entry, field.Row.Family);
                    }
                }
                destination = (span, value);
            }
            else
            {
                if (!Parse(view, box, dims, out double value)) return false;
                destination = PropertiesView.Destination(view.Row, point, value, curves, controller.Planform);
                if (UnitEntry.TryParse(box.Text, view.Row.Family, dims, out var entry) &&
                    UnitEntry.Echo(box.Text!, entry, view.Row.Unit ?? "") is { } echo)
                    echoes[view.Row.Key] = echo;
            }
            string typedText = box.Text ?? "";
            var outcome = await RunTypedGestureAsync(controller, target, destination);
            switch (outcome)
            {
                case GestureOutcome.Committed:
                    foreach (var key in committedKeys) { errors.Remove(key); messages.Remove(key); }
                    MarkShown(committedKeys);
                    Bind(controller);
                    // DR-STATUS-3: unit and expression echoes go to the strip, not under the field. MC-19: a value Core clamped
                    // (twist or t/c past the domain) says so with Core's number, as a warning (COPY-168); MC-20: a t/c under
                    // 1 % warns with the fraction hint (COPY-169).
                    if (view.Row.Axis == RowAxis.Value && controller.LastGestureClamped &&
                        PropertiesView.ReadValue(view.Row, curves) is { } reached &&
                        UnitEntry.TryParse(typedText, view.Row.Family, dims, out var asked))
                    {
                        string copy = PropertyCopy.Clamped(typedText, Quantity.WithUnit(Quantity.Typed(reached), view.Row.Unit ?? ""), asked.Value > reached);
                        messages[view.Row.Key] = new RowMessage(copy, MessageKind.Warning);
                        RenderRow(view.Row, []);
                        Reported?.Invoke(new StatusReport(copy, ReportKind.Warning));
                    }
                    else if (hint is not null)
                    {
                        messages[view.Row.Key] = hint;
                        RenderRow(view.Row, []);
                        Reported?.Invoke(new StatusReport(hint.Text, ReportKind.Warning));
                    }
                    else if (echoes.Count > 0) Reported?.Invoke(new StatusReport(string.Join(" ", echoes.Values)));
                    return true;
                case GestureOutcome.Refused refused:
                    return Refuse(view, box, refused.Copy);
                case null:
                    return Refuse(view, box, controller.Status);
                default:
                    MarkShown([view.Row.Key]);
                    Bind(controller);
                    return true;
            }
        }
        finally { pendingControls.Remove(box); }
    }

    /// <summary>The shown From root and value fields of one point (or handle), which commit as one gesture.</summary>
    private IEnumerable<RowView> PositionFields(PointRef target) =>
        (shownModel?.Blocks ?? []).SelectMany(group => group.Rows)
            .Where(row => row.Kind == RowKind.Input && row.Axis is RowAxis.Span or RowAxis.Value && row.Target == target)
            .Select(row => rows.GetValueOrDefault(row.Key + "|Input")).OfType<RowView>();


    private bool Parse(RowView view, TextBox box, IReadOnlyDictionary<string, double> dims, out double value)
    {
        var row = view.Row;
        value = double.NaN;
        if (!UnitEntry.TryParse(box.Text, row.Family, dims, out var entry))
            return Refuse(view, box, PropertyCopy.NotANumber(row.Label));
        if (row.MustBePositive && entry.Value <= 0)
            return Refuse(view, box, PropertyCopy.NotPositive(row.Label));
        if (row.AngleBounded && Math.Abs(entry.Value) >= 90)
            return Refuse(view, box, PropertyCopy.AngleOutOfRange(row.Label, PropertiesView.AngleSense(row)));
        value = entry.Value;
        return true;
    }

    /// <summary>PG-22 / B10: an error is announced once per failed commit, never on a re-render.</summary>
    private bool Refuse(RowView view, TextBox box, string message, string? use = null)
    {
        string before = view.Message.Text ?? "";
        errors[view.Row.Key] = (box.Text ?? "", message);
        if (use is null) useValues.Remove(view.Row.Key); else useValues[view.Row.Key] = use;
        messages.Remove(view.Row.Key);
        RenderRow(view.Row, []);
        if (before == message)
        {
            // The same error again: clear and set, so the live region speaks this failed commit too.
            view.Message.Text = "";
            view.Message.Text = message;
        }
        SetError(box, true);
        UpdateDirty(box);
        AutomationProperties.SetHelpText(box, HelpText(view));
        if (view.Root.IsKeyboardFocusWithin) BringRowIntoView(view);
        return false;
    }

    /// <summary>A typed edit is one gesture and one undo row; a handle edited from its anchor keeps the anchor selected.</summary>
    private async Task<GestureOutcome?> RunTypedGestureAsync(WorkbenchController controller, PointRef target, (double Span, double Aft) destination)
    {
        using (Hold())
        {
            var selection = controller.Selection;
            if (!controller.BeginGesture(target, GestureInput.Typed)) return null;
            controller.Select(selection);
            controller.UpdateGesture(destination.Span, destination.Aft);
            controller.FlushGestureFrame();
            try { return await controller.EndGestureAsync(GestureEnd.Release); }
            catch (Exception)
            {
                return new GestureOutcome.Refused("DSL-NOT-ASSESSED",
                    "This change couldn't be checked, so it wasn't applied. Nothing changed.");
            }
        }
    }

    private void NudgeStep(RowView view, TextBox box, int direction, KeyModifiers modifiers)
    {
        if (boundController is not { } controller || view.Row.Target is not { } target) return;
        if (run is null)
        {
            // The run steps from where the point was when it began: a snapshot of its curve and the plan.
            if (controller.CurveFor(target.Curve) is not { } startCurve) return;
            CurveView? Start(string curve) => curve == target.Curve ? startCurve : null;
            if (PropertiesView.ReadValue(view.Row, Start) is not { } origin) return;
            using (Hold())
            {
                var selection = controller.Selection;
                if (!controller.BeginGesture(target, GestureInput.Typed)) return;
                controller.Select(selection);
            }
            var start = PropertiesView.Find(Start, target)!;
            run = new NudgeRun(view, box, target, Start, controller.Planform, origin, origin, (start.SpanMeters, start.Ordinate));
        }
        var active = run;
        // COPY-163: ⌘ (Ctrl on Windows) 0.01, Shift 1, plain 0.1 — in the field's unit (mm, °, %).
        double step = modifiers.HasFlag(KeyModifiers.Meta) || modifiers.HasFlag(KeyModifiers.Control) ? 0.01
            : modifiers.HasFlag(KeyModifiers.Shift) ? 1 : 0.1;
        double next = Math.Round(active.Value + direction * step, 6);
        if (view.Row.AngleBounded && Math.Abs(next) >= 90)
        {
            StopsHere();
            return;
        }
        var destination = RunTarget(active, next);
        controller.UpdateGesture(destination.Span, destination.Aft);
        controller.FlushGestureFrame();
        double reached = PropertiesView.ReadValue(view.Row, controller.CurveFor) is { } value ? value : next;
        if (view.Row.AngleBounded && Math.Abs(reached - active.Value) < step / 4)
        {
            // MC-23: Core's ordering clamp holds a handle short of ±90°. The run stops at its last position, so a run
            // that never got past the bound changes nothing and makes no undo row.
            controller.UpdateGesture(active.Accepted.Span, active.Accepted.Aft);
            controller.FlushGestureFrame();
            StopsHere();
            return;
        }
        run = active with { Value = reached, Accepted = destination };
        SetShown(box, Quantity.ForField(Quantity.Typed(reached)));
    }

    /// <summary>MC-23: a run held at the angle bound stops there and says so (COPY-170) in the strip; a gesture warning never toasts.</summary>
    private void StopsHere() => Reported?.Invoke(new StatusReport(PropertyCopy.AngleRunStops, ReportKind.Warning));

    private static (double Span, double Aft) RunTarget(NudgeRun active, double value) =>
        PropertiesView.Destination(active.View.Row, PropertiesView.Find(active.Start, active.Target)!, value, active.Start, active.Plan);

    private async Task EndRunAsync(GestureEnd reason)
    {
        if (run is not { } active || boundController is not { } controller) return;
        run = null;
        GestureOutcome? outcome = null;
        using (Hold())
        {
            try { outcome = await controller.EndGestureAsync(reason); }
            catch (Exception) { outcome = null; }
        }
        var row = active.View.Row;
        string? report = null;
        if (outcome is GestureOutcome.Committed)
        {
            // PG-08: the new value is reported once, in the strip, on release.
            string value = Quantity.Typed(PropertiesView.ReadValue(row, controller.CurveFor) is { } now ? now : active.Value);
            report = $"{row.Label} {Quantity.WithUnit(value, row.Unit ?? "")}.";
            messages.Remove(row.Key);
        }
        else if (reason == GestureEnd.Escape)
            messages.Remove(row.Key);
        shown.Remove(active.Box);
        Bind(controller);
        if (report is not null) Reported?.Invoke(new StatusReport(report));
    }

    private sealed record NudgeRun(RowView View, TextBox Box, PointRef Target, Func<string, CurveView?> Start, PlanformView? Plan,
        double Origin, double Value, (double Span, double Aft) Accepted);

    /// <summary>A corner radius nudge run (spec B1): the keys step the field at the house ladder; the key release commits once.</summary>
    private sealed record CornerRun(RowView View, TextBox Box, string Rail, double Origin, double Value);
    private CornerRun? cornerRun;

    private void CornerNudgeStep(RowView view, TextBox box, int direction, KeyModifiers modifiers)
    {
        if (boundController is not { } controller) return;
        string rail = view.Row.Key == "tip:le-corner" ? "leading" : "trailing";
        var facts = controller.TipCorners;
        if (cornerRun is null)
        {
            double origin = (rail == "leading" ? facts?.LeadingRadiusMeters : facts?.TrailingRadiusMeters)
                            ?? controller.CurveFor(rail)?.Corner?.RadiusMeters ?? 0;
            cornerRun = new CornerRun(view, box, rail, origin, origin);
        }
        // COPY-163: ⌘ (Ctrl on Windows) 0.01, Shift 1, plain 0.1 mm; the run stays on the 0.01 mm grid, between 0 and the largest that fits.
        double step = modifiers.HasFlag(KeyModifiers.Meta) || modifiers.HasFlag(KeyModifiers.Control) ? 1e-5
            : modifiers.HasFlag(KeyModifiers.Shift) ? 1e-3 : 1e-4;
        double max = (rail == "leading" ? facts?.LeadingMaxRadiusMeters : facts?.TrailingMaxRadiusMeters) ?? double.PositiveInfinity;
        double next = Math.Clamp(Math.Round((cornerRun.Value + direction * step) * 1e5) / 1e5, 0, max);
        cornerRun = cornerRun with { Value = next };
        SetShown(box, Quantity.ForField(Quantity.TypedLength(next)));
    }

    private async Task EndCornerRunAsync(bool commit)
    {
        if (cornerRun is not { } active || boundController is not { } controller) return;
        cornerRun = null;
        if (commit && active.Value != active.Origin)
        {
            CommitOutcome outcome;
            using (Hold())
            {
                try { outcome = await controller.ApplyTipCornerRadiusAsync(active.Rail, active.Value); }
                catch (Exception) { outcome = new CommitOutcome.Refused("DSL-NOT-ASSESSED", controller.Status); }
            }
            if (outcome is CommitOutcome.Refused refused)
            {
                string? use = refused.Code == WorkbenchController.TipCornerBoundsCode && refused.LimitMeters is { } limit ? $"{Quantity.TypedLength(limit)} mm" : null;
                Refuse(active.View, active.Box, refused.Copy, use);
                return;
            }
            errors.Remove(active.View.Row.Key);
            Reported?.Invoke(new StatusReport(((CommitOutcome.Committed)outcome).Report));
        }
        shown.Remove(active.Box);
        Bind(controller);
    }


    // ---------------- Type and Tangent kind: one enum rule (PG-07, PG-19, DR-CELL-2) ----------------

    /// <summary>An enum value and what it has staged: arrows on the closed box stage, Return or a pick applies, Esc keeps,
    /// leaving drops and says so (DR-CELL-2 amends PG-06 / MC-1).</summary>
    private sealed class EnumField(ComboBox box, string cacheKey, string noun)
    {
        public ComboBox Box { get; } = box;
        public string CacheKey { get; } = cacheKey;
        public string Noun { get; } = noun;
        public string? Pending { get; set; }
    }

    private void RenderEnum(EnumField field, RowView view, PropertyRow row)
    {
        var box = field.Box;
        box.IsVisible = true;
        var options = row.Options ?? [];
        if (box.ItemCount != options.Count || !box.Items.OfType<ComboBoxItem>().Select(item => (item.Tag as string, item.IsEnabled))
                .SequenceEqual(options.Select(option => ((string?)option.Value, option.Enabled))))
            box.ItemsSource = options.Select(option =>
            {
                var item = new ComboBoxItem { Content = option.Text, Tag = option.Value, IsEnabled = option.Enabled };
                if (option.Reason is { } reason)
                {
                    ToolTip.SetTip(item, reason);
                    AutomationProperties.SetHelpText(item, reason);
                }
                return item;
            }).ToList();
        string shownValue = field.Pending ?? row.Value;
        int index = options.ToList().FindIndex(option => option.Value == shownValue);
        if (box.SelectedIndex != index)
        {
            syncingChoice = true;
            try { box.SelectedIndex = index; }
            finally { syncingChoice = false; }
        }
        box.IsEnabled = true;
        AutomationProperties.SetName(box, row.AutomationName ?? row.Label);
        ToolTip.SetTip(box, $"Choose {row.AutomationName ?? row.Label} (Enter to apply, Esc to cancel)");
        string committed = OptionText(row, row.Value);
        string? description = field == kindField && row.Target is not { Curve: "upper" or "lower" }
            ? PropertyCopy.KindDescription(Enum.Parse<TangentKind>(shownValue)) : row.Description;
        view.Description.Text = description ?? "";
        // CB-4: while a value is staged the box says which keys apply it and which keep the committed one.
        AutomationProperties.SetHelpText(box, field.Pending is not null ? $"Return applies; Esc keeps {committed.ToLowerInvariant()}" : description);
        if (field.Pending is { } pending)
            ShowMessage(view, new RowMessage(field == kindField
                ? PropertyCopy.PendingKind(OptionText(row, pending).ToLowerInvariant(), committed.ToLowerInvariant())
                : PropertyCopy.PendingType, MessageKind.Info));
    }

    private static string OptionText(PropertyRow row, string value) =>
        row.Options?.FirstOrDefault(option => option.Value == value)?.Text ?? value;

    private RowView? EnumRowView(EnumField field) =>
        rows.TryGetValue(field.CacheKey, out var view) && view.Root.IsAttachedToVisualTree() ? view : null;

    private void OnEnumSelectionChanged(EnumField field)
    {
        if (syncingChoice || rendering || EnumRowView(field) is not { } view) return;
        if ((field.Box.SelectedItem as ComboBoxItem)?.Tag is not string value) return;
        if (field.Box.IsDropDownOpen) return;   // a pick in the open list applies when the list closes (CB-3)
        // Arrows on the closed box stage the value; Return applies it, Esc keeps the committed one, leaving drops it.
        field.Pending = value == view.Row.Value ? null : value;
        RenderEnum(field, view, view.Row);
        if (field.Pending is null) ShowMessage(view, messages.GetValueOrDefault(view.Row.Key));
    }

    private void OnEnumDropDownClosed(EnumField field)
    {
        if (EnumRowView(field) is not { } view) return;
        // CB-3: a pick that closes the list applies once; arrows then Esc closed it on the committed value (no row).
        if ((field.Box.SelectedItem as ComboBoxItem)?.Tag is string value && value != view.Row.Value)
            TrackPending(CommitEnumAsync(field, view, value));
    }

    private void OnEnumKeyDown(EnumField field, KeyEventArgs e)
    {
        if (EnumRowView(field) is not { } view || field.Box.IsDropDownOpen) return;
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (field.Pending is { } pending) TrackPending(CommitEnumAsync(field, view, pending));
        }
        else if (e.Key == Key.Escape && field.Pending is not null)
        {
            e.Handled = true;
            field.Pending = null;
            RenderEnum(field, view, view.Row);
            ShowMessage(view, messages.GetValueOrDefault(view.Row.Key));
        }
    }

    private void DropPending(EnumField field)
    {
        if (field.Pending is null || field.Box.IsDropDownOpen || EnumRowView(field) is not { } view) return;
        field.Pending = null;   // D1 / PG-19 / DR-CELL-2: leaving the box with a staged value does not apply it
        RenderEnum(field, view, view.Row);
        ShowMessage(view, messages.GetValueOrDefault(view.Row.Key));
        // CL-2: the drop is reported in the strip, so leaving is never a silent loss.
        Reported?.Invoke(new StatusReport($"{field.Noun} unchanged: {OptionText(view.Row, view.Row.Value)}."));
    }

    private Task CommitEnumAsync(EnumField field, RowView view, string value)
    {
        field.Pending = null;
        if (view.Row.Key is "tip:le-tangent" or "tip:te-tangent")
            return CommitTipTangentAsync(field.Box, view.Row.Key, value == "vertical");
        if (view.Row.Key == "tip:cap")
            return CommitTipCapAsync(field.Box, value);
        if (view.Row.Key == "tip:corner-shape")
            return CommitTipCornerShapeAsync(field.Box, view.Row.Value, value);
        if (field == intentField) return CommitIntentAsync(field.Box, value);
        if (view.Row.Target is { Curve: "upper" or "lower" } section)
            return field == kindField
                ? CommitSectionKindAsync(field.Box, section, Enum.Parse<TangentKind>(value))
                : CommitSectionTypeAsync(field.Box, section, value);
        if (field == kindField) return CommitKindAsync(field.Box, Enum.Parse<TangentKind>(value));
        return CommitTypeAsync(field.Box, view, value);
    }

    private async Task CommitTipTangentAsync(Control guard, string key, bool vertical)
    {
        if (boundController is not { } controller || !pendingControls.Add(guard)) return;
        try
        {
            string rail = key == "tip:le-tangent" ? "leading" : "trailing";
            string radiusKey = key == "tip:le-tangent" ? "tip:le-radius" : "tip:te-radius";
            CommitOutcome outcome;
            using (Hold())
            {
                try { outcome = await controller.ApplyTipTangentAsync(rail, vertical); }
                catch (Exception) { outcome = new CommitOutcome.Refused("DSL-NOT-ASSESSED", controller.Status); }
            }
            if (outcome is CommitOutcome.Committed committed)
            {
                messages.Remove(key);
                errors.Remove(radiusKey);
                useValues.Remove(radiusKey);
                Reported?.Invoke(new StatusReport(committed.Report));
            }
            else if (outcome is CommitOutcome.Refused refused)
                messages[key] = new RowMessage(refused.Copy, MessageKind.Error);
            Bind(controller);
        }
        finally { pendingControls.Remove(guard); }
    }

    /// <summary>Corner shape (spec B1): one commit. Picking Rounded corners from Sharp seeds visible radii (Core) and focuses the LE radius row.</summary>
    private async Task CommitTipCornerShapeAsync(Control guard, string from, string shape)
    {
        if (boundController is not { } controller || !pendingControls.Add(guard)) return;
        try
        {
            CommitOutcome outcome;
            using (Hold())
            {
                try { outcome = await controller.ApplyTipCornerShapeAsync(shape); }
                catch (Exception) { outcome = new CommitOutcome.Refused("DSL-NOT-ASSESSED", controller.Status); }
            }
            if (outcome is CommitOutcome.Committed committed)
            {
                foreach (string key in new[] { "tip:corner-shape", "tip:le-corner", "tip:te-corner" })
                {
                    messages.Remove(key);
                    errors.Remove(key);
                    useValues.Remove(key);
                }
                Reported?.Invoke(new StatusReport(committed.Report));
            }
            else if (outcome is CommitOutcome.Refused refused)
                messages["tip:corner-shape"] = new RowMessage(refused.Copy, MessageKind.Error);
            Bind(controller);
            if (outcome is CommitOutcome.Committed && from == "sharp" && shape == "radius" && pooledInputs["tip:le-corner"] is { IsEffectivelyVisible: true } le)
                le.Focus();
        }
        finally { pendingControls.Remove(guard); }
    }

    private async Task CommitTipCapAsync(Control guard, string tipMode)
    {
        if (boundController is not { } controller || !pendingControls.Add(guard)) return;
        try
        {
            double? ratio = tipMode == "rounded" ? controller.CurrentProjection?.TipCapRatio ?? TipCapMath.DefaultCapRatio : null;
            CommitOutcome outcome;
            using (Hold())
            {
                try { outcome = await controller.ApplyTipCapAsync(tipMode, ratio); }
                catch (Exception) { outcome = new CommitOutcome.Refused("DSL-NOT-ASSESSED", controller.Status); }
            }
            if (outcome is CommitOutcome.Committed committed)
            {
                messages.Remove("tip:cap");
                errors.Remove("tip:cap-ratio");
                Reported?.Invoke(new StatusReport(committed.Report));
            }
            else if (outcome is CommitOutcome.Refused refused)
                messages["tip:cap"] = new RowMessage(refused.Copy, MessageKind.Error);
            Bind(controller);
        }
        finally { pendingControls.Remove(guard); }
    }

    private async Task CommitTypeAsync(Control guard, RowView view, string value)
    {
        if (boundController is not { } controller || view.Row.Target is not { } target || !pendingControls.Add(guard)) return;
        try
        {
            var rail = controller.CurveFor(target.Curve);
            var point = rail?.Points.FirstOrDefault(item => item.Id == target.VertexId);
            if (rail is null || point is null) return;
            PointCommand command = value == "anchor" ? new PointCommand.MakeAnchor(point.Curve, point.Id) : new PointCommand.MakeControl(point.Curve, point.Id);
            CommitOutcome? outcome = null;
            using (Hold())
            {
                try { outcome = await controller.ApplyPointCommandAsync(command); }
                catch (Exception) { outcome = null; }
            }
            if (outcome is CommitOutcome.Committed committed)
            {
                int before = rail.Points.Count;
                int after = controller.CurveFor(target.Curve)?.Points.Count ?? before;
                var rows = PropertiesView.Curves[target.Curve];
                string curve = rows.Name;
                // F-42: read structured MaxDeviationText directly instead of regex-parsing English report copy.
                string largest = committed.MaxDeviationText is { Length: > 0 } dev ? $" Largest change {dev}." : "";
                string report = value == "anchor"
                    ? $"{curve} point {point.Index + 1} is now an anchor point with 2 handles. The {rows.Noun} gained {after - before} points ({before} → {after}).{largest}"
                    : $"{curve} point {point.Index + 1} is now a control point. Its handles are removed; the {rows.Noun} has {after} points (was {before}).{largest}";
                messages.Remove("p:type");
                Reported?.Invoke(new StatusReport(report));
            }
            else if (outcome is CommitOutcome.Refused refused)
                messages["p:type"] = new RowMessage(refused.Copy, MessageKind.Error);
            Bind(controller);
        }
        finally { pendingControls.Remove(guard); }
    }

    private async Task CommitKindAsync(Control guard, TangentKind kind)
    {
        if (rendering || boundController is not { } controller ||
            !rows.TryGetValue(kindField.CacheKey, out var view) || view.Row.Target is not { } target ||
            PropertiesView.Find(controller.CurveFor, target) is not { } anchor || !pendingControls.Add(guard))
            return;
        try
        {
            Func<string, CurveView?> curves = controller.CurveFor;
            if (anchor.Kind != kind)
            {
                // On a handle the kind keeps the selected handle and moves the other one (COPY-162).
                string? keep = controller.Selection is Selection.Points { Items.Count: 1 } points &&
                               PropertiesView.Find(curves, points.Items[0]) is { AnchorId: { } owner } handle && owner == anchor.Id
                    ? handle.Id : null;
                CommitOutcome? outcome = null;
                using (Hold())
                {
                    try { outcome = await controller.ApplyPointCommandAsync(new PointCommand.SetTangent(anchor.Curve, anchor.Id, kind, keep)); }
                    catch (Exception) { outcome = null; }
                }
                if (outcome is CommitOutcome.Refused refused)
                    messages["t:kind"] = new RowMessage(refused.Copy, MessageKind.Error);
                else if (outcome is not null)
                {
                    // MC-11 / PG-33: the report comes from the operation — the kind, and on a handle which handle it kept.
                    string kept = keep is null ? ""
                        : PropertiesView.Find(curves, new PointRef(anchor.Curve, keep)) is { } keptHandle && keptHandle.Index > anchor.Index
                            ? " Kept the handle toward the tip; the other one moved." : " Kept the handle toward the root; the other one moved.";
                    string report = $"{PropertiesView.Curves[anchor.Curve].Name} point {anchor.Index + 1} is now {kind}.{kept}";
                    messages.Remove("t:kind");
                    Reported?.Invoke(new StatusReport(report));
                }
            }
            // Tangent_KindChange_KeepsFocusOnKindBox: the box is persistent, so a re-render leaves focus on it.
            Bind(controller);
        }
        finally { pendingControls.Remove(guard); }
    }

    // ---------------- pane keys, crumb, recovery ----------------

    private void OnPaneKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || boundController is not { } controller) return;
        bool command = e.KeyModifiers.HasFlag(KeyModifiers.Meta) || e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (e.Key == Key.C && command && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            // PG-25: ⌘⇧C (Ctrl+Shift+C) copies the selection's rows from anywhere in the pane, keyboard only.
            e.Handled = true;
            CopyLines(shownModel?.Groups ?? []);
            return;
        }
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (focused is TextBox) return;
        if ((e.Key == Key.F10 && e.KeyModifiers.HasFlag(KeyModifiers.Shift) || e.Key == Key.Apps) &&
            focused is ToggleButton { TemplatedParent: Expander { ContextMenu: { } menu } group })
        {
            e.Handled = true;
            menu.Open(group);
        }
        else if (e.Key == Key.Escape && IdentityCrumbLink.Tag is PointRef parent)
        {
            // PG-12 / PG-28 / F-45: Esc on a handle selection selects its anchor or end, deriving parent title from the model.
            e.Handled = true;
            string parentTitle = ParentTitle(controller, parent);
            controller.Select(new Selection.Points([parent]));
            Reported?.Invoke(new StatusReport($"Selected {parentTitle}."));
        }
        else if (e.Key == Key.C && (e.KeyModifiers.HasFlag(KeyModifiers.Meta) || e.KeyModifiers.HasFlag(KeyModifiers.Control)) &&
                 copyTarget is { } key && rows.TryGetValue(key, out var view))
        {
            e.Handled = true;
            CopyRow(view.Row.Key, withUnit: true);
        }
    }

    /// <summary>The rows as "label value unit" lines, one per row (PG-25).</summary>
    private void CopyLines(IReadOnlyList<PropertyGroup> groups)
    {
        var lines = Copyable(groups).Select(row => $"{row.Label} {RowCopyText(row, withUnit: true)}").ToList();
        if (lines.Count > 0) Write(string.Join("\n", lines));
    }

    private void GoToCrumb()
    {
        if (IdentityCrumbLink.Tag is PointRef parent) boundController?.Select(new Selection.Points([parent]));
    }

    private void ResumeRecoveryIfNeeded(WorkbenchController controller)
    {
        if (controller.Draft is not null || resumingRecovery || !controller.HasRecovery) return; // the draft first: a drag frame reads no session state here
        resumingRecovery = true;
        try { controller.ResumeRecovery(); }
        finally { resumingRecovery = false; }
    }

    private static string ParentTitle(WorkbenchController controller, PointRef parent)
    {
        if (parent.Curve is "upper" or "lower")
        {
            var curve = controller.SectionCurve(SectionPoints.Side(parent.Curve));
            var point = curve?.Points.FirstOrDefault(item => item.Id == parent.VertexId);
            if (curve is not null && point is not null)
                return point.Role == PointRole.Nose
                    ? "Nose"
                    : $"{SectionPoints.Surface(parent.Curve)} surface · point {point.Index + 1} of {curve.Points.Count}";
        }
        else if (controller.CurveFor(parent.Curve) is { } rail &&
                 rail.Points.FirstOrDefault(item => item.Id == parent.VertexId) is { } point &&
                 PropertiesView.Curves.TryGetValue(parent.Curve, out var curve))
        {
            return point.Role switch
            {
                PointRole.RootEnd => $"{curve.Name} · root end",
                PointRole.TipEnd => $"{curve.Name} · tip end",
                _ => $"{curve.Name} · point {point.Index + 1} of {rail.Points.Count}"
            };
        }
        return parent.Curve;
    }

    private Task ApplyRecoveryAsync()
    {
        if (boundController is not { } controller || !pendingControls.Add(RecoveryApplyButton)) return Task.CompletedTask;
        try
        {
            if (controller.Draft is null && controller.HasRecovery)
                controller.ResumeRecovery();
            // Apply() certifies an unlatched resumed recovery draft via AssessDraftNow() synchronously before committing.
            controller.Apply();
        }
        finally { pendingControls.Remove(RecoveryApplyButton); }
        return Task.CompletedTask;
    }

    // ---------------- helpers ----------------

    private Dictionary<string, double> Dimensions()
    {
        var estimates = boundController?.Estimates;
        var plan = boundController?.Planform;
        return new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["span"] = estimates?.SpanMeters ?? plan?.HalfSpanMeters ?? 0,
            ["root_chord"] = estimates?.RootChordMeters ?? 0,
            ["tip_chord"] = estimates?.TipChordMeters ?? 0
        };
    }

    /// <summary>F-12: the placed frame at a station of the accepted revision (Core's Placement.Frame), or null when it cannot be placed.</summary>
    private static StationFrame? StationFrameAt(WorkbenchController controller, double eta)
    {
        if (controller.Inspection is null) return null;
        try { return Placement.Frame(System.Text.Encoding.UTF8.GetBytes(controller.AcceptedSource), eta); }
        catch (ContractError) { return null; }
    }

    private bool Dirty(TextBox box) => shown.TryGetValue(box, out var text) && (box.Text ?? "") != text;

    private void SetShown(TextBox box, string text)
    {
        shown[box] = text;
        if (box.Text != text) box.Text = text;
    }

    private void MarkShown(IEnumerable<string> keys)
    {
        foreach (var key in keys)
            if (rows.TryGetValue(key + "|Input", out var view) && view.Input is { } input)
                shown[input] = input.Text ?? "";
    }

    private static string SelectionKey(Selection selection) => selection switch
    {
        Selection.Points points => "points:" + string.Join(",", points.Items.Select(item => item.Curve + "/" + item.VertexId)),
        Selection.Station station => "station:" + station.Index.ToString(CultureInfo.InvariantCulture),
        _ => selection.GetType().Name
    };

    private static T Detach<T>(T control) where T : Control
    {
        switch (control.Parent)
        {
            case Panel panel: panel.Children.Remove(control); break;
            case Decorator decorator when ReferenceEquals(decorator.Child, control): decorator.Child = null; break;
        }
        return control;
    }

    /// <summary>Brings a panel's children to the desired list without detaching the ones already in place (focus stays).</summary>
    private static void Sync(Panel panel, IReadOnlyList<Control> desired)
    {
        var children = panel.Children;
        if (children.SequenceEqual(desired)) return;
        var keep = new HashSet<Control>(desired);
        for (int index = children.Count - 1; index >= 0; index--)
            if (!keep.Contains(children[index])) children.RemoveAt(index);
        for (int index = 0; index < desired.Count; index++)
        {
            var control = desired[index];
            if (index < children.Count && ReferenceEquals(children[index], control)) continue;
            int at = children.IndexOf(control);
            if (at >= 0) children.RemoveAt(at);
            else Detach(control);
            children.Insert(index, control);
        }
    }

    private static string Part(string prefix, string key) => prefix + "_" + key.Replace(':', '_').Replace('-', '_');

    private static string UnitName(string key) => key switch
    {
        "w:span" => "SpanUnit",
        "w:root" => "RootChordUnit",
        "w:tip" => "TipChordUnit",
        _ => Part("Unit", key)
    };

    private static string ValueName(string key) => key switch
    {
        "e:mean" => "MeanChordText",
        "e:mac" => "MacText",
        "e:maxtc" => "MaxTcText",
        "e:ar" => "AspectText",
        "e:area" => "AreaEstimateText",
        "w:tip" => "TipClosedText",
        "p:type" => "TypeReadOnly",
        _ => Part("Value", key)
    };

    private static string MessageName(string key) => key switch
    {
        "w:root" => "ChordWarningText",
        _ => Part("Message", key)
    };

    private static string GlyphPath(IdentityGlyph glyph) => glyph switch
    {
        IdentityGlyph.Foil => "M1,9 Q8,2 15,8 Q8,12 1,9 Z",
        IdentityGlyph.Control => "M8,3 A5,5 0 1 1 7.99,3 Z",
        IdentityGlyph.Anchor => "M3,3 L13,3 L13,13 L3,13 Z",
        IdentityGlyph.End => "M8,1 L15,8 L8,15 L1,8 Z",
        IdentityGlyph.Handle => "M8,5 A3,3 0 1 1 7.99,5 Z",
        IdentityGlyph.Several => "M3,6.5 A1.5,1.5 0 1 1 2.99,6.5 Z M8,6.5 A1.5,1.5 0 1 1 7.99,6.5 Z M13,6.5 A1.5,1.5 0 1 1 12.99,6.5 Z",
        _ => "M8,1 L8,15"
    };

    private IDisposable Hold() => new RenderHold(this);

    private sealed class RenderHold : IDisposable
    {
        private PropertiesPane? pane;

        public RenderHold(PropertiesPane pane)
        {
            this.pane = pane;
            pane.holds++;
        }

        public void Dispose()
        {
            if (pane is not { } owner) return;
            pane = null;
            if (--owner.holds > 0 || !owner.bindPending) return;
            owner.bindPending = false;
            if (owner.boundController is { } controller) owner.Bind(controller);
        }
    }

    private sealed class RowView(Border outer, Border root, Grid grid, TextBlock label, TextBlock unit, TextBlock description,
        Border messageBox, TextBlock message)
    {
        public Border Outer { get; } = outer;          // carries the half-strength rule above the row
        public Border Root { get; } = root;            // the rail, the state classes and a fact's spoken name
        public Grid Grid { get; } = grid;
        public TextBlock Label { get; } = label;
        public TextBlock Unit { get; } = unit;
        public TextBlock Description { get; } = description;
        public Border MessageBox { get; } = messageBox;
        public TextBlock Message { get; } = message;
        public Control Cell { get; set; } = label;
        public bool Wide { get; set; }
        public TextBlock? Value { get; set; }
        public Path? Lock { get; set; }
        public Path? MessageIcon { get; init; }
        public HyperlinkButton? UseLink { get; init; }  // Ruling 96: "Use <value>" on a refused typed chord
        public Path? StateIcon { get; set; }           // the inline warning icon of a state-only commit warning
        public required Border Rule { get; init; }     // the half-strength rule above the row, shown after another row
        public TextBox? Input { get; set; }
        public ComboBox? Enum { get; set; }
        public HyperlinkButton? Link { get; set; }
        public (ToggleButton SetTo, ToggleButton MoveBy)? Modes { get; set; }   // the group value row's inline Set to | Move by switch
        public Border? Inline { get; set; }            // the group rows' inline slot beside the field: the switch (value row) or the "move by" tag (From root)
        public InputElement? Editor => (InputElement?)Input ?? (InputElement?)Enum ?? Link;
        public required PropertyRow Row { get; set; }
    }

    private sealed class GroupView(Border root, Expander expander, Path chevron, TextBlock title, TextBlock summary, StackPanel body,
        ContextMenu menu)
    {
        public Border Root { get; } = root;            // carries the full-strength rule under the group
        public Expander Expander { get; } = expander;
        public Path Chevron { get; } = chevron;
        public TextBlock Title { get; } = title;
        public TextBlock Summary { get; } = summary;
        public StackPanel Body { get; } = body;
        public ContextMenu Menu { get; } = menu;
        public ToggleButton? Header { get; set; }
    }

    private sealed record SectionView(StackPanel Root, StackPanel Body);
}

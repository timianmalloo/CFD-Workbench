using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Core;
using CfdWorkbench.Persistence;
using System.Globalization;

namespace CfdWorkbench.Desktop;

public sealed class PlanCanvas : Control
{
    public static readonly StyledProperty<IBrush?> BackgroundBrushProperty =
        AvaloniaProperty.Register<PlanCanvas, IBrush?>(nameof(BackgroundBrush));
    public static readonly StyledProperty<IBrush?> FoilBrushProperty =
        AvaloniaProperty.Register<PlanCanvas, IBrush?>(nameof(FoilBrush));
    public static readonly StyledProperty<IBrush?> SelectionBrushProperty =
        AvaloniaProperty.Register<PlanCanvas, IBrush?>(nameof(SelectionBrush));
    public static readonly StyledProperty<IBrush?> FocusBrushProperty =
        AvaloniaProperty.Register<PlanCanvas, IBrush?>(nameof(FocusBrush));
    public static readonly StyledProperty<IBrush?> MuteBrushProperty =
        AvaloniaProperty.Register<PlanCanvas, IBrush?>(nameof(MuteBrush));
    public static readonly StyledProperty<IBrush?> DangerBrushProperty =
        AvaloniaProperty.Register<PlanCanvas, IBrush?>(nameof(DangerBrush));
    public static readonly StyledProperty<IBrush?> WarningBrushProperty =
        AvaloniaProperty.Register<PlanCanvas, IBrush?>(nameof(WarningBrush));
    public static readonly StyledProperty<IBrush?> SoftBrushProperty =
        AvaloniaProperty.Register<PlanCanvas, IBrush?>(nameof(SoftBrush));

    public static readonly StyledProperty<IBrush?> InkBrushProperty =
        AvaloniaProperty.Register<PlanCanvas, IBrush?>(nameof(InkBrush));

    /// <summary>The viewport ink tone: the selected rail's teeth, the envelope steps and the station rings.</summary>
    public IBrush? InkBrush { get => GetValue(InkBrushProperty); set => SetValue(InkBrushProperty, value); }

    public static readonly StyledProperty<IBrush?> GuidedPreviewBrushProperty =
        AvaloniaProperty.Register<PlanCanvas, IBrush?>(nameof(GuidedPreviewBrush));

    /// <summary>The proposed outline of an open guided CAD preview (UX-GAI-2), solid over the dimmed accepted wing.</summary>
    public IBrush? GuidedPreviewBrush { get => GetValue(GuidedPreviewBrushProperty); set => SetValue(GuidedPreviewBrushProperty, value); }

    private PlanformView? guidedPreview;

    /// <summary>The proposed wing of the open guided preview, or null. Drawn until Apply or Discard; never committed from here.</summary>
    public PlanformView? GuidedPreview
    {
        get => guidedPreview;
        set
        {
            guidedPreview = value;
            Redraw();
        }
    }

    /// <summary>A point on the proposed starboard leading edge at mid half-span (this control's coordinates), or null with no
    /// preview: where a check samples the token colour.</summary>
    internal Point? GuidedGhostProbe =>
        guidedPreview is { } proposed && Controller?.Planform is { } plan && Bounds.Width > 0 && Bounds.Height > 0
            ? Layer(plan).ToScreen(GhostProbeSample(proposed).SpanMeters, GhostProbeSample(proposed).Ordinate)
            : null;

    /// <summary>The accepted outline is dashed while a guided preview is open (the spec's non-colour encoding: dashed baseline, solid
    /// proposed).</summary>
    internal bool GuidedBaselineDashed => guidedPreview is not null;

    /// <summary>The accepted wing is drawn at full strength under a preview, so its handles keep their 3:1 contrast (WCAG 1.4.11).</summary>
    internal double AcceptedOpacity => 1.0;

    private static PlanSample GhostProbeSample(PlanformView proposed) =>
        proposed.Leading.Samples.MinBy(sample => Math.Abs(sample.SpanMeters - proposed.HalfSpanMeters / 2))!;

    public IBrush? BackgroundBrush { get => GetValue(BackgroundBrushProperty); set => SetValue(BackgroundBrushProperty, value); }
    public IBrush? FoilBrush { get => GetValue(FoilBrushProperty); set => SetValue(FoilBrushProperty, value); }
    public IBrush? SelectionBrush { get => GetValue(SelectionBrushProperty); set => SetValue(SelectionBrushProperty, value); }
    public IBrush? FocusBrush { get => GetValue(FocusBrushProperty); set => SetValue(FocusBrushProperty, value); }
    public IBrush? MuteBrush { get => GetValue(MuteBrushProperty); set => SetValue(MuteBrushProperty, value); }
    public IBrush? DangerBrush { get => GetValue(DangerBrushProperty); set => SetValue(DangerBrushProperty, value); }
    public IBrush? WarningBrush { get => GetValue(WarningBrushProperty); set => SetValue(WarningBrushProperty, value); }
    public IBrush? SoftBrush { get => GetValue(SoftBrushProperty); set => SetValue(SoftBrushProperty, value); }

    private WorkbenchController? controller;
    private readonly List<PointView> targets = [];
    private bool attached;
    private PointRef? focusedPoint;
    private PointView? hoveredPoint;
    private int keyboardIndex = -1;
    private bool advisoryCrossing;
    private Point? gesturePointer;   // Ruling 96: where the pointer is while a held limit keeps the vertex elsewhere
    private Point advisoryPoint;
    private bool renderFailureNotified;
    // A press on empty canvas (§11.3 Pan row, F-2): a drag pans the camera, a click clears the selection.
    private PlanCamera? panOrigin;
    private Point panPress;
    private Point panLast;
    private bool panning;
    private bool panClicks;

    public WorkbenchController? Controller
    {
        get => controller;
        set
        {
            if (attached && controller is not null) Unsubscribe(controller);
            controller = value;
            if (attached && controller is not null) Subscribe(controller);
            UpdatePlan();
        }
    }

    // A camera write redraws only this canvas; Changed (document, selection, status) redraws it with the panes.
    private void Subscribe(WorkbenchController source)
    {
        source.Changed += UpdatePlan;
        source.CameraChanged += OnCameraChanged;
        source.LayersChanged += OnLayersChanged;
        source.CombChanged += UpdatePlan;
        source.TipCornersChanged += Redraw;
    }

    private void Unsubscribe(WorkbenchController source)
    {
        source.Changed -= UpdatePlan;
        source.CameraChanged -= OnCameraChanged;
        source.LayersChanged -= OnLayersChanged;
        source.CombChanged -= UpdatePlan;
        source.TipCornersChanged -= Redraw;
    }

    // Reading AnalysisView refreshes the controller's LayerSet before this canvas redraws it.
    private void OnLayersChanged() { _ = Controller?.AnalysisView; Redraw(); }

    private void OnCameraChanged(SingleView view)
    {
        if (view == SingleView.Plan) UpdatePlan();
    }

    public string? LastValueRequest { get; private set; }
    public string? TooltipText { get; private set; }
    public Rect? TooltipBounds { get; private set; }
    public string? ProbeText { get; private set; }
    public string? RenderBanner { get; private set; }
    public Rect? RenderBannerBounds { get; private set; }
    public Rect? GestureLimitBounds { get; private set; }
    public Action? RenderGuard { get; set; }
    public event Action<Exception>? RenderFailed;
    public event Action? RenderRecovered;
    public PointRef? FocusedTarget => focusedPoint;
    public sealed record StationChip(int Index, Rect Bounds);

    // The inspection slice (S1, Ruling 124): a dashed station line on both halves and a hollow dashed chip in the margin strip with
    // Promote and ×. The chip sits in the strip row, or in the row below it when a station chip is in the way; it is clamped inside the canvas.
    private sealed record SliceGeometry(Rect Chip, Rect Promote, Rect Clear, string Label, string Shown, double Eta);

    private const double SlicePromoteWidth = 72;
    private const double SliceClearWidth = 24;

    private SliceGeometry? SliceLayout()
    {
        if (Controller?.Selection is not Selection.Slice slice || Controller.Planform is not { } plan || Bounds.Width <= 0 || Bounds.Height <= 0) return null;
        var map = Layer(plan);
        string label = WorkbenchController.SliceChipText(slice.Eta, slice.Eta * plan.HalfSpanMeters * 1000);
        double buttons = 8 + SlicePromoteWidth + SliceClearWidth;
        // A narrow canvas (a small window, a docked pane) drops the distance, then the label: Promote and × stay on screen.
        string shown = label;
        if (8 + label.Length * 6.8 + buttons > Bounds.Width - 8) shown = label[..label.LastIndexOf(" · ", StringComparison.Ordinal)];
        if (8 + shown.Length * 6.8 + buttons > Bounds.Width - 8) shown = "";
        double width = (shown.Length == 0 ? 0 : 8 + shown.Length * 6.8) + buttons;
        double x = Math.Clamp(map.ToScreen(slice.Eta * plan.HalfSpanMeters, 0).X - width / 2, 4, Math.Max(4, Bounds.Width - 4 - width));
        double top = PlanformRect(map, plan).Bottom + ChipGap;
        var chips = VisibleStationChips;
        var row = new Rect(x, top, width, ChipHeight);
        if (chips.Any(chip => chip.Bounds.Intersects(row))) row = row.WithY(top + ChipHeight + 4);
        row = row.WithY(Math.Min(row.Y, Math.Max(0, Bounds.Height - ChipHeight - 4)));
        var promote = new Rect(row.Right - SliceClearWidth - SlicePromoteWidth, row.Y, SlicePromoteWidth, ChipHeight);
        var clear = new Rect(row.Right - SliceClearWidth, row.Y, SliceClearWidth, ChipHeight);
        return new SliceGeometry(row, promote, clear, label, shown, slice.Eta);
    }

    public Rect? SliceChipBounds => SliceLayout()?.Chip;
    public Rect? SlicePromoteBounds => SliceLayout()?.Promote;
    public Rect? SliceClearBounds => SliceLayout()?.Clear;
    public string? SliceChipLabel => SliceLayout()?.Label;
    /// <summary>"Inspection slice, η 35.0 percent, 175.0 millimetres" (design 5.6).</summary>
    public string? SliceChipName => Controller?.Selection is Selection.Slice slice && Controller.Planform is { } plan
        ? WorkbenchController.SliceChipName(slice.Eta, slice.Eta * plan.HalfSpanMeters * 1000) : null;

    private bool sliceDrag;

    /// <summary>The strip the slice is placed in: the band under the planform that carries the station chips (Ruling 124: the strip is the span ruler).</summary>
    private bool InChipStrip(Point position)
    {
        if (Controller?.Planform is not { } plan) return false;
        var planform = PlanformRect(Layer(plan), plan);
        return position.Y >= planform.Bottom + ChipGap / 2 && position.Y <= planform.Bottom + ChipGap + ChipHeight + ChipGap / 2 &&
               position.X >= planform.Left && position.X <= planform.Right;
    }

    private void PlaceSliceAt(Point position)
    {
        if (Controller?.Planform is not { } plan) return;
        // Within 4 px of a station's line the pointer picks that station (GEO-06: the existing station is selected).
        for (int i = 0; i < plan.Stations.Count; i++)
            if (Math.Abs(StationLineX(i) - position.X) <= 4) { Controller.Select(new Selection.Station(i, plan.Stations[i].Eta)); return; }
        double eta = Math.Clamp(Math.Abs(Layer(plan).FromScreen(position).Span) / plan.HalfSpanMeters, 0, 1);
        Controller.PlaceSlice(eta);
    }

    /// <summary>The planform's screen rectangle, both halves and every point (the chip strip sits below it).</summary>
    public Rect PlanformBounds => Controller?.Planform is { } plan && Bounds.Width > 0 && Bounds.Height > 0
        ? PlanformRect(Layer(plan), plan) : default;

    /// <summary>The scale bar and its label (bottom-left), a neighbour the chip strip must clear (m12b-points.md 11.3).</summary>
    public Rect ScaleBarBounds => new(16, Bounds.Height - 48, 140, 32);

    /// <summary>The screen x of a station's line (its span position).</summary>
    public double StationLineX(int index) => Layer(Controller!.Planform!).ToScreen(Controller.Planform!.Stations[index].SpanMeters, 0).X;

    private static Rect PlanformRect(CurvePointLayer map, PlanformView plan)
    {
        var points = plan.Leading.Points.Concat(plan.Trailing.Points).ToArray();
        double minAft = Math.Min(plan.Leading.Samples.Min(item => item.Ordinate), points.Min(item => item.Ordinate));
        double maxAft = Math.Max(plan.Trailing.Samples.Max(item => item.Ordinate), points.Max(item => item.Ordinate));
        double halfWidth = Math.Max(plan.HalfSpanMeters, points.Max(item => Math.Abs(item.SpanMeters)));
        return new Rect(map.ToScreen(-halfWidth, minAft), map.ToScreen(halfWidth, maxAft));
    }
    public IReadOnlyList<StationChip> VisibleStationChips
    {
        get
        {
            var plan = Controller?.Planform;
            if (plan is null || Bounds.Width <= 0 || Bounds.Height <= 0) return [];
            var map = Layer(plan);
            double top = PlanformRect(map, plan).Bottom + ChipGap;
            var result = new List<StationChip>();
            // The selected station keeps its chip when neighbours collide (S1: a promoted station is selected in Plan); the rest are first come.
            int selected = Controller?.Selection is Selection.Station chosen ? chosen.Index : -1;
            foreach (var (station, index) in plan.Stations.Select((station, index) => (station, index)).OrderBy(item => item.index == selected ? 0 : 1))
            {
                var rect = new Rect(map.ToScreen(station.SpanMeters, 0).X - ChipHalfWidth, top, 2 * ChipHalfWidth, ChipHeight);
                if (result.Any(chip => chip.Bounds.Intersects(rect))) continue;
                result.Add(new StationChip(index, rect));
            }
            return [.. result.OrderBy(chip => chip.Index)];
        }
    }
    public IReadOnlyList<string> KeyboardTargets
    {
        get
        {
            var plan = Controller?.Planform;
            return plan is null ? [] : PlanKeyboardTargets(plan);
        }
    }

    public PlanCanvas()
    {
        Focusable = true;
        AttachedToVisualTree += (_, _) =>
        {
            attached = true;
            if (controller is not null) Subscribe(controller);
            UpdatePlan();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            attached = false;
            if (controller is not null) Unsubscribe(controller);
        };
        SizeChanged += (_, _) => UpdatePlan();
        PropertyChanged += (_, args) =>
        {
            if (args.Property == BackgroundBrushProperty || args.Property == FoilBrushProperty ||
                args.Property == SelectionBrushProperty || args.Property == FocusBrushProperty ||
                args.Property == MuteBrushProperty || args.Property == DangerBrushProperty ||
                args.Property == WarningBrushProperty || args.Property == SoftBrushProperty || args.Property == InkBrushProperty ||
                args.Property == GuidedPreviewBrushProperty)
                Redraw();
        };
    }

    private RebuildPreview? rebuildPreview;
    public RebuildPreview? RebuildPreview
    {
        get => rebuildPreview;
        set
        {
            rebuildPreview = value;
            if (Controller is not null) Controller.CombPreviewOpen = value is not null;
            Redraw();
        }
    }

    public Point ScreenPoint(PointView point)
    {
        var plan = Controller?.Planform;
        if (plan is null) return default;
        var map = Layer(plan);
        return map.ToScreen(point.SpanMeters, point.Ordinate);
    }

    public Point OutlineScreenPoint(PlanSample sample, bool port = false) =>
        Controller?.Planform is { } plan ? Layer(plan).ToScreen(sample.SpanMeters * (port ? -1 : 1), sample.Ordinate) : default;

    public (string Curve, double Eta, bool Port)? HitTestOutline(Point position)
    {
        if (Controller?.Planform is not { } plan) return null;
        var layer = Layer(plan);
        (string Curve, double Eta, bool Port, double Distance)? nearest = null;
        foreach (var curve in new[] { plan.Leading, plan.Trailing })
            foreach (bool port in new[] { false, true })
            {
                if (layer.HitTestCurve(curve.Samples, position, port ? -1 : 1) is not { } hit) continue;
                if (nearest is { Distance: var old } && hit.Distance >= old) continue;
                nearest = (curve.Curve, hit.Span / plan.HalfSpanMeters, port, hit.Distance);
            }
        return nearest is { } found ? (found.Curve, found.Eta, found.Port) : null;
    }

    public PointView? HitTestPoint(Point position)
    {
        var plan = Controller?.Planform;
        return plan is null ? null : Layer(plan)
            .HitTest(targets, position, Controller!.Selection);
    }

    // The hover is where the pointer is in the window. It is kept in the visual root's coordinates and mapped into the canvas
    // when read, so a canvas that resizes or moves under a still pointer (panes refreshing mid-drag) re-reads the station
    // under the pointer now, not the canvas point from before the resize (track K item 4). Detached, it stays canvas-local.
    private Point? hoverLocal, hoverInRoot;
    private Point? LastHover
    {
        get => hoverInRoot is { } at && this.GetVisualRoot() is Visual root && root.TranslatePoint(at, this) is { } now ? now : hoverLocal;
        set
        {
            hoverLocal = value;
            hoverInRoot = value is { } local && this.GetVisualRoot() is Visual root ? this.TranslatePoint(local, root) : null;
        }
    }

    // Escape sets this; a pointer move to a different position clears it. A refresh re-reads the saved hover and must not
    // rebuild a tooltip the operator dismissed (Ruling 188).
    private bool tooltipDismissed;

    public void HoverAt(Point position)
    {
        if (LastHover != position) tooltipDismissed = false;
        ReadHover(position);
    }

    private void ReadHover(Point position)
    {
        LastHover = position;
        var plan = Controller?.Planform;
        if (plan is null) return;
        hoveredPoint = HitTestPoint(position);
        TooltipText = hoveredPoint is { } point
            ? $"{(point.Curve == "leading" ? "Leading" : "Trailing")} edge, point {point.Index + 1} of " +
              $"{(point.Curve == "leading" ? plan.Leading : plan.Trailing).Points.Count}, " +
              $"{PropertiesView.RoleText(point.Role).ToLowerInvariant()}, from root {point.SpanMeters * 1000:F2} mm, aft {point.Ordinate * 1000:F2} mm"
            : null;
        if (tooltipDismissed) TooltipText = null;
        var map = Layer(plan);
        double eta = Math.Clamp(map.FromScreen(position).Span / plan.HalfSpanMeters, 0, 1);
        var probe = CfdWorkbench.Core.Planform.Probe(plan, eta);
        var (radius, stations) = ReadRails(plan, eta);
        ProbeText = $"At pointer: η {probe.Eta:F3} · from root {probe.SpanMeters * 1000:F2} mm · {probe.Eta * 100:F1} % half-span · " +
            $"LE {probe.LeadingAftMeters * 1000:F2} mm · TE {probe.TrailingAftMeters * 1000:F2} mm · chord {probe.ChordMeters * 1000:F2} mm" + radius;
        rings = stations;
        PublishTracing(announce: false);
        InvalidateVisual();   // the rings, the hover ring and the tooltip are drawn live: the plan is replayed
    }

    /// <summary>The Tracing strip's radius readout of both rails at a station η, on the curve (design section 4), and where each ring goes.</summary>
    private (string Text, List<(double Span, double Aft)> Rings) ReadRails(PlanformView plan, double eta)
    {
        var text = new System.Text.StringBuilder();
        var stations = new List<(double Span, double Aft)>();
        try
        {
            foreach (var rail in new[] { plan.Leading, plan.Trailing })
            {
                var station = RailComb.ReadNear(rail, Planform.ParameterAtEta(rail, eta));
                text.Append(" · ").Append(RailComb.Reading(rail.Curve, station));
                stations.Add((station.Root.SpanMeters, station.Root.Aft));
            }
        }
        catch (InvalidOperationException)
        {
            // A zero tangent has no curvature: Core refuses to call it straight, so the radius is left out and no ring is drawn.
            return ("", []);
        }
        return (text.ToString(), stations);
    }

    /// <summary>The Tracing strip text: the hover reading, else the reading at the focused or selected point's station on the curve.</summary>
    public string TracingText => ProbeText ?? SelectedReading ?? "";

    private string? SelectedReading;
    private List<(double Span, double Aft)> rings = [];
    private string? lastSubject;

    /// <summary>The strip's text changed: the text, and whether it is announced (point walking and selection) or quiet (pointer moves, nudges).</summary>
    public event Action<string, bool>? TracingChanged;

    private void PublishTracing(bool announce) => TracingChanged?.Invoke(TracingText, announce);

    /// <summary>The point whose station the strip reads: the focused point while the canvas has focus, else the first selected point.</summary>
    private PointRef? Subject()
    {
        if (IsFocused && focusedPoint is { } focus) return focus;
        return Controller?.Selection is Selection.Points { Items: [var selected, ..] } ? selected : null;
    }

    private void RefreshSelectedReading(PlanformView? plan, bool announce)
    {
        SelectedReading = null;
        var subject = Subject();
        if (plan is not null && subject is { } reference)
        {
            var rail = reference.Curve == "leading" ? plan.Leading : plan.Trailing;
            if (rail.Points.FirstOrDefault(point => point.Id == reference.VertexId) is { } point)
            {
                try
                {
                    var station = Planform.ReadAtPoint(rail, point.Index);
                    bool onCurve = point.Role is PointRole.Anchor or PointRole.RootEnd or PointRole.TipEnd;
                    string verticalTipRadius = point.Role is PointRole.TipHandle or PointRole.TipEnd &&
                        rail.Points.Count >= 4 && rail.Points[^1].Kind == TangentKind.Vertical && rail.Points[^2].Eta == 1.0
                        ? $" · R = {Quantity.DerivedLength(Planform.TipRadiusMeters(rail))} mm" : "";
                    SelectedReading = $"Point {point.Index + 1}: {RailComb.Reading(rail.Curve, station)}" +
                        (onCurve ? "" : $" at point {point.Index + 1}'s station on the curve") + verticalTipRadius;
                    if (ProbeText is null) rings = [(station.Root.SpanMeters, station.Root.Aft)];
                }
                catch (InvalidOperationException)
                {
                    SelectedReading = null;
                }
            }
        }
        string? key = subject is { } named ? named.Curve + ":" + named.VertexId : null;
        bool changed = key != lastSubject;
        lastSubject = key;
        if (ProbeText is null && SelectedReading is null) rings = [];
        PublishTracing(announce || changed && Controller?.Gesture is null or GestureState.Idle);
    }

    public void SelectPoint(PointRef point, bool extend, bool toggle)
    {
        if (Controller is null) return;
        var existing = Controller.Selection is Selection.Points points ? points.Items.ToList() : [];
        int index = existing.FindIndex(item => item.Curve == point.Curve && item.VertexId == point.VertexId);
        if (toggle)
        {
            if (index >= 0) existing.RemoveAt(index);
            else existing.Add(point);
        }
        else if (extend)
        {
            if (index < 0) existing.Add(point);
        }
        else existing = [point];
        Controller.Select(existing.Count == 0 ? new Selection.Foil() : new Selection.Points(existing));
        Redraw();
    }

    public void FocusPoint(PointRef point)
    {
        focusedPoint = point;
        focusedRadius = null;
        // NS-1: Tab moves on from the point that has focus, however it got it (a click, Return from a field, Escape).
        if (Controller?.Planform is { } plan)
        {
            int index = plan.Leading.Points.Concat(plan.Trailing.Points).ToList()
                .FindIndex(item => item.Curve == point.Curve && item.Id == point.VertexId);
            if (index >= 0) keyboardIndex = index;
        }
        var view = targets.FirstOrDefault(item => item.Curve == point.Curve && item.Id == point.VertexId);
        if (view is not null)
        {
            var position = ScreenPoint(view);
            double desiredX = Math.Clamp(position.X, 24, Math.Max(24, Bounds.Width - 24));
            double desiredY = Math.Clamp(position.Y, 70, Math.Max(70, Bounds.Height - 48));
            if (desiredX != position.X || desiredY != position.Y)
                PanBy(desiredX - position.X, desiredY - position.Y);
        }
        Focus();
        RefreshSelectedReading(Controller?.Planform, announce: true);
        Redraw();
    }

    private int? focusedStationIndex;
    public int? FocusedStationIndex => focusedStationIndex;

    public void SelectFocused(bool toggle)
    {
        if (focusedPoint is { } point) SelectPoint(point, extend: false, toggle);
        else if (focusedStationIndex is { } st && Controller?.Planform is { } plan && st >= 0 && st < plan.Stations.Count)
            Controller.Select(new Selection.Station(st, plan.Stations[st].Eta));
    }

    public bool FocusNext(bool reverse = false)
    {
        var plan = Controller?.Planform;
        if (plan is null) return false;
        var targets = plan.Leading.Points.Concat(plan.Trailing.Points).ToArray();
        var radii = RadiusKeyboardRails(plan);
        int count = targets.Length + radii.Count + plan.Stations.Count;
        int next = keyboardIndex + (reverse ? -1 : 1);
        if (next < 0 || next >= count) return false;
        keyboardIndex = next;
        // A key walk takes the strip from the pointer (Ruling 324): with the mouse resting over the plan, ] still shows and announces
        // the walked point. The next pointer move reads the pointer again.
        ProbeText = null;
        if (next < targets.Length)
        {
            focusedStationIndex = null;
            FocusPoint(new PointRef(targets[next].Curve, targets[next].Id));
        }
        else if (next < targets.Length + radii.Count)
            FocusRadiusHandle(radii[next - targets.Length]);
        else
        {
            focusedPoint = null;
            focusedRadius = null;
            focusedStationIndex = next - targets.Length - radii.Count;
            Focus();
            Redraw();
        }
        // A radius handle or a station has no point reading of its own: the strip goes back to the selected point's, quietly.
        if (next >= targets.Length) RefreshSelectedReading(Controller?.Planform, announce: false);
        return true;
    }

    /// <summary>The Curvature toggle (C, and View ▸ Curvature comb): in Analysis it does nothing and says why (COPY-467).</summary>
    public void ToggleComb()
    {
        if (Controller is null) return;
        if (this.FindAncestorOfType<Shell.ShellHost>() is { } host) { _ = host.RunCommand("view.comb"); return; }
        if (!Controller.IsAnalysis) Controller.CombVisible = !Controller.CombVisible;
        Redraw();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (panOrigin is not null || Controller?.Gesture is GestureState.Pressed or GestureState.Dragging) return;
        // The hover reading ends with the pointer: the strip goes back to the selected point's reading.
        LastHover = null;
        hoveredPoint = null;
        TooltipText = null;
        ProbeText = null;
        RefreshSelectedReading(Controller?.Planform, announce: true);
        Redraw();
    }

    protected override void OnLostFocus(RoutedEventArgs e)
    {
        base.OnLostFocus(e);
        if (radiusRun is { Pointer: false }) EndRadiusRun(commit: true);   // as a key release: the nudged radius commits once
        if (Controller?.Gesture is not (null or GestureState.Idle)) return;
        // C10: when focus leaves the canvas the strip returns to the selected point's reading, as it does on pointer leave.
        ProbeText = null;
        LastHover = null;
        RefreshSelectedReading(Controller?.Planform, announce: true);
        Redraw();
    }

    public void ZoomAt(double factor, Point pivot)
    {
        if (Controller is null || factor <= 0 || !double.IsFinite(factor)) return;
        var camera = Controller.PlanCamera;
        double nextScale = Math.Clamp(camera.PixelsPerMeter * factor, 100, 10000);
        double actual = nextScale / camera.PixelsPerMeter;
        Controller.PlanCamera = camera with
        {
            PixelsPerMeter = nextScale,
            PanSpanPixels = pivot.X - Bounds.Width / 2 - (pivot.X - Bounds.Width / 2 - camera.PanSpanPixels) * actual,
            PanAftPixels = pivot.Y - FitTop - (pivot.Y - FitTop - camera.PanAftPixels) * actual
        };
    }

    public void PanBy(double spanPixels, double aftPixels)
    {
        if (Controller is null) return;
        Controller.PlanCamera = Controller.PlanCamera with
        {
            PanSpanPixels = Controller.PlanCamera.PanSpanPixels + spanPixels,
            PanAftPixels = Controller.PlanCamera.PanAftPixels + aftPixels
        };
    }

    public void Fit()
    {
        if (Controller is null) return;
        Controller.PlanCamera = new PlanCamera();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Controller?.Planform is null) return;
        var position = e.GetPosition(this);
        var hit = HitTestPoint(position);
        bool plainLeft = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.ClickCount == 1 &&
                         (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) == 0;
        if (plainLeft && RadiusHandleHit(position, hit) is { } radiusRail && BeginRadiusRun(radiusRail, pointer: true))
        {
            e.Pointer.Capture(this);
            Focus();
            Redraw();
            e.Handled = true;
            return;
        }
        if (hit is null)
        {
            var outline = HitTestOutline(position);
            var emptyButtons = e.GetCurrentPoint(this).Properties;
            if (outline is { } target && e.ClickCount >= 2 && emptyButtons.IsLeftButtonPressed)
            {
                if (Controller.IsAnalysis) { Controller.ReportPointWarning(WorkbenchController.AnalysisPointRefusal); e.Handled = true; return; }
                if (target.Port) Controller.ReportPointWarning("Add points on the starboard half, where the points are.");
                else _ = AddAtAsync(target.Curve, target.Eta);
                e.Handled = true;
                return;
            }
            if (outline is { Port: false } context && emptyButtons.IsRightButtonPressed)
            {
                if (Controller.IsAnalysis) { Controller.ReportPointWarning(WorkbenchController.AnalysisPointRefusal); e.Handled = true; return; }
                OpenOutlineMenu(context.Curve, context.Eta);
                e.Handled = true;
                return;
            }
            if (SliceLayout() is { } slice && slice.Chip.Contains(position))
            {
                if (slice.Promote.Contains(position)) _ = Controller.PromoteSliceAsync();
                else if (slice.Clear.Contains(position)) Controller.ClearSlice();
                else Focus();
                e.Handled = true;
                return;
            }
            var chip = VisibleStationChips.FirstOrDefault(item => item.Bounds.Contains(position));
            if (chip is not null)
            {
                Controller.Select(new Selection.Station(chip.Index, Controller.Planform.Stations[chip.Index].Eta));
                e.Handled = true;
                return;
            }
            if (InChipStrip(position) && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && !Controller.IsAnalysis)
            {
                PlaceSliceAt(position);
                sliceDrag = Controller.Selection is Selection.Slice;
                if (sliceDrag) e.Pointer.Capture(this);
                Focus();
                e.Handled = true;
                return;
            }
            var pressed = e.GetCurrentPoint(this).Properties;
            if (pressed.IsLeftButtonPressed || pressed.IsMiddleButtonPressed)
            {
                panOrigin = Controller.PlanCamera;
                panPress = panLast = position;
                panning = false;
                panClicks = pressed.IsLeftButtonPressed;
                e.Pointer.Capture(this);
                e.Handled = true;
            }
            return;
        }
        var reference = new PointRef(hit.Curve, hit.Id);
        var buttons = e.GetCurrentPoint(this).Properties;
        // §11.3 / spec B7: Ctrl-click toggles.
        bool control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (buttons.IsRightButtonPressed)
        {
            if (Controller.IsAnalysis) { SelectPoint(reference, false, false); Controller.ReportPointWarning(WorkbenchController.AnalysisPointRefusal); e.Handled = true; return; }
            OpenPointMenu(reference);
            e.Handled = true;
            return;
        }
        bool extend = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool toggle = e.KeyModifiers.HasFlag(KeyModifiers.Meta) || control;
        // Design §3.2 (DR-GM-4 A): a plain press on a member of several selected points keeps the selection; a click that never
        // drags collapses it on release. The second press of a double-click puts the group back (Ruling 111 (10)).
        bool plain = !extend && !toggle && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed;
        bool keepGroup = plain && !Controller.IsAnalysis && (e.ClickCount >= 2 && Controller.RestoreCollapsedGroup(reference) || Controller.IsGroupMember(reference));
        if (!keepGroup) SelectPoint(reference, extend, toggle);
        FocusPoint(reference);
        if (Controller.IsAnalysis) { Controller.ReportPointWarning(WorkbenchController.AnalysisPointRefusal); e.Handled = true; return; }
        if (e.ClickCount >= 2) RequestValue(hit);
        else if (!extend && !toggle && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            Controller.BeginGesture(reference, GestureInput.Pointer);
            e.Pointer.Capture(this);
        }
        e.Handled = true;
    }

    private async Task AddAtAsync(string curve, double eta)
    {
        if (Controller is null) return;
        var outcome = await Controller.ApplyPointCommandAsync(new PointCommand.AddPoint(curve, eta));
        if (attached && outcome is CommitOutcome.Committed && Controller.Selection is Selection.Points { Items: [var point] })
            FocusPoint(point);
    }

    public void OpenOutlineMenu(string curve, double eta)
    {
        if (this.FindAncestorOfType<Shell.ShellHost>() is not { } host) return;
        var add = new MenuItem { Header = "Add Point Here" };   // Core refuses past its ceiling of 16 with COPY-196
        ToolTip.SetTip(add, "Insert a point here on this curve");
        add.Click += (_, _) => _ = AddAtAsync(curve, eta);
        var rebuild = new MenuItem { Header = $"Rebuild {PropertiesView.Curves[curve].MenuName}…", IsEnabled = Controller?.Inspection is not null };
        ToolTip.SetTip(rebuild, "Preview a different number of curve points");
        rebuild.Click += (_, _) => this.FindAncestorOfType<ModelArea>()?.BeginRebuild(curve, this);
        var fit = new MenuItem { Header = "Fit" };
        ToolTip.SetTip(fit, "Fit the whole foil in the view (Ctrl+0)");
        fit.Click += (_, _) => _ = host.RunCommand("view.fit");
        var menu = new ContextMenu { ItemsSource = new Control[] { add, rebuild, new Separator(), fit } };
        menu.Closed += (_, _) => { if (ReferenceEquals(ContextMenu, menu)) ContextMenu = null; };
        ContextMenu = menu;
        menu.Open(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var position = e.GetPosition(this);
        if (radiusRun is { Pointer: true } run && Controller?.Planform is { } accepted)
        {
            // The handle runs along the tip line: only the pointer's chordwise place moves it.
            SetRadius(run, run.Drag.RadiusAt(Layer(accepted).FromScreen(position).Ordinate));
            e.Handled = true;
            return;
        }
        if (sliceDrag)
        {
            PlaceSliceAt(new Point(position.X, position.Y));
            if (Controller?.Selection is not Selection.Slice) { sliceDrag = false; e.Pointer.Capture(null); }
            e.Handled = true;
            return;
        }
        if (panOrigin is not null)
        {
            if (!panning && Point.Distance(position, panPress) <= 3) return;
            panning = true;
            PanBy(position.X - panLast.X, position.Y - panLast.Y);
            panLast = position;
            e.Handled = true;
            return;
        }
        if (Controller?.Gesture is not (GestureState.Pressed or GestureState.Dragging))
        {
            HoverAt(position);
            return;
        }
        var plan = Controller.Planform;
        if (plan is null) return;
        var map = Layer(plan);
        var target = map.FromScreen(position);
        if (focusedPoint is { } reference)
        {
            var origin = targets.FirstOrDefault(item => item.Curve == reference.Curve && item.Id == reference.VertexId);
            if (origin is not null)
            {
                if (origin.Freedom == PointFreedom.ValueOnly)
                    target.Span = origin.SpanMeters;
                else if (origin.Freedom == PointFreedom.SpanOnly)
                    target.Ordinate = origin.Ordinate;
                else if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                {
                    if (Math.Abs(target.Span - origin.SpanMeters) > Math.Abs(target.Ordinate - origin.Ordinate))
                        target.Ordinate = origin.Ordinate;
                    else target.Span = origin.SpanMeters;
                }
            }
        }
        Controller.UpdateGesture(target.Span, target.Ordinate);
        if (Controller.Gesture == GestureState.Dragging) SuspendHover(position);
        else HoverAt(position);   // under the drag threshold the pointer still hovers
        gesturePointer = position;
        probeTarget = (target.Span, target.Ordinate);
        ApplyGestureProbe();
        // The strip shows the drag readout by the frame's layout. A hover text and then the readout from UpdatePlan in one frame
        // changed the wrapping strip's height twice, and each height change resized this canvas and rebuilt its plan
        // (UpdatePlan via SizeChanged, ~10.8 ms a frame: GESTURE-FRAME-BROADCAST-FANOUT).
        PublishTracing(announce: false);
        InvalidateVisual();   // the tether is drawn live; a frame that changes the draft redraws the plan (UpdatePlan)
        e.Handled = true;
    }

    private (double Span, double Aft)? probeTarget;

    /// <summary>
    /// Ruling 291: a drag reads no hover (it cost 2.5 ms a move). No tooltip, hover ring or probe rings show while the drag's
    /// Δ readout has the strip; the release reads the hover again where the pointer is (UpdatePlan).
    /// </summary>
    private void SuspendHover(Point position)
    {
        if (LastHover != position) tooltipDismissed = false;
        LastHover = position;
        hoveredPoint = null;
        TooltipText = null;
        if (rings.Count > 0) rings = [];
    }

    /// <summary>
    /// The Δ readout of a gesture in progress, applied value first. Δ runs from the press (the gesture's origin), never from the
    /// live curve, which a group drag has already moved. A group shows the move Core applied, not the pointer's (design §3.3,
    /// findings 1, 2); the controller refreshes it after each frame, so it never lags one frame.
    /// </summary>
    private void ApplyGestureProbe()
    {
        if (Controller is not { } controller || probeTarget is not { } target ||
            controller.Gesture is not (GestureState.Pressed or GestureState.Dragging) || controller.GestureOrigin is not { } origin) return;
        var (shownSpan, shownAft) = controller.GestureGroup is not null && controller.GestureApplied is { } applied
            ? (applied.SpanMeters, applied.Ordinate) : target;
        string tipRadiusReadout = "";
        if (focusedPoint is { } focusedRef && controller.Planform is { } livePlan &&
            (focusedRef.Curve == "leading" ? livePlan.Leading : livePlan.Trailing) is { Points.Count: >= 4 } liveRail &&
            liveRail.Points[^2].Id == focusedRef.VertexId &&
            liveRail.Points[^2].Freedom == PointFreedom.ValueOnly &&
            liveRail.Points[^2].Eta == 1.0)
        {
            tipRadiusReadout = $" · R = {Quantity.DerivedLength(Planform.TipRadiusMeters(liveRail))} mm";
        }
        ProbeText = $"Δ from root {Quantity.Delta((shownSpan - origin.SpanMeters) * 1000)} mm" +
            $" · Δ aft {Quantity.Delta((shownAft - origin.Ordinate) * 1000)} mm{tipRadiusReadout}";
    }

    /// <summary>
    /// Selects <paramref name="reference"/> and opens the point menu (D-3). Each row runs the shell command of the same
    /// name, with the shell's enablement (<see cref="Shell.ShellHost.CanRun"/>).
    /// </summary>
    public void OpenPointMenu(PointRef reference)
    {
        if (this.FindAncestorOfType<Shell.ShellHost>() is not { } host) return;
        if (Controller?.IsGroupMember(reference) != true) SelectPoint(reference, extend: false, toggle: false);   // design §3.2 (4): a context click on a member keeps the group
        FocusPoint(reference);
        PointContextMenu.Open(this, host, reference);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        // The point menu is opened on press; keep Avalonia's right-release context request from opening it twice.
        if (e.InitialPressMouseButton == MouseButton.Right) e.Handled = true;
        base.OnPointerReleased(e);
        if (radiusRun is { Pointer: true })
        {
            EndRadiusRun(commit: true);   // before the capture goes: losing capture cancels a run that is still open
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }
        if (sliceDrag)
        {
            sliceDrag = false;
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }
        if (panOrigin is not null)
        {
            if (!panning && panClicks && Controller is not null)
            {
                Controller.Select(new Selection.Foil());
                TooltipText = null;
            }
            EndPan(cancel: false);
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }
        e.Pointer.Capture(null);
        if (Controller?.Gesture is GestureState.Pressed or GestureState.Dragging)
        {
            _ = Controller.EndGestureAsync(GestureEnd.Release);
            e.Handled = true;
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndPan(cancel: false);
        if (radiusRun is { Pointer: true }) EndRadiusRun(commit: false);   // a lost capture is not a release: nothing commits
    }

    // A pan is a view change, never an undo step. Escape restores the camera the press started from.
    private void EndPan(bool cancel)
    {
        if (panOrigin is { } origin && cancel && Controller is not null) Controller.PlanCamera = origin;
        panOrigin = null;
        panning = false;
        Redraw();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (WheelIntent.IsPan(e.Delta, e.KeyModifiers))
        {
            PanBy(e.Delta.X * WheelIntent.PanPixelsPerUnit, e.Delta.Y * WheelIntent.PanPixelsPerUnit);
            e.Handled = true;
            return;
        }
        ZoomAt(Math.Pow(1.1, e.Delta.Y), e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnGotFocus(GotFocusEventArgs e)
    {
        base.OnGotFocus(e);
        // DR-NAV-1: Tab into the Plan focuses the selected point, or the first target when none is selected; ] and [ walk on from there.
        if (e.NavigationMethod != NavigationMethod.Tab || Controller?.Planform is not { } plan) return;
        PointRef? target = Controller.Selection is Selection.Points { Items: [var selected, ..] }
            ? selected
            : plan.Leading.Points.Concat(plan.Trailing.Points).Select(point => new PointRef(point.Curve, point.Id)).Cast<PointRef?>().FirstOrDefault();
        if (target is { } start) FocusPoint(start);
        else { focusedPoint = null; keyboardIndex = -1; Redraw(); }
    }

    /// <summary>DR-NAV-1: where Tab from a selected point goes; the shell points it at the Properties pane's first value.</summary>
    public Func<bool>? TabOut { get; set; }

    /// <summary>DR-NAV-1 as amended (AM-RC-4): with the comb plate shown, Tab from a selected point goes to the plate first, then on to Properties.</summary>
    public Func<bool>? TabToPlate { get; set; }

    private bool TabToProperties() => Controller?.Selection is Selection.Points && (TabToPlate?.Invoke() == true || TabOut?.Invoke() == true);

    /// <summary>DR-NAV-1: Shift+Tab from the Properties pane's first value returns here, to the selected point.</summary>
    public bool FocusSelectedPoint()
    {
        if (Controller?.Selection is not Selection.Points { Items: [var selected, ..] }) return false;
        FocusPoint(selected);
        return true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Controller?.Planform is null) return;
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool command = e.KeyModifiers.HasFlag(KeyModifiers.Meta) || e.KeyModifiers.HasFlag(KeyModifiers.Control);
        bool option = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        if (Controller.Selection is Selection.Slice && !option)
        {
            // The slice chip's keys: ← → nudge 0.01 · 0.1 · 1 mm (Command · plain · Shift), Return promotes, Escape clears.
            if (e.Key is Key.Left or Key.Right && !(command && shift))
            {
                Controller.NudgeSlice(e.Key == Key.Right ? 1 : -1, command ? NudgeModifier.Command : shift ? NudgeModifier.Shift : NudgeModifier.Plain);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Return) { _ = Controller.PromoteSliceAsync(); e.Handled = true; return; }
            if (e.Key == Key.Escape) { Controller.ClearSlice(); e.Handled = true; return; }
        }
        if (e.Key == Key.Tab) { e.Handled = !shift && TabToProperties(); return; }
        if (e.Key is Key.OemCloseBrackets or Key.OemOpenBrackets && !command && !option)
        {
            e.Handled = FocusNext(reverse: e.Key == Key.OemOpenBrackets);
            return;
        }
        if (e.Key == Key.Space) { SelectFocused(shift); e.Handled = true; return; }
        if ((e.Key == Key.Apps || e.Key == Key.F10 && shift) && focusedPoint is { } menuTarget)
        {
            OpenPointMenu(menuTarget);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && panOrigin is not null)
        {
            EndPan(cancel: true);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && radiusRun is not null)
        {
            EndRadiusRun(commit: false);   // the start radius stands; no undo step
            e.Handled = true;
            return;
        }
        if (e.Key is Key.Up or Key.Down && focusedRadius is { } radiusRail && !option)
        {
            // Spec B1: Up widens the corner. 0.01 · 0.1 · 1 mm (Command · plain · Shift); the key release commits once.
            if (radiusRun is null) BeginRadiusRun(radiusRail, pointer: false);
            if (radiusRun is { Pointer: false } run)
                SetRadius(run, run.Value + (e.Key == Key.Up ? 1 : -1) * (command ? 1e-5 : shift ? 1e-3 : 1e-4));
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape)
        {
            if (TooltipText is not null) { TooltipText = null; tooltipDismissed = true; }
            else if (Controller.Gesture != GestureState.Idle) _ = Controller.EndGestureAsync(GestureEnd.Escape);
            else if (focusedPoint is { } handleRef &&
                     targets.FirstOrDefault(item => item.Curve == handleRef.Curve && item.Id == handleRef.VertexId)
                         is { AnchorId: { } anchorId })
                FocusPoint(new PointRef(handleRef.Curve, anchorId));
            else Controller.Select(new Selection.Foil());
            Redraw();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Return && focusedPoint is { } reference)
        {
            var point = targets.FirstOrDefault(item => item.Curve == reference.Curve && item.Id == reference.VertexId);
            if (point is not null) RequestValue(point);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Return && focusedStationIndex is { } st && Controller.Planform is { } planForEnter && st >= 0 && st < planForEnter.Stations.Count)
        {
            if (Controller.IsAnalysis) { Controller.ReportPointWarning(WorkbenchController.AnalysisPointRefusal); e.Handled = true; return; }
            Controller.Select(new Selection.Station(st, planForEnter.Stations[st].Eta));
            if (this.FindAncestorOfType<Shell.ShellHost>() is { } host) _ = host.EnterSectionAsync(EntryOrigin.Plan);
            else _ = Controller.EnterSectionAsync(st, EntryOrigin.Plan);
            e.Handled = true;
            return;
        }
        if (e.Key is Key.Back or Key.Delete && !command && !option)
        {
            if (Controller.Selection is Selection.Points { Items: var items } && items.Count > 1)
                Controller.ReportPointWarning("Remove points one at a time, so each change is measured.");
            else if (Controller.Selection is Selection.Points { Items: [var selected] })
                _ = Controller.ApplyPointCommandAsync(new PointCommand.RemovePoint(selected.Curve, selected.VertexId));
            e.Handled = true;
            return;
        }
        if (e.Key == Key.C && !command && !option) { ToggleComb(); e.Handled = true; return; }
        if (command && e.Key == Key.D0) { Fit(); e.Handled = true; return; }
        if (command && e.Key is Key.OemPlus or Key.Add or Key.OemMinus or Key.Subtract)
        {
            ZoomAt(e.Key is Key.OemPlus or Key.Add ? 1.2 : 1 / 1.2, new Point(Bounds.Width / 2, Bounds.Height / 2));
            e.Handled = true;
            return;
        }
        var screen = CurvePointLayer.ScreenDirection(e.Key);
        if (screen == default) return;
        if (option)
        {
            PanBy(screen.X * Bounds.Width * .1, screen.Y * Bounds.Height * .1);
            e.Handled = true;
            return;
        }
        if (focusedPoint is not { } focus) return;
        var (span, aft) = Layer(Controller.Planform).KeyboardDirection(e.Key);
        if (Controller.Gesture == GestureState.Idle && !Controller.BeginGesture(focus, GestureInput.Keyboard))
        {
            AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Assertive);   // live-region: PlanCanvas
            e.Handled = true;
            return;
        }
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Off);
        Controller.Nudge(span, aft, command ? NudgeModifier.Command : shift ? NudgeModifier.Shift : NudgeModifier.Plain);
        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (radiusRun is { Pointer: false } && e.Key is Key.Up or Key.Down)
        {
            EndRadiusRun(commit: true);
            e.Handled = true;
            return;
        }
        if (Controller?.Gesture == GestureState.Nudging && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            _ = Controller.EndGestureAsync(GestureEnd.KeyUp);
            e.Handled = true;
        }
    }

    private void UpdatePlan()
    {
        if (!attached) return;
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(UpdatePlan);
            return;
        }
        foreach (var peer in peers) peer.RefreshName();
        string chips = SliceChipName + "|" + string.Join("|", VisibleStationChips.Select(chip => chip.Index + ":" + Controller?.Planform?.Stations[chip.Index].ProfileName));
        if (chips != announcedSlice)
        {
            announcedSlice = chips;
            (ControlAutomationPeer.CreatePeerForElement(this) as PlanCanvasPeer)?.Refresh();   // the slice chip or a station chip appears, is renamed or goes
        }
        var plan = Controller?.Planform;
        Controller?.RefreshComb(plan);
        if (plan is null || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            targets.Clear();
            advisoryCrossing = false;
            Redraw();
            return;
        }
        var map = Layer(plan);
        MeasureComb(plan);
        targets.Clear();
        foreach (var curve in new[] { plan.Leading, plan.Trailing })
        foreach (var point in curve.Points)
        {
            targets.Add(point);
        }
        if (Controller!.Gesture != GestureState.Dragging)
        {
            gesturePointer = null;
            probeTarget = null;
            // The gesture ended (release, Escape) or the model changed: the Δ readout does not outlive it, and the hover readout
            // is read again from the model as it is now, never the text saved before the drag.
            if (Controller.Gesture == GestureState.Idle && ProbeText is not null)
            {
                if (LastHover is { } at) ReadHover(at); else ProbeText = null;
            }
        }
        else ApplyGestureProbe();
        // A nudge or drag moves the point under the reading: the strip follows it, quietly (design section 3.2, C6).
        RefreshSelectedReading(plan, announce: false);
        // D-2: the marker mirrors the controller's preview of the release check, at the offending hull point.
        advisoryCrossing = Controller!.GestureCrossing is not null;
        if (Controller.GestureCrossing is { } crossing) advisoryPoint = map.ToScreen(crossing.SpanMeters, crossing.Ordinate);
        Redraw();
    }

    // Ruling 111 (10) & F-24: double-click / Return on a group or single point focuses the Properties pane.
    private void RequestValue(PointView point)
    {
        if (Controller is { } controller && controller.IsGroupMember(new PointRef(point.Curve, point.Id)))
        {
            LastValueRequest = $"group:{point.Curve}";
            TabOut?.Invoke();
            return;
        }
        LastValueRequest = $"{point.Curve}:{point.Id}";
        TabOut?.Invoke();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        RenderBannerBounds = null;
        TooltipBounds = null;
        GestureLimitBounds = null;
        context.DrawRectangle(BackgroundBrush ?? Brushes.Transparent, null, new Rect(Bounds.Size));
        try
        {
            RenderGuard?.Invoke();
            RenderScene(context);
        }
        catch (Exception error)
        {
            RenderBanner = "Plan couldn't render. Try again.";
            CfdWorkbench.Desktop.Shell.ShellEvents.Record("shell.pane.render", "error", 0,
                System.Diagnostics.Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"),
                code: "shell.pane.render", pane: "plan", exceptionType: error.GetType().Name);
            if (!renderFailureNotified)
            {
                renderFailureNotified = true;
                RenderFailed?.Invoke(error);
            }
            DrawBanner(context, RenderBanner, DangerBrush ?? WarningBrush ?? Brushes.White);
        }
    }

    // The dashed baseline: gaps in the viewport colour punched along the accepted rails, both halves, before the point glyphs.
    private void DrawBaselineGaps(DrawingContext context, CurvePointLayer map, PlanformView accepted)
    {
        var gaps = new Pen(BackgroundBrush ?? Brushes.Black, 3, new DashStyle([3, 3], 3));
        foreach (double side in new[] { -1d, 1d })
            foreach (var rail in new[] { accepted.Leading, accepted.Trailing })
            {
                // One polyline per rail and side, so the dash pattern runs on along the rail instead of restarting per segment.
                var line = new StreamGeometry();
                using (var path = line.Open())
                {
                    path.BeginFigure(map.ToScreen(rail.Samples[0].SpanMeters * side, rail.Samples[0].Ordinate), false);
                    foreach (var sample in rail.Samples.Skip(1)) path.LineTo(map.ToScreen(sample.SpanMeters * side, sample.Ordinate));
                    path.EndFigure(false);
                }
                context.DrawGeometry(null, gaps, line);
            }
    }

    // The proposed outline, both halves, solid in the guided token over the dashed accepted outline.
    private void DrawGuidedPreview(DrawingContext context, CurvePointLayer map)
    {
        if (guidedPreview is not { } proposed) return;
        var pen = new Pen(GuidedPreviewBrush ?? SelectionBrush ?? Brushes.White, 3);
        foreach (double side in new[] { -1d, 1d })
            foreach (var rail in new[] { proposed.Leading, proposed.Trailing })
                for (int i = 1; i < rail.Samples.Count; i++)
                    context.DrawLine(pen, map.ToScreen(rail.Samples[i - 1].SpanMeters * side, rail.Samples[i - 1].Ordinate),
                        map.ToScreen(rail.Samples[i].SpanMeters * side, rail.Samples[i].Ordinate));
    }

    public void RetryRender()
    {
        RenderBanner = null;
        renderFailureNotified = false;
        RenderRecovered?.Invoke();
        Redraw();
    }

    private void RenderScene(DrawingContext context)
    {
        var plan = Controller?.Planform;
        if (plan is null) return;
        var map = Layer(plan);
        bool certified = Controller!.Inspection?.Geometry.Status == GeometryStatus.Certified;
        RenderBanner = certified ? null : "Foil geometry invalid. Point editing unavailable.";
        if (certified)
            using (context.PushOpacity(AcceptedOpacity))
                DrawPlan(context, map, DisplayedPlan ?? plan, Controller.Selection);
        else
        {
            using (context.PushOpacity(.35))
                DrawPlan(context, map, DisplayedPlan ?? plan, Controller.Selection);
            DrawBanner(context, RenderBanner!, WarningBrush ?? DangerBrush ?? Brushes.White);
        }
        (Rect Plate, FormattedText Value)? changePlate = null;   // drawn last, above the station chips
        if (rebuildPreview is { } preview)
        {
            var station = SelectionBrush ?? Brushes.White;
            var dash = new Pen(station, 2, new DashStyle([7, 4], 0));
            map.DrawCurve(context, preview.Curve.Samples, dash);
            using (context.PushOpacity(.7))
            {
                var polygon = new Pen(station, 1, new DashStyle([4, 3], 0));
                for (int i = 1; i < preview.Curve.Points.Count; i++)
                    context.DrawLine(polygon, map.ToScreen(preview.Curve.Points[i - 1]), map.ToScreen(preview.Curve.Points[i]));
            }
            var glyphs = new PointGlyphBrushes(station, station, BackgroundBrush ?? Brushes.Transparent, MuteBrush ?? Brushes.White);
            foreach (var point in preview.Curve.Points)
                CurvePointLayer.DrawGlyph(context, point, map.ToScreen(point), glyphs, false);
            if (Controller.CombVisible && !Controller.IsAnalysis && Controller.CombPerMetre > 0)
                try
                {
                    DrawTeeth(context, map, Planform.Teeth(preview.Curve, Controller.CombDensity), Controller.CombPerMetre, station, 1);
                }
                catch (InvalidOperationException)
                {
                    // A preview with a zero tangent draws no comb (Core refuses to call it straight).
                }
            var current = preview.Curve.Curve == "leading" ? plan.Leading : plan.Trailing;
            var at = current.Samples.OrderBy(item => Math.Abs(item.SpanMeters - preview.AtEta * plan.HalfSpanMeters)).First();
            var changed = preview.Curve.Samples.OrderBy(item => Math.Abs(item.SpanMeters - preview.AtEta * plan.HalfSpanMeters)).First();
            var first = map.ToScreen(at.SpanMeters, at.Ordinate);
            var second = map.ToScreen(changed.SpanMeters, changed.Ordinate);
            // The mockup's largest-change mark: a warning tick across the curve and a plate with the measured value.
            var tick = new Pen(WarningBrush ?? Brushes.White, 2);
            context.DrawLine(tick, first, second);
            context.DrawLine(tick, second + new Vector(0, -10), second + new Vector(0, 10));
            var value = new FormattedText($"{preview.MaxChange * 1000:0.00} mm", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, CanvasTypography.ResolveTypeface(this, FontWeight.SemiBold), CanvasTypography.ResolveFontSize(this), FoilBrush ?? Brushes.White);
            changePlate = (new Rect(second + new Vector(10, -9), new Size(value.Width + 10, value.Height + 4)), value);
        }
        DrawGestureLimit(context);
        if (advisoryCrossing)
        {
            var marker = new Pen(DangerBrush ?? Brushes.White, 4, new DashStyle([6, 3], 0));
            context.DrawLine(marker, advisoryPoint + new Vector(-12, -12), advisoryPoint + new Vector(12, 12));
            DrawLabel(context, "Edges would cross", advisoryPoint + new Vector(16, 8));
        }
        var stationPen = new Pen(SelectionBrush ?? Brushes.White, 1,
            new DashStyle([3, 3], 0));
        var strip = PlanformRect(map, plan);
        var chips = VisibleStationChips;
        if (chips.Count > 0)
            using (context.PushOpacity(.5))
                context.DrawRectangle(SoftBrush ?? BackgroundBrush, null,
                    new Rect(strip.Left, strip.Bottom + ChipGap / 2, strip.Width, ChipGap / 2 + ChipHeight + ChipGap / 2));
        foreach (var chip in chips)
        {
            var station = plan.Stations[chip.Index];
            var stationReading = CfdWorkbench.Core.Planform.Probe(plan, station.Eta);
            bool selected = Controller.Selection is Selection.Station chosen && chosen.Index == chip.Index;
            // The leader runs from the leading edge through the planform to the chip, so line and chip read as one station.
            context.DrawLine(selected ? new Pen(SelectionBrush ?? Brushes.White, 2) : stationPen,
                map.ToScreen(station.SpanMeters, stationReading.LeadingAftMeters), new Point(chip.Bounds.Center.X, chip.Bounds.Top));
            context.DrawRectangle(SoftBrush ?? BackgroundBrush,
                selected ? new Pen(SelectionBrush ?? Brushes.White, 2) : new Pen(MuteBrush ?? Brushes.White, 1), chip.Bounds, 4, 4);
            if (focusedStationIndex == chip.Index)
                context.DrawRectangle(null, new Pen(FocusBrush ?? Brushes.White, 3), chip.Bounds.Inflate(2), 5, 5);
            DrawLabel(context, station.ProfileName, chip.Bounds.Position + new Vector(8, 5), maxWidth: Math.Max(16, chip.Bounds.Width - 16));
        }
        if (SliceLayout() is { } slice)
        {
            var dash = new Pen(SelectionBrush ?? Brushes.White, 2, new DashStyle([5, 4], 0));
            var sliceReading = CfdWorkbench.Core.Planform.Probe(plan, slice.Eta);
            double span = slice.Eta * plan.HalfSpanMeters;
            foreach (double side in new[] { 1d, -1d })
                context.DrawLine(dash, map.ToScreen(side * span, sliceReading.LeadingAftMeters), map.ToScreen(side * span, sliceReading.TrailingAftMeters));
            var leader = new Pen(SelectionBrush ?? Brushes.White, 1, new DashStyle([3, 3], 0));
            context.DrawLine(leader, map.ToScreen(span, sliceReading.TrailingAftMeters), new Point(slice.Chip.Left + 8, slice.Chip.Top));
            context.DrawRectangle(null, dash, slice.Chip, 4, 4);
            if (slice.Shown.Length > 0) DrawLabel(context, slice.Shown, slice.Chip.Position + new Vector(8, 5));
            bool ready = Controller.AddStationReason is null && !Controller.SliceChecking;
            var button = new Pen(ready ? SelectionBrush ?? Brushes.White : MuteBrush ?? Brushes.White, 1);
            context.DrawRectangle(null, button, slice.Promote.Deflate(1), 3, 3);
            DrawLabel(context, Controller.SliceChecking ? WorkbenchController.CheckingCopy : PropertiesView.PromoteLabel, slice.Promote.Position + new Vector(8, 5));
            DrawLabel(context, "×", slice.Clear.Position + new Vector(8, 4));
        }
        if (changePlate is var (plate, reading))
        {
            context.DrawRectangle(SoftBrush ?? BackgroundBrush, new Pen(WarningBrush ?? Brushes.White, 1), plate);
            context.DrawText(reading, plate.Position + new Vector(5, 2));
        }
        double barLength = map.ToScreen(.05, 0).X - map.ToScreen(0, 0).X;
        if (barLength > 0 && barLength < Bounds.Width - 32)
        {
            double y = Bounds.Height - 28;
            var barPen = new Pen(FoilBrush ?? Brushes.White, 1);
            context.DrawLine(barPen, new Point(16, y), new Point(16 + barLength, y));
            context.DrawLine(barPen, new Point(16, y - 4), new Point(16, y + 4));
            context.DrawLine(barPen, new Point(16 + barLength, y - 4), new Point(16 + barLength, y + 4));
            DrawLabel(context, "50 mm · Plan · top", new Point(16, y - 20));
        }
        DrawGuidedPreview(context, map);   // under the hover, refusal and focus rings
        if (hoveredPoint is { } hovered)
            map.DrawHoverRing(context, hovered, MuteBrush ?? Brushes.White);
        if (Controller.RefusedPoint is { } refused && Controller.Selection is Selection.Points { Items: [var only] } && only == refused &&
            targets.FirstOrDefault(point => point.Curve == refused.Curve && point.Id == refused.VertexId) is { } refusedTarget)
            map.DrawRefusalRing(context, refusedTarget, WarningBrush ?? Brushes.White);
        if (focusedPoint is { } focus)
        {
            var target = targets.FirstOrDefault(point => point.Curve == focus.Curve && point.Id == focus.VertexId);
            if (target is not null)
                map.DrawFocusRing(context, target, FocusBrush ?? Brushes.White);
        }
        // The probe readout is the Tracing strip beneath the Plan (CAD-08: a strip, never an overlay), fed by TracingChanged.
        if (TooltipText is { } tooltip && hoveredPoint is { } hoveredTarget)
        {
            double maxTipWidth = Math.Max(120, Bounds.Width - 20);
            var formatted = CreateLabelText(tooltip, InkBrush ?? MuteBrush ?? FoilBrush ?? Brushes.White, maxTipWidth);
            double boxWidth = Math.Min(Math.Max(120, formatted.Width + 12), Bounds.Width - 8);
            double boxHeight = Math.Max(24, formatted.Height + 8);
            var centre = ScreenPoint(hoveredTarget);
            double left = Math.Clamp(centre.X + 14, 4, Math.Max(4, Bounds.Width - 4 - boxWidth));
            double top = Math.Clamp(centre.Y + 12, 40, Math.Max(40, Bounds.Height - 4 - boxHeight));
            var rect = new Rect(left, top, boxWidth, boxHeight);
            TooltipBounds = rect;
            context.DrawRectangle(SoftBrush ?? BackgroundBrush, new Pen(MuteBrush ?? Brushes.White, 1), rect, 3, 3);
            context.DrawText(formatted, new Point(left + 6, top + 4));
        }
    }

    public sealed record CombMeasure(int Drawn, int Clipped, double LongestPixels);

    /// <summary>What the last measure drew: teeth shown, teeth clipped at 60 px, and the longest tooth in pixels. The plate prints it.</summary>
    public CombMeasure CombStats { get; private set; } = new(0, 0, 0);
    public event Action? CombStatsChanged;

    private void MeasureComb(PlanformView plan)
    {
        var stats = new CombMeasure(0, 0, 0);
        if (Controller is { CombVisible: true, IsAnalysis: false, Comb: { } frame } controller && frame.SourceHash == plan.SourceHash)
        {
            var map = Layer(plan);
            foreach (var teeth in new[] { frame.Leading, frame.Trailing })
            {
                var marks = RailComb.Marks(teeth, controller.CombPerMetre, tooth =>
                {
                    var at = map.ToScreen(tooth.SpanMeters, tooth.Ordinate);
                    return (at.X, at.Y);
                });
                double pixels = controller.CombPerMetre < 1e-9 ? 0 : RailComb.ToothPixels / controller.CombPerMetre;
                stats = new(stats.Drawn + marks.Count, stats.Clipped + marks.Count(mark => mark.Clipped),
                    Math.Max(stats.LongestPixels, marks.Count == 0 ? 0 : marks.Max(mark => Math.Abs(mark.Tooth.Curvature) * pixels)));
            }
        }
        if (stats == CombStats) return;
        CombStats = stats;
        CombStatsChanged?.Invoke();
    }

    /// <summary>The comb of both rails (Ruling 194): the selected rail in the ink tone, the other in the muted tone, one shared gain.</summary>
    private void DrawComb(DrawingContext context, CurvePointLayer map, PlanformView plan, Selection selection)
    {
        if (Controller is not { CombVisible: true, IsAnalysis: false, Comb: { } frame } controller || frame.SourceHash != plan.SourceHash) return;
        string? hot = selection is Selection.Points { Items: [var first, ..] } ? first.Curve : null;
        var rails = new[] { (plan.Leading, frame.Leading, frame.LeadingPieces, 1d), (plan.Trailing, frame.Trailing, frame.TrailingPieces, -1d) };
        foreach (var (rail, teeth, pieces, wingSide) in rails)
        {
            bool selected = rail.Curve == hot;
            IBrush brush = selected ? InkBrush ?? Brushes.White : rail.Curve == "leading" ? MuteBrush ?? Brushes.White : FoilBrush ?? Brushes.White;
            DrawTeeth(context, map, teeth, controller.CombPerMetre, brush, selected ? .9 : .75, selected);
            var tick = new Pen(SelectionBrush ?? Brushes.White, 2);
            string prefix = rail.Curve == "leading" ? "LE" : "TE";
            for (int i = 0; i < pieces.Boundaries.Count; i++)
            {
                var foot = map.ToScreen(pieces.Boundaries[i].SpanMeters, pieces.Boundaries[i].Aft);
                context.DrawLine(tick, foot, foot + new Vector(0, wingSide * 12));
                var label = new FormattedText(prefix + (i + 1), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    CanvasTypography.ResolveTypeface(this, FontWeight.SemiBold), CanvasTypography.ResolveFontSize(this), SelectionBrush ?? Brushes.White);
                context.DrawText(label, foot + new Vector(-3, wingSide * 14 - (wingSide < 0 ? label.Height : 0)));
            }
        }
    }

    /// <summary>One rail's teeth, 1 px, each away from the centre of curvature; the envelope per continuous piece with a step at every jump.</summary>
    private void DrawTeeth(DrawingContext context, CurvePointLayer map, IReadOnlyList<RailTooth> teeth, double perMetre, IBrush brush, double opacity, bool selected = true)
    {
        var marks = RailComb.Marks(teeth, perMetre, tooth =>
        {
            var at = map.ToScreen(tooth.SpanMeters, tooth.Ordinate);
            return (at.X, at.Y);
        });
        bool highContrast = ActualThemeVariant == NativeReviewThemes.HighContrast;
        var ink = InkBrush ?? brush;
        // F-41: in High Contrast draw at full opacity, differentiating rails by stroke weight & dash pattern.
        var pen = highContrast
            ? (selected ? new Pen(brush, 1.5) : new Pen(brush, 1, new DashStyle([3, 2], 0)))
            : new Pen(brush, 1);
        double toothOpacity = highContrast ? 1.0 : opacity;
        var pieces = new List<List<Point>> { new() };
        var steps = new List<(Point From, Point To)>();
        Point? last = null;
        using (context.PushOpacity(toothOpacity))
            foreach (var mark in marks)
            {
                var foot = map.ToScreen(mark.Tooth.SpanMeters, mark.Tooth.Ordinate);
                var tip = mark.Dot ? foot : foot + new Vector(mark.Tooth.DirSpan, mark.Tooth.DirAft) * mark.Length;
                if (mark.Tooth.StartsPiece && last is { } before)
                {
                    steps.Add((before, tip));
                    pieces.Add([]);
                }
                pieces[^1].Add(tip);
                last = tip;
                if (mark.Dot)
                {
                    context.DrawEllipse(brush, null, foot, 1, 1);
                    continue;
                }
                context.DrawLine(pen, foot, tip);
                if (mark.Clipped)
                {
                    var cross = new Pen(ink, 1.5);
                    context.DrawLine(cross, tip + new Vector(-3, -3), tip + new Vector(3, 3));
                    context.DrawLine(cross, tip + new Vector(-3, 3), tip + new Vector(3, -3));
                }
                if (mark.Tooth.Corner)
                    context.DrawLine(new Pen(SelectionBrush ?? brush, 2, new DashStyle([2, 2], 0)), foot + new Vector(0, -22), foot + new Vector(0, 22));
            }
        using (context.PushOpacity(highContrast ? 1.0 : .5))
        {
            var envPen = highContrast
                ? new Pen(MuteBrush ?? brush, 1, new DashStyle([2, 2], 0))
                : new Pen(MuteBrush ?? brush, 1);
            foreach (var piece in pieces)
                for (int i = 1; i < piece.Count; i++)
                    context.DrawLine(envPen, piece[i - 1], piece[i]);
        }
        using (context.PushOpacity(highContrast ? 1.0 : .8))
            foreach (var (from, to) in steps)
                context.DrawLine(new Pen(ink, highContrast ? 1.5 : 1), from, to);
    }

    /// <summary>Everything the comb plate must not cover, as screen points no further than 4 px apart: the outline of both halves, the
    /// points, the teeth and the station chips (the ScaleBarBounds exclusion pattern, C11).</summary>
    public IReadOnlyList<Point> PlateObstacles()
    {
        var found = new List<Point>();
        if (Controller?.Planform is not { } plan || Bounds.Width <= 0 || Bounds.Height <= 0) return found;
        var map = Layer(plan);
        void Along(Point from, Point to)
        {
            int steps = Math.Max(1, (int)Math.Ceiling(Point.Distance(from, to) / 4));
            for (int i = 0; i <= steps; i++) found.Add(from + (to - from) * (i / (double)steps));
        }
        foreach (var rail in new[] { plan.Leading, plan.Trailing })
            foreach (double side in new[] { -1d, 1d })
            {
                var samples = rail.Samples.Select(sample => map.ToScreen(sample.SpanMeters * side, sample.Ordinate)).ToArray();
                for (int i = 1; i < samples.Length; i++) Along(samples[i - 1], samples[i]);
                foreach (var point in rail.Points) found.Add(map.ToScreen(point.SpanMeters * side, point.Ordinate));
            }
        if (Controller is { CombVisible: true, IsAnalysis: false, Comb: { } frame, CombPerMetre: var perMetre } && frame.SourceHash == plan.SourceHash)
            foreach (var teeth in new[] { frame.Leading, frame.Trailing })
                foreach (var mark in RailComb.Marks(teeth, perMetre, tooth =>
                {
                    var at = map.ToScreen(tooth.SpanMeters, tooth.Ordinate);
                    return (at.X, at.Y);
                }))
                {
                    var foot = map.ToScreen(mark.Tooth.SpanMeters, mark.Tooth.Ordinate);
                    Along(foot, foot + new Vector(mark.Tooth.DirSpan, mark.Tooth.DirAft) * mark.Length);
                }
        foreach (var chip in VisibleStationChips)
        {
            Along(chip.Bounds.TopLeft, chip.Bounds.TopRight);
            Along(chip.Bounds.BottomLeft, chip.Bounds.BottomRight);
            Along(chip.Bounds.TopLeft, chip.Bounds.BottomLeft);
            Along(chip.Bounds.TopRight, chip.Bounds.BottomRight);
        }
        return found;
    }

    /// <summary>Where a plate of this size goes: the first corner of the viewport that covers none of <see cref="PlateObstacles"/>,
    /// keeping off the view label (top left) and the scale bar (bottom left).</summary>
    public Rect ClearRect(Size size)
    {
        const double margin = 8, label = 80;
        double width = Bounds.Width, height = Bounds.Height;
        Rect[] candidates =
        [
            new(width - size.Width - margin, margin, size.Width, size.Height),
            new(width - size.Width - margin, height - size.Height - margin, size.Width, size.Height),
            new(label, margin, size.Width, size.Height),
            new(margin, height - size.Height - margin - ScaleBarBounds.Height, size.Width, size.Height)
        ];
        var obstacles = PlateObstacles();
        foreach (var rect in candidates)
        {
            var padded = rect.Inflate(6);
            if (rect.X >= 0 && rect.Y >= 0 && rect.Right <= width && rect.Bottom <= height && !obstacles.Any(padded.Contains)) return rect;
        }
        return candidates[0];
    }

    private void DrawRings(DrawingContext context, CurvePointLayer map)
    {
        var ring = new Pen(InkBrush ?? Brushes.White, 1.5);
        foreach (var (span, aft) in rings)
            context.DrawEllipse(null, ring, map.ToScreen(span, aft), 7, 7);
    }

    /// <summary>
    /// Ruling 96, variant A: while a limit holds the vertex, a dashed line across it with the one hold sentence; while the
    /// pointer is also held off the vertex, a dotted tether and a ring at the pointer. The cursor stays normal.
    /// </summary>
    private void DrawGestureLimit(DrawingContext context)
    {
        if (Controller?.GestureGroup is not null && Controller.GestureApplied is { } applied && gesturePointer is { } requested)
        {
            // Design §3.3, mockup frame D: the tether runs from the grabbed point's applied place to the pointer; the warn
            // outline (a square, not a ring) is on the binding member, even when the pointer is on another one.
            var grabbed = Layer(Controller.Planform!).ToScreen(applied.SpanMeters, applied.Ordinate);
            if (Point.Distance(requested, grabbed) > 4)
            {
                var tether = new Pen(MuteBrush ?? Brushes.White, 1.5, new DashStyle([1, 3], 0));
                context.DrawLine(tether, grabbed, requested);
                context.DrawEllipse(null, new Pen(MuteBrush ?? Brushes.White, 1.5), requested, 7, 7);
            }
        }
        if (Controller?.GestureGroup is not null && Controller.GestureBinding is { } binding &&
            targets.FirstOrDefault(point => point.Curve == binding.Point.Curve && point.Id == binding.Point.VertexId) is { } bound)
        {
            var centre = ScreenPoint(bound);
            context.DrawRectangle(null, new Pen(WarningBrush ?? Brushes.White, 2), new Rect(centre.X - 11, centre.Y - 11, 22, 22));
            if (Controller.GestureLimitText is { } limitText)
            {
                var dashed = new Pen(WarningBrush ?? Brushes.White, 2, new DashStyle([5, 3], 0));
                context.DrawLine(dashed, centre + new Vector(-40, 0), centre + new Vector(22, 0));
                DrawGestureLimitPlate(context, limitText, centre + new Vector(-40, 14));
            }
            return;
        }
        if (Controller?.GestureLimitText is not { } text || Controller.GestureLimitPoint is not { } held) return;
        var vertex = targets.FirstOrDefault(point => point.Curve == held.Curve && point.Id == held.VertexId);
        if (vertex is null) return;
        var at = ScreenPoint(vertex);
        var limitPen = new Pen(WarningBrush ?? Brushes.White, 2, new DashStyle([5, 3], 0));
        context.DrawLine(limitPen, at + new Vector(-40, 0), at + new Vector(22, 0));
        DrawGestureLimitPlate(context, text, at + new Vector(-40, 8));
        if (gesturePointer is { } pointer && Point.Distance(pointer, at) > 4)
        {
            var tether = new Pen(MuteBrush ?? Brushes.White, 1.5, new DashStyle([1, 3], 0));
            context.DrawLine(tether, at, pointer);
            context.DrawEllipse(null, new Pen(MuteBrush ?? Brushes.White, 1.5), pointer, 7, 7);
        }
    }

    private void DrawBanner(DrawingContext context, string copy, IBrush borderBrush)
    {
        double maxW = Math.Max(120, Bounds.Width - 24);
        var formatted = CreateLabelText(copy, InkBrush ?? FoilBrush ?? Brushes.White, maxW - 12);
        double w = Math.Min(formatted.Width + 12, maxW);
        double h = Math.Max(22, formatted.Height + 8);
        var rect = new Rect(12, 38, w, h);
        RenderBannerBounds = rect;
        context.DrawRectangle(SoftBrush ?? BackgroundBrush, new Pen(borderBrush, 1), rect, 3, 3);
        context.DrawText(formatted, new Point(rect.X + 6, rect.Y + 4));
    }

    private void DrawGestureLimitPlate(DrawingContext context, string copy, Point anchor)
    {
        double maxW = Math.Max(120, Bounds.Width - 16);
        var formatted = CreateLabelText(copy, InkBrush ?? MuteBrush ?? FoilBrush ?? Brushes.White, maxW - 12);
        double w = Math.Min(formatted.Width + 12, maxW);
        double h = Math.Max(22, formatted.Height + 6);
        double left = Math.Clamp(anchor.X, 4, Math.Max(4, Bounds.Width - 4 - w));
        double top = Math.Clamp(anchor.Y, 38, Math.Max(38, Bounds.Height - 4 - h));
        var rect = new Rect(left, top, w, h);
        GestureLimitBounds = rect;
        context.DrawRectangle(SoftBrush ?? BackgroundBrush, new Pen(WarningBrush ?? Brushes.White, 1), rect, 3, 3);
        context.DrawText(formatted, new Point(rect.X + 6, rect.Y + 3));
    }

    private FormattedText CreateLabelText(string copy, IBrush brush, double maxWidth) =>
        new(copy, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            CanvasTypography.ResolveTypeface(this), CanvasTypography.ResolveFontSize(this), brush)
        {
            MaxTextWidth = Math.Max(1, maxWidth),
            MaxTextHeight = Math.Max(20, CanvasTypography.ResolveFontSize(this) * 1.8),
            Trimming = TextTrimming.CharacterEllipsis
        };

    private void DrawLabel(DrawingContext context, string copy, Point position, double maxWidth = 408)
    {
        var formatted = CreateLabelText(copy, MuteBrush ?? FoilBrush ?? Brushes.White, maxWidth);
        context.DrawText(formatted, position);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new PlanCanvasPeer(this);

    private sealed class PlanCanvasPeer(PlanCanvas owner) : ControlAutomationPeer(owner)
    {
        public void Refresh() => InvalidateChildren();
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;
        protected override List<AutomationPeer>? GetChildrenCore()
        {
            owner.peers = owner.Controller?.Planform is not null
                ? owner.targets.Select(point => CurvePointLayer.Peer(owner, () => owner.PointName(point),
                    () => owner.ScreenPoint(owner.Live(point)), () => owner.RequestValue(point))).ToList()
                : [];
            var children = owner.peers.Cast<AutomationPeer>().ToList();
            foreach (var (rail, _) in owner.RadiusHandles)
                children.Add(CurvePointLayer.Peer(owner, () => owner.RadiusHandleName(rail),
                    () => owner.RadiusHandles.FirstOrDefault(item => item.Rail == rail).Center, () => owner.FocusRadiusHandle(rail)));
            if (owner.SliceChipName is not null) children.Add(new SliceChipPeer(owner));
            if (owner.Controller is { Planform: not null } controller)
                foreach (var chip in owner.VisibleStationChips)
                {
                    int index = chip.Index;
                    children.Add(new StationChipPeer(owner, controller, index,
                        () => controller.Planform is { } plan && index < plan.Stations.Count ? plan.Stations[index].ProfileName : "",
                        () => owner.VisibleStationChips.FirstOrDefault(item => item.Index == index)?.Bounds, EntryOrigin.Plan,
                        () => controller.Planform is { } plan && index < plan.Stations.Count ? ElevationView.StationName(index, plan.Stations[index].Eta) : ""));
                }
            return children;
        }
    }

    /// <summary>
    /// The inspection slice chip for assistive technology (design 5.6): one object named "Inspection slice, η …", Invoke =
    /// Promote, with Promote and × as its own invokable children. The station chips have their own
    /// peers (<see cref="StationChipPeer"/>, finding F-CHIP).
    /// </summary>
    private sealed class SliceChipPeer(PlanCanvas owner) : ControlAutomationPeer(owner), IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;
        protected override string GetNameCore() => owner.SliceChipName ?? "";
        protected override Rect GetBoundingRectangleCore() => ScreenRect(owner, owner.SliceChipBounds);
        public void Invoke() => _ = owner.Controller?.PromoteSliceAsync();
        protected override List<AutomationPeer>? GetChildrenCore() =>
        [
            new SliceActionPeer(owner, PropertiesView.PromoteLabel, () => owner.SlicePromoteBounds, () => _ = owner.Controller?.PromoteSliceAsync(),
                () => owner.Controller is { } controller ? controller.SliceChecking ? WorkbenchController.CheckingCopy : controller.AddStationReason : null),
            new SliceActionPeer(owner, WorkbenchController.ClearSliceLabel, () => owner.SliceClearBounds, () => owner.Controller?.ClearSlice())
        ];
    }

    private sealed class SliceActionPeer(PlanCanvas owner, string name, Func<Rect?> bounds, Action invoke, Func<string?>? unavailable = null) : ControlAutomationPeer(owner), IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override string GetNameCore() => name;
        protected override bool IsEnabledCore() => unavailable?.Invoke() is null;
        protected override string? GetHelpTextCore() => unavailable?.Invoke();
        protected override Rect GetBoundingRectangleCore() => ScreenRect(owner, bounds());
        public void Invoke() => invoke();
    }

    private static Rect ScreenRect(PlanCanvas owner, Rect? local) =>
        local is { } rect && owner.GetVisualRoot() is Visual root && owner.TranslatePoint(rect.TopLeft, root) is { } origin ? new Rect(origin, rect.Size) : default;

    /// <summary>Peers handed out by the last child query; each is told when the model moves under its name.</summary>
    private List<CurvePointLayer.PointPeer> peers = [];
    private string? announcedSlice;

    /// <summary>
    /// The point as the model holds it now. A peer is created from a snapshot taken at the last layout and a client may keep
    /// the peer across a drag, so the name and centre are read from the live point, found by curve and id (W-1 defect d).
    /// </summary>
    private PointView Live(PointView point)
    {
        var plan = Controller?.Planform;
        var curve = point.Curve == "leading" ? plan?.Leading : plan?.Trailing;
        return curve?.Points.FirstOrDefault(item => item.Id == point.Id) ?? point;
    }

    private string PointName(PointView captured)
    {
        var point = Live(captured);
        var plan = Controller?.Planform;
        var curve = point.Curve == "leading" ? plan?.Leading : plan?.Trailing;
        string role = PropertiesView.RoleText(point.Role).ToLowerInvariant();
        if (point.AnchorId is { } anchorId && curve?.Points.FirstOrDefault(item => item.Id == anchorId) is { } anchor)
        {
            double span = point.SpanMeters - anchor.SpanMeters;
            double aft = point.Ordinate - anchor.Ordinate;
            double angle = Math.Atan2(aft, span) * 180 / Math.PI;
            double length = Math.Sqrt(span * span + aft * aft) * 1000;
            role = $"{(point.Index < anchor.Index ? "in" : "out")} handle, angle {angle:F2}°, length {length:F2} mm";
        }
        string name = $"{(point.Curve == "leading" ? "Leading" : "Trailing")} edge, point {point.Index + 1} of {curve?.Points.Count ?? 0}, " +
            $"{role}, from root {point.SpanMeters * 1000:F2} mm, aft {point.Ordinate * 1000:F2} mm";
        // Ruling 96: the held limit is in the accessible name, in the same words as the strip and the marker.
        return Controller?.GestureLimitPoint is { } held && held.Curve == point.Curve && held.VertexId == point.Id
            && Controller.GestureLimitText is { } limit ? name + ". " + limit : name;
    }

    // F-3: the fitted view keeps the planform, both halves, every point glyph and every station chip clear of the
    // Tracing probe box (top band, 8 + 48 px) and the scale bar (bottom band, 50 px), with a margin.
    private const double GlyphMargin = 8;
    private const double ChipHalfWidth = 48;
    private const double ChipGap = 20;
    private const double ChipHeight = 24;
    private const double ChipDrop = ChipGap + ChipHeight;
    private const double ScaleBarBand = 50;
    private const double FitTop = 8 + 48 + 12 + GlyphMargin;

    /// <summary>The Plan's axis mapping (span right, aft down) for the shared point layer (SR-2).</summary>
    private CurvePointLayer Layer(PlanformView plan)
    {
        var size = Bounds.Size;
        var camera = Controller!.PlanCamera;
        var points = plan.Leading.Points.Concat(plan.Trailing.Points).ToArray();
        double halfWidth = Math.Max(plan.HalfSpanMeters, points.Max(item => Math.Abs(item.SpanMeters)));
        double minAft = Math.Min(plan.Leading.Samples.Min(item => item.Ordinate), points.Min(item => item.Ordinate));
        double maxAft = Math.Max(plan.Trailing.Samples.Max(item => item.Ordinate), points.Max(item => item.Ordinate));
        double usableWidth = size.Width - 2 * (ChipHalfWidth + GlyphMargin);
        double usableHeight = size.Height - FitTop - ChipDrop - ScaleBarBand - GlyphMargin;
        double scale = Math.Max(1, Math.Min(usableWidth / (2 * halfWidth), usableHeight / Math.Max(0.01, maxAft - minAft)))
            * camera.PixelsPerMeter / 1000;
        return new CurvePointLayer(
            (span, aft) => new Point(size.Width / 2 + span * scale + camera.PanSpanPixels,
                FitTop + (aft - minAft) * scale + camera.PanAftPixels),
            position => ((position.X - size.Width / 2 - camera.PanSpanPixels) / scale,
                (position.Y - FitTop - camera.PanAftPixels) / scale + minAft));
    }

    private static IReadOnlyList<string> PlanKeyboardTargets(PlanformView view) =>
        view.Leading.Points.Select(point => point.Id)
            .Concat(view.Trailing.Points.Select(point => point.Id))
            .Concat(Enumerable.Range(0, view.Stations.Count).Select(index => $"station:{index}"))
            .ToArray();

    /// <summary>How many times the whole plan was drawn. A drag frame draws it at most once (Ruling 291).</summary>
    public long PlanDraws { get; private set; }

    // The whole plan, recorded once per change and replayed by every render until the next one: the window's pass and any
    // bitmap of the canvas. A pointer move changes only what is drawn live around it (the station rings, the hover ring, the
    // tether), so it replays the plan (GESTURE-FRAME-BROADCAST-FANOUT, Ruling 291). The rings sit between the two layers.
    private (DrawingGroup Under, DrawingGroup Over)? planScene;

    /// <summary>What the plan shows changed: the next render draws it again.</summary>
    private void Redraw()
    {
        planScene = null;
        InvalidateVisual();
    }

    private void DrawPlan(DrawingContext context, CurvePointLayer map, PlanformView plan, Selection selection)
    {
        if (planScene is not var (under, over))
        {
            PlanDraws++;
            under = new DrawingGroup();
            using (var recording = under.Open()) DrawPlanUnder(recording, map, plan, selection);
            over = new DrawingGroup();
            using (var recording = over.Open()) DrawPlanOver(recording, map, plan, selection);
            planScene = (under, over);
        }
        under.Draw(context);
        if (GuidedBaselineDashed) DrawBaselineGaps(context, map, plan);   // under the glyphs, so the handles stay whole
        DrawRings(context, map);
        over.Draw(context);
    }

    // Paint order, bottom to top (design section 6): fill, comb, curves, probe rings, then the point glyphs.
    private void DrawPlanUnder(DrawingContext context, CurvePointLayer map, PlanformView plan, Selection selection)
    {
        var foil = FoilBrush ?? Brushes.White;
        var mute = MuteBrush ?? Brushes.White;
        var railPen = new Pen(foil, 2);
        double centreX = map.ToScreen(0, plan.Leading.Samples[0].Ordinate).X;
        context.DrawLine(new Pen(mute, 1), new Point(centreX, 0), new Point(centreX, Bounds.Height));
        foreach (double side in new[] { -1d, 1d })
        {
            var fill = new StreamGeometry();
            using (var path = fill.Open())
            {
                var first = plan.Leading.Samples[0];
                path.BeginFigure(map.ToScreen(first.SpanMeters * side, first.Ordinate), true);
                foreach (var sample in plan.Leading.Samples.Skip(1))
                    path.LineTo(map.ToScreen(sample.SpanMeters * side, sample.Ordinate));
                foreach (var sample in plan.Trailing.Samples.Reverse())
                    path.LineTo(map.ToScreen(sample.SpanMeters * side, sample.Ordinate));
                path.EndFigure(true);
            }
            using (context.PushOpacity(.25)) context.DrawGeometry(foil, null, fill);
        }
        if (Controller?.IsAnalysis == true && Controller.LayerSet.FirstOrDefault(l => l.Id == "plan-gamma") is { } gamma)
            PlanLoadLayer.Draw(context, map, plan, gamma, Bounds.Size, foil, SoftBrush ?? Brushes.Black, WarningBrush ?? foil, this);
        DrawComb(context, map, plan, selection);
        foreach (var rail in new[] { plan.Leading, plan.Trailing })
            foreach (double side in new[] { -1d, 1d })
                map.DrawCurve(context, rail.Samples, railPen, side);
    }

    private void DrawPlanOver(DrawingContext context, CurvePointLayer map, PlanformView plan, Selection selection)
    {
        var foil = FoilBrush ?? Brushes.White;
        var brushes = new PointGlyphBrushes(foil, SelectionBrush ?? Brushes.White, BackgroundBrush ?? Brushes.Transparent, MuteBrush ?? Brushes.White);
        DrawVerticalTipGuides(context, map, plan);
        foreach (var rail in new[] { plan.Leading, plan.Trailing })
            map.DrawPoints(context, rail, brushes, selection, Controller?.IsAnalysis == true);
        DrawTipCorners(context, map, plan);
    }

    // ---------------- Tip corner radius handles (docs/specs/rounded-wing-tips.md B1) ----------------

    private const double RadiusHandleRadius = 5;

    /// <summary>One radius drag or nudge run: it previews every frame and commits once, at release or key-up.</summary>
    private sealed class RadiusRun(TipCornerDrag drag, bool pointer)
    {
        public TipCornerDrag Drag { get; } = drag;
        public bool Pointer { get; } = pointer;
        public double Value { get; set; } = drag.StartRadiusMeters;
        public double Flat { get; set; } = drag.FlatTipEdgeMeters(drag.StartRadiusMeters);
        public bool Held { get; set; }
        public PlanformView? Preview { get; set; }
    }

    private RadiusRun? radiusRun;
    private PlanformView? landingPreview;   // the released run's outline, drawn until its commit lands
    private string? focusedRadius;
    private Task pendingCommit = Task.CompletedTask;
    private long previewGeneration;
    private (PlanformView Plan, IReadOnlyList<IReadOnlyList<PlanSample>> Outlines)? dottedCache;

    /// <summary>The plan drawn this frame: a radius run's preview, else the accepted plan.</summary>
    private PlanformView? DisplayedPlan => radiusRun?.Preview ?? landingPreview ?? Controller?.Planform;

    /// <summary>
    /// The round radius handles, starboard: at the blend's end on the tip line of a rounded corner, or on the corner square of
    /// a sharp corner that is selected or has keyboard focus. None in Analysis, under Round tip or on a 4.2 vertical tip tangent.
    /// </summary>
    public IReadOnlyList<(string Rail, Point Center)> RadiusHandles
    {
        get
        {
            if (Controller?.Planform is not { } accepted || DisplayedPlan is not { } plan || Bounds.Width <= 0 || Bounds.Height <= 0) return [];
            var map = Layer(accepted);
            return RadiusHandleSamples(plan, focusedRadius).Select(item => (item.Rail, map.ToScreen(item.At.SpanMeters, item.At.Ordinate))).ToArray();
        }
    }

    private IEnumerable<(string Rail, PlanSample At)> RadiusHandleSamples(PlanformView plan, string? focus)
    {
        // Round tip always draws both corners, so a plan without one needs no facts (reading them starts their 35-70 ms search).
        if (Controller is not { IsAnalysis: false } controller ||
            (plan.Leading.Corner is not null || plan.Trailing.Corner is not null) && controller.TipCorners?.Shape == "round") yield break;
        foreach (var rail in new[] { plan.Leading, plan.Trailing })
        {
            if (IsLegacyVerticalTip(rail)) continue;
            if (rail.Corner is { } corner) yield return (rail.Curve, corner.Handle);
            else if (radiusRun?.Drag.Rail == rail.Curve || focus == rail.Curve || IsSelectedCorner(rail))
                yield return (rail.Curve, new PlanSample(rail.Points[^1].SpanMeters, rail.Points[^1].Ordinate));
        }
    }

    private bool IsSelectedCorner(CurveView rail) =>
        Controller?.Selection is Selection.Points { Items: var items } && items.Any(item => item.Curve == rail.Curve && item.VertexId == rail.Points[^1].Id);

    private static bool IsLegacyVerticalTip(CurveView rail) =>
        rail.Points.Count >= 4 && rail.Points[^1].Kind == TangentKind.Vertical && rail.Points[^2].Eta == 1.0;

    /// <summary>The authored (sharp) outline from each blend's start to its corner, drawn dotted under the rounded outline.</summary>
    public IReadOnlyList<IReadOnlyList<Point>> DottedSharpOutline
    {
        get
        {
            if (Controller?.Planform is not { } accepted || DisplayedPlan is not { } plan || Bounds.Width <= 0 || Bounds.Height <= 0) return [];
            var map = Layer(accepted);
            return SharpOutlines(plan).Select(outline => (IReadOnlyList<Point>)outline.Select(at => map.ToScreen(at.SpanMeters, at.Ordinate)).ToArray()).ToArray();
        }
    }

    private IReadOnlyList<IReadOnlyList<PlanSample>> SharpOutlines(PlanformView plan)
    {
        if (dottedCache is { } cached && ReferenceEquals(cached.Plan, plan)) return cached.Outlines;
        var outlines = new List<IReadOnlyList<PlanSample>>();
        foreach (var rail in new[] { plan.Leading, plan.Trailing })
        {
            if (rail.Corner is not { } corner) continue;
            try
            {
                double from = Planform.ParameterAtEta(rail, corner.TangentEta);
                const int steps = 16;
                outlines.Add(Enumerable.Range(0, steps + 1).Select(i =>
                {
                    var reading = Planform.CurvatureAt(rail, from + (1 - from) * i / steps);
                    return new PlanSample(reading.SpanMeters, reading.Aft);
                }).ToArray());
            }
            catch (InvalidOperationException) { }   // a degenerate authored tangent has no outline to draw; the rounded rail still draws
        }
        dottedCache = (plan, outlines);
        return outlines;
    }

    /// <summary>A small non-draggable tick where each blend leaves the authored edge.</summary>
    public IReadOnlyList<Point> BlendStartTicks
    {
        get
        {
            if (Controller?.Planform is not { } accepted || DisplayedPlan is not { } plan || Bounds.Width <= 0 || Bounds.Height <= 0) return [];
            var map = Layer(accepted);
            return new[] { plan.Leading.Corner, plan.Trailing.Corner }.OfType<TipCornerView>()
                .Select(corner => map.ToScreen(corner.Tangent.SpanMeters, corner.Tangent.Ordinate)).ToArray();
        }
    }

    /// <summary>The live readout of a radius run: <c>R = 18.00 mm · flat 33.44 mm</c>.</summary>
    public string? RadiusPill => radiusRun is { } run ? TipCopy.RadiusPill(run.Value, run.Flat) : null;

    /// <summary>RTIP2-COPY-11 when a run is held at the largest radius because the flat tip edge is at its minimum.</summary>
    public string? RadiusHoldText => radiusRun is { Held: true } run && run.Drag.FlatBindsAtMax
        ? TipChord.HoldText(new GestureLimit(GestureLimitKind.TipMinimum, run.Drag.MinimumFlatMeters, 0) { FlatTipEdge = true })
        : null;

    public bool RadiusDragActive => radiusRun is { Pointer: true };

    /// <summary>The commit of the last radius run (completed when none is in flight).</summary>
    public Task PendingCommit => pendingCommit;

    public string? FocusedRadiusHandle => focusedRadius;

    /// <summary>Gives the rail's radius handle keyboard focus: Up and Down then nudge it 0.01 · 0.1 · 1 mm (Command · plain · Shift).</summary>
    public void FocusRadiusHandle(string rail)
    {
        if (Controller?.Planform is not { } plan || !RadiusHandleSamples(plan, rail).Any(item => item.Rail == rail)) return;
        focusedRadius = rail;
        focusedPoint = null;
        focusedStationIndex = null;
        int index = RadiusKeyboardRails(plan).ToList().IndexOf(rail);
        if (index >= 0) keyboardIndex = plan.Leading.Points.Count + plan.Trailing.Points.Count + index;
        Focus();
        Redraw();
    }

    /// <summary>The radius handles in the keyboard walk (after the points, before the stations): the ones drawn without focus.</summary>
    private IReadOnlyList<string> RadiusKeyboardRails(PlanformView plan) =>
        RadiusHandleSamples(plan, focus: null).Select(item => item.Rail).ToArray();

    /// <summary>The radius handle under <paramref name="position"/>, if it wins the press. On the tip-edge side of a corner square it beats the square.</summary>
    private string? RadiusHandleHit(Point position, PointView? squareHit)
    {
        if (Controller?.Planform is not { } plan) return null;
        var map = Layer(plan);
        var nearest = RadiusHandleSamples(plan, focusedRadius)
            .Select(item => (item.Rail, Distance: Point.Distance(position, map.ToScreen(item.At.SpanMeters, item.At.Ordinate))))
            .Where(item => item.Distance <= CurvePointLayer.HitRadius)
            .OrderBy(item => item.Distance)
            .Select(item => item.Rail)
            .FirstOrDefault();
        if (nearest is null || squareHit is null) return nearest;
        var rail = nearest == "leading" ? plan.Leading : plan.Trailing;
        double inward = nearest == "leading" ? 1 : -1;
        return inward * (map.FromScreen(position).Ordinate - rail.Points[^1].Ordinate) > 0 ? nearest : null;
    }

    private bool BeginRadiusRun(string rail, bool pointer)
    {
        if (Controller?.BeginTipCornerDrag(rail) is not { } drag) return false;
        radiusRun = new RadiusRun(drag, pointer);
        focusedRadius = rail;
        focusedPoint = null;
        return true;
    }

    /// <summary>Moves the run to <paramref name="requestedMeters"/> on the 0.01 mm grid, stopping at 0 and at the largest radius that fits.</summary>
    private void SetRadius(RadiusRun run, double requestedMeters)
    {
        double grid = Math.Round(requestedMeters * 1e5) / 1e5;
        double value = Math.Clamp(grid, 0, run.Drag.MaxRadiusMeters);
        run.Held = grid > run.Drag.MaxRadiusMeters;
        if (value == run.Value && run.Preview is not null) return;
        run.Value = value;
        run.Flat = run.Drag.FlatTipEdgeMeters(value);
        run.Preview = run.Drag.View(value, ++previewGeneration);
        Redraw();
    }

    /// <summary>Ends the run: a changed radius commits once (one undo step); Escape, or no change, commits nothing.</summary>
    private void EndRadiusRun(bool commit)
    {
        if (radiusRun is not { } run || Controller is not { } controller) return;
        radiusRun = null;
        if (commit && run.Value != run.Drag.StartRadiusMeters)
        {
            landingPreview = run.Preview;
            pendingCommit = CommitRadiusAsync(controller, run.Drag.Rail, run.Value);
        }
        Redraw();
    }

    private async Task CommitRadiusAsync(WorkbenchController controller, string rail, double radiusMeters)
    {
        try
        {
            if (await controller.ApplyTipCornerRadiusAsync(rail, radiusMeters) is CommitOutcome.Refused refused)
                controller.ReportPointWarning(refused.Copy);
        }
        finally
        {
            landingPreview = null;
            Redraw();
        }
    }

    private void DrawTipCorners(DrawingContext context, CurvePointLayer map, PlanformView plan)
    {
        var mute = MuteBrush ?? Brushes.White;
        var dotted = new Pen(mute, 1, new DashStyle([1, 3], 0));
        foreach (var outline in SharpOutlines(plan))
            for (int i = 1; i < outline.Count; i++)
                context.DrawLine(dotted, map.ToScreen(outline[i - 1].SpanMeters, outline[i - 1].Ordinate), map.ToScreen(outline[i].SpanMeters, outline[i].Ordinate));
        var tick = new Pen(mute, 1.5);
        foreach (var corner in new[] { plan.Leading.Corner, plan.Trailing.Corner }.OfType<TipCornerView>())
        {
            var at = map.ToScreen(corner.Tangent.SpanMeters, corner.Tangent.Ordinate);
            context.DrawLine(tick, at + new Vector(0, -4), at + new Vector(0, 4));
        }
        var fill = SelectionBrush ?? Brushes.White;
        var ring = new Pen(BackgroundBrush ?? Brushes.Black, 1.5);
        foreach (var (rail, sample) in RadiusHandleSamples(plan, focusedRadius))
        {
            var centre = map.ToScreen(sample.SpanMeters, sample.Ordinate);
            context.DrawEllipse(fill, ring, centre, RadiusHandleRadius, RadiusHandleRadius);
            if (focusedRadius == rail && IsFocused)
                context.DrawEllipse(null, new Pen(FocusBrush ?? Brushes.White, 2), centre, RadiusHandleRadius + 4, RadiusHandleRadius + 4);
            if (radiusRun?.Drag.Rail != rail || RadiusPill is not { } pill) continue;
            DrawGestureLimitPlate(context, pill, centre + new Vector(12, -34));
            if (RadiusHoldText is { } hold) DrawGestureLimitPlate(context, hold, centre + new Vector(12, 10));
        }
    }

    private string RadiusHandleName(string rail)
    {
        var plan = Controller?.Planform;
        double radius = (rail == "leading" ? plan?.Leading : plan?.Trailing)?.Corner?.RadiusMeters ?? 0;
        return $"{(rail == "leading" ? "Leading" : "Trailing")}-edge radius handle, {Quantity.TypedLength(radius)} mm";
    }

    /// <summary>Screen-space vertical guide segments along <c>y = half_span</c> for active G1 vertical tip handles.</summary>
    public IReadOnlyList<(Point Start, Point End)> VerticalTipGuides
    {
        get
        {
            if (Controller?.Planform is not { } plan || Bounds.Width <= 0 || Bounds.Height <= 0) return [];
            var map = Layer(plan);
            var list = new List<(Point, Point)>();
            foreach (var rail in new[] { plan.Leading, plan.Trailing })
            {
                if (rail.Points.Count < 4 || rail.Points[^1].Kind != TangentKind.Vertical || rail.Points[^2].Eta != 1.0) continue;
                var end = map.ToScreen(rail.Points[^1]);
                var handle = map.ToScreen(rail.Points[^2]);
                double yTop = Math.Min(end.Y, handle.Y) - 10;
                double yBot = Math.Max(end.Y, handle.Y) + 10;
                list.Add((new Point(end.X, yTop), new Point(end.X, yBot)));
            }
            return list;
        }
    }

    private void DrawVerticalTipGuides(DrawingContext context, CurvePointLayer map, PlanformView plan)
    {
        var guideBrush = FocusBrush ?? MuteBrush ?? Brushes.White;
        var guidePen = new Pen(guideBrush, 1, new DashStyle([3, 3], 0));
        var tickPen = new Pen(guideBrush, 1);
        foreach (var rail in new[] { plan.Leading, plan.Trailing })
        {
            if (rail.Points.Count < 4 || rail.Points[^1].Kind != TangentKind.Vertical || rail.Points[^2].Eta != 1.0) continue;
            var end = map.ToScreen(rail.Points[^1]);
            var handle = map.ToScreen(rail.Points[^2]);
            double yTop = Math.Min(end.Y, handle.Y) - 10;
            double yBot = Math.Max(end.Y, handle.Y) + 10;
            context.DrawLine(guidePen, new Point(end.X, yTop), new Point(end.X, yBot));
            context.DrawLine(tickPen, new Point(end.X - 4, yTop), new Point(end.X + 4, yTop));
            context.DrawLine(tickPen, new Point(end.X - 4, yBot), new Point(end.X + 4, yBot));
        }
    }
}

/// <summary>
/// A station chip for assistive technology (finding F-CHIP): named by the chip's visible text (WCAG 2.5.3), selectable, and, in the Plan,
/// carrying "Edit section…" as its invokable child. Shared by the Plan and the Side view; every read goes to the live model by station index.
/// </summary>
internal sealed class StationChipPeer(Control owner, WorkbenchController controller, int index, Func<string> name, Func<Rect?> bounds, EntryOrigin? editOrigin, Func<string>? description = null)
    : ControlAutomationPeer(owner), ISelectionItemProvider
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;
    protected override string GetNameCore() => name();
    protected override string? GetHelpTextCore() => description?.Invoke();
    protected override Rect GetBoundingRectangleCore() => ChipScreenRect(Owner, bounds());
    protected override List<AutomationPeer>? GetChildrenCore() => editOrigin is { } origin ? [new EditSectionPeer(Owner, controller, index, bounds, origin)] : [];

    public bool IsSelected => controller.Selection is Selection.Station chosen && chosen.Index == index;
    public ISelectionProvider? SelectionContainer => null;
    public void Select() { if (controller.Planform is { } plan && index < plan.Stations.Count) controller.Select(new Selection.Station(index, plan.Stations[index].Eta)); }
    public void AddToSelection() => Select();
    public void RemoveFromSelection() { }

    internal static Rect ChipScreenRect(Control owner, Rect? local) =>
        local is { } rect && owner.GetVisualRoot() is Visual root && owner.TranslatePoint(rect.TopLeft, root) is { } origin ? new Rect(origin, rect.Size) : default;

    private sealed class EditSectionPeer(Control owner, WorkbenchController controller, int index, Func<Rect?> bounds, EntryOrigin origin) : ControlAutomationPeer(owner), IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override string GetNameCore() => PropertiesView.EditSection;
        protected override Rect GetBoundingRectangleCore() => ChipScreenRect(Owner, bounds());
        protected override bool IsEnabledCore() => !controller.IsAnalysis;
        protected override string? GetHelpTextCore() => controller.IsAnalysis ? WorkbenchController.AnalysisPointRefusal : null;
        public void Invoke()
        {
            if (controller.IsAnalysis) { controller.ReportPointWarning(WorkbenchController.AnalysisPointRefusal); return; }
            // EnterSectionAsync throws its refusal synchronously, so it is caught here and reported as ShellHost.EnterSectionAsync does.
            try { _ = controller.EnterSectionAsync(index, origin); }
            catch (ContractError error) { controller.ReportPointWarning(error.Reason ?? error.Code); }
        }
    }
}

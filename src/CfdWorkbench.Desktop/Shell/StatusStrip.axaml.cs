using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using CfdWorkbench.Core;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Analysis;

namespace CfdWorkbench.Desktop.Shell;

/// <summary>The strip's one action (DR-STATUS-1): Try again, or Show (design §5.2), with what it runs.</summary>
public sealed record StripAction(string Label, Action Run);

/// <summary>
/// The status strip along the bottom of the shell (DR-STATUS-1; DESIGN.md §4 Status strip). It shows the last report only:
/// each report replaces the one before. <see cref="ShellHost.Report"/> is the one way in; the strip itself keeps no rule
/// about which report wins (STATUS-CLOBBER is the shell's sequence check).
/// </summary>
public partial class StatusStrip : UserControl
{
    // 12 px icons by kind (docs/mockups/status-bar.html V2): a check, a triangle, a circled cross.
    private const string IconInfo = "M2,6.5 L5,9 L10,3";
    internal const string IconWarning = "M6,1 L11.5,11 L0.5,11 Z M6,4.5 L6,7.5 M6,9 L6,9.8";
    private const string IconError = "M1,6 A5,5 0 1 1 11,6 A5,5 0 1 1 1,6 Z M4,4 L8,8 M8,4 L4,8";

    // The scaled copies of the prop tokens the strip draws with (DN-5), as the Properties pane does.
    private static readonly string[] ScaledTokens = ["PropFontSize", "PropLineHeight"];

    public StatusStrip()
    {
        InitializeComponent();
        SizeChanged += (_, _) => FitItems();
        // The one action slot: whatever the shown report carries runs here (UI-DEAD-CONTROL: never a dead button).
        StatusTryAgainButton.Click += (_, _) => Action?.Run();
        SweepCancelButton.Click += (_, _) => sweepCancelAction?.Invoke();
        SolverButton.Click += (_, _) => SolverSetupRequested?.Invoke();
        StudioModeButton.Click += (_, _) => StudioToggleRequested?.Invoke();
    }

    private Action? sweepCancelAction;
    private ReportKind? iconKind;

    /// <summary>Raised when the user clicks the Solver status item to open Guided Solver Setup (Ruling 69).</summary>
    public event Action? SolverSetupRequested;

    /// <summary>Raised when the user clicks the Studio/Manual mode toggle button on the status strip.</summary>
    public event Action? StudioToggleRequested;

    /// <summary>What Try again runs (the shell sets it); a report that offers Try again carries it as its action.</summary>
    public Action? TryAgain { get; set; }

    /// <summary>The action the shown report carries, or null.</summary>
    public StripAction? Action { get; private set; }

    /// <summary>The kind of the report the strip shows.</summary>
    public ReportKind Kind { get; private set; }

    /// <summary>The full text of the report the strip shows; empty until something happens (DR-STATUS-4).</summary>
    public string Text => StatusText.Text ?? "";

    /// <summary>Replaces the shown report. <paramref name="offerTryAgain"/> shows the one action after the message.</summary>
    public void Show(StatusReport report, bool offerTryAgain = false) =>
        Show(report, offerTryAgain ? new StripAction("Try again", () => TryAgain?.Invoke()) : null);

    /// <summary>Replaces the shown report; <paramref name="action"/> (Try again or Show) is the one action after it.</summary>
    public void Show(StatusReport report, StripAction? action)
    {
        ArgumentNullException.ThrowIfNull(report);
        Kind = report.Kind;
        StatusText.Text = report.Text;
        // Nothing is lost when the strip trims: the full text is the tooltip and the accessible name.
        ToolTip.SetTip(StatusText, report.Text);
        AutomationProperties.SetName(StatusText, report.Text);
        foreach (var control in new Control[] { StatusText, StatusKindIcon, StatusRail })
        {
            control.Classes.Set("warning", report.Kind == ReportKind.Warning);
            control.Classes.Set("error", report.Kind == ReportKind.Error);
        }
        // Parsed only when the kind changes: a report of the same kind rewrites no icon (track Q).
        if (iconKind != report.Kind)
        {
            iconKind = report.Kind;
            StatusKindIcon.Data = Avalonia.Media.Geometry.Parse(report.Kind switch
            {
                ReportKind.Warning => IconWarning,
                ReportKind.Error => IconError,
                _ => IconInfo
            });
        }
        StatusKindIcon.IsVisible = report.Text.Length > 0;
        Action = action;
        StatusTryAgainButton.Content = action?.Label ?? "Try again";
        AutomationProperties.SetName(StatusTryAgainButton, action?.Label);
        StatusTryAgainButton.IsVisible = action is not null;
    }

    /// <summary>Empties the strip (the recent-files list was cleared after all).</summary>
    public void Clear()
    {
        Show(new StatusReport(""));
        ToolTip.SetTip(StatusText, null);
    }

    /// <summary>The read-only items: selection, units, the estimate note and Text size (DESIGN.md §4).</summary>
    public void ShowItems(string? selection, bool foilOpen, bool estimates, double textScale, string units = "Metric")
    {
        var nextItems = (selection, foilOpen, estimates, textScale, units);
        if (lastShownItems == nextItems) return;
        lastShownItems = nextItems;
        if ((string?)UnitsButton.Content != units) { UnitsButton.Content = units; itemWidths.Remove(UnitsItem); }
        ToolTip.SetTip(UnitsButton, units == "Imperial"
            ? "Display units: Imperial (lb, kn, ft). Click to switch to Metric."
            : "Display units: Metric (kg, kn, m). Click to switch to Imperial.");
        string nextSel = selection ?? "";
        if (SelectionItemText.Text != nextSel) { SelectionItemText.Text = nextSel; itemWidths.Remove(SelectionItem); }
        string? selName = selection is null ? null : "Selection: " + selection;
        if (AutomationProperties.GetName(SelectionItem) != selName) AutomationProperties.SetName(SelectionItem, selName);
        string size = string.Create(CultureInfo.InvariantCulture, $"Text {textScale * 100:0} %");
        if (TextSizeItemText.Text != size) { TextSizeItemText.Text = size; itemWidths.Remove(TextSizeItem); }
        wanted = (selection is not null, true, estimates && foilOpen, true);
        FitItems();
    }

    /// <summary>Read-only state of the selected Analysis run, in either area mode.</summary>
    public void ShowAnalysisState(RunState state)
    {
        if (analysisWanted && lastAnalysisState == state) return;
        lastAnalysisState = state;
        string next = state switch
        {
            RunState.NoResult => "Analysis: no result",
            _ => "Analysis: " + state
        };
        if (AnalysisItemText.Text != next) { AnalysisItemText.Text = next; itemWidths.Remove(AnalysisItem); }
        if (AutomationProperties.GetName(AnalysisItem) != next) AutomationProperties.SetName(AnalysisItem, next);
        analysisWanted = true;
        FitItems();
    }

    /// <summary>Area 1 Setup recipe link status in the status strip (GEO-04, DR-SET-5).</summary>
    public void ShowSetupState(string text, bool visible)
    {
        if (setupWanted == visible && SetupItemText.Text == text) return;
        if (SetupItemText.Text != text) { SetupItemText.Text = text; itemWidths.Remove(SetupItem); }
        if (AutomationProperties.GetName(SetupItem) != text) AutomationProperties.SetName(SetupItem, text);
        setupWanted = visible;
        FitItems();
    }

    /// <summary>Area 4 local-sweep progress and reachable Cancel action in the status strip (UX-21).</summary>
    public void ShowSweepState(string text, bool visible, bool canCancel, Action? onCancel)
    {
        if (SweepItemText.Text != text) { SweepItemText.Text = text; itemWidths.Remove(SweepItem); }
        if (AutomationProperties.GetName(SweepItem) != text) AutomationProperties.SetName(SweepItem, text);
        sweepCancelAction = canCancel ? onCancel : null;
        bool nextCanCancel = visible && canCancel;
        if (sweepCanCancel != nextCanCancel) { sweepCanCancel = nextCanCancel; itemWidths.Remove(SweepItem); }
        if (SweepCancelButton.IsVisible != sweepCanCancel) SweepCancelButton.IsVisible = sweepCanCancel;
        sweepWanted = visible;
        FitItems();
    }

    /// <summary>Area 5 derived solver readiness item in the status strip (Ruling 69, F7a).</summary>
    public void ShowSolverState(SolverStatusSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        if (SolverItemText.Text != summary.StripLabel) { SolverItemText.Text = summary.StripLabel; itemWidths.Remove(SolverItem); }
        string nextName = $"{summary.StripLabel}. Open Solver setup";
        if (AutomationProperties.GetName(SolverButton) != nextName) AutomationProperties.SetName(SolverButton, nextName);
        string nextTip = summary.Reason ?? summary.StripLabel;
        if (!Equals(ToolTip.GetTip(SolverButton), nextTip)) ToolTip.SetTip(SolverButton, nextTip);
        SolverDot.Classes.Set("ready", summary.Readiness == SolverReadiness.Ready);
        SolverDot.Classes.Set("warning", summary.Readiness is SolverReadiness.SettingUp or SolverReadiness.NeedsRestart or SolverReadiness.ExistingUnverified);
        SolverDot.Classes.Set("error", summary.Readiness is SolverReadiness.NotReady or SolverReadiness.Blocked);
        FitItems();
    }

    private readonly Dictionary<Control, double> itemWidths = [];
    private (string? Selection, bool FoilOpen, bool Estimates, double TextScale, string Units)? lastShownItems;
    private (string? RevisionLabel, bool StudioActive)? lastRevisionState;
    private RunState? lastAnalysisState;
    private (bool Selection, bool Units, bool Estimates, bool TextSize) wanted = (false, true, false, true);
    private bool revisionWanted;
    private bool analysisWanted;
    private bool setupWanted;
    private bool sweepWanted;
    private bool sweepCanCancel;

    /// <summary>Shows the active single-live-artifact revision pill and updates the Studio/Manual toggle button label.</summary>
    public void ShowRevisionState(string? revisionLabel, bool studioActive)
    {
        string? normalizedRev = string.IsNullOrWhiteSpace(revisionLabel) ? null : revisionLabel.Trim();
        var nextRev = (normalizedRev, studioActive);
        if (lastRevisionState == nextRev) return;
        lastRevisionState = nextRev;

        string modeLabel = studioActive ? "↔ Manual" : "↔ Studio";
        if (!Equals(StudioModeButton.Content, modeLabel))
        {
            StudioModeButton.Content = modeLabel;
            itemWidths.Remove(StudioModeItem);
        }
        AutomationProperties.SetName(StudioModeButton, studioActive
            ? "Switch to Manual Workbench (Ctrl+\\)"
            : "Switch to CFD Studio (Ctrl+\\)");

        if (normalizedRev is null)
        {
            revisionWanted = false;
            if (RevisionItemText.Text != "") { RevisionItemText.Text = ""; itemWidths.Remove(RevisionItem); }
            AutomationProperties.SetName(RevisionItem, null);
        }
        else
        {
            revisionWanted = true;
            string display = $"Rev {normalizedRev}";
            if (RevisionItemText.Text != display) { RevisionItemText.Text = display; itemWidths.Remove(RevisionItem); }
            AutomationProperties.SetName(RevisionItem, $"Active foil revision {normalizedRev}");
        }
        FitItems();
    }

    /// <summary>
    /// The strip is one line: when the items would crowd the message (large Text size, narrow window) they drop in the order
    /// Text size, ≈ estimates, Studio mode button, revision pill, units, setup state, idle sweep state (protecting active sweep
    /// Cancel per UX-21), analysis state, solver state; the selection stays.
    /// Computes target visibilities in memory first using cached item widths so unchanged items never flip-flop IsVisible during drag frames.
    /// </summary>
    private void FitItems()
    {
        (Control Item, bool Wanted)[] slots =
        [
            (RevisionItem, revisionWanted),
            (StudioModeItem, true),
            (SetupItem, setupWanted),
            (SweepItem, sweepWanted),
            (AnalysisItem, analysisWanted),
            (SelectionItem, wanted.Selection),
            (SolverItem, true),
            (UnitsItem, wanted.Units),
            (EstimateItem, wanted.Estimates),
            (TextSizeItem, wanted.TextSize),
        ];

        double width = Bounds.Width;
        if (width <= 0 || this.GetVisualRoot() is null)
        {
            foreach (var (item, isWanted) in slots)
                if (item.IsVisible != isWanted)
                    item.IsVisible = isWanted;
            return;
        }

        var show = new Dictionary<Control, bool>(slots.Length);
        foreach (var (item, isWanted) in slots)
        {
            show[item] = isWanted;
            if (isWanted && !itemWidths.ContainsKey(item))
            {
                if (!item.IsVisible) item.IsVisible = true;
                item.Measure(Size.Infinity);
                if (item.DesiredSize.Width > 0)
                    itemWidths[item] = item.DesiredSize.Width;
            }
            else if (isWanted && item.IsVisible)
            {
                item.Measure(Size.Infinity);
                if (item.DesiredSize.Width > 0)
                    itemWidths[item] = item.DesiredSize.Width;
            }
        }

        double DesiredTotal() => slots.Where(s => show[s.Item]).Sum(s => itemWidths.GetValueOrDefault(s.Item, 64.0));
        foreach (var drop in new Control[] { TextSizeItem, EstimateItem, StudioModeItem, RevisionItem, UnitsItem, SetupItem, SweepItem, AnalysisItem, SolverItem })
        {
            if (DesiredTotal() <= width / 2) break;
            if (ReferenceEquals(drop, SweepItem) && sweepCanCancel) continue;
            show[drop] = false;
        }

        foreach (var (item, _) in slots)
        {
            bool target = show[item];
            if (item.IsVisible != target)
                item.IsVisible = target;
        }
    }

    /// <summary>DN-5: the strip's 11 px type scales with Text size, as the Properties pane's does.</summary>
    public void ApplyTextScale(double scale)
    {
        itemWidths.Clear();
        foreach (var key in ScaledTokens)
            if (Application.Current?.TryFindResource(key, out var value) == true && value is double size)
                StripRoot.Resources[key] = size * scale;
        FitItems();
    }
}

/// <summary>One step's strip report and the point it moved (the point Show selects when the step makes a crossing).</summary>
public sealed record SectionStepCopy(string Text, PointRef? Moved);

/// <summary>
/// The section steps' strip reports (design §11.4 COPY-174..176; paired copy COPY-185 and COPY-186, Ruling 60; the
/// insert report that replaces M1.1's Insert report, CTL retirement ruling 1). Every number is the step's own measurement:
/// the largest change is Core's <c>MaxChange</c> on its oracle, and point counts are read from the bytes.
/// </summary>
public static class SectionStrip
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static SectionStepCopy? Report(WorkbenchController controller, byte[] before, SectionMode mode, string station)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(mode);
        if (mode.LastReport is not { } report) return null;
        var baseCopy = ReportBody(controller, before, mode, station, report);
        if (baseCopy is null || report.Matches is not { Count: > 0 } afterMatches || controller.Inspection is not { } inspection)
            return baseCopy;
        string clause = MatchClause(before, afterMatches, inspection.Authored.Assignments);
        return clause.Length == 0 ? baseCopy : baseCopy with { Text = baseCopy.Text + " " + clause };
    }

    /// <summary>COPY-686 (COPY-C1): persistent scope chip for a unique station section, naming the blend's shared spacing.</summary>
    public static string UniqueScopeChip(byte[] bytes, IReadOnlyList<AuthoredAssignment> assignments, string station)
    {
        var (basisProfile, hasOtherAnchors, matches) = Compatible.Summary(bytes);
        var basisMatch = matches.FirstOrDefault(item => item.Basis);
        string basisStation = basisMatch is { Assignments.Count: > 0 }
            ? JoinStationNames(basisMatch.Assignments, assignments)
            : string.IsNullOrWhiteSpace(basisProfile) ? station : basisProfile;
        string? otherAnchors = null;
        if (hasOtherAnchors)
        {
            var others = matches
                .Where(item => !item.Basis)
                .SelectMany(item => item.Assignments)
                .Distinct()
                .OrderBy(index => index)
                .ToArray();
            if (others.Length > 0)
                otherAnchors = JoinStationNames(others, assignments);
        }
        return Labels.CompatibleScopeUnique(station, basisStation, otherAnchors);
    }

    private static string MatchClause(byte[] before, IReadOnlyList<BlendMatch> afterMatches, IReadOnlyList<AuthoredAssignment> assignments)
    {
        var beforeMatches = Compatible.Matches(before);
        var clauses = new List<string>();
        foreach (var match in afterMatches)
        {
            if (string.Equals(match.Kind, "identity", StringComparison.Ordinal)) continue;
            var prior = beforeMatches.FirstOrDefault(item => item.Assignments.SequenceEqual(match.Assignments))
                ?? beforeMatches.FirstOrDefault(item => string.Equals(item.Profile, match.Profile, StringComparison.Ordinal));
            bool changed = prior is null
                || string.Equals(prior.Kind, "identity", StringComparison.Ordinal)
                || Math.Abs(match.SurfaceDeviationMeters - prior.SurfaceDeviationMeters) > 1e-12;
            if (!changed) continue;
            string who = match.Assignments.Count > 0 ? JoinStationNames(match.Assignments, assignments) : match.Profile;
            clauses.Add(Labels.CompatibleStripClause(who, match.SurfaceDeviationMeters));
        }
        return string.Join(" ", clauses);
    }

    private static string JoinStationNames(IReadOnlyList<int> indices, IReadOnlyList<AuthoredAssignment> assignments)
    {
        var names = new List<string>(indices.Count);
        foreach (int index in indices)
        {
            if ((uint)index >= (uint)assignments.Count) continue;
            names.Add(ElevationView.StationName(index, assignments[index].Eta));
        }
        return names.Count switch
        {
            0 => "the wing",
            1 => names[0],
            2 => names[0] + " and " + names[1],
            _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1]
        };
    }

    private static SectionStepCopy? ReportBody(WorkbenchController controller, byte[] before, SectionMode mode, string station, SectionStepReport report)
    {
        int assignment = mode.Draft.Assignment;
        var oldUpper = Sections.View(before, assignment, SurfaceSide.Upper, "accepted", 0);
        var oldLower = Sections.View(before, assignment, SurfaceSide.Lower, "accepted", 0);
        var upper = controller.SectionCurve(SurfaceSide.Upper)!;
        var lower = controller.SectionCurve(SurfaceSide.Lower)!;
        string largest = $"Largest change {Pct(report.MaxChange)} % chord.";
        string counts = oldUpper.Points.Count == oldLower.Points.Count && upper.Points.Count == lower.Points.Count
            ? $"{oldUpper.Points.Count} → {upper.Points.Count} points each"
            : $"upper {oldUpper.Points.Count} → {upper.Points.Count}, lower {oldLower.Points.Count} → {lower.Points.Count} points";
        switch (report.Kind)
        {
            case "move":
                return Moved(before, mode, station, oldUpper, oldLower, upper, lower);
            case "insert" or "insert-anchor":
            {
                var added = Added(oldUpper, upper) ?? Added(oldLower, lower);
                if (added is null) return new($"Inserted a point ({counts}). {largest}", null);
                string what = report.Kind == "insert-anchor" ? "an anchor" : "a point";
                return new($"Inserted {what} at {Pct(added.SpanMeters)} % chord: now point {added.Index + 1} on both surfaces ({counts}). {largest}", null);
            }
            case "delete":
                return new($"Deleted a point on both surfaces ({counts}). {largest}", null);
            case "set-type" when upper.Points.Count > oldUpper.Points.Count:
            {
                // COPY-185 (proposed): the point became an anchor on both surfaces.
                var anchor = upper.Points.Where(point => point.Role == PointRole.Anchor)
                    .FirstOrDefault(point => !oldUpper.Points.Any(old => old.Id == point.Id && old.Role == PointRole.Anchor));
                if (anchor is null) return new($"The point is now an anchor on both surfaces ({counts}). {largest}", null);
                return new($"Point {anchor.Index + 1} is now an anchor on both surfaces (point {anchor.Index + 1} of {upper.Points.Count}; {counts}). " +
                    $"{largest} Curvature now breaks at {Pct(anchor.SpanMeters)} % chord.", null);
            }
            case "set-type":
                return new($"The point is now a control point on both surfaces ({counts}). {largest}", null);   // COPY-175, paired
            case "set-tangent":
                return new($"Tangent changed on both surfaces. {largest}", null);
            case "fair" or "rebuild":
                return new($"Smoothed the section ({counts}). {largest}", null);
            case "replace":
            {
                if (report.Import is not { } import)
                    return new($"Section changed. {largest}", null);
                string stations = ReplaceStations(controller, import.Stations);
                string source = string.IsNullOrWhiteSpace(controller.LastReplaceName) ? "the section" : controller.LastReplaceName;
                const string undo = "Ctrl+Z";
                return new(
                    $"Replaced {stations} with {source}. Fit {ReplaceMicrons(controller, import)} µm (limit 10 µm). {undo} puts the old section back.",
                    null);
            }
            case "make-unique":
                return new($"{station} now has its own copy of the section. The other stations keep {mode.Draft.Profile}.", null);
            case "thickness":
                return new(mode.Draft.Intent == ThicknessIntent.UseSource
                    ? "Station t/c now comes from this section."
                    : SectionThickness.BackToCurve(report.DroppedThickness, station), null);
            case "station-thickness" when report.StationThickness is { } change && controller.Inspection is { } inspection:
                return new(SectionThickness.Receipt(change, station, Sections.Facts(mode.Draft.Bytes, assignment).StationChordMeters,
                    inspection.Authored.Assignments[^1].SpanMeters), null);
            default:
                return new($"Section changed. {largest}", null);
        }
    }

    private static PointView? Added(CurveView before, CurveView after) =>
        after.Points.FirstOrDefault(point => before.Points.All(old => old.Id != point.Id));

    // COPY-176 (a y move on one surface) and COPY-186 (an x move, shared by both surfaces).
    private static SectionStepCopy? Moved(byte[] before, SectionMode mode, string station, CurveView oldUpper, CurveView oldLower,
        CurveView upper, CurveView lower)
    {
        var facts = Sections.Facts(mode.Draft.Bytes, mode.Draft.Assignment);
        string tail = $"Own t/c {Pct(facts.OwnThickness)} %; {station} stays {Pct(facts.StationThicknessRatio)} % t/c.";
        foreach (var (side, old, now) in new[] { ("upper", oldUpper, upper), ("lower", oldLower, lower) })
        {
            foreach (var point in now.Points)
            {
                var was = old.Points.FirstOrDefault(item => item.Id == point.Id);
                if (was is null || was.SpanMeters == point.SpanMeters && was.Ordinate == point.Ordinate) continue;
                var moved = new PointRef(side, point.Id, mode.Draft.Profile);
                if (was.SpanMeters != point.SpanMeters)
                    return new($"Moved point {point.Index + 1} on both surfaces: x {Pct(was.SpanMeters)} → {Pct(point.SpanMeters)} % chord. {tail}", moved);
                double distance = Math.Abs(point.Ordinate - was.Ordinate);
                return new($"Moved {side} point {point.Index + 1} by {Pct(distance)} % chord. {tail}", moved);
            }
        }
        return null;
    }

    private static string ReplaceStations(WorkbenchController controller, IReadOnlyList<int>? stations)
    {
        if (stations is not { Count: > 0 } || controller.Inspection is not { } inspection) return "the stations";
        var names = new List<string>(stations.Count);
        foreach (int index in stations)
        {
            if ((uint)index >= (uint)inspection.Authored.Assignments.Count) continue;
            names.Add(ElevationView.StationName(index, inspection.Authored.Assignments[index].Eta));
        }
        return names.Count switch
        {
            0 => "the stations",
            1 => names[0],
            2 => names[0] + " and " + names[1],
            _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1]
        };
    }

    private static string ReplaceMicrons(WorkbenchController controller, ImportReport import)
    {
        double chord = 0;
        if (import.Stations is { Count: > 0 } stations && controller.Inspection is { } inspection && controller.Section is { } mode)
        {
            foreach (int index in stations)
            {
                if ((uint)index >= (uint)inspection.Authored.Assignments.Count) continue;
                chord = Math.Max(chord, Placement.Frame(mode.Draft.Bytes, inspection.Authored.Assignments[index].Eta).ChordMeters);
            }
        }
        return (import.MaxResidual * chord * 1e6).ToString("0.00", Inv);
    }

    private static string Pct(double fraction) => (fraction * 100).ToString("0.00", Inv).Replace('-', Quantity.Minus);
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CfdWorkbench.Core;
using CfdWorkbench.Desktop.Panes;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Persistence;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Track PNL (docs/design/m12c-section-editor.md §12.4): the Points pane, the section rows of Properties, the strip's
/// section reports and Show, the workspaces and the section commands, on the whole realized window
/// (UI-RENDERED-STATE). Run from the status-strip suite.
/// </summary>
public static class PointsPaneTests
{
    private const string Copy123 = "Upper and lower surfaces cross. Move the point back to finish.";
    private const string Copy124 = "Surfaces no longer cross. Finish is available.";

    // Readiness only: checks moved out of the fast ring (round-oct06 SPL, Ruling 123); never run by tools/run-tests.sh.
    internal static void RunReadiness()
    {
        Section("SectionCommands_EveryRow_RunsOrNamesReason", (controller, host, window) =>
        {
            var ids = CommandTable.Rows.Select(row => row.Id).Where(ShellHost.IsShellCommand).ToList();
            var failures = new List<string>();
            foreach (var id in ids)
            {
                string? reason = host.ShellCommandReason(id);
                if (reason is null != host.CanRun(id)) failures.Add($"{id}: CanRun disagrees with its reason");
                if (reason is { Length: 0 }) failures.Add($"{id}: empty reason");
            }
            // In the mode with a control point selected, every row runs or names why not; a run leaves a report.
            SelectControl(controller);
            Settle(window);
            // Modal rows (CommandRow.Modal, the one flag; Commands_ModalFlag_MatchesRowsThatShowADialog keeps it true) have their own
            // dialog checks; awaiting them here would wait for an operator choice. Finish and Cancel end the mode, so they run apart.
            var modal = CommandTable.Rows.Where(row => row.Modal).Select(row => row.Id).ToHashSet();
            foreach (var id in ids.Where(id => !modal.Contains(id) && id is not ("section.finish" or "section.cancel")))
            {
                string? reason = host.ShellCommandReason(id);
                string before = host.StatusStrip.Text;
                long generation = controller.Section?.Draft.Generation ?? -1;
                bool rightShown = host.RightSidebarShown;
                Pump(host.RunCommand(id));
                WaitAssessed(controller, window);
                if (reason is not null && host.StatusStrip.Text != reason) failures.Add($"{id}: refusal not reported ('{host.StatusStrip.Text}')");
                // Ruling 294: a dock toggle's effect is its dock's visibility (view.toggle-right, W7-SHELL F-18).
                if (reason is null && host.StatusStrip.Text == before && (controller.Section?.Draft.Generation ?? -1) == generation &&
                    host.RightSidebarShown == rightShown)
                    failures.Add($"{id}: ran with no visible effect");
                if (controller.Section is null) Pump(controller.EnterSectionAsync(0, EntryOrigin.Palette));
                if (controller.Selection is not Selection.Points) SelectControl(controller);
                Settle(window);
            }
            // UI-DEAD-CONTROL in the section mode: every enabled button in the shell has an action.
            foreach (var button in host.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible && button.IsEnabled &&
                         button.Name?.StartsWith("PART_", StringComparison.Ordinal) != true))
            {
                if (button.Command is not null || button.Flyout is MenuFlyout { Items.Count: > 0 }) continue;
                // Ruling 294: an Expander's template header acts through IsExpanded. Toggle it the way input does (its
                // automation peer), read IsExpanded, and toggle it back.
                if (button is Avalonia.Controls.Primitives.ToggleButton { TemplatedParent: Expander expander } header)
                {
                    var toggle = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(header)
                        .GetProvider<Avalonia.Automation.Provider.IToggleProvider>();
                    bool expanded = expander.IsExpanded;
                    toggle?.Toggle();
                    if (expander.IsExpanded != expanded) toggle!.Toggle();
                    else failures.Add("dead Expander header " + (expander.Name ?? expander.Header?.ToString()));
                    continue;
                }
                var store = typeof(Interactive).GetField("_eventHandlers", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .GetValue(button) as System.Collections.IDictionary;
                if (store?.Contains(Button.ClickEvent) != true) failures.Add("dead button " + (button.Name ?? button.Content?.ToString()));
            }
            Pump(host.RunCommand("section.cancel"));
            Settle(window);
            if (controller.Section is not null || !host.StatusStrip.Text.StartsWith("Cancelled. ", StringComparison.Ordinal))
                failures.Add($"section.cancel: '{host.StatusStrip.Text}'");
            if (failures.Count > 0) throw new InvalidOperationException(string.Join("; ", failures));
        });
        Section("Properties_SectionPointTypedX_OneStepExact", (controller, host, window) =>
        {
            SelectUpper(controller, "cv-5");
            Settle(window);
            int steps = controller.Section!.Draft.StepCount;
            var (typed, expected) = Between(controller, "cv-5");
            var box = Need<TextBox>(host.Properties, "PointSpanInput");
            box.Focus();
            box.Text = typed;
            Key(box, Avalonia.Input.Key.Enter);
            Pump(host.Properties.Pending);   // the typed step runs off the UI thread (SETTLE-BEFORE-OFF-THREAD-COMMIT)
            WaitAssessed(controller, window);
            var point = controller.SectionCurve(SurfaceSide.Upper)!.Points.Single(item => item.Id == "cv-5");
            if (controller.Section!.Draft.StepCount != steps + 1 || point.SpanMeters != expected)
                throw new InvalidOperationException($"steps {steps} → {controller.Section.Draft.StepCount}; x {point.SpanMeters:R}");
        });
        Section("Properties_SectionPointTypedMmX_ConvertedAtStationChord", (controller, host, window) =>
        {
            SelectUpper(controller, "cv-5");
            Settle(window);
            double chord = Sections.Facts(controller.Section!.Draft.Bytes, controller.Section.Draft.Assignment).StationChordMeters;
            var (typed, _) = Between(controller, "cv-5");
            double millimetres = double.Parse(typed, System.Globalization.CultureInfo.InvariantCulture) / 100 * chord * 1000;
            string mm = millimetres.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            var box = Need<TextBox>(host.Properties, "PointSpanInput");
            box.Focus();
            box.Text = mm + " mm";
            Key(box, Avalonia.Input.Key.Enter);
            Pump(host.Properties.Pending);   // the typed step runs off the UI thread (SETTLE-BEFORE-OFF-THREAD-COMMIT)
            WaitAssessed(controller, window);
            var point = controller.SectionCurve(SurfaceSide.Upper)!.Points.Single(item => item.Id == "cv-5");
            double expected = double.Parse(mm, System.Globalization.CultureInfo.InvariantCulture) / 1000 / chord;
            string strip = host.StatusStrip.Text;
            if (point.SpanMeters != expected || !strip.Contains($"= {Quantity.Typed(expected * 100)} % chord", StringComparison.Ordinal))
                throw new InvalidOperationException($"x {point.SpanMeters:R} (expected {expected:R} at chord {chord}); strip '{strip}'");
        });
        Section("StatusStrip_CrossingCleared_Copy124RenderedOnce", (controller, host, window) =>
        {
            int cleared = 0;
            var text = StatusStripTests.Text(host);
            text.PropertyChanged += (_, change) =>
            {
                if (change.Property == TextBlock.TextProperty && change.NewValue as string == Copy124) cleared++;
            };
            var point = controller.SectionCurve(SurfaceSide.Upper)!.Points.Single(item => item.Id == "cv-3");
            // A step with no crossing before it never says COPY-124.
            Pump(host.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, "cv-3", point.SpanMeters, point.Ordinate + 0.005)));
            WaitAssessed(controller, window);
            if (cleared != 0) throw new InvalidOperationException("COPY-124 shown without a crossing");
            Pump(host.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, "cv-3", point.SpanMeters, -0.3)));
            WaitAssessed(controller, window);
            Pump(controller.UndoSectionStepAsync());
            WaitAssessed(controller, window);
            if (cleared != 1 || host.StatusStrip.Text != Copy124)
                throw new InvalidOperationException($"COPY-124 rendered {cleared} times; strip '{host.StatusStrip.Text}'");
            Pump(host.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, "cv-3", point.SpanMeters, point.Ordinate + 0.006)));
            WaitAssessed(controller, window);
            if (cleared != 1) throw new InvalidOperationException($"COPY-124 rendered {cleared} times after a later step");
        });
    }

    public static void Run()
    {
        Pane("Workspace_Precision_ShowsPointsInHomeRegion", (controller, host, window) =>
        {
            host.ApplyWorkspace(WorkspaceId.Precision);
            Settle(window);
            var points = host.Points;
            var at = points.TranslatePoint(default, window) ?? throw new InvalidOperationException("Points pane not in the window");
            var model = host.ModelView.TranslatePoint(new Point(host.ModelView.Bounds.Width, 0), window)!.Value;
            if (!host.RightSidebarShown || !points.IsEffectivelyVisible || !(points.Bounds.Width > 0) ||
                host.LayoutFactory.RightToolDock.ActiveDockable != host.LayoutFactory.PointsTool || !(at.X >= model.X - 1) ||
                Need<StackPanel>(points, "PointsGroups").Children.Count != 5)
                throw new InvalidOperationException($"Points at x {at.X} (model right {model.X}), visible {points.IsEffectivelyVisible}, right bar {host.RightSidebarShown}");
            if (!host.Properties.IsEffectivelyVisible) throw new InvalidOperationException("Precision hid Properties (Planform plus Points)");
        });

        Pane("Workspace_Planform_HidesPoints", (controller, host, window) =>
        {
            host.ApplyWorkspace(WorkspaceId.Precision);
            Settle(window);
            host.ApplyWorkspace(WorkspaceId.Planform);
            Settle(window);
            // Hidden = out of the window (Dock detaches a removed tool), or not effectively visible in it.
            if (host.RightSidebarShown || host.Points.GetVisualRoot() is not null && host.Points.IsEffectivelyVisible || !host.Properties.IsEffectivelyVisible)
                throw new InvalidOperationException($"Planform: right bar {host.RightSidebarShown}, Points visible {host.Points.IsEffectivelyVisible}, attached {host.Points.GetVisualRoot() is not null}, parent {host.Points.GetVisualParent()?.GetType().Name}, Properties visible {host.Properties.IsEffectivelyVisible}");
            Pump(host.RunCommand("window.workspace-precision"));
            Settle(window);
            if (!host.Points.IsEffectivelyVisible) throw new InvalidOperationException("⌘2's row did not show the Points pane");
        });

        Section("PointsPane_SectionMode_ControlNetGroupsWithKind", (controller, host, window) =>
        {
            Pump(host.ApplySectionStepAsync(new SectionStep.SetType(SurfaceSide.Upper, "cv-3", true)));
            Settle(window);
            var model = host.Points.Model ?? throw new InvalidOperationException("no Points model");
            var upper = controller.SectionCurve(SurfaceSide.Upper)!;
            var lower = controller.SectionCurve(SurfaceSide.Lower)!;
            int degree = upper.Knots.Count - upper.Points.Count - 1;
            var anchorRow = model.Groups[0].Rows.Single(row => row.Target.VertexId == "cv-3");
            int index = upper.Points.Single(point => point.Id == "cv-3").Index;
            var partner = model.Groups[1].Rows.Single(row => row.Point == (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (model.Heading != $"Control net · degree {degree}" || model.Note != PointsView.PairedNote ||
                !model.Columns.SequenceEqual(["Point", "Type", "x % c", "y % c", "Kind"]) ||
                model.Groups.Select(group => group.Title).SequenceEqual(["Upper surface", "Lower surface"]) is false ||
                model.Groups[0].Rows[0] is not { Point: "Nose", Kind: "Vertical" } ||
                model.Groups[0].Rows.Count != upper.Points.Count || model.Groups[1].Rows.Count != lower.Points.Count - 1 ||
                anchorRow.Type != "Anchor" || anchorRow.Kind is null || partner.Type != "Anchor" || partner.Kind is null)
                throw new InvalidOperationException($"control net model wrong: {model.Heading} | {anchorRow} | {partner}");
            // Rendered: the heading, the note and the anchor's Kind cell are drawn in the window.
            var texts = host.Points.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.Text).ToList();
            if (!texts.Contains(model.Heading) || !texts.Contains(PointsView.PairedNote) || !texts.Contains(anchorRow.Kind) ||
                !texts.Contains("Upper surface") || !texts.Contains("Lower surface"))
                throw new InvalidOperationException($"control net not rendered (kind '{anchorRow.Kind}'): " + string.Join(" | ", texts));
        });

        Section("PointsPane_RowClick_SelectsPointInCanvas", (controller, host, window) =>
        {
            var button = Need<Button>(host.Points, "PointButton_upper_cv-5");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // settle-only: a row click selects the point on the UI thread
            Settle(window);
            var upper = controller.SectionCurve(SurfaceSide.Upper)!;
            int index = upper.Points.Single(point => point.Id == "cv-5").Index;
            string item = Text(StatusStripTests.Strip(host), "SelectionItemText");
            if (controller.Selection is not Selection.Points { Items: [{ Curve: "upper", VertexId: "cv-5" }] } ||
                item != $"Upper · pt {index + 1} of {upper.Points.Count} ⇄ lower")
                throw new InvalidOperationException($"row click selected {controller.Selection}; strip item '{item}'");
            if (!Need<Border>(host.Points, "PointRow_upper_cv-5").Classes.Contains("on"))
                throw new InvalidOperationException("the clicked row is not marked selected");
        });

        Section("PointsPane_CanvasSelection_RowSelected", (controller, host, window) =>
        {
            // The canvas selects through the controller (it has no events of its own, §5.2); the pane follows.
            var lower = controller.SectionCurve(SurfaceSide.Lower)!.Points.Single(point => point.Id == "cv-5");
            controller.Select(new Selection.Points([new PointRef("lower", lower.Id, controller.Section!.Draft.Profile)]));
            Settle(window);
            var row = Need<Border>(host.Points, "PointRow_lower_cv-5");
            var partnerId = controller.SectionCurve(SurfaceSide.Upper)!.Points[lower.Index].Id;
            var partner = Need<Border>(host.Points, "PointRow_upper_" + partnerId);
            string content = Need<Button>(host.Points, "PointButton_lower_cv-5").Content as string ?? "";
            if (!row.Classes.Contains("on") || !partner.Classes.Contains("pair") || !content.StartsWith('⇄'))
                throw new InvalidOperationException($"row on {row.Classes.Contains("on")}, partner {partner.Classes.Contains("pair")}, '{content}'");
            if (!row.IsEffectivelyVisible || !(row.Bounds.Height >= 23.5))
                throw new InvalidOperationException($"selected row not drawn at 24 px: {row.Bounds.Height}");
        });

        Section("PointsPane_TypedX_OneStep", (controller, host, window) =>
        {
            int steps = controller.Section!.Draft.StepCount;
            var (typed, expected) = Between(controller, "cv-5");
            var box = Need<TextBox>(host.Points, "PointX_upper_cv-5");
            box.Text = typed;
            Key(box, Avalonia.Input.Key.Enter);
            Pump(host.Points.Pending);
            Settle(window);
            var upper = controller.SectionCurve(SurfaceSide.Upper)!.Points.Single(point => point.Id == "cv-5");
            var lower = controller.SectionCurve(SurfaceSide.Lower)!.Points[upper.Index];
            if (controller.Section!.Draft.StepCount != steps + 1 || upper.SpanMeters != expected || lower.SpanMeters != expected)
                throw new InvalidOperationException($"steps {steps} → {controller.Section.Draft.StepCount}; x {upper.SpanMeters} / lower {lower.SpanMeters}");
        });

        Section("PointsPane_InvalidValue_FieldErrorNoStep", (controller, host, window) =>
        {
            var before = controller.Section!.Draft;
            var box = Need<TextBox>(host.Points, "PointX_upper_cv-5");
            box.Text = "abc";
            Key(box, Avalonia.Input.Key.Enter);
            Pump(host.Points.Pending);
            Settle(window);
            var error = Need<TextBlock>(host.Points, "PointError_upper_cv-5");
            if (controller.Section!.Draft.StepCount != before.StepCount || !error.IsEffectivelyVisible ||
                error.Text != PropertyCopy.NotANumber("x") || !Need<Border>(host.Points, "PointRow_upper_cv-5").Classes.Contains("error"))
                throw new InvalidOperationException($"invalid x: steps {controller.Section.Draft.StepCount}, error '{error.Text}' visible {error.IsEffectivelyVisible}");
            var y = Need<TextBox>(host.Points, "PointY_upper_cv-5");
            y.Text = "5 mm";
            Key(y, Avalonia.Input.Key.Enter);
            Pump(host.Points.Pending);
            Settle(window);
            error = Need<TextBlock>(host.Points, "PointError_upper_cv-5");
            if (controller.Section!.Draft.StepCount != before.StepCount || error.Text != SectionPoints.YRefusesMm ||
                !controller.Section.Draft.Bytes.AsSpan().SequenceEqual(before.Bytes))
                throw new InvalidOperationException($"y in mm made a step or no reason: '{error.Text}'");
        });

        Section("StatusStrip_ShowAction_FramesBlockingPoint", (controller, host, window) =>
        {
            (PointRef? Point, (double, double)? Range)? shown = null;
            host.SectionShowRequested += (point, range) => shown = (point, range);
            var point = controller.SectionCurve(SurfaceSide.Upper)!.Points.Single(item => item.Id == "cv-3");
            Pump(host.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, "cv-3", point.SpanMeters, -0.3)));
            WaitAssessed(controller, window);
            controller.Select(new Selection.Foil());
            Settle(window);
            var action = Need<Button>(StatusStripTests.Strip(host), "StatusTryAgainButton");
            if (host.StatusStrip.Text != Copy123 || !action.IsEffectivelyVisible || action.Content as string != "Show")
                throw new InvalidOperationException($"crossing strip '{host.StatusStrip.Text}', action '{action.Content}' visible {action.IsEffectivelyVisible}");
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // settle-only: Show selects and frames the point on the UI thread
            Settle(window);
            if (controller.Selection is not Selection.Points { Items: [{ Curve: "upper", VertexId: "cv-3" }] } ||
                shown is not { Point.VertexId: "cv-3", Range: not null })
                throw new InvalidOperationException($"Show selected {controller.Selection}; frame request {shown}");
        });

        Section("StatusStrip_SectionInsertReport_CountAndDeviation", (controller, host, window) =>
        {
            SelectUpper(controller, "cv-3");
            Settle(window);
            int before = controller.SectionCurve(SurfaceSide.Upper)!.Points.Count;
            Pump(host.RunCommand("section.insert-point"));
            WaitAssessed(controller, window);
            var upper = controller.SectionCurve(SurfaceSide.Upper)!;
            var lower = controller.SectionCurve(SurfaceSide.Lower)!;
            string strip = host.StatusStrip.Text;
            var report = controller.Section!.LastReport!;
            string counts = $"({before} → {upper.Points.Count} points each)";
            if (upper.Points.Count != before + 1 || lower.Points.Count != upper.Points.Count || !strip.Contains(counts, StringComparison.Ordinal) ||
                !(report.MaxChange <= 5e-5) || !strip.EndsWith("Largest change 0.00 % chord.", StringComparison.Ordinal) ||
                !strip.StartsWith("Inserted a point at ", StringComparison.Ordinal))
                throw new InvalidOperationException($"insert report '{strip}' (max change {report.MaxChange:R}, {before} → {upper.Points.Count})");
        });

    }

    /// <summary>Properties' section rows (§11.4), run from the properties-view suite so the window checks split across two.</summary>
    public static void RunProperties()
    {
        // The operator's blank Properties (2026-10-04): the left side bar hidden and shown again (its toggle, or the Review
        // workspace and back) must put the one bound Properties pane back on screen. A detached pane still reports itself
        // visible and still renders its model, so the check reads the visual root and the on-screen panes, not IsVisible.
        foreach (var (route, hideAndShow) in new (string, Action<ShellHost>)[]
                 {
                     ("Toggle", host => { host.ToggleLeftSidebar(); host.ToggleLeftSidebar(); }),
                     ("ReviewWorkspace", host => { host.ApplyWorkspace(WorkspaceId.Review); host.ApplyWorkspace(WorkspaceId.Planform); })
                 })
            Pane("Properties_LeftSidebarHiddenAndShown_PaneOnScreen_" + route, (controller, host, window) =>
            {
                hideAndShow(host);
                Settle(window);
                var point = controller.Planform!.Leading.Points[2];
                controller.Select(new Selection.Points([Ref(point)]));
                Settle(window);
                var onScreen = window.GetVisualDescendants().OfType<PropertiesPane>().ToList();
                string title = $"Leading edge · point {point.Index + 1} of {controller.Planform.Leading.Points.Count}";
                bool titleShown = onScreen.SelectMany(pane => pane.GetVisualDescendants().OfType<TextBlock>())
                    .Any(text => text.Text == title && text.IsEffectivelyVisible);
                if (host.Properties.GetVisualRoot() is null || onScreen.Count != 1 || !ReferenceEquals(onScreen[0], host.Properties) || !titleShown)
                    throw new InvalidOperationException($"bound pane attached {host.Properties.GetVisualRoot() is not null}; panes on screen {onScreen.Count}; " +
                                                        $"'{title}' shown {titleShown}");
            });

        // The class, on the right side bar: Precision shows the Points pane, Planform removes its dock, Precision shows it again.
        Pane("Points_RightSidebarHiddenAndShown_PaneOnScreen", (controller, host, window) =>
        {
            foreach (var workspace in new[] { WorkspaceId.Precision, WorkspaceId.Planform, WorkspaceId.Precision })
            {
                host.ApplyWorkspace(workspace);
                Settle(window);
            }
            var onScreen = window.GetVisualDescendants().OfType<PointsPane>().ToList();
            if (host.Points.GetVisualRoot() is null || onScreen.Count != 1 || !ReferenceEquals(onScreen[0], host.Points))
                throw new InvalidOperationException($"bound Points pane attached {host.Points.GetVisualRoot() is not null}; Points panes on screen {onScreen.Count}");
        });

        // A render that throws (here: a status subscriber, reached through an estimate becoming unavailable) shows its
        // reason in the pane, never a blank pane, and its telemetry carries the exception's message, not only its type.
        Pane("Properties_RenderFailure_ShowsVisibleReason", (controller, host, window) =>
        {
            const string why = "render-failure probe";
            ShellEvents.Clear();
            host.Properties.Reported += _ => throw new InvalidOperationException(why);
            host.Properties.Bind(controller, controller.Estimates! with { AreaSquareMeters = double.NaN });
            Settle(window);
            var error = Need<TextBlock>(host.Properties, "ErrorText");
            var failure = ShellEvents.Read().LastOrDefault(item => item is { Name: "shell.pane.render", Outcome: "error" });
            if (!error.IsEffectivelyVisible || !(error.Bounds.Height > 0) || error.Text?.StartsWith("Properties couldn't be shown.", StringComparison.Ordinal) != true ||
                failure is not { ExceptionType: nameof(InvalidOperationException) } || failure.ExceptionMessage != why)
                throw new InvalidOperationException($"failure text visible {error.IsEffectivelyVisible} height {error.Bounds.Height} '{error.Text}'; event {failure}");
        });

        Section("Properties_SectionPoint_TypeXYRowsInPercentChord", (controller, host, window) =>
        {
            var point = SelectUpper(controller, "cv-3");
            Settle(window);
            var model = host.Properties.ShownModel ?? throw new InvalidOperationException("no Properties model");
            var rows = model.Groups.Single(group => group.Id == "pos").Rows;
            var upper = controller.SectionCurve(SurfaceSide.Upper)!;
            if (rows[0] is not { Label: "Type · both surfaces", Kind: RowKind.Choice } ||
                rows[1] is not { Label: "x · both surfaces", Unit: "% c", Kind: RowKind.Input } || rows[1].Value != Quantity.Typed(point.SpanMeters * 100) ||
                rows[2] is not { Label: "y", Unit: "% c", Kind: RowKind.Input } || rows[2].Value != Quantity.Typed(point.Ordinate * 100) ||
                model.Identity?.Title != $"Upper surface · point {point.Index + 1} of {upper.Points.Count}" ||
                model.Identity.Crumb != PropertiesView.PairLine("lower", point.Index + 1))
                throw new InvalidOperationException("section point rows: " + string.Join(" | ", rows.Select(row => $"{row.Label}={row.Value} {row.Unit}")) + $" · {model.Identity?.Title} · {model.Identity?.Crumb}");
            var labels = host.Properties.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.Text).ToList();
            if (!labels.Contains("x · both surfaces") || !labels.Contains("Type · both surfaces") || !labels.Contains("% c") ||
                !labels.Contains(PropertiesView.PairLine("lower", point.Index + 1)))
                throw new InvalidOperationException("section rows not rendered: " + string.Join(" | ", labels.Take(20)));
        });

        Pane("Properties_StationGroup_EndsWithEditSectionLink", (controller, host, window) =>
        {
            controller.Select(new Selection.Station(0, controller.CurrentProjection!.Assignments[0].Eta));
            Settle(window);
            var station = host.Properties.ShownModel!.Groups.Single(group => group.Id == "stn");
            if (station.Rows[^1] is not { Kind: RowKind.Action, Value: PropertiesView.EditSection })
                throw new InvalidOperationException("the Station group does not end with Edit section…");
            var link = Need<HyperlinkButton>(host.Properties, "Link_s_edit");
            if (!link.IsEffectivelyVisible || link.Content as string != PropertiesView.EditSection)
                throw new InvalidOperationException("the Edit section… link is not drawn");
            link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // settle-only: waits in a bounded loop on the result; the assertion re-reads it
            var start = DateTime.UtcNow;
            while (controller.Section is null && DateTime.UtcNow - start < TimeSpan.FromSeconds(8)) Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            if (controller.Section is not { Origin: EntryOrigin.Properties, Draft.Assignment: 0 })
                throw new InvalidOperationException("the link did not open the section editor from Properties");
        });

        Section("Properties_SectionGroup_OwnTcAndPerStationTcConsequence", (controller, host, window) =>
        {
            SelectUpper(controller, "cv-3");
            Settle(window);
            var mode = controller.Section!;
            var facts = Sections.Facts(mode.Draft.Bytes, mode.Draft.Assignment);
            var groups = host.Properties.ShownModel!.Groups;
            var section = groups.Single(group => group.Id == "sec");
            var ownRow = section.Rows.Single(row => row.Key == "sec:own");
            string own = $"{Quantity.Typed(facts.OwnThickness * 100)} % at {Quantity.Typed(facts.OwnThicknessX * 100)}";
            // The edited station's row is the thickness field (§11.4.1); each other station that uses the section has a fact row.
            var stations = section.Rows.Where(row => row.Label is "Thickness at Root" or "t/c at Tip").ToList();
            if (ownRow is not { Label: "Own t/c" } || ownRow.Value != own || stations is not [{ Kind: RowKind.Input, Unit: "% c" }, { Kind: RowKind.Fact, Unit: "%" }] || section.Notes[0].Text != PropertiesView.ThicknessNote ||
                !groups.Single(group => group.Id == "sec-le").Rows.Any(row => row is { Key: "sec:intent", Value: "channel" }))
                throw new InvalidOperationException("Section group: " + string.Join(" | ", section.Rows.Select(row => $"{row.Label}={row.Value}")));
            string rootBefore = stations[0].Value;
            // The consequence (R-3): a thicker section does not thicken the foil under "From the Thickness curve".
            var point = controller.SectionCurve(SurfaceSide.Upper)!.Points.Single(item => item.Id == "cv-3");
            Pump(host.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, "cv-3", point.SpanMeters, point.Ordinate + 0.01)));
            Settle(window);
            section = host.Properties.ShownModel!.Groups.Single(group => group.Id == "sec");
            ownRow = section.Rows.Single(row => row.Key == "sec:own");
            if (ownRow.Value == own || section.Rows.Single(row => row.Label == "Thickness at Root").Value != rootBefore)
                throw new InvalidOperationException($"own t/c {ownRow.Value} (was {own}); station t/c moved");
            var texts = host.Properties.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.Text).ToList();
            if (!texts.Contains("Own t/c") || !texts.Contains(PropertiesView.ThicknessNote))
                throw new InvalidOperationException("Section group not rendered");
        });
        Capture();
        RunSectionThickness();
        RunCamberLine();
    }

    // ---------------- station thickness (m12c §11.4.1; Rulings 390, 394, 395) ----------------

    private static TextBox ThicknessField(ShellHost host) => Need<TextBox>(host.Properties, "Input_sec_thickness");

    private static void TypeThickness(WorkbenchController controller, ShellHost host, Window window, string text)
    {
        var box = ThicknessField(host);
        box.Focus();
        box.Text = text;
        Key(box, Avalonia.Input.Key.Enter);
        Pump(host.Properties.Pending);
        WaitAssessed(controller, window);
    }

    private static void ClickThickness(WorkbenchController controller, ShellHost host, Window window, string name)
    {
        Need<Button>(host.Properties, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump(host.Properties.Pending);
        WaitAssessed(controller, window);
    }

    private static void ThicknessUnit(ShellHost host, Window window, string name)
    {
        Need<ToggleButton>(host.Properties, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
    }

    private static SectionFacts EditedFacts(WorkbenchController controller) =>
        Sections.Facts(controller.Section!.Draft.Bytes, controller.Section.Draft.Assignment);

    private static string ThicknessMessage(ShellHost host) =>
        host.Properties.GetVisualDescendants().OfType<TextBlock>().First(text => text.Name == "Message_sec_thickness").Text ?? "";

    private static void ExpectNoRefusal(ShellHost host)
    {
        if (!ThicknessMessage(host).StartsWith("Between stations the thickness changed by ", StringComparison.Ordinal)) throw new InvalidOperationException(ThicknessMessage(host));
    }

    private static void ExpectText(string expected, string actual)
    {
        if (expected != actual) throw new InvalidOperationException($"expected '{expected}'; was '{actual}'");
    }

    private static void ExpectRatio(double expected, WorkbenchController controller)
    {
        double actual = EditedFacts(controller).StationThicknessRatio;
        if (!(Math.Abs(actual - expected) <= 1e-9)) throw new InvalidOperationException($"t/c {actual:R}, expected {expected:R}");
    }

    /// <summary>The section mode with the thickness field at This station: the edits that hold every other station.</summary>
    private static void OneStation(string name, Action<WorkbenchController, ShellHost, Window> body) => Section(name, (controller, host, window) =>
    {
        ThicknessUnit(host, window, "ThicknessScopeThis");
        body(controller, host, window);
    });

    private static void RunSectionThickness()
    {
        OneStation("SectionThickness_Millimetres_AreRatioTimesChord", (controller, host, window) =>
        {
            var facts = EditedFacts(controller);
            ThicknessUnit(host, window, "ThicknessUnitMillimetres");
            ExpectText(Quantity.Typed(facts.StationThicknessRatio * facts.StationChordMeters * 1000), ThicknessField(host).Text ?? "");
            TypeThickness(controller, host, window, "20");
            ExpectRatio(0.020 / facts.StationChordMeters, controller);
            ExpectText("20.00", ThicknessField(host).Text is "20" ? "20.00" : ThicknessField(host).Text ?? "");
        });
        OneStation("SectionThickness_TypedUnit_WinsOverTheSwitch", (controller, host, window) =>
        {
            double chord = EditedFacts(controller).StationChordMeters;
            TypeThickness(controller, host, window, "15 mm");
            ExpectRatio(0.015 / chord, controller);
            ExpectNoRefusal(host);
            if (Need<ToggleButton>(host.Properties, "ThicknessUnitPercent").IsChecked != true) throw new InvalidOperationException("the switch moved");
            ThicknessUnit(host, window, "ThicknessUnitMillimetres");
            TypeThickness(controller, host, window, "13 %");
            ExpectRatio(0.13, controller);
            if (Need<ToggleButton>(host.Properties, "ThicknessUnitMillimetres").IsChecked != true) throw new InvalidOperationException("the switch moved back");
            TypeThickness(controller, host, window, "0.9 mm");
            ExpectRatio(0.0009 / chord, controller);
            ExpectNoRefusal(host);
            TypeThickness(controller, host, window, "0.9 %");
            ExpectRatio(0.009, controller);
            ExpectText(PropertyCopy.FractionHint("0.90"), Avalonia.Automation.AutomationProperties.GetHelpText(ThicknessField(host)) is { } help &&
                help.Contains(PropertyCopy.FractionHint("0.90"), StringComparison.Ordinal) ? PropertyCopy.FractionHint("0.90") : "no COPY-169");
        });
        OneStation("SectionThickness_LeadingSign_IsAChangeNeverATarget", (controller, host, window) =>
        {
            double chord = EditedFacts(controller).StationChordMeters, now = EditedFacts(controller).StationThicknessRatio;
            foreach (var (typed, change) in new[] { ("+2 mm", 0.002 / chord), ("−0.3", -0.003), ("-0.3", -0.003), (" -2 + 0.5", -0.015), ("+1 %", 0.01), ("- 1 mm", -0.001 / chord) })
            {
                TypeThickness(controller, host, window, typed);
                ExpectRatio(now += change, controller);
            }
            int steps = controller.Section!.Draft.StepCount;
            foreach (string nothing in new[] { "+0", "-0 mm" }) TypeThickness(controller, host, window, nothing);
            if (controller.Section.Draft.StepCount != steps) throw new InvalidOperationException("a change of zero made a step");
            foreach (string refused in new[] { "2 - 5", "-50", "−90 %" })
            {
                TypeThickness(controller, host, window, refused);
                ExpectText(PropertyCopy.ThicknessClamp, ThicknessMessage(host));
            }
            ExpectRatio(now, controller);
            // The rule is this field's alone: a leading minus in y stays a value.
            SelectUpper(controller, "cv-6");
            Settle(window);
            var y = Need<TextBox>(host.Properties, "PointAftInput");
            y.Focus();
            y.Text = "-0.1";
            Key(y, Avalonia.Input.Key.Enter);
            Pump(host.Properties.Pending);
            WaitAssessed(controller, window);
            double ordinate = controller.SectionCurve(SurfaceSide.Upper)!.Points.Single(item => item.Id == "cv-6").Ordinate;
            if (!(Math.Abs(ordinate + 0.001) <= 1e-12)) throw new InvalidOperationException($"y {ordinate:R}");
        });
        OneStation("SectionThickness_EntryGrammar_IsThatOfX", (controller, host, window) =>
        {
            TypeThickness(controller, host, window, "12 + 0.5");
            ExpectRatio(0.125, controller);
            TypeThickness(controller, host, window, "(10 + 4) × 1 mm");
            ExpectRatio(0.014 / EditedFacts(controller).StationChordMeters, controller);
            TypeThickness(controller, host, window, "thick");
            ExpectText(PropertyCopy.NotANumber("Thickness at Root"), ThicknessMessage(host));
        });
        OneStation("SectionThickness_FactLine_NamesTheOtherUnitAndTheChord", (controller, host, window) =>
        {
            var facts = EditedFacts(controller);
            string chord = Quantity.TypedLength(facts.StationChordMeters);
            string Fact() => host.Properties.GetVisualDescendants().OfType<TextBlock>()
                .First(text => text.Name == "Description_sec_thickness" && text.IsEffectivelyVisible).Text ?? "";
            ExpectText($"= {Quantity.TypedLength(facts.StationThicknessRatio * facts.StationChordMeters)} mm at {chord} mm chord", Fact());
            ThicknessUnit(host, window, "ThicknessUnitMillimetres");
            ExpectText($"= {Quantity.Typed(facts.StationThicknessRatio * 100)} % of Root's chord ({chord} mm)", Fact());
        });
        OneStation("SectionThickness_UnitSwitch_ConvertsAndMakesNoStep", (controller, host, window) =>
        {
            var before = controller.Section!.Draft;
            string percent = ThicknessField(host).Text ?? "";
            ThicknessUnit(host, window, "ThicknessUnitMillimetres");
            if (ThicknessField(host).Text == percent) throw new InvalidOperationException("the value did not convert");
            // Return on the unchanged, rounded value makes no step either.
            Key(ThicknessField(host), Avalonia.Input.Key.Enter);
            Pump(host.Properties.Pending);
            ThicknessUnit(host, window, "ThicknessUnitPercent");
            ExpectText(percent, ThicknessField(host).Text ?? "");
            var after = controller.Section.Draft;
            if (after.Generation != before.Generation || after.StepCount != before.StepCount) throw new InvalidOperationException("the switch made a step");
        });
        OneStation("SectionThickness_UnitSwitch_KeepsItsChoiceUntilTheAppCloses", (controller, host, window) =>
        {
            if (Need<ToggleButton>(host.Properties, "ThicknessUnitPercent").IsChecked != true) throw new InvalidOperationException("a new app does not start at % chord");
            ThicknessUnit(host, window, "ThicknessUnitMillimetres");
            controller.CancelSection();
            Settle(window);
            Pump(controller.EnterSectionAsync(1, EntryOrigin.Properties));
            WaitAssessed(controller, window);
            if (Need<ToggleButton>(host.Properties, "ThicknessUnitMillimetres").IsChecked != true) throw new InvalidOperationException("the choice was lost at the second open");
            if (Need<ToggleButton>(host.Properties, "ThicknessUnitPercent").IsChecked != false) throw new InvalidOperationException("both units are chosen");
        });
        OneStation("SectionThickness_StepRows_NameTheStepInTheUnitOfTheSwitch", (controller, host, window) =>
        {
            var menu = NativeMenuBuilder.BuildMenu(window, id => _ = host.RunCommand(id));
            string[] Rows() => menu.Items.OfType<NativeMenuItem>().Single(item => Equals(item.Header, "Section")).Menu!.Items.OfType<NativeMenuItem>()
                .Select(item => item.Header ?? "").Where(title => title.StartsWith("Thi", StringComparison.Ordinal)).ToArray();
            string[] Palette() => host.PaletteMatches.Select(entry => entry.Title).Where(title => title.StartsWith("Thicken", StringComparison.Ordinal) ||
                title.StartsWith("Thin ", StringComparison.Ordinal)).ToArray();
            void Names(string step)
            {
                string expected = $"Thicken by {step}|Thin by {step}";
                ExpectText(expected, string.Join("|", Rows()));
                ExpectText(expected, string.Join("|", Palette()));
                ExpectText(expected, string.Join("|", new[] { "ThicknessThicken", "ThicknessThin" }.Select(name => ToolTip.GetTip(Need<Button>(host.Properties, name)) as string)));
            }
            Names("0.5 % chord");
            double ratio = EditedFacts(controller).StationThicknessRatio, chord = EditedFacts(controller).StationChordMeters;
            Pump(host.RunCommand("section.thicken"));
            WaitAssessed(controller, window);
            ExpectRatio(ratio + 0.005, controller);
            ThicknessUnit(host, window, "ThicknessUnitMillimetres");
            Names("0.5 mm");
            Pump(host.RunCommand("section.thin"));
            WaitAssessed(controller, window);
            ExpectRatio(ratio + 0.005 - 0.0005 / chord, controller);
            controller.CancelSection();
            Settle(window);
            ExpectText(ShellHost.NotInSection, host.ShellCommandReason("section.thicken") ?? "");
        });
        Section("SectionThickness_AllStations_FieldButtonsAndRowsFollowTheChoice", (controller, host, window) =>
        {
            double[] Ratios() => Enumerable.Range(0, 2).Select(index => Sections.Facts(controller.Section!.Draft.Bytes, index).StationThicknessRatio).ToArray();
            void Expect(double root, double tip)
            {
                double[] now = Ratios();
                if (!(Math.Abs(now[0] - root) <= 1e-9) || !(Math.Abs(now[1] - tip) <= 1e-9)) throw new InvalidOperationException($"root {now[0]:R}, tip {now[1]:R}; expected {root:R}, {tip:R}");
            }
            var (one, all) = (Need<ToggleButton>(host.Properties, "ThicknessScopeThis"), Need<ToggleButton>(host.Properties, "ThicknessScopeAll"));
            ExpectText("This station|All stations", $"{one.Content}|{all.Content}");
            if (all.IsChecked != true || one.IsChecked != false || !(all.TranslatePoint(default, window)!.Value.X < one.TranslatePoint(default, window)!.Value.X)) throw new InvalidOperationException("the start is not All stations, first");
            ExpectText("Thicken all stations by 0.5 % chord", host.PaletteMatches.Single(entry => entry.Id == "section.thicken").Title);
            ThicknessUnit(host, window, "ThicknessScopeThis");
            TypeThickness(controller, host, window, "13");
            Expect(0.13, 0.12);
            ThicknessUnit(host, window, "ThicknessScopeAll");
            var draft = controller.Section!.Draft;
            TypeThickness(controller, host, window, "14");
            Expect(0.14, 0.13);
            if (controller.Section.Draft.StepCount != draft.StepCount + 1) throw new InvalidOperationException("not one step");
            ExpectText("", ThicknessMessage(host));   // the strip says it; the field keeps its two lines
            if (!host.StatusStrip.Text.EndsWith("Max t/c 14.0 %. The t/c of all 2 stations changed by +1.00 % of chord.", StringComparison.Ordinal)) throw new InvalidOperationException(host.StatusStrip.Text);
            ExpectText("Thicken all stations by 0.5 % chord", ToolTip.GetTip(Need<Button>(host.Properties, "ThicknessThicken")) as string ?? "");
            ThicknessUnit(host, window, "ThicknessUnitMillimetres");
            ExpectText("Thin all stations by 0.5 mm at Root", ToolTip.GetTip(Need<Button>(host.Properties, "ThicknessThin")) as string ?? "");
            ExpectText("Thin all stations by 0.5 mm at Root", host.PaletteMatches.Single(entry => entry.Id == "section.thin").Title);
            string fact = host.Properties.GetVisualDescendants().OfType<TextBlock>().First(text => text.Name == "Description_sec_thickness").Text ?? "";
            if (!fact.EndsWith(" · every station's t/c changes by the same amount", StringComparison.Ordinal)) throw new InvalidOperationException(fact);
            double step = 0.0005 / EditedFacts(controller).StationChordMeters;
            Pump(host.RunCommand("section.thin"));
            WaitAssessed(controller, window);
            Expect(0.14 - step, 0.13 - step);
            ClickThickness(controller, host, window, "ThicknessThicken");
            Expect(0.14, 0.13);
            for (int undo = 0; undo < 3; undo++) Pump(controller.UndoSectionStepAsync());
            if (!controller.Section.Draft.Bytes.AsSpan().SequenceEqual(draft.Bytes)) throw new InvalidOperationException("Undo did not restore the source");
        });
        OneStation("SectionThickness_AllStations_NotPossible_SaysWhyOffersThisStationAndKeepsTheChoice", (controller, host, window) =>
        {
            TypeThickness(controller, host, window, "20");
            ThicknessUnit(host, window, "ThicknessScopeAll");
            var draft = controller.Section!.Draft;
            TypeThickness(controller, host, window, "7");
            const string why = "Root can't be set to 7.00 % with all stations: Tip would go below 0 % or above 100 %. Nothing changed. Choose This station to change Root alone.";
            ExpectText(why, ThicknessMessage(host));
            if (Need<ToggleButton>(host.Properties, "ThicknessScopeAll").IsChecked != true || !controller.SectionThicknessAllStations) throw new InvalidOperationException("the choice changed in silence");
            if (controller.Section.Draft.Generation != draft.Generation || controller.Section.Draft.StepCount != draft.StepCount) throw new InvalidOperationException("a refused step changed the draft");
            ThicknessUnit(host, window, "ThicknessScopeThis");
            TypeThickness(controller, host, window, "7");
            ExpectRatio(0.07, controller);
            // The choice holds at the next open, as the unit does.
            controller.CancelSection();
            Settle(window);
            Pump(controller.EnterSectionAsync(1, EntryOrigin.Properties));
            WaitAssessed(controller, window);
            if (Need<ToggleButton>(host.Properties, "ThicknessScopeThis").IsChecked != true) throw new InvalidOperationException("the choice was lost at the second open");
        });
        OneStation("SectionThickness_TwoFastPresses_AreTwoSteps", (controller, host, window) =>
        {
            double ratio = EditedFacts(controller).StationThicknessRatio;
            int steps = controller.Section!.Draft.StepCount;
            var thicken = Need<Button>(host.Properties, "ThicknessThicken");
            thicken.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            bool applying = controller.SectionStepPending;
            thicken.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(host.Properties.Pending);
            WaitAssessed(controller, window);
            if (!applying) throw new InvalidOperationException("the first press had landed before the second");
            ExpectRatio(ratio + 0.01, controller);
            if (controller.Section.Draft.StepCount != steps + 2) throw new InvalidOperationException($"{controller.Section.Draft.StepCount - steps} steps");
        });
        OneStation("SectionThickness_AtTheClamp_RefusesAndCommitsNothing", (controller, host, window) =>
        {
            foreach (string typed in new[] { "0", "100", "120 %", "0 mm", "9000 mm" })
            {
                var before = controller.Section!.Draft;
                TypeThickness(controller, host, window, typed);
                ExpectText(PropertyCopy.ThicknessClamp, ThicknessMessage(host));
                var after = controller.Section.Draft;
                if (after.Generation != before.Generation || after.StepCount != before.StepCount || !after.Bytes.AsSpan().SequenceEqual(before.Bytes))
                    throw new InvalidOperationException(typed + " changed the draft");
                if (ThicknessField(host).Text != typed) throw new InvalidOperationException("the typed text was lost");
            }
        });
        OneStation("SectionThickness_ButtonRefusal_ShowsAtTheField", (controller, host, window) =>
        {
            TypeThickness(controller, host, window, "0.4");
            long generation = controller.Section!.Draft.Generation;
            ClickThickness(controller, host, window, "ThicknessThin");
            ExpectText(PropertyCopy.ThicknessClamp, ThicknessMessage(host));
            Pump(host.RunCommand("section.thin"));
            WaitAssessed(controller, window);
            ExpectText(PropertyCopy.ThicknessClamp + " Nothing changed.", host.StatusStrip.Text);
            if (controller.Section.Draft.Generation != generation) throw new InvalidOperationException("a refused press changed the draft");
            ClickThickness(controller, host, window, "ThicknessThicken");
            ExpectNoRefusal(host);
            ExpectRatio(0.009, controller);
        });
        OneStation("SectionThickness_ImperialUnits_StayInMillimetres", (controller, host, window) =>
        {
            controller.AnalysisUnits = CfdWorkbench.Analysis.Units.Imperial;
            Settle(window);
            ExpectText("mm", Need<ToggleButton>(host.Properties, "ThicknessUnitMillimetres").Content as string ?? "");
            ThicknessUnit(host, window, "ThicknessUnitMillimetres");
            ClickThickness(controller, host, window, "ThicknessThicken");
            if (!host.StatusStrip.Text.Contains(" mm)", StringComparison.Ordinal) || host.StatusStrip.Text.Contains(" in", StringComparison.Ordinal) && host.StatusStrip.Text.Contains(" in)", StringComparison.Ordinal))
                throw new InvalidOperationException(host.StatusStrip.Text);
        });
        OneStation("SectionThickness_Receipt_NamesStationValuesSpanAndMaximum", (controller, host, window) =>
        {
            var before = EditedFacts(controller);
            var baseBytes = controller.Section!.Draft.Bytes;
            TypeThickness(controller, host, window, "13");
            double chord = before.StationChordMeters;
            string seen = $"Thickness at Root: 12.00 % → 13.00 % of chord ({Quantity.TypedLength(0.12 * chord)} → {Quantity.TypedLength(0.13 * chord)} mm). Max t/c 13.0 %.";
            const string between = "Between stations the thickness changed by 0.00 to +1.00 %.";
            string head = seen + " " + between + " The Thickness curve changed between 0.00 and ";
            string strip = host.StatusStrip.Text;
            if (!strip.StartsWith(head, StringComparison.Ordinal) || !strip.EndsWith(" mm from the root; the other stations keep their t/c.", StringComparison.Ordinal))
                throw new InvalidOperationException(strip);
            ExpectText(between, ThicknessMessage(host));
            // The strip trims a long report at its end: Max t/c stands before the cut in a window 1,280 px wide (Marine-CAD lens).
            var block = Status(host);
            var drawn = new Avalonia.Media.FormattedText(seen, System.Globalization.CultureInfo.InvariantCulture, Avalonia.Media.FlowDirection.LeftToRight,
                new Avalonia.Media.Typeface(block.FontFamily, block.FontStyle, block.FontWeight), block.FontSize, null);
            if (window.Width != 1280 || !(drawn.Width <= block.Bounds.Width)) throw new InvalidOperationException($"Max t/c ends at {drawn.Width:F0} of {block.Bounds.Width:F0} px");
            Pump(controller.UndoSectionStepAsync());
            if (!controller.Section.Draft.Bytes.AsSpan().SequenceEqual(baseBytes)) throw new InvalidOperationException("one Undo did not restore the source");
        });
        Section("SectionThickness_MoreStations_ReceiptAndFieldGiveTheMeasuredChange", (controller, host, window) =>
        {
            // With two stations the step and the change between the stations read the same; with a station between them they do not.
            void Open(double[] etas, int station)
            {
                if (controller.Section is not null) controller.CancelSection();
                using var session = new AuthoringSession();
                session.Open(CfdWorkbench.Cli.Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), true);
                foreach (double eta in etas) session.AddStation(Guid.NewGuid().ToString("D"), eta, FormattableString.Invariant($"{(decimal)eta * 100} %"), approximate: true);
                Pump(controller.OpenFoilAsync(session.Snapshot().Source, "Stations"));
                Pump(controller.EnterSectionAsync(station, EntryOrigin.Properties));
                WaitAssessed(controller, window);
                ThicknessUnit(host, window, "ThicknessScopeThis");
            }
            Open([0.5], 0);
            ClickThickness(controller, host, window, "ThicknessThicken");
            var change = controller.Section!.Draft.Last!.StationThickness!;
            if (!(change.LowestChange <= -0.001)) throw new InvalidOperationException($"the case does not tell the two apart: {change.LowestChange}");
            const string between = "Between stations the thickness changed by −0.14 to +0.50 %.";
            ExpectText(between, ThicknessMessage(host));
            if (!host.StatusStrip.Text.Contains(" Max t/c 12.5 %. " + between + " ", StringComparison.Ordinal)) throw new InvalidOperationException(host.StatusStrip.Text);
            // A typed target equal to the shown value, spelled another way, is not an edit.
            int steps = controller.Section.Draft.StepCount;
            TypeThickness(controller, host, window, "12.5");
            if (controller.Section.Draft.StepCount != steps) throw new InvalidOperationException("the present value made a step");
            Open([0.5, 0.55], 1);
            ClickThickness(controller, host, window, "ThicknessThicken");
            string refusal = ThicknessMessage(host);
            if (controller.Section.Draft.StepCount != 0 || !refusal.Contains(" alone: with the other stations held, the thickness between the stations would swing by ", StringComparison.Ordinal) ||
                !refusal.EndsWith("Nothing changed. Choose All stations in Properties to change every station by the same amount.", StringComparison.Ordinal)) throw new InvalidOperationException(refusal);
        });
        OneStation("SectionThickness_FromThisSection_ReceiptGivesTheConsequence", (controller, host, window) =>
        {
            Pump(host.RunCommand("section.thickness-source"));
            WaitAssessed(controller, window);
            TypeThickness(controller, host, window, "15");
            const string consequence = "Station t/c now comes from the Thickness curve, no longer from this section. Moving this section's points no longer changes it.";
            if (!host.StatusStrip.Text.EndsWith("the other stations keep their t/c. " + consequence, StringComparison.Ordinal)) throw new InvalidOperationException(host.StatusStrip.Text);
            if (controller.Section!.Draft.Intent != ThicknessIntent.KeepCurrent) throw new InvalidOperationException("the choice did not change");
        });
        OneStation("SectionThickness_DetourThroughSource_ReceiptNamesTheDroppedTarget", (controller, host, window) =>
        {
            TypeThickness(controller, host, window, "15");
            Pump(host.RunCommand("section.thickness-source"));
            WaitAssessed(controller, window);
            Pump(host.RunCommand("section.thickness-channel"));
            WaitAssessed(controller, window);
            const string back = "Station t/c now comes from the Thickness curve. The curve is as it was when this edit began";
            ExpectText(back + ", so the 15.00 % set at Root is dropped. Undo steps back to it.", host.StatusStrip.Text);
            Pump(controller.UndoSectionStepAsync());
            Pump(controller.UndoSectionStepAsync());
            ExpectRatio(0.15, controller);
            // With no target to drop (a recovered draft has no earlier steps) the sentence ends at "began."
            Pump(controller.UndoSectionStepAsync());
            Pump(host.RunCommand("section.thickness-source"));
            Pump(host.RunCommand("section.thickness-channel"));
            WaitAssessed(controller, window);
            ExpectText(back + ".", host.StatusStrip.Text);
        });
        OneStation("SectionThickness_Target_EverySurfaceShowsTheSameStationValue", (controller, host, window) =>
        {
            TypeThickness(controller, host, window, "14");
            var canvas = host.ModelView.SectionModeEditor.FindControl<SectionCanvas>("ModeCanvas")!;
            var facts = EditedFacts(controller);
            ExpectText("At Root: 14.00 % t/c", canvas.StationOutlineLabel ?? "");
            var strip = host.ModelView.SectionModeEditor.FindControl<StackPanel>("StationStrip")!;
            string help = Avalonia.Automation.AutomationProperties.GetHelpText((Control)strip.Children[0]) ?? "";
            if (!help.Contains("14", StringComparison.Ordinal)) throw new InvalidOperationException("station strip: " + help);
            var rows = host.Properties.ShownModel!.Groups.SelectMany(group => group.Rows).ToList();
            ExpectText("14.00", rows.Single(row => row.Key == "sec:thickness").Value);
            var radius = rows.Single(row => row.Key == "sec:le-Root");
            if (!radius.Value.Contains(Quantity.Typed(facts.StationUpperLeRadius * 100), StringComparison.Ordinal)) throw new InvalidOperationException("LE row " + radius.Value);
            if (!rows.Single(row => row.Key == "sec:te-gap").Value.Contains(Quantity.Typed(facts.StationTrailingGap * 100), StringComparison.Ordinal)) throw new InvalidOperationException("TE row");
            // The Wing block's Max t/c is the draft's, as the receipt says, and the accepted foil's again after Cancel.
            ExpectText("14.0", Text(host.Properties, "MaxTcText").TrimStart('≈', ' '));
            Pump(controller.UndoSectionStepAsync());
            WaitAssessed(controller, window);
            ExpectText("12.0", Text(host.Properties, "MaxTcText").TrimStart('≈', ' '));
            TypeThickness(controller, host, window, "14");
            controller.CancelSection();
            Settle(window);
            ExpectText("12.0", Text(host.Properties, "MaxTcText").TrimStart('≈', ' '));
        });
        OneStation("SectionThickness_Controls_AreInsideThePane", (controller, host, window) =>
        {
            foreach (string unit in new[] { "ThicknessUnitPercent", "ThicknessUnitMillimetres" })
            foreach (string name in new[] { "ThicknessUnitPercent", "ThicknessUnitMillimetres", "ThicknessScopeThis", "ThicknessScopeAll", "ThicknessThicken", "ThicknessThin" })
            {
                ThicknessUnit(host, window, unit);
                ExpectText("Thicken 0.5|Thin 0.5", string.Join("|", new[] { "ThicknessThicken", "ThicknessThin" }.Select(step => Need<Button>(host.Properties, step).Content as string)));
                var control = Need<Button>(host.Properties, name);
                var right = control.TranslatePoint(new Point(control.Bounds.Width, 0), host.Properties)!.Value.X;
                if (!(control.Bounds.Width > 0) || !(right <= host.Properties.Bounds.Width)) throw new InvalidOperationException($"{name} ends at {right:F0} of {host.Properties.Bounds.Width:F0}");
            }
        });
        OneStation("SectionView_StationOutline_FollowsTheTarget", (controller, host, window) =>
        {
            var canvas = host.ModelView.SectionModeEditor.FindControl<SectionCanvas>("ModeCanvas")!;
            TypeThickness(controller, host, window, "15");
            var first = Outline(controller, canvas, window);
            var points = canvas.DrawnCurves.Select(curve => curve.ToArray()).ToArray();
            ClickThickness(controller, host, window, "ThicknessThicken");
            var second = Outline(controller, canvas, window);
            if (!(first[0].Zip(second[0]).Select(pair => Math.Abs(pair.First.Y - pair.Second.Y)).Aggregate(Math.Max) >= 0.5)) throw new InvalidOperationException("Thicken did not move the station outline");
            if (!points.Zip(canvas.DrawnCurves).All(pair => pair.First.SequenceEqual(pair.Second))) throw new InvalidOperationException("the own outline moved");
            ExpectText("At Root: 15.50 % t/c", canvas.StationOutlineLabel ?? "");
        });
        OneStation("SectionView_StationOutline_IsReferenceGeometry", (controller, host, window) =>
        {
            var canvas = host.ModelView.SectionModeEditor.FindControl<SectionCanvas>("ModeCanvas")!;
            TypeThickness(controller, host, window, "15");
            if (Outline(controller, canvas, window).Count != 2) throw new InvalidOperationException("no station outline");
            // From this section: the two t/c agree at 0.01 %, so one outline is drawn.
            Pump(host.RunCommand("section.thickness-source"));
            WaitAssessed(controller, window);
            Redraw(canvas, window);
            if (canvas.DrawnStationOutline.Count != 0 || canvas.StationOutlineLabel is not null) throw new InvalidOperationException("an outline is drawn when the two t/c agree");
        });
    }

    // ---------------- the camber line and Max camber (m12c §11.4.1; Ruling 391) ----------------

    private static SectionCanvas ModeCanvas(ShellHost host) => host.ModelView.SectionModeEditor.FindControl<SectionCanvas>("ModeCanvas")!;

    private static double[] CosineStations(int intervals) =>
        Enumerable.Range(0, intervals + 1).Select(index => (1 - Math.Cos(Math.PI * index / intervals)) / 2).ToArray();

    private static SectionSample CoreSamples(WorkbenchController controller, double[] xs)
    {
        var draft = controller.Section!.Draft;
        return Placement.Sections(draft.Bytes, [FoilSource.Parse(draft.Bytes).Authored().Assignments[draft.Assignment].Eta], xs, CancellationToken.None)[0];
    }

    private static Point[] CamberDrawn(ShellHost host, Window window)
    {
        Redraw(ModeCanvas(host), window);
        return ModeCanvas(host).DrawnCamberLine.ToArray();
    }

    /// <summary>A section from an analytic camber line and a NACA thickness, both along the chord normal, so the mean of the surfaces is that line.</summary>
    internal static byte[] Dat(Func<double, double> camber, double thickness = 0.12)
    {
        static double Half(double x) => 5 * (0.2969 * Math.Sqrt(x) - 0.1260 * x - 0.3516 * x * x + 0.2843 * x * x * x - 0.1036 * x * x * x * x);
        double[] xs = CosineStations(80);
        var text = new System.Text.StringBuilder("Analytic\n");
        foreach (double x in xs.Reverse()) text.AppendLine(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{x:F9} {camber(x) + thickness * Half(x):F9}"));
        foreach (double x in xs.Skip(1)) text.AppendLine(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{x:F9} {camber(x) - thickness * Half(x):F9}"));
        return System.Text.Encoding.UTF8.GetBytes(text.ToString());
    }

    internal static double Naca24(double x) => x < 0.4 ? 0.02 / 0.16 * (0.8 * x - x * x) : 0.02 / 0.36 * (0.2 + 0.8 * x - x * x);

    /// <summary>The uniform-load mean line (a = 1): symmetric about mid-chord, with a flat crest.</summary>
    private static double FlatCrest(double x) => x is <= 0 or >= 1 ? 0 : -0.3 / (4 * Math.PI) * ((1 - x) * Math.Log(1 - x) + x * Math.Log(x));

    private static void ImportSection(WorkbenchController controller, ShellHost host, Window window, Func<double, double> camber)
    {
        int steps = controller.Section!.Draft.StepCount;
        Pump(host.ApplySectionStepAsync(new SectionStep.Import(Dat(camber))));
        WaitAssessed(controller, window);
        if (controller.Section!.Draft.StepCount != steps + 1) throw new InvalidOperationException("import refused: " + host.StatusStrip.Text);
    }

    private static PropertyRow CamberRow(ShellHost host) =>
        host.Properties.ShownModel!.Groups.SelectMany(group => group.Rows).FirstOrDefault(row => row.Key == "sec:camber") ?? throw new InvalidOperationException("no Max camber row");

    private static void RunCamberLine()
    {
        Section("CamberLine_SymmetricSection_IsTheChordLine", (controller, host, window) =>
        {
            var line = CamberDrawn(host, window);
            double chord = ModeCanvas(host).ModelToScreen(0, 0).Y;
            if (line.Length < 100 || line.Any(point => !(Math.Abs(point.Y - chord) <= 0.5))) throw new InvalidOperationException($"{line.Length} points");
            if (ModeCanvas(host).CamberPen is not { Thickness: 1.5 } pen || !ReferenceEquals(pen.Brush, ModeCanvas(host).FoilBrush)) throw new InvalidOperationException("the edited station's camber line is not 1.5 px in the outline's colour");
            if (CoreSamples(controller, CosineStations(200)).Camber.Any(value => !(Math.Abs(value) <= 1e-9))) throw new InvalidOperationException("the fixture is not symmetric");
        });
        Section("CamberLine_SectionView_PointsAreCoreSamplesTransformed", (controller, host, window) =>
        {
            ImportSection(controller, host, window, Naca24);
            double[] xs = CosineStations(200);
            foreach (bool doubled in new[] { false, true })
            {
                ModeCanvas(host).ThicknessDoubled = doubled;
                var line = CamberDrawn(host, window);
                var sample = CoreSamples(controller, xs);
                if (line.Length != xs.Length) throw new InvalidOperationException($"{line.Length} points");
                for (int index = 0; index < xs.Length; index++)
                    if (!(Point.Distance(line[index], ModeCanvas(host).ModelToScreen(xs[index], sample.Camber[index])) <= 1e-6)) throw new InvalidOperationException($"×{(doubled ? 2 : 1)}: point {index}");
            }
            ModeCanvas(host).ThicknessDoubled = false;
        });
        Section("CamberLine_AfterThicknessEdit_HasNotMoved", (controller, host, window) =>
        {
            ImportSection(controller, host, window, Naca24);
            var before = CamberDrawn(host, window);
            TypeThickness(controller, host, window, "16");
            var after = CamberDrawn(host, window);
            if (before.Length < 100 || before.Length != after.Length || before.Zip(after).Any(pair => !(Point.Distance(pair.First, pair.Second) <= 1e-9))) throw new InvalidOperationException("the camber line moved");
        });
        Section("CamberLine_SectionToggle_KeepsTheLastChoice", (controller, host, window) =>
        {
            var toggle = Need<ToggleButton>(host.ModelView.SectionModeEditor, "CamberToggle");
            if (toggle.IsChecked != true || CamberDrawn(host, window).Length == 0) throw new InvalidOperationException("not on at the first open");
            toggle.IsChecked = false;
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            if (CamberDrawn(host, window).Length != 0) throw new InvalidOperationException("off still draws");
            controller.CancelSection();
            Settle(window);
            Pump(controller.EnterSectionAsync(1, EntryOrigin.Properties));
            WaitAssessed(controller, window);
            if (toggle.IsChecked != false || CamberDrawn(host, window).Length != 0) throw new InvalidOperationException("the choice was lost at the second open");
        });
        Section("CamberLine_SectionViewRow_RunsInTheModeAndIsRefusedOutside", (controller, host, window) =>
        {
            var toggle = Need<ToggleButton>(host.ModelView.SectionModeEditor, "CamberToggle");
            ExpectText("Camber line", toggle.Content as string ?? "");
            ExpectText("Camber line in the section view", CommandTable.Rows.Single(row => row.Id == "view.camber-section").Title);
            Pump(host.RunCommand("view.camber-section"));
            Settle(window);
            if (toggle.IsChecked != false || CamberDrawn(host, window).Length != 0) throw new InvalidOperationException("the row did not turn the line off");
            Pump(host.RunCommand("view.camber-section"));
            Settle(window);
            if (toggle.IsChecked != true || CamberDrawn(host, window).Length == 0) throw new InvalidOperationException("the row did not turn the line on");
            controller.CancelSection();
            Settle(window);
            Pump(host.RunCommand("view.camber-section"));
            ExpectText(ShellHost.NotInSection, host.StatusStrip.Text);
            if (toggle.IsChecked != true) throw new InvalidOperationException("a refused row changed the state");
        });
        Section("CamberFact_KnownSection_GivesMaximumAndPosition", (controller, host, window) =>
        {
            // Max camber tells the truth about the curve the project holds. The NACA 4-digit line has a kink of curvature at its crest, which
            // the import's spline rounds, so the crest of the imported line stands at another place than the textbook's: the shown place is
            // held to the imported line, within one fine sample, by a search over the record's own ordinates that shares nothing with the readout.
            (double Value, double At) Read(Func<double, double> camber)
            {
                ImportSection(controller, host, window, camber);
                var text = CamberRow(host).Value.Split(" % at ");
                return (double.Parse(text[0], System.Globalization.CultureInfo.InvariantCulture), double.Parse(text[1], System.Globalization.CultureInfo.InvariantCulture));
            }
            double Crest()
            {
                var draft = controller.Section!.Draft;
                double centre = 0.5, reach = 0.49;
                foreach (double step in new[] { 1e-2, 5e-4, 2e-5 })
                {
                    double best = -1, place = centre;
                    for (double x = Math.Max(0, centre - reach); x <= Math.Min(1, centre + reach); x += step)
                    {
                        double height = Math.Abs(Sections.Probe(draft.Bytes, draft.Assignment, x).Camber);
                        if (double.IsNaN(height)) throw new InvalidOperationException($"NaN camber at {x}");
                        if (height > best) (best, place) = (height, x);
                    }
                    (centre, reach) = (place, 2 * step);
                }
                return centre;
            }
            // One step of the 4,001 cosine stations at x, in % of chord, and the rounding of the shown 0.01.
            static double FineSample(double x) => (Math.PI / 4000 * Math.Sqrt(x * (1 - x)) * 100) + 0.005;
            void RequireCrest(string name, double shown)
            {
                double crestAt = Crest();
                Console.WriteLine($"MEASURED {name}: shown {shown:F2} % c, crest of the imported line {crestAt * 100:F3} % c, one fine sample {FineSample(crestAt):F3} % c");
                if (!(Math.Abs(shown - crestAt * 100) <= FineSample(crestAt))) throw new InvalidOperationException($"{name}: shown {shown:F2}, crest {crestAt * 100:F3}");
            }
            var (value, at) = Read(Naca24);
            RequireCrest("NACA 24xx", at);
            Console.WriteLine($"MEASURED NACA 24xx after import: Max camber {value:F2} % at {at:F2} % c (analytic 2.00 at 40.00); the analytic line is {(0.02 - Naca24(at / 100)) * 1e6:F1} millionths of chord " +
                $"under its crest there; fit residual {controller.Section!.LastReport!.Import!.MaxResidual * 1e6:F1} millionths");
            if (!(Math.Abs(value - 2) <= 0.05) || !(0.02 - Naca24(at / 100) <= controller.Section.LastReport.Import.MaxResidual)) throw new InvalidOperationException(CamberRow(host).Value);
            // c = 0.25 x (1 − x)(0.7 − x): the forward root of 3x² − 3.4x + 0.7.
            double crest = (3.4 - Math.Sqrt(3.4 * 3.4 - 8.4)) / 6, height = 0.25 * crest * (1 - crest) * (0.7 - crest);
            (value, at) = Read(x => 0.25 * x * (1 - x) * (0.7 - x));
            Console.WriteLine($"MEASURED cubic after import: {value:F2} % at {at:F2} % c (analytic {height * 100:F2} at {crest * 100:F2})");
            RequireCrest("cubic", at);
            if (!(Math.Abs(value - height * 100) <= 0.05) || !(Math.Abs(at - crest * 100) <= FineSample(crest))) throw new InvalidOperationException(CamberRow(host).Value);
        });
        Section("CamberFact_PlaceAndValue_EqualThe4001SampleResult", (controller, host, window) =>
        {
            foreach (var (name, camber) in new (string, Func<double, double>)[] { ("NACA 24xx", Naca24), ("flat crest, a = 1", FlatCrest), ("reflexed", x => 0.25 * x * (1 - x) * (0.7 - x)) })
            {
                ImportSection(controller, host, window, camber);
                double[] xs = CosineStations(4000);
                var full = CoreSamples(controller, xs).Camber;
                if (full.Any(double.IsNaN)) throw new InvalidOperationException($"{name}: NaN camber sample");
                int peak = 0;
                for (int index = 1; index < full.Count; index++) if (Math.Abs(full[index]) > Math.Abs(full[peak])) peak = index;
                string expected = $"{Quantity.Typed(full[peak] * 100)} % at {Quantity.Typed(xs[peak] * 100)}";
                Console.WriteLine($"MEASURED {name}: row '{CamberRow(host).Value}', 4001 samples '{expected}'");
                ExpectText(expected, CamberRow(host).Value);
            }
        });
        Section("CamberFact_CoreRefuses_ReadsUnavailable", (controller, host, window) =>
        {
            ImportSection(controller, host, window, Naca24);
            TypeThickness(controller, host, window, "15");
            var (canvas, draft) = (ModeCanvas(host), controller.Section!.Draft);
            Redraw(canvas, window);
            if (canvas.DrawnCamberLine.Count == 0 || canvas.DrawnStationOutline.Count == 0 || !CamberRow(host).Value.Contains(" at ", StringComparison.Ordinal)) throw new InvalidOperationException("nothing to lose");
            if (!ReferenceEquals(StationSamples.Of(draft.Bytes, draft.Assignment), StationSamples.Of(draft.Bytes, draft.Assignment))) throw new InvalidOperationException("one source is sampled twice");
            // Core refuses: no shape. The draft's own bytes always pass Core, so that answer is put in the place of theirs.
            if (StationSamples.Of("not a foil"u8.ToArray(), 0) is not null) throw new InvalidOperationException("a refusal gave a shape");
            StationSamples.Shapes.GetOrCreateValue(draft.Bytes)[draft.Assignment] = null;
            ThicknessUnit(host, window, "ThicknessUnitMillimetres");
            Redraw(canvas, window);
            ExpectText("Unavailable", CamberRow(host).Value);
            if (canvas.DrawnCamberLine.Count != 0 || canvas.DrawnStationOutline.Count != 0) throw new InvalidOperationException($"drawn: {canvas.DrawnCamberLine.Count}, {canvas.DrawnStationOutline.Count}");
        });
        Section("CamberFact_ZeroAndSign_ReadAsTheProbe", (controller, host, window) =>
        {
            ExpectText("0.00 %", CamberRow(host).Value);
            const string help = "Measured on the curve this app holds, halfway between the surfaces. An imported section is a fit, so the place can differ from its nominal value.";
            ExpectText(help, ToolTip.GetTip(host.Properties.GetVisualDescendants().OfType<Border>().First(border => border.Name == "Row_sec_camber" && border.IsEffectivelyVisible)) as string ?? "");
            ImportSection(controller, host, window, x => -Naca24(x));
            if (!CamberRow(host).Value.StartsWith(Quantity.Minus + "2.0", StringComparison.Ordinal)) throw new InvalidOperationException(CamberRow(host).Value);
            // The row was first drawn at 0.00 %, which has no place and so no unit; the unit of a place shows all the same.
            if (Need<TextBlock>(host.Properties, "Unit_sec_camber") is not { IsEffectivelyVisible: true, Text: "% c" }) throw new InvalidOperationException("the unit of the place does not show");
        });
    }

    private static void Redraw(SectionCanvas canvas, Window window)
    {
        canvas.InvalidateVisual();
        Settle(window);
        using var frame = PropertiesCellsTests.Render(window, 1);
    }

    /// <summary>The drawn station outline, after a check that each point is Core's sample (camber ± half the thickness) under the view transform.</summary>
    private static IReadOnlyList<Point[]> Outline(WorkbenchController controller, SectionCanvas canvas, Window window)
    {
        Redraw(canvas, window);
        var drawn = canvas.DrawnStationOutline;
        if (drawn.Count != 2 || drawn[0].Length < 100 || drawn[0].Length != drawn[1].Length) throw new InvalidOperationException($"{drawn.Count} station curves");
        var draft = controller.Section!.Draft;
        double eta = FoilSource.Parse(draft.Bytes).Authored().Assignments[draft.Assignment].Eta;
        double[] xs = drawn[0].Select(point => Math.Clamp(canvas.ScreenToModel(point).X, 0, 1)).ToArray();
        var sample = Placement.Sections(draft.Bytes, [eta], xs, CancellationToken.None)[0];
        for (int side = 0; side < 2; side++)
            for (int index = 0; index < xs.Length; index++)
            {
                double y = sample.Camber[index] + (side == 0 ? 0.5 : -0.5) * sample.Thickness[index];
                // At the nose the surface is vertical, so the abscissa read back from the screen is compared a little further aft.
                if (xs[index] < 1e-4) continue;
                if (!(Point.Distance(canvas.ModelToScreen(xs[index], y), drawn[side][index]) <= 1e-3)) throw new InvalidOperationException($"side {side} at {xs[index]:R} is not Core's sample");
            }
        return drawn;
    }

    /// <summary>
    /// Review captures of the built shell (CFDW_PNL_CAPTURE=&lt;dir&gt;): Properties, the Points pane and the strip in the
    /// mockup's paired states — s2 (point 4 an anchor, Horizontal), s2x (a paired x move), s3 (a crossing with
    /// Show). s2r (the refused refit) is not reachable: Core writes a paired Kind on one surface only (see the PNL report) — light and dark. Off by default; never part of the gate.
    /// </summary>
    public static void Capture()
    {
        if (Environment.GetEnvironmentVariable("CFDW_PNL_CAPTURE") is not { Length: > 0 } directory) return;
        Directory.CreateDirectory(directory);
        foreach (var (variant, theme) in new[] { (Avalonia.Styling.ThemeVariant.Light, "light"), (Avalonia.Styling.ThemeVariant.Dark, "dark") })
            Section("Capture_Pnl_" + theme, (controller, host, window) =>
            {
                window.RequestedThemeVariant = variant;
                var upper = controller.SectionCurve(SurfaceSide.Upper)!;
                string id = upper.Points[3].Id;   // the mockup's point 4
                Pump(host.ApplySectionStepAsync(new SectionStep.SetType(SurfaceSide.Upper, id, true)));
                WaitAssessed(controller, window);
                Pump(host.ApplySectionStepAsync(new SectionStep.SetTangent(SurfaceSide.Upper, id, TangentKind.Horizontal, null, null)));
                WaitAssessed(controller, window);
                SelectUpper(controller, id);
                Settle(window);
                Save(window, Path.Combine(directory, $"pnl-s2-{theme}.png"));
                var control = controller.SectionCurve(SurfaceSide.Upper)!.Points.Last(point => point.Role == PointRole.Control);
                var (typed, _) = Between(controller, control.Id);
                SelectUpper(controller, control.Id);
                Settle(window);
                var box = Need<TextBox>(host.Properties, "PointSpanInput");
                box.Focus();
                box.Text = typed;
                Key(box, Avalonia.Input.Key.Enter);
                WaitAssessed(controller, window);
                Save(window, Path.Combine(directory, $"pnl-s2x-{theme}.png"));
                Pump(controller.UndoSectionStepAsync());
                WaitAssessed(controller, window);
                var lower = controller.SectionCurve(SurfaceSide.Lower)!;
                var low = lower.Points[lower.Points.Count - 3];
                controller.Select(new Selection.Points([new PointRef("lower", low.Id, controller.Section!.Draft.Profile)]));
                Pump(host.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Lower, low.Id, low.SpanMeters, 0.10)));
                WaitAssessed(controller, window);
                Save(window, Path.Combine(directory, $"pnl-s3-{theme}.png"));
                Console.WriteLine($"CAPTURE {theme} strip '{host.StatusStrip.Text}'");
            });
        // The thickness of the edited station, before and after Thicken (§11.4.1).
        Section("Capture_Pnl_Thickness", (controller, host, window) =>
        {
            TypeThickness(controller, host, window, "15");
            Save(window, Path.Combine(directory, "pnl-thickness-before.png"));
            for (int press = 0; press < 4; press++) ClickThickness(controller, host, window, "ThicknessThicken");
            Save(window, Path.Combine(directory, "pnl-thickness-after.png"));
            // A cambered section, after one press with all stations and then with this station alone.
            ImportSection(controller, host, window, Naca24);
            ClickThickness(controller, host, window, "ThicknessThicken");
            Save(window, Path.Combine(directory, "pnl-cambered-all-stations.png"));
            ThicknessUnit(host, window, "ThicknessScopeThis");
            ClickThickness(controller, host, window, "ThicknessThicken");
            Save(window, Path.Combine(directory, "pnl-cambered-this-station.png"));
        });
    }

    private static void Save(Window window, string path)
    {
        Settle(window);
        var size = new PixelSize((int)window.ClientSize.Width, (int)window.ClientSize.Height);
        using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size);
        bitmap.Render(window);
        bitmap.Save(path);
    }

    /// <summary>A window on the Example in the Precision workspace with the Root section open.</summary>
    private static void Section(string name, Action<WorkbenchController, ShellHost, Window> body) => Pane(name, (controller, host, window) =>
    {
        host.ApplyWorkspace(WorkspaceId.Precision);
        Pump(controller.EnterSectionAsync(0, EntryOrigin.Properties));
        WaitAssessed(controller, window);
        body(controller, host, window);
    });

    private static void SelectControl(WorkbenchController controller)
    {
        var point = controller.SectionCurve(SurfaceSide.Upper)!.Points.First(item => item.Role == PointRole.Control);
        SelectUpper(controller, point.Id);
    }

    /// <summary>An x between the point and its neighbour toward the nose, typed to 0.01 % c, and the chord fraction it is.</summary>
    private static (string Typed, double Fraction) Between(WorkbenchController controller, string id)
    {
        var points = controller.SectionCurve(SurfaceSide.Upper)!.Points;
        var point = points.Single(item => item.Id == id);
        double percent = Math.Round((points[point.Index - 1].SpanMeters + point.SpanMeters) / 2 * 100, 2);
        string typed = percent.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        return (typed, double.Parse(typed, System.Globalization.CultureInfo.InvariantCulture) / 100);
    }

    private static PointView SelectUpper(WorkbenchController controller, string id)
    {
        var point = controller.SectionCurve(SurfaceSide.Upper)!.Points.Single(item => item.Id == id);
        controller.Select(new Selection.Points([new PointRef("upper", id, controller.Section!.Draft.Profile)]));
        return point;
    }

    /// <summary>Pumps until the open section's assessment for its current generation has landed (or none is due).</summary>
    private static void WaitAssessed(WorkbenchController controller, Window window)
    {
        var start = DateTime.UtcNow;
        while (controller.Section is { } mode && mode.Draft.StepCount > 0 && mode.Assessment is null && DateTime.UtcNow - start < TimeSpan.FromSeconds(8))
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Settle(window);
    }
}

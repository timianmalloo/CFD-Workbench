using CfdWorkbench.Tests;
using System.Diagnostics;
using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Desktop.Studio;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Wave 3 CFD Studio v2 desktop shell &amp; workspace suite (<c>--studio-desktop</c>):
/// verifies Ruling 328 TA-2 startup default protection, &lt;= 200 ms Studio mount, &lt; 50 ms Ctrl+\ toggling
/// with shared WorkbenchController/AuthoringSession and Ctrl+Z Undo, all 9 UX states x 3 DESIGN.md themes,
/// bidirectional Section Slice card &lt;-&gt; 3D viewport sync + 5 camera presets, 3-part Verdict narrative +
/// clickable Next Action execution + LAB-01/FR-020/Ruling 329 D1 copy hygiene, Envelope.Studio persistence,
/// and CommandTable <c>view.studio.toggle</c>.
/// </summary>
public static class StudioDesktopTests
{
    private static readonly Regex Lab01BannedRegex = new(
        @"(?i)(?<![A-Za-z0-9-])(?:optimized|best|recommended|validated|certified|cavitation-free|ventilation-safe)(?![A-Za-z0-9-])",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex Fr020InternalIdRegex = new(
        @"\b[A-Z]{2,}-\d[A-Za-z0-9-]*",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static void Run()
    {
        DesktopChecks.Check("StudioDesktop_CommandTable_ViewStudioToggle_ModalFalseAndCtrlBackslash_AndZeroEvents", CheckCommandTableAndReflection);
        DesktopChecks.Check("StudioDesktop_StartInStudioMountsUnder200Ms_WhileDefaultTestModeKeepsManualWorkbench", CheckStartupDefaultAndMountBudget);
        DesktopChecks.Check("StudioDesktop_CtrlBackslashWarmToggleUnder50Ms_AndSharedEditUndoAcrossWorkbench", CheckToggleSharedEditAndUndo);
        DesktopChecks.Check("StudioDesktop_FirstToggleToStudioAfterAManualEdit_KnownMiss", CheckFirstToggleAfterEdit);
        DesktopChecks.Check("StudioDesktop_AllNineUxStates_AcrossAllThreeThemes_LayoutAndRenderCleanly", CheckNineStatesByThreeThemes);
        DesktopChecks.Check("StudioDesktop_SectionSliceCardAndViewport_BidirectionalSyncAndFiveCameraPresets", CheckSliceSyncAndCameraPresets);
        DesktopChecks.Check("StudioDesktop_ThreePartVerdict_SideBySideDelta_Ruling329D1_ClickableAction_AndCopyHygiene", CheckVerdictAndCopyHygiene);
        DesktopChecks.Check("StudioDesktop_SlashPalette_Stage1AndStage2Grilling_LiveRunStrip_AndEnvelopePersistence", CheckPaletteGrillingLiveRunAndPersistence);
        DesktopChecks.Check("StudioDesktop_ContinuousMultiLineTerminalPrompt_VisualTreeKeybindingsBatchHistoryAndInlineReplies", CheckContinuousTerminalPromptExperience);
        DesktopChecks.Check("StudioDesktop_CandidateFoilRenders3DGeometryImmediatelyAfterSeedWithoutFlowBundle", CheckCandidateFoil3DRenderWithoutFlowBundle);
        DesktopChecks.Check("StudioDesktop_ViewportCameraAndLayerChips_MeetWcagContrastAcrossAllThreeThemes", CheckViewportControlsWcagContrastAcrossThemes);
        DesktopChecks.Check("StudioDesktop_PlainEnglishWaveFreerideBrief_ExtractsFoilReqAndSeedsNonRaceUnder950Mm", CheckPlainEnglishWaveFreerideBriefAndSeed);
        DesktopChecks.Check("StudioDesktop_Fr360_OfflinePresetReachesWingAndNamesUnused", CheckFr360OfflinePresetReachesWingAndNamesUnused);
        DesktopChecks.Check("StudioDesktop_Fr360_GuidedFallbackCarriesUnusedSpeeds", CheckFr360GuidedFallbackCarriesUnusedSpeeds);
        DesktopChecks.Check("StudioDesktop_Fr360_RootChordTargetIsMetOrNamed", CheckFr360RootChordTargetIsMetOrNamed);
        DesktopChecks.Check("StudioDesktop_PostSeedRefinementGrilling_ReturnAutoRun_DraftPreservation_AndViewSiblings", CheckPostSeedRefinementGrillingReturnAutoRunAndSiblings);
        DesktopChecks.Check("StudioDesktop_ByokConsentGate_CadEditAndOptInVerdictNarrative_ZeroPreConsentBytes_DriftAndDecline", CheckByokConsentGateCadEditAndVerdictNarrative);
        DesktopChecks.Check("StudioDesktop_SlashCommandAst_EveryViewAndDomainFieldPerturbsAuthoritativeStudioState", CheckSlashCommandAstViewAndDomainPerturbations);
        DesktopChecks.Check("StudioDesktop_FreeTextWorkflowIsAiFirst_InitialFoilNeverSilentlySeedsPreset_OfflineOffersExplicitSlashChip_AndSlashCommandsStayZeroNetwork",
            CheckFreeTextWorkflowIsAiFirstInitialFoilAndRefinement);
        DesktopChecks.Check("StudioDesktop_ExplainCommand_SlashAutocomplete_AiFirstContextualQaWithOfflineFallback_AndZeroMutation",
            CheckExplainCommandAutocompleteAiFirstAndOfflineFallback);
        DesktopChecks.Check("StudioDesktop_LiveProgressReporting_PendingConsentRunNudge_InFlightLlmPhaseModelTimerAndCancel",
            CheckLiveProgressReportingPendingConsentNudgeTimerAndCancel);
        DesktopChecks.Check("StudioDesktop_OpenWingCreateWingBrief_RoutesToAiDecompNotCadEdit_AndCadEditSupportsSectionAndMoustacheDihedral",
            CheckOpenWingCreateWingBriefRoutesToDecompAndCadEditSupportsSectionAndMoustacheDihedral);
        DesktopChecks.Check("StudioDesktop_StuEval_KeyWithoutGuidedEval_FocusedEvalRequiredCard_InlineEvalUnlocksInPlace_SlashStaysUnblocked",
            CheckStuEvalInlineGate);
        DesktopChecks.Check("StudioDesktop_StuSplit_KeyboardSplitterClampedRatio_WideToggleResetAndSidePaneAutoCollapse",
            CheckStuSplitResizablePanes);
        DesktopChecks.Check("StudioDesktop_StuStream_InlineDockedReparentsOneLosslessPrompt_UncappedInline_AppendOnlySelectableStream",
            CheckStuStreamPromptLayouts);
        DesktopChecks.Check("StudioDesktop_StuStream_DockedRowSplitter_DockedOnly_ClampedResize_DoubleClickAutoReset",
            CheckStuStreamDockedRowSplitter);
        DesktopChecks.Check("StudioDesktop_StuSplit_ShellHostPersistsLayout_AcrossFreshHost_LazyStudioViewBeforeAndAfterLoad",
            CheckStuSplitShellHostPersistence);
        DesktopChecks.Check("StudioDesktop_WingSlashWorkflow_PaletteInlineDocked_BriefStrategizeGoalSeekPromoteAndSingleStepUndo",
            CheckWingSlashWorkflowInlineDockedAndUndo);
        DesktopChecks.Check("StudioDesktop_WingPromote_TamperAndCertificationRefusal_LeavesSessionUnchanged",
            CheckWingPromoteTamperAndCertificationRefusal);
        DesktopChecks.Check("StudioDesktop_StuSplit_FR166_HitAreaAroundHairline_KeyboardParity_ShrinkReclamp_SidePaneHysteresisAndLatch",
            CheckStuSplitFr166);
        DesktopChecks.Check("StudioDesktop_StuStream_FR167_ReadingAnchorAcrossInlineDocked_TailFollow_SoftWrapCaretMeasured",
            CheckStuStreamFr167);
        DesktopChecks.Check("StudioDesktop_StuStream_FR169_OneActiveUndoAcrossAppendAndRebuild_KnownAppendChecksOnlyTheTail",
            CheckStuStreamFr169);
        DesktopChecks.Check("StudioDesktop_SlashPalette_FR168_ActiveOptionScrolledIntoView_FirstEscapeClosesPaletteNotBusyWork",
            CheckSlashPaletteFr168);
        // Ruling 366 §2: the t17 discovery seam, so StudioWingReviewTests.Run() executes once merged without editing this file.
        typeof(StudioDesktopTests).Assembly.GetType("CfdWorkbench.Desktop.Tests.StudioWingReviewTests")?.GetMethod("Run")?.Invoke(null, null);
        StudioWingCouncilTests.Run();
        StudioBriefWalkTests.Run();
        StudioRecipeSizeTests.Run();
        StudioVerdictTests.Run();
        BriefStyles.BriefStyleReadingTests.Run();
    }

    /// <summary>FR-165: waits for the held assistant proposal and applies it as one revision.</summary>
    private static void ApplyCadProposal(StudioWorkspaceView studio, WorkbenchController controller)
    {
        WaitForCondition(() => studio.IsCadProposalPending, "FR-165 assistant proposal card before Apply");
        var applied = Wait(studio.ApplyCadProposalAsync());
        WaitIdle(controller, studio);
        if (applied is not { Succeeded: true } || studio.IsCadProposalPending)
            throw new InvalidOperationException($"FR-165: Apply proposal must commit one revision ({applied?.ReceiptLine}).");
    }

    private static double TailGap(ScrollViewer scroller) =>
        Math.Max(0.0, scroller.Extent.Height - scroller.Viewport.Height) - scroller.Offset.Y;

    /// <summary>True when the input's first (or last) text row lies inside the stream's viewport, in the scrolled content's coordinates.</summary>
    private static bool CaretRowVisible(TextBox input, ScrollViewer scroller, bool atEnd)
    {
        if (scroller.Content is not Visual content) return false;
        var row = input.TranslatePoint(new Point(0, atEnd ? input.Bounds.Height - 4 : 4), content);
        return row is { } p && p.Y >= scroller.Offset.Y - 1.0 && p.Y <= scroller.Offset.Y + scroller.Viewport.Height + 1.0;
    }

    private static void CheckStuStreamDockedRowSplitter()
    {
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView { Width = 1280, Height = 800 };
        var window = new Window { Content = studio, Width = 1280, Height = 800 };
        studio.BindController(controller);
        window.Show();
        Settle();
        try
        {
            var splitter = studio.FindControl<GridSplitter>("DockedPromptSplitter")
                ?? throw new InvalidOperationException("STU-STREAM: DockedPromptSplitter missing.");
            if (splitter.IsVisible)
                throw new InvalidOperationException("STU-STREAM: the docked-row splitter is hidden in Inline.");
            studio.SetPromptLayout(DisplayPreferences.PromptLayoutDocked);
            studio.UpdateLayout();
            if (!splitter.IsVisible || splitter.ResizeDirection != GridResizeDirection.Rows || !splitter.Focusable)
                throw new InvalidOperationException("STU-STREAM: docked shows a focusable row splitter.");
            if (studio.DockedComposerHeight is not null)
                throw new InvalidOperationException("STU-STREAM: the docked composer starts at Auto height.");
            double pane = studio.FindControl<Grid>("PromptPaneGrid")!.Bounds.Height;
            studio.SetDockedComposerHeight(10_000);
            studio.UpdateLayout();
            double tallest = studio.DockedComposerHeight ?? double.NaN;
            var transcript = studio.StreamScrollViewer;
            if (!(tallest < pane) || !(transcript.Bounds.Height >= 119.0))
                throw new InvalidOperationException($"STU-STREAM: a tall composer keeps a readable transcript ({tallest:0} of {pane:0}, transcript {transcript.Bounds.Height:0}).");
            studio.SetDockedComposerHeight(1);
            studio.UpdateLayout();
            if (!(studio.DockedComposerHeight >= 48.0))
                throw new InvalidOperationException($"STU-STREAM: the composer keeps its minimum ({studio.DockedComposerHeight}).");
            splitter.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
            studio.UpdateLayout();
            if (studio.DockedComposerHeight is not null || !(studio.CommandInput.MaxHeight <= 0.45 * pane + 1.0))
                throw new InvalidOperationException("STU-STREAM: a double-click returns the composer to Auto, up to 45% of the pane.");
            studio.SetPromptLayout(DisplayPreferences.PromptLayoutInline);
            studio.UpdateLayout();
            if (splitter.IsVisible)
                throw new InvalidOperationException("STU-STREAM: Inline hides the docked-row splitter again.");

            // Docked, the / palette floats above the composer in the transcript row; the composer and its input stay whole (Ruling 359 review).
            var grid = studio.FindControl<Grid>("PromptPaneGrid")!;
            var host = studio.FindControl<Border>("DockedPromptHost")!;
            var strip = studio.FindControl<Border>("TerminalStatusStrip")!;
            var palette = studio.FindControl<Border>("SlashPalettePopup")!;
            studio.SetPromptLayout(DisplayPreferences.PromptLayoutDocked);
            studio.UpdateLayout();
            studio.SetDockedComposerHeight(60);
            studio.CommandInput.Focus();
            studio.CommandInput.Text = "/";
            studio.UpdateLayout();
            double Top(Visual v) => v.TranslatePoint(new Point(0, 0), grid)!.Value.Y;
            double Bottom(Visual v) => v.TranslatePoint(new Point(0, v.Bounds.Height), grid)!.Value.Y;
            if (!studio.IsSlashPaletteOpen || !ReferenceEquals(palette.Parent, grid) || Grid.GetRow(palette) != 0)
                throw new InvalidOperationException("STU-STREAM: docked, the open palette is an overlay in the transcript row.");
            if (!(Bottom(palette) <= Top(host) + 1.0))
                throw new InvalidOperationException($"STU-STREAM: the palette opens above the composer (palette ends {Bottom(palette):0}, composer starts {Top(host):0}).");
            var box = studio.CommandInput;
            if (!(Top(box) >= Top(host) - 1.0) || !(Bottom(box) <= Bottom(host) + 1.0) || !(Bottom(host) <= Top(strip) + 1.0))
                throw new InvalidOperationException($"STU-STREAM: the input stays whole in the composer above the status strip (input {Top(box):0}-{Bottom(box):0}, composer {Top(host):0}-{Bottom(host):0}, strip {Top(strip):0}).");
            if (studio.DockedComposerHeight != 60 || !(Math.Abs(grid.RowDefinitions[2].ActualHeight - 60) <= 1.0))
                throw new InvalidOperationException($"STU-STREAM: the composer's height leaves the palette out ({grid.RowDefinitions[2].ActualHeight:0}).");
            studio.CommandInput.Text = "";
            studio.SetPromptLayout(DisplayPreferences.PromptLayoutInline);
            if (!ReferenceEquals(palette.Parent, studio.FindControl<StackPanel>("LiveTailPrompt")))
                throw new InvalidOperationException("STU-STREAM: Inline returns the palette under the prompt.");
        }
        finally
        {
            window.Close();
        }
    }

    private static KeyEventArgs KeyDownOn(Interactive target, Key key) =>
        new() { RoutedEvent = InputElement.KeyDownEvent, Source = target, Key = key, KeyModifiers = KeyModifiers.None };

    /// <summary>The 1 px grip drawn inside a studio splitter's hit area (FR-166).</summary>
    private static Border Grip(GridSplitter splitter) =>
        splitter.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Name == "PART_Grip")
        ?? throw new InvalidOperationException("FR-166: the splitter draws its grip in PART_Grip.");

    /// <summary>
    /// FR-166: both splitters take the pointer over a hit area wider than their hairline grip, share arrows and Home, a shorter window
    /// re-clamps the docked composer without forgetting its set height, and the side pane collapses below 640 and reopens at 664 without
    /// ever undoing the designer's own choice on the chip.
    /// </summary>
    private static void CheckStuSplitFr166()
    {
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView { Width = 1280, Height = 800 };
        var window = new Window { Content = studio, Width = 1280, Height = 800 };
        studio.BindController(controller);
        window.Show();
        Settle();
        try
        {
            var column = studio.FindControl<GridSplitter>("PromptPaneSplitter")!;
            var row = studio.FindControl<GridSplitter>("DockedPromptSplitter")!;
            studio.UpdateLayout();
            if (!(column.Bounds.Width >= 8.0) || !(Grip(column).Bounds.Width < 2.0))
                throw new InvalidOperationException($"FR-166: the column splitter's hit area is at least 8 DIP around a hairline grip under 2 DIP after layout rounding ({column.Bounds.Width:0.#}, grip {Grip(column).Bounds.Width:0.#}).");
            if (Avalonia.Automation.AutomationProperties.GetHelpText(column) != StudioCopy.SplitterKeysHelp
                || Avalonia.Automation.AutomationProperties.GetHelpText(row) != StudioCopy.SplitterKeysHelp)
                throw new InvalidOperationException("FR-166: both splitters name their shared keys.");

            double before = studio.StudioSplitRatio;
            column.RaiseEvent(KeyDownOn(column, Key.Right));
            if (!(studio.StudioSplitRatio > before + 1e-6))
                throw new InvalidOperationException($"FR-166: Right widens the prompt ({before} -> {studio.StudioSplitRatio}).");
            column.RaiseEvent(KeyDownOn(column, Key.Left));
            column.RaiseEvent(KeyDownOn(column, Key.Left));
            if (!(studio.StudioSplitRatio < before - 1e-6))
                throw new InvalidOperationException($"FR-166: Left narrows the prompt ({studio.StudioSplitRatio}).");
            column.RaiseEvent(KeyDownOn(column, Key.Home));
            if (!(Math.Abs(studio.StudioSplitRatio - DisplayPreferences.DefaultStudioSplitRatio) <= 1e-9))
                throw new InvalidOperationException("FR-166: Home on the column splitter resets the split.");

            studio.SetPromptLayout(DisplayPreferences.PromptLayoutDocked);
            studio.UpdateLayout();
            if (!(row.Bounds.Height >= 8.0) || !(Grip(row).Bounds.Height < 2.0))
                throw new InvalidOperationException($"FR-166: the row splitter's hit area is at least 8 DIP around a hairline grip under 2 DIP after layout rounding ({row.Bounds.Height:0.#}).");
            studio.SetDockedComposerHeight(200);
            row.RaiseEvent(KeyDownOn(row, Key.Up));
            if (!(studio.DockedComposerHeight > 200))
                throw new InvalidOperationException($"FR-166: Up grows the docked composer ({studio.DockedComposerHeight}).");
            row.RaiseEvent(KeyDownOn(row, Key.Down));
            row.RaiseEvent(KeyDownOn(row, Key.Down));
            if (!(studio.DockedComposerHeight < 200))
                throw new InvalidOperationException($"FR-166: Down shrinks the docked composer ({studio.DockedComposerHeight}).");
            row.RaiseEvent(KeyDownOn(row, Key.Home));
            if (studio.DockedComposerHeight is not null)
                throw new InvalidOperationException("FR-166: Home on the row splitter returns the composer to Auto.");

            // A tall set composer, then a shorter window: the shown height re-clamps, the transcript stays readable, the set height is kept.
            studio.SetDockedComposerHeight(10_000);
            double set = studio.DockedComposerHeight ?? double.NaN;
            window.Height = studio.Height = 420;
            studio.UpdateLayout();
            Settle();
            studio.UpdateLayout();
            if (!(studio.EffectiveDockedComposerHeight < set) || !(studio.StreamScrollViewer.Bounds.Height >= 119.0) || studio.DockedComposerHeight != set)
                throw new InvalidOperationException($"FR-166: a shorter window re-clamps the composer ({studio.EffectiveDockedComposerHeight:0} of set {set:0}, transcript {studio.StreamScrollViewer.Bounds.Height:0}).");
            window.Height = studio.Height = 800;
            studio.UpdateLayout();
            Settle();
            if (!(Math.Abs((studio.EffectiveDockedComposerHeight ?? 0) - set) <= 1.0))
                throw new InvalidOperationException($"FR-166: the set height comes back when the window grows ({studio.EffectiveDockedComposerHeight:0} vs {set:0}).");
            studio.ResetDockedComposerHeight();
            studio.SetPromptLayout(DisplayPreferences.PromptLayoutInline);

            // The viewer-width rule, driven directly (no layout pass between steps, so no real width interleaves).
            void Width(double w) => studio.OnViewerWidthChanged(w);
            void Expect(bool collapsed, string step)
            {
                if (studio.IsSidePaneCollapsed != collapsed)
                    throw new InvalidOperationException($"FR-166: {step}: side pane {(studio.IsSidePaneCollapsed ? "collapsed" : "shown")}.");
            }
            Width(900); Expect(false, "wide");
            Width(641); Expect(false, "641");
            Width(639); Expect(true, "639 collapses");
            Width(641); Expect(true, "641 stays collapsed in the deadband");
            Width(639); Expect(true, "639 again");
            Width(663); Expect(true, "663 is still in the deadband");
            Width(664); Expect(false, "664 reopens");
            Width(639); Expect(true, "639 collapses again");
            studio.ToggleSidePane(); Expect(false, "shown by the designer at 639");
            Width(638); Expect(false, "638 keeps the designer's show");
            Width(700); Width(639); Expect(true, "after the viewer was wide again the rule applies anew");
            Width(900); Expect(false, "wide again");
            studio.ToggleSidePane(); Expect(true, "hidden by the designer");
            Width(1000); Width(639); Width(1200); Expect(true, "a hidden pane stays hidden through any resize");
            studio.ToggleSidePane(); Expect(false, "the designer shows it");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// FR-167: reading receipt 37 of 120, a layout switch keeps the same receipt within 1 DIP; at the tail it stays at the tail; and the
    /// caret of a soft-wrapped line is placed from the laid-out text, so its first and last rows are brought into view.
    /// </summary>
    private static void CheckStuStreamFr167()
    {
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView { Width = 1280, Height = 800 };
        var window = new Window { Content = studio, Width = 1280, Height = 800 };
        studio.BindController(controller);
        window.Show();
        Settle();
        try
        {
            for (int i = 0; i < 120; i++)
                studio.AppendStreamEntry("sweep", "/solve sweep", $"Receipt {i}: " + string.Concat(Enumerable.Repeat("a long receipt line that wraps ", 1 + i % 4)));
            studio.UpdateLayout();
            Settle();
            var scroller = studio.StreamScrollViewer;
            var items = studio.FindControl<StackPanel>("StreamItemsPanel")!;
            var buffer = studio.FindControl<Panel>("CliBufferStack")!;
            double y37 = items.Children[37].TranslatePoint(default, buffer)!.Value.Y + 5.0;
            scroller.Offset = new Vector(0, y37);
            studio.UpdateLayout();
            var (at, into) = studio.ReadingAnchorNow();
            if (at != 37 || !(Math.Abs(into - 5.0) <= 1.0))
                throw new InvalidOperationException($"FR-167: the anchor reads receipt 37 at 5 DIP ({at}, {into:0.#}).");
            foreach (string layout in new[] { DisplayPreferences.PromptLayoutDocked, DisplayPreferences.PromptLayoutInline })
            {
                studio.SetPromptLayout(layout);
                studio.UpdateLayout();
                Settle();
                var (now, nowInto) = studio.ReadingAnchorNow();
                if (now != 37 || !(Math.Abs(nowInto - into) <= 1.0))
                    throw new InvalidOperationException($"FR-167: {layout} keeps receipt 37 within 1 DIP ({now}, {nowInto:0.#} vs {into:0.#}).");
            }

            scroller.Offset = new Vector(0, Math.Max(0.0, scroller.Extent.Height - scroller.Viewport.Height));
            studio.UpdateLayout();
            foreach (string layout in new[] { DisplayPreferences.PromptLayoutDocked, DisplayPreferences.PromptLayoutInline })
            {
                studio.SetPromptLayout(layout);
                studio.UpdateLayout();
                Settle();
                if (!(TailGap(scroller) <= 1.0))
                    throw new InvalidOperationException($"FR-167: {layout} keeps a tail reader at the tail (gap {TailGap(scroller):0.#}).");
            }

            // One soft-wrapped line, no hard break, taller than the stream's view: its first and last caret rows each come into view.
            var input = studio.CommandInput;
            input.Focus();
            input.Text = string.Concat(Enumerable.Repeat("soft wrapped words without any hard break ", 400));
            studio.UpdateLayout();
            Settle();
            if (!(input.Bounds.Height > scroller.Viewport.Height))
                throw new InvalidOperationException($"FR-167: the fixture line must be taller than the view ({input.Bounds.Height:0} vs {scroller.Viewport.Height:0}).");
            foreach (int caret in new[] { 0, input.Text.Length, input.Text.Length / 2 })
            {
                input.CaretIndex = caret;
                studio.BringCaretIntoView();
                studio.UpdateLayout();
                var (rowAt, rowHeight) = studio.CaretRowInStream(input) ?? throw new InvalidOperationException("FR-167: the caret row is measured.");
                if (!(rowAt.Y >= scroller.Offset.Y - 1.0) || !(rowAt.Y + rowHeight <= scroller.Offset.Y + scroller.Viewport.Height + 1.0))
                    throw new InvalidOperationException($"FR-167: the caret at {caret} is in view (row {rowAt.Y:0}-{rowAt.Y + rowHeight:0}, view {scroller.Offset.Y:0}-{scroller.Offset.Y + scroller.Viewport.Height:0}).");
                if (!(rowHeight <= 4 * input.FontSize))
                    throw new InvalidOperationException($"FR-167: the caret row is one text row, not the whole input ({rowHeight:0}).");
            }
            input.Text = "";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// FR-169: 100 undoable turns show one Undo, on the newest; a full rebuild (the restore path) also shows one; and 100 known appends
    /// check the previous tail only (100 checks, not 4,950).
    /// </summary>
    private static void CheckStuStreamFr169()
    {
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView { Width = 1280, Height = 800 };
        var window = new Window { Content = studio, Width = 1280, Height = 800 };
        studio.BindController(controller);
        window.Show();
        Settle();
        try
        {
            long checksBefore = studio.StreamPrefixChecks;
            int existing = studio.StreamEntries.Count;
            for (int i = 0; i < 100; i++)
                studio.AppendStreamEntry("assistant-edit", $"turn {i}", $"Changed the wing, turn {i}", $"r{i + 2} · 0000abcd", canUndo: true);
            long checks = studio.StreamPrefixChecks - checksBefore;
            if (checks > 100)
                throw new InvalidOperationException($"FR-169: 100 appends check the previous tail only ({checks} identity checks).");
            var (count, owner) = studio.StreamUndoButtons();
            if (count != 1 || owner != studio.StreamEntries[^1].EntryId)
                throw new InvalidOperationException($"FR-169: one Undo, on the newest undoable turn ({count}, {owner}).");
            studio.AppendStreamEntry("refusal", "/solve", "Nothing changed.");
            (count, owner) = studio.StreamUndoButtons();
            if (count != 1 || owner != studio.StreamEntries[^2].EntryId)
                throw new InvalidOperationException($"FR-169: a turn that changes nothing leaves the Undo where it was ({count}).");
            if (studio.FindControl<StackPanel>("StreamItemsPanel")!.Children.Count != existing + 101)
                throw new InvalidOperationException("FR-169: every receipt is kept.");

            // The restore path renders every entry at once: the same one Undo.
            var items = studio.FindControl<StackPanel>("StreamItemsPanel")!;
            items.Children.Clear();
            typeof(StudioWorkspaceView).GetMethod("RebuildStreamLog", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(studio, [false]);
            (count, owner) = studio.StreamUndoButtons();
            if (items.Children.Count != existing + 101 || count != 1 || owner != studio.StreamEntries[^2].EntryId)
                throw new InvalidOperationException($"FR-169: a full render shows one Undo on the newest undoable turn ({items.Children.Count} receipts, {count} Undo).");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// FR-168: at 1024 × 700 Down past the last visible option keeps the highlighted option inside the palette's view; the first Escape
    /// closes the palette and leaves the work in flight running; the second cancels it.
    /// </summary>
    private static void CheckSlashPaletteFr168()
    {
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView { Width = 1024, Height = 700 };
        var window = new Window { Content = studio, Width = 1024, Height = 700 };
        studio.BindController(controller);
        window.Show();
        Settle();
        try
        {
            foreach (string layout in new[] { DisplayPreferences.PromptLayoutInline, DisplayPreferences.PromptLayoutDocked })
            {
                studio.SetPromptLayout(layout);
                var input = studio.CommandInput;
                input.Focus();
                input.Text = "/";
                input.CaretIndex = 1;
                studio.UpdateLayout();
                Settle();
                var popup = studio.FindControl<Border>("SlashPalettePopup")!;
                var list = studio.FindControl<StackPanel>("SlashPaletteItems")!;
                var scroller = (ScrollViewer)popup.Child!;
                if (!studio.IsSlashPaletteOpen || !(scroller.Extent.Height > scroller.Viewport.Height + 1.0))
                    throw new InvalidOperationException($"FR-168 {layout}: the fixture palette overflows its view ({scroller.Extent.Height:0} vs {scroller.Viewport.Height:0}).");
                bool scrolled = false;
                for (int step = 0; step < list.Children.Count; step++)
                {
                    input.RaiseEvent(KeyDownOn(input, Key.Down));
                    studio.UpdateLayout();
                    var row = list.Children[studio.SelectedPaletteIndex];
                    double top = row.TranslatePoint(default, (Visual)scroller.Content!)!.Value.Y;
                    if (!(top >= scroller.Offset.Y - 1.0) || !(top + row.Bounds.Height <= scroller.Offset.Y + scroller.Viewport.Height + 1.0))
                        throw new InvalidOperationException($"FR-168 {layout}: option {studio.SelectedPaletteIndex} is in view ({top:0}, view {scroller.Offset.Y:0}+{scroller.Viewport.Height:0}).");
                    scrolled |= scroller.Offset.Y > 0;
                    if (!input.IsFocused && step == 0)
                        throw new InvalidOperationException($"FR-168 {layout}: focus stays in the editor.");
                }
                if (!scrolled)
                    throw new InvalidOperationException($"FR-168 {layout}: navigating past the last visible option scrolls the palette.");
                input.Text = "";
            }
            studio.SetPromptLayout(DisplayPreferences.PromptLayoutInline);

            // A job in flight, the palette open: the first Escape closes the palette only; the second cancels the job.
            var busyField = typeof(StudioWorkspaceView).GetField("activeBusyCts", BindingFlags.Instance | BindingFlags.NonPublic)!;
            using var busy = new CancellationTokenSource();
            busyField.SetValue(studio, busy);
            try
            {
                var input = studio.CommandInput;
                input.Focus();
                input.Text = "/";
                input.CaretIndex = 1;
                studio.UpdateLayout();
                if (!studio.IsSlashPaletteOpen)
                    throw new InvalidOperationException("FR-168: the palette opens while the job runs.");
                input.RaiseEvent(KeyDownOn(input, Key.Escape));
                if (studio.IsSlashPaletteOpen || busy.IsCancellationRequested)
                    throw new InvalidOperationException($"FR-168: the first Escape closes the palette and keeps the job ({studio.IsSlashPaletteOpen}, cancelled {busy.IsCancellationRequested}).");
                input.RaiseEvent(KeyDownOn(input, Key.Escape));
                if (!busy.IsCancellationRequested)
                    throw new InvalidOperationException("FR-168: with the palette closed, Escape cancels the job.");
            }
            finally
            {
                busyField.SetValue(studio, null);
                studio.CommandInput.Text = "";
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckStuSplitShellHostPersistence()
    {
        string root = Directory.CreateTempSubdirectory("studio-layout-").FullName;
        PreferenceStore Prefs() => new(root, () => StoreSupport.Real());

        using (var first = new WorkbenchController())
        {
            var host = new ShellHost(first, Prefs());
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                Wait(host.StudioLayoutLoaded);
                var studio = host.StudioView;
                studio.SetStudioSplitRatio(0.6);
                studio.SetPromptLayout(DisplayPreferences.PromptLayoutDocked);
                Wait(host.StudioLayoutSaved);
            }
            finally { window.Close(); }
        }

        var saved = Wait(Prefs().LoadStudioLayoutAsync(CancellationToken.None));
        if (saved.SessionOnly || saved.Outcome != "restored" || !(Math.Abs(saved.SplitRatio - 0.6) <= 1e-9) || saved.PromptLayout != DisplayPreferences.PromptLayoutDocked)
            throw new InvalidOperationException($"STU-SPLIT: ShellHost saves the layout ({saved.Outcome}, session-only {saved.SessionOnly}, {string.Join(",", saved.Codes)}, {saved.SplitRatio}, {saved.PromptLayout}).");

        // A fresh host: StudioView made lazily after the read completes.
        using (var second = new WorkbenchController())
        {
            var host = new ShellHost(second, Prefs());
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                Wait(host.StudioLayoutLoaded);
                var studio = host.StudioView;
                if (!(Math.Abs(studio.StudioSplitRatio - 0.6) <= 1e-9) || studio.PromptLayout != DisplayPreferences.PromptLayoutDocked)
                    throw new InvalidOperationException($"STU-SPLIT: a view made after the read applies it ({studio.StudioSplitRatio}, {studio.PromptLayout}).");
                if (!host.StudioLayoutSaved.IsCompleted || host.StudioLayoutSavedCount != 0)
                    throw new InvalidOperationException("STU-SPLIT: applying the startup layout never writes back.");
            }
            finally { window.Close(); }
        }

        // A fresh host: StudioView made before the read completes.
        using (var third = new WorkbenchController())
        {
            var host = new ShellHost(third, Prefs());
            var studio = host.StudioView;
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                Wait(host.StudioLayoutLoaded);
                if (!(Math.Abs(studio.StudioSplitRatio - 0.6) <= 1e-9) || studio.PromptLayout != DisplayPreferences.PromptLayoutDocked)
                    throw new InvalidOperationException($"STU-SPLIT: a view made before the read gets it when it completes ({studio.StudioSplitRatio}, {studio.PromptLayout}).");
                if (host.StudioLayoutSavedCount != 0)
                    throw new InvalidOperationException("STU-SPLIT: the startup apply never writes back.");
            }
            finally { window.Close(); }
        }
    }

    // ---------------------------------------------------------------- Ruling 356 STU-EVAL

    private static void CheckStuEvalInlineGate()
    {
        var evalCases = AssistantEvalSuite.GetSuiteDefinition()
            .Where(i => !i.Reserved)
            .SelectMany(i => i.Cases)
            .Where(AssistantEvalSuite.SentToModelWhenLive)
            .ToArray();
        int evalRequests = 0;
        using var server = CfdWorkbench.Tests.Shared.LoopbackServer.Start(async ctx =>
        {
            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, System.Text.Encoding.UTF8))
                body = await reader.ReadToEndAsync();
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            string prompt = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";
            var match = evalCases.FirstOrDefault(c => prompt.Contains(c.Prompt, StringComparison.Ordinal));
            if (match is null)
            {
                await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(ctx.Response, 500, """{"error":"not an eval case"}""");
                return;
            }
            Interlocked.Increment(ref evalRequests);
            await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(
                ctx.Response, 200, CfdWorkbench.Tests.Shared.LoopbackReply.AnthropicText(match.ExpectedRawResponse).Body);
        });

        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView { Width = 1280, Height = 800 };
        var window = new Window { Content = studio, Width = 1280, Height = 800 };
        studio.BindController(controller);
        window.Show();
        Settle();
        try
        {
            if (studio.IsEvalRequiredCardVisible)
                throw new InvalidOperationException("STU-EVAL: no key must not show the eval-required card (the offline banner owns that state).");

            Wait(controller.Assistant.SaveSettingsAsync(AssistantSettings.CreateDefault() with
            {
                ProviderKind = AssistantProviderKind.Anthropic,
                EndpointUrl = server.BaseUrl,
                ModelId = "claude-fable-5-2",
                TimeoutSeconds = AssistantSettings.MinTimeoutSeconds
            }));
            if (!controller.Assistant.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-studio-stu-eval-key").Succeeded)
                throw new InvalidOperationException("Failed to save STU-EVAL loopback key.");
            WaitForCondition(() => studio.IsEvalRequiredCardVisible, "the eval-required card after Hub.StateChanged");

            if (studio.ActiveStatusIndicator != StudioCopy.EvalRequiredStatus)
                throw new InvalidOperationException($"STU-EVAL: status must read '{StudioCopy.EvalRequiredStatus}', got '{studio.ActiveStatusIndicator}'.");
            if (!studio.EvalRequiredDetail.Contains("claude-fable-5-2", StringComparison.Ordinal))
                throw new InvalidOperationException($"STU-EVAL: the card must name the active model: '{studio.EvalRequiredDetail}'.");
            AssertStudioCopyClean(studio.EvalRequiredDetail);
            var runNow = studio.FindControl<Button>("EvalRunNowButton")!;
            if (!Equals(runNow.Content, StudioCopy.EvalRunNow) || !runNow.Classes.Contains("primary"))
                throw new InvalidOperationException("STU-EVAL: the primary action must be 'Run evals now'.");
            if (studio.FindControl<Button>("EvalOpenSettingsButton") is null || studio.FindControl<Button>("EvalContinueOfflineButton") is null)
                throw new InvalidOperationException("STU-EVAL: Open settings and Continue offline actions are required.");
            WaitForCondition(() => runNow.IsFocused, "focus on Run evals now");
            if (!studio.IsSlashCommandListed("/eval"))
                throw new InvalidOperationException("STU-EVAL: /eval must be in the slash palette.");

            // Deterministic slash commands stay unblocked while the guided prompt is gated.
            var seed = Wait(studio.ExecuteCommandAsync("/seed wingfoil-freeride --max-span 950mm --area 800cm2 --rider-kg 90 --acknowledge-flagged"));
            WaitIdle(controller, studio);
            if (!seed.Succeeded || controller.CurrentRevisionOrdinal != 1)
                throw new InvalidOperationException($"STU-EVAL: /seed must run while evals are required ({seed.ReceiptLine}).");
            if (!studio.IsEvalRequiredCardVisible)
                throw new InvalidOperationException("STU-EVAL: the card stays while the model is unevaluated.");

            // FR-164: /eval first discloses the billed run and spends zero requests before explicit approval.
            var consentOutcome = Wait(studio.ExecuteCommandAsync("/eval"));
            WaitIdle(controller, studio);
            if (Volatile.Read(ref evalRequests) != 0 || !studio.IsEvalConsentPending)
                throw new InvalidOperationException($"FR-164: opening /eval must show the disclosure and send nothing ({evalRequests} requests, {consentOutcome.ReceiptLine}).");
            string disclosure = studio.EvalRequiredDetail;
            string requestsText = AssistantEvalSuite.LiveRequestCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!disclosure.Contains("claude-fable-5-2", StringComparison.Ordinal) || !disclosure.Contains(requestsText + " requests", StringComparison.Ordinal)
                || !disclosure.Contains("UTC", StringComparison.Ordinal) || !disclosure.Contains("retried", StringComparison.Ordinal) || !disclosure.Contains(" / ", StringComparison.Ordinal))
                throw new InvalidOperationException($"FR-164: the disclosure must name model, request count, retries, used / cap and the UTC reset: '{disclosure}'.");
            AssertStudioCopyClean(disclosure);
            if (!Equals(runNow.Content, StudioCopy.EvalRunLive))
                throw new InvalidOperationException($"FR-164: the confirm action must read '{StudioCopy.EvalRunLive}', got '{runNow.Content}'.");
            WaitForCondition(() => runNow.IsFocused, "FR-164 focus on Run live evals");
            // A second typed /eval is not approval.
            Wait(studio.ExecuteCommandAsync("/eval"));
            WaitIdle(controller, studio);
            if (Volatile.Read(ref evalRequests) != 0)
                throw new InvalidOperationException("FR-164: a typed /eval must never approve the billed run.");

            // Run live evals runs the live evaluation inline and unlocks the guided prompt in place.
            StudioCommandOutcome? evalOutcome = null;
            studio.OnCommandExecuted += o => { if (o.CommandKind == "eval") evalOutcome = o; };
            runNow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, runNow));
            // FR-163: the card never shows "case 0 of 0" — it says it is preparing until the suite size is known.
            string runningDetail = studio.EvalRequiredDetail;
            WaitIdle(controller, studio);
            if (runningDetail.Contains("case 0 of 0", StringComparison.Ordinal))
                throw new InvalidOperationException($"FR-163: the running card must not read case 0 of 0: '{runningDetail}'.");
            WaitForCondition(() => controller.Assistant.IsReadyForGuided && !studio.IsEvalRequiredCardVisible, "guided unlock after inline /eval");
            WaitForCondition(() => evalOutcome is not null, "the eval outcome after Run live evals");
            var evalDone = evalOutcome!;
            if (!evalDone.Succeeded || evalRequests == 0)
                throw new InvalidOperationException($"STU-EVAL: /eval must run the live suite inline ({evalDone.ReceiptLine}, {evalRequests} requests).");
            if (studio.ActiveStatusIndicator == StudioCopy.EvalRequiredStatus)
                throw new InvalidOperationException("STU-EVAL: the status must leave 'Eval required' after a pass.");
            WaitForCondition(() => studio.CommandInput.IsFocused, "focus back on the guided prompt");
        }
        finally
        {
            window.Close();
        }
    }

    // ---------------------------------------------------------------- Ruling 356 STU-SPLIT

    private static void CheckStuSplitResizablePanes()
    {
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView { Width = 1280, Height = 800 };
        var window = new Window { Content = studio, Width = 1280, Height = 800 };
        studio.BindController(controller);
        window.Show();
        Settle();
        try
        {
            var splitter = studio.FindControl<GridSplitter>("PromptPaneSplitter")
                ?? throw new InvalidOperationException("STU-SPLIT: PromptPaneSplitter missing.");
            if (splitter.ResizeDirection != GridResizeDirection.Columns || splitter.ResizeBehavior != GridResizeBehavior.PreviousAndNext || !splitter.Focusable)
                throw new InvalidOperationException("STU-SPLIT: the splitter must resize columns, previous-and-next, and take keyboard focus.");
            var grid = (Grid)splitter.Parent!;
            if (grid.ColumnDefinitions.Count != 3 || grid.ColumnDefinitions[0].MinWidth != 300 || grid.ColumnDefinitions[2].MinWidth != 380)
                throw new InvalidOperationException("STU-SPLIT: three columns with 300/380 minimum widths required.");
            if (!(Math.Abs(studio.StudioSplitRatio - DisplayPreferences.DefaultStudioSplitRatio) <= 1e-9))
                throw new InvalidOperationException($"STU-SPLIT: default ratio 0.38, got {studio.StudioSplitRatio}.");
            studio.UpdateLayout();
            if (studio.IsSidePaneCollapsed)
                throw new InvalidOperationException("STU-SPLIT: at 38% of 1280 px the viewer is wide enough for the side pane.");

            var saved = new List<(double Ratio, string Layout)>();
            studio.OnStudioLayoutChanged = (r, l) => saved.Add((r, l));
            studio.ToggleWidePrompt();
            studio.UpdateLayout();
            if (!(Math.Abs(studio.StudioSplitRatio - 0.60) <= 1e-9))
                throw new InvalidOperationException($"STU-SPLIT: the wide toggle sets 60%, got {studio.StudioSplitRatio}.");
            if (!studio.IsSidePaneCollapsed)
                throw new InvalidOperationException("STU-SPLIT: a viewer under 640 px must auto-collapse the side pane.");
            if (!(studio.Viewport.Bounds.Width >= 300))
                throw new InvalidOperationException($"STU-SPLIT: the viewport is crushed ({studio.Viewport.Bounds.Width:0} px).");
            studio.ToggleWidePrompt();
            if (!(Math.Abs(studio.StudioSplitRatio - 0.38) <= 1e-9))
                throw new InvalidOperationException("STU-SPLIT: the wide toggle returns to 38%.");
            studio.SetStudioSplitRatio(0.9);
            if (!(Math.Abs(studio.StudioSplitRatio - 0.75) <= 1e-9))
                throw new InvalidOperationException($"STU-SPLIT: the ratio clamps to 0.75, got {studio.StudioSplitRatio}.");
            splitter.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
            if (!(Math.Abs(studio.StudioSplitRatio - 0.38) <= 1e-9))
                throw new InvalidOperationException("STU-SPLIT: a double-click on the splitter resets to 38%.");
            if (saved.Count < 3 || !(Math.Abs(saved[^1].Ratio - 0.38) <= 1e-9) || saved[^1].Layout != DisplayPreferences.PromptLayoutInline)
                throw new InvalidOperationException($"STU-SPLIT: every ratio change reports the layout to persist ({saved.Count}).");

            studio.UpdateLayout();
            var chip = studio.FindControl<ToggleButton>("SidePaneToggleChip")!;
            chip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, studio);
            if (!studio.IsSidePaneCollapsed)
                throw new InvalidOperationException("STU-SPLIT: the chip collapses the side pane.");
            chip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, studio);
            if (studio.IsSidePaneCollapsed)
                throw new InvalidOperationException("STU-SPLIT: the chip opens the side pane again.");

            studio.ApplyStudioLayout(0.5, DisplayPreferences.PromptLayoutInline);
            if (!(Math.Abs(studio.StudioSplitRatio - 0.5) <= 1e-9))
                throw new InvalidOperationException("STU-SPLIT: a restored ratio applies.");
        }
        finally
        {
            window.Close();
        }
    }

    // ---------------------------------------------------------------- Ruling 356 STU-STREAM

    private static void CheckStuStreamPromptLayouts()
    {
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView { Width = 1280, Height = 800 };
        var window = new Window { Content = studio, Width = 1280, Height = 800 };
        studio.BindController(controller);
        window.Show();
        Settle();
        try
        {
            var prompt = studio.FindControl<StackPanel>("LiveTailPrompt")!;
            var inlineHost = studio.FindControl<Panel>("CliBufferStack")!;
            var dockedHost = studio.FindControl<Border>("DockedPromptHost")!;
            if (studio.PromptLayout != DisplayPreferences.PromptLayoutInline || !ReferenceEquals(prompt.Parent, inlineHost))
                throw new InvalidOperationException("STU-STREAM: inline is the default and the prompt is the stream's tail.");
            if (!double.IsPositiveInfinity(studio.CommandInput.MaxHeight))
                throw new InvalidOperationException($"STU-STREAM: inline input is uncapped, got MaxHeight {studio.CommandInput.MaxHeight}.");

            string draft = string.Join("\n", Enumerable.Range(1, 42).Select(i => $"line {i} of a long brief"));
            studio.CommandInput.Text = draft;
            studio.CommandInput.Focus();
            Settle();
            studio.CommandInput.SelectionStart = 10;
            studio.CommandInput.SelectionEnd = 25;
            var input = studio.CommandInput;
            var toggle = studio.FindControl<Button>("PromptLayoutToggleButton")!;
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, studio);
            if (studio.PromptLayout != DisplayPreferences.PromptLayoutDocked || !ReferenceEquals(prompt.Parent, dockedHost))
                throw new InvalidOperationException("STU-STREAM: docked moves the one prompt into the docked host.");
            if (!ReferenceEquals(input, studio.CommandInput) || input.Text != draft || input.SelectionStart != 10 || input.SelectionEnd != 25)
                throw new InvalidOperationException($"STU-STREAM: the toggle is lossless (sel {input.SelectionStart}-{input.SelectionEnd}).");
            if (studio.GetLogicalDescendants().OfType<TextBox>().Count(t => t.Name == "CommandInputBox") != 1)
                throw new InvalidOperationException("STU-STREAM: exactly one command input exists (DM7).");
            WaitForCondition(() => input.IsFocused, "focus kept across the toggle");
            if (!double.IsFinite(input.MaxHeight) || !(input.MaxHeight <= 0.45 * 800 + 1))
                throw new InvalidOperationException($"STU-STREAM: docked input grows to 45% of the pane at most, got {input.MaxHeight}.");

            var layout = Wait(studio.ExecuteCommandAsync("/layout inline"));
            Settle();
            if (!layout.Succeeded || studio.PromptLayout != DisplayPreferences.PromptLayoutInline || !ReferenceEquals(prompt.Parent, inlineHost) || input.Text != draft)
                throw new InvalidOperationException($"STU-STREAM: /layout inline returns the prompt losslessly ({layout.ReceiptLine}).");
            if (!studio.IsSlashCommandListed("/layout"))
                throw new InvalidOperationException("STU-STREAM: /layout must be in the slash palette.");

            // Append-only stream: a new entry keeps every rendered block and adds one.
            input.Text = "";
            Wait(studio.ExecuteCommandAsync("/slice 0.38"));
            var stream = studio.FindControl<StackPanel>("StreamItemsPanel")!;
            var firstBlock = stream.Children[0];
            int before = stream.Children.Count;
            Wait(studio.ExecuteCommandAsync("/slice 0.5"));
            if (!ReferenceEquals(stream.Children[0], firstBlock) || stream.Children.Count != before + 1)
                throw new InvalidOperationException($"STU-STREAM: the stream must append, not rebuild ({before} -> {stream.Children.Count}).");
            if (!stream.GetLogicalDescendants().OfType<SelectableTextBlock>().Any())
                throw new InvalidOperationException("STU-STREAM: transcript text must be selectable.");

            // Tail lock (Ruling 359): a stream read at its tail follows new entries; scrolled up, it keeps the reader's place.
            var scroller = studio.StreamScrollViewer;
            for (int i = 0; i < 40 && scroller.Extent.Height <= scroller.Viewport.Height + 200; i++)
            {
                Wait(studio.ExecuteCommandAsync(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"/slice 0.{10 + i % 80:00}")));
                studio.UpdateLayout();
            }
            if (!(scroller.Extent.Height > scroller.Viewport.Height + 200))
                throw new InvalidOperationException("STU-STREAM: the stream must overflow its viewport for the tail-lock check.");
            // A finite offset at the tail (ScrollToEnd stores an unbounded offset that follows the extent by itself).
            scroller.Offset = new Vector(0, scroller.Extent.Height - scroller.Viewport.Height);
            WaitForCondition(() => TailGap(scroller) <= 2.0, "the reader at the tail");
            Wait(studio.ExecuteCommandAsync("/slice 0.41"));
            WaitForCondition(() => { studio.UpdateLayout(); return TailGap(scroller) <= 2.0; }, "the tail lock following a new entry (laid out)");
            scroller.Offset = new Vector(0, 0);
            Settle();
            Wait(studio.ExecuteCommandAsync("/slice 0.42"));
            studio.UpdateLayout();
            Settle();
            if (!(scroller.Offset.Y <= 1.0) || !studio.IsJumpTailVisible)
                throw new InvalidOperationException($"STU-STREAM: scrolled up, the stream keeps its place (offset {scroller.Offset.Y:0.0}, jump {studio.IsJumpTailVisible}).");

            // Inline caret tracking (Ruling 359): a 60-line draft grows the one input with no nested scrollbar, and the outer buffer
            // follows the caret to the end and back to the start.
            scroller.Offset = new Vector(0, 0);
            Settle();
            input.Focus();
            string tall = string.Join("\n", Enumerable.Range(1, 60).Select(i => $"caret line {i}"));
            input.Text = tall;
            input.CaretIndex = tall.Length;
            try { WaitForCondition(() => CaretRowVisible(input, scroller, atEnd: true), "the caret's last line in view"); }
            catch (TimeoutException)
            {
                var at = input.TranslatePoint(new Point(0, input.Bounds.Height - 4), (Visual)scroller.Content!);
                throw new InvalidOperationException($"STU-STREAM: the caret's last line is out of view (focused {input.IsFocused}, caret {input.CaretIndex}, " +
                    $"input {input.Bounds.Height:0} px, row at {at?.Y:0}, offset {scroller.Offset.Y:0}, extent {scroller.Extent.Height:0}, viewport {scroller.Viewport.Height:0}, " +
                    $"stack {inlineHost.Bounds.Height:0}/{inlineHost.DesiredSize.Height:0}, prompt {prompt.Bounds.Y:0}+{prompt.Bounds.Height:0}, input desired {input.DesiredSize.Height:0}).");
            }
            var inner = input.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
            if (inner is not null && !(inner.Extent.Height <= inner.Viewport.Height + 1.0))
                throw new InvalidOperationException($"STU-STREAM: inline input shows a nested scroll ({inner.Extent.Height:0} > {inner.Viewport.Height:0}).");
            input.CaretIndex = 0;
            WaitForCondition(() => CaretRowVisible(input, scroller, atEnd: false), "the caret's first line in view");
            input.Text = "";
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckCommandTableAndReflection()
    {
        var row = CommandTable.Rows.SingleOrDefault(r => r.Id == "view.studio.toggle")
            ?? throw new InvalidOperationException("CommandTable missing 'view.studio.toggle'.");
        if (row.Modal)
            throw new InvalidOperationException("view.studio.toggle must have Modal == false.");
        if (!string.Equals(row.Gesture, "Ctrl+\\", StringComparison.Ordinal))
            throw new InvalidOperationException($"view.studio.toggle expected Gesture 'Ctrl+\\', got '{row.Gesture}'.");
        if (!string.Equals(row.Menu, "View", StringComparison.Ordinal))
            throw new InvalidOperationException($"view.studio.toggle expected Menu 'View', got '{row.Menu}'.");
        if (!ShellHost.IsPaneCommand("view.studio.toggle"))
            throw new InvalidOperationException("ShellHost.IsPaneCommand must recognize 'view.studio.toggle'.");

        var ctor = typeof(StudioWorkspaceView).GetConstructor(Type.EmptyTypes);
        if (ctor is null || !ctor.IsPublic)
            throw new InvalidOperationException("StudioWorkspaceView must expose a public parameterless constructor (AVLN3001).");

        var events = typeof(StudioWorkspaceView).GetEvents(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
        if (events.Length > 0)
            throw new InvalidOperationException($"StudioWorkspaceView declares {events.Length} C# event(s); use Action<...>? callbacks instead.");
    }

    private static void CheckStartupDefaultAndMountBudget()
    {
        // 1. Default test construction (Ruling 328 TA-2) MUST keep the 7-area Manual Workbench active
        //    and MUST keep StudioView lazy (zero eager XAML parse or background physics threads).
        var manualWin = new MainWindow(null);
        try
        {
            if (manualWin.IsStudioActive)
                throw new InvalidOperationException("Default new MainWindow(null) must keep Manual Workbench active (Ruling 328 TA-2).");
            if (!manualWin.Shell.DockHost.IsVisible)
                throw new InvalidOperationException("Default new MainWindow(null) must show DockHost.");
            if (manualWin.Shell.HasStudioView)
                throw new InvalidOperationException("Default new MainWindow(null) must keep StudioView lazy until Studio mode is activated.");
        }
        finally
        {
            manualWin.Close();
        }

        // 2. Warm up once (including template Measure/Arrange), then measure Studio surface mount latency (<= 200 ms budget) and verify startInStudio: true.
        var warmup = new MainWindow(null, startInStudio: true) { Width = 1280, Height = 800 };
        warmup.Measure(new Size(1280, 800));
        warmup.Arrange(new Rect(0, 0, 1280, 800));
        warmup.Close();

        var studioMountClock = Stopwatch.StartNew();
        using var mountController = new WorkbenchController();
        var mountedStudio = new StudioWorkspaceView { Width = 1280, Height = 800 };
        mountedStudio.BindController(mountController);
        mountedStudio.Measure(new Size(1280, 800));
        mountedStudio.Arrange(new Rect(0, 0, 1280, 800));
        studioMountClock.Stop();
        Console.WriteLine($"MEASURE StudioDesktop_StudioSurfaceMountMs={studioMountClock.Elapsed.TotalMilliseconds:F2}");

        var windowClock = Stopwatch.StartNew();
        var studioWin = new MainWindow(null, startInStudio: true) { Width = 1280, Height = 800 };
        studioWin.Measure(new Size(1280, 800));
        studioWin.Arrange(new Rect(0, 0, 1280, 800));
        windowClock.Stop();
        Console.WriteLine($"MEASURE StudioDesktop_WindowMountMs={windowClock.Elapsed.TotalMilliseconds:F2}");

        try
        {
            if (!studioWin.IsStudioActive)
                throw new InvalidOperationException("new MainWindow(null, startInStudio: true) did not activate Studio.");
            if (!studioWin.StudioView.IsVisible || studioWin.Shell.DockHost.IsVisible || studioWin.Shell.ActivityRail.IsVisible)
                throw new InvalidOperationException("Studio mount did not hide DockHost/ActivityRail or show StudioView.");
            LaptopChecks.Budget("Studio mount", studioMountClock.Elapsed.TotalMilliseconds, 200);
        }
        finally
        {
            studioWin.Close();
        }
    }

    private static void CheckToggleSharedEditAndUndo()
    {
        var window = new MainWindow(null, startInStudio: true) { Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle();

            var controller = window.Shell.Controller;
            var studio = window.StudioView;

            // Open example foil & capture initial span
            Wait(controller.OpenExampleAsync());
            Settle();
            studio.SyncFromController();
            double initialSpanMm = (controller.Estimates?.SpanMeters ?? throw new InvalidOperationException("No initial estimates.")) * 1000.0;
            double targetSpanMm = Math.Round(initialSpanMm + 40.0);

            // Execute Studio /edit span command through shared controller
            var editOutcome = Wait(studio.ExecuteCommandAsync($"/edit span {targetSpanMm:0}mm"));
            Settle();
            if (!editOutcome.Succeeded || !editOutcome.MutatedGeometry)
                throw new InvalidOperationException($"Studio /edit span failed: {editOutcome.ReceiptLine}");

            double editedSpanMm = (controller.Estimates?.SpanMeters ?? 0.0) * 1000.0;
            if (!(Math.Abs(editedSpanMm - targetSpanMm) <= 2.0))
                throw new InvalidOperationException($"Studio /edit span did not update controller span (expected ~{targetSpanMm:0} mm, got {editedSpanMm:0.0} mm).");
            if (!controller.CanUndo)
                throw new InvalidOperationException("Controller.CanUndo must be true after Studio /edit.");

            // Warm up toggle once, then measure three warmed Ctrl+\ Studio -> Manual Workbench (< 50 ms)
            PressKey(window, Key.OemPipe, KeyModifiers.Control);
            Settle();
            PressKey(window, Key.OemPipe, KeyModifiers.Control);
            Settle();

            var toManualMs = new double[3];
            for (int trial = 0; trial < 3; trial++)
            {
                if (trial > 0)
                {
                    PressKey(window, Key.OemPipe, KeyModifiers.Control);
                    Settle();
                }
                var clock = Stopwatch.StartNew();
                PressKey(window, Key.OemPipe, KeyModifiers.Control);
                clock.Stop();
                Settle();
                toManualMs[trial] = clock.Elapsed.TotalMilliseconds;
            }

            if (window.IsStudioActive || !window.Shell.DockHost.IsVisible)
                throw new InvalidOperationException("Ctrl+\\ did not switch from Studio to Manual Workbench.");
            LaptopChecks.MedianBudget("warm toggle to Manual Workbench", toManualMs, 50, orEqual: true);

            // Manual Workbench PropertiesPane reflects the Studio edit on the shared controller
            double manualSpanMm = (window.Shell.Controller.Estimates?.SpanMeters ?? 0.0) * 1000.0;
            if (!(Math.Abs(manualSpanMm - targetSpanMm) <= 2.0))
                throw new InvalidOperationException($"Manual Workbench did not see Studio span edit (got {manualSpanMm:0.0} mm).");

            // Shared Ctrl+Z Undo reverts the Studio edit
            window.Shell.ModelView.PlanCanvas.Focus();
            Settle();
            PressKey(window, Key.Z, KeyModifiers.Control);
            Settle();
            double undoneSpanMm = (controller.Estimates?.SpanMeters ?? 0.0) * 1000.0;
            if (!(Math.Abs(undoneSpanMm - initialSpanMm) <= 2.0))
                throw new InvalidOperationException($"Shared Ctrl+Z Undo did not revert span to {initialSpanMm:0.0} mm (got {undoneSpanMm:0.0} mm).");

            // UX-STU-2: Manual Workbench edit while outside Studio must appear as a 1-line CLI receipt when returning to Studio
            double manualEditedSpanMm = Math.Round(initialSpanMm + 25.0);
            int entriesBeforeManual = studio.StreamEntries.Count;
            controller.ApplySpan($"{manualEditedSpanMm:0}");
            Settle();

            // The first toggle after the edit has its own check (CheckFirstToggleAfterEdit). Then measure three warm Ctrl+\ back to Studio (< 50 ms)
            PressKey(window, Key.OemPipe, KeyModifiers.Control);
            Settle();
            var toStudioMs = new double[3];
            for (int trial = 0; trial < 3; trial++)
            {
                PressKey(window, Key.OemPipe, KeyModifiers.Control);
                Settle();
                var clock = Stopwatch.StartNew();
                PressKey(window, Key.OemPipe, KeyModifiers.Control);
                clock.Stop();
                Settle();
                toStudioMs[trial] = clock.Elapsed.TotalMilliseconds;
            }

            if (!window.IsStudioActive || !window.StudioView.IsVisible)
                throw new InvalidOperationException("Second Ctrl+\\ did not return to CFD Studio.");
            LaptopChecks.MedianBudget("warm toggle to Studio", toStudioMs, 50, orEqual: true);
            if (studio.StreamEntries.Count <= entriesBeforeManual ||
                !studio.StreamEntries.Any(e => e.Kind == "manual-edit"))
                throw new InvalidOperationException("Manual Workbench edit did not append a 1-line CLI receipt upon returning to Studio (UX-STU-2).");

            // In-Studio Ctrl+Z while CommandInput has focus and is empty must undo the geometry edit
            studio.CommandInput.Text = "";
            studio.CommandInput.Focus();
            Settle();
            PressKey(window, Key.Z, KeyModifiers.Control);
            Settle();
            double afterStudioCtrlZMm = (controller.Estimates?.SpanMeters ?? 0.0) * 1000.0;
            if (!(Math.Abs(afterStudioCtrlZMm - initialSpanMm) <= 2.0))
                throw new InvalidOperationException($"In-Studio Ctrl+Z with empty CommandInput did not undo manual edit back to {initialSpanMm:0.0} mm (got {afterStudioCtrlZMm:0.0} mm).");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The way back to Studio after an edit in the Manual Workbench: 1.1 to 1.9 s against 50 ms (GV r3j, 2026-12-31). The best of three toggles hid it.</summary>
    private static void CheckFirstToggleAfterEdit()
    {
        var window = new MainWindow(null, startInStudio: true) { Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle();
            var controller = window.Shell.Controller;
            Wait(controller.OpenExampleAsync());
            Settle();
            window.StudioView.SyncFromController();
            for (int press = 0; press < 3; press++)   // there, back and there: only the edit is new
            {
                PressKey(window, Key.OemPipe, KeyModifiers.Control);
                Settle();
            }
            if (window.IsStudioActive) throw new InvalidOperationException("The Manual Workbench is not open before the edit.");
            int entries = window.StudioView.StreamEntries.Count;
            controller.ApplySpan($"{Math.Round(controller.Estimates!.SpanMeters * 1000 + 25):0}");
            Settle();
            var clock = Stopwatch.StartNew();
            PressKey(window, Key.OemPipe, KeyModifiers.Control);
            clock.Stop();
            Settle();
            if (!window.IsStudioActive || window.StudioView.StreamEntries.Count <= entries)
                throw new InvalidOperationException("The toggle did not bring the edit back to Studio.");
            LaptopChecks.KnownMiss("first toggle to Studio after an edit", clock.Elapsed.TotalMilliseconds, 50, 3000,
                "measured 1.1 to 2.1 s, repair open: BA-02, Ruling 442 D2");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckNineStatesByThreeThemes()
    {
        ThemeVariant[] themes = [ThemeVariant.Dark, ThemeVariant.Light, NativeReviewThemes.HighContrast];
        StudioUxState[] states = Enum.GetValues<StudioUxState>();
        if (states.Length != 9)
            throw new InvalidOperationException($"Expected 9 StudioUxState values, found {states.Length}.");

        var bundle = BuildSampleFlowBundle();
        using var controller = new WorkbenchController();
        Wait(controller.OpenExampleAsync());

        var studio = new StudioWorkspaceView { Width = 1120, Height = 720 };
        studio.BindController(controller);
        studio.LoadFlowBundle(bundle);

        var hostWindow = new Window
        {
            Width = 1120,
            Height = 720,
            Content = studio
        };

        try
        {
            foreach (var theme in themes)
            {
                hostWindow.RequestedThemeVariant = theme;
                foreach (var state in states)
                {
                    studio.SetUxState(state);
                    hostWindow.Measure(new Size(1120, 720));
                    hostWindow.Arrange(new Rect(0, 0, 1120, 720));
                    using var rtb = new RenderTargetBitmap(new PixelSize(1120, 720), new Vector(96, 96));
                    rtb.Render(studio);
                    if (studio.UxState != state)
                        throw new InvalidOperationException($"SetUxState({state}) under theme {theme} left UxState={studio.UxState}.");
                    if (studio.Viewport.RenderError is not null)
                        throw new InvalidOperationException($"Viewport RenderError={studio.Viewport.RenderError} in state {state} / theme {theme}.");
                }
            }
        }
        finally
        {
            hostWindow.Close();
        }
    }

    private static void CheckSliceSyncAndCameraPresets()
    {
        var bundle = BuildSampleFlowBundle();
        var studio = new StudioWorkspaceView { Width = 1120, Height = 720 };
        studio.Measure(new Size(1120, 720));
        studio.Arrange(new Rect(0, 0, 1120, 720));
        studio.LoadFlowBundle(bundle);

        // Preset buttons: Root 0.00, Peak 0.38, Tip 0.85
        studio.SetSliceEta(0.00);
        if (!(Math.Abs(studio.Viewport.SliceEta - 0.00) <= 1e-4) || !(Math.Abs(studio.SliceSlider.Value - 0.00) <= 1e-4))
            throw new InvalidOperationException("Root 0.00 slice did not sync viewport and slider.");
        if (!studio.ActiveSliceMetricsText.Contains("Station", StringComparison.Ordinal))
            throw new InvalidOperationException($"Section Slice card did not show FlowSectionSlice metrics: '{studio.ActiveSliceMetricsText}'.");

        studio.SetSliceEta(0.38);
        if (!(Math.Abs(studio.Viewport.SliceEta - 0.38) <= 1e-4) || !(Math.Abs(studio.SliceSlider.Value - 0.38) <= 1e-4))
            throw new InvalidOperationException("Peak 0.38 slice did not sync viewport and slider.");

        studio.SetSliceEta(0.85);
        if (!(Math.Abs(studio.Viewport.SliceEta - 0.85) <= 1e-4) || !(Math.Abs(studio.SliceSlider.Value - 0.85) <= 1e-4))
            throw new InvalidOperationException("Tip 0.85 slice did not sync viewport and slider.");

        // Slider -> Viewport direction
        studio.SliceSlider.Value = -0.42;
        if (!(Math.Abs(studio.Viewport.SliceEta - (-0.42)) <= 1e-4))
            throw new InvalidOperationException($"Slider -> Viewport sync failed: viewport SliceEta={studio.Viewport.SliceEta:F4}.");

        // Viewport -> Slider direction (simulating 3D handle drag or keyboard nudge)
        studio.Viewport.SetSliceEta(0.62, notify: true);
        if (!(Math.Abs(studio.SliceSlider.Value - 0.62) <= 1e-4))
            throw new InvalidOperationException($"Viewport -> Slider sync failed: slider={studio.SliceSlider.Value:F4}.");

        // Continuous FlowArtifactExtractor.SliceAt over a real 3-preset bundle (0.00, 0.38, 0.85):
        // port drag to -0.50 must cut at -0.50 (NOT snap to +0.00 Root!) in both Slice card and Table.
        var threeSliceBundle = BuildSampleFlowBundle(presetOnlySlices: true);
        studio.LoadFlowBundle(threeSliceBundle);
        studio.SetSliceEta(-0.50);
        if (!studio.ActiveSliceMetricsText.Contains("-0.50", StringComparison.Ordinal))
            throw new InvalidOperationException($"Continuous slice cut at -0.50 snapped instead of cutting: '{studio.ActiveSliceMetricsText}'.");
        studio.SetRightSurface(StudioRightSurface.Table);
        studio.Measure(new Size(1120, 720));
        studio.Arrange(new Rect(0, 0, 1120, 720));
        string tableCopy = string.Join("\n", studio.CollectRenderedCopy());
        if (!tableCopy.Contains("-0.50", StringComparison.Ordinal))
            throw new InvalidOperationException("Accessible Table did not reflect continuous FlowArtifactExtractor.SliceAt(-0.50).");
        studio.SetRightSurface(StudioRightSurface.Flow3D);

        // /flow shear syncs Wall Shear toggle and StudioFlowFieldMode.WallShear
        var flowShearOutcome = Wait(studio.ExecuteCommandAsync("/flow shear"));
        if (!flowShearOutcome.Succeeded || studio.Viewport.FieldMode != StudioFlowFieldMode.WallShear || !studio.IsWallShearSelected)
            throw new InvalidOperationException("'/flow shear' did not switch FlowViewport to WallShear and check LayerWallShearToggle.");

        // All 5 camera presets
        StudioCameraPreset[] presets =
        [
            StudioCameraPreset.Iso,
            StudioCameraPreset.Top,
            StudioCameraPreset.Side,
            StudioCameraPreset.Front,
            StudioCameraPreset.Back
        ];
        foreach (var preset in presets)
        {
            studio.SetCameraPreset(preset);
            if (studio.Viewport.CameraPreset != preset)
                throw new InvalidOperationException($"Camera preset {preset} did not propagate to FlowViewport (got {studio.Viewport.CameraPreset}).");
        }
    }

    private static void CheckVerdictAndCopyHygiene()
    {
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView { Width = 1120, Height = 720 };
        studio.BindController(controller);

        // Seed wing via Studio command so FoilReq + local eval + stiffness sizing are populated
        var seedOutcome = Wait(studio.ExecuteCommandAsync("/seed wingfoil-race"));
        if (!seedOutcome.Succeeded)
            throw new InvalidOperationException($"Studio /seed failed: {seedOutcome.ReceiptLine}");
        if (studio.ActiveFoilReq is null)
            throw new InvalidOperationException("ActiveFoilReq must be non-null (valid FoilReq 2.0 default).");
        WaitIdle(controller, studio);   // the verdict and its sizing are worked out beside the window
        if (studio.LatestLocalEvaluation?.Stiffness is null)
            throw new InvalidOperationException("LatestLocalEvaluation.Stiffness must be populated after /seed with FoilReq 2.0 stiffness block.");
        if (studio.Viewport.StiffnessGhost is null)
            throw new InvalidOperationException("Viewport.StiffnessGhost must be populated after /seed.");

        // Load flow bundle with shear reversal & hotspot pin to populate local vs CFD delta + Next Actions
        var bundle = BuildSampleFlowBundle(surfaceHash: controller.Inspection!.Authored.Binding.SurfaceHash);
        studio.LoadFlowBundle(bundle);
        var verdictOutcome = Wait(studio.ExecuteCommandAsync("/verdict"));
        if (!verdictOutcome.Succeeded || studio.ActiveRightSurface != StudioRightSurface.Verdict)
            throw new InvalidOperationException("Studio /verdict did not activate Verdict surface.");

        WaitIdle(controller, studio);   // the local estimate at the point of the 3D run comes beside the window too
        var narrative = studio.LatestNarrative ?? throw new InvalidOperationException("LatestNarrative was null after /verdict.");
        if (string.IsNullOrWhiteSpace(narrative.DesignIntentRecap))
            throw new InvalidOperationException("Verdict missing Part 1 Original Intent.");
        // The wide strips of this wing are above the Reynolds range at the Studio's fixed speed: the local side says so, beside its point, and there is no delta.
        var glide = narrative.GoalEvaluations.Single(g => g.GoalName == "Glide efficiency (L/D)");
        if (glide.CfdValueDisplay is null || glide.DiscrepancyDisplay is not null || glide.LocalValueDisplay is not { } localGlide ||
            !System.Text.RegularExpressions.Regex.IsMatch(localGlide, @"^Not assessed: a part of the wing has no section drag, because .+ \(\d+\.\d kn, [+-]\d+\.\d°, \d+ °C water\)$"))
            throw new InvalidOperationException($"The verdict puts the local L/D beside the 3D one, or says why it is not assessed: {glide}");
        if (narrative.ProposedNextActions.Count == 0)
            throw new InvalidOperationException("Verdict missing Part 3 Proposed Next Actions.");

        // Measure and render across all 3 surfaces and collect all user-visible text for hygiene sweep
        var allText = new List<string>();
        foreach (var surface in new[] { StudioRightSurface.Flow3D, StudioRightSurface.Table, StudioRightSurface.Verdict })
        {
            studio.SetRightSurface(surface);
            studio.Measure(new Size(1120, 720));
            studio.Arrange(new Rect(0, 0, 1120, 720));
            allText.AddRange(studio.CollectRenderedCopy());
        }

        // Verify Ruling 329 D1 disclosure is present in rendered Studio copy
        string joined = string.Join("\n", allText);
        if (!joined.Contains("inferred", StringComparison.OrdinalIgnoreCase) ||
            !joined.Contains("sizing estimate", StringComparison.OrdinalIgnoreCase) ||
            !joined.Contains("sign-off", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Rendered Studio copy missing mandatory Ruling 329 D1 inferred sizing / sign-off disclosure.");

        // Verify LAB-01 and FR-020 hygiene across every rendered string
        var violations = new List<string>();
        foreach (string line in allText)
        {
            var labMatch = Lab01BannedRegex.Match(line);
            if (labMatch.Success)
                violations.Add($"LAB-01 banned word '{labMatch.Value}' in \"{line}\"");
            var labCheck = Lab01CopyLint.CheckText(line);
            if (!labCheck.Passed)
                violations.Add($"Lab01CopyLint failed ({labCheck.Violations[0].Rule}: {labCheck.Violations[0].Snippet}) in \"{line}\"");
            string cleaned = line.Replace("UTF-8", "", StringComparison.Ordinal).Replace("SHA-256", "", StringComparison.Ordinal);
            var idMatch = Fr020InternalIdRegex.Match(cleaned);
            if (idMatch.Success)
                violations.Add($"FR-020 internal ID '{idMatch.Value}' in \"{line}\"");
            if (line.Contains("Grill-Me", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("Accepted source bytes", StringComparison.OrdinalIgnoreCase))
                violations.Add($"FR-020 internal jargon in \"{line}\"");
        }
        if (violations.Count > 0)
            throw new InvalidOperationException("Studio rendered copy hygiene failures:\n  " + string.Join("\n  ", violations));

        // Verify clicking / dispatching first Proposed Next Action executes on WorkbenchController
        var firstEditAction = narrative.ProposedNextActions.First(a => a.Command.StartsWith("/edit", StringComparison.Ordinal));
        string hashBefore = controller.Inspection!.Authored.Binding.SurfaceHash ?? "";
        var applyOutcome = Wait(studio.ExecuteCommandAsync(firstEditAction.Command));
        if (!applyOutcome.Succeeded || !applyOutcome.MutatedGeometry)
            throw new InvalidOperationException($"Proposed Next Action '{firstEditAction.Command}' failed: {applyOutcome.ReceiptLine}");
        if (string.Equals(controller.Inspection!.Authored.Binding.SurfaceHash ?? "", hashBefore, StringComparison.Ordinal))
            throw new InvalidOperationException($"Proposed Next Action '{firstEditAction.Command}' did not change SurfaceHash.");

        // The missing drag says why in the receipt of /analyze and in the goal row of the table.
        var silent = new List<string>();
        // The local verdict is at a speed of the brief now, so the brief states one at which the wide strips have no drag.
        const string noDragStated = "Not assessed at 25 kn: the drag data does not cover part of the wing at this speed";
        Wait(studio.ExecuteCommandAsync("/wing brief 90 kg rider, 25 kn"));
        WaitIdle(controller, studio);
        string receipt = Wait(studio.ExecuteCommandAsync("/analyze")).ReceiptLine;
        if (!receipt.Contains("Drag " + noDragStated, StringComparison.Ordinal)) silent.Add("/analyze: " + receipt);
        studio.SetRightSurface(StudioRightSurface.Table);
        string[] rows = [.. studio.FindControl<Panel>("TableComparisonRows")!.Children.Select(r => string.Join(" ", r.GetSelfAndLogicalDescendants().OfType<TextBlock>().Select(b => b.Text)))];
        if (!rows.Any(r => r.StartsWith("Glide efficiency (L/D)", StringComparison.Ordinal) && r.Contains(noDragStated, StringComparison.Ordinal)))
            silent.Add("the goal row: " + string.Join(" / ", rows));
        if (silent.Count > 0) throw new InvalidOperationException("a missing drag does not say why in " + string.Join(" | ", silent));
    }

    private static void CheckPaletteGrillingLiveRunAndPersistence()
    {
        string tempDir = TestTemp.NewDirectory("cfdw-studio-desktop-");
        string projectPath = Path.Combine(tempDir, "studio-roundtrip.cfdw.json");

        try
        {
            using (var controller = new WorkbenchController())
            {
                var studio = new StudioWorkspaceView { Width = 1120, Height = 720 };
                studio.BindController(controller);

                // 1. Live / command autocomplete palette
                studio.CommandInput.Text = "/";
                if (!studio.IsSlashPaletteOpen)
                    throw new InvalidOperationException("Typing '/' did not open the slash-command autocomplete palette.");
                studio.CommandInput.Text = "";
                if (studio.IsSlashPaletteOpen)
                    throw new InvalidOperationException("Clearing input did not close the slash-command palette.");

                // 2. Stage 1 FoilReq 2.0 grilling must populate ActiveFoilReq + provenance rows + clickable options
                var grillOut = Wait(studio.ExecuteCommandAsync("/grill"));
                if (!grillOut.Succeeded || studio.UxState != StudioUxState.Grilling)
                    throw new InvalidOperationException("'/grill' did not open Stage 1 Grilling state.");
                if (studio.ActiveFoilReq is null || studio.Stage1ProvenanceCount == 0 || studio.Stage1OptionCount == 0)
                    throw new InvalidOperationException(
                        $"Stage 1 /grill failed to populate brief card (ActiveFoilReq={studio.ActiveFoilReq is not null}, provenance={studio.Stage1ProvenanceCount}, options={studio.Stage1OptionCount}).");

                // 3. Seed + Stage 2 SimReq 1.0 grilling + P3 compile/M4 gate
                var seedOut = Wait(studio.ExecuteCommandAsync("/seed wingfoil-race"));
                if (!seedOut.Succeeded)
                    throw new InvalidOperationException($"Seed failed: {seedOut.ReceiptLine}");

                var solveOut = Wait(studio.ExecuteCommandAsync("/solve"));
                if (!solveOut.Succeeded || studio.UxState != StudioUxState.CfdGrilling)
                    throw new InvalidOperationException("'/solve' did not open Stage 2 SimReq grilling state.");

                var answerOut = Wait(studio.ExecuteCommandAsync("25 kn holding 90 kg at 45 cm depth in salt water at 15 C"));
                if (!answerOut.Succeeded || studio.ActiveSimReqStep?.Ready != true)
                    throw new InvalidOperationException($"SimReq grilling did not settle ready: {answerOut.ReceiptLine}");

                // Without a solver the confirmed setup stays confirmed (P3 = Met), the answer says why nothing runs, and Studio is not Running.
                controller.CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing);
                var confirmOk = Wait(studio.ConfirmSimReqSetupAsync());
                if (confirmOk.Succeeded || confirmOk.RefusalCode != "STU-SOLVER-UNAVAILABLE" || !confirmOk.ReceiptLine.Contains("Solver setup", StringComparison.Ordinal))
                    throw new InvalidOperationException($"A confirm without a solver must say what to do: {confirmOk.ReceiptLine}");
                if (studio.UxState == StudioUxState.Running)
                    throw new InvalidOperationException("ConfirmSimReqSetup must not show Running when nothing runs.");
                var p3AfterConfirm = studio.LatestProofState?.Gates.Single(g => g.GateId == StudioProofGateIds.P3);
                if (p3AfterConfirm is null || p3AfterConfirm.Status != StudioProofStatus.Met)
                    throw new InvalidOperationException($"Expected P3 = Met after valid ConfirmSimReqSetup, got {p3AfterConfirm?.Status}.");

                // Mutating geometry makes the drafted SimReq stale: re-confirming must refuse cleanly without stamping P3 = Met.
                var driftEdit = Wait(studio.ExecuteCommandAsync("/edit washout -0.5deg"));
                if (!driftEdit.Succeeded)
                    throw new InvalidOperationException($"Drift edit failed: {driftEdit.ReceiptLine}");
                var confirmStale = Wait(studio.ConfirmSimReqSetupAsync());
                if (confirmStale.Succeeded)
                    throw new InvalidOperationException("ConfirmSimReqSetup must refuse stale SimReq after geometry moved.");
                var p3AfterStale = studio.LatestProofState?.Gates.Single(g => g.GateId == StudioProofGateIds.P3);
                if (p3AfterStale is { Status: StudioProofStatus.Met })
                    throw new InvalidOperationException("Stale ConfirmSimReqSetup must not leave P3 = Met.");

                // 4. Live Run Strip frame binding
                var tel = new FlowRunTelemetry(
                    "400", 400,
                    new Dictionary<string, double> { ["p"] = 3.2, ["Ux"] = 4.1 },
                    new Dictionary<string, double> { ["p"] = 1e-4, ["Ux"] = 1e-5 },
                    0.184, 0.0082, 0.0004, 0.00005, -0.00001, 0.12, 0.92, 0.64);
                var frame = new StudioStreamFrame(1, 14.5, "running", tel, null, null, "Iteration 400.");
                studio.ApplyStreamFrame(frame);
                if (studio.UxState != StudioUxState.Running)
                    throw new InvalidOperationException("ApplyStreamFrame did not transition Studio to Running state.");
                studio.StopLiveStream();
                if (studio.UxState == StudioUxState.Running)
                    throw new InvalidOperationException("StopLiveStream did not exit Running state.");

                // 5. Persist Envelope.Studio via WorkbenchController.SaveAsync
                var saveResult = Wait(controller.SaveAsync(projectPath));
                if (saveResult.Code != "OK")
                    throw new InvalidOperationException($"SaveAsync failed with code '{saveResult.Code}'.");
            }

            // 6. Reopen in a fresh controller & StudioWorkspaceView and verify Envelope.Studio restored
            using (var reopened = new WorkbenchController())
            {
                var openOutcome = Wait(reopened.OpenAsync(projectPath));
                if (openOutcome is not OpenOutcome.Opened)
                    throw new InvalidOperationException($"Reopen failed: {openOutcome}.");
                var persisted = reopened.ActiveSession.ReadStudioSession()
                    ?? throw new InvalidOperationException("Reopened .cfdw.json did not preserve Envelope.Studio.");
                if (persisted.Turns.Count == 0 || persisted.SimReqs.Count == 0)
                    throw new InvalidOperationException($"Restored Envelope.Studio missing turns/simreqs (turns={persisted.Turns.Count}, simreqs={persisted.SimReqs.Count}).");

                var restoredStudio = new StudioWorkspaceView();
                restoredStudio.BindController(reopened);
                if (restoredStudio.StreamEntries.Count == 0)
                    throw new InvalidOperationException("StudioWorkspaceView did not restore persisted turns from Envelope.Studio.");
            }
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private static void CheckContinuousTerminalPromptExperience()
    {
        var window = new MainWindow(null, startInStudio: true) { Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle();

            var studio = window.StudioView;
            var controller = window.Shell.Controller;
            studio.Measure(new Size(1280, 800));
            studio.Arrange(new Rect(0, 0, 1280, 800));
            Settle();

            // 1. UI-RENDERED-STATE: CommandInput is inline inside CliScrollViewer, accepts multi-line wrapped input,
            //    and carries verbatim DESIGN.md §14 watermark covered by CollectRenderedCopy().
            if (!studio.CommandInput.AcceptsReturn || studio.CommandInput.TextWrapping != Avalonia.Media.TextWrapping.Wrap)
                throw new InvalidOperationException("CommandInput must have AcceptsReturn=True and TextWrapping=Wrap.");
            if (!studio.CommandInput.GetVisualAncestors().Any(v => ReferenceEquals(v, studio.StreamScrollViewer)))
                throw new InvalidOperationException("CommandInput must live inside CliScrollViewer at the tail of the continuous buffer.");
            if (!string.Equals(studio.CommandInput.Watermark, StudioCopy.PromptWatermark, StringComparison.Ordinal))
                throw new InvalidOperationException($"CommandInput Watermark mismatch: got '{studio.CommandInput.Watermark}'.");
            if (!string.Equals(studio.TerminalStatus, StudioCopy.TerminalStatusIdle, StringComparison.Ordinal))
                throw new InvalidOperationException($"TerminalStatus idle mismatch: got '{studio.TerminalStatus}'.");

            studio.CommandInput.Focus();
            Settle();
            var partBorder = studio.CommandInput.GetVisualDescendants()
                .OfType<Border>()
                .FirstOrDefault(b => b.Name == "PART_BorderElement")
                ?? throw new InvalidOperationException("CommandInput template missing PART_BorderElement.");
            if (partBorder.BorderThickness != new Thickness(0))
                throw new InvalidOperationException($"TextBox.cli-prompt PART_BorderElement must be chromeless (BorderThickness=0), got {partBorder.BorderThickness}.");
            if (partBorder.Background is Avalonia.Media.ISolidColorBrush bgBrush && bgBrush.Color.A != 0)
                throw new InvalidOperationException($"TextBox.cli-prompt PART_BorderElement must have transparent background, got alpha={bgBrush.Color.A}.");

            // Verify CollectRenderedCopy inspects TextBox.Watermark and TextBox.Text.
            studio.CommandInput.Text = "draft prompt text";
            Settle();
            var renderedCopy = studio.CollectRenderedCopy();
            if (!renderedCopy.Contains(StudioCopy.PromptWatermark) || !renderedCopy.Contains("draft prompt text"))
                throw new InvalidOperationException("CollectRenderedCopy must include TextBox.Watermark and TextBox.Text.");
            if (!studio.TerminalStatus.StartsWith("1 line · 17 chars", StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected 1-line draft status, got '{studio.TerminalStatus}'.");

            // 2. Zero 4-sided bordered boxes inside CliScrollViewer and zero Border.prop-rule dividers between turns.
            var fourSidedBoxes = studio.StreamScrollViewer.GetVisualDescendants()
                .OfType<Border>()
                .Where(b => b.BorderThickness.Left > 0 && b.BorderThickness.Top > 0 &&
                            b.BorderThickness.Right > 0 && b.BorderThickness.Bottom > 0)
                .ToArray();
            if (fourSidedBoxes.Length > 0)
                throw new InvalidOperationException($"Expected 0 four-sided bordered boxes inside CliScrollViewer, found {fourSidedBoxes.Length} ({string.Join(", ", fourSidedBoxes.Select(b => b.Name ?? string.Join('.', b.Classes)))}).");

            // 3. Keyboard multi-line entry: Shift+Enter, Alt+Enter, and trailing backslash + Enter insert newlines without submitting.
            int entriesBeforeKeys = studio.StreamEntries.Count;
            studio.CommandInput.Text = "first";
            studio.CommandInput.CaretIndex = 5;
            studio.CommandInput.Focus();
            Settle();
            PressKey(window, Key.Enter, KeyModifiers.Alt);
            WaitIdle(controller);
            if (studio.CommandInput.Text != "first\n" || studio.StreamEntries.Count != entriesBeforeKeys)
                throw new InvalidOperationException($"Alt+Enter did not insert newline without submitting: text='{studio.CommandInput.Text}'.");

            studio.CommandInput.Text = "/seed wingfoil-surf \\";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            PressKey(window, Key.Enter, KeyModifiers.None);
            WaitIdle(controller);
            if (studio.CommandInput.Text != "/seed wingfoil-surf \\\n" || studio.StreamEntries.Count != entriesBeforeKeys)
                throw new InvalidOperationException($"Trailing backslash + Enter did not insert newline: text='{studio.CommandInput.Text}'.");

            studio.CommandInput.Text = "alpha";
            studio.CommandInput.CaretIndex = 5;
            PressKey(window, Key.Enter, KeyModifiers.Shift);
            WaitIdle(controller);
            if (!(studio.CommandInput.Text ?? "").Contains('\n') || studio.StreamEntries.Count != entriesBeforeKeys)
                throw new InvalidOperationException($"Shift+Enter did not insert newline without submitting: text='{studio.CommandInput.Text}'.");
            if (!studio.TerminalStatus.StartsWith("2 lines ·", StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected 2-line draft status, got '{studio.TerminalStatus}'.");

            // 4. Space-preserving /edit palette filtering & Tab in-place completion preserving earlier lines.
            studio.CommandInput.Text = "/seed wingfoil-surf\n/edit ";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            Settle();
            if (!studio.IsSlashPaletteOpen)
                throw new InvalidOperationException("'/edit ' on line 2 must keep SlashPalettePopup open for parameter completions.");
            PressKey(window, Key.Tab, KeyModifiers.None);
            Settle();
            if (!(studio.CommandInput.Text ?? "").StartsWith("/seed wingfoil-surf\n/edit ", StringComparison.Ordinal) ||
                studio.CommandInput.Text == "/seed wingfoil-surf\n/edit ")
                throw new InvalidOperationException($"Tab completion must complete line 2 in-place while keeping line 1: '{studio.CommandInput.Text}'.");

            // 5. Esc stashes draft and Up on empty restores EscStash first, then multi-step Up x2 -> Down x2 walks
            //    submitted history across Settle() without async TextChanged clobbering history cursor.
            studio.CommandInput.Text = "unsent brief line 1\nline 2";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            PressKey(window, Key.Escape, KeyModifiers.None);
            Settle();
            if (!string.IsNullOrEmpty(studio.CommandInput.Text) || !studio.TerminalHistory.HasEscStash)
                throw new InvalidOperationException("Esc must clear input and record recoverable EscStash.");
            PressKey(window, Key.Up, KeyModifiers.None);
            Settle();
            if (studio.CommandInput.Text != "unsent brief line 1\nline 2")
                throw new InvalidOperationException($"Up on empty prompt did not restore EscStash: '{studio.CommandInput.Text}'.");

            // Submit 2 commands via Enter to populate history, then verify Up x2 -> Down x2 across Settle() and Alt+Up from interior line.
            studio.CommandInput.Text = "first submitted brief";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            PressKey(window, Key.Enter, KeyModifiers.None);
            WaitIdle(controller, studio);
            studio.CommandInput.Text = "second submitted brief";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            PressKey(window, Key.Enter, KeyModifiers.None);
            WaitIdle(controller, studio);

            studio.CommandInput.Text = "live draft";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            Settle();
            PressKey(window, Key.Up, KeyModifiers.None);
            Settle();
            if (studio.CommandInput.Text != "second submitted brief")
                throw new InvalidOperationException($"First Key.Up expected 'second submitted brief', got '{studio.CommandInput.Text}'.");
            PressKey(window, Key.Up, KeyModifiers.None);
            Settle();
            if (studio.CommandInput.Text != "first submitted brief")
                throw new InvalidOperationException($"Second Key.Up expected 'first submitted brief', got '{studio.CommandInput.Text}'.");
            PressKey(window, Key.Down, KeyModifiers.None);
            Settle();
            if (studio.CommandInput.Text != "second submitted brief")
                throw new InvalidOperationException($"First Key.Down expected 'second submitted brief', got '{studio.CommandInput.Text}'.");
            PressKey(window, Key.Down, KeyModifiers.None);
            Settle();
            if (studio.CommandInput.Text != "live draft")
                throw new InvalidOperationException($"Second Key.Down expected 'live draft' restored, got '{studio.CommandInput.Text}'.");

            // Alt+Up forces history even from interior line of a multi-line draft, and LiveTailRail switches
            // between focused 3,0,0,0 (PropRailThickness) and unfocused multi-line 1,0,0,0 (HairlineLeft).
            studio.CommandInput.Text = "line 1\nline 2\nline 3";
            studio.CommandInput.CaretIndex = "line 1\nli".Length;
            Settle();
            if (studio.TailRail.BorderThickness != new Thickness(3, 0, 0, 0))
                throw new InvalidOperationException($"Focused LiveTailRail expected 3,0,0,0, got {studio.TailRail.BorderThickness}.");
            studio.Viewport.Focus();
            Settle();
            if (studio.TailRail.BorderThickness != new Thickness(1, 0, 0, 0))
                throw new InvalidOperationException($"Unfocused multi-line LiveTailRail expected 1,0,0,0, got {studio.TailRail.BorderThickness}.");
            studio.CommandInput.Focus();
            studio.CommandInput.CaretIndex = "line 1\nli".Length;
            Settle();
            PressKey(window, Key.Up, KeyModifiers.Alt);
            Settle();
            if (studio.CommandInput.Text != "second submitted brief")
                throw new InvalidOperationException($"Alt+Up from interior line expected 'second submitted brief', got '{studio.CommandInput.Text}'.");

            // High Contrast WCAG check: selected '/' palette row verb & desc must both resolve to OnSelectionBrush (#000000).
            var previousTheme = window.RequestedThemeVariant;
            try
            {
                window.RequestedThemeVariant = NativeReviewThemes.HighContrast;
                studio.CommandInput.Text = "/";
                studio.CommandInput.CaretIndex = 1;
                Settle();
                studio.Measure(new Size(1280, 800));
                studio.Arrange(new Rect(0, 0, 1280, 800));
                Settle();
                var selectedPaletteBtn = studio.StreamScrollViewer.GetVisualDescendants()
                    .OfType<Button>()
                    .FirstOrDefault(b => b.Classes.Contains("cli-term-action") && b.Classes.Contains("selected"))
                    ?? throw new InvalidOperationException("Selected '/' palette row not found under High Contrast.");
                var verbTb = selectedPaletteBtn.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Classes.Contains("cli-palette-verb"))
                    ?? throw new InvalidOperationException("Selected palette row missing cli-palette-verb TextBlock.");
                var descTb = selectedPaletteBtn.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Classes.Contains("pnl-note"))
                    ?? throw new InvalidOperationException("Selected palette row missing pnl-note description TextBlock.");
                var expectedOnSel = Avalonia.Media.Color.FromRgb(0, 0, 0);
                if (verbTb.Foreground is not Avalonia.Media.ISolidColorBrush verbBrush || verbBrush.Color != expectedOnSel)
                    throw new InvalidOperationException($"High Contrast selected palette verb must use OnSelectionBrush (#000000), got {verbTb.Foreground}.");
                if (descTb.Foreground is not Avalonia.Media.ISolidColorBrush descBrush || descBrush.Color != expectedOnSel)
                    throw new InvalidOperationException($"High Contrast selected palette description must use OnSelectionBrush (#000000), got {descTb.Foreground}.");
            }
            finally
            {
                window.RequestedThemeVariant = previousTheme;
                studio.CommandInput.Text = "";
                Settle();
            }

            // 6. Multi-line plain-English brief stays 1 cohesive turn with preserved newlines.
            int entriesBeforeBrief = studio.StreamEntries.Count;
            var briefOutcome = Wait(studio.ExecuteCommandAsync("88 kg rider\n25 kn wave drops"));
            Settle();
            if (!briefOutcome.Succeeded || studio.StreamEntries.Count != entriesBeforeBrief + 1 ||
                !studio.StreamEntries[^1].CommandOrPrompt.Contains('\n'))
                throw new InvalidOperationException("Multi-line plain-English brief must record exactly 1 cohesive turn with preserved newlines.");

            // 7. Multi-line slash batch executes sequentially and stops fail-fast on refusal; 0 Border.prop-rule dividers.
            var seedRes = Wait(studio.ExecuteCommandAsync("/seed wingfoil-surf --acknowledge-flagged"));
            if (!seedRes.Succeeded) throw new InvalidOperationException($"Seed failed: {seedRes.ReceiptLine}");
            Settle();
            double spanBeforeFailFast = controller.Estimates?.SpanMeters ?? 0.0;
            int entriesBeforeBatch = studio.StreamEntries.Count;
            var batchRes = Wait(studio.ExecuteCommandAsync("# tuning\n/edit washout -0.5deg\n/edit tip 95mm\n/edit span 990mm"));
            Settle();
            if (batchRes.Succeeded)
                throw new InvalidOperationException("Fail-fast batch with /edit tip 95mm must return failure.");
            if (studio.StreamEntries.Count != entriesBeforeBatch + 2)
                throw new InvalidOperationException($"Fail-fast batch expected 2 recorded entries (step 1 + refusal 2), got {studio.StreamEntries.Count - entriesBeforeBatch}.");
            if (!(Math.Abs((controller.Estimates?.SpanMeters ?? 0.0) - spanBeforeFailFast) <= 1e-4))
                throw new InvalidOperationException("Fail-fast batch must not execute step 3 (/edit span 990mm) after step 2 refused.");

            var propRules = studio.StreamScrollViewer.GetVisualDescendants()
                .OfType<Border>()
                .Where(b => b.Classes.Contains("prop-rule"))
                .ToArray();
            if (propRules.Length != 0)
                throw new InvalidOperationException($"Expected 0 Border.prop-rule turn dividers in CLI stream, found {propRules.Length}.");

            // 8. Stage 1 numeric '1' maps to OptionId, and Stage 2 'n' cancels without P3 while 'y' confirms with P3 = Met.
            var grillRes = Wait(studio.ExecuteCommandAsync("/grill"));
            if (!grillRes.Succeeded || studio.UxState != StudioUxState.Grilling)
                throw new InvalidOperationException("Failed to open Stage 1 grilling.");
            var opt1Res = Wait(studio.ExecuteCommandAsync("1"));
            if (!opt1Res.Succeeded || studio.StreamEntries[^1].Kind != "grill-choice")
                throw new InvalidOperationException($"Numeric Stage 1 answer '1' did not resolve option choice: {opt1Res.ReceiptLine}");

            var solveRes = Wait(studio.ExecuteCommandAsync("/solve"));
            if (!solveRes.Succeeded || studio.UxState != StudioUxState.CfdGrilling)
                throw new InvalidOperationException("Failed to open Stage 2 grilling.");
            var ansRes = Wait(studio.ExecuteCommandAsync("25 kn holding 90 kg at 45 cm depth in salt water at 15 C"));
            if (!ansRes.Succeeded || studio.ActiveSimReqStep?.Ready != true)
                throw new InvalidOperationException("Stage 2 answer did not reach Ready.");

            var declineRes = Wait(studio.ExecuteCommandAsync("n"));
            if (!declineRes.Succeeded || studio.UxState == StudioUxState.CfdGrilling)
                throw new InvalidOperationException("Stage 2 'n' must exit CfdGrilling cleanly.");
            var p3AfterDecline = studio.LatestProofState?.Gates.Single(g => g.GateId == StudioProofGateIds.P3);
            if (p3AfterDecline is { Status: StudioProofStatus.Met })
                throw new InvalidOperationException("Stage 2 'n' must not stamp P3 = Met.");

            Wait(studio.ExecuteCommandAsync("/solve"));
            Wait(studio.ExecuteCommandAsync("25 kn holding 90 kg at 45 cm depth in salt water at 15 C"));
            controller.CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing);   // 'y' confirms, and a confirm starts a solve
            var confirmRes = Wait(studio.ExecuteCommandAsync("y"));
            if (confirmRes.RefusalCode != "STU-SOLVER-UNAVAILABLE")
                throw new InvalidOperationException($"Stage 2 'y' must confirm, and with no solver say so: {confirmRes.ReceiptLine}");
            var p3AfterYes = studio.LatestProofState?.Gates.Single(g => g.GateId == StudioProofGateIds.P3);
            if (p3AfterYes is null || p3AfterYes.Status != StudioProofStatus.Met)
                throw new InvalidOperationException($"Stage 2 'y' must stamp P3 = Met, got {p3AfterYes?.Status}.");
        }
        finally
        {
            window.Close();
        }
    }

    private static unsafe void CheckCandidateFoil3DRenderWithoutFlowBundle()
    {
        var window = new MainWindow(null, startInStudio: true) { Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle();

            var studio = window.StudioView;
            var seedOutcome = Wait(studio.ExecuteCommandAsync("/seed surf --acknowledge-flagged"));
            Settle();
            if (!seedOutcome.Succeeded || !seedOutcome.MutatedGeometry)
                throw new InvalidOperationException($"Seed failed: {seedOutcome.ReceiptLine}");
            if (studio.LatestFlowBundle is not null)
                throw new InvalidOperationException("LatestFlowBundle must be null prior to OpenFOAM execution.");

            // Disable slice plane and deflection ghost temporarily so pixel probe measures strictly the 3D wing surface triangles!
            studio.Viewport.ShowSlicePlane = false;
            studio.Viewport.ShowDeflectionGhost = false;
            studio.Viewport.SetCameraPreset(StudioCameraPreset.Top);
            studio.Measure(new Size(1280, 800));
            studio.Arrange(new Rect(0, 0, 1280, 800));
            Settle();

            int vw = Math.Max(320, (int)Math.Round(studio.Viewport.Bounds.Width));
            int vh = Math.Max(240, (int)Math.Round(studio.Viewport.Bounds.Height));
            using var rtb = new RenderTargetBitmap(new PixelSize(vw, vh), new Vector(96, 96));
            rtb.Render(studio.Viewport);

            var stats = studio.Viewport.LastRenderStats
                ?? throw new InvalidOperationException("Viewport LastRenderStats was null after render.");
            if (stats.MeshTriangleCount < 500 || stats.MeshVertexCount < 1500)
                throw new InvalidOperationException(
                    $"Expected 3D candidate hydrofoil mesh (>= 500 triangles) immediately after /seed without FlowBundle, got MeshTriangleCount={stats.MeshTriangleCount}.");

            // Sample background corner vs projected wing span stations (-0.25 m, 0.0 m, +0.25 m) on Top view
            int stride = vw * 4;
            byte[] pixels = new byte[stride * vh];
            fixed (byte* ptr = pixels)
            {
                rtb.CopyPixels(new PixelRect(0, 0, vw, vh), (IntPtr)ptr, pixels.Length, stride);
            }
            (byte R, byte G, byte B) PixelAt(int x, int y)
            {
                int cx = Math.Clamp(x, 0, vw - 1);
                int cy = Math.Clamp(y, 0, vh - 1);
                int idx = cy * stride + cx * 4;
                return (pixels[idx + 2], pixels[idx + 1], pixels[idx]);
            }

            var bg = PixelAt(vw - 12, vh - 12);
            int hitStations = 0;
            foreach (double yMeters in new[] { -0.22, 0.0, 0.22 })
            {
                var proj = studio.Viewport.Camera.Project(0.05, yMeters, 0.0, vw, vh);
                var fg = PixelAt((int)Math.Round(proj.ScreenX), (int)Math.Round(proj.ScreenY));
                int delta = Math.Abs(fg.R - bg.R) + Math.Abs(fg.G - bg.G) + Math.Abs(fg.B - bg.B);
                if (delta >= 25)
                    hitStations++;
            }
            if (hitStations < 3)
                throw new InvalidOperationException(
                    $"Rendered candidate 3D viewport pixels did not show shaded hydrofoil across port/root/starboard stations (hitStations={hitStations}/3, bg={bg}).");

            // Re-enable slice plane and deflection ghost and verify full Iso scene renders cleanly
            studio.Viewport.ShowSlicePlane = true;
            studio.Viewport.ShowDeflectionGhost = true;
            studio.Viewport.SetCameraPreset(StudioCameraPreset.Iso);
            using var rtbIso = new RenderTargetBitmap(new PixelSize(vw, vh), new Vector(96, 96));
            rtbIso.Render(studio.Viewport);
            if (studio.Viewport.RenderError is not null || studio.Viewport.LastRenderStats is not { SlicePlaneRendered: true, MeshTriangleCount: >= 500 })
                throw new InvalidOperationException("Iso candidate render with slice plane & 2g deflection ghost failed.");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckViewportControlsWcagContrastAcrossThemes()
    {
        ThemeVariant[] themes = [ThemeVariant.Light, ThemeVariant.Dark, NativeReviewThemes.HighContrast];
        string[] camNames = ["CameraIsoButton", "CameraTopButton", "CameraSideButton", "CameraFrontButton", "CameraBackButton"];
        string[] chipNames =
        [
            "LayerSurfaceCpToggle",
            "LayerWallShearToggle",
            "LayerStreamlinesToggle",
            "LayerTipVortexToggle",
            "LayerYPlusWallToggle",
            "LayerDeflectionGhostToggle"
        ];

        var studio = new StudioWorkspaceView { Width = 1200, Height = 760 };
        var hostWindow = new Window { Width = 1200, Height = 760, Content = studio };
        try
        {
            hostWindow.Show();
            Settle();

            foreach (var theme in themes)
            {
                hostWindow.RequestedThemeVariant = theme;
                studio.SetCameraPreset(StudioCameraPreset.Iso);
                hostWindow.Measure(new Size(1200, 760));
                hostWindow.Arrange(new Rect(0, 0, 1200, 760));
                Settle();

                var viewportBg = ResolveOpaqueBackground(studio.Viewport)
                    ?? throw new InvalidOperationException($"Could not resolve Viewport background in theme {theme}.");
                if (!studio.TryFindResource("PlanFocusBrush", theme, out object? focusObj) ||
                    focusObj is not Avalonia.Media.ISolidColorBrush focusBrush)
                    throw new InvalidOperationException($"Could not resolve PlanFocusBrush in theme {theme}.");
                if (!studio.TryFindResource("PlanSoftBrush", theme, out object? softObj) ||
                    softObj is not Avalonia.Media.ISolidColorBrush softBrush)
                    throw new InvalidOperationException($"Could not resolve PlanSoftBrush in theme {theme}.");
                if (!(ContrastRatio(focusBrush.Color, viewportBg) >= 3.0) || !(ContrastRatio(focusBrush.Color, softBrush.Color) >= 3.0))
                    throw new InvalidOperationException(
                        $"WCAG 2.2 AA focus-ring contrast failure for PlanFocusBrush in theme {theme}.");

                foreach (string camName in camNames)
                {
                    var btn = studio.FindControl<Button>(camName)
                        ?? throw new InvalidOperationException($"Missing camera button '{camName}'.");
                    if (btn.FocusAdorner is null)
                        throw new InvalidOperationException($"Camera button '{camName}' must define an explicit viewport-safe FocusAdorner.");
                    var fg = ResolveControlForeground(btn)
                        ?? throw new InvalidOperationException($"Could not resolve Foreground on '{camName}' in theme {theme}.");
                    var bg = ResolveControlBackground(btn)
                        ?? throw new InvalidOperationException($"Could not resolve Background on '{camName}' in theme {theme}.");
                    double ratio = ContrastRatio(fg, bg);
                    if (!(ratio >= 4.5))
                        throw new InvalidOperationException(
                            $"WCAG 2.2 AA text contrast failure on '{camName}' in theme {theme}: fg=#{fg.R:X2}{fg.G:X2}{fg.B:X2} on bg=#{bg.R:X2}{bg.G:X2}{bg.B:X2} -> {ratio:F2}:1 (< 4.5:1).");
                }

                foreach (string chipName in chipNames)
                {
                    var chip = studio.FindControl<Avalonia.Controls.Primitives.ToggleButton>(chipName)
                        ?? throw new InvalidOperationException($"Missing layer chip '{chipName}'.");
                    if (chip.FocusAdorner is null)
                        throw new InvalidOperationException($"Layer chip '{chipName}' must define an explicit viewport-safe FocusAdorner.");
                    var fg = ResolveControlForeground(chip)
                        ?? throw new InvalidOperationException($"Could not resolve Foreground on '{chipName}' in theme {theme}.");
                    var bg = ResolveControlBackground(chip)
                        ?? throw new InvalidOperationException($"Could not resolve Background on '{chipName}' in theme {theme}.");
                    double textRatio = ContrastRatio(fg, bg);
                    if (!(textRatio >= 4.5))
                        throw new InvalidOperationException(
                            $"WCAG 2.2 AA text contrast failure on '{chipName}' (checked={chip.IsChecked}) in theme {theme}: fg=#{fg.R:X2}{fg.G:X2}{fg.B:X2} on bg=#{bg.R:X2}{bg.G:X2}{bg.B:X2} -> {textRatio:F2}:1 (< 4.5:1).");

                    var borderCol = ResolveControlBorder(chip) ?? bg;
                    double boundaryRatio = Math.Max(ContrastRatio(bg, viewportBg), ContrastRatio(borderCol, viewportBg));
                    if (!(boundaryRatio >= 3.0))
                        throw new InvalidOperationException(
                            $"WCAG 2.2 AA non-text UI contrast failure on '{chipName}' (checked={chip.IsChecked}) against dark viewport in theme {theme}: bg=#{bg.R:X2}{bg.G:X2}{bg.B:X2}, border=#{borderCol.R:X2}{borderCol.G:X2}{borderCol.B:X2}, viewport=#{viewportBg.R:X2}{viewportBg.G:X2}{viewportBg.B:X2} -> {boundaryRatio:F2}:1 (< 3.0:1).");
                }

                // RF-2: Entering Free 3D Orbit clears .primary on CameraIsoButton; ResetCamera restores .primary.
                var isoBtn = studio.FindControl<Button>("CameraIsoButton")!;
                if (!isoBtn.Classes.Contains("primary"))
                    throw new InvalidOperationException("CameraIsoButton must carry .primary when Iso preset is active.");
                studio.Viewport.OrbitCamera(12.0, 5.0);
                if (isoBtn.Classes.Contains("primary"))
                    throw new InvalidOperationException("CameraIsoButton must clear .primary when viewport enters Free 3D Orbit.");
                studio.Viewport.ResetCamera();
                if (!isoBtn.Classes.Contains("primary"))
                    throw new InvalidOperationException("CameraIsoButton must restore .primary after ResetCamera.");
            }
        }
        finally
        {
            hostWindow.Close();
        }
    }

    private static void CheckFr360OfflinePresetReachesWingAndNamesUnused()
    {
        const string prompt = "create a new wingfoil surf wing, 90 kg rider, 10 to 20 kn, area 850 cm2, span under 920 mm, root chord 115 mm, tip chord 20% of root, rounded tips";
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView { Width = 1200, Height = 760 };
        var hostWin = new Window { Content = studio, Width = 1200, Height = 760 };
        studio.BindController(controller);
        hostWin.Show();
        Settle();
        try
        {
            var outcome = Wait(studio.ExecuteCommandAsync(prompt));
            Settle();
            if (studio.StreamEntries.Count < 1)
                throw new InvalidOperationException("Expected stream entry for FR-360 brief.");
            var entry = studio.StreamEntries[0];
            string cmd = entry.RepairCommand ?? "";
            string reply = entry.Summary;
            if (!cmd.Contains("--taper 0.2", StringComparison.Ordinal))
                throw new InvalidOperationException($"FR-360 offered command dropped tip share: '{cmd}'");
            if (!cmd.Contains("--root-chord 115mm", StringComparison.Ordinal))
                throw new InvalidOperationException($"FR-360 offered command dropped root chord: '{cmd}'");
            if (!cmd.Contains("--tip-round", StringComparison.Ordinal))
                throw new InvalidOperationException($"FR-360 offered command dropped tip rounding: '{cmd}'");
            if (!reply.Contains("Run offline preset", StringComparison.OrdinalIgnoreCase) ||
                !reply.Contains("speed", StringComparison.OrdinalIgnoreCase) ||
                !reply.Contains("not used", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"FR-360 reply did not name speeds as not used by Run offline preset: '{reply}'");

            var btn = studio.StreamScrollViewer.GetVisualDescendants()
                .OfType<Button>()
                .FirstOrDefault(b => (b.Content as string)?.Contains("Run offline preset", StringComparison.OrdinalIgnoreCase) == true)
                ?? throw new InvalidOperationException("Missing 'Run offline preset' chip.");
            btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, btn));
            WaitIdle(controller, studio);

            if (controller.Inspection is null || controller.Estimates is null)
                throw new InvalidOperationException("Clicking 'Run offline preset' did not seed a wing.");
            byte[] source = controller.ActiveSession.Snapshot().Source;
            var est = WingEstimates.From(source, "check", 0);
            double taper = est.TipChordBeforeRoundingMeters / est.RootChordMeters;
            if (Math.Abs(taper - 0.20) > 0.015)
                throw new InvalidOperationException($"FR-360 wing dropped tip share: expected ~0.20, got {taper:0.###}");
            if (Math.Abs(est.RootChordMeters * 1000.0 - 115.0) >= 0.05)
                throw new InvalidOperationException($"FR-360 wing missed root chord target: expected 115.0 mm, got {est.RootChordMeters * 1000:0.0} mm");
            if (est.OverallSpanMeters >= 0.92)
                throw new InvalidOperationException($"FR-360 wing exceeded strict span < 920 mm: got {est.OverallSpanMeters * 1000:0.0} mm");
            var corners = TipCornerState.Of(source);
            if (corners is not { LeadingRadiusMeters: > 0, TrailingRadiusMeters: > 0 })
                throw new InvalidOperationException($"FR-360 wing dropped tip rounding: {corners}");
            if (Lab01BannedRegex.IsMatch(reply) || Fr020InternalIdRegex.IsMatch(reply))
                throw new InvalidOperationException($"FR-360 reply failed copy hygiene: '{reply}'");

            // Also check the non-creation brief path ("Recorded local brief targets ... Run offline preset")
            using var ctrl2 = new WorkbenchController();
            var studio2 = new StudioWorkspaceView { Width = 1200, Height = 760 };
            var win2 = new Window { Content = studio2, Width = 1200, Height = 760 };
            studio2.BindController(ctrl2);
            win2.Show();
            Settle();
            try
            {
                const string notePrompt = "surf wing, 88 kg rider, 10 to 18 kn, area 820 cm2, root chord 118 mm, tip chord 22% of root, rounded tips";
                Wait(studio2.ExecuteCommandAsync(notePrompt));
                Settle();
                var e2 = studio2.StreamEntries[0];
                string cmd2 = e2.RepairCommand ?? "";
                if (!cmd2.Contains("--taper 0.22", StringComparison.Ordinal) || !cmd2.Contains("--root-chord 118mm", StringComparison.Ordinal) || !cmd2.Contains("--tip-round", StringComparison.Ordinal))
                    throw new InvalidOperationException($"FR-360 note path dropped targets: '{cmd2}'");
                if (!e2.Summary.Contains("Not used by Run offline preset:", StringComparison.Ordinal) || !e2.Summary.Contains("speeds (10, 18 kn)", StringComparison.Ordinal))
                    throw new InvalidOperationException($"FR-360 note reply missing unused speeds notice: '{e2.Summary}'");
            }
            finally { win2.Close(); }
        }
        finally
        {
            hostWin.Close();
        }
    }

    private static void CheckFr360GuidedFallbackCarriesUnusedSpeeds()
    {
        const string prompt = "create a new wingfoil surf wing, 90 kg rider, 10 to 20 kn, area 850 cm2, span under 920 mm, root chord 115 mm, tip chord 20% of root, rounded tips";
        var evalCases = AssistantEvalSuite.GetSuiteDefinition()
            .Where(i => !i.Reserved)
            .SelectMany(i => i.Cases)
            .ToArray();
        using var server = CfdWorkbench.Tests.Shared.LoopbackServer.Start(async ctx =>
        {
            using var reader = new StreamReader(ctx.Request.InputStream, System.Text.Encoding.UTF8);
            string body = await reader.ReadToEndAsync();
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            string text = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";
            // The brief of this check is no case of the suite. It gets the decomposition of one that is.
            var match = evalCases.FirstOrDefault(c => text.Contains(c.Prompt, StringComparison.Ordinal)) ??
                evalCases.First(c => c.ProposalKind == AssistantProposalKind.RequirementDecomp);
            await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(
                ctx.Response, 200, CfdWorkbench.Tests.Shared.LoopbackReply.AnthropicText(match.ExpectedRawResponse).Body);
        });

        var window = new MainWindow(null, startInStudio: true) { Width = 1200, Height = 760 };
        try
        {
            window.Show();
            Settle();
            var studio = window.StudioView;
            var controller = window.Shell.Controller;
            Wait(controller.Assistant.SaveSettingsAsync(AssistantSettings.CreateDefault() with
            {
                ProviderKind = AssistantProviderKind.Anthropic,
                EndpointUrl = server.BaseUrl,
                ModelId = "claude-fr360-guided-test",
                TimeoutSeconds = 30
            }));
            if (!controller.Assistant.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-fr360-guided-test").Succeeded)
                throw new InvalidOperationException("Failed to save BYOK test key.");

            var settingsDlg = new CfdWorkbench.Desktop.Assistant.AssistantSettingsDialog(controller.Assistant);
            try
            {
                settingsDlg.Show(window);
                Settle();
                var evalRes = Wait(settingsDlg.RunEvaluationNowAsync())
                    ?? throw new InvalidOperationException("Live eval returned null.");
                if (!evalRes.Eligibility.GuidedEnabled)
                    throw new InvalidOperationException("Expected V3 GuidedEnabled == true.");
            }
            finally { settingsDlg.Close(); }
            Settle();

            Wait(studio.ExecuteCommandAsync(prompt));
            Settle();

            var consentCard = studio.FindControl<Border>("ByokConsentCard")
                ?? throw new InvalidOperationException("Missing ByokConsentCard.");
            var consentSummary = studio.FindControl<TextBlock>("ByokConsentSummaryText")
                ?? throw new InvalidOperationException("Missing ByokConsentSummaryText.");
            var fallbackBtn = studio.FindControl<Button>("ByokOfflineFallbackButton")
                ?? throw new InvalidOperationException("Missing ByokOfflineFallbackButton.");
            if (!consentCard.IsVisible || !fallbackBtn.IsVisible)
                throw new InvalidOperationException("Expected guided consent card with Run offline preset fallback visible.");

            string summaryText = consentSummary.Text ?? "";
            string streamSummary = studio.StreamEntries.LastOrDefault()?.Summary ?? "";
            const string expected = "Not used by Run offline preset: speeds (10, 20 kn):";
            if (!summaryText.Contains(expected, StringComparison.Ordinal) || !streamSummary.Contains(expected, StringComparison.Ordinal))
                throw new InvalidOperationException(
                    $"FR-360 guided fallback dropped unused-speed sentence. consent='{summaryText}' stream='{streamSummary}'");

            // The model asks back. After the answers the fallback is the same preset, so it says the same.
            studio.FindControl<Button>("ByokConsentSendButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, studio);
            var options = studio.FindControl<StackPanel>("Stage1OptionsPanel")
                ?? throw new InvalidOperationException("Missing Stage1OptionsPanel.");
            int answered = 0;
            while (!consentCard.IsVisible && answered < 20)
            {
                var option = options.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled)
                    ?? throw new InvalidOperationException($"No option after {answered} answers: {studio.StreamEntries.LastOrDefault()?.Summary}");
                option.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                answered++;
                WaitIdle(controller, studio);
            }
            if (answered == 0) throw new InvalidOperationException("The decomposition asked nothing, so the way after a clarification is not checked.");
            if (!fallbackBtn.IsVisible || consentSummary.Text?.Contains(expected, StringComparison.Ordinal) != true)
                throw new InvalidOperationException($"FR-360 fallback after {answered} answers lost the unused speeds: '{consentSummary.Text}'");
        }
        finally { window.Close(); }
    }

    private static void CheckFr360RootChordTargetIsMetOrNamed()
    {
        foreach (var (command, targetMm, met) in new[]
        {
            ("/seed surf --area 1050cm2 --taper 0.3 --root-chord 190mm --acknowledge-flagged", 190.0, true),
            ("/seed surf --area 1050cm2 --taper 0.3 --root-chord 110mm --acknowledge-flagged", 110.0, true),
            ("/seed surf --area 850cm2 --max-span 900mm --taper 0.2 --root-chord 22mm --acknowledge-flagged", 22.0, false)
        })
        {
            using var controller = new WorkbenchController();
            var studio = new StudioWorkspaceView { Width = 1200, Height = 760 };
            var host = new Window { Content = studio, Width = 1200, Height = 760 };
            studio.BindController(controller);
            host.Show();
            Settle();
            try
            {
                var outcome = Wait(studio.ExecuteCommandAsync(command));
                Settle();
                double built = WingEstimates.From(controller.ActiveSession.Snapshot().Source, "check", 0).RootChordMeters * 1000;
                bool hit = Math.Abs(built - targetMm) < 0.05, named = outcome.ReceiptLine.Contains($"missed target {targetMm:0.0} mm", StringComparison.Ordinal);
                if (hit != met || named == hit) throw new InvalidOperationException($"{command}: root chord {built:0.0} mm, receipt '{outcome.ReceiptLine}'");
            }
            finally { host.Close(); }
        }
    }

    private static void CheckPlainEnglishWaveFreerideBriefAndSeed()
    {
        const string userBrief = """
            create a new wingfoil foil, target requirements - 90KG rider, wind range 12kts to 30kts, foiling velocity range 8kts to 25 kts, min cavitation speed 30kts, purpose free-ride bump and jump as well as wave riding (waist high to double overhead sizes). Some goals:
            - pitch stable
            - low stall speed and good glide for transitions moreso than for pure downwind ability
            - strong acceleration moreso than topend speed
            - resilient to ventilation (tip breaches)
            - stiff AND strong ... can be jumped high
            - must be under 950mm in span
            - targetr for tight turns and loose rail-to-rail ability
            """;

        // 1. AI-first policy when NoKey: "create a new wingfoil foil..." multi-line brief parses FoilReq 2.0 targets,
        //    DOES NOT silently seed a preset clone (Inspection stays null), and offers explicit 'Run offline preset' chip
        //    that seeds deterministic non-race wing <= 950 mm when clicked!
        using (var controller = new WorkbenchController())
        {
            var studio = new StudioWorkspaceView { Width = 1200, Height = 760 };
            var hostWin = new Window { Content = studio, Width = 1200, Height = 760 };
            studio.BindController(controller);
            hostWin.Show();
            Settle();
            try
            {
                var outcome = Wait(studio.ExecuteCommandAsync(userBrief));
                Settle();
                if (outcome.Succeeded || controller.Inspection is not null)
                    throw new InvalidOperationException("NoKey free-text creation brief MUST NOT silently seed a preset foil without BYOK or explicit /seed click.");

                var req = studio.ActiveFoilReq ?? throw new InvalidOperationException("ActiveFoilReq was null.");
                if (string.Equals(req.Brief.Discipline, "wingfoil-race", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Wave/freeride brief remained stuck on 'wingfoil-race' instead of wave/freeride preset.");
                if (req.Brief.Discipline is not ("wingfoil-freeride" or "wingfoil-surf"))
                    throw new InvalidOperationException($"Expected discipline 'wingfoil-freeride' or 'wingfoil-surf', got '{req.Brief.Discipline}'.");

                var mass = req.Rider.Find("mass");
                if (mass is null || !mass.Quantity.TryToKg(out double kg) || !(Math.Abs(kg - 90.0) <= 1e-6) || mass.Tag.Kind != "@stated")
                    throw new InvalidOperationException($"Expected stated 90 kg rider mass, got {mass?.Quantity.Format() ?? "<null>"} ({mass?.Tag.Kind}).");

                var maxSpan = req.FindConstraint("max_span");
                if (maxSpan?.Quantity is not { } spanQ || !spanQ.TryToMeters(out double spanM) || !(Math.Abs(spanM - 0.95) <= 1e-6) || maxSpan.Tag.Kind != "@stated")
                    throw new InvalidOperationException($"Expected stated <= 950 mm max_span, got {maxSpan?.Quantity?.Format() ?? "<null>"}.");

                var cav = req.FindObjective("cavitation_ceiling");
                if (cav?.Quantity is not { } cavQ || !cavQ.TryToKnots(out double cavKn) || !(Math.Abs(cavKn - 30.0) <= 1e-6) || cav.Tag.Kind != "@stated")
                    throw new InvalidOperationException($"Expected stated >= 30 kn cavitation_ceiling, got {cav?.Quantity?.Format() ?? "<null>"}.");

                if (studio.StreamEntries.Count != 1 || !studio.StreamEntries[0].ShowConfigureAssistant ||
                    string.IsNullOrWhiteSpace(studio.StreamEntries[0].RepairCommand))
                {
                    throw new InvalidOperationException("Offline creation brief must record 1 refusal turn with Configure assistant + explicit offline /seed chip.");
                }

                // Clicking the explicit 'Run offline preset' chip seeds r1 deterministically under 950 mm!
                var offlinePresetBtn = studio.StreamScrollViewer.GetVisualDescendants()
                    .OfType<Button>()
                    .FirstOrDefault(b => (b.Content as string)?.Contains("Run offline preset", StringComparison.OrdinalIgnoreCase) == true)
                    ?? throw new InvalidOperationException("Missing 'Run offline preset' chip on offline creation brief.");
                offlinePresetBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, offlinePresetBtn));
                WaitIdle(controller, studio);

                if (controller.Inspection is null || controller.Estimates is null)
                    throw new InvalidOperationException("Clicking explicit 'Run offline preset' chip did not seed a starting foil revision.");
                if (!(controller.Estimates.SpanMeters <= 0.9505))
                    throw new InvalidOperationException($"Seeded foil violated <= 950 mm span constraint: got {controller.Estimates.SpanMeters * 1000.0:0.0} mm.");
                if (studio.StreamEntries[^1].Summary.Contains("wingfoil-race", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Seeded receipt falsely used wingfoil-race: '{studio.StreamEntries[^1].Summary}'.");

                var savedStudio = controller.ActiveSession.ReadStudioSession();
                if (savedStudio is null || savedStudio.FoilReqs.Count != 1)
                    throw new InvalidOperationException($"Expected 1 deduplicated FoilReqs version after offline preset seed, got {savedStudio?.FoilReqs.Count ?? 0}.");

                // RF-1: Load FlowBundle for r1, then /edit span 890mm -> r2 (IsFlowStale == true):
                string r1Hash = controller.Inspection.Authored.Binding.SurfaceHash!;
                studio.LoadFlowBundle(BuildSampleFlowBundle(surfaceHash: r1Hash));
                var editR2 = Wait(studio.ExecuteCommandAsync("/edit span 890mm"));
                Settle();
                if (!editR2.Succeeded || !studio.Viewport.IsFlowStale)
                    throw new InvalidOperationException("Expected IsFlowStale == true after /edit span 890mm post-FlowBundle.");
                var staleStats = studio.Viewport.BuildRenderStats(new Size(720, 480));
                if (staleStats.StreamlineCount != 0 || staleStats.VortexRibbonCount != 0 || staleStats.HotspotPinCount != 0 || staleStats.MeshTriangleCount < 500)
                    throw new InvalidOperationException(
                        $"Stale FlowBundle overlays leaked onto edited CandidateSurface: streamlines={staleStats.StreamlineCount}, vortices={staleStats.VortexRibbonCount}, pins={staleStats.HotspotPinCount}, tris={staleStats.MeshTriangleCount}.");
                Wait(studio.ExecuteCommandAsync("/verdict"));
                WaitIdle(controller, studio);
                if (studio.LatestNarrative is null ||
                    studio.LatestNarrative.GoalEvaluations.Any(g => g.CfdValueDisplay is not null || g.DiscrepancyDisplay is not null))
                    throw new InvalidOperationException("Stale FlowBundle CFD figures must not compute cross-revision delta against edited geometry.");

                string r2Hash = controller.Inspection.Authored.Binding.SurfaceHash!;
                var freshSnap = BuildSampleFlowBundle(surfaceHash: r2Hash);
                var streamTel = new FlowRunTelemetry("200", 200, new Dictionary<string, double> { ["p"] = 3.1 }, new Dictionary<string, double> { ["p"] = 1e-4 },
                    0.19, 0.0085, 0.0003, 0.00004, 0.0, 0.11, 0.88, 0.62);
                studio.ApplyStreamFrame(new StudioStreamFrame(1, 8.0, "running", streamTel, freshSnap, null, "Iteration 200."));
                if (studio.Viewport.IsFlowStale)
                    throw new InvalidOperationException("ApplyStreamFrame with fresh r2 snapshot must clear Viewport.IsFlowStale.");
                studio.StopLiveStream();
            }
            finally
            {
                hostWin.Close();
            }
        }

        // 2. Brief note without 'create' -> /grill (including custom text & coordinate firewall) -> Stage1SeedFromBriefButton, plus 2-turn 'generate the foil'.
        using (var controller2 = new WorkbenchController())
        {
            var studio2 = new StudioWorkspaceView { Width = 1200, Height = 760 };
            studio2.BindController(controller2);

            Wait(studio2.ExecuteCommandAsync("90 kg rider, purpose free-ride and wave riding, must be under 950mm in span, min cavitation speed 30kts"));
            Wait(studio2.ExecuteCommandAsync("/grill"));

            // RF-4: Custom Stage 1 answer with explicit 38 cm depth must preserve 0.38 m (not be overwritten by 0.45 m option default),
            // and raw coordinate dumps must refuse cleanly without throwing.
            var badCoordOut = Wait(studio2.ExecuteCommandAsync("0.00 0.00\n0.10 0.04\n0.30 0.06\n0.60 0.03\n1.00 0.00"));
            if (badCoordOut.Succeeded)
                throw new InvalidOperationException("Stage 1 custom answer containing raw airfoil coordinate table must be refused.");

            var customQ3 = Wait(studio2.ExecuteCommandAsync("22 kn wave drops at 38 cm depth"));
            if (!customQ3.Succeeded || studio2.ActiveFoilReq?.Water.DepthRef is not { } dRef || !dRef.TryToMeters(out double dm) || !(Math.Abs(dm - 0.38) <= 1e-4))
                throw new InvalidOperationException($"Stage 1 custom depth '38 cm depth' was clobbered: got {studio2.ActiveFoilReq?.Water.DepthRef?.Format() ?? "<null>"}.");

            var seedBtn = studio2.FindControl<Button>("Stage1SeedFromBriefButton")
                ?? throw new InvalidOperationException("Missing Stage1SeedFromBriefButton.");
            seedBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, seedBtn));
            WaitIdle(controller2, studio2);

            if (controller2.Inspection is null || controller2.Estimates is null)
                throw new InvalidOperationException("Clicking Stage1SeedFromBriefButton did not seed a foil.");
            if (!(controller2.Estimates.SpanMeters <= 0.9505))
                throw new InvalidOperationException($"Stage1SeedFromBriefButton dropped <= 950 mm span constraint (seeded {controller2.Estimates.SpanMeters * 1000.0:0.0} mm).");
            if (studio2.StreamEntries[^1].Summary.Contains("wingfoil-race", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Stage1SeedFromBriefButton seeded wingfoil-race instead of wave/freeride: '{studio2.StreamEntries[^1].Summary}'.");
        }

        // 3. A-2: Two-turn plain-English flow offline (Turn 1 states brief targets, Turn 2 says "now generate the foil" -> never auto-seeds silently, offers offline preset command).
        using (var controller3 = new WorkbenchController())
        {
            var studio3 = new StudioWorkspaceView { Width = 1200, Height = 760 };
            studio3.BindController(controller3);

            Wait(studio3.ExecuteCommandAsync("86 kg rider, wingfoil wave carving, span must not exceed 900 mm"));
            if (controller3.Inspection is not null)
                throw new InvalidOperationException("Brief note without creation verb must not seed prematurely.");
            var genOut = Wait(studio3.ExecuteCommandAsync("now generate the foil"));
            Settle();
            if (genOut.Succeeded || controller3.Inspection is not null)
                throw new InvalidOperationException("Offline 'now generate the foil' must not silently seed without BYOK or explicit offline command.");
            string? offlineCmd3 = studio3.StreamEntries[^1].RepairCommand;
            if (string.IsNullOrWhiteSpace(offlineCmd3))
                throw new InvalidOperationException("Expected RepairCommand with explicit offline /seed preset.");
            var explicitOut = Wait(studio3.ExecuteCommandAsync(offlineCmd3));
            Settle();
            if (!explicitOut.Succeeded || controller3.Inspection is null || controller3.Estimates is null || !(controller3.Estimates.SpanMeters <= 0.9005))
                throw new InvalidOperationException($"Explicit offline preset command failed to seed <= 900 mm wing (span={controller3.Estimates?.SpanMeters}).");
        }
    }

    private static Avalonia.Media.Color? ResolveControlForeground(TemplatedControl control)
    {
        var presenter = control.GetVisualDescendants()
            .OfType<Avalonia.Controls.Presenters.ContentPresenter>()
            .FirstOrDefault(p => p.Name == "PART_ContentPresenter");
        if (presenter?.Foreground is Avalonia.Media.ISolidColorBrush pBrush && pBrush.Color.A > 0)
            return pBrush.Color;
        if (control.Foreground is Avalonia.Media.ISolidColorBrush cBrush && cBrush.Color.A > 0)
            return cBrush.Color;
        return null;
    }

    private static Avalonia.Media.Color? ResolveControlBackground(TemplatedControl control)
    {
        var presenter = control.GetVisualDescendants()
            .OfType<Avalonia.Controls.Presenters.ContentPresenter>()
            .FirstOrDefault(p => p.Name == "PART_ContentPresenter");
        if (presenter?.Background is Avalonia.Media.ISolidColorBrush pBrush && pBrush.Color.A > 0)
            return pBrush.Color;
        if (control.Background is Avalonia.Media.ISolidColorBrush cBrush && cBrush.Color.A > 0)
            return cBrush.Color;
        return ResolveOpaqueBackground(control.GetVisualParent());
    }

    private static Avalonia.Media.Color? ResolveControlBorder(TemplatedControl control)
    {
        var presenter = control.GetVisualDescendants()
            .OfType<Avalonia.Controls.Presenters.ContentPresenter>()
            .FirstOrDefault(p => p.Name == "PART_ContentPresenter");
        if (presenter?.BorderBrush is Avalonia.Media.ISolidColorBrush pBrush && pBrush.Color.A > 0)
            return pBrush.Color;
        if (control.BorderBrush is Avalonia.Media.ISolidColorBrush cBrush && cBrush.Color.A > 0)
            return cBrush.Color;
        return null;
    }

    private static Avalonia.Media.Color? ResolveOpaqueBackground(Visual? start)
    {
        for (Visual? v = start; v is not null; v = v.GetVisualParent())
        {
            Avalonia.Media.IBrush? b = v switch
            {
                Border border => border.Background,
                Panel panel => panel.Background,
                TemplatedControl tc => tc.Background,
                _ => null
            };
            if (b is Avalonia.Media.ISolidColorBrush solid && solid.Color.A > 0)
                return solid.Color;
        }
        return null;
    }

    private static void CheckPostSeedRefinementGrillingReturnAutoRunAndSiblings()
    {
        // Verify ShellHost wires OnConfigureAssistant when StudioView is lazily created.
        var shellWin = new MainWindow(null, startInStudio: true) { Width = 1280, Height = 800 };
        try
        {
            if (shellWin.Shell.StudioView.OnConfigureAssistant is null)
                throw new InvalidOperationException("ShellHost.EnsureStudioView must wire StudioView.OnConfigureAssistant.");
        }
        finally
        {
            shellWin.Close();
        }

        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView();
        var window = new Window { Width = 1280, Height = 800, Content = studio };
        int configureClicks = 0;
        studio.OnConfigureAssistant = () => configureClicks++;
        var outcomes = new List<StudioCommandOutcome>();
        studio.OnCommandExecuted = o => outcomes.Add(o);
        var statuses = new List<StatusReport>();
        studio.OnStatusReported = s => statuses.Add(s);

        studio.BindController(controller, s => statuses.Add(s));
        window.Show();
        Settle();

        try
        {
            var runBtn = studio.FindControl<Button>("RunCommandButton")
                ?? throw new InvalidOperationException("RunCommandButton missing.");

            // 1. Empty Run button click MUST NOT be a silent dead no-op (RC-2).
            studio.CommandInput.Text = "";
            int statusBeforeEmpty = statuses.Count;
            runBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, runBtn));
            WaitIdle(controller, studio);
            if (statuses.Count == statusBeforeEmpty ||
                !studio.TerminalStatus.Contains("empty", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Clicking Run on empty prompt must surface explicit empty-prompt status feedback; got TerminalStatus='{studio.TerminalStatus}', statusDelta={statuses.Count - statusBeforeEmpty}.");
            }

            // 2. Turn 1 (NoKey): Operator's multi-line brief auto-submits on Key.Return, refuses silent preset seeding,
            //    and clicking the explicit 'Run offline preset' chip seeds r1!
            const string turn1Brief = """
                create a new foil for wingfoiling in free-ride (bump and jump) and wave-riding
                target conditions
                - 90KG rider
                - board/foil speeds (when at foil) 8kts to 20+ kts
                - cavitation speed ~30kts
                - Constraints
                  - Limit span to under 950mm
                  - AR > 8
                  - Area in range of 600-800 cm2
                """;
            studio.CommandInput.Focus();
            studio.CommandInput.Text = turn1Brief;
            studio.CommandInput.CaretIndex = turn1Brief.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            if (controller.Inspection is not null)
                throw new InvalidOperationException("Turn 1 without BYOK must not silently seed r1.");

            var runPresetChip = studio.StreamScrollViewer.GetVisualDescendants()
                .OfType<Button>()
                .FirstOrDefault(b => (b.Content as string)?.Contains("Run offline preset", StringComparison.OrdinalIgnoreCase) == true)
                ?? throw new InvalidOperationException("Turn 1 offline brief must expose 'Run offline preset' button.");
            studio.CommandInput.Text = "";
            runPresetChip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, runPresetChip));
            WaitIdle(controller, studio);
            if (controller.CurrentRevisionOrdinal != 1)
                throw new InvalidOperationException($"Expected explicit 'Run offline preset' chip to seed r1, got ordinal={controller.CurrentRevisionOrdinal}.");

            var r1Snap = controller.ActiveSession.Snapshot();
            var r1Guide = GuidedNextActions.Snapshot(r1Snap.Source, r1Snap.AcceptedId, false, false, null);

            // 3. Turn 2 (NoKey): Comparative 4-clause refinement prompt via Key.Return MUST enter inline comparative grilling
            //    (never 'Recorded design note...'), and after answering 1..4 via Key.Return while NoKey, offers explicit 'Run offline edit' chip -> commits Certified r2!
            const string turn2Prompt = "make the tip chord smaller and more rounded, add more leading edge sweep and straighter trailing edge";
            studio.CommandInput.Text = turn2Prompt;
            studio.CommandInput.CaretIndex = turn2Prompt.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);

            if (studio.StreamEntries[^1].Summary.Contains("Recorded design note", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Turn 2 comparative prompt must enter grilling, not 'Recorded design note'.");
            if (!studio.PromptPrefix.Contains('?'))
                throw new InvalidOperationException($"Expected grilling prompt prefix containing '?', got '{studio.PromptPrefix}'.");

            for (int q = 1; q <= 4; q++)
            {
                studio.CommandInput.Text = "1";
                studio.CommandInput.CaretIndex = 1;
                PressKey(window, Key.Return, KeyModifiers.None);
                WaitIdle(controller, studio);
            }

            if (controller.CurrentRevisionOrdinal != 1)
                throw new InvalidOperationException("Completing comparative grilling without BYOK must not silently mutate r1 before clicking 'Run offline edit'.");
            var runEditChip1 = studio.StreamScrollViewer.GetVisualDescendants()
                .OfType<Button>()
                .LastOrDefault(b => (b.Content as string)?.Contains("Run offline edit", StringComparison.OrdinalIgnoreCase) == true)
                ?? throw new InvalidOperationException("Missing 'Run offline edit' chip after offline comparative grilling.");
            studio.CommandInput.Text = "";
            runEditChip1.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, runEditChip1));
            WaitIdle(controller, studio);

            if (controller.CurrentRevisionOrdinal != 2)
                throw new InvalidOperationException($"Expected clicking 'Run offline edit' after comparative grill answers to commit r2, got r{controller.CurrentRevisionOrdinal}.");
            var r2Snap = controller.ActiveSession.Snapshot();
            var r2Guide = GuidedNextActions.Snapshot(r2Snap.Source, r2Snap.AcceptedId, false, false, null);
            if (!(r2Guide.TipFlatEdgeMeters < r1Guide.TipFlatEdgeMeters) || r2Guide.TipCornerShape != "radius")
                throw new InvalidOperationException($"Expected r2 smaller tip chord and rounded corners; got tip={r2Guide.TipFlatEdgeMeters * 1000:F1}mm (was {r1Guide.TipFlatEdgeMeters * 1000:F1}mm), shape={r2Guide.TipCornerShape}.");

            // 4. Quantified NL edit via IME TextInput("\r") auto-submits, offers explicit 'Run offline edit' chip when NoKey, and commits r3 on click!
            studio.CommandInput.Text = "set tip chord to 26mm and add 1.5 deg leading edge sweep";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            studio.CommandInput.RaiseEvent(new TextInputEventArgs
            {
                RoutedEvent = InputElement.TextInputEvent,
                Text = "\r",
                Source = studio.CommandInput
            });
            WaitIdle(controller, studio);
            if (controller.CurrentRevisionOrdinal != 2)
                throw new InvalidOperationException("Quantified free-text edit without BYOK must not silently mutate r2 before clicking 'Run offline edit'.");
            var runEditChip2 = studio.StreamScrollViewer.GetVisualDescendants()
                .OfType<Button>()
                .LastOrDefault(b => (b.Content as string)?.Contains("Run offline edit", StringComparison.OrdinalIgnoreCase) == true)
                ?? throw new InvalidOperationException("Missing 'Run offline edit' chip on offline quantified free-text edit.");
            studio.CommandInput.Text = "";
            runEditChip2.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, runEditChip2));
            WaitIdle(controller, studio);
            if (controller.CurrentRevisionOrdinal != 3)
                throw new InvalidOperationException($"Expected clicking 'Run offline edit' to commit r3, got r{controller.CurrentRevisionOrdinal}.");

            // 5. Unresolvable prompt without BYOK fails closed (Succeeded == false), PRESERVES CommandInput.Text,
            //    and exposes Configure assistant action wired to OnConfigureAssistant (RC-1 & RC-2).
            const string unresolved = "attach hydrofoil fuselage torpedo";
            studio.CommandInput.Text = unresolved;
            runBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, runBtn));
            WaitIdle(controller, studio);
            if (outcomes[^1].Succeeded)
                throw new InvalidOperationException("Unresolvable prompt without BYOK must fail closed (Succeeded == false).");
            if (studio.CommandInput.Text != unresolved)
                throw new InvalidOperationException($"Failed/unresolved prompt must preserve CommandInput.Text ('{unresolved}'), got '{studio.CommandInput.Text}'.");

            var cfgBtn = studio.StreamScrollViewer.GetVisualDescendants()
                .OfType<Button>()
                .FirstOrDefault(b => (b.Content as string)?.Contains("Configure assistant", StringComparison.OrdinalIgnoreCase) == true)
                ?? throw new InvalidOperationException("Refusal entry must offer inline 'Configure assistant' button when offline.");
            cfgBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, cfgBtn));
            WaitIdle(controller, studio);
            if (configureClicks != 1)
                throw new InvalidOperationException($"Expected Configure assistant click to invoke OnConfigureAssistant once, got {configureClicks}.");

            // 6. Slash palette Up/Down + Return completes selected row without failing '/ed' syntax (Watch-Out #3).
            studio.CommandInput.Text = "/ed";
            studio.CommandInput.CaretIndex = 3;
            Settle();
            if (!studio.IsSlashPaletteOpen)
                throw new InvalidOperationException("Expected '/' palette open on '/ed'.");
            PressKey(window, Key.Down, KeyModifiers.None);
            Settle();
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            if (!(studio.CommandInput.Text ?? "").StartsWith("/edit", StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected Down + Return on '/ed' palette to complete '/edit...', got '{studio.CommandInput.Text}'.");

            // 7. View siblings S4 (--points 2 --arm gpu), S10 (/solve status preserves setup), S5 (/compare r1 r2), S9 (/flow wake|vcrit|yplus).
            studio.CommandInput.Text = "/solve --points 2 --arm gpu";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            studio.CommandInput.Text = "20 and 25 kn holding 90 kg at 45 cm depth in salt water at 15 C";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            if (studio.ActiveSimReqStep?.Document is not { } simDoc ||
                simDoc.Scenarios.Count != 2 ||
                simDoc.Execution.PressureArm != "gpu_petsc4foam")
            {
                throw new InvalidOperationException($"S4 failed: expected 2 scenario points and gpu_petsc4foam, got points={studio.ActiveSimReqStep?.Document?.Scenarios.Count}, arm={studio.ActiveSimReqStep?.Document?.Execution.PressureArm}.");
            }

            studio.CommandInput.Text = "/solve status";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            if (studio.ActiveSimReqStep?.Ready != true)
                throw new InvalidOperationException("S10 failed: '/solve status' wiped activeSimReqStep instead of preserving Ready state.");

            studio.CommandInput.Text = "/compare r1 r2";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            var compareCopy = string.Join("\n", studio.CollectRenderedCopy());
            if (studio.ActiveRightSurface != StudioRightSurface.Table ||
                !compareCopy.Contains("r1", StringComparison.Ordinal) ||
                !compareCopy.Contains("r2", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("S5 failed: '/compare r1 r2' did not render r1 vs r2 rows in TableSurface.");
            }

            studio.CommandInput.Text = "/compare r1 r99";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            if (outcomes[^1].Succeeded)
                throw new InvalidOperationException("S5 failed: '/compare r1 r99' must refuse nonexistent revision r99.");
            studio.CommandInput.Text = "";

            studio.LoadFlowBundle(BuildSampleFlowBundle(controller.Inspection?.Authored.Binding.SurfaceHash));
            Settle();
            studio.Viewport.ShowStreamlines = false;
            studio.Viewport.ShowTipVortex = false;
            studio.CommandInput.Text = "/flow wake";
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            if (!studio.Viewport.ShowStreamlines || !studio.Viewport.ShowTipVortex)
                throw new InvalidOperationException("S9 failed: '/flow wake' must enable ShowStreamlines and ShowTipVortex.");

            studio.CommandInput.Text = "/flow vcrit";
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            if (studio.Viewport.FieldMode != StudioFlowFieldMode.CavitationVCrit)
                throw new InvalidOperationException($"S9 failed: '/flow vcrit' expected CavitationVCrit, got {studio.Viewport.FieldMode}.");

            studio.CommandInput.Text = "/flow yplus";
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            if (studio.Viewport.FieldMode != StudioFlowFieldMode.YPlusWall)
                throw new InvalidOperationException($"S9 failed: '/flow yplus' expected YPlusWall, got {studio.Viewport.FieldMode}.");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckByokConsentGateCadEditAndVerdictNarrative()
    {
        var evalCases = AssistantEvalSuite.GetSuiteDefinition()
            .Where(i => !i.Reserved)
            .SelectMany(i => i.Cases)
            .Where(AssistantEvalSuite.SentToModelWhenLive)
            .ToArray();
        bool evalPhase = false;
        int guidedRequests = 0;
        var pinnedReplies = new System.Collections.Concurrent.ConcurrentQueue<string>();

        using var server = CfdWorkbench.Tests.Shared.LoopbackServer.Start(async ctx =>
        {
            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, System.Text.Encoding.UTF8))
                body = await reader.ReadToEndAsync();
            if (evalPhase)
            {
                using var doc = System.Text.Json.JsonDocument.Parse(body);
                string prompt = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";
                var match = evalCases.First(c => prompt.Contains(c.Prompt, StringComparison.Ordinal));
                await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(
                    ctx.Response, 200, CfdWorkbench.Tests.Shared.LoopbackReply.AnthropicText(match.ExpectedRawResponse).Body);
                return;
            }

            Interlocked.Increment(ref guidedRequests);
            if (!pinnedReplies.TryDequeue(out string? replyJson))
            {
                await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(ctx.Response, 500, """{"error":"no pinned reply"}""");
                return;
            }
            await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(
                ctx.Response, 200, CfdWorkbench.Tests.Shared.LoopbackReply.AnthropicText(replyJson, 110, 75).Body);
        });

        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView { Width = 1280, Height = 800 };
        var window = new Window { Content = studio, Width = 1280, Height = 800 };
        studio.BindController(controller);
        window.Show();
        Settle();

        try
        {
            // Configure BYOK loopback endpoint + key and mint a genuine V3 receipt via AssistantSettingsDialog live eval (H6).
            Wait(controller.Assistant.SaveSettingsAsync(AssistantSettings.CreateDefault() with
            {
                ProviderKind = AssistantProviderKind.Anthropic,
                EndpointUrl = server.BaseUrl,
                ModelId = "claude-fable-5-2",
                TimeoutSeconds = AssistantSettings.MinTimeoutSeconds
            }));
            if (!controller.Assistant.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-studio-loopback-key").Succeeded)
                throw new InvalidOperationException("Failed to save BYOK loopback test key.");

            evalPhase = true;
            var dialog = new CfdWorkbench.Desktop.Assistant.AssistantSettingsDialog(controller.Assistant);
            try
            {
                dialog.Show(window);
                Settle();
                dialog.UseLiveWireEval = true;
                var evalResult = Wait(dialog.RunEvaluationNowAsync())
                    ?? throw new InvalidOperationException("Settings live evaluation returned null.");
                if (!evalResult.Eligibility.GuidedEnabled)
                    throw new InvalidOperationException($"Live eval did not unlock GuidedEnabled: {evalResult.Eligibility}");
            }
            finally
            {
                dialog.Close();
                evalPhase = false;
            }
            Settle();

            // Seed r1 deterministically.
            Wait(studio.ExecuteCommandAsync("/seed wingfoil-freeride --max-span 950mm --area 800cm2 --rider-kg 90 --acknowledge-flagged"));
            WaitIdle(controller, studio);
            if (controller.CurrentRevisionOrdinal != 1)
                throw new InvalidOperationException($"Expected r1 seeded, got r{controller.CurrentRevisionOrdinal}.");
            string r1Id = controller.ActiveSession.Snapshot().AcceptedId;

            // 1. Out-of-Tier-0 NL prompt via Key.Return MUST open inline ByokConsentCard with ZERO pre-consent network requests (SEC-2)!
            var consentCard = studio.FindControl<Border>("ByokConsentCard")
                ?? throw new InvalidOperationException("StudioWorkspaceView missing inline ByokConsentCard.");
            var sendBtn = studio.FindControl<Button>("ByokConsentSendButton")
                ?? throw new InvalidOperationException("StudioWorkspaceView missing ByokConsentSendButton.");
            var cancelBtn = studio.FindControl<Button>("ByokConsentCancelButton")
                ?? throw new InvalidOperationException("StudioWorkspaceView missing ByokConsentCancelButton.");
            var inspectBtn = studio.FindControl<Button>("ByokInspectPayloadButton")
                ?? throw new InvalidOperationException("StudioWorkspaceView missing ByokInspectPayloadButton.");

            const string nlPrompt = "reshape the outer foil for tighter wave pocket turns";
            studio.CommandInput.Focus();
            studio.CommandInput.Text = nlPrompt;
            studio.CommandInput.CaretIndex = nlPrompt.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            WaitForCondition(() => consentCard.IsVisible, "ByokConsentCard open on decline path");

            if (Volatile.Read(ref guidedRequests) != 0)
                throw new InvalidOperationException($"SEC-2 violation: expected 0 pre-consent requests, saw {guidedRequests}.");
            if (!consentCard.Classes.Contains("cli-inline-gate"))
                throw new InvalidOperationException("ByokConsentCard must use Classes='cli-inline-gate' (0 four-sided borders).");

            // SEC-6: Toggling wire preview must keep CollectRenderedCopy() 100% LAB-01 and FR-020 clean!
            inspectBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, inspectBtn));
            WaitIdle(controller, studio);
            foreach (string copy in studio.CollectRenderedCopy())
                AssertStudioCopyClean(copy);

            // Ruling 399 D8: the size is the measured bytes alone; a chat request has no byte limit to state.
            string payloadSize = (studio.FindControl<TextBlock>("ByokPayloadSizeText") ?? throw new InvalidOperationException("Missing ByokPayloadSizeText.")).Text ?? "";

            // Cancel MUST record declined audit entry and send 0 network requests!
            cancelBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, cancelBtn));
            WaitIdle(controller, studio);
            if (consentCard.IsVisible || Volatile.Read(ref guidedRequests) != 0)
                throw new InvalidOperationException("Cancelling ByokConsentCard must close card and send 0 network requests.");
            var auditAfterDecline = Wait(controller.Assistant.ReadAuditEntriesAsync(20));
            if (!auditAfterDecline.Any(a => a.ConsentAction == "declined" &&
                payloadSize == string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{a.PromptUtf8Bytes:N0} B (UTF-8)")))
                throw new InvalidOperationException($"The Studio consent does not show the byte count of the payload alone: '{payloadSize}'.");
            if (!auditAfterDecline.Any(a => a.ConsentAction == "declined"))
                throw new InvalidOperationException("Cancelling ByokConsentCard must record ConsentAction='declined' in audit log.");

            // 2. Consented Send compiles SetChordDimension + AdjustRailSweep + SetTipCornerShape and commits r2!
            //    HOLD-3: Clicking bottom status-bar RunCommandButton while CommandInput is empty MUST NOT implicitly transmit consent,
            //    whereas pressing Return while ByokConsentSendButton has focus (keyboard-first Return -> Return) transmits once!
            var runBtn = studio.FindControl<Button>("RunCommandButton")
                ?? throw new InvalidOperationException("StudioWorkspaceView missing RunCommandButton.");
            string cadReply = $$"""
                {
                  "kind": "geometry-edit",
                  "baseAcceptedId": "{{r1Id}}",
                  "edits": [
                    { "op": "SetChordDimension", "chord": "tip-chord", "targetMm": 28.0 },
                    { "op": "SetTipCornerShape", "shape": "radius" },
                    { "op": "AdjustRailSweep", "rail": "leading", "sweepDeltaDeg": 2.5 }
                  ],
                  "provenance": [
                    { "fieldName": "edits[0]", "tag": "Inferred", "valueDisplay": "28.0 mm tip chord", "reason": "Tighter wave pocket turns" }
                  ]
                }
                """;
            pinnedReplies.Enqueue(cadReply);
            studio.CommandInput.Text = nlPrompt;
            studio.CommandInput.CaretIndex = nlPrompt.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            WaitForCondition(() => consentCard.IsVisible, "ByokConsentCard open on send path");

            // Clicking RunCommandButton on empty CommandInput must NOT transmit ByokConsentCard (HOLD-3)!
            runBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, runBtn));
            WaitIdle(controller, studio);
            if (!consentCard.IsVisible || Volatile.Read(ref guidedRequests) != 0)
                throw new InvalidOperationException($"HOLD-3 violation: empty RunCommandButton click transmitted or closed ByokConsentCard (requests={guidedRequests}).");

            // Keyboard-first Return on focused ByokConsentSendButton transmits once!
            sendBtn.Focus();
            Settle();
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            if (Volatile.Read(ref guidedRequests) != 1)
                throw new InvalidOperationException($"Expected exactly 1 guided network request after consent, saw {guidedRequests}.");
            // FR-165: the valid reply is held as a labeled proposal; nothing mutates before Apply.
            string r1HashBeforeProposal = controller.ActiveSession.Snapshot().SurfaceHash;
            WaitForCondition(() => studio.IsCadProposalPending, "FR-165 proposal card after the assistant reply");
            if (controller.CurrentRevisionOrdinal != 1 || controller.ActiveSession.Snapshot().SurfaceHash != r1HashBeforeProposal)
                throw new InvalidOperationException($"FR-165: a proposal must not mutate the wing before Apply (r{controller.CurrentRevisionOrdinal}).");
            if (studio.CadProposalDiff.Length == 0)
                throw new InvalidOperationException("FR-165: the proposal card must show its before/after rows.");
            AssertStudioCopyClean(studio.CadProposalDiff);
            WaitForCondition(() => studio.FindControl<Button>("CadProposalApplyButton")!.IsFocused, "FR-165 focus on Apply proposal");
            var rejectBtn = studio.FindControl<Button>("CadProposalRejectButton")!;
            rejectBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, rejectBtn));
            WaitIdle(controller, studio);
            if (studio.IsCadProposalPending || controller.CurrentRevisionOrdinal != 1
                || controller.ActiveSession.Snapshot().SurfaceHash != r1HashBeforeProposal || studio.CommandInput.Text != nlPrompt)
                throw new InvalidOperationException($"FR-165: Reject must leave r1 and its hash unchanged and keep the draft (r{controller.CurrentRevisionOrdinal}, text='{studio.CommandInput.Text}').");
            // Send again and apply: one revision.
            pinnedReplies.Enqueue(cadReply);
            studio.CommandInput.CaretIndex = nlPrompt.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            WaitForCondition(() => consentCard.IsVisible, "ByokConsentCard open on the corrected send");
            sendBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, sendBtn));
            WaitIdle(controller, studio);
            ApplyCadProposal(studio, controller);
            if (Volatile.Read(ref guidedRequests) != 2)
                throw new InvalidOperationException($"Expected 2 guided requests after reject and re-send, saw {guidedRequests}.");
            if (controller.CurrentRevisionOrdinal != 2)
                throw new InvalidOperationException($"Expected consented BYOK CadEdit to commit r2, got r{controller.CurrentRevisionOrdinal}.");
            var r2Snap = controller.ActiveSession.Snapshot();
            var r2Guide = GuidedNextActions.Snapshot(r2Snap.Source, r2Snap.AcceptedId, false, false, null);
            double r2FlatTipMm = r2Guide.TipFlatEdgeMeters * 1000.0;
            // SetChordDimension("tip-chord", 28.0) followed by SetTipCornerShape("radius") (12 mm LE / 8 mm TE) yields ~10.9 mm flat tip edge and rounded corners.
            if (r2Guide.TipCornerShape != "radius" || !(r2FlatTipMm < 28.0) || !(r2FlatTipMm >= 5.0))
                throw new InvalidOperationException($"Expected r2 rounded tip corners with flat tip chord carved below 28.0 mm, got shape={r2Guide.TipCornerShape}, flat={r2FlatTipMm:F2} mm.");

            // 3. SEC-5 (AI-BASE-DRIFT): If revision moves while consent is open, Send refuses with AI-BASE-DRIFT (0 wasted network requests!) and keeps r3!
            studio.CommandInput.Text = nlPrompt;
            studio.CommandInput.CaretIndex = nlPrompt.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            WaitForCondition(() => consentCard.IsVisible, "ByokConsentCard open on drift path");

            // Mutate session r2 -> r3 while consent card is awaiting approval.
            Wait(studio.ExecuteCommandAsync("/edit washout -0.5deg"));
            if (controller.CurrentRevisionOrdinal != 3)
                throw new InvalidOperationException("Expected intermediate deterministic edit to advance session to r3.");
            string r3Hash = controller.ActiveSession.Snapshot().SurfaceHash;

            sendBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, sendBtn));
            WaitIdle(controller, studio);
            if (Volatile.Read(ref guidedRequests) != 2)
                throw new InvalidOperationException($"Drifted pre-send consent must send 0 additional requests, saw {guidedRequests - 2}.");
            if (controller.CurrentRevisionOrdinal != 3 || controller.ActiveSession.Snapshot().SurfaceHash != r3Hash)
                throw new InvalidOperationException("Stale BYOK proposal after base revision drift must be refused without mutating r3.");

            // 4. S12: /verdict prepares grounded AI narrative consent by default when V3 is unlocked (0 pre-consent network requests!),
            //    while '/verdict --offline' renders deterministically without opening ByokConsentCard!
            int reqBeforeVerdict = Volatile.Read(ref guidedRequests);
            Wait(studio.ExecuteCommandAsync("/verdict --offline"));
            if (consentCard.IsVisible || Volatile.Read(ref guidedRequests) != reqBeforeVerdict)
                throw new InvalidOperationException("'/verdict --offline' must render deterministically with 0 network requests and no consent card.");

            Wait(studio.ExecuteCommandAsync("/verdict"));
            if (Volatile.Read(ref guidedRequests) != reqBeforeVerdict)
                throw new InvalidOperationException("'/verdict' must make 0 pre-consent network requests (AI-04).");
            if (!consentCard.IsVisible)
                throw new InvalidOperationException("S12: '/verdict' with BYOK V3 unlocked must prepare inline ByokConsentCard by default.");
            cancelBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, cancelBtn));
            WaitIdle(controller, studio);

            var verdictBtn = studio.FindControl<Button>("VerdictAssistantRewriteButton")
                ?? throw new InvalidOperationException("VerdictSurface missing VerdictAssistantRewriteButton (S6).");
            var r3Est = controller.Estimates ?? throw new InvalidOperationException("Missing r3 estimates.");
            string groundedSummary = string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"Your {r3Est.SpanMeters * 1000.0:0} mm wing at aspect ratio {r3Est.AspectRatio:0.00} balances wave carving and glide.");
            pinnedReplies.Enqueue("{\"kind\":\"contextual-qa\",\"text\":" +
                                  System.Text.Json.JsonSerializer.Serialize(groundedSummary) +
                                  ",\"citations\":[\"kb:analysis-cavitation-screen\"]}");

            verdictBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, verdictBtn));
            WaitIdle(controller, studio);
            WaitForCondition(() => consentCard.IsVisible, "ByokConsentCard open for Verdict rewrite");
            if (Volatile.Read(ref guidedRequests) != reqBeforeVerdict)
                throw new InvalidOperationException("Clicking VerdictAssistantRewriteButton must send 0 requests before consent.");

            sendBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, sendBtn));
            WaitIdle(controller, studio);
            if (Volatile.Read(ref guidedRequests) != reqBeforeVerdict + 1)
                throw new InvalidOperationException("Consented Verdict rewrite must send 1 request.");
            var summaryBlock = studio.FindControl<TextBlock>("VerdictSummaryText")!;
            if (!string.Equals(summaryBlock.Text, groundedSummary, StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected VerdictSummaryText updated to grounded prose '{groundedSummary}', got '{summaryBlock.Text}'.");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckSlashCommandAstViewAndDomainPerturbations()
    {
        // HOLD-5: Reflection exhaustiveness gate over view- and orchestrator-consumed StudioSlashCommand AST subtypes
        // (Slice, Flow, Solve, Compare) ensuring every property on those variants has an explicit authoritative
        // StudioWorkspaceView / StudioOrchestrator perturbation check (zero Parse-only or ReceiptLine-only escape hatches).
        var viewSubtypes = new[]
        {
            typeof(StudioSlashCommand.Slice),
            typeof(StudioSlashCommand.Flow),
            typeof(StudioSlashCommand.Solve),
            typeof(StudioSlashCommand.Compare),
            typeof(StudioSlashCommand.Explain)
        };
        var discoveredViewKeys = viewSubtypes
            .SelectMany(st => st.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(p => p.Name is not ("RawCommand" or "EqualityContract"))
                .Select(p => $"{st.Name}.{p.Name}"))
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToArray();

        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView { Width = 1280, Height = 800 };
        studio.BindController(controller);

        // Precondition: Seed.PresetOrPurpose & Seed.RiderMassKg perturb authoritative controller state, and build r1..r3.
        var raceSeed = Wait(studio.ExecuteCommandAsync("/seed wingfoil-race --rider-kg 78 --acknowledge-flagged"));
        string raceHash = controller.Inspection?.Authored.Binding.SurfaceHash ?? "";
        double raceMass = controller.Setup.RiderMassKg;
        var ack = Wait(studio.ExecuteCommandAsync("/seed surf --rider-kg 94 --acknowledge-flagged"));
        if (!raceSeed.Succeeded || !ack.Succeeded || controller.Inspection is null ||
            controller.Inspection.Authored.Binding.SurfaceHash == raceHash ||
            !(Math.Abs(raceMass - 78.0) <= 1e-6) || !(Math.Abs(controller.Setup.RiderMassKg - 94.0) <= 1e-6))
        {
            throw new InvalidOperationException("Seed.PresetOrPurpose / RiderMassKg did not perturb authoritative Setup/Session state.");
        }

        Wait(studio.ExecuteCommandAsync("/edit tip-chord 32mm"));
        Wait(studio.ExecuteCommandAsync("/edit washout -1.0deg"));
        if (controller.CurrentRevisionOrdinal < 3)
            throw new InvalidOperationException($"Expected 3 revisions for Compare perturbation test, got {controller.CurrentRevisionOrdinal}.");

        studio.LoadFlowBundle(BuildSampleFlowBundle(controller.Inspection.Authored.Binding.SurfaceHash));

        SimReqDocument Setup(string flags)
        {
            var outcome = Wait(studio.ExecuteCommandAsync("/solve --points 15kn@3deg " + flags));
            return studio.ActiveSimReqStep?.Document ?? throw new InvalidOperationException(outcome.ReceiptLine);
        }

        var viewPerturbations = new Dictionary<string, Action>(StringComparer.Ordinal)
        {
            ["Slice.Eta"] = () =>
            {
                Wait(studio.ExecuteCommandAsync("/slice 0.24"));
                double sliceA = studio.Viewport.SliceEta;
                Wait(studio.ExecuteCommandAsync("/slice 0.76"));
                double sliceB = studio.Viewport.SliceEta;
                if (!(Math.Abs(sliceA - 0.24) <= 1e-6) || !(Math.Abs(sliceB - 0.76) <= 1e-6) || !(Math.Abs(studio.SliceSlider.Value - 0.76) <= 1e-6))
                    throw new InvalidOperationException($"Slice.Eta failed to perturb Viewport.SliceEta/SliceSlider: {sliceA}, {sliceB}.");
            },
            ["Flow.Field"] = () =>
            {
                Wait(studio.ExecuteCommandAsync("/flow shear"));
                var m1 = studio.Viewport.FieldMode;
                Wait(studio.ExecuteCommandAsync("/flow vcrit"));
                var m2 = studio.Viewport.FieldMode;
                if (m1 != StudioFlowFieldMode.WallShear || m2 != StudioFlowFieldMode.CavitationVCrit)
                    throw new InvalidOperationException($"Flow.Field failed to perturb Viewport.FieldMode: {m1}, {m2}.");
            },
            ["Flow.SliceEta"] = () =>
            {
                Wait(studio.ExecuteCommandAsync("/flow shear --eta 0.35"));
                double e1 = studio.Viewport.SliceEta;
                Wait(studio.ExecuteCommandAsync("/flow shear --eta 0.65"));
                double e2 = studio.Viewport.SliceEta;
                if (!(Math.Abs(e1 - 0.35) <= 1e-6) || !(Math.Abs(e2 - 0.65) <= 1e-6))
                    throw new InvalidOperationException($"Flow.SliceEta failed to perturb Viewport.SliceEta: {e1}, {e2}.");
            },
            ["Flow.TableView"] = () =>
            {
                Wait(studio.ExecuteCommandAsync("/flow cp"));
                var s1 = studio.ActiveRightSurface;
                Wait(studio.ExecuteCommandAsync("/flow cp --table"));
                var s2 = studio.ActiveRightSurface;
                if (s1 != StudioRightSurface.Flow3D || s2 != StudioRightSurface.Table)
                    throw new InvalidOperationException($"Flow.TableView failed to perturb ActiveRightSurface: {s1}, {s2}.");
            },
            ["Solve.PointCount"] = () =>
            {
                Wait(studio.ExecuteCommandAsync("/solve --points 1"));
                Wait(studio.ExecuteCommandAsync("25 kn holding 90 kg at 45 cm depth in salt water at 15 C"));
                int n1 = studio.ActiveSimReqStep?.Document?.Scenarios.Count ?? -1;
                Wait(studio.ExecuteCommandAsync("/solve --points 3"));
                Wait(studio.ExecuteCommandAsync("25 kn holding 90 kg at 45 cm depth in salt water at 15 C"));
                string? asked = studio.ActiveSimReqStep?.MissingSlot;   // three points asked for, one stated: Studio asks, it makes none up
                Wait(studio.ExecuteCommandAsync("15 and 20 kn"));
                int n3 = studio.ActiveSimReqStep?.Document?.Scenarios.Count ?? -1;
                if (n1 != 1 || asked != "speed" || n3 != 3)
                    throw new InvalidOperationException($"Solve.PointCount failed to perturb SimReqDocument.Scenarios.Count: {n1}, {asked}, {n3}.");
            },
            ["Solve.PressureArm"] = () =>
            {
                Wait(studio.ExecuteCommandAsync("/solve --arm cpu"));
                Wait(studio.ExecuteCommandAsync("25 kn holding 90 kg at 45 cm depth in salt water at 15 C"));
                string a1 = studio.ActiveSimReqStep?.Document?.Execution.PressureArm ?? "";
                Wait(studio.ExecuteCommandAsync("/solve --arm gpu"));
                Wait(studio.ExecuteCommandAsync("25 kn holding 90 kg at 45 cm depth in salt water at 15 C"));
                string a2 = studio.ActiveSimReqStep?.Document?.Execution.PressureArm ?? "";
                if (a1 != "cpu_gamg" || a2 != "gpu_petsc4foam")
                    throw new InvalidOperationException($"Solve.PressureArm failed to perturb SimReqDocument.Execution.PressureArm: {a1}, {a2}.");
            },
            ["Solve.Experiment"] = () =>
            {
                Wait(studio.ExecuteCommandAsync("/solve"));
                Wait(studio.ExecuteCommandAsync("28 kn holding 90 kg at 45 cm depth in salt water at 15 C"));
                bool plain = studio.ActiveSimReqStep?.Ready == true;
                Wait(studio.ExecuteCommandAsync("/solve --experiment"));
                bool flagged = studio.ActiveSimReqStep?.Ready == true;
                if (plain || !flagged)
                    throw new InvalidOperationException($"Solve.Experiment failed to perturb the setup's readiness at 28 knots: {plain}, {flagged}.");
            },
            ["Solve.Fresh"] = () =>
            {
                var fresh = Setup("--water fresh --water-temp 18 --depth 45cm");
                var salt = Setup("--water salt --water-temp 18 --depth 45cm");
                if (fresh.Physics.WaterKind != "ittc_freshwater" || salt.Physics.WaterKind != "ittc_seawater")
                    throw new InvalidOperationException("Solve.Fresh failed to change the setup's water kind.");
            },
            ["Solve.WaterTempC"] = () =>
            {
                var cold = Setup("--water fresh --water-temp 15 --depth 45cm");
                var warm = Setup("--water fresh --water-temp 18 --depth 45cm");
                if (cold.Physics.WaterTemp is not { Value: 15, Unit: "C" } || warm.Physics.WaterTemp is not { Value: 18, Unit: "C" })
                    throw new InvalidOperationException("Solve.WaterTempC failed to change the setup's temperature.");
            },
            ["Solve.DepthMeters"] = () =>
            {
                var shallow = Setup("--water fresh --water-temp 18 --depth 45cm");
                var deep = Setup("--water fresh --water-temp 18 --depth 80cm");
                if (shallow.Scenarios.Single().DepthRef is not { Value: 0.45, Unit: "m" } || deep.Scenarios.Single().DepthRef is not { Value: 0.8, Unit: "m" })
                    throw new InvalidOperationException("Solve.DepthMeters failed to change the setup's depth.");
            },
            ["Solve.StopOnFail"] = () =>
            {
                // Item 25: the sweep being asked keeps its rule on a point that does not converge until its confirm; no sweep runs here.
                Wait(studio.ExecuteCommandAsync("/solve sweep --speeds 15,20 --angle 3deg"));
                bool? next = studio.SweepStopsOnFail;
                Wait(studio.ExecuteCommandAsync("/solve sweep --speeds 15,20 --angle 3deg --on-fail stop"));
                bool? stop = studio.SweepStopsOnFail;
                Wait(studio.ExecuteCommandAsync("/solve"));
                if (next != false || stop != true || studio.SweepStopsOnFail is not null)
                    throw new InvalidOperationException($"Solve.StopOnFail failed to perturb the sweep being asked: {next}, {stop}, {studio.SweepStopsOnFail}.");
            },
            ["Solve.SquaredTipMillimetres"] = () =>
            {
                // This wing has no squared tip: a confirm that agrees to one is refused by name, and a plain one gets past that question.
                controller.CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing);   // never this computer's solver
                string? Confirmed(string command)
                {
                    Wait(studio.ExecuteCommandAsync("/solve"));
                    Wait(studio.ExecuteCommandAsync("25 kn holding 90 kg at 45 cm depth in salt water at 15 C"));
                    return Wait(studio.ExecuteCommandAsync(command)).RefusalCode;
                }
                string? plain = Confirmed("/solve confirm"), agreed = Confirmed("/solve confirm --squared-tip 4.6");
                if (plain == CfdWorkbench.Core.CfdRun.WingShapeRule.RefusalCode || agreed != CfdWorkbench.Core.CfdRun.WingShapeRule.RefusalCode)
                    throw new InvalidOperationException($"Solve.SquaredTipMillimetres failed to perturb the confirm: {plain}, {agreed}.");
            },
            ["Solve.Points"] = () =>
            {
                Wait(studio.ExecuteCommandAsync("/solve --points 15kn@3deg"));
                Wait(studio.ExecuteCommandAsync("45 cm deep in salt water at 15 C"));
                var one = studio.ActiveSimReqStep?.Document?.Scenarios;
                Wait(studio.ExecuteCommandAsync("/solve --points 15kn@3deg,20kn@90kg"));
                Wait(studio.ExecuteCommandAsync("45 cm deep in salt water at 15 C"));
                var two = studio.ActiveSimReqStep?.Document?.Scenarios;
                if (one is not [{ Speed.Value: 15 }] || two is not [{ Speed.Value: 15, TrimKind: "fixed_alpha" }, { Speed.Value: 20, TrimKind: "hold_load" }])
                    throw new InvalidOperationException($"Solve.Points failed to perturb SimReqDocument.Scenarios: {one?.Count}, {two?.Count}.");
            },
            ["Solve.Action"] = () =>
            {
                Wait(studio.ExecuteCommandAsync("/solve"));
                controller.CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing);   // never this computer's solver
                var uxPrepare = studio.UxState;
                Wait(studio.ExecuteCommandAsync("25 kn holding 90 kg at 45 cm depth in salt water at 15 C"));
                Wait(studio.ExecuteCommandAsync("/solve status"));
                bool readyPreserved = studio.ActiveSimReqStep?.Ready == true;
                Wait(studio.ExecuteCommandAsync("/solve confirm"));
                var uxAfterConfirm = studio.UxState;
                if (uxPrepare != StudioUxState.CfdGrilling || !readyPreserved || uxAfterConfirm == StudioUxState.CfdGrilling)
                    throw new InvalidOperationException("Solve.Action failed to perturb UxState / SimReq confirmation state.");
            },
            ["Compare.BaseRevision"] = () =>
            {
                Wait(studio.ExecuteCommandAsync("/compare r1 r3"));
                string cmp13 = string.Join("\n", studio.CollectRenderedCopy());
                Wait(studio.ExecuteCommandAsync("/compare r2 r3"));
                string cmp23 = string.Join("\n", studio.CollectRenderedCopy());
                if (cmp13 == cmp23 || !cmp13.Contains("r1", StringComparison.Ordinal))
                    throw new InvalidOperationException("Compare.BaseRevision failed to perturb rendered TableComparisonRows.");
            },
            ["Compare.ComparedRevision"] = () =>
            {
                Wait(studio.ExecuteCommandAsync("/compare r1 r2"));
                string cmp12 = string.Join("\n", studio.CollectRenderedCopy());
                Wait(studio.ExecuteCommandAsync("/compare r1 r3"));
                string cmp13 = string.Join("\n", studio.CollectRenderedCopy());
                if (cmp12 == cmp13 || !cmp13.Contains("r3", StringComparison.Ordinal))
                    throw new InvalidOperationException("Compare.ComparedRevision failed to perturb rendered TableComparisonRows.");
            },
            ["Explain.Topic"] = () =>
            {
                Wait(studio.ExecuteCommandAsync("/explain the foil section choice --offline"));
                string secSummary = studio.StreamEntries[^1].Summary;
                Wait(studio.ExecuteCommandAsync("/explain planform --offline"));
                string planSummary = studio.StreamEntries[^1].Summary;
                if (secSummary == planSummary ||
                    !secSummary.Contains("camber", StringComparison.OrdinalIgnoreCase) ||
                    !planSummary.Contains("taper", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Explain.Topic failed to perturb StudioWorkspaceView stream rationale.");
                }
            },
            ["Explain.ForceOffline"] = () =>
            {
                Wait(studio.ExecuteCommandAsync("/explain section"));
                string defaultKind = studio.StreamEntries[^1].Kind;
                Wait(studio.ExecuteCommandAsync("/explain section --offline"));
                string offlineKind = studio.StreamEntries[^1].Kind;
                if (defaultKind == offlineKind || defaultKind != "explain" || offlineKind != "explain-offline")
                    throw new InvalidOperationException($"Explain.ForceOffline failed to perturb StudioStreamEntry.Kind: '{defaultKind}' vs '{offlineKind}'.");
            }
        };

        var uncoveredView = discoveredViewKeys.Where(k => !viewPerturbations.ContainsKey(k)).ToArray();
        if (uncoveredView.Length > 0)
            throw new InvalidOperationException($"Uncovered Studio view AST field(s) in StudioDesktopTests (HOLD-5): {string.Join(", ", uncoveredView)}");
        var staleView = viewPerturbations.Keys.Where(k => !discoveredViewKeys.Contains(k, StringComparer.Ordinal)).ToArray();
        if (staleView.Length > 0)
            throw new InvalidOperationException($"Stale Studio view perturbation key(s): {string.Join(", ", staleView)}");

        foreach (var (_, check) in viewPerturbations)
            check();
    }

    private static void WaitForCondition(Func<bool> condition, string description)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            Dispatcher.UIThread.RunJobs();
            if (clock.Elapsed > TimeSpan.FromSeconds(10))
                throw new TimeoutException($"Timed out waiting for {description}.");
            Thread.Sleep(5);
        }
        Dispatcher.UIThread.RunJobs();
    }

    private static void AssertStudioCopyClean(string copy)
    {
        var lab = Lab01CopyLint.CheckText(copy);
        if (!lab.Passed)
            throw new InvalidOperationException($"Studio copy failed Lab01CopyLint ({lab.Violations[0].Snippet}): {copy}");
        var banned = Lab01BannedRegex.Match(copy);
        if (banned.Success)
            throw new InvalidOperationException($"Studio copy matched LAB-01 banned claim '{banned.Value}': {copy}");
        string cleaned = copy.Replace("UTF-8", "", StringComparison.Ordinal).Replace("SHA-256", "", StringComparison.Ordinal);
        var fr020 = Fr020InternalIdRegex.Match(cleaned);
        if (fr020.Success)
            throw new InvalidOperationException($"Studio copy matched FR-020 internal ID '{fr020.Value}': {copy}");
    }

    private static double ContrastRatio(Avalonia.Media.Color a, Avalonia.Media.Color b)
    {
        static double Channel(byte c)
        {
            double s = c / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        double la = 0.2126 * Channel(a.R) + 0.7152 * Channel(a.G) + 0.0722 * Channel(a.B);
        double lb = 0.2126 * Channel(b.R) + 0.7152 * Channel(b.G) + 0.0722 * Channel(b.B);
        double hi = Math.Max(la, lb);
        double lo = Math.Min(la, lb);
        return (hi + 0.05) / (lo + 0.05);
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
    }

    internal static void WaitIdle(WorkbenchController controller, StudioWorkspaceView? studio = null)
    {
        static bool IsBusy(WorkbenchController c, StudioWorkspaceView? s) =>
            c.Gesture != GestureState.Idle || s?.IsSubmittingCommand == true || s?.IsWorkingOutVerdict == true ||
            s?.IsEstimatingAtFlow == true || s?.IsWorkingOutPreview == true || s?.IsWorkingOutScorecard == true;

        var deadline = Stopwatch.StartNew();
        while (true)
        {
            Dispatcher.UIThread.RunJobs();
            if (!IsBusy(controller, studio))
            {
                Dispatcher.UIThread.RunJobs();
                if (!IsBusy(controller, studio))
                    return;
            }
            if (deadline.Elapsed > TimeSpan.FromSeconds(90))
                throw new TimeoutException(
                    $"Timed out waiting for Studio/Controller idle (Gesture={controller.Gesture}, Submitting={studio?.IsSubmittingCommand}, Verdict={studio?.IsWorkingOutVerdict}, Flow={studio?.IsEstimatingAtFlow}, Preview={studio?.IsWorkingOutPreview}, Scorecard={studio?.IsWorkingOutScorecard}).");
            Thread.Sleep(5);
        }
    }

    private static void Wait(Task task)
    {
        var deadline = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            if (deadline.Elapsed > TimeSpan.FromSeconds(30))
                throw new TimeoutException("Timed out waiting for async UI task.");
            Thread.Sleep(5);
        }
        task.GetAwaiter().GetResult();
    }

    private static T Wait<T>(Task<T> task)
    {
        var deadline = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            if (deadline.Elapsed > TimeSpan.FromSeconds(30))
                throw new TimeoutException("Timed out waiting for async UI task.");
            Thread.Sleep(5);
        }
        return task.GetAwaiter().GetResult();
    }

    private static void PressKey(Window window, Key key, KeyModifiers modifiers)
    {
        var focused = window.FocusManager?.GetFocusedElement() as Visual ?? window;
        var down = new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Source = focused,
            Key = key,
            KeyModifiers = modifiers
        };
        for (Visual? at = focused; at is not null && !down.Handled; at = at.GetVisualParent())
        {
            if (at is InputElement element)
            {
                foreach (var binding in element.KeyBindings)
                {
                    binding.TryHandle(down);
                    if (down.Handled) break;
                }
            }
        }
        if (!down.Handled)
            (focused as Interactive)?.RaiseEvent(down);
    }

    internal static FlowArtifactBundle BuildSampleFlowBundle(string? surfaceHash = null, bool presetOnlySlices = false)
    {
        const double halfSpan = 0.46;
        const double rootChord = 0.14;
        const int spanSteps = 13;
        const int chordSteps = 7;

        var samples = new List<FlowSurfaceSample>(spanSteps * chordSteps * 2);
        var slices = new List<FlowSectionSlice>();

        for (int i = 0; i < spanSteps; i++)
        {
            double eta = -0.96 + (1.92 * i) / (spanSteps - 1);
            double absEta = Math.Abs(eta);
            double chord = rootChord * (1.0 - 0.45 * absEta * absEta);
            double y = eta * halfSpan;
            var upper = new List<FlowSurfaceSample>(chordSteps);
            var lower = new List<FlowSurfaceSample>(chordSteps);

            for (int j = 0; j < chordSteps; j++)
            {
                double xc = j / (double)(chordSteps - 1);
                double x = (xc - 0.25) * chord;
                double t = 0.055 * chord * Math.Sin(Math.PI * xc);
                double cpUpper = -1.15 * (1.0 - 0.45 * absEta * absEta) * Math.Sin(Math.PI * xc);
                double cfUpper = (absEta > 0.78 && xc > 0.72) ? -0.0005 : 0.0024;
                double vCrit = 27.5 + 4.0 * absEta;
                var up = new FlowSurfaceSample(eta, xc, true, x, y, t, cpUpper, cfUpper, cfUpper * 80000.0, 0.78, vCrit);
                var lo = new FlowSurfaceSample(eta, xc, false, x, y, -t, 0.22 * (1.0 - xc), 0.0021, 170.0, 0.76, 36.0);
                upper.Add(up);
                lower.Add(lo);
                samples.Add(up);
                samples.Add(lo);
            }

            if (!presetOnlySlices)
            {
                slices.Add(new FlowSectionSlice(
                    eta, y, chord, "naca-4412", upper, lower,
                    upper.Min(s => s.Cp),
                    upper.Min(s => s.VCritKnots),
                    upper.Min(s => s.CfX),
                    upper.Any(s => s.CfX <= 0)));
            }
        }

        if (presetOnlySlices)
        {
            double[] presetEtas = [0.00, 0.38, 0.85];
            foreach (double pe in presetEtas)
            {
                double chord = rootChord * (1.0 - 0.45 * pe * pe);
                slices.Add(new FlowSectionSlice(
                    pe, pe * halfSpan, chord, "naca-4412",
                    samples.Where(s => s.IsUpper && Math.Abs(s.Eta - pe) < 0.2).Take(chordSteps).ToArray(),
                    samples.Where(s => !s.IsUpper && Math.Abs(s.Eta - pe) < 0.2).Take(chordSteps).ToArray(),
                    -1.10, 28.0, 0.0020, false));
            }
        }

        var pins = new List<FlowHotspotPin>
        {
            new("pin-cp", "suction-peak", "Suction peak", "Peak negative pressure on mid-span upper surface.",
                0.38, 0.28, 0.01, 0.38 * halfSpan, 0.008, -1.12, "Cp", "naca-4412", "/edit tc +0.5%"),
            new("pin-shear", "shear-reversal", "Outer-tip shear reversal", "Trailing-edge skin-friction reversal near outer tip.",
                0.85, 0.85, 0.06, 0.85 * halfSpan, 0.004, -0.0005, "Cf,x", "naca-4412", "/edit washout -0.6deg")
        };

        var streamlines = new List<FlowStreamline3D>
        {
            new("sl-1", 0.20, [new(-0.08, 0.09, 0.01), new(0.02, 0.09, 0.012), new(0.22, 0.09, 0.005)], "completed"),
            new("sl-2", 0.60, [new(-0.08, 0.27, 0.01), new(0.02, 0.27, 0.011), new(0.22, 0.27, 0.004)], "completed")
        };

        var ribbons = new List<FlowVortexRibbon3D>
        {
            new("vortex-sb", 0.14, [new(0.08, halfSpan, 0.0), new(0.20, halfSpan * 0.99, 0.01), new(0.36, halfSpan * 0.98, 0.015)], 0.014),
            new("vortex-pt", 0.14, [new(0.08, -halfSpan, 0.0), new(0.20, -halfSpan * 0.99, 0.01), new(0.36, -halfSpan * 0.98, 0.015)], 0.014)
        };

        string hash = surfaceHash ?? new string('a', 64);
        var prov = new FlowArtifactProvenance("run-studio-test", "rev-studio-test", hash, new string('b', 64),
            "1200", "v2512", "kOmegaSST", 12.86, 2.5, 1026.02, 1671.0, 0.45, false);

        return new FlowArtifactBundle(
            "bundle-studio-test", new string('c', 64), prov, 2_400_000,
            samples, pins, slices, streamlines, ribbons,
            Cl: 0.185, Cd: 0.0092, YPlusP95: 0.78, MinCp: -1.15, MinVCritKnots: 27.5, HasShearReversal: true);
    }

    private static void CheckFreeTextWorkflowIsAiFirstInitialFoilAndRefinement()
    {
        const string initialBrief = """
            create a new foil for wingfoiling in free-ride (bump and jump) and wave-riding
            - 90KG rider, 8kts to 20+ kts, cavitation ~30kts
            - Limit span to under 950mm, AR > 8, Area 600-800 cm2
            - Stiff high-modulus layup
            - Candidate foils for inspiration: F4 Orca and Piranha, F-One Sk8, KT Halo and Solus
            """;

        var evalCases = AssistantEvalSuite.GetSuiteDefinition()
            .Where(i => !i.Reserved)
            .SelectMany(i => i.Cases)
            .Where(AssistantEvalSuite.SentToModelWhenLive)
            .ToArray();
        int evalPhase = 0;
        int guidedRequests = 0;
        var pinnedReplies = new System.Collections.Concurrent.ConcurrentQueue<string>();

        using var server = CfdWorkbench.Tests.Shared.LoopbackServer.Start(async ctx =>
        {
            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, System.Text.Encoding.UTF8))
                body = await reader.ReadToEndAsync();
            if (Volatile.Read(ref evalPhase) == 1)
            {
                using var doc = System.Text.Json.JsonDocument.Parse(body);
                string prompt = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";
                var match = evalCases.First(c => prompt.Contains(c.Prompt, StringComparison.Ordinal));
                await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(
                    ctx.Response, 200, CfdWorkbench.Tests.Shared.LoopbackReply.AnthropicText(match.ExpectedRawResponse).Body);
                return;
            }

            Interlocked.Increment(ref guidedRequests);
            if (!pinnedReplies.TryDequeue(out string? replyJson))
            {
                await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(ctx.Response, 500, """{"error":"no pinned reply"}""");
                return;
            }
            await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(
                ctx.Response, 200, CfdWorkbench.Tests.Shared.LoopbackReply.AnthropicText(replyJson, 150, 120).Body);
        });

        var window = new MainWindow(null, startInStudio: true) { Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle();
            var studio = window.StudioView;
            var controller = window.Shell.Controller;
            var consentCard = studio.FindControl<Border>("ByokConsentCard")
                ?? throw new InvalidOperationException("Missing ByokConsentCard.");
            var sendBtn = studio.FindControl<Button>("ByokConsentSendButton")
                ?? throw new InvalidOperationException("Missing ByokConsentSendButton.");
            var hashBlock = studio.FindControl<TextBlock>("ByokPayloadHashText")
                ?? throw new InvalidOperationException("Missing ByokPayloadHashText.");

            // (a) V2-only receipt with API key MUST NOT unlock initial foil synthesis and MUST NOT silently seed a preset!
            Wait(controller.Assistant.SaveSettingsAsync(AssistantSettings.CreateDefault() with
            {
                ProviderKind = AssistantProviderKind.Anthropic,
                EndpointUrl = server.BaseUrl,
                ModelId = "claude-studio-ai-first-v3",
                TimeoutSeconds = AssistantSettings.MinTimeoutSeconds
            }));
            if (!controller.Assistant.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-studio-phase4-desktop-test").Succeeded)
                throw new InvalidOperationException("Failed to save BYOK test key.");
            GuidedDesktopStoryTests.SeedPriorV2Receipt(controller.Assistant);

            var v2BlockedOut = Wait(studio.ExecuteCommandAsync(initialBrief));
            WaitIdle(controller, studio);
            if (v2BlockedOut.Succeeded || controller.Inspection is not null || consentCard.IsVisible || Volatile.Read(ref guidedRequests) != 0)
                throw new InvalidOperationException("V2-only receipt MUST refuse initial foil synthesis cleanly without opening consent or silently seeding a preset.");
            if (!studio.StreamEntries[^1].ShowConfigureAssistant ||
                string.IsNullOrWhiteSpace(studio.StreamEntries[^1].RepairCommand))
            {
                throw new InvalidOperationException("V2-locked initial brief must expose Configure assistant + explicit offline /seed chip.");
            }

            // (b) Mint genuine V3 Live receipt through AssistantSettingsDialog (H6), then submit free-text initial brief:
            //     Consent A (RequirementDecomp) -> Consent B (CandidateIntentDelta) -> Certified r1 rendered in 3D while staying in Studio!
            Volatile.Write(ref evalPhase, 1);
            var settingsDlg = new CfdWorkbench.Desktop.Assistant.AssistantSettingsDialog(controller.Assistant);
            try
            {
                settingsDlg.Show(window);
                Settle();
                var evalRes = Wait(settingsDlg.RunEvaluationNowAsync())
                    ?? throw new InvalidOperationException("Live eval returned null.");
                if (!evalRes.Eligibility.GuidedEnabled)
                    throw new InvalidOperationException("Expected V3 GuidedEnabled == true.");
            }
            finally
            {
                settingsDlg.Close();
                Volatile.Write(ref evalPhase, 0);
            }
            Settle();

            const string decompJson = """
                {
                  "kind": "requirement-decomp",
                  "foilReq": "foilreq \"1.0\" {\n  brief { discipline: wingfoil-freeride; skill: advanced; }\n  rider { mass: 90 kg @stated; }\n  water { kind: salt @defaulted; temp: 15 C @defaulted; depth_ref: 0.45 m @defaulted; }\n  envelope {\n    max_span: <= 950 mm hard @stated;\n    target_ar: >= 8.0 soft(0.8) @stated;\n    target_area: ~ 760 cm2 soft(0.8) @stated;\n  }\n  reference \"F4 Orca\" { traits: [high-aspect-glide, pitch-stability]; policy: \"conceptual-only-no-proprietary-geometry\"; confidence: Flagged; }\n  reference \"F-One Sk8\" { traits: [responsive-carve, ventilation-recovery]; policy: \"conceptual-only-no-proprietary-geometry\"; confidence: Flagged; }\n  reference \"KT Halo\" { traits: [tight-turns, rail-to-rail]; policy: \"conceptual-only-no-proprietary-geometry\"; confidence: Flagged; }\n  objectives {\n    takeoff_speed: <= 8.0 kn high @stated;\n    top_speed: >= 20.0 kn medium @stated;\n    cavitation_ceiling: >= 30.0 kn high @stated;\n  }\n}\n",
                  "summary": "90 kg wingfoil freeride and wave brief under 950 mm hard span cap.",
                  "provenance": [
                    { "fieldName": "rider.mass", "tag": "Stated", "valueDisplay": "90 kg", "reason": "User brief" }
                  ]
                }
                """;
            const string candidateJson = """
                {
                  "kind": "candidate-intent-delta",
                  "spanMeters": 0.910,
                  "areaSquareMeters": 0.0810,
                  "taper": 0.36,
                  "rootThicknessRatio": 0.118,
                  "anhedralDeg": -4.0,
                  "washoutDeg": -1.4,
                  "sweepQuarterChordDeg": 4.5,
                  "tipLeRadiusMm": 8.0,
                  "tipTeRadiusMm": 5.0,
                  "rootProfileId": "cfdw-surf-118",
                  "tipProfileId": "cfdw-surf-105",
                  "provenance": [
                    { "fieldName": "spanMeters", "tag": "Inferred", "valueDisplay": "910 mm", "reason": "Under 950 mm cap" },
                    { "fieldName": "rootProfileId", "tag": "Inferred", "valueDisplay": "cfdw-surf-118", "reason": "Admitted GEN wave/freeride section" }
                  ]
                }
                """;
            pinnedReplies.Enqueue(decompJson);
            pinnedReplies.Enqueue(candidateJson);

            studio.CommandInput.Focus();
            studio.CommandInput.Text = initialBrief;
            studio.CommandInput.CaretIndex = initialBrief.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            WaitForCondition(() => consentCard.IsVisible, "ByokConsentCard open for Consent A (RequirementDecomp)");

            if (Volatile.Read(ref guidedRequests) != 0 || controller.Inspection is not null)
                throw new InvalidOperationException("Consent A must send 0 pre-consent HTTP requests and keep Inspection == null.");
            string consentAHash = hashBlock.Text ?? "";

            // Confirm Consent A -> sends 1 HTTP request (RequirementDecomp), merges FoilReq2 stiffness, opens the Stage 1 physics-tension question for 8 kn on 760 cm2; answering it opens Consent B (0 second HTTP requests yet)!
            sendBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, sendBtn));
            WaitIdle(controller, studio);
            int stage1Answered = 0;
            while (!consentCard.IsVisible && studio.UxState == StudioUxState.Grilling && stage1Answered++ < 6)
            {
                Wait(studio.ExecuteCommandAsync("1"));
                WaitIdle(controller, studio);
            }
            if (stage1Answered == 0)
                throw new InvalidOperationException("Expected Stage 1 physical-tension question for 8 kn takeoff on 760 cm2 before Consent B.");
            WaitForCondition(() => consentCard.IsVisible, "ByokConsentCard open for Consent B (CandidateIntentDelta)");

            if (Volatile.Read(ref guidedRequests) != 1)
                throw new InvalidOperationException($"Expected exactly 1 HTTP request after Consent A before Consent B confirmation, saw {guidedRequests}.");
            if (controller.Inspection is not null)
                throw new InvalidOperationException("Inspection must remain null until Consent B (CandidateIntentDelta) is confirmed.");
            string consentBHash = hashBlock.Text ?? "";
            if (string.IsNullOrWhiteSpace(consentBHash) || string.Equals(consentAHash, consentBHash, StringComparison.Ordinal))
                throw new InvalidOperationException($"Consent A ('{consentAHash}') and Consent B ('{consentBHash}') must carry distinct SHA-256 payload hashes.");
            if (studio.ActiveFoilReq is null || studio.ActiveFoilReq.References.Count != 3 || studio.ActiveFoilReq.Stiffness is null)
                throw new InvalidOperationException("Consent A must populate ActiveFoilReq preserving all 3 conceptual references AND FoilReq 2.0 stiffness block.");

            // Confirm Consent B -> sends 2nd HTTP request, materializes Certified FoilDSL 4.3 r1 via HandoffNotebookCandidate while keeping Studio active!
            sendBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, sendBtn));
            WaitIdle(controller, studio);

            if (Volatile.Read(ref guidedRequests) != 2)
                throw new InvalidOperationException($"Expected 2 total HTTP requests after Consent B, saw {guidedRequests}.");
            if (!window.IsStudioActive)
                throw new InvalidOperationException("Committing AI initial candidate r1 MUST keep Studio active (never jump away to Manual Workbench CAD).");
            if (controller.CurrentRevisionOrdinal != 1 || controller.Inspection is null || controller.Inspection.Geometry.Status != GeometryStatus.Certified)
                throw new InvalidOperationException("Consent B must commit Certified r1 geometry.");
            if (!(Math.Abs((controller.Estimates?.SpanMeters ?? 0.0) - 0.910) <= 0.005))
                throw new InvalidOperationException($"Expected AI candidate span ~910 mm (never 800 mm preset clone), got {(controller.Estimates?.SpanMeters ?? 0.0) * 1000.0:0.0} mm.");
            WaitIdle(controller, studio);   // the verdict is worked out beside the window
            if (studio.LatestLocalEvaluation is null)
                throw new InvalidOperationException("Consent B handoff must populate LatestLocalEvaluation without another act.");
            var r1RenderStats = studio.Viewport.BuildRenderStats(new Size(720, 480));
            if (r1RenderStats.MeshTriangleCount < 500)
                throw new InvalidOperationException($"AI-synthesized r1 must render >= 500 3D triangles immediately, got {r1RenderStats.MeshTriangleCount}.");

            // (c) Open-wing free-text refinement (S11) with comparative words grills first (Ruling #2), then prepares AI-first CadEdit consent (plus secondary 'Apply offline /edit' button)!
            string r1AcceptedId = controller.ActiveSession.Snapshot().AcceptedId;
            const string compPrompt = "make the tip chord smaller and more rounded";
            studio.CommandInput.Text = compPrompt;
            studio.CommandInput.CaretIndex = compPrompt.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);

            if (studio.ActiveEditGrill is null || consentCard.IsVisible)
                throw new InvalidOperationException("Comparative open-wing prompt under V3 must enter comparative grilling BEFORE preparing ByokConsentCard (Ruling #2).");

            for (int q = 1; q <= 2; q++)
            {
                studio.CommandInput.Text = "1";
                studio.CommandInput.CaretIndex = 1;
                PressKey(window, Key.Return, KeyModifiers.None);
                WaitIdle(controller, studio);
            }

            WaitForCondition(() => consentCard.IsVisible, "ByokConsentCard open for AI-first CadEdit after comparative grilling");
            if (Volatile.Read(ref guidedRequests) != 2 || controller.CurrentRevisionOrdinal != 1)
                throw new InvalidOperationException("Completing comparative grilling under V3 must prepare ByokConsentCard (0 unconsented requests, r1 untouched before Send).");

            var offlineEditSecondaryBtn = studio.FindControl<Button>("ByokOfflineFallbackButton")
                ?? throw new InvalidOperationException("ByokConsentCard missing secondary ByokOfflineFallbackButton ('Apply offline /edit').");
            if (!offlineEditSecondaryBtn.IsVisible)
                throw new InvalidOperationException("ByokOfflineFallbackButton must be visible when an exact Tier-0 /edit plan exists.");

            string cadEditJson = $$"""
                {
                  "kind": "geometry-edit",
                  "baseAcceptedId": "{{r1AcceptedId}}",
                  "edits": [
                    { "op": "SetChordDimension", "chord": "tip-chord", "targetMm": 28.0 },
                    { "op": "SetTipCornerShape", "shape": "radius" }
                  ],
                  "provenance": [
                    { "fieldName": "edits[0]", "tag": "Stated", "valueDisplay": "28.0 mm tip chord", "reason": "Clarified comparative target" }
                  ]
                }
                """;
            pinnedReplies.Enqueue(cadEditJson);
            sendBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, sendBtn));
            WaitIdle(controller, studio);
            ApplyCadProposal(studio, controller);

            if (Volatile.Read(ref guidedRequests) != 3 || controller.CurrentRevisionOrdinal != 2)
                throw new InvalidOperationException($"Consented AI-first CadEdit must send 1 request and commit r2 (requests={guidedRequests}, rev=r{controller.CurrentRevisionOrdinal}).");

            // Also verify quantified open-wing free-text prompt ('set span to 895mm') opens AI-first ByokConsentCard AND clicking secondary 'Apply offline /edit' commits r3 with 0 network calls!
            studio.CommandInput.Text = "set span to 895mm";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            WaitForCondition(() => consentCard.IsVisible, "ByokConsentCard open for quantified free-text edit");
            if (Volatile.Read(ref guidedRequests) != 3 || controller.CurrentRevisionOrdinal != 2)
                throw new InvalidOperationException("Quantified free-text edit under V3 must route AI-first to ByokConsentCard, not preemptively execute regex.");

            offlineEditSecondaryBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, offlineEditSecondaryBtn));
            WaitIdle(controller, studio);
            if (consentCard.IsVisible || Volatile.Read(ref guidedRequests) != 3 || controller.CurrentRevisionOrdinal != 3)
                throw new InvalidOperationException("Clicking secondary 'Apply offline /edit' on ByokConsentCard must decline/close consent with 0 HTTP requests and apply r3 deterministically.");

            // (d) Explicit /slash commands MUST send 0 HTTP requests even when BYOK V3 is unlocked (AI-01)!
            int reqBeforeSlash = Volatile.Read(ref guidedRequests);
            Wait(studio.ExecuteCommandAsync("/edit washout -0.8deg"));
            Wait(studio.ExecuteCommandAsync("/slice 0.55"));
            Wait(studio.ExecuteCommandAsync("/verdict --offline"));
            WaitIdle(controller, studio);
            if (Volatile.Read(ref guidedRequests) != reqBeforeSlash || controller.CurrentRevisionOrdinal != 4)
                throw new InvalidOperationException($"Explicit /slash commands must send 0 HTTP requests and commit r4 (requestsDelta={Volatile.Read(ref guidedRequests) - reqBeforeSlash}, rev=r{controller.CurrentRevisionOrdinal}).");

            // (e) S10: Clicking Stage1SeedFromBriefButton under BYOK V3 prepares AI-first CandidateIntentDelta consent (0 pre-consent HTTP requests), never silent /seed!
            Wait(studio.ExecuteCommandAsync("/grill"));
            var stage1SeedBtn = studio.FindControl<Button>("Stage1SeedFromBriefButton")
                ?? throw new InvalidOperationException("Missing Stage1SeedFromBriefButton.");
            var cancelBtn = studio.FindControl<Button>("ByokConsentCancelButton")
                ?? throw new InvalidOperationException("Missing ByokConsentCancelButton.");
            stage1SeedBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, stage1SeedBtn));
            WaitIdle(controller, studio);
            WaitForCondition(() => consentCard.IsVisible, "ByokConsentCard open on Stage1SeedFromBriefButton click (S10)");
            if (Volatile.Read(ref guidedRequests) != reqBeforeSlash || controller.CurrentRevisionOrdinal != 4)
                throw new InvalidOperationException("Stage1SeedFromBriefButton under V3 must prepare ByokConsentCard with 0 pre-consent HTTP requests and 0 silent /seed commits.");
            cancelBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, cancelBtn));
            WaitIdle(controller, studio);

            foreach (string copy in studio.CollectRenderedCopy())
                AssertStudioCopyClean(copy);
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckExplainCommandAutocompleteAiFirstAndOfflineFallback()
    {
        var evalCases = AssistantEvalSuite.GetSuiteDefinition()
            .Where(i => !i.Reserved)
            .SelectMany(i => i.Cases)
            .ToArray();
        int evalPhase = 0;
        int explainRequests = 0;
        string lastSentWireBody = "";
        var pinnedReplies = new System.Collections.Concurrent.ConcurrentQueue<string>();

        using var server = CfdWorkbench.Tests.Shared.LoopbackServer.Start(async ctx =>
        {
            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, System.Text.Encoding.UTF8))
                body = await reader.ReadToEndAsync();
            if (Volatile.Read(ref evalPhase) == 1)
            {
                using var doc = System.Text.Json.JsonDocument.Parse(body);
                string prompt = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";
                var match = evalCases.First(c => prompt.Contains(c.Prompt, StringComparison.Ordinal));
                await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(
                    ctx.Response, 200, CfdWorkbench.Tests.Shared.LoopbackReply.AnthropicText(match.ExpectedRawResponse).Body);
                return;
            }

            Volatile.Write(ref lastSentWireBody, body);
            Interlocked.Increment(ref explainRequests);
            if (!pinnedReplies.TryDequeue(out string? replyJson))
            {
                await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(ctx.Response, 500, """{"error":"no pinned reply"}""");
                return;
            }
            await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(
                ctx.Response, 200, CfdWorkbench.Tests.Shared.LoopbackReply.AnthropicText(replyJson, 140, 110).Body);
        });

        var window = new MainWindow(null, startInStudio: true) { Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle();
            var studio = window.StudioView;
            var controller = window.Shell.Controller;
            var consentCard = studio.FindControl<Border>("ByokConsentCard")
                ?? throw new InvalidOperationException("Missing ByokConsentCard.");
            var sendBtn = studio.FindControl<Button>("ByokConsentSendButton")
                ?? throw new InvalidOperationException("Missing ByokConsentSendButton.");
            var offlineBtn = studio.FindControl<Button>("ByokOfflineFallbackButton")
                ?? throw new InvalidOperationException("Missing ByokOfflineFallbackButton.");

            // 1. Typing '/ex' opens SlashPalettePopup containing '/explain'.
            studio.CommandInput.Focus();
            studio.CommandInput.Text = "/ex";
            studio.CommandInput.CaretIndex = 3;
            Settle();
            if (!studio.IsSlashPaletteOpen)
                throw new InvalidOperationException("Typing '/ex' must open SlashPalettePopup for '/explain'.");
            var paletteItems = studio.FindControl<StackPanel>("SlashPaletteItems")
                ?? throw new InvalidOperationException("Missing SlashPaletteItems.");
            bool hasExplainInPalette = paletteItems.GetVisualDescendants().OfType<TextBlock>()
                .Any(t => (t.Text ?? "").Contains("/explain", StringComparison.Ordinal));
            if (!hasExplainInPalette)
                throw new InvalidOperationException("SlashPalettePopup must list '/explain' when typing '/ex'.");

            // 2. Empty session refuses '/explain the foil section choice' cleanly with DOC-EMPTY and 0 HTTP requests.
            var emptyExplain = Wait(studio.ExecuteCommandAsync("/explain the foil section choice"));
            WaitIdle(controller, studio);
            if (emptyExplain.Succeeded || emptyExplain.RefusalCode != "DOC-EMPTY" || Volatile.Read(ref explainRequests) != 0)
                throw new InvalidOperationException("Empty session /explain must refuse with DOC-EMPTY and 0 HTTP requests.");

            // 3. Seed a wingfoil-surf wing and mint V3 receipt via AssistantSettingsDialog (H6).
            Wait(studio.ExecuteCommandAsync("/seed wingfoil-surf --rider-kg 90 --acknowledge-flagged"));
            WaitIdle(controller, studio);
            string seededHash = controller.Inspection?.Authored.Binding.SurfaceHash ?? "";
            int seededRev = controller.CurrentRevisionOrdinal;

            Wait(controller.Assistant.SaveSettingsAsync(AssistantSettings.CreateDefault() with
            {
                ProviderKind = AssistantProviderKind.Anthropic,
                EndpointUrl = server.BaseUrl,
                ModelId = "claude-studio-explain-v3",
                TimeoutSeconds = AssistantSettings.MinTimeoutSeconds
            }));
            if (!controller.Assistant.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-studio-explain-test").Succeeded)
                throw new InvalidOperationException("Failed to save BYOK test key.");

            Volatile.Write(ref evalPhase, 1);
            var settingsDlg = new CfdWorkbench.Desktop.Assistant.AssistantSettingsDialog(controller.Assistant);
            try
            {
                settingsDlg.Show(window);
                Settle();
                var evalRes = Wait(settingsDlg.RunEvaluationNowAsync())
                    ?? throw new InvalidOperationException("Live eval returned null.");
                if (!evalRes.Eligibility.GuidedEnabled)
                    throw new InvalidOperationException("Expected V3 GuidedEnabled == true.");
            }
            finally
            {
                settingsDlg.Close();
                Volatile.Write(ref evalPhase, 0);
            }
            Settle();

            // 4. Typing '/explain the foil section choice' + Return prepares AI-04 ByokConsentCard (0 pre-consent HTTP requests)
            //    with secondary 'Show offline /explain' button, and confirming Send emits grounded AI explanation with 0 geometry mutation!
            const string explainCmd = "/explain the foil section choice";
            studio.CommandInput.Focus();
            studio.CommandInput.Text = explainCmd;
            studio.CommandInput.CaretIndex = explainCmd.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            WaitForCondition(() => consentCard.IsVisible, "ByokConsentCard open for /explain the foil section choice");

            if (Volatile.Read(ref explainRequests) != 0)
                throw new InvalidOperationException("Preparing /explain consent must send 0 pre-consent HTTP requests (AI-04).");
            if (!offlineBtn.IsVisible || !(offlineBtn.Content?.ToString() ?? "").Contains("/explain", StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected ByokOfflineFallbackButton visible for /explain, got Visible={offlineBtn.IsVisible}, Content='{offlineBtn.Content}'.");

            const string aiExplainReply = """
                {
                  "kind": "contextual-qa",
                  "text": "The wing uses CFDW Surf 118 (cfdw-surf-118) across the span because its camber supports early lift-off and sustained swell glide while keeping suction peaks controlled for wave carving.",
                  "citations": []
                }
                """;
            pinnedReplies.Enqueue(aiExplainReply);
            sendBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, sendBtn));
            WaitIdle(controller, studio);

            if (Volatile.Read(ref explainRequests) != 1)
                throw new InvalidOperationException($"Expected 1 consented ContextualQa HTTP request after confirming /explain Send, saw {explainRequests}.");
            if (controller.CurrentRevisionOrdinal != seededRev || controller.Inspection?.Authored.Binding.SurfaceHash != seededHash)
                throw new InvalidOperationException("/explain must never mutate foil geometry or increment revision ordinal.");
            string wireSent = Volatile.Read(ref lastSentWireBody);
            if (!wireSent.Contains("cfdw-surf-118", StringComparison.OrdinalIgnoreCase) ||
                !wireSent.Contains("the foil section choice", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Outbound /explain wire payload must include active section profile facts and user topic.");
            }
            if (!studio.StreamEntries[^1].Summary.Contains("CFDW Surf 118", StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected grounded AI explanation in stream, got: {studio.StreamEntries[^1].Summary}");

            // 5. Clicking secondary 'Show offline /explain' on '/explain planform' declines BYOK (0 extra HTTP requests) and renders deterministic planform rationale!
            Wait(studio.ExecuteCommandAsync("/explain planform"));
            WaitIdle(controller, studio);
            WaitForCondition(() => consentCard.IsVisible, "ByokConsentCard open for /explain planform");
            offlineBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, offlineBtn));
            WaitIdle(controller, studio);

            if (consentCard.IsVisible || Volatile.Read(ref explainRequests) != 1)
                throw new InvalidOperationException("Clicking 'Show offline /explain' must send 0 HTTP requests and close ByokConsentCard.");
            if (!studio.StreamEntries[^1].Summary.Contains("aspect ratio", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Expected deterministic offline planform explanation in stream, got: {studio.StreamEntries[^1].Summary}");

            // 6. Explicit '/explain stiffness --offline' bypasses ByokConsentCard directly with 0 HTTP requests and includes Ruling 329 D1 disclosure!
            Wait(studio.ExecuteCommandAsync("/explain stiffness --offline"));
            WaitIdle(controller, studio);
            if (consentCard.IsVisible || Volatile.Read(ref explainRequests) != 1)
                throw new InvalidOperationException("'/explain stiffness --offline' must send 0 HTTP requests without opening ByokConsentCard.");
            if (!studio.StreamEntries[^1].Summary.Contains("1D beam", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Offline stiffness explanation must carry Ruling 329 D1 1D beam disclosure.");

            foreach (string copy in studio.CollectRenderedCopy())
                AssertStudioCopyClean(copy);
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckLiveProgressReportingPendingConsentNudgeTimerAndCancel()
    {
        var evalCases = AssistantEvalSuite.GetSuiteDefinition()
            .Where(i => !i.Reserved)
            .SelectMany(i => i.Cases)
            .ToArray();
        int evalPhase = 0;
        var holdDecompArrival = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseDecomp = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var holdExplainArrival = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseExplain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int activeArm = 0; // 1 = stalled decomp (cancelled), 2 = delayed explain (completed)

        using var server = CfdWorkbench.Tests.Shared.LoopbackServer.Start(async ctx =>
        {
            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, System.Text.Encoding.UTF8))
                body = await reader.ReadToEndAsync();
            if (Volatile.Read(ref evalPhase) == 1)
            {
                using var doc = System.Text.Json.JsonDocument.Parse(body);
                string prompt = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";
                var match = evalCases.First(c => prompt.Contains(c.Prompt, StringComparison.Ordinal));
                await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(
                    ctx.Response, 200, CfdWorkbench.Tests.Shared.LoopbackReply.AnthropicText(match.ExpectedRawResponse).Body);
                return;
            }

            int arm = Volatile.Read(ref activeArm);
            if (arm == 1)
            {
                holdDecompArrival.TrySetResult();
                await Task.WhenAny(releaseDecomp.Task, Task.Delay(TimeSpan.FromSeconds(15)));
                try
                {
                    await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(
                        ctx.Response, 500, """{"error":"cancelled"}""");
                }
                catch
                {
                    // Client socket already closed by user cancellation.
                }
                return;
            }

            holdExplainArrival.TrySetResult();
            await Task.WhenAny(releaseExplain.Task, Task.Delay(TimeSpan.FromSeconds(10)));
            const string explainReply = """
                {
                  "kind": "contextual-qa",
                  "text": "CFDW Surf 118 (cfdw-surf-118) carries camber for early wave takeoff and sustained glide.",
                  "citations": []
                }
                """;
            await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(
                ctx.Response, 200, CfdWorkbench.Tests.Shared.LoopbackReply.AnthropicText(explainReply, 110, 90).Body);
        });

        var window = new MainWindow(null, startInStudio: true) { Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle();
            var studio = window.StudioView;
            var controller = window.Shell.Controller;

            const string modelId = "claude-studio-progress-v3";
            Wait(controller.Assistant.SaveSettingsAsync(AssistantSettings.CreateDefault() with
            {
                ProviderKind = AssistantProviderKind.Anthropic,
                EndpointUrl = server.BaseUrl,
                ModelId = modelId,
                TimeoutSeconds = 45
            }));
            if (!controller.Assistant.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-studio-progress-test").Succeeded)
                throw new InvalidOperationException("Failed to save BYOK test key.");

            Volatile.Write(ref evalPhase, 1);
            var settingsDlg = new CfdWorkbench.Desktop.Assistant.AssistantSettingsDialog(controller.Assistant);
            try
            {
                settingsDlg.Show(window);
                Settle();
                var evalRes = Wait(settingsDlg.RunEvaluationNowAsync())
                    ?? throw new InvalidOperationException("Live eval returned null.");
                if (!evalRes.Eligibility.GuidedEnabled)
                    throw new InvalidOperationException("Expected V3 GuidedEnabled == true.");
            }
            finally
            {
                settingsDlg.Close();
                Volatile.Write(ref evalPhase, 0);
            }
            Settle();

            var consentCard = studio.FindControl<Border>("ByokConsentCard")
                ?? throw new InvalidOperationException("Missing ByokConsentCard.");
            var consentHeader = studio.FindControl<TextBlock>("ByokConsentHeaderText")
                ?? throw new InvalidOperationException("Missing ByokConsentHeaderText.");
            var sendBtn = studio.FindControl<Button>("ByokConsentSendButton")
                ?? throw new InvalidOperationException("Missing ByokConsentSendButton.");
            var runBtn = studio.FindControl<Button>("RunCommandButton")
                ?? throw new InvalidOperationException("Missing RunCommandButton.");
            var statusText = studio.FindControl<TextBlock>("TerminalStatusText")
                ?? throw new InvalidOperationException("Missing TerminalStatusText.");

            // 1. Submit initial brief -> ByokConsentCard opens: TerminalStatusText & header clearly state approval is needed,
            //    and clicking '↵ Run' with empty CommandInput nudges/focuses Send instead of printing 'Prompt is empty'!
            const string brief = "create a new wingfoil wave foil for a 90 kg rider under 950 mm span";
            studio.CommandInput.Focus();
            studio.CommandInput.Text = brief;
            studio.CommandInput.CaretIndex = brief.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            WaitForCondition(() => consentCard.IsVisible, "ByokConsentCard open for initial brief");

            if (!(consentHeader.Text ?? "").Contains("ACTION REQUIRED", StringComparison.Ordinal) ||
                !(statusText.Text ?? "").Contains("Send", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Pending consent must clearly state approval/Send is required (header='{consentHeader.Text}', status='{statusText.Text}').");
            }

            runBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, runBtn));
            WaitIdle(controller, studio);
            if (!consentCard.IsVisible ||
                (statusText.Text ?? "").Contains("Prompt is empty", StringComparison.OrdinalIgnoreCase) ||
                !(statusText.Text ?? "").Contains("Send", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Clicking Run while ByokConsentCard is open must guide operator to Send rather than 'Prompt is empty' (got '{statusText.Text}').");
            }

            // 2. Confirm Send -> outbound HTTP call stalls in arm 1: StudioBusyCard appears immediately with phase, model ID,
            //    ProgressBar, live ticking elapsed timer, disabled 'Waiting…' Run button, and working Cancel button!
            var busyCard = studio.FindControl<Border>("StudioBusyCard")
                ?? throw new InvalidOperationException("StudioWorkspaceView missing StudioBusyCard for visible LLM progress reporting.");
            var busyHeader = studio.FindControl<TextBlock>("StudioBusyHeaderText")
                ?? throw new InvalidOperationException("Missing StudioBusyHeaderText.");
            var busyPhase = studio.FindControl<TextBlock>("StudioBusyPhaseText")
                ?? throw new InvalidOperationException("Missing StudioBusyPhaseText.");
            var busyDetail = studio.FindControl<TextBlock>("StudioBusyDetailText")
                ?? throw new InvalidOperationException("Missing StudioBusyDetailText.");
            var busyProgress = studio.FindControl<ProgressBar>("StudioBusyProgressBar")
                ?? throw new InvalidOperationException("Missing StudioBusyProgressBar.");
            var busyCancelBtn = studio.FindControl<Button>("StudioBusyCancelButton")
                ?? throw new InvalidOperationException("Missing StudioBusyCancelButton.");

            Volatile.Write(ref activeArm, 1);
            sendBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, sendBtn));

            WaitUntil(() => holdDecompArrival.Task.IsCompleted && busyCard.IsVisible, "In-flight LLM call shows StudioBusyCard");
            Settle();

            if (!(busyHeader.Text ?? "").Contains("WAITING FOR ASSISTANT", StringComparison.Ordinal) ||
                !(busyPhase.Text ?? "").Contains(modelId, StringComparison.Ordinal) ||
                !(busyPhase.Text ?? "").Contains("Step 1 of 2", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"In-flight StudioBusyCard must show model '{modelId}' and step phase (header='{busyHeader.Text}', phase='{busyPhase.Text}').");
            }
            if (!busyProgress.IsVisible || !busyProgress.IsIndeterminate || !busyCancelBtn.IsVisible)
                throw new InvalidOperationException("StudioBusyProgressBar (indeterminate under normal motion) and StudioBusyCancelButton must be visible during in-flight LLM call.");
            if (runBtn.IsEnabled || !(runBtn.Content?.ToString() ?? "").Contains("Waiting", StringComparison.Ordinal))
                throw new InvalidOperationException($"RunCommandButton must disable and display 'Waiting…' during LLM call (IsEnabled={runBtn.IsEnabled}, Content='{runBtn.Content}').");
            if (!(statusText.Text ?? "").Contains(modelId, StringComparison.Ordinal))
                throw new InvalidOperationException($"TerminalStatusText must show active LLM waiting state with model ID (got '{statusText.Text}').");

            string detailSnapshot0 = busyDetail.Text ?? "";
            if (!detailSnapshot0.Contains("45 s timeout", StringComparison.Ordinal))
                throw new InvalidOperationException($"StudioBusyDetailText must display configured timeout budget (got '{detailSnapshot0}').");

            // Pump UI thread for ~450 ms so the live heartbeat timer advances the elapsed seconds readout.
            var tickDeadline = DateTime.UtcNow.AddMilliseconds(900);
            while (DateTime.UtcNow < tickDeadline && string.Equals(busyDetail.Text, detailSnapshot0, StringComparison.Ordinal))
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(30);
            }
            string detailSnapshot1 = busyDetail.Text ?? "";
            if (string.Equals(detailSnapshot0, detailSnapshot1, StringComparison.Ordinal))
                throw new InvalidOperationException($"StudioBusyDetailText elapsed timer did not tick forward while waiting on LLM ('{detailSnapshot0}').");

            // Click Cancel -> aborts in-flight HTTP wait immediately without waiting 45 s!
            busyCancelBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, busyCancelBtn));
            WaitUntil(() => !busyCard.IsVisible && !studio.IsSubmittingCommand, "StudioBusyCard hides promptly on Cancel");
            releaseDecomp.TrySetResult();
            WaitIdle(controller, studio);

            if (!runBtn.IsEnabled || !string.Equals(runBtn.Content?.ToString(), StudioCopy.RunPromptAction, StringComparison.Ordinal))
                throw new InvalidOperationException("RunCommandButton must re-enable and restore '↵ Run' after cancellation.");
            if (!studio.StreamEntries[^1].Summary.Contains("Cancelled assistant request", StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected cancellation receipt in stream, got: {studio.StreamEntries[^1].Summary}");

            // 3. Verify normal completion + Reduced Motion accessibility (static 50% ProgressBar, zero animation)
            //    also shows StudioBusyCard while waiting and hides it cleanly once the LLM replies!
            Wait(studio.ExecuteCommandAsync("/seed wingfoil-surf --acknowledge-flagged"));
            WaitIdle(controller, studio);

            Volatile.Write(ref activeArm, 2);
            Wait(studio.ExecuteCommandAsync("/explain the foil section choice"));
            WaitIdle(controller, studio);
            WaitForCondition(() => consentCard.IsVisible, "ByokConsentCard open for /explain");

            var prevReview = NativeReviewOptions.Current;
            NativeReviewOptions.Current = new NativeReviewOptions("designer", 1280, 800, "example", "light", true, null);
            try
            {
                sendBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, sendBtn));
                WaitUntil(() => holdExplainArrival.Task.IsCompleted && busyCard.IsVisible, "StudioBusyCard visible during /explain LLM call");
                if (busyProgress.IsIndeterminate || !(Math.Abs(busyProgress.Value - 50.0) <= 1e-6))
                    throw new InvalidOperationException("StudioBusyProgressBar must remain static (IsIndeterminate=false, Value=50) under Reduced Motion.");
                if (!(busyPhase.Text ?? "").Contains(modelId, StringComparison.Ordinal))
                    throw new InvalidOperationException($"Expected model '{modelId}' in /explain busy phase text, got '{busyPhase.Text}'.");

                // HOLD-2 regression: secondary button clicks or ExecuteCommandAsync during an in-flight LLM call
                // must reject with STUDIO-BUSY without hiding StudioBusyCard, clobbering Cancel, or opening ByokConsentCard!
                var verdictBtn = studio.FindControl<Button>("VerdictAssistantRewriteButton")
                    ?? throw new InvalidOperationException("Missing VerdictAssistantRewriteButton.");
                verdictBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, verdictBtn));
                WaitUntil(() => busyCard.IsVisible, "StudioBusyCard stays visible when secondary button clicked mid-flight");
                var midFlightOut = Wait(studio.ExecuteCommandAsync("/slice 0.50"));
                if (midFlightOut.Succeeded || midFlightOut.RefusalCode != "STUDIO-BUSY")
                    throw new InvalidOperationException($"Expected STUDIO-BUSY refusal during in-flight LLM call, got Succeeded={midFlightOut.Succeeded}, Code={midFlightOut.RefusalCode}.");
                if (!busyCard.IsVisible || !busyCancelBtn.IsVisible || consentCard.IsVisible)
                    throw new InvalidOperationException("Secondary commands during in-flight LLM call must not hide StudioBusyCard, hide Cancel, or open ByokConsentCard.");

                releaseExplain.TrySetResult();
                WaitUntil(() => !busyCard.IsVisible && !studio.IsSubmittingCommand, "StudioBusyCard hides when /explain LLM reply completes");
                WaitIdle(controller, studio);
            }
            finally
            {
                NativeReviewOptions.Current = prevReview;
            }

            if (!studio.StreamEntries[^1].Summary.Contains("CFDW Surf 118", StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected /explain reply in stream after busy completion, got: {studio.StreamEntries[^1].Summary}");

            // 4. HOLD-1 regression: when PrepareNarrativeAsync is blocked (e.g., switching to an unevaluated model ID so Guided is locked),
            //    clicking VerdictAssistantRewriteButton must cleanly restore RunCommandButton ('↵ Run') and TerminalStatusText in StopStudioBusy()!
            Wait(controller.Assistant.SaveSettingsAsync(controller.Assistant.CurrentSettings with
            {
                ModelId = "claude-unevaluated-locked-model"
            }));
            var verdictRewriteBtn = studio.FindControl<Button>("VerdictAssistantRewriteButton")!;
            verdictRewriteBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, verdictRewriteBtn));
            WaitIdle(controller, studio);
            if (busyCard.IsVisible || !runBtn.IsEnabled ||
                !string.Equals(runBtn.Content?.ToString(), StudioCopy.RunPromptAction, StringComparison.Ordinal) ||
                (statusText.Text ?? "").Contains("Preparing", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"HOLD-1 regression: blocked PrepareNarrativeAsync left prompt chrome stuck (busy={busyCard.IsVisible}, runEnabled={runBtn.IsEnabled}, runContent='{runBtn.Content}', status='{statusText.Text}').");
            }

            foreach (string copy in studio.CollectRenderedCopy())
                AssertStudioCopyClean(copy);
        }
        finally
        {
            releaseDecomp.TrySetResult();
            releaseExplain.TrySetResult();
            window.Close();
        }
    }

    private static void WaitUntil(Func<bool> predicate, string description) =>
        WaitForCondition(predicate, description);

    private static void CheckOpenWingCreateWingBriefRoutesToDecompAndCadEditSupportsSectionAndMoustacheDihedral()
    {
        var evalCases = AssistantEvalSuite.GetSuiteDefinition()
            .Where(i => !i.Reserved)
            .SelectMany(i => i.Cases)
            .ToArray();
        int evalPhase = 0;
        var seenProposalKinds = new List<string>();

        using var server = CfdWorkbench.Tests.Shared.LoopbackServer.Start(async ctx =>
        {
            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, System.Text.Encoding.UTF8))
                body = await reader.ReadToEndAsync();
            if (Volatile.Read(ref evalPhase) == 1)
            {
                using var doc = System.Text.Json.JsonDocument.Parse(body);
                string prompt = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";
                var match = evalCases.First(c => prompt.Contains(c.Prompt, StringComparison.Ordinal));
                await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(
                    ctx.Response, 200, CfdWorkbench.Tests.Shared.LoopbackReply.AnthropicText(match.ExpectedRawResponse).Body);
                return;
            }

            if (body.Contains("requirement-decomp", StringComparison.Ordinal))
            {
                lock (seenProposalKinds) seenProposalKinds.Add("requirement-decomp");
                const string decompReply = """
                    {
                      "kind": "requirement-decomp",
                      "foilReq": "foilreq \"1.0\" {\n  brief { discipline: wingfoil-freeride; skill: advanced; }\n  rider { mass: 90 kg @stated; }\n  water { kind: salt @stated; temp: 24 C @defaulted; depth_ref: 0.45 m @defaulted; }\n  envelope {\n    max_span: <= 950 mm hard @stated;\n    target_ar: >= 8.5 soft(0.85) @stated;\n    target_area: ~ 700 cm2 soft(0.85) @stated;\n  }\n  reference \"F4 Orca\" { traits: [high-aspect-glide, pitch-stability]; policy: \"conceptual-only-no-proprietary-geometry\"; confidence: Flagged; }\n  reference \"F-One Sk8\" { traits: [responsive-carve, ventilation-recovery]; policy: \"conceptual-only-no-proprietary-geometry\"; confidence: Flagged; }\n  reference \"KT Halo\" { traits: [tight-turns, rail-to-rail]; policy: \"conceptual-only-no-proprietary-geometry\"; confidence: Flagged; }\n  objectives {\n    takeoff_speed: <= 8.0 kn high @stated;\n    top_speed: >= 25.0 kn medium @stated;\n  }\n}\n",
                      "summary": "90 kg advanced wingfoil freeride and wave brief in Maui sea water under 950 mm span.",
                      "provenance": [
                        { "fieldName": "rider.mass", "tag": "Stated", "valueDisplay": "90 kg", "reason": "User brief" }
                      ]
                    }
                    """;
                await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(
                    ctx.Response, 200, CfdWorkbench.Tests.Shared.LoopbackReply.AnthropicText(decompReply, 200, 180).Body);
                return;
            }

            if (body.Contains("candidate-intent-delta", StringComparison.Ordinal))
            {
                lock (seenProposalKinds) seenProposalKinds.Add("candidate-intent-delta");
                const string candReply = """
                    {
                      "kind": "candidate-intent-delta",
                      "spanMeters": 0.90,
                      "areaSquareMeters": 0.072,
                      "taper": 0.36,
                      "rootThicknessRatio": 0.122,
                      "anhedralDeg": -5.0,
                      "washoutDeg": -1.2,
                      "sweepQuarterChordDeg": 3.5,
                      "rootProfileId": "cfdw-surf-118",
                      "tipProfileId": "cfdw-surf-105",
                      "tipLeRadiusMm": 14.0,
                      "tipTeRadiusMm": 8.0,
                      "provenance": [
                        { "fieldName": "rootProfileId", "tag": "Inferred", "valueDisplay": "cfdw-surf-118", "reason": "Aft pressure recovery and stiffness depth" }
                      ]
                    }
                    """;
                await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(
                    ctx.Response, 200, CfdWorkbench.Tests.Shared.LoopbackReply.AnthropicText(candReply, 200, 160).Body);
                return;
            }

            // GeometryEdit arm: exercises TuneSectionProfile + 'w' / 'moustache' dihedral (inboard anhedral + flipped-up tip) using movable elevation etas from validation-context!
            lock (seenProposalKinds) seenProposalKinds.Add("geometry-edit");
            using var reqDoc = System.Text.Json.JsonDocument.Parse(body);
            string userMsg = reqDoc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";
            var accMatch = System.Text.RegularExpressions.Regex.Match(
                userMsg,
                @"Current accepted design revision \(use as baseAcceptedId\):\s*([^\r\n<]+)");
            string baseId = accMatch.Success ? accMatch.Groups[1].Value.Trim() : "";
            var elevMatch = System.Text.RegularExpressions.Regex.Match(
                userMsg,
                @"Movable elevation point etas \(ChannelDelta\):\s*([^\r\n<]+)");
            if (!elevMatch.Success)
                throw new InvalidOperationException("CadEdit wire payload missing 'Movable elevation point etas (ChannelDelta)' in validation-context.");
            double[] elevEtas = elevMatch.Groups[1].Value
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture))
                .ToArray();
            double midEta = elevEtas[elevEtas.Length / 2];
            double tipEta = elevEtas[^1];

            string cadEditReply = string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $$"""
                {
                  "kind": "geometry-edit",
                  "baseAcceptedId": "{{baseId}}",
                  "edits": [
                    { "op": "TuneSectionProfile", "profileId": "cfdw-dw-105", "etaStart": 0.0, "etaEnd": 0.0 },
                    { "op": "ChannelDelta", "channel": "elevation", "eta": {{midEta:0.#######}}, "deltaValue": -12.0, "unit": "mm" },
                    { "op": "ChannelDelta", "channel": "elevation", "eta": {{tipEta:0.#######}}, "deltaValue": 8.0, "unit": "mm" }
                  ],
                  "provenance": [
                    { "fieldName": "edits[0]", "tag": "Inferred", "valueDisplay": "cfdw-dw-105 + moustache dihedral", "reason": "Root section update and flipped-up tip anhedral" }
                  ]
                }
                """);
            await CfdWorkbench.Tests.Shared.LoopbackServer.WriteJsonAsync(
                ctx.Response, 200, CfdWorkbench.Tests.Shared.LoopbackReply.AnthropicText(cadEditReply, 210, 150).Body);
        });

        var window = new MainWindow(null, startInStudio: true) { Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle();
            var studio = window.StudioView;
            var controller = window.Shell.Controller;

            Wait(controller.Assistant.SaveSettingsAsync(AssistantSettings.CreateDefault() with
            {
                ProviderKind = AssistantProviderKind.Anthropic,
                EndpointUrl = server.BaseUrl,
                ModelId = "claude-studio-eppler-v3",
                TimeoutSeconds = AssistantSettings.MinTimeoutSeconds
            }));
            if (!controller.Assistant.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-studio-eppler-test").Succeeded)
                throw new InvalidOperationException("Failed to save BYOK test key.");

            Volatile.Write(ref evalPhase, 1);
            var settingsDlg = new CfdWorkbench.Desktop.Assistant.AssistantSettingsDialog(controller.Assistant);
            try
            {
                settingsDlg.Show(window);
                Settle();
                var evalRes = Wait(settingsDlg.RunEvaluationNowAsync())
                    ?? throw new InvalidOperationException("Live eval returned null.");
                if (!evalRes.Eligibility.GuidedEnabled)
                    throw new InvalidOperationException("Expected V3 GuidedEnabled == true.");
            }
            finally
            {
                settingsDlg.Close();
                Volatile.Write(ref evalPhase, 0);
            }
            Settle();

            // Pre-open an existing wing (r1) to reproduce the exact state where an already-open session misrouted
            // 'Create a wing for wing foiling...' into CadEdit -> AssignProfile refusal!
            Wait(studio.ExecuteCommandAsync("/seed wingfoil-race"));
            WaitIdle(controller, studio);

            const string userCreatePrompt = """
                Create a wing for wing foiling with the following focus:
                - Freeride (bump and jump) and wave riding (waist high to double overhead waves as goal)
                - 90kg rider (advanced rider)
                - assume default board is 85L and sea water (maui)
                - wind range 12kts to 30kts
                - foiling velocity range 8kts to 25kts
                - optimize for the following
                  - pitch stability
                  - low stall speed
                  - acceleration over top-end velocity
                  - maneuverability (roll and carve radius for wave riding and bump linking)
                  - keep total span under 950mm
                  - keep AR above 8.5 but no more than 11
                  - target surface area between 600cm2 and 800 cm2 the smaller the better
                - take inspiration from the following foils:
                  - F4 foils Orca and Piranha
                  - F-one foils Sk8
                  - KT Halo and KT Solus
                - I want you to focus on an optimized foil section first then the outline
                  - I am partial to Eppler pressure recovery foil sections - consider a derivative/evolution from that
                - I want tapered outline with tip chord less than 50% of max chord
                    - leading edge should have more rake than the trailing edge
                    - trailing edge should be straighter than the leading edge
                - I want a "w" or "moustache" in terms of dihedral start by thinking of an anhedral shape with the tip "flipped" up at the optimal distance from tip chord to help minimize ventilation - particularly on large tip breaches
                """;

            var consentCard = studio.FindControl<Border>("ByokConsentCard")!;
            var sendBtn = studio.FindControl<Button>("ByokConsentSendButton")!;

            studio.CommandInput.Focus();
            studio.CommandInput.Text = userCreatePrompt;
            studio.CommandInput.CaretIndex = userCreatePrompt.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            WaitForCondition(() => consentCard.IsVisible, "Step 1 decomp consent card open on Create a wing brief");

            // Confirm Step 1 (RequirementDecomp)
            sendBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, sendBtn));
            WaitIdle(controller, studio);

            // Resolve any open Stage 1 grill questions if decomp left open questions, or go straight to Step 2 consent
            int safety = 0;
            while (!consentCard.IsVisible && studio.UxState == StudioUxState.Grilling && safety++ < 6)
            {
                Wait(studio.ExecuteCommandAsync("1"));
                WaitIdle(controller, studio);
            }
            WaitForCondition(() => consentCard.IsVisible, "Step 2 candidate synthesis consent card open");

            // Confirm Step 2 (CandidateIntentDelta)
            sendBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, sendBtn));
            WaitIdle(controller, studio);

            lock (seenProposalKinds)
            {
                if (seenProposalKinds.Count < 2 ||
                    seenProposalKinds[0] != "requirement-decomp" ||
                    seenProposalKinds[1] != "candidate-intent-delta")
                {
                    throw new InvalidOperationException(
                        $"Expected 'Create a wing...' on open session to route through requirement-decomp -> candidate-intent-delta, saw [{string.Join(", ", seenProposalKinds)}].");
                }
            }

            if (studio.StreamEntries.Any(e => e.Summary.Contains("Assigning a section", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Must never emit 'Assigning a section from the assistant isn't available yet' on wing creation brief.");

            // Now issue an open-wing follow-up refinement asking to sculpt a 'w' / 'moustache' dihedral and swap root section -> commits cleanly!
            int revBeforeEdit = controller.CurrentRevisionOrdinal;
            const string followUp = "sculpt a moustache w dihedral with flipped-up tips and update the root section";
            studio.CommandInput.Focus();
            studio.CommandInput.Text = followUp;
            studio.CommandInput.CaretIndex = followUp.Length;
            PressKey(window, Key.Return, KeyModifiers.None);
            WaitIdle(controller, studio);
            WaitForCondition(() => consentCard.IsVisible, "CadEdit consent card open for moustache dihedral + section refinement");

            sendBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, sendBtn));
            WaitIdle(controller, studio);
            if (studio.IsCadProposalPending)
                ApplyCadProposal(studio, controller);

            if (controller.CurrentRevisionOrdinal <= revBeforeEdit)
                throw new InvalidOperationException(
                    $"Expected open-wing section + moustache dihedral CadEdit to commit a new revision, got r{controller.CurrentRevisionOrdinal} (last receipt: {studio.StreamEntries[^1].Summary}).");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckWingSlashWorkflowInlineDockedAndUndo()
    {
        using var controller = new WorkbenchController();
        controller.CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing);
        var studio = new StudioWorkspaceView { Width = 1280, Height = 800 };
        var window = new Window { Content = studio, Width = 1280, Height = 800 };
        studio.BindController(controller);
        window.Show();
        Settle();
        try
        {
            // 1. Slash palette lists /wing and /wing subcommands identically in Inline and Docked layouts.
            if (!studio.IsSlashCommandListed("/wing") ||
                !studio.IsSlashCommandListed("/wing brief") ||
                !studio.IsSlashCommandListed("/wing strategize") ||
                !studio.IsSlashCommandListed("/wing goal-seek") ||
                !studio.IsSlashCommandListed("/wing promote"))
            {
                throw new InvalidOperationException("SEAM-WING-01: /wing and its subcommands must be registered in SlashCatalog.");
            }

            studio.CommandInput.Focus();
            studio.CommandInput.Text = "/w";
            studio.CommandInput.CaretIndex = 2;
            studio.UpdateLayout();
            if (!studio.IsSlashPaletteOpen)
                throw new InvalidOperationException("SEAM-WING-01: typing '/w' in Inline layout must open SlashPalettePopup.");

            studio.SetPromptLayout(DisplayPreferences.PromptLayoutDocked);
            studio.UpdateLayout();
            studio.CommandInput.Text = "/wing ";
            studio.CommandInput.CaretIndex = 6;
            studio.UpdateLayout();
            var palette = studio.FindControl<Border>("SlashPalettePopup")!;
            var promptGrid = studio.FindControl<Grid>("PromptPaneGrid")!;
            if (!studio.IsSlashPaletteOpen || !ReferenceEquals(palette.Parent, promptGrid))
                throw new InvalidOperationException("SEAM-WING-01: typing '/wing ' in Docked layout must open SlashPalettePopup above the composer.");
            studio.CommandInput.Text = "";
            studio.SetPromptLayout(DisplayPreferences.PromptLayoutInline);
            studio.UpdateLayout();

            // 2. Seed an initial wing so promotion proves 1-step Undo restoration back to this exact prior wing.
            var seedOut = Wait(studio.ExecuteCommandAsync("/seed wingfoil-race"));
            if (!seedOut.Succeeded || controller.Inspection is null)
                throw new InvalidOperationException($"SEAM-WING-01: fixture /seed failed: {seedOut.ReceiptLine}");
            string priorAcceptedId = controller.Inspection.Authored.Binding.AcceptedId
                ?? throw new InvalidOperationException("Prior AcceptedId missing.");
            string priorSurfaceHash = controller.Inspection.Authored.Binding.SurfaceHash
                ?? throw new InvalidOperationException("Prior SurfaceHash missing.");
            byte[] priorBytes = controller.ActiveSession.Snapshot().Source.ToArray();
            int priorRev = controller.CurrentRevisionOrdinal;

            // 3. Prerequisite refusals before brief / strategize / goal-seek leave session completely unchanged.
            var stratBeforeBrief = Wait(studio.ExecuteCommandAsync("/wing strategize"));
            if (stratBeforeBrief.Succeeded || stratBeforeBrief.RefusalCode != "WING-PREREQ-BRIEF")
                throw new InvalidOperationException($"Expected /wing strategize before brief to refuse with WING-PREREQ-BRIEF, got {stratBeforeBrief.Succeeded}/{stratBeforeBrief.RefusalCode}");
            var promoteBeforeGs = Wait(studio.ExecuteCommandAsync("/wing promote elliptical-gull-glide"));
            if (promoteBeforeGs.Succeeded || promoteBeforeGs.RefusalCode != "WING-PREREQ-GOALSEEK")
                throw new InvalidOperationException($"Expected /wing promote before goal-seek to refuse with WING-PREREQ-GOALSEEK, got {promoteBeforeGs.Succeeded}/{promoteBeforeGs.RefusalCode}");

            // 4. /wing help and plain natural-language /wing brief compile cleanly.
            var helpOut = Wait(studio.ExecuteCommandAsync("/wing help"));
            if (!helpOut.Succeeded || !helpOut.ReceiptLine.Contains("/wing promote", StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected /wing help receipt, got: {helpOut.ReceiptLine}");

            var nlBriefOut = Wait(studio.ExecuteCommandAsync("/wing brief 85kg downwind glide wing under 1050mm"));
            if (!nlBriefOut.Succeeded || studio.ActiveWingBrief is null)
                throw new InvalidOperationException($"Expected plain-text /wing brief to compile default/extracted brief, got: {nlBriefOut.ReceiptLine}");

            var gsBeforeStrat = Wait(studio.ExecuteCommandAsync("/wing goal-seek"));
            if (gsBeforeStrat.Succeeded || gsBeforeStrat.RefusalCode != "WING-PREREQ-STRATEGY")
                throw new InvalidOperationException($"Expected /wing goal-seek before strategize to refuse with WING-PREREQ-STRATEGY, got {gsBeforeStrat.Succeeded}/{gsBeforeStrat.RefusalCode}");

            // 5. Full deterministic pipeline: /wing brief -> /wing strategize -> /wing goal-seek -> /wing promote <slug>.
            var stream = studio.FindControl<StackPanel>("StreamItemsPanel")!;
            var firstStreamBlock = stream.Children[0];
            int countBeforeBrief = stream.Children.Count;

            var briefOut = Wait(studio.ExecuteCommandAsync(
                "/wing brief --discipline downwind --load-n 1050 --speeds-kn 9.5,14,19.5 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060 --fuselage-mm 640"));
            if (!briefOut.Succeeded || studio.ActiveWingBrief is not { } brief || brief.Discipline != "downwind")
                throw new InvalidOperationException($"SEAM-WING-01: /wing brief failed: {briefOut.ReceiptLine}");
            if (!ReferenceEquals(stream.Children[0], firstStreamBlock) || stream.Children.Count != countBeforeBrief + 1)
                throw new InvalidOperationException("SEAM-WING-01: /wing brief must append to the selectable stream without rebuilding earlier blocks.");

            // Step 4 gave a brief in words, and numbers keep the words, so the recipe needs the named choice.
            var stratOut = Wait(studio.ExecuteCommandAsync("/wing strategize --candidates 2 --stations 3 --seed 42 --structured-only"));
            if (!stratOut.Succeeded || studio.ActiveWingStrategy is not { } strategy || strategy.Candidates.Count != 2)
                throw new InvalidOperationException($"SEAM-WING-01: /wing strategize failed: {stratOut.ReceiptLine}");
            if (!stratOut.ReceiptLine.Contains(strategy.Candidates[0].CandidateSlug, StringComparison.Ordinal))
                throw new InvalidOperationException("SEAM-WING-01: /wing strategize receipt must include candidate slugs.");

            var gsOut = Wait(studio.ExecuteCommandAsync("/wing goal-seek --budget 2 --seed 42"));
            if (!gsOut.Succeeded || studio.ActiveWingGoalSeek is not { } gsReport || gsReport.FeasibleCount < 1)
                throw new InvalidOperationException($"SEAM-WING-01: /wing goal-seek failed or found 0 feasible candidates: {gsOut.ReceiptLine}");
            var leader = gsReport.Candidates.First(c => c.Feasible);
            if (!gsOut.ReceiptLine.Contains(leader.CandidateSlug, StringComparison.Ordinal) ||
                !gsOut.ReceiptLine.Contains("not a 3D CFD solution", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"SEAM-WING-01: /wing goal-seek receipt must include leader slug and Tier-2 non-3D-CFD disclosure, got:\n{gsOut.ReceiptLine}");
            }

            // Verify unknown slug refusal leaves session untouched.
            var unknownOut = Wait(studio.ExecuteCommandAsync("/wing promote unknown-wing-slug"));
            if (unknownOut.Succeeded || unknownOut.RefusalCode != "WING-CANDIDATE-NOT-FOUND")
                throw new InvalidOperationException($"Expected unknown slug refusal, got {unknownOut.Succeeded}/{unknownOut.RefusalCode}");
            if (!string.Equals(controller.Inspection.Authored.Binding.AcceptedId, priorAcceptedId, StringComparison.Ordinal))
                throw new InvalidOperationException("Unknown slug refusal must leave active session unchanged.");

            // 6. Promote verified candidate into WorkbenchController / AuthoringSession as 1 single Undo step.
            var promoteOut = Wait(studio.ExecuteCommandAsync($"/wing promote {leader.CandidateSlug}"));
            if (!promoteOut.Succeeded || !promoteOut.MutatedGeometry)
                throw new InvalidOperationException($"SEAM-WING-01: /wing promote failed: {promoteOut.ReceiptLine}");
            if (!string.Equals(controller.Inspection.Authored.Binding.SurfaceHash, leader.SurfaceHash, StringComparison.Ordinal))
                throw new InvalidOperationException($"Promoted SurfaceHash mismatch: expected {leader.SurfaceHash}, got {controller.Inspection.Authored.Binding.SurfaceHash}.");
            if (controller.CurrentRevisionOrdinal != priorRev + 1 || !controller.CanUndo)
                throw new InvalidOperationException($"Expected 1 new revision (r{priorRev + 1}) with CanUndo=true, got r{controller.CurrentRevisionOrdinal} CanUndo={controller.CanUndo}.");

            var (expectedBytes, _) = WingReportModels.VerifyAndDecodeFoilDsl(leader.FoilDslBase64Chunks, leader.SourceBlake3, leader.SurfaceHash);
            if (!controller.ActiveSession.Snapshot().Source.AsSpan().SequenceEqual(expectedBytes))
                throw new InvalidOperationException("Promoted AuthoringSession bytes do not match decoded FoilDslBase64Chunks.");

            // Single-step Undo restores prior wing completely!
            controller.Undo();
            studio.SyncFromController();
            if (!string.Equals(controller.Inspection.Authored.Binding.AcceptedId, priorAcceptedId, StringComparison.Ordinal) ||
                !string.Equals(controller.Inspection.Authored.Binding.SurfaceHash, priorSurfaceHash, StringComparison.Ordinal) ||
                !controller.ActiveSession.Snapshot().Source.AsSpan().SequenceEqual(priorBytes))
            {
                throw new InvalidOperationException("SEAM-WING-01: 1-step Undo must restore the prior wing's exact AcceptedId, SurfaceHash, and FoilDSL bytes.");
            }

            // 7. Identical promotion in Docked layout + selectable stream check + copy hygiene across all rendered copy.
            studio.SetPromptLayout(DisplayPreferences.PromptLayoutDocked);
            studio.UpdateLayout();
            var dockedPromote = Wait(studio.ExecuteCommandAsync($"/wing promote {leader.CandidateSlug}"));
            if (!dockedPromote.Succeeded ||
                !string.Equals(controller.Inspection.Authored.Binding.SurfaceHash, leader.SurfaceHash, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"SEAM-WING-01: /wing promote in Docked layout failed: {dockedPromote.ReceiptLine}");
            }

            var selectables = stream.GetLogicalDescendants().OfType<SelectableTextBlock>().Select(t => t.Text ?? "").ToArray();
            if (!selectables.Any(t => t.Contains(leader.CandidateSlug, StringComparison.Ordinal)))
                throw new InvalidOperationException("SEAM-WING-01: goal-seek / promote receipts must be rendered inside SelectableTextBlock.");

            foreach (var entry in studio.StreamEntries)
                AssertStudioCopyClean(entry.Summary);
            foreach (string copy in studio.CollectRenderedCopy())
                AssertStudioCopyClean(copy);
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckWingPromoteTamperAndCertificationRefusal()
    {
        using var controller = new WorkbenchController();
        controller.CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing);
        var studio = new StudioWorkspaceView { Width = 1280, Height = 800 };
        var window = new Window { Content = studio, Width = 1280, Height = 800 };
        studio.BindController(controller);
        window.Show();
        Settle();
        try
        {
            var seedOut = Wait(studio.ExecuteCommandAsync("/seed wingfoil-race"));
            if (!seedOut.Succeeded || controller.Inspection is null)
                throw new InvalidOperationException($"Fixture /seed failed: {seedOut.ReceiptLine}");
            string baseAcceptedId = controller.Inspection.Authored.Binding.AcceptedId!;
            string baseSurfaceHash = controller.Inspection.Authored.Binding.SurfaceHash!;
            byte[] baseBytes = controller.ActiveSession.Snapshot().Source.ToArray();
            int baseRev = controller.CurrentRevisionOrdinal;

            var bOut = Wait(studio.ExecuteCommandAsync(
                "/wing brief --discipline downwind --load-n 1050 --speeds-kn 9.5,14,19.5 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060"));
            var sOut = Wait(studio.ExecuteCommandAsync("/wing strategize --candidates 2 --stations 3 --seed 42"));
            var gOut = Wait(studio.ExecuteCommandAsync("/wing goal-seek --budget 1 --seed 42"));
            if (!bOut.Succeeded || !sOut.Succeeded || !gOut.Succeeded || studio.ActiveWingGoalSeek is not { } cleanReport)
                throw new InvalidOperationException($"Fixture wing pipeline failed: {bOut.ReceiptLine} | {sOut.ReceiptLine} | {gOut.ReceiptLine}");

            var target = cleanReport.Candidates.First(c => c.Feasible);
            string slug = target.CandidateSlug;

            void AssertSessionUnchanged(string caseLabel)
            {
                if (!string.Equals(controller.Inspection!.Authored.Binding.AcceptedId, baseAcceptedId, StringComparison.Ordinal) ||
                    !string.Equals(controller.Inspection.Authored.Binding.SurfaceHash, baseSurfaceHash, StringComparison.Ordinal) ||
                    controller.CurrentRevisionOrdinal != baseRev ||
                    !controller.ActiveSession.Snapshot().Source.AsSpan().SequenceEqual(baseBytes))
                {
                    throw new InvalidOperationException($"ADR-0018 DATA-E violation ({caseLabel}): refused promotion mutated WorkbenchController / AuthoringSession.");
                }
            }

            // Vector A: Corrupted Base64 chunk -> refused cleanly.
            var badChunkCand = target with { FoilDslBase64Chunks = ["%%%not-valid-base64%%%"] };
            studio.ReplaceWingGoalSeekForTesting(cleanReport with { Candidates = [badChunkCand] });
            var resChunk = Wait(studio.ExecuteCommandAsync($"/wing promote {slug}"));
            if (resChunk.Succeeded || resChunk.RefusalCode != "WING-ARTIFACT-INVALID" || resChunk.ReceiptLine != StudioCopy.WingPromoteChunkRefused)
                throw new InvalidOperationException($"Expected chunk tamper refusal, got Succeeded={resChunk.Succeeded} code={resChunk.RefusalCode} receipt={resChunk.ReceiptLine}");
            AssertSessionUnchanged("bad-base64-chunk");

            // Vector B: Mutated FoilDslBase64Chunks bytes (Blake3 mismatch) -> refused cleanly.
            var (validBytes, _) = WingReportModels.VerifyAndDecodeFoilDsl(target.FoilDslBase64Chunks, target.SourceBlake3, target.SurfaceHash);
            byte[] tamperedBytes = validBytes.ToArray();
            tamperedBytes[^1] = tamperedBytes[^1] == (byte)'\n' ? (byte)' ' : (byte)'\n';
            var mutatedChunkCand = target with { FoilDslBase64Chunks = WingReportModels.ChunkBytes(tamperedBytes) };
            studio.ReplaceWingGoalSeekForTesting(cleanReport with { Candidates = [mutatedChunkCand] });
            var resBlake = Wait(studio.ExecuteCommandAsync($"/wing promote {slug}"));
            if (resBlake.Succeeded || resBlake.RefusalCode != "WING-ARTIFACT-TAMPERED" || resBlake.ReceiptLine != StudioCopy.WingPromoteDigestRefused)
                throw new InvalidOperationException($"Expected SourceBlake3 mismatch refusal on mutated chunks, got Succeeded={resBlake.Succeeded} code={resBlake.RefusalCode} receipt={resBlake.ReceiptLine}");
            AssertSessionUnchanged("mutated-chunk-blake3-mismatch");

            // Vector C: Tampered SourceBlake3 digest -> refused cleanly.
            string wrongBlake = new string('0', 64);
            var badDigestCand = target with { SourceBlake3 = wrongBlake };
            studio.ReplaceWingGoalSeekForTesting(cleanReport with { Candidates = [badDigestCand] });
            var resDigest = Wait(studio.ExecuteCommandAsync($"/wing promote {slug}"));
            if (resDigest.Succeeded || resDigest.RefusalCode != "WING-ARTIFACT-TAMPERED" || resDigest.ReceiptLine != StudioCopy.WingPromoteDigestRefused)
                throw new InvalidOperationException($"Expected SourceBlake3 tamper refusal, got Succeeded={resDigest.Succeeded} code={resDigest.RefusalCode}");
            AssertSessionUnchanged("tampered-source-blake3");

            // Vector D: Tampered SurfaceHash (chunks and SourceBlake3 intact, SurfaceHash altered) -> refused cleanly.
            string wrongSurface = new string('f', 64);
            var badSurfaceCand = target with { SurfaceHash = wrongSurface };
            studio.ReplaceWingGoalSeekForTesting(cleanReport with { Candidates = [badSurfaceCand] });
            var resSurface = Wait(studio.ExecuteCommandAsync($"/wing promote {slug}"));
            if (resSurface.Succeeded || resSurface.RefusalCode != "WING-ARTIFACT-TAMPERED" || resSurface.ReceiptLine != StudioCopy.WingPromoteSurfaceHashRefused)
                throw new InvalidOperationException($"Expected SurfaceHash tamper refusal, got Succeeded={resSurface.Succeeded} code={resSurface.RefusalCode}");
            AssertSessionUnchanged("tampered-surface-hash");

            // Vector E: Matching SourceBlake3 over non-parseable / non-certified FoilDSL bytes -> caught by Parse / Geometry.Assess!
            byte[] badDslBytes = System.Text.Encoding.UTF8.GetBytes("foildsl \"4.3\"\nfoil \"Broken\" { invalid }\n");
            var nonCertCand = target with
            {
                FoilDslBase64Chunks = WingReportModels.ChunkBytes(badDslBytes),
                SourceBlake3 = Identity.Blake3(badDslBytes)
            };
            studio.ReplaceWingGoalSeekForTesting(cleanReport with { Candidates = [nonCertCand] });
            var resGeom = Wait(studio.ExecuteCommandAsync($"/wing promote {slug}"));
            if (resGeom.Succeeded || resGeom.RefusalCode != "WING-ARTIFACT-INVALID" || resGeom.ReceiptLine != StudioCopy.WingPromoteGeometryRefused)
                throw new InvalidOperationException($"Expected geometry/parse refusal, got Succeeded={resGeom.Succeeded} code={resGeom.RefusalCode} receipt={resGeom.ReceiptLine}");
            AssertSessionUnchanged("non-certified-dsl");

            foreach (var entry in studio.StreamEntries)
                AssertStudioCopyClean(entry.Summary);
        }
        finally
        {
            window.Close();
        }
    }
}

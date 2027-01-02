using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Assistant;

namespace CfdWorkbench.Desktop.Studio;

internal sealed record CouncilInSituSeatOption(
    AssistantProviderKind ProviderKind,
    string ProviderName,
    CouncilSeatSpec? EligibleSpec,
    bool InitiallySelected,
    string? UnavailableReason = null);

/// <summary>
/// Upfront batch consent and in-situ model selection card for <c>/wing council</c> (Part B §B6, Part C §C4–C6, UX-MRC-3, U15a).
/// Discloses every target endpoint origin, frontier model ID, eval v3.0 receipt date, logical/physical request ceilings,
/// per-provider UTC daily cap usage, excluded seats, and byte-exact packet hash with zero bytes sent before approval,
/// while allowing the designer to toggle participating backend models (2..4 seats) and pick the coordinator in-situ.
/// Focus lands on the heading (Enter on the heading does nothing); Esc invokes Not now.
/// </summary>
internal sealed class CouncilConsentCard : Border
{
    private sealed record CoordinatorComboItem(AssistantProviderKind ProviderKind, string DisplayName)
    {
        public override string ToString() => DisplayName;
    }

    private CouncilBatchConsent currentConsent;
    private bool updatingSelection;
    private bool selectionStands = true;
    private const string StopLabel = "Stop at this many US dollars (empty: no stop)"; // COPY-2736
    private const string StopInvalid = "Type an amount above 0, such as 25, or leave the field empty."; // COPY-2737

    internal CouncilBatchConsent CurrentConsent => currentConsent;
    internal TextBlock HeadingControl { get; }
    internal TextBlock SummaryControl { get; }
    internal TextBlock QuorumNoticeControl { get; }
    internal ComboBox? CoordinatorCombo { get; }
    internal TextBlock LikelyCostText { get; }
    internal TextBlock HighestCostText { get; }
    internal TextBlock StopText { get; }
    internal TextBox StopBox { get; }
    internal Button ShowPacketButton { get; }
    internal Button ApproveButton { get; }
    internal Button CancelButton { get; }
    internal TextBox PacketPreviewBox { get; }
    internal CheckBox AutoApproveSessionCheck { get; }

    internal CouncilConsentCard(
        CouncilBatchConsent consent,
        IReadOnlyList<string> excludedSeatSummaries,
        Action onApprove,
        Action onCancel,
        bool initialSessionAutoApprove = false,
        Action<bool>? onSessionAutoApproveChanged = null,
        IReadOnlyList<CouncilInSituSeatOption>? inSituSeatOptions = null,
        Func<IReadOnlyList<CouncilSeatSpec>, AssistantProviderKind, CouncilBatchConsent?>? onRebindSeats = null,
        Action? onOpenSettings = null,
        string? originalTurn = null,
        string? beforeYouSend = null)
    {
        ArgumentNullException.ThrowIfNull(consent);
        currentConsent = consent;
        Name = "CouncilConsentCard";
        Classes.Add("cli-inline-gate");
        AutomationProperties.SetName(this, "Design council consent");

        var root = new StackPanel();
        root.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap2"));

        HeadingControl = new TextBlock
        {
            Name = "CouncilConsentHeading",
            Text = StudioCopy.CouncilConsentHeader,
            Focusable = true,
            TextWrapping = TextWrapping.Wrap,
            FontWeight = FontWeight.SemiBold
        };
        HeadingControl.Classes.Add("caption");
        HeadingControl.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
        // Part C §C6: Enter on the heading does nothing (no accidental send).
        HeadingControl.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Return)
                e.Handled = true;
        };
        root.Children.Add(new WrapPanel
        {
            Classes = { "toolbar-wrap" },
            Children = { HeadingControl, StudioWorkspaceView.ExplainAt(this, "workflow.multi-model-council") }
        });

        // The likely figure first: it is what a person decides on. The bound stands below it, small.
        LikelyCostText = new TextBlock { Name = "CouncilLikelyCostText", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
        root.Children.Add(LikelyCostText);
        HighestCostText = new TextBlock { Name = "CouncilHighestCostText", TextWrapping = TextWrapping.Wrap };
        HighestCostText.Classes.Add("pnl-note");
        root.Children.Add(HighestCostText);
        var stopLabel = new TextBlock { Text = StopLabel, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        stopLabel.Classes.Add("pnl-note");
        StopBox = new TextBox { Name = "CouncilStopAtDollarsBox", MinWidth = 80 };
        AutomationProperties.SetName(StopBox, StopLabel);
        ToolTip.SetTip(StopBox, "Your own limit for this run. It is never passed.");
        root.Children.Add(new WrapPanel { Classes = { "toolbar-wrap" }, Children = { stopLabel, StopBox } });
        StopText = new TextBlock { Name = "CouncilStopText", TextWrapping = TextWrapping.Wrap };
        StopText.Classes.Add("pnl-note");
        root.Children.Add(StopText);

        int maxOutputTokens = consent.Seats.Count > 0 ? consent.Seats.Max(s => s.PerRequestMaxTokens) : 8_192;
        SummaryControl = new TextBlock
        {
            Name = "CouncilConsentSummaryText",
            Text = StudioCopy.CouncilConsentBody(
                Encoding.UTF8.GetByteCount(consent.Packet.CanonicalText),
                consent.Seats.Count,
                consent.MaxLogicalCalls,
                consent.MaxPhysicalRequests,
                maxOutputTokens),
            TextWrapping = TextWrapping.Wrap
        };
        SummaryControl.Classes.Add("prop-title");
        root.Children.Add(SummaryControl);
        if (beforeYouSend is not null)
            root.Children.Add(new TextBlock { Name = "CouncilConsentShapeText", Text = beforeYouSend, TextWrapping = TextWrapping.Wrap, Classes = { "prop-title" } });

        var seatsPanel = new StackPanel { Name = "CouncilSeatRowsPanel" };
        seatsPanel.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap1"));

        QuorumNoticeControl = new TextBlock
        {
            Name = "CouncilQuorumNoticeText",
            Text = "Select at least 2 evaluated models to run the design council.",
            IsVisible = false,
            TextWrapping = TextWrapping.Wrap
        };
        QuorumNoticeControl.Classes.Add("pnl-note");

        var seatChecks = new List<(CouncilInSituSeatOption Option, CheckBox Check, TextBlock LabelText)>();

        if (inSituSeatOptions is { Count: > 0 } && onRebindSeats is not null)
        {
            var pickerHeader = new TextBlock
            {
                Name = "CouncilModelPickerLabel",
                Text = "Models for this council run (check 2 to 4):",
                TextWrapping = TextWrapping.Wrap
            };
            pickerHeader.Classes.Add("pnl-note");
            seatsPanel.Children.Add(pickerHeader);

            for (int i = 0; i < inSituSeatOptions.Count; i++)
            {
                var opt = inSituSeatOptions[i];
                string line = FormatOptionLine(opt, i + 1, opt.ProviderKind == currentConsent.CoordinatorProvider);
                var labelBlock = new TextBlock
                {
                    Name = $"CouncilConsentSeatRow_{i + 1}",
                    Text = line,
                    TextWrapping = TextWrapping.Wrap
                };
                labelBlock.Classes.Add("pnl-cell");
                labelBlock.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));

                var check = new CheckBox
                {
                    Name = $"CouncilSeatCheck_{opt.ProviderKind}",
                    IsEnabled = opt.EligibleSpec is not null,
                    IsChecked = opt.EligibleSpec is not null && opt.InitiallySelected,
                    Content = labelBlock
                };
                string tip = opt.EligibleSpec is not null
                    ? $"Include or exclude {opt.ProviderName} ({opt.EligibleSpec.ModelId.Value}) in this council run"
                    : $"{opt.ProviderName} unavailable: {opt.UnavailableReason ?? "Not configured"}";
                AutomationProperties.SetName(check, line);
                ToolTip.SetTip(check, tip);
                seatChecks.Add((opt, check, labelBlock));
                seatsPanel.Children.Add(check);
            }

            var coordRow = new WrapPanel
            {
                Name = "CouncilCoordinatorRow",
                Classes = { "toolbar-wrap" }
            };
            var coordLabel = new TextBlock
            {
                Text = "Coordinator:",
                VerticalAlignment = VerticalAlignment.Center
            };
            coordLabel.Classes.Add("pnl-note");
            CoordinatorCombo = new ComboBox
            {
                Name = "CouncilCoordinatorPicker",
                MinWidth = 180
            };
            AutomationProperties.SetName(CoordinatorCombo, "Council coordinator model");
            ToolTip.SetTip(CoordinatorCombo, "Choose which checked model coordinates Stage 4 convergence");
            coordRow.Children.Add(coordLabel);
            coordRow.Children.Add(CoordinatorCombo);

            if (onOpenSettings is not null)
            {
                var settingsBtn = new Button
                {
                    Name = "CouncilOpenSettingsButton",
                    Content = "Provider settings…",
                    Classes = { "cli-term-action" }
                };
                AutomationProperties.SetName(settingsBtn, "Open assistant provider settings");
                ToolTip.SetTip(settingsBtn, "Open provider settings to add keys or run model evaluations");
                settingsBtn.Click += (_, _) => onOpenSettings();
                coordRow.Children.Add(settingsBtn);
            }
            seatsPanel.Children.Add(coordRow);
            seatsPanel.Children.Add(QuorumNoticeControl);
        }
        else
        {
            for (int i = 0; i < consent.Seats.Count; i++)
            {
                var seat = consent.Seats[i];
                bool isCoord = seat.ProviderKind == consent.CoordinatorProvider;
                string providerName = AssistantCopy.ProviderDisplayName(seat.ProviderKind);
                string seatLabel = isCoord
                    ? string.Create(CultureInfo.InvariantCulture, $"Seat {i + 1} (coord.)")
                    : string.Create(CultureInfo.InvariantCulture, $"Seat {i + 1}");
                string evalDate = seat.EvaluatedAtUtc.ToUniversalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                string usage = string.Create(CultureInfo.InvariantCulture,
                    $"{seat.DailyUsedUtc} / {seat.DailyRequestCap} used today (UTC)");
                string line = $"{seatLabel} \u00B7 {providerName} \u00B7 {seat.ModelId.Value} \u00B7 {seat.EndpointOrigin} \u00B7 Evaluated {evalDate} \u00B7 {usage}";

                var rowText = new TextBlock
                {
                    Name = $"CouncilConsentSeatRow_{i + 1}",
                    Text = line,
                    TextWrapping = TextWrapping.Wrap
                };
                rowText.Classes.Add("pnl-cell");
                rowText.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
                AutomationProperties.SetName(rowText, line);
                ToolTip.SetTip(rowText, line);
                seatsPanel.Children.Add(rowText);
            }
        }
        root.Children.Add(seatsPanel);

        string excludedDisplay = excludedSeatSummaries.Count == 0
            ? "Excluded: none"
            : "Excluded: " + string.Join("; ", excludedSeatSummaries);
        var excludedText = new TextBlock
        {
            Name = "CouncilExcludedSeatsText",
            Text = excludedDisplay,
            TextWrapping = TextWrapping.Wrap
        };
        excludedText.Classes.Add("pnl-note");
        root.Children.Add(excludedText);

        string fullHash = consent.Packet.PacketBlake3;
        string shortHash = fullHash.Length > 12 ? $"{fullHash[..6]}\u2026{fullHash[^4..]}" : fullHash;
        var hashText = new TextBlock
        {
            Name = "CouncilPacketHashText",
            Text = $"Packet hash b3:{shortHash} (seed {consent.Packet.Seed})",
            TextWrapping = TextWrapping.Wrap
        };
        hashText.Classes.Add("pnl-note");
        hashText.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
        AutomationProperties.SetName(hashText, $"Packet hash b3:{fullHash}");
        ToolTip.SetTip(hashText, $"Packet hash b3:{fullHash}");
        root.Children.Add(hashText);

        root.Children.Add(new TextBlock
        {
            Name = "CouncilModeText",
            Text = CouncilDesignReview.ModeLine(consent.Mode, originalTurn),
            TextWrapping = TextWrapping.Wrap,
            FontWeight = FontWeight.SemiBold
        });

        if (CouncilDesignReview.OutgoingWords(consent) is { } approved)
        {
            bool changed = originalTurn != null && approved != originalTurn;
            root.Children.Add(new TextBlock
            {
                Text = changed ? "Privacy edits applied. Review your outgoing words." : "Your words to each model",
                TextWrapping = TextWrapping.Wrap,
                FontWeight = FontWeight.SemiBold
            });
            var turn = new TextBox
            {
                Name = "CouncilApprovedTurn", IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = true, Text = approved
            };
            turn.Bind(Layoutable.MaxHeightProperty, this.GetResourceObservable("GuidedPayloadMaxHeight"));
            AutomationProperties.SetName(turn, "Approved designer message");
            root.Children.Add(turn);
        }
        foreach (string line in CouncilDesignReview.Disclosures(consent))
            root.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });

        PacketPreviewBox = new TextBox
        {
            Name = "CouncilPacketPreviewBox",
            IsVisible = false,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            Text = ""
        };
        PacketPreviewBox.Classes.Add("cli-prompt");
        PacketPreviewBox.Bind(Layoutable.MaxHeightProperty, this.GetResourceObservable("GuidedPayloadMaxHeight"));
        AutomationProperties.SetName(PacketPreviewBox, "Design council packet preview");
        root.Children.Add(PacketPreviewBox);

        AutoApproveSessionCheck = new CheckBox
        {
            Name = "CouncilAutoApproveSessionCheck",
            IsVisible = !consent.UsesSourceReplies,
            Content = StudioCopy.CouncilAutoApproveSessionLabel,
            IsChecked = initialSessionAutoApprove
        };
        AutomationProperties.SetName(AutoApproveSessionCheck, StudioCopy.CouncilAutoApproveSessionLabel);
        AutoApproveSessionCheck.IsCheckedChanged += (_, _) =>
            onSessionAutoApproveChanged?.Invoke(AutoApproveSessionCheck.IsChecked == true);
        root.Children.Add(AutoApproveSessionCheck);

        // Tab order per Part C §C6: heading -> seats -> Show packet -> Send council run -> Not now
        ShowPacketButton = new Button
        {
            Name = "CouncilShowPacketButton",
            Content = StudioCopy.CouncilShowPacketButton,
            Classes = { "cli-term-action" }
        };
        AutomationProperties.SetName(ShowPacketButton, StudioCopy.CouncilShowPacketButton);
        ShowPacketButton.Click += (_, _) =>
        {
            bool nextVisible = !PacketPreviewBox.IsVisible;
            PacketPreviewBox.IsVisible = nextVisible;
            PacketPreviewBox.Text = nextVisible ? currentConsent.Packet.CanonicalText : "";
            ShowPacketButton.Content = nextVisible ? "Hide packet" : StudioCopy.CouncilShowPacketButton;
        };

        ApproveButton = new Button
        {
            Name = "CouncilApproveButton",
            Content = StudioCopy.CouncilConsentSendButton,
            Classes = { "primary" }
        };
        ApproveButton.Bind(Layoutable.MinHeightProperty, this.GetResourceObservable("CompactTargetSize"));
        ApproveButton.Bind(TemplatedControl.PaddingProperty, this.GetResourceObservable("ModeBarButtonPadding"));
        AutomationProperties.SetName(ApproveButton, StudioCopy.CouncilConsentSendButton);
        ApproveButton.Click += (_, _) => onApprove();

        StopBox.TextChanged += (_, _) => RefreshCost();
        RefreshCost();

        CancelButton = new Button
        {
            Name = "CouncilCancelButton",
            Content = StudioCopy.CouncilConsentCancelButton,
            Classes = { "cli-term-action" }
        };
        AutomationProperties.SetName(CancelButton, StudioCopy.CouncilConsentCancelButton);
        CancelButton.Click += (_, _) => onCancel();

        var actions = new WrapPanel { Classes = { "toolbar-wrap" } };
        actions.Children.Add(ShowPacketButton);
        actions.Children.Add(ApproveButton);
        actions.Children.Add(CancelButton);
        root.Children.Add(actions);

        if (seatChecks.Count > 0 && CoordinatorCombo is not null && onRebindSeats is not null)
        {
            void SyncInSituSelection(bool fromCoordinatorChange)
            {
                if (updatingSelection) return;
                updatingSelection = true;
                try
                {
                    var checkedSpecs = seatChecks
                        .Where(s => s.Check.IsChecked == true && s.Option.EligibleSpec is not null)
                        .Select(s => s.Option.EligibleSpec!)
                        .ToArray();

                    var currentCoordKind = (CoordinatorCombo.SelectedItem as CoordinatorComboItem)?.ProviderKind
                        ?? currentConsent.CoordinatorProvider;

                    if (!fromCoordinatorChange)
                    {
                        var comboItems = checkedSpecs
                            .Select(s => new CoordinatorComboItem(
                                s.ProviderKind,
                                $"{AssistantCopy.ProviderDisplayName(s.ProviderKind)} ({s.ModelId.Value})"))
                            .ToArray();
                        CoordinatorCombo.ItemsSource = comboItems;
                        var match = comboItems.FirstOrDefault(i => i.ProviderKind == currentCoordKind) ?? comboItems.FirstOrDefault();
                        CoordinatorCombo.SelectedItem = match;
                        CoordinatorCombo.IsEnabled = comboItems.Length > 0;
                        if (match is not null)
                            currentCoordKind = match.ProviderKind;
                    }

                    var unpickedNames = seatChecks
                        .Where(s => s.Option.EligibleSpec is not null && s.Check.IsChecked != true)
                        .Select(s => $"{s.Option.ProviderName}: unchecked for this run")
                        .Concat(seatChecks
                            .Where(s => s.Option.EligibleSpec is null)
                            .Select(s => $"{s.Option.ProviderName}: {s.Option.UnavailableReason ?? "unavailable"}"))
                        .ToArray();
                    excludedText.Text = unpickedNames.Length == 0
                        ? "Excluded: none"
                        : "Excluded: " + string.Join("; ", unpickedNames);

                    if (checkedSpecs.Length < 2)
                    {
                        ApproveButton.IsEnabled = selectionStands = false;
                        QuorumNoticeControl.Text = "Select at least 2 evaluated models to run the design council.";
                        QuorumNoticeControl.IsVisible = true;
                        for (int idx = 0; idx < seatChecks.Count; idx++)
                        {
                            var sc = seatChecks[idx];
                            string txt = FormatOptionLine(sc.Option, idx + 1, false);
                            sc.LabelText.Text = txt;
                            AutomationProperties.SetName(sc.Check, txt);
                        }
                        return;
                    }

                    var rebound = onRebindSeats(checkedSpecs, currentCoordKind);
                    if (rebound is null)
                    {
                        ApproveButton.IsEnabled = selectionStands = false;
                        QuorumNoticeControl.Text = "Selected models do not have enough daily quota headroom for a council run.";
                        QuorumNoticeControl.IsVisible = true;
                        return;
                    }

                    currentConsent = rebound;
                    QuorumNoticeControl.IsVisible = false;
                    selectionStands = true;
                    RefreshCost();

                    if (CoordinatorCombo.ItemsSource is IEnumerable<CoordinatorComboItem> items)
                    {
                        var actualCoordItem = items.FirstOrDefault(i => i.ProviderKind == rebound.CoordinatorProvider);
                        if (actualCoordItem is not null && !Equals(CoordinatorCombo.SelectedItem, actualCoordItem))
                            CoordinatorCombo.SelectedItem = actualCoordItem;
                    }

                    int tokens = rebound.Seats.Count > 0 ? rebound.Seats.Max(s => s.PerRequestMaxTokens) : 8_192;
                    SummaryControl.Text = StudioCopy.CouncilConsentBody(
                        Encoding.UTF8.GetByteCount(rebound.Packet.CanonicalText),
                        rebound.Seats.Count,
                        rebound.MaxLogicalCalls,
                        rebound.MaxPhysicalRequests,
                        tokens);

                    for (int idx = 0; idx < seatChecks.Count; idx++)
                    {
                        var sc = seatChecks[idx];
                        bool isCoord = sc.Check.IsChecked == true && sc.Option.ProviderKind == rebound.CoordinatorProvider;
                        string txt = FormatOptionLine(sc.Option, idx + 1, isCoord);
                        sc.LabelText.Text = txt;
                        AutomationProperties.SetName(sc.Check, txt);
                    }

                    if (PacketPreviewBox.IsVisible)
                        PacketPreviewBox.Text = currentConsent.Packet.CanonicalText;
                }
                finally
                {
                    updatingSelection = false;
                }
            }

            foreach (var sc in seatChecks)
                sc.Check.IsCheckedChanged += (_, _) => SyncInSituSelection(fromCoordinatorChange: false);
            CoordinatorCombo.SelectionChanged += (_, _) => SyncInSituSelection(fromCoordinatorChange: true);
            SyncInSituSelection(fromCoordinatorChange: false);
        }

        ToolTip.SetTip(PacketPreviewBox, "Review the shared design packet. Each request also includes instructions. Later stages add review material. Ctrl+C copies the packet.");
        ToolTip.SetTip(AutoApproveSessionCheck, "Allow later council runs in this session without another confirmation");
        ToolTip.SetTip(ShowPacketButton, "Show or hide the outbound design packet");
        ToolTip.SetTip(ApproveButton, "Send this design packet to the checked models");
        ToolTip.SetTip(CancelButton, "Return without contacting providers (Esc)");
        Child = root;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && !e.Handled)
            {
                e.Handled = true;
                onCancel();
            }
        };
    }

    /// <summary>Puts the person's stop into the terms and shows what the terms now cost. A stop that cannot be read blocks the send:
    /// a person who typed a limit must not start a run without one.</summary>
    private void RefreshCost()
    {
        string typed = (StopBox.Text ?? "").Trim().TrimStart('$').Trim();
        bool valid = typed.Length == 0;
        decimal? stop = null;
        if (!valid && decimal.TryParse(typed, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal amount) && amount > 0)
        {
            valid = true;
            stop = amount;
        }
        currentConsent = currentConsent with { StopAtDollars = stop };
        var lines = CouncilDesignReview.CostLines(currentConsent);
        LikelyCostText.Text = lines[0];
        HighestCostText.Text = lines[1];
        // Earlier runs, and a council that was cut off, stand below the stop.
        StopText.Text = valid ? string.Join("\n", lines.Skip(2)) : StopInvalid;
        ApproveButton.IsEnabled = selectionStands && valid &&
            CouncilModelTable.StopProblem(currentConsent, Encoding.UTF8.GetByteCount(currentConsent.Packet.CanonicalText)) == null;
    }

    private static string FormatOptionLine(CouncilInSituSeatOption opt, int index, bool isCoordinator)
    {
        if (opt.EligibleSpec is not { } seat)
            return $"Seat {index} \u00B7 {opt.ProviderName} \u00B7 {opt.UnavailableReason ?? "Not configured"}";

        string seatLabel = isCoordinator
            ? string.Create(CultureInfo.InvariantCulture, $"Seat {index} (coord.)")
            : string.Create(CultureInfo.InvariantCulture, $"Seat {index}");
        string evalDate = seat.EvaluatedAtUtc.ToUniversalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string usage = string.Create(CultureInfo.InvariantCulture,
            $"{seat.DailyUsedUtc} / {seat.DailyRequestCap} used today (UTC)");
        return $"{seatLabel} \u00B7 {opt.ProviderName} \u00B7 {seat.ModelId.Value} \u00B7 {seat.EndpointOrigin} \u00B7 Evaluated {evalDate} \u00B7 {usage}";
    }
}

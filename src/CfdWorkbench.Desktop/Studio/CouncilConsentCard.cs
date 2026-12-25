using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Assistant;

namespace CfdWorkbench.Desktop.Studio;

/// <summary>
/// Upfront batch consent card for <c>/wing council</c> (Part B §B6, Part C §C4–C6, UX-MRC-3, U15a).
/// Discloses every target endpoint origin, frontier model ID, eval v3.0 receipt date, logical/physical request ceilings,
/// per-provider UTC daily cap usage, excluded seats, and byte-exact packet hash with zero bytes sent before approval.
/// Focus lands on the heading (Enter on the heading does nothing); Esc invokes Not now.
/// </summary>
internal sealed class CouncilConsentCard : Border
{
    internal TextBlock HeadingControl { get; }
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
        Action<bool>? onSessionAutoApproveChanged = null)
    {
        ArgumentNullException.ThrowIfNull(consent);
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
        root.Children.Add(new WrapPanel { Classes = { "toolbar-wrap" },
            Children = { HeadingControl, StudioWorkspaceView.ExplainAt(this, "workflow.multi-model-council") } });

        int maxOutputTokens = consent.Seats.Count > 0 ? consent.Seats.Max(s => s.PerRequestMaxTokens) : 8_192;
        var summaryText = new TextBlock
        {
            Name = "CouncilConsentSummaryText",
            Text = StudioCopy.CouncilConsentBody(
                consent.Seats.Count,
                consent.MaxLogicalCalls,
                consent.MaxPhysicalRequests,
                maxOutputTokens),
            TextWrapping = TextWrapping.Wrap
        };
        summaryText.Classes.Add("prop-title");
        root.Children.Add(summaryText);

        var seatsPanel = new StackPanel { Name = "CouncilSeatRowsPanel" };
        seatsPanel.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap1"));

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
            Content = StudioCopy.CouncilAutoApproveSessionLabel,
            IsChecked = initialSessionAutoApprove
        };
        AutomationProperties.SetName(AutoApproveSessionCheck, StudioCopy.CouncilAutoApproveSessionLabel);
        AutoApproveSessionCheck.IsCheckedChanged += (_, _) =>
            onSessionAutoApproveChanged?.Invoke(AutoApproveSessionCheck.IsChecked == true);
        root.Children.Add(AutoApproveSessionCheck);

        // Tab order per Part C §C6: heading -> Show packet -> Send council run -> Not now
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
            PacketPreviewBox.Text = nextVisible ? consent.Packet.CanonicalText : "";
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

        ToolTip.SetTip(PacketPreviewBox, "Review the exact request before sending it (Ctrl+C to copy)");
        ToolTip.SetTip(AutoApproveSessionCheck, "Allow later council runs in this session without another confirmation");
        ToolTip.SetTip(ShowPacketButton, "Show or hide the outbound design packet");
        ToolTip.SetTip(ApproveButton, "Send this design packet to the listed providers");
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
}

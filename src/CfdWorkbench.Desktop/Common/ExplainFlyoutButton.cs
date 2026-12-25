using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using CfdWorkbench.Core.Explain;

namespace CfdWorkbench.Desktop.Common;

/// <summary>
/// Ubiquitous offline-first <c>?</c> engineering literacy trigger (<c>What · Why · How</c>) with optional
/// live foil context and 1-click <c>"Ask AI deeper…"</c> escalation.
/// Token-pure (<c>Styles.axaml</c> resources only), WCAG 2.2 AA 24x24 compact target, zero <c>LiveSetting</c>,
/// and zero <c>event</c> declarations (uses <see cref="OnAskAiDeeper"/> delegate).
/// </summary>
public sealed class ExplainFlyoutButton : Button
{
    public static readonly StyledProperty<string> TopicIdProperty =
        AvaloniaProperty.Register<ExplainFlyoutButton, string>(nameof(TopicId), "workflow.fidelity-tiers");

    private readonly Flyout explainFlyout;
    private Action<EngineeringExplainTopic>? onAskAiDeeper;
    private Func<string?>? liveContextProvider;

    protected override Type StyleKeyOverride => typeof(Button);

    public ExplainFlyoutButton()
        : this("workflow.fidelity-tiers", null, null)
    {
    }

    public ExplainFlyoutButton(
        string topicId,
        Action<EngineeringExplainTopic>? onAskAiDeeper = null,
        Func<string?>? liveContextProvider = null)
    {
        this.onAskAiDeeper = onAskAiDeeper;
        this.liveContextProvider = liveContextProvider;

        Content = "?";
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalContentAlignment = HorizontalAlignment.Center;
        VerticalContentAlignment = VerticalAlignment.Center;

        this.Bind(MinWidthProperty, this.GetResourceObservable("CompactTargetSize"));
        this.Bind(MinHeightProperty, this.GetResourceObservable("CompactTargetSize"));
        this.Bind(PaddingProperty, this.GetResourceObservable("ChipPadding"));
        this.Bind(CornerRadiusProperty, this.GetResourceObservable("RoundedSm"));
        this.Bind(BorderThicknessProperty, this.GetResourceObservable("HairlineThickness"));
        this.Bind(BorderBrushProperty, this.GetResourceObservable("ControlLineBrush"));
        this.Bind(BackgroundProperty, this.GetResourceObservable("SurfaceBrush"));
        this.Bind(ForegroundProperty, this.GetResourceObservable("InkBrush"));

        explainFlyout = new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            ShowMode = FlyoutShowMode.Standard
        };
        explainFlyout.Opening += (_, _) => explainFlyout.Content = BuildFlyoutCard();
        Flyout = explainFlyout;
        Click += (_, _) =>
        {
            if (!explainFlyout.IsOpen && VisualRoot is not null)
                explainFlyout.ShowAt(this);
        };

        TopicId = string.IsNullOrWhiteSpace(topicId) ? "workflow.fidelity-tiers" : topicId.Trim();
        RefreshMetadata();
    }

    public string TopicId
    {
        get => GetValue(TopicIdProperty);
        set => SetValue(TopicIdProperty, string.IsNullOrWhiteSpace(value) ? "workflow.fidelity-tiers" : value.Trim());
    }

    public Action<EngineeringExplainTopic>? OnAskAiDeeper
    {
        get => onAskAiDeeper;
        set
        {
            onAskAiDeeper = value;
            if (explainFlyout.IsOpen)
                explainFlyout.Content = BuildFlyoutCard();
        }
    }

    public Func<string?>? LiveContextProvider
    {
        get => liveContextProvider;
        set
        {
            liveContextProvider = value;
            if (explainFlyout.IsOpen)
                explainFlyout.Content = BuildFlyoutCard();
        }
    }

    public EngineeringExplainTopic Topic => EngineeringExplainCatalog.Get(TopicId);

    public Flyout ExplainFlyout => explainFlyout;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TopicIdProperty)
            RefreshMetadata();
    }

    private void RefreshMetadata()
    {
        var topic = Topic;
        AutomationProperties.SetName(this, $"Explain {topic.Title}");
        ToolTip.SetTip(this, $"{topic.Title} — {topic.What} (Click for What, Why, and How)");
        explainFlyout.Content = BuildFlyoutCard();
    }

    public Border BuildFlyoutCard()
    {
        var topic = Topic;

        var categoryText = new TextBlock
        {
            Name = "ExplainCategoryText",
            Text = topic.Category,
            Classes = { "pnl-note" }
        };

        var titleText = new TextBlock
        {
            Name = "ExplainTitleText",
            Text = topic.Title,
            TextWrapping = TextWrapping.Wrap,
            Classes = { "prop-title" }
        };

        var formulaChipText = new TextBlock
        {
            Name = "ExplainFormulaText",
            Text = topic.UnitOrFormula,
            TextWrapping = TextWrapping.Wrap,
            Classes = { "pnl-cell" }
        };
        formulaChipText.Bind(TextBlock.FontFamilyProperty, formulaChipText.GetResourceObservable("MonoFontFamily"));

        var formulaChip = new Border
        {
            Classes = { "prop-chip" },
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = formulaChipText
        };

        var stack = new StackPanel();
        stack.Bind(StackPanel.SpacingProperty, stack.GetResourceObservable("StackGap2"));
        stack.Children.Add(categoryText);
        stack.Children.Add(titleText);
        stack.Children.Add(formulaChip);
        stack.Children.Add(BuildSection("ExplainWhatText", "What it is", topic.What));
        stack.Children.Add(BuildSection("ExplainWhyText", "Why it matters", topic.Why));
        stack.Children.Add(BuildSection("ExplainHowText", "How to use it here", topic.How));

        string? liveContext = liveContextProvider?.Invoke();
        if (!string.IsNullOrWhiteSpace(liveContext))
        {
            stack.Children.Add(BuildSection("ExplainLiveContextText", "Current foil context", liveContext.Trim()));
        }

        if (onAskAiDeeper is { } askCallback)
        {
            var askBtn = new Button
            {
                Name = "ExplainAskAiButton",
                Content = "Ask AI deeper…",
                HorizontalAlignment = HorizontalAlignment.Left
            };
            askBtn.Bind(MinHeightProperty, askBtn.GetResourceObservable("CompactTargetSize"));
            askBtn.Bind(PaddingProperty, askBtn.GetResourceObservable("Space2"));
            AutomationProperties.SetName(askBtn, $"Ask AI deeper about {topic.Title}");
            ToolTip.SetTip(askBtn, $"Send {topic.Title} and active foil scalar context to the AI assistant");
            askBtn.Click += (_, _) =>
            {
                explainFlyout.Hide();
                askCallback(topic);
            };
            stack.Children.Add(askBtn);
        }

        var card = new Border
        {
            Name = "ExplainFlyoutCard",
            Child = stack
        };
        card.Bind(Border.MaxWidthProperty, card.GetResourceObservable("GuidedTipCardMaxWidth"));
        card.Bind(Border.PaddingProperty, card.GetResourceObservable("Space3"));
        card.Bind(Border.CornerRadiusProperty, card.GetResourceObservable("RoundedSm"));
        card.Bind(Border.BorderThicknessProperty, card.GetResourceObservable("HairlineThickness"));
        card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("ControlLineBrush"));
        card.Bind(Border.BackgroundProperty, card.GetResourceObservable("SurfaceBrush"));
        return card;
    }

    private static StackPanel BuildSection(string textName, string heading, string body)
    {
        var group = new StackPanel();
        group.Bind(StackPanel.SpacingProperty, group.GetResourceObservable("StackGap1"));
        group.Children.Add(new TextBlock
        {
            Text = heading,
            Classes = { "pnl-head" }
        });
        group.Children.Add(new TextBlock
        {
            Name = textName,
            Text = body,
            TextWrapping = TextWrapping.Wrap,
            Classes = { "pnl-cell" }
        });
        return group;
    }
}

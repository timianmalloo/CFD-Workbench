using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis;
using CfdWorkbench.Core;

namespace CfdWorkbench.Desktop.Analysis;

/// <summary>The Custom operating point used by the GUI and CLI is built by OperatingPoints.Custom.</summary>
public partial class ConditionsBand : UserControl
{
    private const double CompactWidth = 1100;
    private readonly Control[] inlineHelpButtons;

    public ConditionsBand()
    {
        InitializeComponent();
        Control hRe = EngineeringHelp.Create("hydro.reynolds-number", () => DerivedRe.Text);
        Control hWater = EngineeringHelp.Create("setup.water-properties", CurrentWaterHelpContext);
        Control hSigma = EngineeringHelp.Create("hydro.cavitation-number-sigma", () => DerivedSigma.Text);
        Control hCl = EngineeringHelp.Create("hydro.lift-coefficient", () => $"α = {AlphaInput.Text}°");
        inlineHelpButtons = [hRe, hWater, hSigma, hCl];
        BandRow.Children.Insert(BandRow.Children.IndexOf(SpeedUnit) + 1, hRe);
        BandRow.Children.Insert(BandRow.Children.IndexOf(WaterDefaultNote) + 1, hWater);
        BandRow.Children.Insert(BandRow.Children.IndexOf(DepthInput) + 2, hSigma);
        BandRow.Children.Insert(BandRow.Children.IndexOf(FindAlphaButton) + 1, hCl);
        EvaluateButton.Click += (_, _) => Activate();
        FindAlphaButton.Click += (_, _) => OpenFindAlpha();
        SpeedInput.PropertyChanged += (_, args) => { if (!formattingSpeed && args.Property == TextBox.TextProperty) Edited(); };
        DepthInput.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) Edited(); };
        AlphaInput.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) Edited(); };
        WaterInput.SelectionChanged += (_, _) =>
        {
            if (syncingWater || WaterInput.SelectedIndex < 0) return;
            WaterInput.PlaceholderText = null;
            currentSalinityGPerKg = WaterInput.SelectedIndex == 1 ? 0.0 : OperatingPoints.SaltSalinityGPerKg;
            Edited(waterKindEdited: true);
        };
        WaterTempInput.PropertyChanged += (_, args) => { if (!syncingWater && args.Property == TextBox.TextProperty) Edited(waterTempEdited: true); };
        UpdateWaterDefaultNote(localWaterSelection);
        SizeChanged += (_, args) => { if (args.WidthChanged) SetAvailableWidth(Bounds.Width); };
    }

    public event Action<OperatingPoint, WaterRecord>? EvaluateRequested;
    public event Action? CancelRequested;
    public double? ReferenceChordMeters { get; set; }

    // Keep the SI builder for unbound callers. The shell supplies the complete display preference on attachment.
    private UnitPreferences preferences = UnitPreferences.ScientificLegacy();
    private WorkbenchController? owner;
    private bool formattingSpeed;
    private bool syncingWater;
    private int syncedWaterVersion = -1;
    private double currentSalinityGPerKg = OperatingPoints.SaltSalinityGPerKg;
    private WaterSelection localWaterSelection = new(
        WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg),
        WaterFieldSource.Default,
        WaterFieldSource.Default);
    private double? convertedSpeed;       // m/s behind SpeedInput while the box still shows the text a unit change wrote
    private string? convertedText;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        owner = this.FindAncestorOfType<Shell.ShellHost>()?.Controller;
        if (owner is null) return;
        owner.UnitsChanged += RefreshUnits;
        RefreshUnits();
        SyncWater(owner);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (owner is not null) owner.UnitsChanged -= RefreshUnits;
        owner = null;
        base.OnDetachedFromVisualTree(e);
    }

    // A mode-only change raises UnitsChanged without changing the system supplied by ModelArea.
    private void RefreshUnits()
    {
        if (owner is not null) Units = owner.AnalysisUnits;
    }

    public Units Units
    {
        get => preferences.System;
        set
        {
            Preferences = owner?.UnitPreferences.WithSystem(value) ?? UnitPreferences.RiderDefault(value);
            TargetLoad.IsVisible = owner?.AnalysisOperatingPoint.Load is not null;
            TargetLoad.Text = owner?.AnalysisOperatingPoint.Load is double load
                ? $"Target {Labels.Number(Labels.Force(load, preferences), "0.##")} {Labels.ForceUnit(preferences)}" : "";
            if (availableWidth > 0) SetAvailableWidth(availableWidth);
        }
    }

    private UnitPreferences Preferences
    {
        get => preferences;
        set
        {
            if (preferences == value) return;
            bool changeSpeed = Labels.SpeedUnit(preferences) != Labels.SpeedUnit(value);
            double? metersPerSecond = TryBuildSpeed();
            preferences = value;
            if (!changeSpeed) return;
            SpeedUnit.Text = Labels.SpeedUnit(value);
            Avalonia.Automation.AutomationProperties.SetName(SpeedInput,
                SpeedUnit.Text == "kn" ? "Speed in knots" : "Speed in metres per second");
            if (metersPerSecond is { } speed)
            {
                convertedSpeed = speed;
                convertedText = Labels.Number(Labels.Speed(speed, value), "0.##");
                // A display change must not write a new pending operating point or drop an existing load.
                formattingSpeed = true;
                try { SpeedInput.Text = convertedText; }
                finally { formattingSpeed = false; }
            }
            RefreshDerived();
        }
    }

    /// <summary>The dialog this band last opened (null before one), for the shell's checks.</summary>
    public FindAlphaDialog? FindDialog { get; private set; }

    private void OpenFindAlpha()
    {
        if (this.FindAncestorOfType<Shell.ShellHost>()?.Controller is not { } controller || TryBuildSpeed() is not { } speed) return;
        FindDialog = new FindAlphaDialog(controller, speed, alpha =>
        {
            AlphaInput.Text = Labels.Number(alpha, "0.00");
            controller.ApplyFoundAlpha(alpha);   // the pending α only; Evaluate stays explicit
        }, Units);
        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            FindDialog.RequestedThemeVariant = owner.ActualThemeVariant;
            FindDialog.Show(owner);
        }
        else FindDialog.Show();
    }

    public static string SpeedUnitText(Units value) => Labels.SpeedUnit(UnitPreferences.RiderDefault(value));

    internal static void UpdateUnitsButton(Button button, UnitPreferences prefs)
    {
        string label = $"{prefs.System} ({Labels.ForceUnit(prefs)}, {Labels.SpeedUnit(prefs)})";
        if (button.Content as string == label) return;
        button.Content = label;
        Avalonia.Automation.AutomationProperties.SetName(button, $"{label}. Switch display units");
    }

    private double? TryBuildSpeed()
    {
        try { return BuildSpeedMetersPerSecond(); }
        catch (ContractError) { return null; }
    }

    private double BuildSpeedMetersPerSecond()
    {
        if (convertedSpeed is { } kept && SpeedInput.Text == convertedText) return kept;
        double typed = Parse(SpeedInput.Text, "ANA-INPUT-SPEED");
        return Labels.SpeedToMetersPerSecond(typed, preferences);
    }
    public bool Running { get; private set; }

    /// <summary>One builder for GUI and CLI run-key inputs (CLI-01).</summary>
    public OperatingPoint BuildOperatingPoint()
    {
        double speed = BuildSpeedMetersPerSecond();
        double alpha = Parse(AlphaInput.Text, "ANA-INPUT-ALPHA");
        double? depth = string.IsNullOrWhiteSpace(DepthInput.Text) ? null : Parse(DepthInput.Text, "ANA-INPUT-DEPTH");
        var op = OperatingPoints.Custom(speed, alpha, depth);
        OperatingPoints.Validate(op);
        return op;
    }

    public WaterRecord BuildWater()
    {
        double tempC = Parse((WaterTempInput.Text ?? "").Replace('−', '-'), "ANA-INPUT-WATER");
        return WaterTable.At(tempC, currentSalinityGPerKg);
    }

    private WaterRecord? TryBuildWater()
    {
        try { return BuildWater(); }
        catch (ContractError) { return null; }
    }

    public void SyncWater(WorkbenchController controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        if (syncedWaterVersion == controller.AnalysisWaterSyncVersion)
        {
            var current = TryBuildWater() is { } built
                ? controller.AnalysisWaterSelection with { Water = built }
                : controller.AnalysisWaterSelection;
            UpdateWaterDefaultNote(current);
            return;
        }
        syncingWater = true;
        try
        {
            var selection = controller.AnalysisWaterSelection;
            currentSalinityGPerKg = selection.Water.SalinityGPerKg;
            WaterInput.SelectedIndex = selection.IsIntermediateSalinity ? -1 : currentSalinityGPerKg > 0 ? 0 : 1;
            WaterInput.PlaceholderText = selection.IsIntermediateSalinity
                ? string.Create(CultureInfo.InvariantCulture, $"{currentSalinityGPerKg:0.#####} g/kg")
                : null;
            string tempText = controller.AnalysisUnreadableWaterTempText ?? Labels.WaterTemperatureNumber(selection.Water.TemperatureC);
            if (WaterTempInput.Text != tempText) WaterTempInput.Text = tempText;
            localWaterSelection = selection;
            syncedWaterVersion = controller.AnalysisWaterSyncVersion;
            UpdateWaterDefaultNote(selection);
        }
        finally { syncingWater = false; }
    }

    private void UpdateWaterDefaultNote(WaterSelection selection)
    {
        string tag = Labels.WaterBandNote(selection);
        WaterDefaultNote.Text = tag;
        WaterDefaultNote.IsVisible = tag.Length > 0;
        string full = Labels.WaterSource(selection);
        ToolTip.SetTip(WaterDefaultNote, full);
        Avalonia.Automation.AutomationProperties.SetName(WaterDefaultNote, full);
    }

    private string CurrentWaterHelpContext()
    {
        var selection = owner?.AnalysisWaterSelection ?? localWaterSelection;
        return TryBuildWater() is { } water
            ? Labels.WaterSource(selection with { Water = water })
            : Labels.WaterSource(selection);
    }

    public void ShowRunState(RunState state)
    {
        Running = state == RunState.Running;
        EvaluateButton.Content = Running ? "Cancel" : "Evaluate";
        ToolTip.SetTip(EvaluateButton, Running ? "Cancel the current evaluation" : "Evaluate the current foil at these conditions");
        EvaluateButton.Classes.Set("primary", !Running);
        EvaluateButton.Classes.Set("outline", Running);
        Avalonia.Automation.AutomationProperties.SetName(EvaluateButton, Running ? "Cancel evaluation" : "Evaluate");
    }

    /// <summary>
    /// Re, h/c and Fr_h move under More below 1100 px, and also wherever the band's own content (the longer
    /// "Unavailable — depth not set" cells) would run past the right edge (Ruling 101 Q4).
    /// </summary>
    public void SetAvailableWidth(double width)
    {
        availableWidth = width;
        bool compact = width > 0 && (width <= CompactWidth || !WideContentFits(width));
        WideDerived.IsVisible = !compact;
        MoreButton.IsVisible = compact;
        DerivedRe.IsVisible = DerivedDepth.IsVisible = DerivedFroude.IsVisible = !compact;
        foreach (Control help in inlineHelpButtons) help.IsVisible = !compact;
        // WideContentFits measured the row directly with an unbounded width; layout must measure it again at its real width.
        foreach (Control cell in new Control[] { DerivedQ, DerivedRe, DerivedDepth, DerivedFroude, DerivedSigma, WideDerived, BandRow }) cell.InvalidateMeasure();
    }

    private double availableWidth;

    private bool WideContentFits(double width)
    {
        WideDerived.IsVisible = true;
        DerivedRe.IsVisible = DerivedDepth.IsVisible = DerivedFroude.IsVisible = true;
        foreach (Control help in inlineHelpButtons) help.IsVisible = true;
        MoreButton.IsVisible = false;
        BandRow.Measure(Size.Infinity);
        double room = width - (BandRow.FindAncestorOfType<Border>() is { } border ? border.Padding.Left + border.Padding.Right : 0);
        return BandRow.DesiredSize.Width <= room;
    }

    /// <summary>An input changed: hand the live point to the controller (Ruling 140), then refresh the derived cells.</summary>
    private void Edited(bool waterKindEdited = false, bool waterTempEdited = false)
    {
        WaterRecord? water = TryBuildWater();
        var fallbackWater = waterKindEdited
            ? WaterTable.At(localWaterSelection.Water.TemperatureC, currentSalinityGPerKg)
            : localWaterSelection.Water;
        localWaterSelection = new WaterSelection(
            water ?? fallbackWater,
            waterKindEdited ? WaterFieldSource.Typed : localWaterSelection.SalinitySource,
            waterTempEdited ? WaterFieldSource.Typed : localWaterSelection.TemperatureSource);
        if (owner is { } controller)
        {
            OperatingPoint? op = null;
            try { op = BuildOperatingPoint(); }
            catch (ContractError) { }   // blank, malformed or refused: the controller reads it as changed
            controller.SetPendingConditions(op, water, waterKindEdited, waterTempEdited,
                water is null ? (WaterTempInput.Text ?? "") : null,
                currentSalinityGPerKg);
            UpdateWaterDefaultNote(controller.AnalysisWaterSelection);
        }
        else
        {
            UpdateWaterDefaultNote(localWaterSelection);
        }
        RefreshDerived();
    }

    public void RefreshDerived()
    {
        if (ReferenceChordMeters is not > 0) return;
        try
        {
            var derived = OperatingPoints.Derive(BuildOperatingPoint(), BuildWater(), ReferenceChordMeters.Value);
            Set(DerivedQ, "q", derived.Q, "Pa");
            Set(DerivedRe, "Re_ref", derived.ReRef, format: "0.###E+0");
            Set(DerivedDepth, "h/c", derived.DepthOverChord);
            Set(DerivedFroude, "Fr_h", derived.FroudeDepth);
            Set(DerivedSigma, "σ", derived.Sigma);
            MoreRe.Text = DerivedRe.Text;
            MoreDepth.Text = DerivedDepth.Text;
            MoreFroude.Text = DerivedFroude.Text;
            InputError.IsVisible = false;
            if (availableWidth > 0) SetAvailableWidth(availableWidth);   // the cells' text changed width
        }
        catch (ContractError error)
        {
            InputError.Text = Labels.InputErrorMessage(error.Code);
            InputError.IsVisible = true;
            if (availableWidth > 0) SetAvailableWidth(availableWidth);
        }
    }

    internal void Activate()
    {
        if (Running) { CancelRequested?.Invoke(); return; }
        try
        {
            var op = BuildOperatingPoint();
            var water = BuildWater();
            InputError.IsVisible = false;
            EvaluateRequested?.Invoke(op, water);
        }
        catch (ContractError error)
        {
            InputError.Text = Labels.InputErrorMessage(error.Code);
            InputError.IsVisible = true;
            if (availableWidth > 0) SetAvailableWidth(availableWidth);
        }
    }

    private static double Parse(string? text, string code) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
            ? value : throw new ContractError(code, "the input is not a finite number");

    private static void Set(TextBlock cell, string name, DerivedValue value, string unit = "", string format = "0.###") =>
        cell.Text = name + " " + (value.Value is double number
            ? number.ToString(format, CultureInfo.InvariantCulture) + (unit.Length > 0 ? " " + unit : "")
            : value.Reason == DerivedReason.DepthNotSet ? "Unavailable — depth not set" : "Undefined — speed ≤ 0");
}

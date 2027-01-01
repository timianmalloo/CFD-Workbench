using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// FR-005 (WCAG 1.4.11): a text field's boundary is at least 3:1 against the fill it encloses and the surfaces it sits on, in
/// both themes, computed from the tokens the styled <see cref="TextBox"/> resolves. Registered from <c>--wave11-ai</c>.
/// </summary>
public static class TextFieldContrastTests
{
    private const double Minimum = 3.0;

    public static void Run()
    {
        DesktopChecks.Check("TokenCheck_TextBoxBoundary_AtLeast3To1_LightAndDark", Boundary);
    }

    private static void Boundary()
    {
        var failures = new List<string>();
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var field = new TextBox { Text = "12.5" };
            var window = new Window { Content = field, Width = 300, Height = 120, RequestedThemeVariant = theme };
            try
            {
                window.Show();
                for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
                Color border = Solid(field.BorderBrush, $"{theme} TextBox.BorderBrush");
                if (window.TryFindResource("LineBrush", theme, out var line) && line is ISolidColorBrush lineBrush && lineBrush.Color == border)
                    failures.Add($"{theme}: the TextBox border is LineBrush again");
                foreach (string key in new[] { "SurfaceBrush", "CanvasBrush" })
                {
                    if (!window.TryFindResource(key, theme, out var value)) throw new Exception($"{theme}: {key} is not defined");
                    double ratio = Contrast(border, Solid(value as IBrush, key));
                    Console.WriteLine($"INFO TextBoxBoundary {theme} border {border} vs {key} {ratio:F2}:1");
                    if (!(ratio >= Minimum)) failures.Add($"{theme}: border {border} vs {key} is {ratio:F2}:1, under {Minimum}:1");
                }
            }
            finally { window.Close(); }
        }
        if (failures.Count > 0) throw new Exception(string.Join("; ", failures));
    }

    private static Color Solid(IBrush? brush, string what) =>
        brush is ISolidColorBrush solid ? solid.Color : throw new Exception($"{what} is not a solid colour brush: {brush}");

    // WCAG 2.2 relative luminance and contrast ratio.
    internal static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            double s = v / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }
}

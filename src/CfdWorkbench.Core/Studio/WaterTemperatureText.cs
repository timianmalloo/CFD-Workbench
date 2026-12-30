using System.Globalization;
using CfdWorkbench.Core.Notebook;

namespace CfdWorkbench.Core.Studio;

/// <summary>The same water temperature for the Studio documents ("22 C") and the person reading them ("22 °C").</summary>
public static class WaterTemperatureText
{
    // The brief and setup both reparse their serialized text. Their decimal grammar does not accept exponents.
    internal static string ForDocument(FoilReqQty temperature)
    {
        ArgumentNullException.ThrowIfNull(temperature);
        if (!temperature.TryToCelsius(out double value)) return temperature.Format();
        string text = value.ToString("R", CultureInfo.InvariantCulture);
        int exponent = text.IndexOf("E-", StringComparison.Ordinal);
        if (exponent >= 0)
        {
            int places = int.Parse(text.AsSpan(exponent + 2), CultureInfo.InvariantCulture);
            string digits = text[..exponent].TrimStart('-').Replace(".", "", StringComparison.Ordinal);
            text = (value < 0 ? "-0." : "0.") + new string('0', places - 1) + digits;
        }
        return text + " C";
    }

    public static string Of(FoilReqQty temperature)
    {
        string text = ForDocument(temperature);
        return temperature.Unit == "C" ? text[..^1] + "°C" : text;
    }
}

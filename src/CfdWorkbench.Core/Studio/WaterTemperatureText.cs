using CfdWorkbench.Core.Notebook;

namespace CfdWorkbench.Core.Studio;

/// <summary>A temperature as people read it, "22 °C". <see cref="FoilReqQty.Format"/> gives the documents' grammar, "22 C", and both parsers read either.</summary>
public static class WaterTemperatureText
{
    public static string Of(FoilReqQty temperature)
    {
        ArgumentNullException.ThrowIfNull(temperature);
        string text = temperature.Format();
        return temperature.Unit == "C" ? text[..^1] + "°C" : text;
    }
}

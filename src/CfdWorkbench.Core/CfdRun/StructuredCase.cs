using System.Globalization;
using System.Text.RegularExpressions;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// The structured 3D wing case (FR-057, Ruling 327 D2): the emitter writes <see cref="DictPath"/> (the first-cell height and the
/// domain), the pipeline stages the accepted .foil at <see cref="FoilPath"/>, and the substrate's mesh step builds
/// <see cref="StructuredWingMesh"/> from the two and writes constant/polyMesh before checkMesh. The solve is parallel: the
/// emitter writes <see cref="DecomposeParDictPath"/> with <see cref="Ranks"/> subdomains.
/// </summary>
public static class StructuredCase
{
    public const string DictPath = "system/structuredMeshDict";
    public const string FoilPath = "constant/cfdw/wing.foil";
    public const string DecomposeParDictPath = "system/decomposeParDict";

    /// <summary>
    /// MPI ranks of the solve. simplify: a fixed count (5.6 M cells, about 350 k a rank) on the 20-core development machine;
    /// upgrade when a machine with fewer than 16 cores runs the case (derive it from the core count then).
    /// </summary>
    public const int Ranks = 16;

    /// <summary>
    /// The parallel solve's cap (the 30-minute default is a 2D figure). A circuit breaker, not an estimate: the first live
    /// run's measured time per iteration (docs/proof/fr057-structured-wing) is the figure to hold it against.
    /// </summary>
    public static readonly TimeSpan SolveTimeout = TimeSpan.FromHours(8);

    private static readonly Regex Entry = new(@"^\s*(\w+)\s+([-+0-9.eE]+);\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    public static string BuildDict(TypedCaseModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var dom = model.EffectiveDomain;
        return Header("structuredMeshDict") +
            $"firstLayerHeight {F(model.EffectiveMesh.FirstLayerHeightMeters)};\n" +
            $"upstreamChords   {F(dom.UpstreamChords)};\n" +
            $"downstreamChords {F(dom.DownstreamChords)};\n" +
            $"lateralHalfSpans {F(dom.LateralHalfSpans)};\n" +
            $"verticalChords   {F(dom.VerticalChords)};\n";
    }

    /// <summary>Reads <see cref="BuildDict"/>'s output back: the first-cell height and the domain (CFD-MESH-DICT when a value is missing).</summary>
    public static (double FirstLayerHeightMeters, DomainExtents Domain) ParseDict(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var values = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (Match m in Entry.Matches(text))
            if (double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v))
                values[m.Groups[1].Value] = v;
        double Get(string key) => values.TryGetValue(key, out double v) && v > 0
            ? v
            : throw new ContractError("CFD-MESH-DICT", $"{DictPath} has no positive '{key}'.");
        return (Get("firstLayerHeight"),
            new DomainExtents(Get("upstreamChords"), Get("downstreamChords"), Get("lateralHalfSpans"), Get("verticalChords")));
    }

    public static string BuildDecomposeParDict() =>
        Header("decomposeParDict") + $"numberOfSubdomains {Ranks.ToString(CultureInfo.InvariantCulture)};\n\nmethod          scotch;\n";

    private static string Header(string obj) =>
        $"FoamFile\n{{\n    version     2.0;\n    format      ascii;\n    class       dictionary;\n    object      {obj};\n}}\n\n";

    private static string F(double value) => value.ToString("G17", CultureInfo.InvariantCulture);
}

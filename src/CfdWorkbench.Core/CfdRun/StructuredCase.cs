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
    /// MPI ranks of the solve: part of the case (decomposeParDict, 5.6 M cells at about 350 k a rank), so a computer with fewer
    /// cores is refused (<see cref="CoreRefusal"/>), not given fewer ranks.
    /// </summary>
    public const int Ranks = 16;

    /// <summary>What a run says when the distro's core count could not be read and the run goes on unchecked (COPY-1144).</summary>
    public const string CoreCountUnreadNote = "This computer's processor count could not be read, so the wing solve starts without checking that it has 16 cores.";   // COPY-1144

    /// <summary>
    /// Why a distro with <paramref name="cores"/> processor cores cannot solve this case, in plain words (COPY-1140), or null when
    /// it has enough. A count that could not be read (null) is not a refusal: the solver then decides, as before.
    /// </summary>
    public static string? CoreRefusal(int? cores) =>
        cores is { } n && n < Ranks
            ? string.Create(CultureInfo.InvariantCulture,
                $"The wing solve needs {Ranks} processor cores and this computer's solver has {n}. Nothing was meshed. Give the solver more processors, or run on a computer with {Ranks} cores.")   // COPY-1140
            : null;

    /// <summary>
    /// The parallel solve's cap (the 30-minute default is a 2D figure). A circuit breaker, not an estimate: at 11.6 M cells
    /// an iteration took 10.3 s, so the study's 4000-iteration limit is 11.5 h, more when the laptop goes into standby. The
    /// 8 h this was cut that mesh's run off 20 s after it met its stop rule (FR-074).
    /// </summary>
    public static readonly TimeSpan SolveTimeout = TimeSpan.FromHours(24);

    private static readonly Regex Entry = new(@"^\s*(\w+)\s+([-+0-9.eE]+);\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    public static string BuildDict(TypedCaseModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var dom = model.EffectiveDomain;
        var study = model.EffectiveMesh.Study;
        return Header("structuredMeshDict") +
            $"firstLayerHeight {F(model.EffectiveMesh.FirstLayerHeightMeters)};\n" +
            $"upstreamChords   {F(dom.UpstreamChords)};\n" +
            $"downstreamChords {F(dom.DownstreamChords)};\n" +
            $"lateralHalfSpans {F(dom.LateralHalfSpans)};\n" +
            $"verticalChords   {F(dom.VerticalChords)};\n" +
            (study?.FarFieldCells is { } far ? $"farFieldCells    {F(far)};\n" : "") +
            (study?.CoreCells is { } core ? $"coreCells        {F(core)};\n" : "") +
            (study?.TipStationSpacingMeters is { } tip ? $"tipStationSpacing {F(tip)};\n" : "") +
            (study?.BeyondTipLayerAspect is { } aspect ? $"beyondTipLayerAspect {F(aspect)};\n" : "") +
            (study?.BeyondTipMaxSpacingMeters is { } step ? $"beyondTipMaxSpacing {F(step)};\n" : "") +
            (study?.Refinement is { } refine ? $"refinement       {F(refine)};\n" : "");
    }

    /// <summary>Reads <see cref="BuildDict"/>'s output back: the first-cell height, the domain (CFD-MESH-DICT when a value is missing) and the mesher's options, a study value over its default.</summary>
    public static (double FirstLayerHeightMeters, DomainExtents Domain, StructuredWingMesh.Options Options) ParseDict(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var values = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (Match m in Entry.Matches(text))
            if (double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v))
                values[m.Groups[1].Value] = v;
        double Get(string key) => values.TryGetValue(key, out double v) && v > 0
            ? v
            : throw new ContractError("CFD-MESH-DICT", $"{DictPath} has no positive '{key}'.");
        var o = values.ContainsKey("refinement") ? new StructuredWingMesh.Options().Refined(Get("refinement")) : new StructuredWingMesh.Options();
        double Or(string key, double fallback) => values.ContainsKey(key) ? Get(key) : fallback;
        return (Get("firstLayerHeight"),
            new DomainExtents(Get("upstreamChords"), Get("downstreamChords"), Get("lateralHalfSpans"), Get("verticalChords")),
            o with
            {
                FarFieldCells = (int)Or("farFieldCells", o.FarFieldCells),
                CoreCells = (int)Or("coreCells", o.CoreCells),
                TipStationSpacingMeters = Or("tipStationSpacing", o.TipStationSpacingMeters),
                BeyondTipLayerAspect = Or("beyondTipLayerAspect", o.BeyondTipLayerAspect),
                BeyondTipMaxSpacingMeters = Or("beyondTipMaxSpacing", o.BeyondTipMaxSpacingMeters)
            });
    }

    public static string BuildDecomposeParDict() =>
        Header("decomposeParDict") + $"numberOfSubdomains {Ranks.ToString(CultureInfo.InvariantCulture)};\n\nmethod          scotch;\n";

    private static string Header(string obj) =>
        $"FoamFile\n{{\n    version     2.0;\n    format      ascii;\n    class       dictionary;\n    object      {obj};\n}}\n\n";

    private static string F(double value) => value.ToString("G17", CultureInfo.InvariantCulture);
}

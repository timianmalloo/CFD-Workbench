namespace CfdWorkbench.Core.CfdRun;

/// <summary>What a run record says about a 2D-section case (Ruling 317): the station, its chord and depth, the .dat it came from.</summary>
public sealed record CfdSectionSummary(string Station, double Eta, double ChordMeters, double DepthMeters, double TwistDegrees, string DatBlake3);

/// <summary>The 2D-section valid case (Ruling 317, Ruling 315 fallback d). Red stub.</summary>
public sealed record SectionCase(string Station, double Eta, double ChordMeters, double TwistDegrees, double DepthMeters,
    IReadOnlyList<ProfilePoint> Upper, IReadOnlyList<ProfilePoint> Lower, string DatBlake3)
{
    public const string DatPath = "constant/section.dat";
    public const string Label = "2D section case";
    public const double DepthChords = 0.1;

    public CfdSectionSummary Summary => new(Station, Eta, ChordMeters, DepthMeters, TwistDegrees, DatBlake3);

    public double PerimeterMeters => throw new NotImplementedException("section perimeter not built");

    public static SectionCase FromDat(DatExportResult dat, string station, double eta, double twistDegrees) =>
        throw new NotImplementedException("section case not built");

    public static byte[] BuildRibbonStl(SectionCase section) => throw new NotImplementedException("section surface not built");

    public static string BuildBlockMeshDict(TypedCaseModel model) => throw new NotImplementedException("C-grid not built");

    public static int NormalCells(double length, double firstCell, double maxRatio) => throw new NotImplementedException("normal cells not built");

    public static double GradingRatio(double length, double firstCell, int cells) => throw new NotImplementedException("grading not built");
}

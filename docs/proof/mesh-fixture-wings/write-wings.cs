#:project ../../../src/CfdWorkbench.Analysis/CfdWorkbench.Analysis.csproj
#:property PublishAot=false
// The eight outlines as wings of the human's brief: one recipe wing for each planform outline, sized by the words of
// tests/fixtures/wing-brief/human-prompt-2026-12-30.txt. The surf recipes come first, as the Studio offers them; an outline that surf does not
// offer comes from the first other discipline that has it, with the same brief.
// dotnet run -c Release docs/proof/mesh-fixture-wings/write-wings.cs -- <prompt.txt> <folder>
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;

string text = File.ReadAllText(args[0]).ReplaceLineEndings(" ");
var read = WingRequestReader.Read(text);
double? Middle(WingLimitKind kind) => read.Limits.Where(l => l.Kind == kind).Select(l => (double?)l.Value).Average();
double area = (Middle(WingLimitKind.Area) ?? 800) / 1e4;
double span = Math.Min((Middle(WingLimitKind.Span) ?? 901) / 1000 - 0.001, Middle(WingLimitKind.AspectRatio) is { } ar ? Math.Sqrt(area * ar) : 2);
var stated = StudioBriefExtractor.ReadTemperature(text) ?? throw new InvalidOperationException("the prompt states no water temperature");
var water = StudioSolvePlan.TryWater("ittc_seawater", stated);
double celsius = water!.TemperatureC;
Directory.CreateDirectory(args[1]);
var seen = new HashSet<PlanformOutline>();
foreach (string discipline in new[] { "surf", "wingfoil-freeride", "downwind", "wingfoil-race", "pump" })
{
    var brief = WingBriefCompiler.Compile(new WingBriefRequest(discipline, null, 90, 8, [.. WingRequestSpeeds.Of(read).Select(s => s.SpeedKn)], 0.45, span, area,
        Taper: Middle(WingLimitKind.TipChordRatio) / 100 - 0.001, Water: water)
    {
        StatedLimits = read.Limits, StatedRounding = read.Rounding, StatedSpeedRangeKn = read.SpeedRange,
        StatedSpeedsKn = [.. read.Speeds.Where(s => s.Stated).Select(s => s.SpeedKn)]
    });
    foreach (var wing in new OfflineWingStrategist().Strategize(brief, candidateCount: 4).Candidates.Where(w => seen.Add(w.PlanformOutline)))
    {
        byte[] foil = Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks));
        File.WriteAllBytes(Path.Combine(args[1], wing.PlanformOutline + ".foil"), foil);
        using var session = new AuthoringSession();
        session.Open(foil, Guid.NewGuid().ToString("D"), true);
        double[] cells = [.. new[] { 10.0, 15, 20 }.Select(kn => CfdCaseModels.WingRun(session, OperatingPoints.Custom(kn * DisciplinePresets.KnotsToMps, 3, 0.5),
            WaterTable.At(celsius, OperatingPoints.SaltSalinityGPerKg)).EffectiveMesh.FirstLayerHeightMeters * 1e6)];
        string dsl = System.Text.Encoding.UTF8.GetString(foil);
        Console.WriteLine(FormattableString.Invariant($"{wing.PlanformOutline} ({discipline}, {wing.ArchFamily}): span {wing.SpanMeters * 1000:0.0} root {wing.RootChordMeters * 1000:0.0} tip {wing.TipChordMeters * 1000:0.0} mm; {string.Join(" ", dsl.Split('\n').Where(l => l.TrimStart().StartsWith("corners", StringComparison.Ordinal) || l.TrimStart().StartsWith("tip ", StringComparison.Ordinal)).Select(l => l.Trim()))}; first cell at 10, 15, 20 kn {string.Join(", ", cells)} um; sharp tip {wing.TipStaysSharp}"));
    }
}
if (seen.Count != Enum.GetValues<PlanformOutline>().Length) throw new InvalidOperationException($"{seen.Count} outlines of {Enum.GetValues<PlanformOutline>().Length}");

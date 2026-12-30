#:project ../../../src/CfdWorkbench.Analysis/CfdWorkbench.Analysis.csproj
#:property PublishAot=false
// The panel-count table of README.md: the suction of each real-compute row at 200, 400 and 800 panels, at the governing
// station and trimmed angle that the goal seeker reports. No model call.
// Run from the repo root: dotnet run -c Release docs/proof/wing-council-benchmark/panel-counts.cs
using System.Globalization;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core.WingDesign;

const int Evaluations = 8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var strategist = new OfflineWingStrategist(new CatalogEnvelopeEvaluator());
Console.WriteLine("| Brief | Wing | Speed (kn) | Station | Sigma | Suction, 200 | Suction, 400 | Suction, 800 | 400 less 200 (%) | 800 less 400 (%) | Sigma / suction at 200 |");
Console.WriteLine("|---|---|---|---|---|---|---|---|---|---|---|");
foreach (var b in WingCouncilBenchmarkRunner.Corpus)
{
    var brief = WingBriefCompiler.Compile(b.Request);
    var strategy = strategist.Strategize(brief, 3, 3, WingCouncilBenchmarkRunner.Seed);
    var report = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, strategy, Evaluations, 300, WingCouncilBenchmarkRunner.Seed));
    foreach (var wing in report.Candidates.Where(c => c.Feasible))
    {
        byte[] foil = WingReportModels.VerifyAndDecodeFoilDsl(wing.FoilDslBase64Chunks, wing.SourceBlake3, wing.SurfaceHash).Bytes;
        foreach (var s in wing.SpeedCavitation!)
        {
            if (s.Station is null || s.Sigma is null)
            {
                Console.WriteLine($"| {b.BriefId} | {wing.CandidateSlug} | {s.SpeedKn} | not recorded: {s.Reason} | | | | | | | |");
                continue;
            }
            double eta = double.Parse(s.Station["eta ".Length..]);
            double[] suction = [.. new[] { 200, 400, 800 }.Select(n => -PanelMethod.Solve(PanelMethod.SampleSection(foil, eta, n), s.AlphaEffDeg).CpMin)];
            Console.WriteLine($"| {b.BriefId} | {wing.CandidateSlug} | {s.SpeedKn} | {s.Station} | {s.Sigma:0.000} | {suction[0]:0.0000} | {suction[1]:0.0000} | " +
                $"{suction[2]:0.0000} | {100 * (suction[1] / suction[0] - 1):0.00} | {100 * (suction[2] / suction[1] - 1):0.00} | {s.Sigma / suction[0]:0.000} |");
        }
    }
}

#:project ../../../src/CfdWorkbench.Analysis/CfdWorkbench.Analysis.csproj
#:property PublishAot=false
// The real-compute table of README.md: briefs B1 to B5 through the production goal seeker and the production receipts.
// No model call. Run from the repo root: dotnet run -c Release docs/proof/wing-council-benchmark/real-compute.cs
using System.Globalization;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core.WingDesign;

const int Evaluations = 8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var strategist = new OfflineWingStrategist(new CatalogEnvelopeEvaluator());
Console.WriteLine("| Brief | Wing | Speed (kn) | Trimmed angle (deg) | Station | Margin | Envelope at top speed | Local rules |");
Console.WriteLine("|---|---|---|---|---|---|---|---|");
foreach (var b in WingCouncilBenchmarkRunner.Corpus)
{
    var brief = WingBriefCompiler.Compile(b.Request);
    var strategy = strategist.Strategize(brief, 3, 3, WingCouncilBenchmarkRunner.Seed);
    var report = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, strategy, Evaluations, 300, WingCouncilBenchmarkRunner.Seed));
    var feasible = report.Candidates.Where(c => c.Feasible).ToArray();
    var rows = feasible.Select(c => CouncilComputeBarrier.Receipts(BlindCandidateId.Alpha, 1, c,
        strategy.Candidates.Single(r => r.CandidateSlug == c.CandidateSlug), brief)).ToArray();
    var blocking = rows.Select(r => r.Where(x => CouncilComputeBarrier.Blocks(x.Dimension, x.Comparator, x.Crossed) ||
        CouncilComputeBarrier.LacksCavitationValue(x.Metric, x.Value)).ToArray()).ToArray();
    var eligible = Enumerable.Range(0, feasible.Length).Where(i => blocking[i].Length == 0).ToArray();
    // The order the council applies to its eligible pool.
    var order = CouncilComputeBarrier.ParetoOrder(eligible.Select(i => (feasible[i], feasible[i].CandidateSlug)).ToArray());
    int pick = order.Count > 0 ? eligible[order[0]] : -1;
    if (feasible.Length == 0)
        Console.WriteLine($"| {b.BriefId} | no feasible wing ({string.Join("; ", report.Candidates.Select(c => c.RefusalCode).Distinct())}) | – | – | – | – | – | no pick |");
    for (int i = 0; i < feasible.Length; i++)
    {
        double envelope = rows[i].Single(r => r.Metric.StartsWith("cavitation-envelope", StringComparison.Ordinal) && r.Point == "vmax").Value!.Value;
        string verdict = i == pick ? "pick" : blocking[i].Length == 0 ? "eligible"
            : "ruled out: " + string.Join(", ", blocking[i].Select(r => $"{r.Metric}.{r.Point}"));
        foreach (var s in feasible[i].SpeedCavitation!)
            Console.WriteLine($"| {b.BriefId} | {feasible[i].CandidateSlug} | {s.SpeedKn} | {s.AlphaEffDeg:0.00} | {s.Station} | " +
                (s.Margin is { } m ? $"{m:0.000} (sigma {s.Sigma:0.000}, suction {s.Suction:0.000})" : $"not recorded: {s.Reason}") + $" | {envelope:0.000} | {verdict} |");
    }
    Console.Error.WriteLine($"{b.BriefId}: {report.EvaluationsRun} evaluations, {report.WallMs / 1000:0.0} s, {(pick < 0 ? "no pick" : "pick " + feasible[pick].CandidateSlug)}");
}

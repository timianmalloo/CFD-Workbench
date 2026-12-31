// OP r2b commit 1: the 1g tip deflection of one wing as the optimizer's screen reads it and as the goal seeker reads it.
// Built and run by stated_limit.py against the source of a pinned commit. Argument: <repository root>. One JSON line per fact.
using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Optimization;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;

string root = args[0];
var method = new ProductWingMethod();

void Write(object fact) => Console.WriteLine(JsonSerializer.Serialize(fact));

// The goal seeker sizes the wings it makes, so the shared wing is one of its candidates. The brief is that of WingGoalSeekerTests.
var brief = WingBriefCompiler.Compile(new WingBriefRequest(
    Discipline: "downwind", LoadN: 1050.0, MassKg: null, KitKg: null, SpeedsKn: [9.5, 14.0, 19.5], DepthM: 0.45, MaxSpanM: 1.10,
    TargetAreaM2: 0.106, FuselageMm: 640.0, TeFloorMm: 0.50));
var strategy = new OfflineWingStrategist().Strategize(brief, 2);
foreach (string laminate in StiffnessLaminates.All.Select(l => l.Id))
{
    var report = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, strategy, 2, 300, 42, true, 1000.0, laminate));
    foreach (var candidate in report.Candidates.Where(c => c.MaxDeflectionPercentSpan is not null))
    {
        byte[] wing = OptimizationRecords.DecodeChunks([.. candidate.FoilDslBase64Chunks]);
        var atSeekerLoad = Optimizer(wing, brief.LoadN);
        var atDefaultLoad = Optimizer(wing, null);
        Write(new
        {
            fact = "one wing",
            wing = candidate.CandidateSlug,
            seekerLaminate = laminate,
            seekerLoadN = brief.LoadN,
            seekerPercent = candidate.MaxDeflectionPercentSpan,
            optimizerSameLoadPercent = atSeekerLoad.Percent,
            optimizerDefaultLoadN = atDefaultLoad.LoadN,
            optimizerDefaultLoadPercent = atDefaultLoad.Percent
        });
    }
}

// Which controls move the deflection: every control of one channel moved together by the largest step its default bounds admit.
byte[] start = FoilSource.MaterializeIds(FoilSource.Parse(File.ReadAllBytes(Path.Combine(root, "src/CfdWorkbench.Desktop/Assets/example.foil"))));
double own = Optimizer(start, null).Percent;
foreach (string channel in OptimizationRecords.EditableChannels)
{
    var edits = OptimizationValidator.BuildDefaultVariables(start).Where(v => v.Channel == channel)
        .Select(v => (v.Channel, v.VertexId, v.UpperBound)).ToList();
    double? percent = edits.Count == 0 ? null : Optimizer(FoilSource.PatchControlValues(start, edits), null).Percent;
    Write(new { fact = "channel at its upper bound", channel, controls = edits.Count, percent, startPercent = own });
}

// The value the engine's own screen reads: its Size hook is the one place it sizes, and the hook here only listens.
(double Percent, double LoadN) Optimizer(byte[] wing, double? loadN)
{
    using var session = new AuthoringSession();
    session.Open(wing, Guid.NewGuid().ToString("D"), false);
    var (defaults, goal, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
    OptimizationOperatingPoint[] points = [.. defaults.Select(p => p with { RequiredLoadN = loadN ?? p.RequiredLoadN })];
    var preview = OptimizationValidator.BuildPreview(session, method, new OptimizationDraftRequest("deflections", SweepRecords.TierEstimator, water,
        points, OptimizationValidator.BuildDefaultObjectives(points), OptimizationValidator.BuildDefaultConstraints(),
        OptimizationValidator.BuildDefaultVariables(session.Snapshot().Source), "nominal", 2, 60, 42, goal));
    var definition = preview.Definition ?? throw new InvalidOperationException($"{preview.RefusalCode}: {preview.RefusalMessage}");
    double? percent = null;
    double sizedLoad = 0;
    var engine = new OptimizationEngine(method)
    {
        Size = (source, spec) =>
        {
            var sized = StiffnessSizingEngine.Evaluate(source, spec);
            percent = sized.OneG.TipDeflectionPercentSemispan;
            sizedLoad = spec.TotalLoadNewtons;
            return sized;
        }
    };
    engine.EvaluateVector(0, session.Snapshot().Source, definition, [.. definition.Variables.Select(v => v.BaselineValue)], null, null, null);
    return (percent ?? throw new InvalidOperationException("the screen did not size the wing"), sizedLoad);
}

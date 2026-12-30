// OP r2a step 1: what a default optimizer run returns, sized as the FR-204 stiffness gate sizes. Built and run by measure.py,
// once against the product's source and once against a copy whose gate also triggers on the leading and trailing edges.
// Arguments: <repository root> <evaluation budget>... . Writes one JSON line for each run.
using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Optimization;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;

string root = args[0];
var method = new ProductWingMethod();
int[] budgets = args.Skip(1).Select(int.Parse).ToArray();

byte[] FromFile(string relative) => File.ReadAllBytes(Path.Combine(root, relative));
byte[] Naca0012Wing()
{
    // The wing of OptimizationEngineTests: span 0.9 m, area 0.10 m2, taper 0.6.
    SoftTargetScalar T(double value) => new(value, 1, "Stated", "measurement");
    var targets = new SoftTargetSet(T(0.9), null, T(0.10), null, new SoftTargetTaper(0.6, "Stated", "measurement"), "custom");
    var recipe = RecipeSeeder.Solve(new RecipeSolveInput(targets, 0.9, 0.14, RootThicknessRatio: 0.12)).Recipe;
    return FoilSource.MaterializeIds(FoilSource.Parse(RecipeSeeder.EmitFoilDsl(recipe, Catalog.Load().Single(c => c.Id == "naca-0012"), "NACA 0012 wing")));
}

(string Name, byte[] Source, bool InsertIds)[] fixtures =
[
    ("example.foil", FromFile("src/CfdWorkbench.Desktop/Assets/example.foil"), true),
    ("new-default", FoilSource.NewDefault(), false),
    ("foil-basic.foil", FromFile("docs/examples/foildsl/foil-basic.foil"), true),
    ("naca-0012-seeded", Naca0012Wing(), false),
    ("fr077-tapered.foil", FromFile("docs/proof/fr077-speed-range/tapered.foil"), true),
];

foreach (var fixture in fixtures)
    foreach (string tier in new[] { SweepRecords.TierEstimator, SweepRecords.TierVlmStrip })
        foreach (int budget in budgets)
        {
            try
            {
                Console.WriteLine(JsonSerializer.Serialize(Measure(fixture.Name, fixture.Source, fixture.InsertIds, tier, budget)));
            }
            catch (ContractError ex)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { fixture = fixture.Name, tier, budget, refused = ex.Code }));
            }
        }

object Measure(string name, byte[] bytes, bool insertIds, string tier, int budget)
{
    using var session = new AuthoringSession();
    session.Open(bytes, Guid.NewGuid().ToString("D"), insertIds);
    // The defaults of the Desktop (VLM + strip) and of the CLI (Estimator): 12 evaluations, seed 42, the default points, variables
    // and constraints. The wall budget is raised so that the clock never ends a run and the table reproduces.
    var (points, goal, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
    var request = new OptimizationDraftRequest("measure", tier, water, points, OptimizationValidator.BuildDefaultObjectives(points),
        OptimizationValidator.BuildDefaultConstraints(), OptimizationValidator.BuildDefaultVariables(session.Snapshot().Source),
        "nominal", budget, 3600.0, 42, goal);
    var preview = OptimizationValidator.BuildPreview(session, method, request);
    if (preview.Definition is not { } definition) return new { fixture = name, tier, budget, refused = preview.RefusalCode };
    byte[] baseline = session.Snapshot().Source;

    (double? Percent, string? Refusal) Deflection(byte[] source)
    {
        var spec = new StiffnessSpecInput(StiffnessConstructions.MonolithicSpar, "ud-sm-carbon-135", 0.0,
            definition.OperatingPoints.Max(p => p.RequiredLoadN));
        try { return (StiffnessSizingEngine.Evaluate(source, spec).OneG.TipDeflectionPercentSemispan, null); }
        catch (ContractError ex) { return (null, ex.Code); }
    }

    var result = new OptimizationEngine(method).Run(baseline, definition);
    var evaluations = result.Evaluations.Select(e =>
    {
        (double? Percent, string? Refusal) sized;
        try
        {
            byte[] patched = FoilSource.PatchControlValues(baseline, definition.Variables.Select((v, i) => (v, i))
                .Where(p => !p.v.Frozen).Select(p => (p.v.Channel, p.v.VertexId, e.Vector[p.i])).ToList());
            sized = Deflection(patched);
        }
        catch (ContractError ex) { sized = (null, ex.Code); }
        return new { index = e.EvaluationIndex, feasible = e.Feasible, code = e.RefusalCode, deflection = sized.Percent, sizing = sized.Refusal };
    }).ToArray();
    var start = Deflection(baseline);
    return new
    {
        fixture = name,
        tier,
        budget,
        free = string.Join("+", definition.Variables.Where(v => !v.Frozen).GroupBy(v => v.Channel).Select(g => $"{g.Count()} {g.Key}")),
        termination = result.TerminationReason,
        wallS = Math.Round(result.WallMs / 1000.0, 1),
        startCode = result.Evaluations[0].RefusalCode,
        startDeflection = start.Percent,
        startSizing = start.Refusal,
        evaluations,
        candidates = result.Candidates.Select(c => new
        {
            index = c.EvaluationIndex,
            objective = c.ObjectiveScalar,
            deflection = Deflection(OptimizationRecords.DecodeChunks(c.FoilDslBase64Chunks)).Percent
        }).ToArray()
    };
}

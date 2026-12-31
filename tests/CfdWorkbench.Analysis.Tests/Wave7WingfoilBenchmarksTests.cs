using System.Text;
using System.Text.Json;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

internal static class Wave7WingfoilBenchmarksTests
{
    internal static void Run(string[] args)
    {
        if (args.Length != 0 && !(args is [var part] && part.StartsWith("--part=1/", StringComparison.Ordinal))) return;
        Check("Wave7_PolarAvailability", PolarAvailability);
        Check("Wave7_BriefPreferences", BriefPreferences);
        Check("Wave7_ByokFamilyAliases", FamilyAliases);
        Check("Wave7_TakeoffTipFloor", TakeoffTipFloor);
        Check("Wave7_Solus650", () => Benchmark("downwind", .065, .955, [10.5, 15.5, 23]));
        Check("Wave7_Maui680", () => Benchmark("wingfoil-freeride", .068, .85, [10.4, 15.5, 24]));
    }

    private static void FamilyAliases()
    {
        foreach (var preset in WingfoilOutlineCatalog.All)
        {
            Equal(true, ByokWingStrategist.TryParseFamily(JsonNamingPolicy.KebabCaseLower.ConvertName(preset.Outline.ToString()),
                out PlanformOutline outline));
            Equal(preset.Outline, outline);
            Equal(true, ByokWingStrategist.TryParseFamily(preset.Arch.ToString().ToUpperInvariant(), out ArchFamily arch));
            Equal(preset.Arch, arch);
        }
        Equal(false, ByokWingStrategist.TryParseFamily<PlanformOutline>("42", out _));
    }

    private static void PolarAvailability()
    {
        var sample = new PolarSample("section", "method", "1", 200_000, 4, "clean", 7, "water",
            .8, .01, 0, null, null, null, null, .99, true);
        var result = new PolarResult(sample, ["alpha outside the validated -6..+6 degrees"], false, 0, 0);
        foreach (double angle in new[] { -12.0, 7, 14.5 })
            Equal(null, (result with { Sample = sample with { AlphaDeg = angle } }).AvailabilityCode);
        foreach (double angle in new[] { -12.01, 14.51 })
            Equal("ANA-POLAR-ALPHA-OUTSIDE", (result with { Sample = sample with { AlphaDeg = angle }, OutsideBracketReasons = [] }).AvailabilityCode);
        Equal("ANA-POLAR-NOT-CONVERGED", (result with { Sample = sample with { Converged = false } }).AvailabilityCode);
        Equal("ANA-POLAR-NCRIT-OUTSIDE", (result with { OutsideBracketReasons = ["alpha outside", "Ncrit outside"] }).AvailabilityCode);
        Equal("ANA-POLAR-RE-OUTSIDE", (result with { OutsideBracketReasons = ["Re outside", "alpha outside"] }).AvailabilityCode);
    }

    private static void BriefPreferences()
    {
        foreach (string cue in new[] { "", "smaller is better", "compact", "as small as possible" })
        {
            var doc = StudioBriefExtractor.ExtractFromPlainText($"between 600 and 800 cm2, {cue} in 10 kts of wind").Document;
            Equal(cue.Length == 0 ? 700 : 670, doc.FindConstraint("target_area")?.Quantity?.Value);
            // A wind is no speed of the foil, and no goal is made from it.
            Equal(false, doc.Objectives.Any(o => o.Key is "takeoff_speed" or "top_speed" && o.Tag.Kind != "@defaulted"));
        }
        var range = StudioBriefExtractor.ExtractFromPlainText("12 knots of wind, foiling velocity range 11 to 23 kn").Document;
        // The ends of a range are no goals that somebody stated.
        Equal("@inferred 11|@inferred 23", string.Join("|", new[] { "takeoff_speed", "top_speed" }.Select(k => range.FindObjective(k)!).Select(o => $"{o.Tag.Kind} {o.Quantity!.Value}")));
        var takeoff = StudioBriefExtractor.ExtractFromPlainText("takeoff speed 11 kn in 10 knots of wind").Document;
        Equal(11, takeoff.FindObjective("takeoff_speed")?.Quantity?.Value);
        var wind = StudioBriefExtractor.ExtractFromPlainText("take off in 12 knots of wind").Document;
        Equal(false, wind.Objectives.Any(o => o.Key is "takeoff_speed" or "top_speed" && o.Tag.Kind != "@defaulted"));
    }

    private static void TakeoffTipFloor()
    {
        var strategist = new OfflineWingStrategist();
        foreach (string discipline in new[] { "downwind", "surf", "wingfoil-freeride", "pump", "wingfoil-race", "parawing" })
        {
            var brief = WingBriefCompiler.Compile(new WingBriefRequest(discipline, null, 90, 8, [8, 15.5, 24], .45, .85, .068, Taper: .02));
            var takeoff = brief.OperatingTargets[0];
            Equal(true, takeoff.EstimatedReTip < 52_000, "Fixture must exercise the takeoff floor");
            foreach (var c in strategist.Strategize(brief, candidateCount: 4).Candidates)
            {
                Equal(true, c.WashoutDeg is >= -.75 and <= -.30, c.CandidateSlug);
                Equal(true, c.TipChordMeters >= TipChord.MinimumMeters(c.RootChordMeters) &&
                    c.TipChordMeters * takeoff.SpeedMps / brief.Water.Nu >= 52_000, c.CandidateSlug);
            }
        }
    }

    private static void Benchmark(string discipline, double area, double span, double[] speeds)
    {
        var brief = WingBriefCompiler.Compile(new WingBriefRequest(discipline, null, 90, 8, speeds, .45, span, area));
        var envelopes = new CatalogEnvelopeEvaluator();
        var strategy = new OfflineWingStrategist(envelopes).Strategize(brief);
        var report = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, strategy, MaxEvalsPerArchetype: 6));
        Equal(true, report.FeasibleCount >= 1, string.Join(" | ", report.Candidates.Select(c => $"{c.CandidateSlug} {c.RefusalCode} {c.RefusalReason}")));
        var packet = new CouncilContextPacketBuilder(envelopes).Build(brief, strategy, report, 42, CouncilMode.StructuredOnly, CouncilStageTemplates.Versions, default);
        int bytes = Encoding.UTF8.GetByteCount(packet.CanonicalText);
        Console.WriteLine($"BENCHMARK {discipline} feasible={report.FeasibleCount} packetBytes={bytes}");
        using var json = JsonDocument.Parse(packet.CanonicalText);
        double scale = json.RootElement.GetProperty("sectionScale").GetDouble();
        Equal(.0001, scale);
        foreach (var row in json.RootElement.GetProperty("sections").EnumerateArray())
        {
            var envelope = envelopes.EvaluateById(row[0].GetString()!);
            Equal(true, Math.Abs(row[1].GetDouble() * scale - envelope.ThicknessRatio) <= scale / 2 + 1e-12, envelope.ProfileId);
        }
        var benchmarks = json.RootElement.GetProperty("wingfoilBenchmarks");
        Equal(9, benchmarks.GetProperty("outlineInventory").GetArrayLength());
        var prior = benchmarks.GetProperty("sizingPrior");
        Equal(WingfoilOutlineCatalog.ComputeBenchmarkSizingPrior(discipline, 90, 8, speeds[0], brief.AspectRatio).MatchedPresetId,
            prior.GetProperty("matchedPresetId").GetString());
    }
}

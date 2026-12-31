using System.Globalization;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>A recipe wing has the size that the words state, on the built wing (CN r4, the area).</summary>
internal static class WingRecipeSizeTests
{
    internal static void Run()
    {
        Check("WingRecipe_SizeIsThatOfTheBuiltWing", () =>
        {
            // Seven outlines, one planned area: each built wing holds it within 0.1 %.
            foreach (string discipline in new[] { "surf", "wingfoil-freeride", "downwind" })
                foreach (var wing in new OfflineWingStrategist().Strategize(Brief(discipline, "area 800 cm2, 12 to 18 kn"), candidateCount: 4).Candidates)
                {
                    double area = Built(wing).AreaSquareMeters * 1e4;
                    Equal(true, Math.Abs(area / 800 - 1) < 1e-3, $"{wing.CandidateSlug}: {area:0.##} cm²");
                    Equal(null, wing.GaveWay, wing.CandidateSlug);
                }
        });
        Check("WingRecipe_OnlyOneSizeHoldsAllRanges", () =>
        {
            foreach (var wing in new OfflineWingStrategist().Strategize(Brief("surf", "area 650 to 800 cm2, span under 950 mm, AR 10 to 12, tip chord under 20 % of the root chord, 12 to 18 kn"), candidateCount: 4).Candidates)
            {
                var size = Built(wing);
                Equal(true, size.AreaSquareMeters * 1e4 is >= 650 and <= 800 && size.SpanMeters < 0.95 && size.AspectRatio is >= 10 and <= 12 && size.TipChordMeters / size.RootChordMeters < 0.2, Line(wing));
            }
        });
        Check("WingRecipe_WhatGivesWayStandsInTheRecord", () =>
        {
            // Area at least 800 cm² under a span of 900 mm needs a root chord over 104 mm for the fullest outline.
            foreach (var wing in new OfflineWingStrategist().Strategize(Brief("surf", "area 800 to 900 cm2, root chord 90 to 95 mm, span under 900 mm, 12 to 18 kn"), candidateCount: 4).Candidates)
            {
                Equal("RootChord", string.Join(",", (wing.GaveWay ?? []).Select(w => w.Kind)), Line(wing));
                Equal(true, wing.GaveWay![0] is { Relation: WingLimitRelation.AtMost, Stated: 95 } way && Math.Abs(way.Actual - Built(wing).RootChordMeters * 1000) < 0.01, Line(wing));
            }
        });
        Check("WingRecipe_AScreenBeyondTheMethodInforms", ScreenBeyondTheMethod);
        Check("WingRecipe_ReferenceBriefsFromTextToResult", () =>
        {
            foreach (var (name, discipline, text) in new[]
            {
                ("Maui prompt", "surf", "90 kg rider, 8 kg kit, 22 °C sea water, 10 to 20 kn, span under 950 mm, root chord around 115 mm, AR above 8.5 but no more than 11, area 700 to 900 cm2, tip chord less than 20% of root chord, rounded tips"),
                ("brief 2", "wingfoil-freeride", "90 kg rider, 8 kg kit, 8 to 22 kn, root chord 115 to 130 mm, area 650 to 800 cm2, AR 10 to 12, span under 950 mm, rounded tips")
            })
            {
                var brief = Brief(discipline, text);
                var strategy = new OfflineWingStrategist().Strategize(brief);
                var report = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, strategy, 8, 300, 42) { OfferWithUnmetSpeed = true });
                foreach (var wing in report.Candidates)
                {
                    var plan = strategy.Candidates.Single(c => c.CandidateSlug == wing.CandidateSlug);
                    Console.WriteLine($"INFO {name}: {Line(plan)} | offered {wing.Feasible} | steady from {wing.LowestSteadySpeedKn} kn | notes {string.Join(", ", (wing.SpeedNotes ?? []).Select(n => FormattableString.Invariant($"{n.State} {n.SpeedKn} {n.NeededCl:0.00}/{n.GivenCl:0.00}")))} | drag {wing.WeightedDragN:0.0} N | {wing.RefusalReason}");
                }
                Equal(true, report.FeasibleCount > 0, name + " gets a wing");
                if (Environment.GetEnvironmentVariable("CFDW_RECIPE_REPORTS") is { Length: > 0 })
                    foreach (var wing in report.Candidates)
                    {
                        // The strips of each measured speed, by the evaluator of the drafts: how far each lies inside the lift method.
                        double[] at = [.. (wing.LowestSteadySpeedKn is { } low && wing.SpeedNotes?.Any(n => n.State == WingSpeedState.LowestSteady) == true ? new[] { low } : []), .. brief.OperatingTargets.Select(t => t.SpeedKn).Where(v => wing.SpeedNotes?.Any(n => n.State == WingSpeedState.NotMet && n.SpeedKn == v) != true)];
                        string own = System.Text.RegularExpressions.Regex.Replace(text, "[0-9]+ to [0-9]+ kn", string.Join(" kn, ", at.Select(v => v.ToString("0.#", CultureInfo.InvariantCulture))) + " kn");
                        var judged = new WingSourceEvaluator().Evaluate(new WingDraftSetup(Brief(discipline, own), WingRequestReader.Read(own)), System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks))), 8, default);
                        foreach (var p in judged.Points)
                            Console.WriteLine(FormattableString.Invariant($"INFO strips {name} {wing.CandidateSlug}: {p.SpeedKn} kn, alpha {p.AlphaDeg:0.00}, peak strip CL {p.Envelope?.PeakClLocal:0.000} at eta {p.Envelope?.PeakClEta:0.00}, {p.Envelope?.Outside} of {p.Envelope?.Judged} strips outside, most from zero lift {p.Envelope?.MostFromZeroLiftDeg:0.0} deg, drag {p.Drag} {p.DragNcrit2Newtons:0.0}/{p.DragNcrit4Newtons:0.0} N, cavitation margin {p.CavitationMargin:0.00}"));
                    }
                // What holds every stated size stands first, then what misses a wish, then what is outside a constraint.
                var offered = report.Candidates.Where(c => c.Feasible).ToArray();
                Equal(string.Join(",", offered.Select(c => c.Misses).Order()), string.Join(",", offered.Select(c => c.Misses)), name);
                Equal(0, report.Candidates[0].Misses, name + ": " + report.Candidates[0].CandidateSlug);
                if (name == "Maui prompt") Equal("surf-gull-carve", report.Candidates[0].CandidateSlug);
                // The stored report has the new member only when a stated speed is not met or a measured one has no drag.
                string json = System.Text.Json.JsonSerializer.Serialize(report, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web) { WriteIndented = true, NewLine = "\n" });
                Equal(report.Candidates.Any(c => (c.SpeedNotes ?? []).Any()), json.Contains("speedNotes", StringComparison.Ordinal), name);
                Equal(json.Contains("speedNotes", StringComparison.Ordinal) ? 2 : 1, report.SchemaVersion, name);
                if (Environment.GetEnvironmentVariable("CFDW_RECIPE_REPORTS") is { Length: > 0 } folder)
                    File.WriteAllText(Path.Combine(folder, name.Replace(' ', '-') + ".json"), json);
                Equal(false, json.Contains("gaveWay", StringComparison.OrdinalIgnoreCase) || json.Contains("lowestSteady", StringComparison.OrdinalIgnoreCase), name);
            }
        });
    }

    /// <summary>Ruling 428 D1: the wing of the second brief is offered with its row, and the same margin at a stated speed bars.</summary>
    private static void ScreenBeyondTheMethod()
    {
        const string sizes = ", area 650 to 800 cm2, AR 10 to 12, span under 950 mm, root chord 115 to 130 mm";
        WingGoalSeekCandidateResult Bell(string speeds, params double[] required)
        {
            var brief = Brief("wingfoil-freeride", speeds + sizes) with { RequiredSpeedsKn = required };
            return new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, new OfflineWingStrategist().Strategize(brief), 1, 300, 42) { OfferWithUnmetSpeed = true }).Candidates.Single(c => c.CandidateSlug == "fast-bell-freeride");
        }
        var added = Bell("8 to 22 kn");
        Equal(true, added.Feasible, added.RefusalReason ?? "");
        Equal(true, added.LowestSteadyScreen is { Margin: < 0 }, "the row of the screen");
        double low = added.LowestSteadySpeedKn!.Value;
        var stated = Bell(FormattableString.Invariant($"{low} to 22 kn"));
        Equal("OPT-CAVITATION", stated.RefusalCode, "the same margin at a stated speed bars");
        Equal(added.LowestSteadyScreen!.SpeedKn, low);
    }

    private static WingEstimates Built(WingStrategyCandidateRecord wing) => WingEstimates.From(Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks)), "check", 0);

    private static string Line(WingStrategyCandidateRecord wing)
    {
        var s = Built(wing);
        return string.Create(CultureInfo.InvariantCulture, $"{wing.CandidateSlug}: area {s.AreaSquareMeters * 1e4:0.0} cm², span {s.SpanMeters * 1000:0.0} mm, AR {s.AspectRatio:0.00}, root {s.RootChordMeters * 1000:0.0} mm, tip {s.TipChordMeters * 1000:0.0} mm, gave way: {string.Join(", ", (wing.GaveWay ?? []).Select(w => $"{w.Kind} {w.Relation} {w.Stated} is {w.Actual}"))}{(wing.TipStaysSharp ? " rounded tip" : "")}");
    }

    /// <summary>A brief as the Studio compiles it: the middle of a range is planned, and the limits stand beside it.</summary>
    private static WingDesignBrief Brief(string discipline, string text)
    {
        var read = WingRequestReader.Read(text);
        double? Middle(WingLimitKind kind) => read.Limits.Where(l => l.Kind == kind).Select(l => (double?)l.Value).Average();
        double area = (Middle(WingLimitKind.Area) ?? 800) / 1e4, span = Math.Min((Middle(WingLimitKind.Span) ?? 901) / 1000 - 0.001, Middle(WingLimitKind.AspectRatio) is { } ar ? Math.Sqrt(area * ar) : 2);
        double? tip = Middle(WingLimitKind.TipChordRatio) / 100 - 0.001;
        return WingBriefCompiler.Compile(new WingBriefRequest(discipline, null, 90, 8, [.. WingRequestSpeeds.Of(read).Select(s => s.SpeedKn)], 0.45, span, area, Taper: tip)
            { StatedLimits = read.Limits, StatedRounding = read.Rounding, StatedSpeedsKn = [.. read.Speeds.Where(s => s.Stated).Select(s => s.SpeedKn)] });
    }
}

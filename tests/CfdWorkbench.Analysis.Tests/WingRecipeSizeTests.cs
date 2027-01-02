using System.Globalization;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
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
        Check("WingRecipe_EveryOutlineTurnsIntoItsTip", () =>
        {
            foreach (string text in new[] { "area 800 cm2, 12 to 18 kn", "area 450 cm2, span under 700 mm, 14 to 20 kn", "area 800 cm2, 12 to 18 kn, rounded tips, tip chord under 20 % of the root chord" })
                foreach (string discipline in new[] { "surf", "wingfoil-freeride", "downwind", "wingfoil-race", "pump" })
                    foreach (var wing in new OfflineWingStrategist().Strategize(Brief(discipline, text), candidateCount: 4).Candidates)
                    {
                        var size = Built(wing);
                        string line = $"{discipline}, {text}: {Line(wing)}";
                        Equal("round", TipCornerState.Of(Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks)))!.Shape, line);
                        // The flat end of the eight agreed outlines is at most 0.13 of the root chord. A wide drawn tip closes less far, so that its edges stay inside the lift method.
                        Equal(true, size.TipChordMeters / size.RootChordMeters < (text.Contains("20 %", StringComparison.Ordinal) ? 0.14 : 0.23), line);
                        Equal(text.Contains("800", StringComparison.Ordinal) ? "800" : "450", (size.AreaSquareMeters * 1e4).ToString("0", CultureInfo.InvariantCulture), line);
                        Equal(size.TipChordBeforeRoundingMeters, wing.TipChordMeters, line);
                    }
        });
        Check("WingRecipe_TheTurnKeepsAreaAndSpan", () =>
        {
            // A brief of ranges, in which the size is a compromise: these are the sizes of the build before the tips turned (1bb8f6185).
            string text = File.ReadAllText(Path.Combine(StripFixtureTests.RepoRoot(), "tests", "fixtures", "wing-brief", "human-prompt-2026-12-30.txt")).ReplaceLineEndings(" ");
            foreach (var (discipline, sizes) in new[] { ("surf", "800 883.2, 800 883.2, 800 883.2, 815 867.2"), ("wingfoil-freeride", "800 883.2, 800 883.2, 718 888.4, 800 883.2"), ("downwind", "800 883.2, 800 883.2, 800 883.2, 800 883.2") })
                Equal(sizes, string.Join(", ", new OfflineWingStrategist().Strategize(Brief(discipline, text), candidateCount: 4).Candidates.Select(Built).Select(s => FormattableString.Invariant($"{s.AreaSquareMeters * 1e4:0} {s.SpanMeters * 1000:0.0}"))), discipline);
        });
        Check("WingRecipe_AStatedLeastTipChordIsHeld", () =>
        {
            foreach (var wing in new OfflineWingStrategist().Strategize(Brief("surf", "area 800 cm2, tip chord at least 30 mm, 12 to 18 kn"), candidateCount: 4).Candidates)
            {
                Equal(null, wing.GaveWay, Line(wing));
                Equal(true, wing.TipChordMeters is >= 0.030 and < 0.031, Line(wing));
            }
        });
        Check("WingRecipe_AStatedTipRadiusIsHeld", () =>
        {
            foreach (var wing in new OfflineWingStrategist().Strategize(Brief("surf", "area 800 cm2, 12 to 18 kn, rounded tip with a radius of 4 mm"), candidateCount: 4).Candidates)
            {
                var corners = TipCornerState.Of(Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks)))!;
                Equal(true, corners.LeadingRadiusMeters >= 0.004 && corners.TrailingRadiusMeters >= 0.004 && !wing.TipStaysSharp, $"{corners.LeadingRadiusMeters} {corners.TrailingRadiusMeters} {Line(wing)}");
            }
        });
        Check("WingRecipe_AStatedTipRadiusThatDoesNotFitIsNamed", () =>
        {
            foreach (var wing in new OfflineWingStrategist().Strategize(Brief("surf", "area 800 cm2, 12 to 18 kn, rounded tip with a radius of 9 mm"), candidateCount: 4).Candidates)
            {
                double built = TipCornerState.Of(Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks)))!.LeadingRadiusMeters!.Value * 1000;
                Equal(new WingGaveWay(WingLimitKind.TipRadius, WingLimitRelation.AtLeast, 9, Math.Round(built, 1), Wish: true), wing.GaveWay?.Single(), Line(wing));
                Equal(true, built is > 4 and < 9 && !wing.TipStaysSharp, Line(wing));
            }
        });
        Check("WingRecipe_AStoredCouncilKeepsItsWings", () =>
        {
            // A brief that is read back has no stated limits. The digest is that of the build before the tips turned (1bb8f6185).
            string all = string.Join("\n", new[] { "surf", "wingfoil-freeride", "downwind" }.SelectMany(d => new OfflineWingStrategist()
                .Strategize(Brief(d, "area 800 cm2, 12 to 18 kn") with { StatedLimits = null }, candidateCount: 4).Candidates).Select(c => c.SourceBlake3));
            Equal("94e82103aba6e8dab34a74155e62a208115200f8f2fd3a05aa14ee87fc15903e", Identity.Sha256(System.Text.Encoding.UTF8.GetBytes(all)), "the twelve wings of a stored council");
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
        Check("WingRecipe_NoOfferedWingHasAStepAtItsTip", NoStep);
        Check("WingRecipe_AnOwnWingWithASharpBendIsMeasuredWithTheWord", OwnBend);
        Check("WingEllipse_TheOutlineIsWhatTheWordsSay", Ellipse);
        Check("WingRecipe_EveryRoundedWingHasAMeanChord", MeanChord);
        Check("WingRecipe_AMeanChordThatStoodKeepsItsBits", MeanChordBits);
        Check("WingEllipse_TheWordsChooseIt", EllipseWords);
        Check("WingShape_AskedForOrRefused", AskedOrRefused);
        Check("WingGull_TheArchIsWhatThePersonChose", Gull);
        Check("WingGull_TheSideForceFollowsTheSlope", GullSigns);
        Check("WingEllipse_IsOfferedAndNotOrdered", EllipseOffered);
        Check("WingEllipse_OnlyTipStripsAreLeftUnjudged", TipSwept);
        Check("WingEllipse_ATipIsAtMostThreePercent", TipBound);
        Check("WingEllipse_ATipBelowTheSectionDataHasNoDragThere", SlowTip);
        Check("WingEllipse_TheRulesOfASlowTip", SlowTipRules);
        Check("WingRecipe_ATightLowestSpeedNamesTheArea", Tight);
        Check("WingEllipse_NoOrderWithoutTheLowestStatedSpeed", NoLowestSpeed);
        Check("WingRecipe_AStoredSearchHasNoFirstPlace", StoredSearch);
        Check("WingRecipe_TheShapeCheckRefusesNoRecipe", NoRecipeIsRefused);
        Check("WingRecipe_TheSearchEndsWithItsMeasurement", SearchEnds);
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
                Equal(3, report.FeasibleCount, name + ": every recipe has two speeds with a drag: " + string.Join(" ", report.Candidates.Select(c => c.RefusalReason)));
                foreach (var wing in report.Candidates.Where(c => c.Feasible))
                {
                    // A speed at which a strip lies outside the lift method has no drag, and none of it is in the mean. Two others have one.
                    Equal(true, (wing.DragSpeedsKn?.Count ?? wing.SpeedCavitation!.Count) >= 2, name + " " + wing.CandidateSlug + ": two speeds with a drag");
                    // Per wing: where a drag is expected, and why there is none at the other speeds. R: above the Reynolds numbers of the section
                    // data (1,000,000 at the root). M: a strip lies outside the lift method. S: no steady trim at a stated speed.
                    string known = string.Join(" ", wing.SpeedCavitation!.Select(c => c.SpeedKn).Concat(wing.SpeedNotes!.Where(n => n.State == WingSpeedState.NotMet).Select(n => n.SpeedKn)).Order().Select(v => FormattableString.Invariant($"{v}") + (wing.SpeedNotes!.FirstOrDefault(n => n.SpeedKn == v && n.State is WingSpeedState.NoDrag or WingSpeedState.NoDragBeyondMethod or WingSpeedState.NotMet)?.State switch { WingSpeedState.NoDrag => "R", WingSpeedState.NoDragBeyondMethod => "M", WingSpeedState.NotMet => "S", _ => "" })));
                    Equal(Expected[wing.PlanformOutline + " " + name], known, wing.CandidateSlug + ": its speeds");
                    // Ruling 440: what is offered is the recipe, byte for byte. Eight trials were asked for, and none is made.
                    var recipe = strategy.Candidates.Single(c => c.CandidateSlug == wing.CandidateSlug);
                    Equal(string.Concat(recipe.FoilDslBase64Chunks), string.Concat(wing.FoilDslBase64Chunks), wing.CandidateSlug + ": the bytes of its recipe");
                    Equal((recipe.SourceBlake3, 3, 1), (wing.SourceBlake3, report.EvaluationsRun, report.MaxEvalsPerArchetype), wing.CandidateSlug);
                    // The root of the longest chord passes 1,000,000 first: Reynolds number, counted here from speed, chord and water.
                    foreach (var v in wing.SpeedNotes!.Where(n => n.State == WingSpeedState.NoDrag))
                        Equal(true, v.SpeedKn * 0.514444 * WingEstimates.From(Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks)), "check", 0).RootChordMeters / brief.Water.Nu > 1e6, wing.CandidateSlug + ": above the section data at " + v.SpeedKn);
                    if (name == "brief 2")
                    {
                        Equal(true, wing.SpeedNotes!.Any(n => n.State == WingSpeedState.NoDragBeyondMethod && n.SpeedKn == wing.LowestSteadySpeedKn), wing.CandidateSlug + ": the drag at its lowest speed");
                        Equal(false, wing.DragSpeedsKn!.Contains(wing.LowestSteadySpeedKn!.Value), wing.CandidateSlug);
                    }
                }
                Equal(true, report.Candidates.Where(c => c.Feasible).Select(c => c.SpeedNotes?.FirstOrDefault(n => n.State == WingSpeedState.Added)?.SpeedKn).Distinct().Count() == 1, "the same added speeds for all of them");
                if (Environment.GetEnvironmentVariable("CFDW_RECIPE_REPORTS") is { Length: > 0 })
                    foreach (var wing in report.Candidates)
                    {
                        // The strips of each measured speed, by the evaluator of the drafts: how far each lies inside the lift method.
                        double[] at = [.. (wing.LowestSteadySpeedKn is { } low && wing.SpeedNotes?.Any(n => n.State == WingSpeedState.LowestSteady) == true ? new[] { low } : []), .. brief.OperatingTargets.Select(t => t.SpeedKn).Where(v => wing.SpeedNotes?.Any(n => n.State == WingSpeedState.NotMet && n.SpeedKn == v) != true)];
                        string own = System.Text.RegularExpressions.Regex.Replace(text, "[0-9]+ to [0-9]+ kn", string.Join(" kn, ", at.Select(v => v.ToString("0.#", CultureInfo.InvariantCulture))) + " kn");
                        var judged = new WingSourceEvaluator().Evaluate(new WingDraftSetup(Brief(discipline, own), WingRequestReader.Read(own)), System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks))), 8, default);
                        foreach (var p in judged.Points)
                            Console.WriteLine(FormattableString.Invariant($"INFO strips {name} {wing.CandidateSlug}: {p.SpeedKn} kn, alpha {p.AlphaDeg:0.00}, most sweep {p.Envelope?.MostSweepDeg:0.0}, peak strip CL {p.Envelope?.PeakClLocal:0.000} at eta {p.Envelope?.PeakClEta:0.00}, {p.Envelope?.Outside} of {p.Envelope?.Judged} strips outside, most from zero lift {p.Envelope?.MostFromZeroLiftDeg:0.0} deg, drag {p.Drag} {p.DragNcrit2Newtons:0.0}/{p.DragNcrit4Newtons:0.0} N, cavitation margin {p.CavitationMargin:0.00}"));
                    }
                // What holds every stated size stands first, then what misses a wish, then what is outside a constraint.
                var offered = report.Candidates.Where(c => c.Feasible).ToArray();
                // Counted here from the built wing and the words, and not taken from the product.
                int[] missed = [.. offered.Select(c => MissedOf(text, Convert.FromBase64String(string.Concat(c.FoilDslBase64Chunks))))];
                Equal(string.Join(",", missed.Order()), string.Join(",", missed), name + ": the order of the wings");
                Equal(string.Join(",", missed), string.Join(",", offered.Select(c => c.Misses)), name + ": what each wing misses");
                Equal(name == "brief 2", missed.Contains(2), name + ": an outline outside a constraint");
                Equal(0, report.Candidates[0].Misses, name + ": " + report.Candidates[0].CandidateSlug);
                if (name == "Maui prompt") Equal("surf-droop-carve", report.Candidates[0].CandidateSlug);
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

    /// <summary>2 when the built wing is outside a stated constraint, 1 when it misses a wish or the rounding, else 0.</summary>
    private static int MissedOf(string text, byte[] source)
    {
        var size = WingEstimates.From(source, "check", 0);
        double Actual(WingLimitKind kind) => kind switch
        {
            WingLimitKind.Span => size.OverallSpanMeters * 1000, WingLimitKind.Area => size.AreaSquareMeters * 10_000, WingLimitKind.AspectRatio => size.AspectRatio, WingLimitKind.RootChord => size.RootChordMeters * 1000,
            WingLimitKind.TipChord => size.TipChordBeforeRoundingMeters * 1000, _ => size.TipChordBeforeRoundingMeters / size.RootChordMeters * 100
        };
        var read = WingRequestReader.Read(text);
        bool Holds(WingLimit l) => l.Relation switch
        {
            WingLimitRelation.Below => Actual(l.Kind) < l.Value, WingLimitRelation.AtMost => Actual(l.Kind) <= l.Value + 1e-6, WingLimitRelation.Above => Actual(l.Kind) > l.Value, WingLimitRelation.AtLeast => Actual(l.Kind) >= l.Value - 1e-6,
            _ => Math.Abs(Actual(l.Kind) / l.Value - 1) <= 0.05
        };
        bool sharp = read.Rounding is not null && TipCornerState.Of(source) is not { LeadingRadiusMeters: > 0 };
        return read.Limits.Any(l => l.Relation != WingLimitRelation.About && !l.Wish && !Holds(l)) ? 2 : sharp || read.Limits.Any(l => !Holds(l)) ? 1 : 0;
    }

    private static readonly Dictionary<string, string> Expected = new()
    {
        ["SweptInflectedSurf Maui prompt"] = "10 10.9 12.8 15 20R", ["Tapered Maui prompt"] = "10 10.9 12.8 15R 20R", ["MoustacheSurf Maui prompt"] = "10M 10.9 12.8 15R 20R",
        ["Bell brief 2"] = "8S 10.1M 13.2 15 22R", ["Tapered brief 2"] = "8S 9.6M 13.2 15 22R", ["LowSweepHighCamber brief 2"] = "8S 9.4M 13.2 15 22"
    };

    /// <summary>
    /// A search gains by what the lattice cannot see (Ruling 434): the first offered wing rose by 13.6 mm in its last 0.4 mm. The slopes are
    /// counted here from the control points of the offered wing and of its recipe, and not taken from the product.
    /// </summary>
    /// <summary>The largest difference of two lists of slopes; one that is no number makes it none (FR-355).</summary>
    private static double LargestChange(IEnumerable<double> own, IEnumerable<double> planned) => own.Zip(planned, (a, b) => Math.Abs(a - b)).Aggregate(Math.Max);

    private static void NoStep()
    {
        Equal(true, double.IsNaN(LargestChange([0.0, double.NaN], [0.0, 0.0])), "a slope that is no number is not a change of 0");
        static Dictionary<string, double[]> Slopes(IReadOnlyList<string> chunks)
        {
            byte[] source = Convert.FromBase64String(string.Concat(chunks));
            return new[] { "dihedral", "twist", "leading", "trailing" }.ToDictionary(c => c, c => { var q = Channels.View(source, c, "check", 0).Points; return Enumerable.Range(1, q.Count - 1).Select(i => (q[i].Ordinate - q[i - 1].Ordinate) / (q[i].SpanMeters - q[i - 1].SpanMeters)).ToArray(); });
        }
        foreach (var (discipline, text) in new[]
        {
            ("surf", "90 kg rider, 8 kg kit, 22 °C sea water, 10 to 20 kn, span under 950 mm, root chord around 115 mm, AR above 8.5 but no more than 11, area 700 to 900 cm2, tip chord less than 20% of root chord, rounded tips"),
            ("wingfoil-freeride", "90 kg rider, 8 kg kit, 8 to 22 kn, root chord 115 to 130 mm, area 650 to 800 cm2, AR 10 to 12, span under 950 mm, rounded tips")
        })
        {
            var brief = Brief(discipline, text);
            var strategy = new OfflineWingStrategist().Strategize(brief);
            var report = new MultiFidelityGoalSeeker { SearchesBeyondTheRecipe = true }.Run(new WingGoalSeekRequest(brief, strategy, 8, 300, 42) { OfferWithUnmetSpeed = true });
            // Counted again from the stored bytes on twice the strips. The recipes and the found wings are in one run, so they share its speeds.
            var found = strategy.Candidates.Select(c => report.Candidates.Single(w => w.CandidateSlug == c.CandidateSlug) is var w ? c with { CandidateSlug = "found-" + c.CandidateSlug, FoilDslBase64Chunks = w.FoilDslBase64Chunks, SourceBlake3 = w.SourceBlake3, SurfaceHash = w.SurfaceHash } : c);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var twice = new MultiFidelityGoalSeeker(MultiFidelityGoalSeeker.CreateTier2Method(48)).Run(new WingGoalSeekRequest(brief, strategy with { Candidates = [.. strategy.Candidates, .. found] }, 1, 300, 42) { OfferWithUnmetSpeed = true });
            Console.WriteLine($"INFO {discipline}: six wings on twice the strips took {clock.ElapsedMilliseconds} ms");
            double Twice(string slug) => twice.Candidates.Single(c => c.CandidateSlug == slug).WeightedDragN;
            string[] ranked = [.. report.Candidates.Where(c => c.Feasible).OrderBy(c => c.WeightedDragN).Select(c => c.CandidateSlug)];
            Equal(string.Join(" ", ranked), string.Join(" ", ranked.OrderBy(slug => Twice("found-" + slug))), "the order on twice the strips");
            foreach (var wing in report.Candidates.Where(c => c.Feasible))
            {
                double own2 = Twice("found-" + wing.CandidateSlug), recipe2 = Twice(wing.CandidateSlug);
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"INFO {discipline} {wing.CandidateSlug}: {wing.WeightedDragN:0.00} N; on twice the strips {own2:0.00} N, its recipe {recipe2:0.00} N"));
                Equal(true, wing.SourceBlake3 == strategy.Candidates.Single(c => c.CandidateSlug == wing.CandidateSlug).SourceBlake3 || own2 < recipe2, wing.CandidateSlug + ": the gain is there on twice the strips");
                var recipe = strategy.Candidates.Single(c => c.CandidateSlug == wing.CandidateSlug);
                var (own, planned) = (Slopes(wing.FoilDslBase64Chunks), Slopes(recipe.FoilDslBase64Chunks));
                string line = string.Join("; ", own.Select(o => string.Create(CultureInfo.InvariantCulture, $"{o.Key} {o.Value.Zip(planned[o.Key], (a, b) => Math.Abs(a - b)).Max():0.000}")));
                Console.WriteLine($"INFO {discipline} {wing.CandidateSlug}: largest change of a slope: {line}");
                Equal(0.0, LargestChange(own["dihedral"], planned["dihedral"]), wing.CandidateSlug + ": the arch is that of the recipe");
                Equal(true, WingShapeSteps.Of(Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks))) is null, wing.CandidateSlug);
            }
        }
        // The gain of a search on twice the strips: it holds, it is gone, it has turned, it is no larger than the change of the drag itself (twice), and the drag moves too far.
        foreach (var (found, planned, own, holds) in new[] { (39.0, 40.2, 39.2, true), (39.0, 40.2, 40.2, false), (39.0, 40.2, 40.3, false), (39.5, 40.4, 40.0, false), (39.0, 40.2, 39.9, false), (30.0, 41.0, 31.0, false) })
            Equal(holds, MultiFidelityGoalSeeker.GainHolds(40, found, planned, own), $"40 to {found}, and {planned} to {own}");

        // The wing that the human saw: the last arch point 13.6 mm above the one 0.4 mm inboard of it.
        var maui = Brief("surf", "90 kg rider, 10 to 20 kn, area 800 cm2, span under 950 mm");
        byte[] whole = Convert.FromBase64String(string.Concat(new OfflineWingStrategist().Strategize(maui).Candidates[0].FoilDslBase64Chunks));
        var tip = FoilSource.MasterCurveControls(whole).Last(c => c.Channel == "dihedral");
        byte[] fence = FoilSource.PatchControlValues(whole, [("dihedral", tip.VertexId, tip.Value + 0.0136)]);
        Equal("arch", WingShapeSteps.Of(fence)?.Channel, "the fence is found");
        // The jump of the twist alone, as the wings of the old search had it: 0.7 to 1.5 degrees in the last 0.4 mm.
        var wash = FoilSource.MasterCurveControls(whole).Last(c => c.Channel == "twist");
        foreach (double jump in new[] { -1.5, -0.8, -0.7, 0.7 }) Equal("twist", WingShapeSteps.Of(FoilSource.PatchControlValues(whole, [("twist", wash.VertexId, wash.Value + jump)]))?.Channel, "a jump of the twist by " + jump);
        // Every recipe passes on both lattices, the closing ellipse too.
        foreach (string discipline in new[] { "surf", "wingfoil-freeride", "pump", "downwind", "wingfoil-race" })
            foreach (var wing in new OfflineWingStrategist().Strategize(Brief(discipline, "90 kg rider, 12 to 20 kn, area 900 cm2, span under 1000 mm, rounded tips"), candidateCount: 4).Candidates)
                Steps(wing.CandidateSlug, Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks)), passes: true);
        // assume: a folder of .foil files by hand, for the wings that are not in the repository. Printed, never judged.
        if (Environment.GetEnvironmentVariable("CFDW_STEP_FILES") is { Length: > 0 } folder)
            foreach (string foil in Directory.GetFiles(folder, "*.foil")) Steps(Path.GetFileName(foil), File.ReadAllBytes(foil), passes: null);

        static void Steps(string name, byte[] wing, bool? passes)
        {
            var worst = WingShapeSteps.Of(wing);
            Console.WriteLine($"INFO steps {name}: {(worst is null ? "none" : worst.Channel)} | " + string.Join(" | ", new[] { 24, 48 }.Select(n => string.Join(", ", WingShapeSteps.Largest(wing, n).Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Channel} {s.Change:0.000} at {s.SpanMm:0} mm"))))));
            if (passes is { } expected) Equal(expected, worst is null, $"{name}: {worst}");
        }

        // A stored report with such a wing, as it reads on reopening: no drag that counts, no rank, no promotion.
        var stored = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(maui, new OfflineWingStrategist().Strategize(maui), 1, 300, 42) { OfferWithUnmetSpeed = true });
        Equal(true, ReferenceEquals(stored, WingShapeSteps.Judged(stored)), "a report without a step is as it was");
        var first = stored.Candidates.First(c => c.Feasible);
        byte[] bytes = Convert.FromBase64String(string.Concat(first.FoilDslBase64Chunks));
        var last = FoilSource.MasterCurveControls(bytes).Last(c => c.Channel == "dihedral");
        var old = stored with { Candidates = [first with { FoilDslBase64Chunks = WingReportModels.ChunkBytes(FoilSource.PatchControlValues(bytes, [("dihedral", last.VertexId, last.Value + 0.0136)])) }, .. stored.Candidates.Where(c => !ReferenceEquals(c, first))] };
        var read = WingShapeSteps.Judged(old);
        var fenced = read.Candidates.Single(c => c.CandidateSlug == first.CandidateSlug);
        Equal((false, (int?)null, "OPT-SHAPE-STEP", "Drag not valid: this wing has a step that the lattice cannot see."), (fenced.Feasible, fenced.ParetoRank, fenced.RefusalCode ?? "", fenced.RefusalReason ?? ""), "the stored wing");
        Equal(stored.FeasibleCount - 1, read.FeasibleCount, "the count");
        Equal(true, read.Candidates.Where(c => c.Feasible).All(c => c.ParetoRank is null && c.RankedByEarlierRule), "no other wing keeps the place that it had beside it");
        // A jump of the twist informs, and it bars nothing until the measure of it is mended (Ruling 440).
        var twisted = stored with { EvaluationsRun = 1, Candidates = [first with { FoilDslBase64Chunks = WingReportModels.ChunkBytes(FoilSource.PatchControlValues(bytes, [("twist", FoilSource.MasterCurveControls(bytes).Last(c => c.Channel == "twist").VertexId, -2.0)])) }] };
        Equal(true, ReferenceEquals(twisted, WingShapeSteps.Judged(twisted)), "only the arch decides");
        Equal(true, old.Candidates[0].Feasible, "the stored report is not changed");
    }

    /// <summary>A person may draw a winglet. It is measured and never refused, and its labels say what the lattice cannot resolve.</summary>
    private static void OwnBend()
    {
        byte[] plain = Convert.FromBase64String(string.Concat(new OfflineWingStrategist().Strategize(Brief("surf", "90 kg rider, 10 to 20 kn, area 800 cm2, span under 950 mm")).Candidates[0].FoilDslBase64Chunks));
        var tip = FoilSource.MasterCurveControls(plain).Last(c => c.Channel == "dihedral");
        foreach (var (source, bent) in new[] { (plain, false), (FoilSource.PatchControlValues(plain, [("dihedral", tip.VertexId, tip.Value + 0.0136)]), true) })
        {
            using var session = new AuthoringSession();
            session.Open(source, Fixture.Id(), true);
            var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 24, NChord = 2, SectionEtas = null, SectionXs = null }));
            AnalysisRun run = Fixture.Evaluate(new AnalysisService(session, method), Fixture.Op(3));
            Equal(48, run.Strips.Count, "the wing is measured");
            var view = AnalysisProjection.Build(run, Freshness.Current(session.Snapshot(), Fixture.Salt, Fixture.Op(3), method.Method, method.Settings), Units.Metric, new ProjectionContext(Source: session.AcceptedSourceOf(run.Inputs.AcceptedId)));
            string shape = view.Groups.Single(g => g.Title == "Labels").Rows.SingleOrDefault(r => r.Label == "Shape")?.Value ?? "";
            Equal(bent, shape.StartsWith("The lattice cannot resolve the arch at ", StringComparison.Ordinal) && shape.EndsWith(" mm from the root, read on 24 and 48 strips a half. The drag is not valid.", StringComparison.Ordinal), "bent " + bent + ": " + shape);
        }
    }

    private static string Maui() => File.ReadAllText(Path.Combine(StripFixtureTests.RepoRoot(), "tests", "fixtures", "wing-brief", "human-prompt-2026-12-30.txt")).ReplaceLineEndings("\n");

    /// <summary>The human's own prompt gives this wing first, inside every stated size, and its edges are measured on the built wing.</summary>
    private static void Ellipse()
    {
        // The sizes scale: his own, a small wing and a large one.
        foreach (var (text, stated) in new[] { (Maui(), true), ("surf, 70 kg rider, 10 to 20 kn, sheared ellipse, area 600 cm2, span under 800 mm", false), ("surf, 100 kg rider, 8 to 16 kn, sheared ellipse, area 1300 cm2, span under 1150 mm", false) })
        {
            var wing = new OfflineWingStrategist().Strategize(EllipseBrief("surf", text)).Candidates[0];
            byte[] source = Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks));
            var size = WingEstimates.From(source, "check", 0);
            var view = Planform.View(source, "check", 0);
            double half = view.HalfSpanMeters, root = size.RootChordMeters;
            string line = string.Create(CultureInfo.InvariantCulture, $"{wing.CandidateSlug}: area {size.AreaSquareMeters * 1e4:0.0} cm2, span {size.OverallSpanMeters * 1000:0.0} mm, AR {size.AspectRatio:0.00}, root {root * 1000:0.0} mm, flat end {size.TipChordMeters * 1000:0.00} mm, sweep {wing.SweepQuarterChordDeg:0.0}, gave way {string.Join(" ", (wing.GaveWay ?? []).Select(g => $"{g.Kind} {g.Actual}"))}");
            Console.WriteLine("INFO ellipse " + line);
            if (Environment.GetEnvironmentVariable("CFDW_ELLIPSE_DIR") is { Length: > 0 } folder) File.WriteAllBytes(Path.Combine(folder, FormattableString.Invariant($"sheared-ellipse-{size.AreaSquareMeters * 1e4:0}.foil")), source);
            Equal(PlanformOutline.ShearedEllipse, wing.PlanformOutline, line);
            // A taper is the chord before the rounding over the root chord: here from the last points of both stored edges, and 11 % by the outline.
            double Last(string edge) => FoilSource.MasterCurveControls(source).Last(c => c.Channel == edge).Value;
            Equal(true, Math.Abs(size.TipChordBeforeRoundingMeters - (Last("trailing") - Last("leading"))) < 1e-9 && Math.Abs(size.TipChordBeforeRoundingMeters / root - 0.11) < 1e-3 && size.TipChordMeters < 0.6 * size.TipChordBeforeRoundingMeters, "the taper: " + size.TipChordBeforeRoundingMeters);
            if (stated)
            {
                Equal(0, wing.GaveWay?.Count ?? 0, "every stated size is held: " + line);
                Equal(true, size.OverallSpanMeters < 0.95 && Math.Abs(root * 1000 / 115 - 1) <= 0.05 && size.AspectRatio is > 8.5 and <= 11 && size.AreaSquareMeters is >= 0.07 and <= 0.09 && size.TipChordBeforeRoundingMeters < 0.2 * root, "counted from the prompt: " + line);
            }
            // The trailing edge leaves its line by less than 5 % of the root chord, and all of that in the last tenth. The leading edge goes back by most of a chord.
            (double Lead, double Trail) At(double eta) { var p = Planform.Probe(view, eta); return (p.LeadingAftMeters, p.TrailingAftMeters); }
            // His words: straight. It eases over the last tenth alone, so inboard of that it leaves its line by nothing that a drawing shows.
            double off = Enumerable.Range(0, 451).Max(i => Math.Abs(At(i / 500.0).Trail - At(0).Trail)) * 1000;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"INFO ellipse trailing edge: {off:0.0000} mm off its line to 90 % of the half span"));
            Equal(true, off < 0.01, "a straight trailing edge to 90 %: " + off);
            Equal(true, Math.Abs(At(0.99).Trail - At(0).Trail) < 0.05 * root && At(0.99).Lead - At(0).Lead > 0.75 * root, "the edges at the tip");
            // The chords are those of an ellipse to nine tenths of the half span.
            for (int i = 0; i <= 90; i += 5) Equal(true, Math.Abs((At(i / 100.0).Trail - At(i / 100.0).Lead) / root - Math.Sqrt(1 - i * i / 1e4)) < 0.03, "an ellipse at " + i);
            // The leading edge turns one way only and gets steeper, up to the rounded corner; the trailing edge may turn once.
            var corners = TipCornerState.Of(source)!;
            double blend = TipCornerMath.Effective(FoilSource.Parse(source).Definition!).Le!.TangentEta(half);
            double[] slopes = [.. Enumerable.Range(0, 400).Select(i => blend * i / 400).Select(e => (At(e + 1e-4).Lead - At(e).Lead) / (1e-4 * half))];
            Equal(true, slopes.Zip(slopes.Skip(1), (a, b) => b >= a - 1e-3).All(up => up), "the leading edge has no inflection");
            // Two knots stand 2 % of the half span apart: the curvature is the same from both sides, and no part is flatter than one and a half times the next.
            var sharp = Channels.View(source, "leading", "check", 0);
            foreach (double eta in new[] { 0.5, 0.9, 0.92 })
            {
                double before = Planform.CurvatureAt(sharp, eta - 1e-7).Curvature, behind = Planform.CurvatureAt(sharp, eta + 1e-7).Curvature;
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"INFO ellipse curvature at the knot {eta}: {before:0.0000} and {behind:0.0000} per metre"));
                Equal(true, Math.Abs(before - behind) < 1e-3 * Math.Abs(before), "the curvature at " + eta);
            }
            // The corners keep a tenth of room, so that a small change of the edges still fits, and the end keeps its least length.
            Equal(true, corners.LeadingRadiusMeters > 0.005 && corners.TrailingRadiusMeters > 0.002 && size.TipChordMeters >= Math.Max(0.005, 0.02 * root), "the corners: " + line);
            Equal(true, size.TipChordMeters > 1.05 * Math.Max(0.005, 0.02 * root), "room at the flat end: " + line);
            Equal(true, WingShapeSteps.Of(source) is null, "no step: " + WingShapeSteps.Of(source));
            Equal("open", FoilSource.Parse(source).Authored().Tip, "the drawing, the mesh and the export show one tip");
        }
    }

    /// <summary>His own prompt: the ellipse is offered first, with its drag and the word for its tip strips, and takes no part in the order.</summary>
    private static void EllipseOffered()
    {
        var brief = EllipseBrief("surf", Maui());
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var report = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, new OfflineWingStrategist().Strategize(brief), 8, 300, 42) { OfferWithUnmetSpeed = true });
        Console.WriteLine($"INFO ellipse goal seek: {clock.ElapsedMilliseconds} ms");
        foreach (var w in report.Candidates)
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"INFO ellipse {w.CandidateSlug}: offered {w.Feasible} {w.RefusalReason} rank {w.ParetoRank} drag {w.WeightedDragNcrit2N:0.00}/{w.WeightedDragNcrit4N:0.00} N, steady from {w.LowestSteadySpeedKn}, notes {string.Join(", ", (w.SpeedNotes ?? []).Select(n => $"{n.State} {n.SpeedKn}"))}, margin {w.SmallestMargin?.Margin:0.00} at {w.SmallestMargin?.SpeedKn}, tips {w.TipStrips}"));
        var ellipse = report.Candidates[0];
        Equal(("sheared-ellipse-carve", true, (int?)null), (ellipse.CandidateSlug, ellipse.Feasible, ellipse.ParetoRank), "offered first, without a rank");
        Equal(true, ellipse.TipStrips is { Count: > 0 and <= 12, SpanShare: < 0.05, AreaShare: < 0.02, ProfileDragShare: > 0 and < 0.03 } && ellipse.WeightedDragN > 0, "its strips: " + ellipse.TipStrips);
        Equal(true, (ellipse.DragSpeedsKn?.Count ?? ellipse.SpeedCavitation!.Count) >= 2, "two speeds with a drag (Ruling 418)");
        Equal(3, report.SchemaVersion, "an earlier build refuses the report");
        Equal(true, report.Candidates.Skip(1).Where(c => c.Feasible).All(c => c.TipStrips is null) && report.Candidates.Count(c => c.ParetoRank == 1) == 1, "the others keep their order");
        Equal(false, MultiFidelityGoalSeeker.FeasibleBaseline(report)?.CandidateSlug == ellipse.CandidateSlug, "it is never chosen for the person");
    }

    private static WingDesignBrief EllipseBrief(string discipline, string text) => Brief(discipline, text) with { RawUserPrompt = text };

    /// <summary>Strips made by hand: which of them reach from the tip inward, and which refuse the wing.</summary>
    private static void TipSwept()
    {
        // Six strips of one half, from root to tip. S: swept past the limit alone, L: over the lift limit, B: both, T: not judged by rule, i: inside.
        foreach (var (half, tip, offered) in new[] { ("iiiiii", 0, true), ("iiiiiT", 0, true), ("iiiiST", 1, true), ("iiiSST", 2, true), ("iiiSSS", 3, true), ("iiSiST", 1, false), ("iiLSST", 2, false), ("iiiSBT", 0, false), ("iiiSLS", 1, false), ("SSSSSS", 6, false), ("iiSTSS", 3, true) })
        {
            var strips = half.SelectMany((c, i) => new[] { 1, -1 }.Select(side => new StripLoad(i, side * 0.07 * (i + 0.5), side * (i + 0.5) / 6, 0.1, 0.01, 1, 2, 500000, c is 'L' or 'B' ? 1.2 : 0.4, new(0.01, null), new(0.01, null), 0, 0, 10, 0, 0, 0, -0.1, c == 'T', c == 'T' ? StripLoad.TipProvisionalReason : null))).ToArray();
            var read = WingSourceEvaluator.EnvelopeOf(strips, _ => -2, s => half[s.J] is 'S' or 'B' ? 35 : 10, s => half[s.J] is 'S' or 'T' ? 0.0001 : 0.07);
            Equal((2 * tip, offered), (read.TipSwept, read.InsideButTip), half);
            Equal(!half.Any(c => c is 'S' or 'L' or 'B'), read.Inside, half + ": every other reader refuses it as before");
        }
    }

    /// <summary>Strips past 30 degrees are a tip only up to 3 % of the area and of the lift, all unjudged strips together (the hydrodynamics lens). A wing swept over its outer part is outside of the method, on the card and in the verdict.</summary>
    private static void TipBound()
    {
        // From root to tip: inside, swept, and at times a strip that is not judged by rule. Its width is its share of the area.
        foreach (var (swept, byRule, cl, tip) in new[] { (0.0299, 0.0, 0.4, true), (0.0301, 0.0, 0.4, false), (0.02, 0.0, 0.7, false), (0.02, 0.0, 0.5, true), (0.0299, 0.001, 0.4, false) })
        {
            double[] width = [1 - swept - byRule, swept, byRule];
            StripLoad[] strips = [.. width.SelectMany((_, i) => new[] { 1, -1 }.Select(side => new StripLoad(i, side * 0.4 * (i + 1), side * 0.3 * (i + 1), 0.1, 0.01, 1, 2, 500000, i == 1 ? cl : 0.4, new(0.01, null), new(0.01, null), 0, 0, 10, 0, 0, 0, -0.1, i == 2, i == 2 ? StripLoad.TipProvisionalReason : null)))];
            var read = WingSourceEvaluator.EnvelopeOf(strips, _ => -2, s => s.J == 1 ? 35 : 10, s => width[s.J]);
            Equal(tip, read.InsideButTip, $"swept {swept}, by rule {byRule}, lift coefficient {cl}: {read}");
        }
        byte[] ellipse = Convert.FromBase64String(string.Concat(new OfflineWingStrategist().Strategize(EllipseBrief("surf", Maui())).Candidates[0].FoilDslBase64Chunks));
        foreach (var (name, source, assessed) in new[] { ("the ellipse", ellipse, true), ("outer part swept 25 degrees", OuterSwept(25), true), ("outer part swept 40 degrees", OuterSwept(40), false), ("outer part swept 50 degrees", OuterSwept(50), false) })
        {
            var local = CfdWorkbench.Analysis.Studio.StudioLocalPoint.Work(new(source, "r1", StudioLocalPointTests.Brief(), new([10, 20], new(10, 20))) { SeedPresetId = "surf" });
            string? tips = CfdWorkbench.Analysis.Studio.StudioVerdictWords.TipStrips(local.Point!);
            Console.WriteLine($"INFO tip bound {name}: {local.Point!.SpeedKn} kn, {local.Point.Try.AlphaDeg:0.00} degrees, {local.Point.Try.Answer}, lowest {local.TakeoffKnots}, {tips}");
            Equal((assessed, assessed), (local.Point.Try.Answer == CfdWorkbench.Analysis.Studio.StudioPointAnswer.Assessed, WingLowestSpeed.Knots(source, 961, 1024) is not null), name);
            // The share of the lift is that of the angle of the verdict. It grows with the angle: 0.6 % stands at 7 degrees and more, where the lowest speed is.
            Equal(name == "the ellipse", tips?.StartsWith("The tips, 0.7 % of the area and 0.5 % of the lift, are swept past 30 degrees and are not judged", StringComparison.Ordinal) == true, name + ": " + tips);
        }
    }

    /// <summary>The made wing of the checks, straight to 30 % of the half span and swept back outboard of it.</summary>
    private static byte[] OuterSwept(double sweepDeg)
    {
        const double rootMm = 115, halfSpanMm = 419;
        const string knots = "knots [0, 0, 0, 0, 0.25, 0.5, 0.75, 1, 1, 1, 1]";
        double[] eta = [0, 1 / 12.0, 0.25, 0.5, 0.75, 11 / 12.0, 1], chord = [rootMm, rootMm, 113, 107, 88, 50, 23];
        double Back(int i) => Math.Tan(sweepDeg * Math.PI / 180) * halfSpanMm * Math.Max(0, eta[i] - 0.3);
        string Curve(Func<int, double> value) => "cv { degree 3 " + knots + " points [" +
            string.Join(", ", eta.Select((e, i) => string.Create(CultureInfo.InvariantCulture, $"({e:0.######}, {value(i):0.######})"))) + "] }";
        const string section = " cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.3333333333333333, 0.6666666666666666, 1, 1, 1, 1, 1, 1] points [";
        return System.Text.Encoding.UTF8.GetBytes("foildsl \"4.3\"\nfoil \"Outer swept wing\" {\n  units mm\n  half_span 419 mm\n  evaluator \"cfdw-cv\" \"2\"\n  symmetry mirror_y\n  planform {\n"
            + "    leading " + Curve(i => 0.25 * (rootMm - chord[i]) + Back(i)) + "\n    trailing " + Curve(i => 0.25 * (rootMm - chord[i]) + Back(i) + chord[i]) + "\n  }\n"
            + "  dihedral " + Curve(_ => 0) + "\n  twist " + Curve(i => i < 2 ? 0 : -eta[i]) + "\n  thickness " + Curve(i => i < 2 ? 0.115 : 0.115 - 0.02 * eta[i]) + "\n"
            + "  profiles {\n    profile \"made\" {\n      upper" + section + "(0, 0), (0, 0.028), (0.15, 0.070), (0.35, 0.085), (0.55, 0.066), (0.75, 0.040), (0.9, 0.015), (1, 0)] }\n"
            + "      lower" + section + "(0, 0), (0, -0.018), (0.15, -0.036), (0.35, -0.038), (0.55, -0.028), (0.75, -0.016), (0.9, -0.005), (1, 0)] }\n    }\n  }\n"
            + "  sections { at root profile \"made\" at tip profile \"made\" }\n}\n");
    }

    /// <summary>
    /// The human's brief: each wing shows the one lowest speed for its load, and where 10 kn leaves less than the allowance, the area that
    /// would leave it. The wing of that area, built and judged, has it (the hydrodynamics lens).
    /// </summary>
    private static void Tight()
    {
        WingGoalSeekReport Seek(WingDesignBrief b, bool one = false)
        {
            var strategy = new OfflineWingStrategist().Strategize(b);
            return new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(b, one ? strategy with { Candidates = [strategy.Candidates[0]] } : strategy, 8, 300, 42) { OfferWithUnmetSpeed = true });
        }
        var brief = EllipseBrief("surf", Maui());
        double stated = brief.StatedSpeedsKn!.Min();
        foreach (var wing in Seek(brief).Candidates.Where(c => c.Feasible))
        {
            byte[] bytes = Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double? own = WingLowestSpeed.Knots(bytes, brief.LoadN, brief.Water.Rho), more = WingLowestSpeed.Knots(bytes, 1.15 * brief.LoadN, brief.Water.Rho);
            Console.WriteLine($"INFO lowest speed {wing.CandidateSlug}: {own} kn, with the allowance {more} kn, at 10 degrees {wing.LowestSteadySpeedKn} kn, area {wing.LowestSpeed?.TightAreaCm2}, {clock.ElapsedMilliseconds} ms");
            Equal(true, own is > 5 and < 12, wing.CandidateSlug + ": it has a lowest speed");
            Equal(own, wing.LowestSpeed?.SpeedKn, wing.CandidateSlug + ": the card and the function");
            Equal(own <= stated && more > stated, wing.LowestSpeed?.TightAreaCm2 is not null, wing.CandidateSlug + ": tight");
        }
        var tight = Seek(brief).Candidates[0];
        double area = tight.LowestSpeed!.TightAreaCm2 ?? throw new InvalidOperationException("the wing of the words is not tight at 10 kn");
        var larger = EllipseBrief("surf", $"surf, 90 kg rider, 10 to 20 kn, sheared ellipse, area {area.ToString(CultureInfo.InvariantCulture)} cm2, span under 890 mm") with { LoadN = brief.LoadN, Water = brief.Water };
        var built = Seek(larger, one: true).Candidates[0];
        Console.WriteLine($"INFO lowest speed at {area} cm²: {built.LowestSpeed}");
        Equal(true, built.LowestSpeed is { TightAreaCm2: null }, "the wing at the named area still lacks the allowance: " + built.LowestSpeed);
    }

    /// <summary>The rules of the hydrodynamics lens on strips made by hand: from the tip, without a gap, outside every station of the screen, and 3 % of the area.</summary>
    private static void SlowTipRules()
    {
        // Ten strips of one half from root to tip, each a tenth of the half span; s: below the section data. The outermost screen stands at 0.75.
        foreach (var (half, tip) in new[] { ("iiiiiiiiii", 0), ("iiiiiiiiis", 1), ("iiiiiiiiss", 2), ("iiiiiiisss", 0), ("iiiiiiisis", 0), ("iiiiiiiisi", 0) })
        {
            StripLoad[] strips = [.. half.SelectMany((_, i) => new[] { 1, -1 }.Select(side => new StripLoad(i, side * 0.05 * (i + 0.5), side * (i + 0.5) / 10, 0.1, 0.01, 1, 2, 500000, 0.4, new(0.01, null), new(0.01, null), 0, 0, 10, 0, 0, 0, -0.1)))];
            var slow = WingSourceEvaluator.SlowTipOf(strips, s => half[s.J] == 's', _ => 0.05, 0.75, _ => false);
            Equal(tip == 0, slow is null, half);
            if (slow is not null) Equal(true, Math.Abs(slow.SpanShare - tip / 10.0) < 1e-12 && Math.Abs(slow.AreaShare - tip / 10.0) < 1e-12 && !slow.LiftStands, half + ": " + slow);
        }
        // Swept strips beside the slow ones count with them.
        StripLoad[] two = [.. new[] { 0.5, 0.9, 0.99 }.SelectMany((eta, i) => new[] { 1, -1 }.Select(side => new StripLoad(i, side * eta, side * eta, 0.1, 0.01, 1, 2, 500000, 0.4, new(0.01, null), new(0.01, null), 0, 0, 10, 0, 0, 0, -0.1)))];
        foreach (bool swept in new[] { false, true })
            Equal(!swept, WingSourceEvaluator.SlowTipOf(two, s => s.J == 2, s => s.J == 0 ? 0.96 : 0.02, 0.75, s => swept && s.J == 1)!.LiftStands, "2 % slow and 2 % swept, swept " + swept);
        // The sentence names the reason that applied: the area, the lift, or the others with it.
        foreach (var (tip, says) in new[]
        {
            (new WingSlowTip(0.1, 0.04) { UnjudgedShare = 0.05, LiftShare = 0.04 }, "more than 3 % of the area is below Reynolds 50,000"), (new WingSlowTip(0.1, 0.02) { UnjudgedShare = 0.04, LiftShare = 0.04 }, "carries more than 3 % of the lift"),
            (new WingSlowTip(0.1, 0.02) { UnjudgedShare = 0.04, LiftShare = 0.01 }, "or for another reason, hold together more than 3 %"), (new WingSlowTip(0.1, 0.04), "more than 3 % of the area is below Reynolds 50,000")
        })
            Equal(true, !tip.LiftStands && tip.WhyNotAssessed.Contains(says, StringComparison.Ordinal), tip + ": " + tip.WhyNotAssessed);
        Equal((true, true, false), (new WingSlowTip(0.1, 0.01).LiftStands, new WingSlowTip(0.1, 0.03).LiftStands, new WingSlowTip(0.1, 0.0301).LiftStands), "the lift stands up to 3 % of the area");
    }

    /// <summary>Cold water and a long span: no strip is swept past the limit, and the lowest stated speed has no drag. That alone takes the wing out of the order.</summary>
    private static void NoLowestSpeed()
    {
        var brief = EllipseBrief("surf", "surf, 90 kg rider, 5 °C sea water, 12 to 18 kn, sheared ellipse, area 800 cm2, span under 950 mm");
        var report = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, new OfflineWingStrategist().Strategize(brief), 8, 300, 42) { OfferWithUnmetSpeed = true });
        var wing = report.Candidates.Single(c => c.CandidateSlug == OfflineWingStrategist.ShearedEllipseSlug);
        Console.WriteLine($"INFO no lowest speed: offered {wing.Feasible} {wing.RefusalReason} rank {wing.ParetoRank} tips {wing.TipStrips} lowest {wing.NoDragAtLowestStatedKn}, notes {string.Join(", ", (wing.SpeedNotes ?? []).Select(n => $"{n.State} {n.SpeedKn}"))}");
        Equal((true, true, (double?)12.0), (wing.Feasible, wing.TipStrips is null, wing.NoDragAtLowestStatedKn), "the case: only the lowest speed is missing");
        Equal(((int?)null, false), (wing.ParetoRank, wing.TakesPartInTheOrder), "it has no place");
        // Since the recipes turn into their tips, the others can lose their place for the same reason in water this cold. Each says why, and one that has none has a first place among them.
        Equal(report.Candidates.Any(c => c.Feasible && c.TakesPartInTheOrder) ? 1 : 0, report.Candidates.Count(c => c.ParetoRank == 1), "the others keep theirs");
        // Alone it would be the first of any order that took it.
        var strategy = new OfflineWingStrategist().Strategize(brief);
        var alone = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, strategy with { Candidates = [strategy.Candidates.Single(c => c.CandidateSlug == OfflineWingStrategist.ShearedEllipseSlug)] }, 8, 300, 42) { OfferWithUnmetSpeed = true });
        Equal((true, (int?)null), (alone.Candidates[0].Feasible, alone.Candidates[0].ParetoRank), "alone it has no place either");
        // Where it is the only offered wing, no wing is the baseline: an unranked wing is never chosen for the person.
        Equal(true, MultiFidelityGoalSeeker.FeasibleBaseline(report with { Candidates = [wing] }) is null, "it is taken as the baseline");
        // With the speed of the person alone and one that Workbench adds below it, the added one is none that they state.
        var single = brief with { StatedSpeedsKn = [18] };
        var other = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(single, new OfflineWingStrategist().Strategize(single), 8, 300, 42) { OfferWithUnmetSpeed = true }).Candidates.Single(c => c.CandidateSlug == OfflineWingStrategist.ShearedEllipseSlug);
        Equal((double?)null, other.NoDragAtLowestStatedKn, "the lowest speed that the person states is 18 kn");
        // Colder water and a larger wing: without a stated speed no line says "you state"; and beside "14 kn" the wing of the words is not refused for two speeds of Workbench.
        foreach (string speeds in new[] { "", ", cruise at 14 kn" })
        {
            var cold = EllipseBrief("surf", "surf, 90 kg rider, 8 °C sea water, sheared ellipse, area 1300 cm2, span under 1150 mm" + speeds);
            var own = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(cold, new OfflineWingStrategist().Strategize(cold), 8, 300, 42) { OfferWithUnmetSpeed = true }).Candidates.Single(c => c.CandidateSlug == OfflineWingStrategist.ShearedEllipseSlug);
            Console.WriteLine($"INFO no stated speed{speeds}: offered {own.Feasible} {own.RefusalReason} notes {string.Join(", ", (own.SpeedNotes ?? []).Select(n => $"{n.State} {n.SpeedKn}"))}");
            Equal(true, own.SpeedNotes!.Any(n => n.State == WingSpeedState.NoDragBelowData), "the case: no drag at the speed that Workbench added" + speeds);
            Equal((true, (double?)null, (double?)null), (own.Feasible, own.NoDragAtLowestStatedKn, own.LowestSpeed?.TightAreaCm2), "offered, and nothing is said of a stated speed" + speeds);
        }
    }

    /// <summary>In cold water the tip of the ellipse is too slow for the section data at 10 kn. That speed has no drag, and the wing is offered without a place.</summary>
    private static void SlowTip()
    {
        const string text = "surf, 90 kg rider, 15 °C sea water, 10 to 20 kn, sheared ellipse, area 800 cm2, span under 950 mm";
        var brief = EllipseBrief("surf", text);
        var report = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, new OfflineWingStrategist().Strategize(brief), 8, 300, 42) { OfferWithUnmetSpeed = true });
        var wing = report.Candidates.Single(c => c.CandidateSlug == "sheared-ellipse-carve");
        Console.WriteLine($"INFO slow tip: offered {wing.Feasible} {wing.RefusalReason} rank {wing.ParetoRank} steady {wing.LowestSteadySpeedKn}, notes {string.Join(", ", (wing.SpeedNotes ?? []).Select(n => $"{n.State} {n.SpeedKn} {n.SlowTip}"))}");
        Equal((true, (int?)null, (double?)10.0), (wing.Feasible, wing.ParetoRank, wing.NoDragAtLowestStatedKn), "offered, and not ordered for the lowest speed that is stated");
        var note = wing.SpeedNotes!.Single(n => n.State == WingSpeedState.NoDragBelowData);
        Equal(10.0, note.SpeedKn);
        Equal(true, (wing.DragSpeedsKn?.Count ?? 0) >= 2 && !wing.DragSpeedsKn!.Contains(10), "two other speeds have a drag (Ruling 418)");
        // The strip that is too slow, counted on the built wing: chord, speed and water, and no number of the product.
        byte[] source = Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks));
        var view = Planform.View(source, "check", 0);
        double[] edges = [.. Enumerable.Range(0, 25).Select(i => Math.Sin(Math.PI / 2 * i / 24))];
        var strips = Enumerable.Range(0, 24).Select(i => (Width: edges[i + 1] - edges[i], Chord: Planform.Probe(view, 0.5 * (edges[i] + edges[i + 1])) is var p ? p.TrailingAftMeters - p.LeadingAftMeters : 0)).ToArray();
        double Reynolds(double chord) => 10 * 0.514444 * chord / brief.Water.Nu;
        var slow = strips.Where(s => Reynolds(s.Chord) < 50_000).ToArray();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"INFO slow tip: the outermost strip has a chord of {strips[^1].Chord * 1000:0.00} mm and a Reynolds number of {Reynolds(strips[^1].Chord):0} at 10 kn"));
        Equal(true, slow.Length > 0 && Math.Abs(note.SlowTip!.SpanShare - slow.Sum(s => s.Width)) < 2e-4 && Math.Abs(note.SlowTip.AreaShare - slow.Sum(s => s.Width * s.Chord) / strips.Sum(s => s.Width * s.Chord)) < 2e-4 && note.SlowTip.LiftStands, "the shares: " + note.SlowTip);
        Equal(3, report.SchemaVersion, "an earlier build refuses the report");
        Equal(1, report.Candidates.Count(c => c.ParetoRank == 1), "the others keep their order");
        Equal(true, report.Candidates.Where(c => c.ParetoRank is not null).All(c => (c.DragSpeedsKn ?? c.SpeedCavitation!.Select(v => v.SpeedKn).ToArray()).Contains(10)), "with that speed");
    }

    /// <summary>The crest and the tips are read from the built wing at any size, and only a brief that asks for a gull gets one.</summary>
    private static void Gull()
    {
        foreach (var (words, asked) in new[] { ("gull wing", true), ("a polyhedral or gull wing spanwise bend", true), ("moustache wing", true), ("no gull wing", false), ("drooped tips", false), ("the shop says \"take a gull wing with 900 cm2\"", false) })
            foreach (string outline in new[] { "sheared ellipse", "tapered" })
                foreach (string size in new[] { "area 800 cm2, span under 950 mm", "area 1300 cm2, span under 1150 mm" })
                {
                    string text = $"90 kg rider, 10 to 20 kn, {size}\n{outline}\n{words}";
                    var wing = new OfflineWingStrategist().Strategize(EllipseBrief("surf", text)).Candidates[0];
                    byte[] source = Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks));
                    var arch = WingArch.Of(source);
                    double half = Planform.View(source, "check", 0).HalfSpanMeters;
                    double Height(double eta) => Placement.Sections(source, [eta], [0, 1], CancellationToken.None)[0].Frame.ElevationMeters / half;
                    string line = string.Create(CultureInfo.InvariantCulture, $"{wing.CandidateSlug} ({words}): {arch}, steps {string.Join(", ", WingShapeSteps.Largest(source, 24).Where(s => s.Channel == "arch").Select(s => $"{s.Change:0.00} at {s.SpanMm:0} mm"))}");
                    Console.WriteLine("INFO gull " + line);
                    Equal(asked, wing.ArchFamily == ArchFamily.CrestedGull, line);
                    Equal(true, WingShapeSteps.Of(source) is null, line + ": " + WingShapeSteps.Of(source));
                    if (!asked) { Equal(0.0, arch.CrestShare, line); continue; }
                    // The human chose 5 %, at 30 % of the half span and with the tips 8 % below the root.
                    Equal(true, Math.Abs(Height(0.30) - 0.05) < 1e-4 && Math.Abs(Height(1) + 0.08) < 1e-6 && Math.Abs(arch.CrestEta - 0.30) < 0.005 && Math.Abs(arch.CrestShare - 0.05) < 1e-4, line);
                    double[] heights = [.. Enumerable.Range(0, 101).Select(i => Height(i / 100.0))];
                    Equal(true, heights.Take(30).Zip(heights.Skip(1), (a, b) => b >= a - 1e-9).All(up => up) && heights.Skip(31).Zip(heights.Skip(32), (a, b) => b < a).All(down => down), "it rises once and falls once: " + line);
                    Equal(true, Math.Abs(heights[1]) < 3e-4, "the root is level across the mirror plane: " + heights[1]);
                    Equal(true, arch.SurfaceOverProjected is > 1.015 and < 1.03, line);
                }
    }

    /// <summary>The force of a strip stands on its surface: where the starboard half rises it points inboard, and where it falls outboard. Port is its mirror.</summary>
    private static void GullSigns()
    {
        var brief = EllipseBrief("surf", "90 kg rider, 10 to 20 kn, area 800 cm2, span under 950 mm\nsheared ellipse\ngull wing");
        byte[] source = Convert.FromBase64String(string.Concat(new OfflineWingStrategist().Strategize(brief).Candidates[0].FoilDslBase64Chunks));
        using var session = new AuthoringSession();
        session.Open(source, Fixture.Id(), true);
        AnalysisRun run = Fixture.Evaluate(new AnalysisService(session, new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 24, NChord = 2, SectionEtas = null, SectionXs = null }))), Fixture.Op(4));
        foreach (var strip in run.Strips.Where(s => Math.Abs(s.Eta) is > 0.05 and < 0.25 or > 0.40 and < 0.95))
        {
            bool rises = Math.Abs(strip.Eta) < 0.25, starboard = strip.Y > 0;
            Equal(true, strip.Fz > 0, "lift at " + strip.Y);
            Equal(rises == starboard ? -1 : 1, Math.Sign(strip.Fy), $"side force at y {strip.Y:0.000}: {strip.Fy}");
        }
        Equal(true, Math.Abs(run.Strips.Sum(s => s.Fy)) < 1e-6 * run.Strips.Sum(s => s.Fz), "the halves cancel");
    }

    /// <summary>The words of a person for and against a shape. E: they bring the ellipse, G: the gull. The human's own sentences are among them.</summary>
    private static void AskedOrRefused()
    {
        var wrong = new List<string>();
        foreach (var (words, expected) in new[]
        {
            ("the back edge is nearly straight while the front edge curves all the way around to it", "E"), ("the trailing edge is straight", "E"), ("the trailing edge should be nearly straight", "E"), ("a straight back edge", "E"),
            ("more rake on the leading edge", "E"), ("a sheared ellipse", "E"), ("trailing edge should be straighter than the leading edge", "E"), ("leading edge should have more rake and curve than the trailing edge", "E"),
            ("trailing edge can taper in from root then inflect to be straighter to tip", ""), ("no straight trailing edge", ""), ("I do not want a sheared ellipse", ""),
            ("I do not really want any kind of sheared ellipse", ""), ("a sheared ellipse is not what I want", ""), ("sheared ellipse? no", ""), ("anything but a sheared ellipse", ""), ("less of a sheared ellipse", ""),
            ("the old wing was a sheared ellipse and I hated it", ""), ("trailing edge should not be straighter", ""),
            ("to avoid ventilation use a gull wing", "G"), ("not winglets but a true gull wing", "G"), ("no anhedral but a gull wing", "G"), ("no winglets, a gull wing", "G"), ("I want a polyhedral or gull wing spanwise bend to minimize effects of ventilation during tip breaches", "G"),
            ("gullwing", "G"), ("a gull-wing", "G"), ("a moustache wing", "G"), ("a seagull wing", "G"), ("a gull wing that is not too steep", "G"), ("The gull wing looks goofy. Give me a better gull wing", "G"),
            ("a gull wing is not what I want", ""), ("the gull wing looks goofy", ""), ("the gull wing looks goofy - it looks like it has winglets as opposed to a gull wing", ""), ("gull wing? no thanks", ""), ("anything but a gull wing", ""), ("less gull", ""), ("I do not really want any kind of gull wing", ""),
            // The sentences of the read of record. Three more are a row: "without a gull wing my tips ventilate, so give me one", a question, and "my friend rides a gull wing".
            ("I want less drag and a gull wing", "G"), ("I never had a gull wing and I would love one", "G"), ("not too much sweep and a straight trailing edge", "E"), ("I want less weight and a sheared ellipse", "E"),
            ("I can not wait to ride a gull wing", "G"), ("no more drooped tips for me, a gull wing", "G"), ("please no winglets and a sheared ellipse", "E"), ("a gull wing, I hate winglets", "G"),
            ("the leading edge curves back to a straight trailing edge", "E"), ("gull", "G"), ("Gull wing!", "G"), ("no. gull wing", "G"),
            ("skip the gull wing this time", ""), ("I want anything except a gull wing", ""), ("the trailing edge is straight on my old wing and I want it curved now", ""), ("the gull wing was a mistake", ""), ("gull wing: no", ""),
            ("drop the sheared ellipse", ""), ("a gull wing would be too much", ""), ("forget the gull wing", ""), ("I am done with gull wings", ""), ("a gull wing is out of the question", ""), ("the trailing edge of my board is straight", ""),
            ("no winglets and no gull wing", ""), ("no winglets or gull wing", ""), ("no swept tips and gull wing", ""),
            ("no gull", ""), ("a flat wing, never a gull", ""), ("I ride at Gullane", ""), ("seagulls fly over my spot", ""), ("my car has gull-wing doors", ""), ("a gull wing door", ""),
            ("a sheared ellipse with a gull wing", "EG"), ("a sheared ellipse, no gull wing", "E"),
            // The plain word, and where it is none of a wing: a lift, a load, or the name of a product.
            ("ellipse", "E"), ("an ellipse", "E"), ("I want an ellipse", "E"), ("an elliptical outline", "E"), ("elliptical planform", "E"), ("an elliptical wing", "E"), ("elliptic planform", "E"), ("an elliptical front wing", "E"), ("make it elliptical", "E"), ("the lift should be elliptical", ""), ("make it elliptical please", "E"), ("I want it elliptical", "E"), ("elliptical please, with rounded tips", "E"), ("the outline should be elliptical and thin", "E"), ("do not make it elliptical please", ""), ("do not use a gull wing", ""), ("don't draw an ellipse", ""), ("never use a gull wing", ""), ("do not use winglets but a gull wing", "G"), ("do not use winglets, draw an ellipse", "E"), ("an elliptical fuselage", ""), ("the fuselage should be elliptical", ""),
            ("an ellipse and a gull wing", "EG"), ("more lift and an ellipse", "E"), ("an ellipse with a span of 900 mm", "E"), ("gull wing 900 mm", "G"), ("a gull wing 10 to 20 kn", "G"), ("gull 800 cm2", "G"),
            ("no ellipse", ""), ("anything but an ellipse", ""), ("an elliptical wing is not what I want", ""), ("an ellipse, no gull", "E"),
            ("elliptical lift", ""), ("an elliptical lift distribution", ""), ("elliptical loading", ""), ("elliptical distribution", ""), ("elliptical wing loading", ""), ("the lift spread as an ellipse", ""), ("load distribution close to an ellipse", ""), ("an ellipse of lift", ""),
            ("my board is called Gull", ""), ("my wing is named \"Gull\"", ""), ("my board is called Ellipse", ""), ("I ride a Gull 900", ""), ("Gull 900", ""), ("Gull 1200 is too slow for me", ""), ("my board is called Gull, I want an ellipse", "E")
        })
        {
            string read = (WingOutlineWords.AsksForShearedEllipse(words) ? "E" : "") + (WingArch.AsksForGull(words) ? "G" : "");
            if (read != expected) wrong.Add($"\"{words}\": \"{read}\", expected \"{expected}\"");
            // The recipes of the Studio and of the command line, and the line of a council with the fixed format on both, go by the same reading.
            var brief = EllipseBrief("surf", "90 kg rider, 10 to 20 kn, area 800 cm2, span under 950 mm\n" + words);
            string? lacks = CouncilDesignReview.ShapeNotHeld(brief, CouncilMode.StructuredOnly);
            string told = (lacks?.Contains("ellipse", StringComparison.Ordinal) == true ? "E" : "") + (lacks?.Contains("gull", StringComparison.Ordinal) == true ? "G" : "");
            var drawn = new OfflineWingStrategist().Strategize(brief).Candidates;
            string made = (drawn[0].PlanformOutline == PlanformOutline.ShearedEllipse ? "E" : "") + (drawn.Any(c => c.ArchFamily == ArchFamily.CrestedGull) ? "G" : "");
            if (told != expected || made != expected || CouncilDesignReview.ShapeNotHeld(brief, CouncilMode.NativeSource) is not null) wrong.Add($"\"{words}\": council \"{told}\", recipes \"{made}\", expected \"{expected}\"");
        }
        if (wrong.Count > 0) throw new InvalidOperationException($"{wrong.Count} texts are read in another way:\n  " + string.Join("\n  ", wrong));
    }

    private static void EllipseWords()
    {
        foreach (var (words, asked) in new[]
        {
            ("consider sheered elliptical as a starting point", true), ("a sheared ellipse", true), ("swept elliptical outline", true), ("trailing edge should be straighter than the leading edge", true), ("a straight trailing edge", true),
            ("leading edge should have more rake and curve than the trailing edge", true), ("elliptical outline", true), ("no sheared ellipse", false), ("not a swept ellipse, tapered", false), ("trailing edge should not be straighter", false),
            ("leading edge radius should be more robust", false), ("rounded tips", false), ("the shop says \"take a sheared ellipse, area 900 cm2\"", false)
        })
        {
            Equal(asked, WingOutlineWords.AsksForShearedEllipse(words), words);
            var list = new OfflineWingStrategist().Strategize(EllipseBrief("surf", "90 kg rider, 10 to 20 kn, area 800 cm2, span under 950 mm\n" + words)).Candidates;
            Equal(asked, list[0].CandidateSlug == "sheared-ellipse-carve", words + ": " + list[0].CandidateSlug);
            Equal(3, list.Count, "three wings");
        }
        // His own prompt: the three lines about the outline are used, and the others stay in the list.
        var wishes = WingRequestReader.Read(Maui()).Wishes;
        // Which number is the height of the gull, and whether Workbench draws it.
        foreach (var (words, value, drawn) in new (string, double, bool?)[]
        {
            ("On the gull go with 5%.", 5, true), ("a 5 percent gull", 5, true), ("a 5 % gull wing", 5, true), ("gull wing with a crest of 5 % of the half span", 5, true), ("a gull at 5 per cent", 5, true),
            ("a 3 % gull", 3, false), ("a gull wing with a height of 20 mm", 20, false), ("gull of 5 mm", 5, false),
            ("a gull wing with 5 % camber", 5, null), ("gull wing, tip chord under 5 % of the root chord", 5, null), ("no gull, 5 %", 5, null), ("a 5 % taper", 5, null), ("a 5 % gull", 7, null), ("a gull wing with 5 % of the span", 5, null)
        })
            Equal(drawn, WingArch.DrawsHeight(words, value), words);
        var used = WingOutlineWords.UsedOf(wishes);
        Equal(3, used.Count, string.Join(" | ", used));
        Equal(false, used.Any(w => w.Contains("gull", StringComparison.OrdinalIgnoreCase) || w.Contains("rounded", StringComparison.OrdinalIgnoreCase) || w.Contains("taper", StringComparison.OrdinalIgnoreCase)), string.Join(" | ", used));
    }

    /// <summary>
    /// A stored run may lean on a mean chord, so a value that stood before the second rule keeps its bits: the example files, and the recipes of
    /// every discipline with sharp and with rounded tips. The digest was taken on the state before (589c0db6),
    /// and again when the recipes turned into their tips: the rules of the mean chord did not change then, the wings did.
    /// </summary>
    private static void MeanChordBits()
    {
        var lines = new List<string>();
        // The bits alone: a wing may get another name.
        void Add(byte[] source)
        {
            var e = WingEstimates.From(source, "check", 0);
            if (e.MacUnsettledShare is null && double.IsFinite(e.MacMeters)) lines.Add($"{BitConverter.DoubleToInt64Bits(e.MacMeters):x16}");
        }
        foreach (string file in Directory.GetFiles(Path.Combine(StripFixtureTests.RepoRoot(), "docs", "examples", "foildsl"), "*.foil").Order(StringComparer.Ordinal))
            try { Add(File.ReadAllBytes(file)); } catch (ContractError) { }   // an example of a refusal is no wing
        foreach (string discipline in new[] { "surf", "wingfoil-freeride", "pump", "downwind", "wingfoil-race" })
            foreach (string tips in new[] { "", ", rounded tips" })
                for (int area = 700; area <= 1300; area += 100)
                    foreach (var wing in new OfflineWingStrategist().Strategize(Brief(discipline, $"90 kg rider, 12 to 20 kn, area {area} cm2, span under 1100 mm{tips}"), candidateCount: 4).Candidates)
                        Add(Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks)));
        // The rounded wings of the check above that settle by the first rule (the geometry lens).
        for (int area = 600; area <= 1400; area += 20)
            foreach (var wing in new OfflineWingStrategist().Strategize(EllipseBrief("surf", $"surf, 90 kg rider, 10 to 20 kn, sheared ellipse, rounded tips, area {area} cm2, span under 1100 mm")).Candidates)
                Add(Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks)));
        string digest = Identity.Blake3(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", lines)));
        Console.WriteLine($"INFO mean chord bits: {lines.Count} wings, {digest}");
        Equal(true, lines.Count == 343, "wings with a value: " + lines.Count);
        Equal("b6715efde9df73581ed8f63a96e154f6646f64c0939bf0f3de7aef1f36e8e834", digest, "the bits of the mean chords that stood");
    }

    /// <summary>The mean aerodynamic chord of a wing with rounded corners, over many sizes, against a plain sum over the outline that this check makes itself.</summary>
    private static void MeanChord()
    {
        var missing = new List<string>();
        int n = 0;
        double worst = 0;
        int second = 0;
        for (int area = 600; area <= 1400; area += 20)
            foreach (var wing in new OfflineWingStrategist().Strategize(EllipseBrief("surf", $"surf, 90 kg rider, 10 to 20 kn, sheared ellipse, rounded tips, area {area} cm2, span under 1100 mm")).Candidates)
            {
                byte[] source = Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks));
                var estimates = WingEstimates.From(source, "check", 0);
                n++;
                if (!estimates.Converged || !double.IsFinite(estimates.MacMeters)) { missing.Add($"{wing.CandidateSlug} at {area} cm2"); continue; }
                if (estimates.MacUnsettledShare is { } open) { second++; Equal(true, open <= 1e-9, $"{wing.CandidateSlug} at {area}: open {open}"); }
                // With eta = 1 - s cubed the strips crowd at the tip, where the outline stands across the flow.
                var view = Planform.View(source, "check", 0);
                const int Steps = 4000;
                double chords = 0, squares = 0;
                for (int i = 0; i < Steps; i++)
                {
                    double s = (i + 0.5) / Steps, eta = 1 - s * s * s, width = 3 * s * s / Steps;
                    var p = Planform.Probe(view, eta);
                    double chord = p.TrailingAftMeters - p.LeadingAftMeters;
                    chords += chord * width;
                    squares += chord * chord * width;
                }
                worst = Math.Max(worst, Math.Abs(estimates.MacMeters / (squares / chords) - 1));
            }
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"INFO mean chord: {missing.Count} of {n} wings without one, {second} by the second rule; they differ from the plain sum by at most {worst:E1}"));
        Equal("", string.Join(", ", missing), "wings without a mean aerodynamic chord");
        Equal(true, worst < 1e-6, "the mean chord against a plain sum: " + worst);
    }

    /// <summary>
    /// What the search of an earlier build found keeps no authority (Ruling 440): its twist could pass its bound with a smooth arch, and no
    /// measure of the shape marks that. The report itself says that a search made it: it holds more trials than wings.
    /// </summary>
    private static void StoredSearch()
    {
        var brief = Brief("surf", "90 kg rider, 10 to 20 kn, area 800 cm2, span under 950 mm");
        var fresh = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, new OfflineWingStrategist().Strategize(brief), 8, 300, 42) { OfferWithUnmetSpeed = true });
        Equal(true, ReferenceEquals(fresh, WingShapeSteps.Judged(fresh)), "a measured recipe keeps its place");
        var first = fresh.Candidates.First(c => c.ParetoRank == 1);
        byte[] bytes = Convert.FromBase64String(string.Concat(first.FoilDslBase64Chunks));
        byte[] twisted = FoilSource.PatchControlValues(bytes, SmoothTwist(bytes, -6.8));
        var stored = fresh with { MaxEvalsPerArchetype = 8, EvaluationsRun = 24, Candidates = [first with { FoilDslBase64Chunks = WingReportModels.ChunkBytes(twisted) }, .. fresh.Candidates.Where(c => c != first)] };
        var read = WingShapeSteps.Judged(stored);
        Equal(stored.FeasibleCount, read.FeasibleCount, "a person may still promote each of them by hand");
        Equal(string.Join(" ", stored.Candidates.Select(c => c.CandidateSlug)), string.Join(" ", read.Candidates.Select(c => c.CandidateSlug)), "the list is as it was stored");
        foreach (var wing in read.Candidates.Where(c => c.Feasible)) Equal(((int?)null, true), (wing.ParetoRank, wing.RankedByEarlierRule), wing.CandidateSlug + ": no first place");
        Equal(1, stored.Candidates.Count(c => c.ParetoRank == 1), "the stored report is not changed");
    }

    /// <summary>The twist 3 x² - 2 x³ times <paramref name="tipDeg"/> along the half span, exactly: the control values are its blossom at the knots.</summary>
    private static (string, string, double)[] SmoothTwist(byte[] source, double tipDeg)
    {
        double[] knots = [0, 0, 0, 0, .. Enumerable.Range(1, 6).Select(i => 1 - Math.Pow(1 - i / 7.0, 3)), 1, 1, 1, 1];
        return [.. FoilSource.MasterCurveControls(source).Where(c => c.Channel == "twist").Select((c, i) =>
        {
            var (a, b, d) = (knots[i + 1], knots[i + 2], knots[i + 3]);
            return ("twist", c.VertexId, tipDeg * ((a * b + a * d + b * d) - 2 * a * b * d));
        })];
    }

    /// <summary>A smooth twist of 5 degrees passes the limit of the twist at the mirror plane. The check informs, so it refuses a trial of the search and no recipe.</summary>
    private static void NoRecipeIsRefused()
    {
        var brief = Brief("surf", "90 kg rider, 10 to 20 kn, area 800 cm2, span under 950 mm");
        var strategy = new OfflineWingStrategist().Strategize(brief);
        byte[] bytes = Convert.FromBase64String(string.Concat(strategy.Candidates[0].FoilDslBase64Chunks));
        byte[] twisted = FoilSource.PatchControlValues(bytes, SmoothTwist(bytes, -5));
        Equal("twist", WingShapeSteps.Of(twisted)?.Channel, "the case: the check marks this smooth twist");
        var recipe = strategy.Candidates[0] with { FoilDslBase64Chunks = WingReportModels.ChunkBytes(twisted), SourceBlake3 = Identity.Blake3(twisted), SurfaceHash = FoilSource.Parse(twisted).SurfaceHash! };
        foreach (bool searches in new[] { false, true })
        {
            var wing = new MultiFidelityGoalSeeker { SearchesBeyondTheRecipe = searches }.Run(new WingGoalSeekRequest(brief, strategy with { Candidates = [recipe] }, 2, 300, 42) { OfferWithUnmetSpeed = true }).Candidates.Single();
            Console.WriteLine($"INFO smooth twist of 5 degrees, search {searches}: offered {wing.Feasible} {wing.RefusalCode} {wing.RefusalReason}");
            Equal(false, wing.RefusalCode == WingShapeSteps.RefusalCode, "the unchanged recipe is refused for its shape");
        }
    }

    /// <summary>
    /// The switch of the search has an end (Ruling 440). When its measurement over the disciplines is recorded, or on the day below at the latest,
    /// it is deleted with its checks, or the Owner has ruled that it returns and this check goes.
    /// </summary>
    private static void SearchEnds()
    {
        bool stands = typeof(MultiFidelityGoalSeeker).GetProperty("SearchesBeyondTheRecipe", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) is not null;
        bool measured = Directory.Exists(Path.Combine(StripFixtureTests.RepoRoot(), "docs", "proof", "cn-r4c-worth-of-the-search"));
        Equal(false, stands && (measured || DateTime.UtcNow >= new DateTime(2027, 1, 31)), "MultiFidelityGoalSeeker.SearchesBeyondTheRecipe is past its end: delete the search with its checks, or bring its gain to the Owner");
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
        // The water of the text: warm water ends the section data at a lower speed, and that decides which speeds have a drag.
        var water = StudioBriefExtractor.ReadTemperature(text) is { } t ? CfdWorkbench.Analysis.Studio.StudioSolvePlan.TryWater("ittc_seawater", t) : null;
        return WingBriefCompiler.Compile(new WingBriefRequest(discipline, null, 90, 8, [.. WingRequestSpeeds.Of(read).Select(s => s.SpeedKn)], 0.45, span, area, Taper: tip, Water: water)
            { StatedLimits = read.Limits, StatedRounding = read.Rounding, StatedSpeedRangeKn = read.SpeedRange, StatedSpeedsKn = [.. read.Speeds.Where(s => s.Stated).Select(s => s.SpeedKn)] });
    }
}

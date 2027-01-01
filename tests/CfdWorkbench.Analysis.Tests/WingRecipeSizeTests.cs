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

    /// <summary>2 when the built wing is outside a stated constraint, 1 when it misses a wish or the rounding, else 0.</summary>
    private static int MissedOf(string text, byte[] source)
    {
        var size = WingEstimates.From(source, "check", 0);
        double Actual(WingLimitKind kind) => kind switch
        {
            WingLimitKind.Span => size.OverallSpanMeters * 1000, WingLimitKind.Area => size.AreaSquareMeters * 10_000, WingLimitKind.AspectRatio => size.AspectRatio, WingLimitKind.RootChord => size.RootChordMeters * 1000,
            WingLimitKind.TipChord => size.TipChordMeters * 1000, _ => size.TipChordMeters / size.RootChordMeters * 100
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
        ["Bell brief 2"] = "8S 10.2M 12.7 15 22R", ["Tapered brief 2"] = "8S 9.6M 12.7 15 22R", ["LowSweepHighCamber brief 2"] = "8S 9.4M 12.7 15 22"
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

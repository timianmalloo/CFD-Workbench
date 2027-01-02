using System.Globalization;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// The wings that the recipes draw, and the numbers that they promise. Run it on a build with the old tips and on one with the new, and compare.
/// usage: wings  [prompt.txt] [out folder]   one .foil for each brief, discipline and recipe, and each outline of the catalogue; sizes in sizes.tsv
///        stored  [prompt.txt]                the digest of the twelve wings of a stored council, which no build may change
///        order   [prompt.txt] [out.tsv]     how many recipe wings keep a place in the order of the cards, brief by brief
///        strips  [prompt.txt] [out.tsv] [stop|exact] [brief ...]   (the angle of the product, or that of the exact load) what the strips of each tip that are not judged hold, speed by speed, for order.py
///        trim    [prompt.txt] [out.tsv] [wing.foil ...]   the drag where the product stops its search for the angle, and at the exact load
///        points  [folder before] [folder after] [points.tsv] [wing ...]   the edges of the eight outlines, or of the named wings, for pictures.py
///        numbers [prompt.txt] [out.tsv]     drag, roll and the load at the tip of the recipes of three disciplines, without a search
/// </summary>
internal static class Program
{
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;
    private static readonly string[] Disciplines = ["surf", "wingfoil-freeride", "downwind"];

    private static readonly double[] FixedSpeedsKn = [11, 12, 14];

    private static int Main(string[] args)
    {
        if (args[0] == "points") { Points(args[1], args[2], args[3], args[4..]); return 0; }
        string prompt = File.ReadAllText(args[1]).ReplaceLineEndings(" ");
        if (args[0] == "wings") Wings(prompt, args[2]);
        else if (args[0] == "stored") Stored();
        else if (args[0] == "order") Order(prompt, args[2]);
        else if (args[0] == "trim") Trim(prompt, args[2], args[3..]);
        else if (args[0] == "strips") Strips(prompt, args[2], args[3] == "exact", args[4..]);
        else Numbers(prompt, args[2]);
        return 0;
    }

    private static WingDesignBrief Brief(string discipline, string text, string? words = null)
    {
        var read = WingRequestReader.Read(text);
        double? Middle(WingLimitKind kind) => read.Limits.Where(l => l.Kind == kind).Select(l => (double?)l.Value).Average();
        double area = (Middle(WingLimitKind.Area) ?? 800) / 1e4;
        double span = Math.Min((Middle(WingLimitKind.Span) ?? 901) / 1000 - 0.001, Middle(WingLimitKind.AspectRatio) is { } ar ? Math.Sqrt(area * ar) : 2);
        var water = StudioBriefExtractor.ReadTemperature(text) is { } t ? StudioSolvePlan.TryWater("ittc_seawater", t) : null;
        return WingBriefCompiler.Compile(new WingBriefRequest(discipline, null, 90, 8, [.. WingRequestSpeeds.Of(read).Select(s => s.SpeedKn)], 0.45, span, area,
            Taper: Middle(WingLimitKind.TipChordRatio) / 100 - 0.001, Water: water, RawUserPrompt: words)
        {
            StatedLimits = read.Limits, StatedRounding = read.Rounding, StatedSpeedRangeKn = read.SpeedRange,
            StatedSpeedsKn = [.. read.Speeds.Where(s => s.Stated).Select(s => s.SpeedKn)]
        });
    }

    /// <summary>Both edges of the eight outlines for the human's brief, and how far each half wing is from its old self, for pictures.py.</summary>
    private static void Points(string before, string after, string path, string[] named)
    {
        string[] wings = named.Length > 0 ? named : ["surf-1-SweptInflectedSurf", "surf-2-MoustacheSurf", "surf-3-Tapered", "surf-4-Elliptical", "wingfoil-freeride-1-LowSweepHighCamber", "wingfoil-freeride-3-Bell", "downwind-2-ReflexHighAspect", "wingfoil-race-1-StraightMedian"];
        var lines = new List<string> { "recipe\tline\tinboard_mm\tleading_mm\ttrailing_mm" };
        foreach (string wing in wings)
            foreach (var (line, folder) in new[] { ("before", before), ("after", after) })
            {
                string file = Path.Combine(folder, $"{(named.Length > 0 ? "" : "human-")}{wing}.foil");
                byte[] source = File.ReadAllBytes(file);
                double half = Placement.TipOf(source).HalfSpanMeters * 1e3;
                double[] inboard = [.. Enumerable.Range(0, 601).Select(k => half * (k / 600.0) * (k / 600.0))];
                var placed = Placement.PlacedSections(source, [.. inboard.Select(v => 1 - v / half)], [0.0, 1.0]);
                lines.AddRange(inboard.Select((v, k) => FormattableString.Invariant($"{(named.Length > 0 ? wing : wing.Split('-')[^1])}\t{line}\t{v:0.0000}\t{placed[k].Upper[0].X * 1e3:0.0000}\t{placed[k].Upper[^1].X * 1e3:0.0000}")));
            }
        File.WriteAllText(path, string.Join("\n", lines) + "\n");
    }

    private static void Stored()
    {
        string all = string.Join("\n", Disciplines.SelectMany(d => new OfflineWingStrategist()
            .Strategize(Brief(d, "area 800 cm2, 12 to 18 kn") with { StatedLimits = null }, candidateCount: 4).Candidates).Select(c => c.SourceBlake3));
        Console.WriteLine(Identity.Sha256(System.Text.Encoding.UTF8.GetBytes(all)));
    }

    private static byte[] Bytes(IReadOnlyList<string> chunks) => Convert.FromBase64String(string.Concat(chunks));

    private static void Wings(string prompt, string folder)
    {
        Directory.CreateDirectory(folder);
        var briefs = new (string Name, string Text)[]
        {
            ("human", prompt),
            ("plain", "area 800 cm2, 12 to 18 kn"),
            ("ranges", "area 650 to 800 cm2, span under 950 mm, AR 10 to 12, tip chord under 20 % of the root chord, 12 to 18 kn"),
            ("small", "area 450 cm2, span under 700 mm, 14 to 20 kn"),
            ("large", "area 1500 cm2, span under 1300 mm, 8 to 12 kn"),
            ("narrow", "area 800 cm2, span under 1250 mm, 10 to 16 kn"),
            ("tip-least", "area 800 cm2, tip chord at least 30 mm, 12 to 18 kn"),
            ("radius4", "area 800 cm2, 12 to 18 kn, rounded tip with a radius of 4 mm"),
            ("radius9", "area 800 cm2, 12 to 18 kn, rounded tip with a radius of 9 mm"),
            ("one-corner", "area 800 cm2, 12 to 18 kn, round the leading tip corner"),
        };
        var lines = new List<string> { "name\toutline\tarea_cm2\tspan_mm\troot_mm\ttip_drawn_mm\ttip_flat_mm\tround\tradius_le_mm\tradius_te_mm\trecord_tip_mm\tgave_way" };
        foreach (var (name, text) in briefs)
            foreach (string discipline in new[] { "surf", "wingfoil-freeride", "downwind", "wingfoil-race", "pump" })
            {
                IReadOnlyList<WingStrategyCandidateRecord> wings;
                try { wings = new OfflineWingStrategist().Strategize(Brief(discipline, text), candidateCount: 4).Candidates; }
                catch (ContractError e) { lines.Add($"{name}-{discipline}\trefused {e.Code} {e.Reason}"); continue; }
                int n = 0;
                foreach (var wing in wings)
                {
                    string id = $"{name}-{discipline}-{++n}-{wing.PlanformOutline}";
                    byte[] source = Bytes(wing.FoilDslBase64Chunks);
                    File.WriteAllBytes(Path.Combine(folder, id + ".foil"), source);
                    lines.Add(Size(id, wing.PlanformOutline, source) + $"\t{F(wing.TipChordMeters * 1e3)}\t{string.Join(',', (wing.GaveWay ?? []).Select(g => $"{g.Kind} {g.Relation} {g.Stated.ToString(C)} is {g.Actual.ToString(C)}"))}{(wing.TipStaysSharp ? " SHARP" : "")}");
                }
            }
        foreach (var preset in WingfoilOutlineCatalog.All)
            foreach (double? area in new double?[] { null, 0.09 })
            {
                string id = $"catalogue-{preset.Id}{(area is null ? "" : "-900")}";
                byte[] source = WingfoilOutlineCatalog.SeedFromPreset(preset, overrideAreaM2: area).FoilDslBytes;
                File.WriteAllBytes(Path.Combine(folder, id + ".foil"), source);
                lines.Add(Size(id, preset.Outline, source) + "\t-\tasked " + F((area ?? preset.ReferenceAreaCm2At90Kg / 1e4) * 1e4));
            }
        File.WriteAllText(Path.Combine(folder, "sizes.tsv"), string.Join('\n', lines) + "\n");
    }

    private static string Size(string id, PlanformOutline outline, byte[] source)
    {
        var s = WingEstimates.From(source, "size", 0);
        var corners = TipCornerState.Of(source);
        return string.Join('\t', [id, outline.ToString(), F(s.AreaSquareMeters * 1e4), F(s.SpanMeters * 1e3), F(s.RootChordMeters * 1e3), F(s.TipChordBeforeRoundingMeters * 1e3),
            F(s.TipChordMeters * 1e3), corners?.Shape ?? "-", F((corners?.LeadingRadiusMeters ?? 0) * 1e3), F((corners?.TrailingRadiusMeters ?? 0) * 1e3)]);
    }

    private static (string Name, string Text)[] Briefs(string prompt) =>
    [
            ("human", prompt), ("10 to 20 kn, 800 cm2, 22 C", "90 kg rider, 22 °C sea water, 10 to 20 kn, area 800 cm2"), ("12 to 18 kn, 800 cm2, 15 C", "90 kg rider, 15 °C sea water, 12 to 18 kn, area 800 cm2"),
            ("12 to 18 kn, 800 cm2, 5 C", "90 kg rider, 5 °C sea water, 12 to 18 kn, area 800 cm2"), ("14 to 22 kn, 600 cm2, 15 C", "90 kg rider, 15 °C sea water, 14 to 22 kn, area 600 cm2"),
            ("8 to 14 kn, 1400 cm2, 15 C", "90 kg rider, 15 °C sea water, 8 to 14 kn, area 1400 cm2, span under 1300 mm")
    ];

    private static void Order(string prompt, string path)
    {
        var lines = new List<string> { "brief\tdiscipline\toffered\tin_the_order\tfirst\twhy_not" };
        foreach (var (name, text) in Briefs(prompt))
            foreach (string discipline in new[] { "surf", "wingfoil-freeride", "downwind", "wingfoil-race", "pump" })
            {
                try
                {
                    var brief = Brief(discipline, text);
                    var wings = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, new OfflineWingStrategist().Strategize(brief, candidateCount: 3), 1, 300, 42) { OfferWithUnmetSpeed = true }).Candidates;
                    lines.Add(string.Join("\t", [name, discipline, wings.Count(w => w.Feasible).ToString(C), wings.Count(w => w.Feasible && w.TakesPartInTheOrder).ToString(C), wings.FirstOrDefault(w => w.ParetoRank == 1)?.CandidateSlug ?? "none",
                        string.Join("; ", wings.Where(w => !w.TakesPartInTheOrder).Select(w => $"{w.PlanformOutline} {(w.TipStrips is null ? "slow tip" : "swept tip")}"))]));
                }
                catch (ContractError e) { lines.Add($"{name}\t{discipline}\trefused {e.Code}"); }
            }
        File.WriteAllText(path, string.Join("\n", lines) + "\n");
    }

    /// <summary>What the strips at the very tip that are not judged hold, wing by wing and speed by speed: the numbers behind a choice about the order of the cards.</summary>
    private static void Strips(string prompt, string path, bool exact, string[] only)
    {
        var lines = new List<string> { "brief\tdiscipline\tslug\toutline\toffered\tin_order\trank\tmisses\tvcrit_kn\ttrim_N\tspeed_kn\tdrag_note\td2_N\td4_N\tinduced_N\tqS_N\tarea_cm2"
            + "\talready_n\talready_area\talready_lift\talready_d2_N\tswept_n\tswept_area\tswept_span\tswept_lift\tswept_deg\tswept_d2_N\tswept_d4_N\tslow_n\tslow_area\tslow_span\tslow_lift\tslow_re\tslow_d2_N\tslow_d4_N\tall_n\tall_area\tall_lift\tall_moment\tall_d2_N\tall_d4_N\tworse_d2_N\tworse_d4_N" };
        var method = MultiFidelityGoalSeeker.CreateDefaultTier2Method();
        foreach (var (name, text, own) in Briefs(prompt).Select(b => (b.Name, b.Text, false)).Append(("human, own words", prompt, true)))
            foreach (string discipline in own ? ["surf"] : new[] { "surf", "wingfoil-freeride", "downwind", "wingfoil-race", "pump" })
            {
                if (only.Length > 0 && !only.Contains(name)) continue;
                WingDesignBrief brief;
                IReadOnlyList<WingGoalSeekCandidateResult> wings;
                try
                {
                    brief = Brief(discipline, text, own ? prompt : null);
                    wings = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, new OfflineWingStrategist().Strategize(brief, candidateCount: 3), 1, 300, 42) { OfferWithUnmetSpeed = true }).Candidates;
                }
                catch (ContractError e) { lines.Add($"{name}\t{discipline}\trefused {e.Code}"); continue; }
                foreach (var wing in wings.Where(w => w.Feasible))
                {
                    byte[] source = Bytes(wing.FoilDslBase64Chunks);
                    var size = WingEstimates.From(source, "size", 0);
                    double[] speeds = [.. brief.OperatingTargets.Select(t => t.SpeedKn).Concat((wing.SpeedNotes ?? []).Where(n => n.State == WingSpeedState.Added).Select(n => n.SpeedKn)).Distinct().Order()];
                    var all = WingBriefCompiler.Compile(new WingBriefRequest(discipline, null, 90, 8, speeds, brief.DepthM, brief.MaxSpanM, brief.TargetAreaM2, Water: brief.Water));
                    var asked = WingRequestReader.Read(text) with { Speeds = [.. speeds.Select(v => new WingRequestSpeed(v, true, null))] };
                    var measured = new WingSourceEvaluator().Evaluate(new WingDraftSetup(all, asked), System.Text.Encoding.UTF8.GetString(source), 4, default);
                    var sections = Placement.Sections(source, method.Settings.SectionEtas!, method.Settings.SectionXs!, CancellationToken.None);
                    foreach (var (point, target) in measured.Points.Zip(all.OperatingTargets))
                    {
                        string head = string.Join("\t", [name, discipline, wing.CandidateSlug, wing.PlanformOutline.ToString(), wing.Feasible ? "1" : "0", wing.TakesPartInTheOrder ? "1" : "0", wing.ParetoRank?.ToString(C) ?? "-", wing.Misses.ToString(C),
                            E(wing.CriticalCavitationSpeedKn ?? 0), E(wing.EffectiveDragWithTrimN - wing.WeightedDragN), E(target.SpeedKn)]);
                        if (point.AlphaDeg is not { } alpha) { lines.Add(head + "\tno trim"); continue; }
                        if (exact) alpha = AngleFor(method, sections, target, brief, 1e-6);
                        var op = At(target, brief, alpha);
                        var solved = method.Solve(sections, op, brief.Water, default);
                        var strips = method.Couple(source, sections, solved, op, brief.Water, default);
                        var polars = RunPolarResolver.SectionsAt(source, [.. strips.Select(s => Math.Abs(s.Eta)).Distinct()], default);
                        // A strip under the section data takes the drag at their lower end. Any other missing drag stays missing.
                        double Cd(StripLoad s, int ncrit) => (ncrit == 2 ? s.CdNcrit2 : s.CdNcrit4).Value ?? (Slow(s)
                            ? new NeuralFoilPolarSource(_ => polars[Math.Abs(s.Eta)]).Sample(polars[Math.Abs(s.Eta)].ProfileHash, WingBriefCompiler.AdmittedReMin, ncrit, s.AlphaEff, brief.Water, default)?.Sample.Cd ?? double.NaN : double.NaN);
                        bool Slow(StripLoad s) => s.ReLocal < WingBriefCompiler.AdmittedReMin;
                        double Width(StripLoad s) => solved.Strips[s.J].Dy;
                        double Area(StripLoad s) => s.Chord * Width(s);
                        double q = 0.5 * brief.Water.Rho * target.SpeedMps * target.SpeedMps;
                        double Drag(IEnumerable<StripLoad> of, int ncrit) => q * of.Sum(s => Area(s) * Cd(s, ncrit));
                        double Share(IEnumerable<StripLoad> of, Func<StripLoad, double> what) => of.Sum(what) / strips.Sum(what);
                        double Lift(StripLoad s) => Math.Abs(s.ClLocal) * Area(s);
                        var already = strips.Where(s => s.Provisional).ToArray();
                        var swept = strips.Where(s => !s.Provisional && Math.Abs(solved.Strips[s.J].SweepDeg) > MethodRecord.VlmStrip.Envelope.QuarterChordSweepMaxDeg).ToArray();
                        var slow = strips.Where(Slow).ToArray();
                        double induced = Loads.InducedDrag(strips, brief.Water.Rho, Width).Value ?? double.NaN;
                        // All of them together, and the drag with half their lift, which the rest of the wing then carries, and three times their own drag.
                        var unjudged = already.Concat(swept).Concat(slow).Distinct().ToArray();
                        var gamma = strips.ToDictionary(s => s.J, s => unjudged.Contains(s) ? s.Gamma / 2 : s.Gamma);
                        double hold = strips.Sum(s => s.Gamma * Width(s)) / strips.Sum(s => gamma[s.J] * Width(s));
                        double[] inner = [.. strips.Select(s => s.YLow!.Value)], outer = [.. strips.Select(s => s.YHigh!.Value)], dy = [.. strips.Select(Width)];
                        double Wake(double[] g) => Trefftz.InducedDrag(g, strips.Select(s => Trefftz.Downwash(s.Y, g, inner, outer)).ToArray(), dy, brief.Water.Rho);
                        double lost = Wake([.. strips.Select(s => hold * gamma[s.J])]) - Wake([.. strips.Select(s => s.Gamma)]);
                        double Worse(int ncrit) => induced + lost + Drag(strips, ncrit) + 2 * Drag(unjudged, ncrit);
                        lines.Add(string.Join("\t", [head, point.DragCauses.Count == 0 ? "ok" : string.Join("+", point.DragCauses), E(induced + Drag(strips, 2)), E(induced + Drag(strips, 4)), E(induced), E(q * strips.Sum(Area)), F(size.AreaSquareMeters * 1e4),
                            already.Length.ToString(C), E(Share(already, Area)), E(Share(already, Lift)), E(Drag(already, 2)),
                            swept.Length.ToString(C), E(Share(swept, Area)), E(Share(swept, Width)), E(Share(swept, Lift)), F(swept.Select(s => Math.Abs(solved.Strips[s.J].SweepDeg)).DefaultIfEmpty(0).Max()), E(Drag(swept, 2)), E(Drag(swept, 4)),
                            slow.Length.ToString(C), E(Share(slow, Area)), E(Share(slow, Width)), E(Share(slow, Lift)), F(slow.Select(s => s.ReLocal).DefaultIfEmpty(0).Min()), E(Drag(slow, 2)), E(Drag(slow, 4)),
                            unjudged.Length.ToString(C), E(Share(unjudged, Area)), E(Share(unjudged, Lift)), E(Share(unjudged, s => s.My)), E(Drag(unjudged, 2)), E(Drag(unjudged, 4)), E(Worse(2)), E(Worse(4))]));
                    }
                }
            }
        File.WriteAllText(path, string.Join("\n", lines) + "\n");

        static string E(double v) => double.IsFinite(v) ? v.ToString("0.######", C) : "-";
    }

    private static OperatingPoint At(WingOperatingTarget target, WingDesignBrief brief, double alpha) =>
        new(target.SpeedMps, DisciplinePresets.StandardAtmospherePa, brief.DepthM, DisciplinePresets.RootLeadingEdgeDatum, alpha, brief.LoadN);

    private static double LiftAt(IWingMethod method, IReadOnlyList<SectionSample> sections, WingOperatingTarget target, WingDesignBrief brief, double alpha) =>
        method.Solve(sections, At(target, brief, alpha), brief.Water, default).Forces.Sum(f => Loads.Lift(f.Fx, f.Fz, alpha));

    /// <summary>The bisection of OperatingSearch.FindAlpha, which ends where the lift is within <paramref name="within"/> of the load. The product takes 1 %.</summary>
    private static double AngleFor(IWingMethod method, IReadOnlyList<SectionSample> sections, WingOperatingTarget target, WingDesignBrief brief, double within)
    {
        double low = StudioSolvePlan.MinHoldAlphaDeg, high = StudioSolvePlan.MaxHoldAlphaDeg;
        for (int i = 0; i < 60; i++)
        {
            double middle = (low + high) / 2, off = LiftAt(method, sections, target, brief, middle) / brief.LoadN - 1;
            if (Math.Abs(off) <= within) return middle;
            if (off < 0) low = middle; else high = middle;
        }
        return double.NaN;
    }

    /// <summary>The drag of a wing where the product stops its search for the angle (within 1 % of the load), and where the lift is the load to a part in a million.</summary>
    private static void Trim(string prompt, string path, string[] files)
    {
        var lines = new List<string> { "wing\tspeed_kn\talpha_deg\tlift_over_load\tdrag_n2_N\tdrag_n4_N\texact_alpha_deg\texact_drag_n2_N\texact_drag_n4_N" };
        var method = MultiFidelityGoalSeeker.CreateDefaultTier2Method();
        foreach (string file in files)
        {
            byte[] source = File.ReadAllBytes(file);
            var brief = Brief("surf", prompt);
            var at = WingBriefCompiler.Compile(new WingBriefRequest("surf", null, 90, 8, FixedSpeedsKn, brief.DepthM, brief.MaxSpanM, brief.TargetAreaM2, Water: brief.Water));
            var sections = Placement.Sections(source, method.Settings.SectionEtas!, method.Settings.SectionXs!, CancellationToken.None);
            double area = WingEstimates.From(source, "size", 0).AreaSquareMeters;
            foreach (var target in at.OperatingTargets)
            {
                (double, double) Drag(double alpha)
                {
                    var solved = method.Solve(sections, At(target, brief, alpha), brief.Water, default);
                    var strips = method.Couple(source, sections, solved, At(target, brief, alpha), brief.Water, default);
                    double Of(int ncrit) => (Loads.InducedDrag(strips, brief.Water.Rho, s => solved.Strips[s.J].Dy).Value + Loads.ProfileDrag(strips, brief.Water.Rho, target.SpeedMps, s => solved.Strips[s.J].Dy, ncrit).Value) ?? double.NaN;
                    return (Of(2), Of(4));
                }
                double stop = AngleFor(method, sections, target, brief, 0.01), exact = AngleFor(method, sections, target, brief, 1e-6);
                var (a, b) = Drag(stop);
                var (c, d) = Drag(exact);
                lines.Add(string.Join("\t", [Path.GetFileName(Path.GetDirectoryName(file)) + "/" + Path.GetFileNameWithoutExtension(file), target.SpeedKn.ToString(C), N(stop, "0.0000"), N(LiftAt(method, sections, target, brief, stop) / brief.LoadN, "0.00000"), N(a, "0.000"), N(b, "0.000"), N(exact, "0.0000"), N(c, "0.000"), N(d, "0.000")]));
            }
        }
        File.WriteAllText(path, string.Join("\n", lines) + "\n");
    }

    private static void Numbers(string prompt, string path)
    {
        var lines = new List<string> { "discipline\trecipe\toutline\tarea_cm2\tspan_mm\tspeed_kn\talpha_deg\tdrag_n2_N\tdrag_n4_N\troll_damping\troll_sideslip\tlift_outer10_pct\tload_centre_pct\ttop_cl_outer30\tlowest_steady_kn\tnotes" };
        var method = MultiFidelityGoalSeeker.CreateDefaultTier2Method();
        foreach (string discipline in Disciplines)
        {
            var brief = Brief(discipline, prompt);
            var fixedBrief = WingBriefCompiler.Compile(new WingBriefRequest(discipline, null, 90, 8, FixedSpeedsKn, brief.DepthM, brief.MaxSpanM, brief.TargetAreaM2, Water: brief.Water));
            var fixedRequest = WingRequestReader.Read(prompt) with { Speeds = [.. FixedSpeedsKn.Select(v => new WingRequestSpeed(v, true, null))] };
            var strategy = new OfflineWingStrategist().Strategize(brief, candidateCount: 4);
            var report = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, strategy, 1, 300, 42) { OfferWithUnmetSpeed = true });
            foreach (var wing in strategy.Candidates)
            {
                var found = report.Candidates.Single(c => c.CandidateSlug == wing.CandidateSlug);
                byte[] source = Bytes(wing.FoilDslBase64Chunks);
                var size = WingEstimates.From(source, "size", 0);
                string notes = $"{(found.Feasible ? "offered" : "refused " + found.RefusalCode)}, rank {found.ParetoRank?.ToString(C) ?? "-"}, in the order {found.TakesPartInTheOrder}"
                    + (found.TipStrips is { } tips ? $", tip strips {tips.Count} area {F(100 * tips.AreaShare)} %" : "")
                    + string.Concat((found.SpeedNotes ?? []).Select(n => $", {n.State} {n.SpeedKn.ToString(C)}{(n.SlowTip is { } slow ? $" slow tip {F(100 * slow.AreaShare)} %" : "")}"));
                // The mean drag over the measured speeds, as the card shows it, then each speed with its load.
                lines.Add(Row("mean", double.NaN, found.WeightedDragNcrit2N, found.WeightedDragNcrit4N, found.Proxies.RollDampingClp, found.Proxies.RollSideslipClBeta, null, notes));
                // The same three speeds for both builds, each with its own drag: a mean over other speeds compares nothing.
                var measured = new WingSourceEvaluator().Evaluate(new WingDraftSetup(fixedBrief, fixedRequest), System.Text.Encoding.UTF8.GetString(source), 4, default);
                var sections = Placement.Sections(source, method.Settings.SectionEtas!, method.Settings.SectionXs!, CancellationToken.None);
                foreach (var (point, target) in measured.Points.Zip(fixedBrief.OperatingTargets))
                {
                    if (point.AlphaDeg is not { } alpha) { lines.Add(Row(target.SpeedKn.ToString(C), double.NaN, null, null, null, null, null, "no trim")); continue; }
                    var op = new OperatingPoint(target.SpeedMps, DisciplinePresets.StandardAtmospherePa, brief.DepthM, DisciplinePresets.RootLeadingEdgeDatum, alpha, brief.LoadN);
                    var half = method.Couple(source, sections, method.Solve(sections, op, brief.Water, default), op, brief.Water, default).Where(s => s.Y >= 0).ToArray();
                    double Lift(StripLoad s) => s.ClLocal * s.Chord * (s.YHigh!.Value - s.YLow!.Value);
                    double all = half.Sum(Lift);
                    var load = (100 * half.Where(s => s.Eta >= 0.9).Sum(Lift) / all, 100 * half.Sum(s => Lift(s) * s.Eta) / all, half.Where(s => s.Eta >= 0.7 && !s.Provisional).Max(s => s.ClLocal));
                    lines.Add(Row(target.SpeedKn.ToString(C), alpha, point.DragNcrit2Newtons, point.DragNcrit4Newtons, null, null, load, string.Join(", ", point.DragCauses)));
                }

                string Row(string speed, double alpha, double? d2, double? d4, double? roll, double? slip, (double Outer, double Centre, double Cl)? load, string note) => string.Join('\t',
                    [discipline, wing.CandidateSlug, wing.PlanformOutline.ToString(), F(size.AreaSquareMeters * 1e4), F(size.SpanMeters * 1e3), speed, N(alpha, "0.000"), N(d2, "0.000"), N(d4, "0.000"), N(roll, "0.0000"), N(slip, "0.0000"),
                        N(load?.Outer, "0.000"), N(load?.Centre, "0.000"), N(load?.Cl, "0.0000"), N(found.LowestSteadySpeedKn, "0.0"), note]);
            }
        }
        File.WriteAllText(path, string.Join('\n', lines) + "\n");
    }

    private static string N(double? v, string format) => v is { } x && double.IsFinite(x) ? x.ToString(format, C) : "-";
    private static string F(double v) => v.ToString("0.00", C);
}

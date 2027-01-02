using System.Globalization;
using System.Reflection;
using System.Text;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Analysis.Results;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// CN r3e, Ruling 425: a wing drag above the checked Reynolds range is computed, flagged and never taken for a checked one
/// (docs/design/section-reynolds-range.md, sections 8 and 12). The wing is a made one of the human's kind, not a file of a person.
/// </summary>
internal static class FlaggedDragTests
{
    private const double LoadN = 90 * 9.80665; // a rider of 90 kg, on the front wing alone
    private static readonly WaterRecord Salt22 = WaterTable.At(22, OperatingPoints.SaltSalinityGPerKg);
    private static readonly Lazy<byte[]> Made = new(() => Accepted(OwnersKindOfWing()));
    private static byte[] Wing => Made.Value;
    /// <summary>The made wing of the human's kind, for the checks of the local verdict (ST r6).</summary>
    internal static byte[] MadeWing => Made.Value;
    internal static byte[] MadeWingWithRoot(double rootMm) => Accepted(OwnersKindOfWing(rootMm));
    private static readonly Dictionary<double, AnalysisRun?> Runs = [];

    internal static void Run()
    {
        Check("FlaggedDrag_OwnersWing_18And20KnFlagged_26KnNone", OwnersWing);
        Check("FlaggedDrag_OwnersWing_16KnIsTodaysDragBitForBit", CheckedIsTodays);
        Check("FlaggedDrag_CheckedDragIsThatOfMain_ByItsBits", MainBits);
        Check("FlaggedDrag_OneStripAboveTheLimitFlagsTheWing", OneStrip);
        Check("FlaggedDrag_BoundIsRe1500000", Bound);
        Check("FlaggedDrag_OtherRefusalsStay", OtherRefusals);
        Check("FlaggedDrag_IsInducedPlusEveryStripFromTheOneNetwork", IndependentSum);
        Check("FlaggedDrag_WordsNeverClaim", Words);
        Check("FlaggedDrag_RangeTextsNameTheCheckedRange", RangeTexts);
        Check("FlaggedDrag_TypeHasNoWayToACheckedValue", NoConversion);
        Check("FlaggedDrag_ReadersOfAWingDragStillRefuse", ReadersRefuse);
        Check("FlaggedDrag_OnlyNamedFilesHoldTheType", OnlyNamedFiles);
    }

    private static void OwnersWing()
    {
        RunReference reference = At(16)!.Reference;
        Console.WriteLine(FormattableString.Invariant($"FLAGGED-DRAG wing: area {reference.SRef * 1e4:0.0} cm2, span {reference.BRef * 1000:0} mm, aspect ratio {reference.BRef * reference.BRef / reference.SRef:0.00}"));
        foreach (double knots in new[] { 10, 13.5, 16, 17, 18, 20, 25, 26 })
        {
            string line = At(knots) is not { } run ? "none (no angle from -4 to 10 degrees carries the load)" : WingSpeedDrag.Of(run, Wing) switch
            {
                WingSpeedDrag.Checked c => Row("checked", c.DragNcrit2.Value!.Value, c.DragNcrit4.Value!.Value, c.HighestReynolds, run, ""),
                WingSpeedDrag.Flagged f => Row("flagged", f.Drag.DragNcrit2N, f.Drag.DragNcrit4N, f.HighestReynolds, run,
                    FormattableString.Invariant($", {f.Drag.StripsAboveLimit} of {run.Strips.Count} strips above, {f.Drag.FlagCodes}")),
                WingSpeedDrag.None n => FormattableString.Invariant($"none ({n.Reason}), Re {n.HighestReynolds:0}, alpha {run.Op.AlphaDeg:0.00}"),
                _ => throw new InvalidOperationException("an unknown case")
            };
            Console.WriteLine(FormattableString.Invariant($"FLAGGED-DRAG {knots} kn: {line}"));
        }
        foreach (double knots in new[] { 18.0, 20.0 })
        {
            var flagged = Flagged(At(knots)!, $"{knots} kn");
            Equal(true, flagged.HighestReynolds is > 1_000_000 and <= 1_500_000 && flagged.StripsAboveLimit > 0, $"{knots} kn: Re and strips");
            Equal(true, StripFlags.Has(flagged.FlagCodes, "ANA-POLAR-RE-ABOVE-CHECKED"), $"{knots} kn: the code");
            Equal(true, StripFlags.Has(flagged.FlagCodes, StripFlags.SectionUnvalidated), $"{knots} kn: the flag of a section that is not NACA 0012 stays beside it");
            Equal(true, flagged.DragNcrit2N > flagged.DragNcrit4N && flagged.DragNcrit4N > Loads.InducedDrag(At(knots)!).Value!.Value,
                $"{knots} kn: Ncrit 2 above Ncrit 4 above the induced drag");
        }
        AnalysisRun fast = At(26)!;
        Equal(true, WingSpeedDrag.Of(fast, Wing) is WingSpeedDrag.None { Reason: "ANA-POLAR-RE-ABOVE-BOUND", HighestReynolds: > 1_500_000 }, "26 kn has no value and names its Re");
    }

    private static string Row(string state, double n2, double n4, double re, AnalysisRun run, string rest) =>
        FormattableString.Invariant($"{state} {n2:0.00} / {n4:0.00} N, Re {re:0}, alpha {run.Op.AlphaDeg:0.00}, induced {Loads.InducedDrag(run).Value:0.00} N{rest}");

    private static void CheckedIsTodays()
    {
        AnalysisRun run = At(16)!;
        StripValue two = Loads.WingDrag(run, 2), four = Loads.WingDrag(run, 4);
        Console.WriteLine("FLAGGED-DRAG 16 kn, Loads.WingDrag: " + two.Value!.Value.ToString("R", CultureInfo.InvariantCulture) + " / " + four.Value!.Value.ToString("R", CultureInfo.InvariantCulture));
        // The values of main at 94873dbd. Relative 1e-9: the last bit of Math.Cos may differ per OS (Ruling 157).
        Near(Main16Ncrit2, two.Value!.Value, "Ncrit 2 of main");
        Near(Main16Ncrit4, four.Value!.Value, "Ncrit 4 of main");
        if (WingSpeedDrag.Of(run, Wing) is not WingSpeedDrag.Checked at16) throw new InvalidOperationException("16 kn is not checked: " + WingSpeedDrag.Of(run, Wing));
        Equal(BitConverter.DoubleToInt64Bits(two.Value!.Value), BitConverter.DoubleToInt64Bits(at16.DragNcrit2.Value!.Value), "Ncrit 2, bit for bit");
        Equal(BitConverter.DoubleToInt64Bits(four.Value!.Value), BitConverter.DoubleToInt64Bits(at16.DragNcrit4.Value!.Value), "Ncrit 4, bit for bit");
        Equal(false, StripFlags.Has(at16.DragNcrit2.FlagCode, FlaggedSectionDrag.Code) || StripFlags.Has(at16.DragNcrit4.FlagCode, FlaggedSectionDrag.Code), "no flag");
    }

    private const double Main16Ncrit2 = 29.780713558161274, Main16Ncrit4 = 27.045335217064196;

    /// <summary>
    /// The checked drag did not move in its last bit. (1) A sum with given strip edges has no cosine, so its bits hold on every system; the expected values
    /// are main's formula worked in another language. (2) Whole runs, taken on main at 94873dbd by the reader of record on Windows ARM64: by bits there,
    /// within 1e-9 elsewhere, because the last bit of a cosine may differ (Ruling 157).
    /// </summary>
    private static void MainBits()
    {
        AnalysisRun at16 = At(16)!;
        StripLoad[] given = [.. Enumerable.Range(0, 16).Select(i => at16.Strips[i] with
        {
            Chord = 0.115 - 0.0053 * i, YLow = 0, YHigh = 0.021 + 0.0007 * i, Gamma = 0.31 - 0.017 * i, DownwashTrefftz = -(0.11 + 0.003 * i),
            CdNcrit2 = new((0.0071 + 0.00013 * i) * 1.0, null), CdNcrit4 = new((0.0071 + 0.00013 * i) * 0.875, null)
        })];
        AnalysisRun sum = at16 with { Strips = given, Water = at16.Water with { Rho = 1022.7 }, Op = at16.Op with { Speed = 8.23 } };
        Bits(13.107215278258087, Loads.WingDrag(sum, 2), "the given strips, Ncrit 2");
        Bits(12.062948376725828, Loads.WingDrag(sum, 4), "the given strips, Ncrit 4");

        bool sameSystem = OperatingSystem.IsWindows() && System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64;
        byte[] basic = Accepted(FoilSource.NewDefault());
        foreach ((string name, byte[] source, double celsius, double knots, double alpha, double two, double four) in new[]
                 {
                     ("made", Wing, 22.0, 10.0, 3.0, 14.045645484908096, 13.135469329180856), ("made", Wing, 22, 16.9, 1, 27.223993165360795, 24.19037510981611),
                     ("made", Wing, 22, 16.9, 3, 38.17356975142748, 35.212667591194545), ("made", Wing, 30, 8, 3, 9.020162996197412, 8.450629239015244),
                     ("default", basic, 22, 13.5, 3, 27.920118389676357, 24.80773609208165), ("default", basic, 5, 20, 3, 61.85399981057536, 54.9655899467127)
                 })
        {
            using var session = new AuthoringSession();
            session.Open(source, Guid.NewGuid().ToString("D"), false);
            AnalysisRun run = new AnalysisService(session, new ProductWingMethod()).EvaluateAsync(OperatingPoints.Custom(knots * DisciplinePresets.KnotsToMps, alpha, 0.5),
                WaterTable.At(celsius, OperatingPoints.SaltSalinityGPerKg), Tier.VlmStrip, new Scope.Wing(), CancellationToken.None).GetAwaiter().GetResult();
            foreach ((double expected, StripValue actual, string ncrit) in new[] { (two, Loads.WingDrag(run, 2), "Ncrit 2"), (four, Loads.WingDrag(run, 4), "Ncrit 4") })
            {
                string what = FormattableString.Invariant($"{name} wing, {celsius} °C, {knots} kn, {alpha} degrees, {ncrit}");
                if (sameSystem) Bits(expected, actual, what); else Near(expected, actual.Value!.Value, what);
            }
        }
    }

    private static void Bits(double expected, StripValue actual, string what)
    {
        if (actual.Value is not { } value || BitConverter.DoubleToInt64Bits(value) != BitConverter.DoubleToInt64Bits(expected))
            throw new InvalidOperationException(FormattableString.Invariant($"{what}: expected {expected:R} of main bit for bit, actual {actual.Value:R} {actual.UnavailableReason}"));
    }

    private static void OneStrip()
    {
        AnalysisRun run = At(16)!;
        int middle = run.Strips.Count / 2;
        var flagged = Of(run, With(run, middle, s => s with { ReLocal = 1_000_001, CdNcrit2 = Outside, CdNcrit4 = Outside })) as WingSpeedDrag.Flagged
            ?? throw new InvalidOperationException("one strip above the limit did not flag the wing");
        Equal(1, flagged.Drag.StripsAboveLimit, "one strip");
        Equal(1_000_001.0, flagged.Drag.HighestReynolds, "its Re");
        Equal(true, Of(run, With(run, middle, s => s with { ReLocal = 1_000_000 })) is WingSpeedDrag.Checked, "Re 1,000,000 itself is inside");
    }

    private static void Bound()
    {
        AnalysisRun run = At(16)!;
        WingSpeedDrag at(double re) => Of(run, With(run, run.Strips.Count / 2, s => s with { ReLocal = re, CdNcrit2 = Outside, CdNcrit4 = Outside }));
        Equal(true, at(1_500_000) is WingSpeedDrag.Flagged, "Re 1,500,000 has a flagged value");
        Equal(true, at(1_500_001) is WingSpeedDrag.None { Reason: "ANA-POLAR-RE-ABOVE-BOUND" }, "Re 1,500,001 has none");
    }

    private static void OtherRefusals()
    {
        AnalysisRun run = At(20)!;
        int above = run.Strips.Count / 2;
        Equal(true, Of(run, run.Strips) is WingSpeedDrag.Flagged, "the wing as it is");
        Equal(true, Of(run, With(run, 0, s => s with { ReLocal = 49_999, CdNcrit2 = Outside, CdNcrit4 = Outside })) is WingSpeedDrag.None
            { Reason: "ANA-PROFILE-DRAG-MISSING-CD:ANA-POLAR-RE-OUTSIDE" }, "a strip under 50,000 still refuses the wing");
        foreach (double alpha in new[] { 14.6, -12.1 })
            Equal(true, Of(run, With(run, above, s => s with { AlphaEff = alpha })) is WingSpeedDrag.None
                { Reason: "ANA-PROFILE-DRAG-MISSING-CD:ANA-POLAR-ALPHA-OUTSIDE" }, $"a strip above the limit at {alpha} degrees has no value");
        Equal(true, WingSpeedDrag.Of(run, Accepted(OwnersKindOfWing(rootMm: 114))) is WingSpeedDrag.None { Reason: "ANA-POLAR-REVISION-MISMATCH" }, "another wing's source");
        Equal(true, WingSpeedDrag.Of(run with { Settings = run.Settings with { Polar = null } }, Wing) is WingSpeedDrag.None, "a run without a polar");
        Equal(true, WingSpeedDrag.Of(run with { Settings = run.Settings with { Polar = new RunPolar("another", "1", "x") } }, Wing) is WingSpeedDrag.None
            { Reason: "ANA-POLAR-METHOD-MISMATCH" }, "a run of another network");
        Equal(true, WingSpeedDrag.Of(run with { Settings = run.Settings with { Polar = run.Settings.Polar! with { Version = "another" } } }, Wing) is WingSpeedDrag.None
            { Reason: "ANA-POLAR-METHOD-MISMATCH" }, "a run of another version of the network");
    }

    /// <summary>The sum written out again from the network's own predictions, not through the coupler or Loads.ProfileDrag.</summary>
    private static void IndependentSum()
    {
        AnalysisRun run = At(20)!;
        var flagged = Flagged(run, "20 kn");
        double q = 0.5 * run.Water.Rho * run.Op.Speed * run.Op.Speed;
        double[] etas = run.Strips.Select(s => Math.Abs(s.Eta)).Distinct().ToArray();
        var fits = RunPolarResolver.SectionsAt(Wing, etas).ToDictionary(p => p.Key, p => CstFit.Fit(p.Value).Parameters);
        foreach (int ncrit in new[] { 2, 4 })
        {
            double sum = Loads.InducedDrag(run).Value!.Value;
            foreach (StripLoad s in run.Strips)
                sum += q * s.Chord * (s.YHigh!.Value - s.YLow!.Value) *
                    NeuralFoilNetwork.FromEmbedded().Predict(fits[Math.Abs(s.Eta)], s.AlphaEff, s.ReLocal, ncrit).Cd;
            Near(sum, ncrit == 2 ? flagged.DragNcrit2N : flagged.DragNcrit4N, $"Ncrit {ncrit}");
        }
    }

    private static void Words()
    {
        var flagged = Flagged(At(20)!, "20 kn");
        string line = Labels.FlaggedWingDrag(20, flagged), basis = Labels.FlaggedDragBasis, none = Labels.NoDragAboveBound(26, 1_533_000);
        Console.WriteLine("FLAGGED-DRAG words: " + line + " | " + basis + " | " + none);
        foreach (string part in new[] { "N, computed, not validated", "a more and a less disturbed inflow (Ncrit 2 and 4); they are not an error band", FormattableString.Invariant($"front wing drag {flagged.DragNcrit2N:0.0} N or {flagged.DragNcrit4N:0.0} N,"), "above 1,000,000, where the checked data ends",
                     "The verdict and targets do not use it.", "At 20 kn", flagged.HighestReynolds.ToString("#,0", CultureInfo.InvariantCulture) })
            Equal(true, line.Contains(part, StringComparison.Ordinal), "the line holds: " + part);
        foreach (string part in new[] { "NACA 0012", "one section only", "37 of 39", "1.2 %", "not with a measurement", "The points are at angles from −6° to 6°.", "No error is known for another section, and none for the wing drag." })
            Equal(true, basis.Contains(part, StringComparison.Ordinal), "the explanation holds: " + part);
        Equal(false, line.Contains("between", StringComparison.Ordinal), "no range: it reads as a band");
        Equal("No drag at 26 kn: Reynolds number 1,533,000 is above 1,500,000, where the calculation stops.", none, "above the bound");
        foreach (string text in new[] { line, basis, none, Labels.BracketInside, Labels.BracketOutsideAlpha(7), Labels.BracketOutsideRe(1.2e6), Labels.BracketOutsideNcrit(1),
                     Labels.BracketOutsideFamily, Labels.PolarSurrogate })
            foreach (string claim in new[] { "validated", "verified", "accurate", "within tolerance" })
                Equal(false, text.Replace("not validated", "", StringComparison.OrdinalIgnoreCase).Contains(claim, StringComparison.OrdinalIgnoreCase), $"'{claim}' in: {text}");
    }

    /// <summary>The code of a strip outside the checked range is no matter of the training range, and the assistant's corpus names the same limits.</summary>
    private static void RangeTexts()
    {
        Equal("Unavailable — Re is outside the checked range of the section drag (5 × 10⁴ to 10⁶)", Labels.UnavailableBecause("ANA-POLAR-RE-OUTSIDE"), "the strip's reason");
        string body = Core.Assistant.KnowledgeRetriever.LoadEmbedded().Entries.Single(e => e.Body.Contains("polar Reynolds", StringComparison.Ordinal)).Body;
        var range = System.Text.RegularExpressions.Regex.Match(body, @"polar Reynolds [a-z]+ \((\S+) to (\S+)\)");
        Equal(NeuralFoilPolarSource.ReynoldsMin, double.Parse(range.Groups[1].Value, CultureInfo.InvariantCulture), "the corpus, lower end");
        Equal(NeuralFoilPolarSource.ReynoldsMax, double.Parse(range.Groups[2].Value, CultureInfo.InvariantCulture), "the corpus, upper end");
    }

    private static void NoConversion()
    {
        Type type = typeof(FlaggedSectionDrag);
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        Equal(0, type.GetMethods(all).Count(m => m.Name is "op_Implicit" or "op_Explicit"), "no conversion operator");
        Equal(0, type.GetProperties(all).Count(p => p.PropertyType == typeof(StripValue)), "no StripValue in it");
        Equal(0, type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).Length, "made only by the Analysis project");
        Equal(0, typeof(WingSpeedDrag.Flagged).GetProperties(all).Count(p => p.PropertyType == typeof(StripValue)), "none in its case either");
        var stored = typeof(AnalysisRun).Assembly.GetTypes().Concat(type.Assembly.GetTypes())
            .Where(t => t != type && t != typeof(WingSpeedDrag.Flagged) && !t.Name.Contains('<', StringComparison.Ordinal))
            .Where(t => t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Any(p => p.PropertyType == type || typeof(WingSpeedDrag).IsAssignableFrom(p.PropertyType)))
            .Select(t => t.Name).ToArray();
        Equal("StudioFlaggedSpeed", string.Join(", ", stored), "no record, row or view model stores it; the flagged line beside the local verdict holds it while it is shown");
    }

    /// <summary>The human's wing at 20 kn through the readers of a wing drag in the Analysis project. The optimizer and the goal seeker have their own checks for a point without section drag.</summary>
    private static void ReadersRefuse()
    {
        AnalysisRun run = At(20)!;
        Flagged(run, "20 kn");
        foreach (int ncrit in new[] { 2, 4 })
        {
            Equal(null, Loads.WingDrag(run, ncrit).Value, "Loads.WingDrag");
            Equal(null, Loads.ProfileDrag(run, ncrit).Value, "Loads.ProfileDrag");
            Equal(null, Loads.TotalDrag(run, ncrit).Value, "Loads.TotalDrag");
        }
        Equal(true, run.Strips.Any(s => s.CdNcrit2.UnavailableReason == "ANA-POLAR-RE-OUTSIDE"), "the strip keeps no value and its code");
        AnalysisViewModel view = AnalysisProjection.Build(run, ProjectionTests.Current(run), Units.Metric);
        Equal(true, view.WingDragNcrit2?.Value is null && view.WingDragNcrit4?.Value is null, "the Analysis view");
        Equal(true, ProjectionTests.Cell(view, "Wing result", Labels.WingDragLabel).Value.StartsWith("Unavailable", StringComparison.Ordinal), "its row");
        var local = StudioOrchestrator.EvaluateLocal(new StudioLocalRequest(Wing, "made", run.Op.Speed, run.Op.AlphaDeg, Salt22.Rho) { WaterTempC = 22, DepthRefMeters = 0.5 });
        Equal(true, local.TotalCd is null && local.TotalDragNewtons is null && local.GlideLd is null && local.DragNotAssessed is not null, "the Studio's local estimate");

        using var session = Opened();
        var method = new ProductWingMethod();
        var preview = SweepSchedule.BuildCartesian(session, method, SweepRecords.TierVlmStrip, SweepSchedule.ParseSpeeds("16, 20", SweepSpeedUnit.Knots),
            SweepSchedule.ParseAngles("2"), Salt22, 0.5);
        var service = new SweepService(session, method);
        service.RunAsync(service.Queue(preview, "readers").Id, CancellationToken.None).GetAwaiter().GetResult();
        var rows = SweepProjection.Project(session, session.ReadExperiments().Single(), method).Cases;
        Equal(true, rows[0].WingDragNcrit2N is > 0, "the sweep has a drag at 16 kn");
        Equal(true, rows[1] is { WingDragNcrit2N: null, WingDragNcrit4N: null, CdWingNcrit2: null, CdWingNcrit4: null, LdWingNcrit2: null, LdWingNcrit4: null }, "and none at 20 kn");
    }

    // The local app record's list of the product's codes: it holds the code as a text and gives no value.
    private const string CodeList = "CfdWorkbench.Persistence/AppRecordCodes.cs";

    // A file that is not here must not name the type. The Studio's local verdict shows it beside the checked one (ST r6).
    private static readonly string[] MayHoldIt =
    [
        "CfdWorkbench.Analysis/FlaggedSectionDrag.cs", "CfdWorkbench.Analysis/IPolarSource.cs", "CfdWorkbench.Analysis/Labels.cs", "CfdWorkbench.Analysis/StripCoupler.cs", "CfdWorkbench.Cli/FlaggedDragOutput.cs",
        "CfdWorkbench.Cli/ResultsVerb.cs", "CfdWorkbench.Cli/SweepVerb.cs", "CfdWorkbench.Analysis/Studio/StudioVerdictScreens.cs", "CfdWorkbench.Analysis/Studio/StudioOrchestrator.cs",
        CodeList
    ];

    // The type, its codes, and each member that gives its value under another name.
    private static readonly string[] Names = [nameof(FlaggedSectionDrag), nameof(WingSpeedDrag), "ANA-POLAR-RE-ABOVE", nameof(StripCoupler.ProfileCdAboveChecked),
        nameof(PolarResult.CodeApartFromReynolds), "FlaggedDragOutput"];

    private static void OnlyNamedFiles()
    {
        string src = Path.Combine(StripFixtureTests.RepoRoot(), "src");
        string obj = Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar;
        string[] holders = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories).Where(path => !path.Contains(obj, StringComparison.Ordinal))
            .Where(path => File.ReadAllText(path) is var text && Names.Any(name => text.Contains(name, StringComparison.Ordinal)))
            .Select(path => Path.GetRelativePath(src, path).Replace(Path.DirectorySeparatorChar, '/')).Order(StringComparer.Ordinal).ToArray();
        Equal(string.Join("\n", MayHoldIt.Order(StringComparer.Ordinal)), string.Join("\n", holders), "the files that name the flagged drag");
        // A whole quoted code that begins with the flagged code is a text of the list, like the code itself.
        string list = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(Path.Combine(src, CodeList)), "\"ANA-POLAR-RE-ABOVE(-[A-Z]+)*\"", "");
        Equal("", string.Join(", ", Names.Where(name => list.Contains(name, StringComparison.Ordinal))), "the code list names only the code's text");
    }

    private static readonly StripValue Outside = new(null, "ANA-POLAR-RE-OUTSIDE");

    private static WingSpeedDrag Of(AnalysisRun run, IReadOnlyList<StripLoad> strips) =>
        WingSpeedDrag.Of(strips, run.Water, run.Op.Speed, Wing, s => s.YHigh!.Value - s.YLow!.Value);

    private static StripLoad[] With(AnalysisRun run, int at, Func<StripLoad, StripLoad> change) => run.Strips.Select((s, i) => i == at ? change(s) : s).ToArray();

    private static FlaggedSectionDrag Flagged(AnalysisRun run, string what) => WingSpeedDrag.Of(run, Wing) is WingSpeedDrag.Flagged f ? f.Drag
        : throw new InvalidOperationException(what + " has no flagged drag: " + WingSpeedDrag.Of(run, Wing));

    private static void Near(double expected, double actual, string what)
    {
        if (!(Math.Abs(actual - expected) <= 1e-9 * Math.Abs(expected)))
            throw new InvalidOperationException(FormattableString.Invariant($"{what}: expected {expected:R}, actual {actual:R}"));
    }

    internal static AuthoringSession Opened()
    {
        var session = new AuthoringSession();
        session.Open(Wing, Guid.NewGuid().ToString("D"), false);
        return session;
    }

    /// <summary>The source as a session holds it, with its point ids.</summary>
    private static byte[] Accepted(byte[] source)
    {
        using var session = new AuthoringSession();
        session.Open(source, Guid.NewGuid().ToString("D"), true);
        return session.Snapshot().Source;
    }

    /// <summary>The product's run at the angle that carries the load, or null when no angle from −4° to 10° does. The same search and bracket as the Studio's verdict.</summary>
    private static AnalysisRun? At(double knots)
    {
        if (Runs.TryGetValue(knots, out AnalysisRun? known)) return known;
        double speed = knots * DisciplinePresets.KnotsToMps;
        var method = new ProductWingMethod();
        var sections = Placement.Sections(Wing, method.Settings.SectionEtas!, method.Settings.SectionXs!, CancellationToken.None);
        double qS = 0.5 * Salt22.Rho * speed * speed * method.Reference(Wing).SRef;
        SearchResult found = OperatingSearch.FindAlpha(alpha => new StripValue(method.Solve(sections, OperatingPoints.Custom(speed, alpha, 0.5), Salt22, CancellationToken.None)
            .Forces.Sum(f => Loads.Lift(f.Fx, f.Fz, alpha)) / qS, null), LoadN / qS, -4, 10, "test");
        if (found.Value is not { } solved) return Runs[knots] = null;
        using var session = Opened();
        AnalysisRun run = new AnalysisService(session, method).EvaluateAsync(OperatingPoints.Custom(speed, solved, 0.5), Salt22, Tier.VlmStrip, new Scope.Wing(), CancellationToken.None)
            .GetAwaiter().GetResult();
        if (run.Outcome is not RunOutcome.Completed) throw new InvalidOperationException($"{knots} kn did not complete: {run.Outcome}");
        return Runs[knots] = run;
    }

    /// <summary>Root 115 mm, tip 20 % of it, span 838 mm, area about 780 cm², aspect ratio about 9, one cambered section.</summary>
    private static byte[] OwnersKindOfWing(double rootMm = 115)
    {
        const string knots = "knots [0, 0, 0, 0, 0.25, 0.5, 0.75, 1, 1, 1, 1]";
        double[] eta = [0, 1 / 12.0, 0.25, 0.5, 0.75, 11 / 12.0, 1], chord = [rootMm, rootMm, 113, 107, 88, 50, 23];
        string Curve(Func<int, double> value) => "cv { degree 3 " + knots + " points [" +
            string.Join(", ", eta.Select((e, i) => string.Create(CultureInfo.InvariantCulture, $"({e:0.######}, {value(i):0.######})"))) + "] }";
        const string section = " cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.3333333333333333, 0.6666666666666666, 1, 1, 1, 1, 1, 1] points [";
        return Encoding.UTF8.GetBytes("foildsl \"4.3\"\nfoil \"Made wing\" {\n  units mm\n  half_span 419 mm\n  evaluator \"cfdw-cv\" \"2\"\n  symmetry mirror_y\n  planform {\n"
            + "    leading " + Curve(i => 0.35 * (rootMm - chord[i])) + "\n    trailing " + Curve(i => 0.35 * (rootMm - chord[i]) + chord[i]) + "\n  }\n"
            + "  dihedral " + Curve(_ => 0) + "\n  twist " + Curve(i => i < 2 ? 0 : -eta[i]) + "\n  thickness " + Curve(i => i < 2 ? 0.115 : 0.115 - 0.02 * eta[i]) + "\n"
            + "  profiles {\n    profile \"made\" {\n      upper" + section + "(0, 0), (0, 0.028), (0.15, 0.070), (0.35, 0.085), (0.55, 0.066), (0.75, 0.040), (0.9, 0.015), (1, 0)] }\n"
            + "      lower" + section + "(0, 0), (0, -0.018), (0.15, -0.036), (0.35, -0.038), (0.55, -0.028), (0.75, -0.016), (0.9, -0.005), (1, 0)] }\n    }\n  }\n"
            + "  sections { at root profile \"made\" at tip profile \"made\" }\n}\n");
    }
}

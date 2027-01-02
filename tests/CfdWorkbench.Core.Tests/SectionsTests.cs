using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using CfdWorkbench.Core;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

// Ring: C0 (every join, Core harness). Cost: the bitwise check is one Surface plus one Sections on the
// pinned m12b2 foils; the counter check is 8 threads. Both read repository foils through PlacementTests.RepoRoot.
internal static class SectionsTests
{
    internal static void Run()
    {
        Check(nameof(Sections_PlaceEqualsSurfaceMidline_Bitwise), Sections_PlaceEqualsSurfaceMidline_Bitwise);
        Check(nameof(Placement_Counters_ExactUnderConcurrentSections), Placement_Counters_ExactUnderConcurrentSections);
        Check(nameof(Placement_APlacerKeepsWhatBelongsToTheProfile), Placement_APlacerKeepsWhatBelongsToTheProfile);
        Check(nameof(Placement_PlacedSections_PinnedParentSha256_FiveWings), Placement_PlacedSections_PinnedParentSha256_FiveWings);
        Check(nameof(Placement_PlacerCancelsInConstructionAndChordSampling), Placement_PlacerCancelsInConstructionAndChordSampling);
    }

    // FM-2. PlacedCamber is PlacementRule.Place of the Section/Blend camber, so it matches the drawn
    // upper/lower midline at the same η and the same cosine x. An own placement formula goes red here.
    private static void Sections_PlaceEqualsSurfaceMidline_Bitwise()
    {
        Equal("foildsl-6/1", Placement.PlacementRuleVersion);
        string root = PlacementTests.RepoRoot();
        string folder = Path.Combine(root, "tests", "CfdWorkbench.Core.Tests", "Fixtures", "m12b2");
        foreach (string name in new[] { "example", "blended-dihedral", "blended-peaks", "c0-peak", "chord-2m" })
            SameMidline(Path.Combine(folder, name + ".foil"), 11, 21);
        SameMidline(Path.Combine(folder, "example.foil"), 41, 101);
        SameMidline(Path.Combine(folder, "blended-dihedral.foil"), 41, 101);

        byte[] foil = File.ReadAllBytes(Path.Combine(folder, "example.foil"));
        Refuses("DSL-RANGE", () => Placement.Sections(foil, [], [0d], CancellationToken.None));
        Refuses("DSL-RANGE", () => Placement.Sections(foil, [1.1], [0.5], CancellationToken.None));
        Refuses("DSL-RANGE", () => Placement.Sections(foil, [0.5], [-0.01], CancellationToken.None));
        byte[] section = File.ReadAllBytes(Path.Combine(root, "docs", "examples", "foildsl", "section-basic.foil"));
        Refuses("DSL-PATCH", () => Placement.Sections(section, [0d], [0d], CancellationToken.None));

        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        try
        {
            Placement.Sections(foil, [0.5], [0.5], cancel.Token);
            throw new InvalidOperationException("Sections ran after cancellation.");
        }
        catch (OperationCanceledException) { }
    }

    // FM-12. Eight threads call Sections together. Interlocked counters equal the single-call count times
    // the calls; restoring ++ loses updates.
    private static void Placement_Counters_ExactUnderConcurrentSections()
    {
        byte[] source = File.ReadAllBytes(Path.Combine(PlacementTests.RepoRoot(),
            "tests", "CfdWorkbench.Core.Tests", "Fixtures", "m12b2", "example.foil"));
        double[] xs = Cosine(17);
        double[] etas = [0d, 0.25, 0.5, 0.75, 1d];
        Placement.ResetEvaluatorCounts();
        _ = Placement.Sections(source, etas, xs, CancellationToken.None);
        int channelOnce = Placement.ChannelEvaluations;
        int profileOnce = Placement.ProfileEvaluations;
        Equal(true, channelOnce > 0 && profileOnce > 0);

        const int threads = 8;
        const int repeats = 2;
        Placement.ResetEvaluatorCounts();
        using var start = new Barrier(threads);
        var errors = new Exception?[threads];
        var workers = new Thread[threads];
        for (int index = 0; index < threads; index++)
        {
            int id = index;
            workers[id] = new Thread(() =>
            {
                try
                {
                    start.SignalAndWait();
                    for (int n = 0; n < repeats; n++)
                        _ = Placement.Sections(source, etas, xs, CancellationToken.None);
                }
                catch (Exception error) { errors[id] = error; }
            });
            workers[id].Start();
        }
        foreach (Thread worker in workers) worker.Join();
        foreach (Exception? error in errors)
            if (error is not null) throw error;

        int expectedChannel = channelOnce * threads * repeats;
        int expectedProfile = profileOnce * threads * repeats;
        Console.WriteLine("MEASURE concurrent_sections channel=" + Placement.ChannelEvaluations
            + " profile=" + Placement.ProfileEvaluations
            + " expected_channel=" + expectedChannel + " expected_profile=" + expectedProfile);
        Equal(expectedChannel, Placement.ChannelEvaluations);
        Equal(expectedProfile, Placement.ProfileEvaluations);
    }

    // The measure of a meshed tip asks for some thousand small grids of one foil. Asked of one placer, each has the bits of a call of its own, and
    // a later one solves the profiles at its own abscissae only: not their thickest place, nor the grid that a blend reads.
    private static void Placement_APlacerKeepsWhatBelongsToTheProfile()
    {
        byte[] source = File.ReadAllBytes(Path.Combine(PlacementTests.RepoRoot(), "tests", "CfdWorkbench.Core.Tests", "Fixtures", "m12b2", "blended-peaks.foil"));
        var placer = new Placement.SectionPlacer(source);
        var (own, kept) = (0, 0);
        for (int call = 0; call < 4; call++)
        {
            double[] etas = [0.11 * call, 0.5 + 0.1 * call, 1], xs = [0.05 * call, 0.3, 0.9];
            Placement.ResetEvaluatorCounts();
            var alone = Placement.PlacedSections(source, etas, xs);
            own = Placement.ProfileEvaluations;
            Placement.ResetEvaluatorCounts();
            var again = placer.PlacedSections(etas, xs, CancellationToken.None);
            kept = Placement.ProfileEvaluations;
            for (int s = 0; s < etas.Length; s++)
                Equal(true, alone[s].Upper.SequenceEqual(again[s].Upper) && alone[s].Lower.SequenceEqual(again[s].Lower) && alone[s].Eta == again[s].Eta && alone[s].Assignment == again[s].Assignment);
        }
        Console.WriteLine($"MEASURE placer own={own} kept={kept}");
        Equal(true, kept > 0 && kept < own / 2);

        var wings = WingFamily.All();
        Equal(88, wings.Count);
        double[] wingEtas = [0, 0.27, 0.55, 0.88, 1], wingXs = [0, 0.15, 0.5, 1];
        foreach (var wing in wings)
        {
            byte[] wingSource = wing.Source();
            var wingPlacer = new Placement.SectionPlacer(wingSource);
            var direct = Placement.PlacedSections(wingSource, wingEtas, wingXs);
            _ = wingPlacer.PlacedSections([0, 0.5, 1], [0, 0.3, 1], CancellationToken.None);
            var cached = wingPlacer.PlacedSections(wingEtas, wingXs, CancellationToken.None);
            for (int s = 0; s < wingEtas.Length; s++)
            {
                Equal(direct[s].Eta, cached[s].Eta);
                Equal(direct[s].Assignment, cached[s].Assignment);
                for (int i = 0; i < wingXs.Length; i++)
                {
                    SameBits(wing.Name + " uX", direct[s].Upper[i].X, cached[s].Upper[i].X);
                    SameBits(wing.Name + " uY", direct[s].Upper[i].Y, cached[s].Upper[i].Y);
                    SameBits(wing.Name + " uZ", direct[s].Upper[i].Z, cached[s].Upper[i].Z);
                    SameBits(wing.Name + " lX", direct[s].Lower[i].X, cached[s].Lower[i].X);
                    SameBits(wing.Name + " lY", direct[s].Lower[i].Y, cached[s].Lower[i].Y);
                    SameBits(wing.Name + " lZ", direct[s].Lower[i].Z, cached[s].Lower[i].Z);
                }
            }
        }
    }

    private static void SameMidline(string path, int stations, int chordSamples)
    {
        byte[] source = File.ReadAllBytes(path);
        var view = Placement.Surface(source, "accepted", 0, CancellationToken.None, stations, chordSamples);
        double[] xs = Cosine(chordSamples);
        double[] etas = view.Sections.Select(section => section.Eta).ToArray();
        int budget = ProofBudget.Entries;
        var samples = Placement.Sections(source, etas, xs, CancellationToken.None);
        Equal(budget, ProofBudget.Entries);
        Equal(view.Sections.Count, samples.Count);
        string foil = Path.GetFileName(path);
        for (int station = 0; station < samples.Count; station++)
        {
            var drawn = view.Sections[station];
            var sample = samples[station];
            Equal(drawn.Eta, sample.Frame.Eta);
            Equal(drawn.Upper.Count, sample.PlacedCamber.Count);
            for (int index = 0; index < xs.Length; index++)
            {
                var upper = drawn.Upper[index];
                var lower = drawn.Lower[index];
                var camber = sample.PlacedCamber[index];
                string where = foil + " s" + station + " i" + index;
                SameBits(where + " X", (upper.X + lower.X) / 2, camber.X);
                SameBits(where + " Y", (upper.Y + lower.Y) / 2, camber.Y);
                SameBits(where + " Z", (upper.Z + lower.Z) / 2, camber.Z);
                if (!double.IsFinite(sample.Camber[index]) || !double.IsFinite(sample.Thickness[index]) || !double.IsFinite(sample.CamberSlope[index]))
                    throw new InvalidOperationException(where + " section sample is not finite");
            }
        }
    }

    // Same cosine stations as Placement.ChordSamples, so Sections sees the x Surface placed.
    private static double[] Cosine(int count)
    {
        var xs = new double[count];
        double step = count - 1;
        for (int index = 0; index < count; index++)
            xs[index] = (1 - double.CosPi(index / step)) / 2;
        xs[0] = 0;
        xs[^1] = 1;
        return xs;
    }

    private static void SameBits(string where, double expected, double actual)
    {
        ulong left = BitConverter.DoubleToUInt64Bits(expected);
        ulong right = BitConverter.DoubleToUInt64Bits(actual);
        if (left != right)
            throw new InvalidOperationException(where + " bits " + left.ToString("x16") + " -> " + right.ToString("x16"));
    }

    // Joint 24 / Joint 27. Pinned SHA-256 of PlacedSections answer bytes across product grids, signed zeros, exact stations and adjacent doubles,
    // ten fixed-seed random etas, and profile knots/images and adjacent doubles, verified bit-for-bit against parent 931bcf6d3 on Windows ARM64.
    // On x64 (where Math.Cos/Math.Pow may differ in the last bit; Ruling 157), PlacedSections and SectionPlacer must give the same bytes
    // across all five wings and grids, and one PLACED-SECTIONS x64 line records the five digests for hosted logs.
    private static void Placement_PlacedSections_PinnedParentSha256_FiveWings()
    {
        var arch = RuntimeInformation.ProcessArchitecture;
        Equal(true, arch is Architecture.Arm64 or Architecture.X64);
        bool arm64 = OperatingSystem.IsWindows() && arch == Architecture.Arm64;

        string root = PlacementTests.RepoRoot();
        var family = WingFamily.All();
        (string Name, byte[] Source, string Arm64Sha)[] pinned =
        [
            ("plain",
                family.Single(w => w.Name == "base").Source(),
                "c438bf665c9e1fb69efd5969abb63d763291f66ee07ba2d5e318db11051ec640"),
            ("ellipse",
                family.Single(w => w.Name == "closing-sheared-ellipse").Source(),
                "2b16cb091bf5f155b4e189e9a4ed5a1c5b3c4ce1185004dc7b9a1a70286b4776"),
            ("gull",
                family.Single(w => w.Name == "closing-sheared-ellipse-gull5").Source(),
                "bccce33bd4059269b9fac5ee51a98de6bfcc9d7df281810fd9b68fe9a0e41ce5"),
            ("recipe",
                family.Single(w => w.Name == "recipe-Tapered").Source(),
                "d919e23bb59be9759f6fc8a1fd2d9fdb4b02061dd02d184d6d8a8d73d8f3f22f"),
            ("knot-at-station",
                File.ReadAllBytes(Path.Combine(root, "docs", "proof", "blend-certificate-budget", "fixtures", "S2-Example-8-points-three-sections-2-anchors.foil")),
                "9a713ec8a388762545a21cd5aef9602e4662e6d04f7a14d8434c6cf39674ebac"),
        ];

        var digests = new List<string>(pinned.Length);
        foreach (var (name, source, arm64Sha) in pinned)
        {
            var grids = GridsForPin(source);
            var placer = new Placement.SectionPlacer(source);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var (gridName, etas, xs) in grids)
            {
                byte[] cached = SerializePlacedAnswer(placer.PlacedSections(etas, xs, CancellationToken.None));
                byte[] direct = SerializePlacedAnswer(Placement.PlacedSections(source, etas, xs, CancellationToken.None));
                if (!cached.AsSpan().SequenceEqual(direct))
                    throw new InvalidOperationException($"PlacedSections vs SectionPlacer mismatch on {name} ({gridName}).");
                sha.AppendData(cached);
            }
            string actual = Convert.ToHexStringLower(sha.GetHashAndReset());
            if (arm64)
            {
                if (actual != arm64Sha)
                    Console.WriteLine($"DIAG pin={name} arch={arch} expected={arm64Sha} actual={actual}");
                Equal(arm64Sha, actual);
            }
            else
            {
                digests.Add($"{name}={actual}");
            }
        }
        if (!arm64)
            Console.WriteLine($"PLACED-SECTIONS {(arch == Architecture.X64 ? "x64" : RuntimeInformation.RuntimeIdentifier)} {string.Join(' ', digests)}");
    }

    private static void Placement_PlacerCancelsInConstructionAndChordSampling()
    {
        byte[] gull = WingFamily.All().Single(w => w.Name == "closing-sheared-ellipse-gull5").Source();

        using (var preCancelled = new CancellationTokenSource())
        {
            preCancelled.Cancel();
            Placement.ResetEvaluatorCounts();
            bool threw = false;
            try { _ = new Placement.SectionPlacer(gull, preCancelled.Token); }
            catch (OperationCanceledException) { threw = true; }
            Equal(true, threw);
            Equal(0, Placement.ProfileEvaluations);
        }

        _ = new Placement.SectionPlacer(gull);
        Placement.ResetEvaluatorCounts();
        var fullPlacer = new Placement.SectionPlacer(gull);
        int fullConstructEvals = Placement.ProfileEvaluations;
        Equal(true, fullConstructEvals > 1000);

        using (var cancelConstruct = new CancellationTokenSource())
        {
            int prepared = 0;
            Placement.AfterProfile = () => { if (++prepared == 1) cancelConstruct.Cancel(); };
            try
            {
                Placement.ResetEvaluatorCounts();
                _ = new Placement.SectionPlacer(gull, cancelConstruct.Token);
                throw new InvalidOperationException("SectionPlacer construction ran past cancellation.");
            }
            catch (OperationCanceledException)
            {
                Equal(1, prepared);
                Equal(true, Placement.ProfileEvaluations > 0 && Placement.ProfileEvaluations < fullConstructEvals / 2);
            }
            finally { Placement.AfterProfile = null; }
        }

        double[] denseChord = [.. Placement.ChordGrid(2001)];
        _ = fullPlacer.PlacedSections([0.5], [0.0, 1.0], CancellationToken.None);
        Placement.ResetEvaluatorCounts();
        _ = fullPlacer.PlacedSections([0.5], denseChord, CancellationToken.None);
        int fullChordEvals = Placement.ProfileEvaluations;
        Equal(true, fullChordEvals > 2000);

        var fresh = new Placement.SectionPlacer(gull);
        _ = fresh.PlacedSections([0.5], [0.0, 1.0], CancellationToken.None);
        using (var cancelChord = new CancellationTokenSource())
        {
            var triggerEtas = new CancelOnFirstIndexerRead([0.5], cancelChord);
            Placement.ResetEvaluatorCounts();
            bool threw = false;
            try { _ = fresh.PlacedSections(triggerEtas, denseChord, cancelChord.Token); }
            catch (OperationCanceledException) { threw = true; }
            Equal(true, threw);
            Equal(0, Placement.ProfileEvaluations);
        }
    }

    private sealed class CancelOnFirstIndexerRead(double[] items, CancellationTokenSource cancel) : IReadOnlyList<double>
    {
        public int Count => items.Length;
        public double this[int index]
        {
            get
            {
                cancel.Cancel();
                return items[index];
            }
        }
        public IEnumerator<double> GetEnumerator() => ((IEnumerable<double>)items).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => items.GetEnumerator();
    }

    private static IReadOnlyList<(string Name, double[] Etas, double[] Xs)> GridsForPin(byte[] source)
    {
        var parsed = FoilSource.Parse(source);
        var authored = parsed.Definition!;
        var def = Compatible.Of(authored, parsed.SurfaceHash).Definition;
        double[] stationEtas = [.. def.Assignments.Select(a => a.Eta)];
        double[] channelKnotEtas = CadExportExtractor.ExtractChannelKnotEtas(source);
        var tipBlends = Planform.TipBlends(source);

        var grids = new List<(string Name, double[] Etas, double[] Xs)>
        {
            ("surface-41x101", PinSurfaceMeshEtas(def, stationEtas, 41), [.. Placement.ChordGrid(101)]),
            ("cad-authored-65", stationEtas, [.. Placement.ChordGrid(CadExportExtractor.DefaultChordPoints)]),
            ("cad-skin-65", PinUniqueSorted([.. Enumerable.Range(0, 33).Select(i => i / 32.0), .. stationEtas, .. channelKnotEtas]),
                [.. Placement.ChordGrid(CadExportExtractor.DefaultChordPoints)]),
            ("voxel-29x33", [.. Enumerable.Range(0, 29).Select(i => i / 28.0)], [.. Placement.ChordGrid(33)]),
            ("flow3d-7x29", [0.00, 0.20, 0.38, 0.55, 0.70, 0.85, 0.96], [.. Placement.ChordGrid(29)]),
            ("slice2d-3x49", [0.25, 0.28, 0.31], [.. Placement.ChordGrid(49)]),
        };

        if (tipBlends.Count > 0)
        {
            grids.Add(("council-tipblends", [.. tipBlends.Select(b => (b.StartEta + 1.0) / 2.0), 1.0], [0.0, 0.5, 1.0]));
            double[] fractions = [0.005, 0.1, 0.25, 0.5, 0.75, 0.9, 0.995];
            foreach (var blend in tipBlends)
                grids.Add(($"rounding-{blend.Rail}", [.. fractions.Select(f => blend.StartEta + f * (1.0 - blend.StartEta))], [0.0, 0.5, 1.0]));
        }

        grids.Add(("mesh-largest-1001x2", [.. Enumerable.Range(0, 1001).Select(i => i / 1000.0)], [0.0, 1.0]));
        grids.Add(("mesh-outer-slope-9x2", [0.90, 0.93, 0.955, 0.975, 0.985, 0.992, 0.996, 0.9985, 1.0], [0.0, 1.0]));
        grids.Add(("mesh-ends-2x2001", [0.0, 1.0], [.. Placement.ChordGrid(2001)]));

        double[] devEtas =
        [
            .. Enumerable.Range(0, 230).Select(i => i / 250.0),
            .. Enumerable.Range(0, 501).Select(i => 1.0 - 0.08 * Math.Pow(1.0 - i / 500.0, 3))
        ];
        double[] devChord = [.. Enumerable.Range(0, 161).Select(i => 0.5 * (1.0 - Math.Cos(Math.PI * i / 160.0)))];
        grids.Add(("deviation-731x161", devEtas, devChord));
        grids.Add(("deviation-peak-9x9",
            [.. Enumerable.Range(-4, 9).Select(k => Math.Clamp(0.96 + 0.008 * k / 4.0, 0.0, 1.0)).Distinct()],
            [.. Enumerable.Range(-4, 9).Select(k => Math.Clamp(0.03125 + 0.01 * k / 4.0, 0.0, 1.0)).Distinct()]));

        grids.Add(("special-edges-stations-knots", BuildPinSpecialEtas(authored, def), BuildPinSpecialXs(authored, def)));
        grids.Add(("special-negzero-first", [-0.0, 0.0, 1.0], [-0.0, 0.0, 1.0]));
        return grids;
    }

    private static double[] BuildPinSpecialEtas(Definition authored, Definition compatible)
    {
        var list = new List<double>();
        var seenBits = new HashSet<long>();
        void Add(double v)
        {
            if (double.IsFinite(v) && v >= 0.0 && v <= 1.0 && seenBits.Add(BitConverter.DoubleToInt64Bits(v)))
                list.Add(v);
        }

        Add(0.0);
        Add(-0.0);
        Add(1.0);
        foreach (double station in authored.Assignments.Select(a => a.Eta).Concat(compatible.Assignments.Select(a => a.Eta)))
        {
            Add(station);
            Add(Math.BitDecrement(station));
            Add(Math.BitIncrement(station));
        }
        var rng = new Random(24);
        for (int i = 0; i < 10; i++)
            Add(rng.NextDouble());
        return [.. list];
    }

    private static double[] BuildPinSpecialXs(Definition authored, Definition compatible)
    {
        var list = new List<double>();
        var seenBits = new HashSet<long>();
        void Add(double v)
        {
            if (double.IsFinite(v) && v >= 0.0 && v <= 1.0 && seenBits.Add(BitConverter.DoubleToInt64Bits(v)))
                list.Add(v);
        }
        void AddWithNeighbors(double v)
        {
            Add(v);
            Add(Math.BitDecrement(v));
            Add(Math.BitIncrement(v));
        }

        Add(0.0);
        Add(-0.0);
        Add(1.0);
        foreach (var profile in authored.Profiles.Concat(compatible.Profiles))
            foreach (var curve in new[] { profile.Upper, profile.Lower })
                foreach (double knot in curve.Knots)
                {
                    if (knot < 0.0 || knot > 1.0 || !double.IsFinite(knot)) continue;
                    AddWithNeighbors(knot);
                    double image = ProfileEvaluator.Jet(curve, knot).X;
                    if (image >= 0.0 && image <= 1.0)
                        AddWithNeighbors(image);
                    else if (Math.Abs(image) <= 1e-15)
                        AddWithNeighbors(0.0);
                    else if (Math.Abs(image - 1.0) <= 1e-15)
                        AddWithNeighbors(1.0);
                }
        return [.. list];
    }

    private static double[] PinSurfaceMeshEtas(Definition def, double[] authored, int stations)
    {
        var plan = TipCornerMath.Effective(def);
        double? blendStart = null;
        foreach (var blend in new[] { plan.Le, plan.Te })
            if (blend is not null) blendStart = Math.Min(blendStart ?? 1.0, blend.TangentEta(def.HalfSpan));
        bool tipTurn = TipCornerMath.HasTipTurn(def);

        var etas = new List<double>(stations + authored.Length);
        double step = stations - 1;
        if (blendStart is { } start)
        {
            int half = Math.Max(1, (stations - 1) / 2);
            for (int index = 0; index < half; index++)
            {
                double fraction = (double)index / half, w = 1.0 - fraction;
                etas.Add(start * fraction);
                etas.Add(1.0 - (1.0 - start) * w * w * w);
            }
            etas.Add(1.0);
        }
        else if (tipTurn)
        {
            for (int index = 0; index < stations; index++)
                etas.Add(index == 0 ? 0.0 : index == stations - 1 ? 1.0 : double.SinPi(index / (2.0 * step)));
        }
        else
        {
            for (int index = 0; index < stations; index++)
                etas.Add(index / step);
        }
        etas.AddRange(authored);
        return PinUniqueSorted(etas);
    }

    private static double[] PinUniqueSorted(IEnumerable<double> values)
    {
        var list = values.ToList();
        list.Sort();
        var unique = new List<double>(list.Count);
        foreach (double v in list)
            if (unique.Count == 0 || v != unique[^1]) unique.Add(v);
        return [.. unique];
    }

    private static byte[] SerializePlacedAnswer(IReadOnlyList<PlacedSection> sections)
    {
        using var ms = new MemoryStream();
        Span<byte> buf = stackalloc byte[24];
        BinaryPrimitives.WriteInt32LittleEndian(buf[..4], sections.Count);
        ms.Write(buf[..4]);
        for (int s = 0; s < sections.Count; s++)
        {
            var sec = sections[s];
            BinaryPrimitives.WriteInt64LittleEndian(buf[..8], BitConverter.DoubleToInt64Bits(sec.Eta));
            BinaryPrimitives.WriteInt32LittleEndian(buf.Slice(8, 4), sec.Assignment ?? int.MinValue);
            BinaryPrimitives.WriteInt32LittleEndian(buf.Slice(12, 4), sec.Upper.Count);
            BinaryPrimitives.WriteInt32LittleEndian(buf.Slice(16, 4), sec.Lower.Count);
            ms.Write(buf[..20]);
            WritePinPoints(ms, sec.Upper);
            WritePinPoints(ms, sec.Lower);
        }
        return ms.ToArray();
    }

    private static void WritePinPoints(Stream output, IReadOnlyList<Point3> points)
    {
        Span<byte> buf = stackalloc byte[24];
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            BinaryPrimitives.WriteInt64LittleEndian(buf[..8], BitConverter.DoubleToInt64Bits(p.X));
            BinaryPrimitives.WriteInt64LittleEndian(buf.Slice(8, 8), BitConverter.DoubleToInt64Bits(p.Y));
            BinaryPrimitives.WriteInt64LittleEndian(buf.Slice(16, 8), BitConverter.DoubleToInt64Bits(p.Z));
            output.Write(buf);
        }
    }
}

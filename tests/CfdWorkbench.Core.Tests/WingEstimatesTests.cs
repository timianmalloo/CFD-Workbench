using System.Buffers;
using System.Globalization;
using System.Text;
using CfdWorkbench.Core;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

internal static class WingEstimatesTests
{
    internal static void Run()
    {
        Check("WingEstimates_Compute_EmitsEvent", () =>
        {
            var estimate = WingEstimates.From(ConstantChord(), "accepted", 4);
            Equal("estimates.compute", estimate.Compute.Name);
            Equal("ok", estimate.Compute.Outcome);
            Equal(true, estimate.Converged);
            Equal(true, double.IsFinite(estimate.Compute.DurationMilliseconds) && estimate.Compute.DurationMilliseconds >= 0);
            Equal(true, estimate.Compute.IntervalCount is > 0 and <= 8);
            Equal(true, estimate.Compute.Iterations >= 1);
            Equal("accepted", estimate.Basis);
            Equal(4L, estimate.Generation);
        });
        Check("WingEstimates_ConstantChord_AreaArMeanMac", () =>
        {
            var estimate = WingEstimates.From(ConstantChord(), "accepted", 0);
            Near(1.2, estimate.SpanMeters);
            Near(0.18, estimate.RootChordMeters);
            Near(0.18, estimate.TipChordMeters);
            Near(0.18, estimate.MeanChordMeters);
            Near(0.18, estimate.MacMeters);
            Near(0.216, estimate.AreaSquareMeters);
            Near(1.44 / 0.216, estimate.AspectRatio);
            Near(0.12, estimate.MaxThicknessRatio);
        });
        Check("WingEstimates_LinearTaper_MacDiffersFromMean", () =>
        {
            var estimate = WingEstimates.From(LinearTaper(), "accepted", 0);
            Near(1.0, estimate.SpanMeters);
            Near(0.20, estimate.RootChordMeters);
            Near(0.05, estimate.TipChordMeters);
            Near(0.125, estimate.AreaSquareMeters);
            Near(8.0, estimate.AspectRatio);
            Near(0.125, estimate.MeanChordMeters);
            Near(0.140, estimate.MacMeters);
            Equal(true, Math.Abs(estimate.MacMeters - estimate.MeanChordMeters) > 1e-4);
        });
        Check("WingEstimates_DraftBytes_DifferFromAccepted", () =>
        {
            using var session = new AuthoringSession();
            session.Open(ConstantChord(), Id(), false);
            var accepted = WingEstimates.From(session.Snapshot().Source, "accepted", 0);
            string draft = Id();
            session.BeginGestureDraft(draft, "trailing", "cv-4");
            var updated = session.GestureToAft(draft, 0, 0.30);
            var preview = WingEstimates.From(session.Snapshot().Draft!.Bytes, "preview", updated.Generation);
            Equal("preview", preview.Basis);
            Equal(updated.Generation, preview.Generation);
            Equal("accepted", accepted.Basis);
            Equal(true, preview.AreaSquareMeters != accepted.AreaSquareMeters);
            Equal(true, preview.MacMeters != accepted.MacMeters);
        });
        Check("WingEstimates_AnchorSymmetricTangent_MacConverges", () =>
        {
            // D-4 (docs/reviews/m12b-native.md §3.1): a short handle beside the anchor makes chord²(η) near-singular
            // at a piece end; the fixed Gauss ladder never agreed, so MAC and AR went NaN after the first edit.
            using var session = PointGestureTests.Open(FoilSource.NewDefault());
            session.ApplyPointCommand(Id(), new PointCommand.AddPoint("trailing", 0.45));
            var control = Planform.View(session.Snapshot().Source, "Accepted", 0).Trailing.Points.First(point => point.Role == PointRole.Control);
            session.ApplyPointCommand(Id(), new PointCommand.MakeAnchor("trailing", control.Id));
            session.ApplyPointCommand(Id(), new PointCommand.SetTangent("trailing",
                Planform.View(session.Snapshot().Source, "Accepted", 0).Trailing.Points.Single(p => p.Role == PointRole.Anchor).Id, TangentKind.Symmetric, null));
            var estimate = WingEstimates.From(session.Snapshot().Source.ToArray(), "accepted", 0);
            Console.WriteLine($"  conv={estimate.Converged} outcome={estimate.Compute.Outcome} mac={estimate.MacMeters} ar={estimate.AspectRatio} iterations={estimate.Compute.Iterations} ms={estimate.Compute.DurationMilliseconds:F2}");
            Equal(true, estimate.Converged);
            Equal("ok", estimate.Compute.Outcome);
            Equal(true, double.IsFinite(estimate.MacMeters) && double.IsFinite(estimate.AspectRatio));
            Equal(true, estimate.MeanChordMeters <= estimate.MacMeters && estimate.MacMeters <= estimate.RootChordMeters);
        });
        // Track Q: 90 % of an estimate is the squared-chord integral, whose integrand inverts both rails by a 60-step bisection.
        // Each step evaluated the full basis jet (values and three derivatives, ten arrays) and kept only the values. The count
        // of that part is the bytes one estimate of the basic example allocates: the jet's arrays
        // dominate it, so a value-only evaluation brings it under the limit.
        Check("WingEstimates_SquaredChord_AllocatesNoBasisJets", () =>
        {
            byte[] source = File.ReadAllBytes("docs/examples/foildsl/foil-basic.foil");
            _ = WingEstimates.From(source, "accepted", 0);
            long before = GC.GetAllocatedBytesForCurrentThread();
            var estimate = WingEstimates.From(source, "accepted", 0);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine($"MEASURE estimates allocated {allocated} bytes, intervals {estimate.Compute.IntervalCount}, iterations {estimate.Compute.Iterations}");
            // Measured: 7.55 MB with the jets, 3.67 MB with a heap ndu triangle in every basis evaluation, 2.34 MB with the
            // triangle on the stack (track X). The limit is the last + 25 %.
            const long Limit = 2_925_300;
            if (allocated > Limit) throw new InvalidOperationException($"one estimate allocated {allocated} bytes, limit {Limit}");
        });
        Check("SplineBasis_Values_AllocatesNoJet", () =>
        {
            long values = 0, jets = 0;
            foreach (var curve in ExampleCurves())
            {
                double t = 0.37;
                _ = SplineBasis.Values(curve.Knots, curve.Degree, t);
                _ = SplineBasis.Evaluate(curve.Knots, curve.Degree, t);
                long start = GC.GetAllocatedBytesForCurrentThread();
                _ = SplineBasis.Values(curve.Knots, curve.Degree, t);
                long middle = GC.GetAllocatedBytesForCurrentThread();
                _ = SplineBasis.Evaluate(curve.Knots, curve.Degree, t);
                long end = GC.GetAllocatedBytesForCurrentThread();
                values += middle - start;
                jets += end - middle;
            }
            Console.WriteLine($"MEASURE SplineBasis.Values allocated {values} bytes against Evaluate {jets} ({100.0 * values / jets:F0} %)");
            if (values > 0.6 * jets) throw new InvalidOperationException($"Values allocated {values} bytes, Evaluate {jets}: over 60 % (a full jet)");
        });
        // Values is Evaluate(...).N bit for bit: every channel curve of every example foil, a dense grid in t plus every knot
        // and its neighbours one ulp away.
        Check("SplineBasis_Values_SameBitsAsEvaluate", () =>
        {
            int compared = 0;
            foreach (var curve in ExampleCurves())
            {
                var parameters = Enumerable.Range(0, 2001).Select(index => index / 2000.0).ToList();
                foreach (double knot in curve.Knots)
                    parameters.AddRange([knot, Math.Clamp(Math.BitDecrement(knot), 0, 1), Math.Clamp(Math.BitIncrement(knot), 0, 1)]);
                foreach (double t in parameters)
                {
                    double[] expected = SplineBasis.Evaluate(curve.Knots, curve.Degree, t).N, actual = SplineBasis.Values(curve.Knots, curve.Degree, t);
                    if (expected.Length != actual.Length) throw new InvalidOperationException($"t {t:R}: length {actual.Length} vs {expected.Length}");
                    for (int i = 0; i < expected.Length; i++)
                        if (BitConverter.DoubleToInt64Bits(expected[i]) != BitConverter.DoubleToInt64Bits(actual[i]))
                            throw new InvalidOperationException($"t {t:R} basis {i}: {actual[i]:R} vs Evaluate {expected[i]:R}");
                    compared++;
                }
            }
            Console.WriteLine($"MEASURE SplineBasis.Values: {compared} basis rows bit-identical to Evaluate(...).N");
            if (compared < 1000) throw new InvalidOperationException($"only {compared} rows compared");
        });
        // Track X (E7): a basis evaluation reads only cells it wrote, within the logical length. Oversized buffers filled
        // with NaN go back to the shared pool before the estimates run again; a read of a reused buffer's old contents or
        // past the logical length would change the bits.
        Check("WingEstimates_PoisonedPool_SameBits", () =>
        {
            var wings = ExampleWings();
            var expected = wings.Select(wing => Bits(WingEstimates.From(wing, "accepted", 0))).ToList();
            var rented = new List<double[]>();
            foreach (int length in new[] { 16, 64, 256, 1024, 4096 })
                for (int copy = 0; copy < 8; copy++)
                {
                    var buffer = ArrayPool<double>.Shared.Rent(length);
                    buffer.AsSpan().Fill(double.NaN);
                    rented.Add(buffer);
                }
            foreach (var buffer in rented) ArrayPool<double>.Shared.Return(buffer);
            for (int index = 0; index < wings.Count; index++)
                if (Difference(expected[index], Bits(WingEstimates.From(wings[index], "accepted", 0))) is { } difference)
                    throw new InvalidOperationException($"wing {index} after a NaN-poisoned pool: {difference}");
            Console.WriteLine($"MEASURE estimates after a NaN-poisoned pool: {wings.Count} wings bit-identical");
        });
        // Track X (E8): Analysis and Cli call From concurrently, so no buffer may be shared across threads. Eight threads
        // start every iteration at a barrier, first all on one wing, then on mixed wings; every result has the serial bits.
        Check("WingEstimates_ConcurrentThreads_SameBitsAsSerial", () =>
        {
            var wings = ExampleWings();
            var expected = wings.Select(wing => Bits(WingEstimates.From(wing, "accepted", 0))).ToList();
            const int Threads = 8, Iterations = 50;
            int compared = 0;
            string? failure = null;
            foreach (bool mixed in new[] { false, true })
            {
                using var barrier = new Barrier(Threads);
                var threads = Enumerable.Range(0, Threads).Select(thread => new Thread(() =>
                {
                    for (int iteration = 0; iteration < Iterations; iteration++)
                    {
                        int index = (mixed ? thread + iteration : iteration) % wings.Count;
                        barrier.SignalAndWait();
                        string? difference;
                        try { difference = Difference(expected[index], Bits(WingEstimates.From(wings[index], "accepted", 0))); }
                        catch (Exception error) { difference = $"threw {error.GetType().Name}: {error.Message}"; }
                        if (difference is not null)
                            Interlocked.CompareExchange(ref failure, $"{(mixed ? "mixed" : "same")} wings, thread {thread}, iteration {iteration}, wing {index}: {difference}", null);
                        Interlocked.Increment(ref compared);
                    }
                })).ToList();
                threads.ForEach(thread => thread.Start());
                threads.ForEach(thread => thread.Join());
            }
            Console.WriteLine($"MEASURE estimates on {Threads} threads at a barrier: {compared} results compared with the serial bits, {wings.Count} wings");
            if (failure is not null) throw new InvalidOperationException(failure);
            if (compared != 2 * Threads * Iterations) throw new InvalidOperationException($"only {compared} results compared");
        });
        // Track AB: the channel inversion's 60-step bisection took a fresh Values array at every step, 6.9 MB per free frame
        // on track T's wing (track X). A channel value or parameter allocates nothing.
        Check("ChannelEvaluator_ValueAndParameter_AllocateNothing", () =>
        {
            var channels = ExampleChannels();
            foreach (var (knots, degree, points) in channels) _ = ChannelEvaluator.Value(knots, degree, points, Midpoint(points));
            long allocated = 0;
            int calls = 0;
            foreach (var (knots, degree, points) in channels)
            {
                double eta = Midpoint(points);
                long start = GC.GetAllocatedBytesForCurrentThread();
                _ = ChannelEvaluator.Value(knots, degree, points, eta);
                _ = ChannelEvaluator.Parameter(knots, degree, points, eta);
                allocated += GC.GetAllocatedBytesForCurrentThread() - start;
                calls += 2;
            }
            Console.WriteLine($"MEASURE ChannelEvaluator: {calls} calls on {channels.Count} channels allocated {allocated} bytes");
            if (allocated > 0) throw new InvalidOperationException($"{calls} channel calls allocated {allocated} bytes, limit 0");
        });
        // G6: Value and Parameter equal main's dot product (a copy of Placement.cs at 3b9fbb94, below) bit for bit, so a
        // change in summation order shows. Every channel of every example foil (degrees 3 and 5), a dense eta grid, both
        // ends, every knot value, the eta at every knot, and their neighbours one ulp away.
        Check("ChannelEvaluator_ValueAndParameter_SameBitsAsMainDot", () =>
        {
            int compared = 0;
            foreach (var (knots, degree, points) in ExampleChannels())
            {
                foreach (double eta in Etas(knots, degree, points))
                {
                    if (BitConverter.DoubleToInt64Bits(MainValue(knots, degree, points, eta)) != BitConverter.DoubleToInt64Bits(ChannelEvaluator.Value(knots, degree, points, eta)))
                        throw new InvalidOperationException($"degree {degree} eta {eta:R}: Value {ChannelEvaluator.Value(knots, degree, points, eta):R} vs main {MainValue(knots, degree, points, eta):R}");
                    if (BitConverter.DoubleToInt64Bits(MainParameter(knots, degree, points, eta)) != BitConverter.DoubleToInt64Bits(ChannelEvaluator.Parameter(knots, degree, points, eta)))
                        throw new InvalidOperationException($"degree {degree} eta {eta:R}: Parameter {ChannelEvaluator.Parameter(knots, degree, points, eta):R} vs main {MainParameter(knots, degree, points, eta):R}");
                    compared++;
                }
            }
            Console.WriteLine($"MEASURE ChannelEvaluator: {compared} etas, Value and Parameter bit-identical to main's Dot");
            if (compared < 10_000) throw new InvalidOperationException($"only {compared} etas compared");
        });
        // G7: the inversion's scratch is the evaluating thread's stack. A NaN-filled stack region of 32 KB is left directly
        // under the caller's frame before every call, so a read of a cell the call did not write changes the bits.
        Check("ChannelEvaluator_PoisonedStack_SameBits", () =>
        {
            int compared = 0;
            foreach (var (knots, degree, points) in ExampleChannels())
                for (int index = 0; index <= 20; index++)
                {
                    double eta = points[0][0] + (points[^1][0] - points[0][0]) * index / 20.0;
                    long expected = BitConverter.DoubleToInt64Bits(MainValue(knots, degree, points, eta));
                    PoisonStack();
                    double actual = ChannelEvaluator.Value(knots, degree, points, eta);
                    if (BitConverter.DoubleToInt64Bits(actual) != expected)
                        throw new InvalidOperationException($"degree {degree} eta {eta:R} after a NaN-poisoned stack: {actual:R} vs main {BitConverter.Int64BitsToDouble(expected):R}");
                    compared++;
                }
            Console.WriteLine($"MEASURE ChannelEvaluator after a NaN-poisoned stack: {compared} values bit-identical to main");
        });
        // G7: no scratch may be shared across threads. Eight threads start each of 50 iterations at a barrier, first all on
        // one channel, then on mixed channels of degrees 3 and 5; every value and parameter has the serial bits.
        Check("ChannelEvaluator_ConcurrentThreads_SameBitsAsSerial", () =>
        {
            var channels = ExampleChannels();
            var etas = channels.Select(channel => Enumerable.Range(0, 9).Select(index => channel.Points[0][0] + (channel.Points[^1][0] - channel.Points[0][0]) * index / 8.0).ToArray()).ToList();
            var expected = channels.Select((channel, c) => ChannelBits(channel, etas[c])).ToList();
            const int Threads = 8, Iterations = 50;
            int compared = 0;
            string? failure = null;
            foreach (bool mixed in new[] { false, true })
            {
                using var barrier = new Barrier(Threads);
                var threads = Enumerable.Range(0, Threads).Select(thread => new Thread(() =>
                {
                    for (int iteration = 0; iteration < Iterations; iteration++)
                    {
                        int index = (mixed ? thread * 7 + iteration : iteration) % channels.Count;
                        barrier.SignalAndWait();
                        string? difference = null;
                        try
                        {
                            long[] actual = ChannelBits(channels[index], etas[index]);
                            int at = Enumerable.Range(0, actual.Length).FirstOrDefault(i => actual[i] != expected[index][i], -1);
                            if (at >= 0) difference = $"result {at}: {BitConverter.Int64BitsToDouble(actual[at]):R} vs serial {BitConverter.Int64BitsToDouble(expected[index][at]):R}";
                        }
                        catch (Exception error) { difference = $"threw {error.GetType().Name}: {error.Message}"; }
                        if (difference is not null)
                            Interlocked.CompareExchange(ref failure, $"{(mixed ? "mixed" : "same")} channels, thread {thread}, iteration {iteration}, channel {index} (degree {channels[index].Degree}): {difference}", null);
                        Interlocked.Increment(ref compared);
                    }
                })).ToList();
                threads.ForEach(thread => thread.Start());
                threads.ForEach(thread => thread.Join());
            }
            Console.WriteLine($"MEASURE ChannelEvaluator on {Threads} threads at a barrier: {compared} runs compared with the serial bits, {channels.Count} channels");
            if (failure is not null) throw new InvalidOperationException(failure);
            if (compared != 2 * Threads * Iterations) throw new InvalidOperationException($"only {compared} runs compared");
        });
        Check("WingEstimates_Save_NoEstimateInFile", () =>
        {
            using var session = new AuthoringSession();
            session.Open(ConstantChord(), Id(), false);
            byte[] source = session.Snapshot().Source.ToArray();
            _ = WingEstimates.From(source, "accepted", 0);
            byte[] image = session.SaveImage();
            Equal(true, source.AsSpan().SequenceEqual(session.Snapshot().Source));
            AssertAbsent(Encoding.UTF8.GetString(source), "derived_check", "mean_chord", "mac", "aspect", "root_chord", "tip_chord", "max_thickness");
            var names = new List<string>();
            using var document = System.Text.Json.JsonDocument.Parse(image);
            Walk(document.RootElement, names);
            AssertAbsent(string.Join("\n", names), "derived_check", "derivedCheck", "meanChord", "mean_chord", "mac", "aspectRatio", "rootChord", "tipChord", "maxThickness", "area");
        });
    }

    private static string Id() => Guid.NewGuid().ToString("D");

    // The default wing and every example foil.
    private static List<byte[]> ExampleWings() =>
    [
        FoilSource.NewDefault(),
        .. Directory.GetFiles("docs/examples/foildsl", "*.foil").Order(StringComparer.Ordinal).Select(File.ReadAllBytes)
            .Where(bytes => FoilSource.Parse(bytes).Definition is { Kind: "foil" })
    ];

    // An estimate's doubles as bits, then its convergence and counts. The duration is a timing, not a result.
    private static long[] Bits(WingEstimates estimate) =>
    [
        .. new[]
        {
            estimate.SpanMeters, estimate.RootChordMeters, estimate.TipChordMeters, estimate.MeanChordMeters, estimate.MacMeters,
            estimate.MaxThicknessRatio, estimate.AspectRatio, estimate.AreaSquareMeters, estimate.OverallSpanMeters
        }.Select(BitConverter.DoubleToInt64Bits),
        estimate.Converged ? 1 : 0, estimate.Compute.IntervalCount, estimate.Compute.Iterations
    ];

    private static string? Difference(long[] expected, long[] actual)
    {
        for (int i = 0; i < expected.Length; i++)
            if (expected[i] != actual[i])
                return string.Create(CultureInfo.InvariantCulture,
                    $"field {i}: {BitConverter.Int64BitsToDouble(actual[i]):R} vs serial {BitConverter.Int64BitsToDouble(expected[i]):R} (bits {actual[i]} vs {expected[i]})");
        return null;
    }

    // Every channel of every example foil, in file and channel order.
    private static List<(double[] Knots, int Degree, double[][] Points)> ExampleChannels() =>
        [.. ExampleCurves().Select(curve => (curve.Knots, curve.Degree, curve.Points))];

    private static double Midpoint(double[][] points) => (points[0][0] + points[^1][0]) / 2;

    // A dense grid over the channel's eta range, both ends and one ulp outside them, every knot value and the eta at every
    // knot, each with its neighbours one ulp away.
    private static IEnumerable<double> Etas(double[] knots, int degree, double[][] points)
    {
        double first = points[0][0], last = points[^1][0];
        var centres = Enumerable.Range(0, 401).Select(index => first + (last - first) * index / 400.0).ToList();
        centres.AddRange([first, last]);
        foreach (double knot in knots) centres.AddRange([knot, MainDot(knots, degree, points, knot, 0)]);
        return centres.SelectMany(eta => new[] { Math.BitDecrement(eta), eta, Math.BitIncrement(eta) });
    }

    private static long[] ChannelBits((double[] Knots, int Degree, double[][] Points) channel, double[] etas) =>
    [
        .. etas.SelectMany(eta => new[]
        {
            ChannelEvaluator.Value(channel.Knots, channel.Degree, channel.Points, eta),
            ChannelEvaluator.Parameter(channel.Knots, channel.Degree, channel.Points, eta)
        }).Select(BitConverter.DoubleToInt64Bits)
    ];

    // 32 KB of NaN on the stack, released just before the caller's next call reuses the region.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void PoisonStack()
    {
        Span<double> poison = stackalloc double[4096];
        poison.Fill(double.NaN);
        PoisonSink = poison[^1];
    }

    private static double PoisonSink;

    // Main's channel inversion at 3b9fbb94 (Placement.cs ChannelEvaluator), held here as the G6 reference: the dot
    // product over the whole basis array, in index order, from +0.
    private static double MainValue(double[] knots, int degree, double[][] points, double eta)
    {
        if (eta <= points[0][0]) return points[0][1];
        if (eta >= points[^1][0]) return points[^1][1];
        return MainDot(knots, degree, points, MainParameter(knots, degree, points, eta), 1);
    }

    private static double MainParameter(double[] knots, int degree, double[][] points, double eta)
    {
        if (eta <= points[0][0]) return 0;
        if (eta >= points[^1][0]) return 1;
        double lo = 0, hi = 1;
        for (int step = 0; step < 60; step++)
        {
            double mid = (lo + hi) / 2;
            if (MainDot(knots, degree, points, mid, 0) < eta) lo = mid;
            else hi = mid;
        }
        return (lo + hi) / 2;
    }

    private static double MainDot(double[] knots, int degree, double[][] points, double t, int coordinate)
    {
        double[] basis = SplineBasis.Values(knots, degree, t);
        double value = 0;
        for (int i = 0; i < basis.Length; i++) value += basis[i] * points[i][coordinate];
        return value;
    }

    private static IEnumerable<Curve> ExampleCurves() =>
        Directory.GetFiles("docs/examples/foildsl", "*.foil").Order(StringComparer.Ordinal)
            .Select(path => FoilSource.Parse(File.ReadAllBytes(path)).Definition)
            .OfType<Definition>().Where(definition => definition.Kind == "foil")
            .SelectMany(definition => definition.Curves.Values);

    private static void Near(double expected, double actual)
    {
        double scale = Math.Max(1e-15, Math.Abs(expected));
        if (!(Math.Abs(actual - expected) / scale <= 1e-6))
            throw new InvalidOperationException($"Expected {expected}; actual {actual}");
    }

    private static void AssertAbsent(string text, params string[] words)
    {
        foreach (string word in words)
            if (text.Contains(word, StringComparison.Ordinal))
                throw new InvalidOperationException("Stored estimate field " + word);
    }

    private static void Walk(System.Text.Json.JsonElement element, List<string> names)
    {
        if (element.ValueKind == System.Text.Json.JsonValueKind.Object)
            foreach (var property in element.EnumerateObject()) { names.Add(property.Name); Walk(property.Value, names); }
        else if (element.ValueKind == System.Text.Json.JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) Walk(item, names);
    }

    private static byte[] ConstantChord() => Foil("m", "0.6", Flat(0), Flat(0.18), Flat(0), Flat(0), Flat(0.12),
        "at root profile \"section-a\" at tip profile \"section-a\"");

    private static byte[] LinearTaper()
    {
        double[] knots = [0, 0, 0, 0, 0.25, 0.5, 0.75, 1, 1, 1, 1];
        var greville = new double[7];
        for (int i = 0; i < greville.Length; i++) greville[i] = (knots[i + 1] + knots[i + 2] + knots[i + 3]) / 3.0;
        string leading = Points(greville, greville.Select(_ => 0d).ToArray());
        string trailing = Points(greville, greville.Select(eta => 0.20 - 0.15 * eta).ToArray());
        return Foil("m", "0.5", leading, trailing, Flat(0), Flat(0), Flat(0.12),
            "at root profile \"section-a\" at tip profile \"section-a\"");
    }

    private static string Flat(double ordinate) =>
        Points([0, 0.1, 0.3, 0.5, 0.7, 0.9, 1], [ordinate, ordinate, ordinate, ordinate, ordinate, ordinate, ordinate]);

    private static string Points(double[] abscissae, double[] ordinates) =>
        string.Join(", ", abscissae.Zip(ordinates, (x, y) =>
            "(" + x.ToString("R", CultureInfo.InvariantCulture) + ", " + y.ToString("R", CultureInfo.InvariantCulture) + ")"));

    private static byte[] Foil(string unit, string half, string leading, string trailing, string dihedral, string twist, string thickness, string sections)
    {
        const string knots = "0, 0, 0, 0, 0.25, 0.5, 0.75, 1, 1, 1, 1";
        const string ids = "\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\", \"cv-4\", \"cv-5\", \"cv-6\"";
        string curve(string points) => "cv { degree 3 knots [" + knots + "] points [" + points + "] ids [" + ids + "] }";
        string text =
            "foildsl \"4.0\"\n" +
            "foil \"Estimate fixture\" {\n" +
            "  units " + unit + "\n" +
            "  half_span " + half + " " + unit + "\n" +
            "  evaluator \"cfdw-cv\" \"2\"\n" +
            "  symmetry mirror_y\n" +
            "  planform {\n" +
            "    leading " + curve(leading) + "\n" +
            "    trailing " + curve(trailing) + "\n" +
            "  }\n" +
            "  dihedral " + curve(dihedral) + "\n" +
            "  twist " + curve(twist) + "\n" +
            "  thickness " + curve(thickness) + "\n" +
            "  profiles {\n" +
            "    profile \"section-a\" {\n" +
            "      upper cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.3333333333333333, 0.6666666666666666, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, 0.025), (0.15, 0.055), (0.35, 0.065), (0.55, 0.05), (0.75, 0.03), (0.9, 0.01), (1, 0)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\", \"cv-4\", \"cv-5\", \"cv-6\", \"cv-7\"] }\n" +
            "      lower cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.3333333333333333, 0.6666666666666666, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, -0.025), (0.15, -0.055), (0.35, -0.065), (0.55, -0.05), (0.75, -0.03), (0.9, -0.01), (1, 0)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\", \"cv-4\", \"cv-5\", \"cv-6\", \"cv-7\"] }\n" +
            "    }\n" +
            "  }\n" +
            "  sections { " + sections + " }\n" +
            "}\n";
        return Encoding.UTF8.GetBytes(text);
    }
}

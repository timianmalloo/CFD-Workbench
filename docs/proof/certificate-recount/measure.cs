#:project ../../../src/CfdWorkbench.Core/CfdWorkbench.Core.csproj
#:property PublishAot=false
// The measurements of README.md. It uses only the public interface, so the same file runs on the build before the recount and on the
// build after it; reproduce.sh does both.
// dotnet run -c Release docs/proof/certificate-recount/measure.cs -- table | next <points a side> | make <folder> | read <folder>
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CfdWorkbench.Core;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
switch (args)
{
    case ["table"]: Measure.Table(); return 0;
    case ["next", var points]: Measure.Next(int.Parse(points)); return 0;
    case ["make", var folder]: Projects.Make(folder); return 0;
    case ["read", var folder]: Projects.Read(folder); return 0;
    default: Console.Error.WriteLine("table | next <points a side> | make <folder> | read <folder>"); return 2;
}

static class Measure
{
    const long WorkLimit = 1_000_000_000; // ProofBudget.DefaultWorkLimit

    // One row for each foil. Times are the median and, in brackets, the lowest and the highest of the repeats.
    internal static void Table()
    {
        Console.WriteLine("| points a side | sections | result | bound | assessment (ms) | proof work | share of the work limit | one PointAt (ms) | one PlacedSections (ms) |\n|---|---|---|---|---|---|---|---|---|");
        foreach (int points in new[] { 10, 32 })
            foreach (int count in new[] { 6, 8, 12, 24 })
            {
                byte[] source = Loft.Source(count, points);
                var parsed = FoilSource.Parse(source);
                var assessment = Geometry.Assess(parsed);
                var certificate = assessment.Certificate;
                string none = "Not recorded: no certificate";
                Row(points.ToString(), count.ToString(), assessment.Status + " " + assessment.Code,
                    certificate?.QueryFeasibility.RationalOperationsUpper.ToString() ?? none,
                    Time(7, 1, () => Geometry.Assess(parsed)), assessment.ProofWork.ToString(), (100.0 * assessment.ProofWork / WorkLimit).ToString("0.0") + " %",
                    certificate is null ? none : Time(15, 10, () => Geometry.PointAt(certificate, 0.37, 0.3, true)),
                    Time(15, 10, () => Placement.PlacedSections(source, [0.37], [0, 0.3, 1])));
            }
    }

    // The largest count of sections that certifies, by halving, and the code of the next one.
    internal static void Next(int points)
    {
        GeometryAssessment At(int count) => Geometry.Assess(FoilSource.Parse(Loft.Source(count, points)));
        int good = 2, bad = 4096;
        if (At(good).Status != GeometryStatus.Certified) throw new InvalidOperationException("Two sections do not certify.");
        while (bad - good > 1)
        {
            int middle = Math.Min((good + bad) / 2, 2 * good);
            if (At(middle).Status == GeometryStatus.Certified) good = middle; else bad = middle;
        }
        Console.WriteLine("| points a side | the most sections that certify | proof work there | bound there | the next one |\n|---|---|---|---|---|");
        var last = At(good);
        var next = At(bad);
        Row(points.ToString(), good.ToString(), last.ProofWork.ToString(), last.Certificate!.QueryFeasibility.RationalOperationsUpper.ToString(), $"{bad}: {next.Status} {next.Code}");
    }

    // A cell without a value is an error: the table never shows a gap that nobody explained.
    static void Row(params string[] cells)
    {
        if (cells.Any(string.IsNullOrWhiteSpace)) throw new InvalidOperationException("A cell is empty: " + string.Join(" | ", cells));
        Console.WriteLine("| " + string.Join(" | ", cells) + " |");
    }

    static string Time(int turns, int batch, Action work)
    {
        for (int i = 0; i < batch; i++) work();
        var times = new double[turns];
        for (int turn = 0; turn < turns; turn++)
        {
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < batch; i++) work();
            times[turn] = watch.Elapsed.TotalMilliseconds / batch;
        }
        Array.Sort(times);
        return $"{times[turns / 2]:0.000} ({times[0]:0.000} to {times[^1]:0.000})";
    }
}

/// <summary>The files that the build after the recount can write and the build before it cannot certify.</summary>
static class Projects
{
    static string Id() => Guid.NewGuid().ToString("D");

    internal static void Make(string folder)
    {
        Directory.CreateDirectory(folder);
        void Save(string name, byte[] bytes) => File.WriteAllBytes(Path.Combine(folder, name), bytes);
        byte[] seven = Loft.Source(7, 10);
        Save("seven.foil", seven);
        using (var session = new AuthoringSession())
        {
            session.Open(seven, Id(), false);
            Save("current-seven.cfdw", session.SaveImage());
        }
        using (var session = new AuthoringSession())
        {
            session.Open(Loft.Source(6, 10), Id(), false);
            session.AddStation(Id(), 0.7, "70 %", true);
            session.Undo(Id());
            Save("history-seven.cfdw", session.SaveImage());
        }
        // Seven stations and six sections: the last two stations share one until the draft makes the tip its own.
        using (var session = new AuthoringSession())
        {
            session.Open(Loft.Source(6, 10, sharedTip: true), Id(), false);
            string draft = Id();
            var view = session.BeginSectionDraft(draft, 6);
            view = session.ApplySectionStep(draft, view.Generation, new SectionStep.MakeUnique());
            var (x, upper, _) = Loft.Section(5, 6, Loft.Knots(5, 10));
            session.ApplySectionStep(draft, view.Generation, new SectionStep.Move(SurfaceSide.Upper, "cv-3", x[3], upper[3] + 0.002));
            session.CaptureRecovery();
            Save("recovery-seven.cfdw", session.SaveImage());
        }
        foreach (string path in Directory.EnumerateFiles(folder)) Console.WriteLine($"made {Path.GetFileName(path)} {Hash(File.ReadAllBytes(path))}");
    }

    internal static void Read(string folder)
    {
        foreach (string path in Directory.EnumerateFiles(folder, "*seven.*").Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(path), before = Hash(File.ReadAllBytes(path));
            if (path.EndsWith(".foil", StringComparison.Ordinal))
            {
                var assessment = Geometry.Assess(FoilSource.Parse(File.ReadAllBytes(path)));
                Console.WriteLine($"{name}: {assessment.Status} {assessment.Code}");
            }
            else
            {
                using var session = new AuthoringSession();
                string opened = Code(() => session.Reopen(File.ReadAllBytes(path)));
                Console.WriteLine($"{name}: reopen {opened}");
                if (opened == "done")
                {
                    byte[] saved = session.SaveImage();
                    Console.WriteLine($"{name}: saved again with the same bytes {saved.AsSpan().SequenceEqual(File.ReadAllBytes(path))}");
                    using var second = new AuthoringSession();
                    second.Reopen(saved);
                    string Draft(AuthoringSession of) => of.Envelope().Recovery is { } row ? Hash(Encoding.UTF8.GetBytes(string.Concat(row.Utf8Base64Chunks))) : "none";
                    Console.WriteLine($"{name}: recovery draft after opening {Draft(session)}, in the saved file {Draft(second)}");
                    string at = session.Snapshot().AcceptedId;
                    Console.WriteLine($"{name}: redo {Code(() => session.Redo(Id()))}, the revision moved {session.Snapshot().AcceptedId != at}");
                    if (session.Envelope().Recovery is not null) Console.WriteLine($"{name}: resume the recovery draft {Code(session.ResumeRecovery)}");
                }
            }
            Console.WriteLine($"{name}: file unchanged {before == Hash(File.ReadAllBytes(path))} {before}");
        }
    }

    static string Code(Action action)
    {
        try { action(); return "done"; }
        catch (ContractError refusal) { return "refused " + refusal.Code; }
    }

    static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}

/// <summary>The smooth loft of docs/proof/foildsl-expressiveness, written without a fit. BlendTests.LoftSections writes the same shape.</summary>
static class Loft
{
    internal static byte[] Source(int count, int points, bool sharedTip = false)
    {
        const int Channel = 8;
        double[] knots = Knots(5, points), spanwise = Knots(3, Channel);
        double[] etas = Enumerable.Range(0, Channel).Select(index => spanwise[(index + 1)..(index + 4)].Sum() / 3).ToArray();
        string Span(string name, Func<double, double> value) => name + " " + Curve(3, spanwise, etas, etas.Select((eta, index) => value(index == 1 ? 0 : eta))) + "\n";
        var text = new StringBuilder("foildsl \"4.2\"\nfoil \"made\" {\nunits mm\nhalf_span 400 mm\nevaluator \"cfdw-cv\" \"2\"\nsymmetry mirror_y\nplanform {\n");
        text.Append(Span("leading", eta => 30 * eta * eta)).Append(Span("trailing", eta => 150 - 50 * eta * eta)).Append("}\n");
        text.Append(Span("dihedral", eta => -20 * eta * eta)).Append(Span("twist", eta => -2 * Ease(eta))).Append(Span("thickness", eta => 0.12 - 0.03 * Ease(eta)));
        text.Append("profiles {\n");
        for (int index = 0; index < count; index++)
        {
            var (x, upper, lower) = Section(index, count, knots);
            text.Append("profile \"s" + index + "\" {\nupper " + Curve(5, knots, x, upper) +
                "\nlower " + Curve(5, knots, x, lower) + "\nclosure closed\n}\n");
        }
        text.Append("}\nsections {\n");
        int stations = sharedTip ? count + 1 : count;
        for (int index = 0; index < stations; index++)
            text.Append(index == 0 ? "at root" : index == stations - 1 ? "at tip" : "at " + (400 * (index / (stations - 1.0))).ToString("R") + " mm")
                .Append(" profile \"s" + Math.Min(index, count - 1) + "\"\n");
        return FoilSource.MaterializeIds(FoilSource.Parse(Encoding.UTF8.GetBytes(text.Append("}\ntip open\n}\n").ToString())));
    }

    static double Ease(double eta) => eta * eta * (3 - 2 * eta);

    /// <summary>The control points of one section: abscissae, upper and lower ordinates.</summary>
    internal static (double[] X, double[] Upper, double[] Lower) Section(int index, int count, double[] knots)
    {
        double eta = index / (count - 1.0), b = 0.2 - 0.6 * eta * eta;
        double camber = 0.010 + 0.015 * Math.Cos(Math.PI * eta / 2), square = 2 / (3 * (1 - b) + Math.Sqrt(9 * (1 - b) * (1 - b) + 20 * b));
        double half = (0.12 - 0.03 * Ease(eta)) / 2 / (Math.Sqrt(square) * (1 - square) * (1 + b * square));
        double[] mean = Controls(knots, [0, 0, 4 * camber, 0, -4 * camber, 0], 0), width = Controls(knots, [0, half, 0, half * (b - 1), 0, -half * b], 0);
        return (Controls(knots, [0, 0, 1, 0, 0, 0], 1), mean.Zip(width, (a, c) => a + c).ToArray(), mean.Zip(width, (a, c) => a - c).ToArray());
    }

    // The control points of a polynomial are its polar form at the five knots inside each support. The last one is given exactly.
    static double[] Controls(double[] knots, double[] powers, double last)
    {
        double[] choose = [1, 5, 10, 10, 5, 1];
        double[] values = Enumerable.Range(0, knots.Length - 6).Select(index =>
        {
            double[] symmetric = [1, 0, 0, 0, 0, 0];
            foreach (double knot in knots[(index + 1)..(index + 6)])
                for (int order = 5; order > 0; order--) symmetric[order] += knot * symmetric[order - 1];
            return Enumerable.Range(0, 6).Sum(order => powers[order] * symmetric[order] / choose[order]);
        }).ToArray();
        values[^1] = last;
        return values;
    }

    internal static double[] Knots(int degree, int points) =>
        [.. Enumerable.Repeat(0.0, degree + 1), .. Enumerable.Range(1, points - degree - 1).Select(i => i / (double)(points - degree)), .. Enumerable.Repeat(1.0, degree + 1)];

    static string Curve(int degree, double[] knots, IEnumerable<double> x, IEnumerable<double> y) =>
        $"cv {{ degree {degree} knots [{string.Join(", ", knots.Select(v => v.ToString("R")))}] points [{string.Join(", ", x.Zip(y, (a, b) => $"({a:R}, {b:R})"))}] }}";
}

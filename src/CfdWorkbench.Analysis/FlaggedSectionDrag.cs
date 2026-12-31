using System.Diagnostics;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Core;

namespace CfdWorkbench.Analysis;

/// <summary>
/// A wing drag with one strip or more above the checked Reynolds range: computed, not validated (Rulings 409 D4, 424 and 425;
/// docs/design/section-reynolds-range.md, sections 4 and 12). It is not a <see cref="StripValue"/> and converts to none, so no
/// ranking, gate, goal, optimizer, decision or export can take it for a checked drag.
/// </summary>
public sealed record FlaggedSectionDrag
{
    public const string Code = "ANA-POLAR-RE-ABOVE-CHECKED";
    /// <summary>The highest Reynolds number with a value: the next one above the checked range at which reference polars exist.</summary>
    public const double ReynoldsBound = 1_500_000;

    internal FlaggedSectionDrag(double dragNcrit2N, double dragNcrit4N, double highestReynolds, int stripsAboveLimit, string flagCodes)
    {
        DragNcrit2N = dragNcrit2N;
        DragNcrit4N = dragNcrit4N;
        HighestReynolds = highestReynolds;
        StripsAboveLimit = stripsAboveLimit;
        FlagCodes = flagCodes;
    }

    /// <summary>Wing only, induced plus profile, in newtons. The pair assumes two flows and is no error band.</summary>
    public double DragNcrit2N { get; }
    public double DragNcrit4N { get; }
    public double HighestReynolds { get; }
    /// <summary>Both halves of the wing are counted.</summary>
    public int StripsAboveLimit { get; }
    /// <summary><see cref="Code"/> and every flag of the strips, joined as in <see cref="StripFlags"/>.</summary>
    public string FlagCodes { get; }
}

/// <summary>What drag a wing has at one speed. A reader names the case that it wants; only <see cref="Checked"/> may decide anything.</summary>
public abstract record WingSpeedDrag
{
    public const string AboveBoundCode = "ANA-POLAR-RE-ABOVE-BOUND";

    private static readonly ActivitySource Activities = new("CfdWorkbench.Analysis.WingSpeedDrag", "1.0.0");

    private WingSpeedDrag(double highestReynolds) => HighestReynolds = highestReynolds;

    /// <summary>The highest strip Reynolds number of the wing; 0 when the run has no strips.</summary>
    public double HighestReynolds { get; }

    public sealed record Checked(StripValue DragNcrit2, StripValue DragNcrit4, double HighestReynolds) : WingSpeedDrag(HighestReynolds);

    public sealed record Flagged(FlaggedSectionDrag Drag) : WingSpeedDrag(Drag.HighestReynolds);

    public sealed record None(string Reason, double HighestReynolds) : WingSpeedDrag(HighestReynolds);

    /// <summary>The drag of a completed run. <paramref name="source"/> is the accepted source that the run was solved on.</summary>
    public static WingSpeedDrag Of(AnalysisRun run, byte[] source, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(source);
        double highest = HighestRe(run.Strips);
        if (run.Outcome is not RunOutcome.Completed || run.Strips.Count == 0) return new None("ANA-PROFILE-DRAG-MISSING-STRIPS", highest);
        // The strips inside the range keep the values of the run's own network, so the others may come from no other one.
        if (run.Settings.Polar is not { } polar || polar.Id != NeuralFoilPolarSource.Method.Id || polar.Version != NeuralFoilPolarSource.Method.Version)
            return new None(run.Settings.Polar is null ? "ANA-POLAR-UNAVAILABLE" : "ANA-POLAR-METHOD-MISMATCH", highest);
        SourceParse parsed = FoilSource.Parse(source);
        if (!parsed.IsParsed || parsed.SurfaceHash != run.Inputs.SurfaceHash ||
            !parsed.Authored().Assignments.Select(a => a.ProfileIdentity).SequenceEqual(run.Inputs.ProfileHashes))
            return new None("ANA-POLAR-REVISION-MISMATCH", highest);
        return Of(run.Strips, run.Water, run.Op.Speed, source, strip => Loads.StripWidth(run, strip), cancellation);
    }

    private static double HighestRe(IReadOnlyList<StripLoad> strips) => strips.Count == 0 ? 0 : strips.Max(strip => strip.ReLocal);

    /// <summary>The same for strips that the built-in network coupled on <paramref name="source"/>, without a run (the seam of the Studio's local verdict).</summary>
    internal static WingSpeedDrag Of(IReadOnlyList<StripLoad> strips, WaterRecord water, double speed, byte[] source,
        Func<StripLoad, double> widthOf, CancellationToken cancellation = default)
    {
        double highest = HighestRe(strips);
        bool Above(StripLoad strip) => strip.ReLocal > NeuralFoilPolarSource.ReynoldsMax;
        int above = strips.Count(Above);
        using Activity? activity = Activities.StartActivity("wing.speed_drag");
        activity?.SetTag("strips_above", above);
        activity?.SetTag("highest_re", highest);
        WingSpeedDrag result = Answer();
        activity?.SetTag("outcome", result switch { None none => none.Reason, Flagged => "flagged", _ => "checked" });
        return result;

        WingSpeedDrag Answer()
        {
            if (highest > FlaggedSectionDrag.ReynoldsBound) return new None(AboveBoundCode, highest);
            StripValue induced = Loads.InducedDrag(strips, water.Rho, widthOf);
            if (induced.Value is not { } inducedN) return new None(induced.UnavailableReason ?? "ANA-TOTAL-DRAG-MISSING-INDUCED", highest);
            IReadOnlyList<StripLoad> filled = above == 0 ? strips : Filled();
            StripValue two = Loads.ProfileDrag(filled, water.Rho, speed, widthOf, 2), four = Loads.ProfileDrag(filled, water.Rho, speed, widthOf, 4);
            if (two.Value is not { } profile2 || four.Value is not { } profile4) return new None((two.UnavailableReason ?? four.UnavailableReason)!, highest);
            if (above == 0) return new Checked(new(inducedN + profile2, null, two.FlagCode), new(inducedN + profile4, null, four.FlagCode), highest);
            return new Flagged(new FlaggedSectionDrag(inducedN + profile2, inducedN + profile4, highest, above,
                StripFlags.Join([.. StripFlags.Codes(two.FlagCode), .. StripFlags.Codes(four.FlagCode)])!));
        }

        // Copies for the sum only: a strip of a run never holds such a value.
        StripLoad[] Filled()
        {
            double[] etas = strips.Where(Above).Select(strip => Math.Abs(strip.Eta)).Distinct().ToArray();
            var byEta = RunPolarResolver.SectionsAt(source, etas, cancellation);
            var byHash = byEta.Values.GroupBy(section => section.ProfileHash, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            var network = new NeuralFoilPolarSource(hash => byHash.GetValueOrDefault(hash));
            StripValue Cd(StripLoad strip, double ncrit) => StripCoupler.ProfileCdAboveChecked(network, byEta[Math.Abs(strip.Eta)].ProfileHash, strip.ReLocal, ncrit, strip.AlphaEff, water, cancellation);
            return strips.Select(strip => Above(strip) ? strip with { CdNcrit2 = Cd(strip, 2), CdNcrit4 = Cd(strip, 4) } : strip).ToArray();
        }
    }
}

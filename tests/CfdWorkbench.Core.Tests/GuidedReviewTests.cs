using System.Globalization;
using CfdWorkbench.Core.Assistant;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// W4 track D2 done-when 3: the geometry review's open findings on the guided compiler (computational-geometry-expert, Adversary,
/// at <c>cc7a63ea</c>). M3: a secant step past the corner bound is damped, and an infeasible target still offers "Use &lt;max&gt; mm".
/// M5: a chord scale on a swept foil shows the quarter-chord sweep change as a diff row. m1: a Round tip whose corner chord is under
/// the minimum is refused with the typed reason, which kills the <c>WingEstimates.Chord(def, 1)</c> mutant.
/// </summary>
internal static class GuidedReviewTests
{
    internal static void Run()
    {
        Check("GuidedReview_M3_SecantStepPastBound_Damped_ReachesRoot_InfeasibleTargetOffersRepair", SecantDamping);
        Check("GuidedReview_M5_ChordScaleOnSweptFoil_QuarterChordSweepDiffRow_TanScalesWithChord", QuarterChordSweep);
        Check("GuidedReview_m1_RoundTipCornerChordUnderMinimum_TypedReasonNotBareCode", RoundTipMinimum);
    }

    private static byte[] Baseline() => File.ReadAllBytes(GuidedScenarioTests.FixturePath);

    private static GeometryEditOp Dimension(DrivingDimension dimension, double target, ArHoldPolicy? hold) =>
        new(GeometryEditOpKind.SetDrivingDimension, null, null, null, "ratio", null, null, null, null, Dimension: dimension, TargetValue: target, HoldPolicy: hold);

    private static GeometryEditOp Sweep(string rail, double deg, double? straighten = null) =>
        new(GeometryEditOpKind.AdjustRailSweep, null, null, null, "deg", null, null, null, null, Rail: rail, SweepDeltaDeg: deg, StraightenFactor: straighten);

    private static GeometryEditOp Corner(string rail, double mm) =>
        new(GeometryEditOpKind.SetTipCornerRadius, null, null, null, "mm", null, null, null, null, Rail: rail, RadiusMm: mm);

    private static CadEditPreview Preview(byte[] bytes, params GeometryEditOp[] ops) =>
        GuidedAssistantCompiler.Preview(bytes, "rev-base", new GeometryEditDraftSpec("guided-review", "rev-base", ops, [], false, true, null));

    private static string F(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

    private static void Must(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    private static void SecantDamping()
    {
        // A residual with its root at 1.4 whose secant step from (1.0, 1.01) lands at 1.70, past a bound at 1.5 that refuses the way a
        // stored corner that no longer fits refuses inside the estimate.
        double Residual(double x) => x > 1.5
            ? throw new ContractError(TipCornerMath.BoundsCode, "planted bound")
            : Math.Pow(x, 4) - Math.Pow(1.4, 4);
        Equal("1.400000", F(GuidedEditCompiler.Solve(Residual, 1.0, 1e-9), "F6"));
        // Re-review finding 1: the first guess itself can lie past the bound while the root fits (the planform law ignores the corner
        // area, so it overshoots toward the failing side). It is damped toward the anchor, the current geometry, which fits.
        double Linear(double x) => x > 1.45 ? throw new ContractError(TipCornerMath.BoundsCode, "planted bound") : x - 1.4;
        Equal("1.400000", F(GuidedEditCompiler.Solve(Linear, 1.5, 1e-9, anchor: 1.0), "F6"));
        // A root past the bound stays a corner refusal (no anchor can reach it).
        string? code = null;
        try { GuidedEditCompiler.Solve(x => x > 1.45 ? throw new ContractError(TipCornerMath.BoundsCode, "planted bound") : x - 1.6, 1.5, 1e-9, anchor: 1.0); }
        catch (ContractError error) { code = error.Code; }
        Equal(TipCornerMath.BoundsCode, code);

        // An infeasible target on the tight corner offers the repair under every hold policy, and the repair plans.
        var refused = Preview(Baseline(), Corner("leading", 400));
        byte[] tight = Preview(Baseline(), refused.RepairDraft!.Operations.ToArray()).CandidateSourceBytes!;
        var offered = new List<string>();
        foreach (var policy in Enum.GetValues<ArHoldPolicy>())
        {
            var preview = Preview(tight, Dimension(DrivingDimension.AspectRatio, policy == ArHoldPolicy.HoldSpan ? 18 : 5, policy));
            Equal(TipCornerMath.BoundsCode, preview.ErrorCode);
            Must(preview.MaxFeasibleLimitMm is { } use && preview.ErrorMessage!.Contains($"Use {use.ToString("0.0", CultureInfo.InvariantCulture)} mm", StringComparison.Ordinal),
                $"{policy}: the refusal offers the repair it names: {preview.MaxFeasibleLimitMm} / {preview.ErrorMessage}");
            Must(Preview(tight, preview.RepairDraft!.Operations.ToArray()).Succeeded, policy + ": the repair plans");
            // Re-review oracle: the offer is the largest to the shown digit, so 0.1 mm more does not plan.
            var wider = preview.RepairDraft.Operations.Select(op => op.Kind == GeometryEditOpKind.SetTipCornerRadius ? op with { RadiusMm = op.RadiusMm + 0.1 } : op).ToArray();
            Must(!Preview(tight, wider).Succeeded, policy + ": 0.1 mm more than the offer does not plan");
            offered.Add($"{policy}:{F(preview.MaxFeasibleLimitMm!.Value, "0.0")}");
        }
        Equal("HoldSpan:35.0|HoldArea:34.5|HoldRootChord:28.1", string.Join("|", offered));
    }

    private static void QuarterChordSweep()
    {
        byte[] swept = Preview(Baseline(), Sweep("leading", 6.5), Sweep("trailing", 8.5, 0.72)).CandidateSourceBytes!;
        var preview = Preview(swept, Dimension(DrivingDimension.AspectRatio, 9, ArHoldPolicy.HoldSpan));
        Must(preview.Succeeded, "AR 9 on the swept foil: " + preview.ErrorCode);
        var row = preview.DiffRows.Single(r => r.Field == "Quarter-chord sweep");
        Equal("7.00->5.50 deg Derived", $"{row.BeforeValue}->{row.AfterValue} {row.Unit} {row.Badge}");
        // Invariant that does not use the row: an x-only chord scale by k about the root leading edge scales tan(sweep) by k.
        double k = preview.AfterEstimates!.RootChordMeters / preview.BeforeEstimates!.RootChordMeters;
        double tanBefore = Math.Tan(double.Parse(row.BeforeValue, CultureInfo.InvariantCulture) * Math.PI / 180);
        double tanAfter = Math.Tan(double.Parse(row.AfterValue, CultureInfo.InvariantCulture) * Math.PI / 180);
        Must(Math.Abs(tanAfter - k * tanBefore) < 5e-4, $"tan(after) {tanAfter} = k {k} x tan(before) {tanBefore}");
        // A sweep edit shows the row too; a section change keeps it.
        Equal("0.00->7.00 deg Derived", Describe(Preview(Baseline(), Sweep("leading", 6.5), Sweep("trailing", 8.5, 0.72))));
    }

    private static string Describe(CadEditPreview preview)
    {
        var row = preview.DiffRows.Single(r => r.Field == "Quarter-chord sweep");
        return $"{row.BeforeValue}->{row.AfterValue} {row.Unit} {row.Badge}";
    }

    private static void RoundTipMinimum()
    {
        var shape = new GeometryEditOp(GeometryEditOpKind.SetTipCornerShape, null, null, null, null, null, null, null, null, CornerShape: "round");
        byte[] round = Preview(Baseline(), shape).CandidateSourceBytes!;
        // The leading tip moves aft by 0.45 m x tan(14.6 deg) = 117.3 mm on a 120.0 mm corner chord: 2.7 mm, under the 5 mm minimum.
        var preview = Preview(round, Sweep("leading", 14.6));
        Equal(TipChord.RefusalCode, preview.ErrorCode);
        Equal("Tip chord can't go below 5 mm (the larger of 5 mm and 2 % of the root chord).", preview.ErrorMessage);
    }
}

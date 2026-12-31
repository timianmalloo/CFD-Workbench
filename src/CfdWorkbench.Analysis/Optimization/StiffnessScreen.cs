using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Optimization;

/// <summary>The state of the stiffness screen that the words of a surface follow.</summary>
public enum StiffnessScreenState
{
    /// <summary>No free control changes a section's size and no limit is stated: no design bends otherwise than the starting wing.</summary>
    NotNeeded,
    /// <summary>No design may bend more at the tip than the starting wing.</summary>
    RelativeFloor,
    /// <summary>No design may bend more at the tip than the limit that a person stated.</summary>
    StatedLimit,
    /// <summary>The record does not show whether its designs were compared.</summary>
    NotRecorded
}

/// <summary>What a stored record says of its stiffness screen. <paramref name="Stored"/> is the rule in the record, or null;
/// <paramref name="State"/> may also be inferred from the evaluations of a record that an older build wrote.</summary>
public sealed record StiffnessReading(OptimizationStiffnessRule? Stored, StiffnessScreenState State);

/// <summary>The designs that the stiffness screen refused: those over the rule, and those that could not be sized.</summary>
public sealed record StiffnessRefusals(int OverRule, int NotSized);

/// <summary>The FR-204 stiffness screen: its rule, how a wing is sized for it, and what a stored record shows of it. Every surface that
/// puts the screen into words or numbers reads it here (docs/proof/optimizer-frozen-stiffness/stated-limit.md).</summary>
public static class StiffnessScreen
{
    /// <summary>A stated limit that is not a finite number above zero.</summary>
    public const string LimitRangeCode = "OPT-STIFFNESS-LIMIT-RANGE";
    /// <summary>The starting wing is over the stated limit, so no design is searched.</summary>
    public const string LimitStartCode = "OPT-STIFFNESS-LIMIT-START";
    /// <summary>An older build queued the record: a screened control is free and no rule is stored.</summary>
    public const string RuleMissingCode = "OPT-STIFFNESS-RULE-MISSING";
    /// <summary>The stored limit was stated for a construction or a laminate that this build does not size.</summary>
    public const string BasisCode = "OPT-STIFFNESS-BASIS";
    /// <summary>The sizing gave no finite deflection: the wing has no size to compare, so it is not sized rather than softer.</summary>
    public const string NonFiniteCode = "STIFFNESS-NONFINITE";

    // With the relative floor, load and modulus cancel: both wings have the same. A stated limit has its meaning only with them, so its
    // stored rule names them. A change here, or in the load of Spec, is a new value of the stored basis.
    internal const string Construction = StiffnessConstructions.MonolithicSpar;
    internal const string LaminateId = "ud-sm-carbon-135";

    /// <summary>The rule of a run that is being defined; null when none is needed.</summary>
    internal static OptimizationStiffnessRule? RuleFor(IEnumerable<OptimizationVariable> variables, double? statedLimit)
    {
        if (statedLimit is { } limit)
            return new OptimizationStiffnessRule(OptimizationRecords.StiffnessStatedLimit, OptimizationRecords.StiffnessBasisMaxPointLoad, limit, Construction, LaminateId);
        return OptimizationValidator.IsStiffnessScreened(variables)
            ? new OptimizationStiffnessRule(OptimizationRecords.StiffnessRelativeFloor, OptimizationRecords.StiffnessBasisMaxPointLoad)
            : null;
    }

    /// <summary>What a stored record says. The order of the rows is that of the design, section 4.</summary>
    public static StiffnessReading Read(OptimizationExperiment record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (!OptimizationRecords.Verify(record)) return new(null, StiffnessScreenState.NotRecorded);
        if (record.Definition.StiffnessRule is { } stored) return new(stored, StateOf(stored));
        if (!OptimizationValidator.IsStiffnessScreened(record.Definition.Variables)) return new(null, StiffnessScreenState.NotNeeded);
        // Every build that wrote one of these codes without a rule applied the relative floor.
        return new(null, record.Evaluations.Any(e => IsOverRule(e) || IsNotSized(e)) ? StiffnessScreenState.RelativeFloor : StiffnessScreenState.NotRecorded);
    }

    internal static StiffnessScreenState StateOf(OptimizationStiffnessRule? rule) => rule?.Rule switch
    {
        null => StiffnessScreenState.NotNeeded,
        OptimizationRecords.StiffnessStatedLimit => StiffnessScreenState.StatedLimit,
        _ => StiffnessScreenState.RelativeFloor
    };

    /// <summary>The refused designs, from the stored codes; null when the record does not show that a screen ran.</summary>
    public static StiffnessRefusals? Count(OptimizationExperiment record) =>
        Read(record).State is StiffnessScreenState.RelativeFloor or StiffnessScreenState.StatedLimit
            ? new(record.Evaluations.Count(IsOverRule), record.Evaluations.Count(IsNotSized))
            : null;

    private static bool IsOverRule(OptimizationEvaluation evaluation) => evaluation.RefusalCode == OptimizationEngine.StiffnessDeflectionCode;

    private static bool IsNotSized(OptimizationEvaluation evaluation) =>
        evaluation.RefusalCode?.StartsWith("STIFFNESS-", StringComparison.Ordinal) == true;

    internal static bool LimitInRange(double limit) => double.IsFinite(limit) && limit > 0;

    /// <summary>The engine applies the stored rule and decides none of its own: it refuses a definition whose rule is missing, or was
    /// stated for a wing built otherwise than the one it sizes.</summary>
    internal static void RequireRule(OptimizationDefinition definition)
    {
        if (definition.StiffnessRule is not { } rule)
        {
            if (OptimizationValidator.IsStiffnessScreened(definition.Variables))
                throw new ContractError(RuleMissingCode, OptimizationCopy.StiffnessRuleMissingRefusal);
            return;
        }
        if (IsOfAnotherWing(rule))
            throw new ContractError(BasisCode, OptimizationCopy.StiffnessBasisRefusal(rule));
    }

    /// <summary>The limit was stated for a construction or a laminate that this build does not size, so its value means nothing here.</summary>
    internal static bool IsOfAnotherWing(OptimizationStiffnessRule rule) =>
        rule.Rule == OptimizationRecords.StiffnessStatedLimit && (rule.Construction != Construction || rule.LaminateId != LaminateId);

    internal static double LoadN(IReadOnlyList<OptimizationOperatingPoint> points) => points.Max(p => p.RequiredLoadN);

    /// <summary>The tip deflection of one wing under the largest point load, in percent of semispan (a stiffness sizing, nothing about
    /// strength), or the sizing engine's refusal code. The goal seeker reads the same function.</summary>
    internal static (double? Percent, string? RefusalCode) TipDeflection(byte[] source, IReadOnlyList<OptimizationOperatingPoint> points,
        Func<byte[], StiffnessSpecInput, StiffnessSizingResult> size)
    {
        var spec = new StiffnessSpecInput(Construction, LaminateId, 0.0, LoadN(points));
        try
        {
            double percent = size(source, spec).OneG.TipDeflectionPercentSemispan;
            return double.IsFinite(percent) ? (percent, null) : (null, NonFiniteCode);
        }
        catch (ContractError ex) { return (null, ex.Code); }
    }

    /// <summary>The starting wing's own value for a stored stated limit, derived from the pinned source; null when it cannot be derived.</summary>
    internal static double? StartPercent(OptimizationExperiment record, Func<string, byte[]?>? sourceOf)
    {
        if (Read(record) is not { Stored: { } rule, State: StiffnessScreenState.StatedLimit } || IsOfAnotherWing(rule)) return null;
        return sourceOf?.Invoke(record.Definition.DesignRef.AcceptedId) is { } source
            ? TipDeflection(source, record.Definition.OperatingPoints, StiffnessSizingEngine.Evaluate).Percent
            : null;
    }
}

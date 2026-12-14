using System.Globalization;

namespace CfdWorkbench.Core.Assistant;

/// <summary>What one operation of a geometry-edit proposal did: applied (<see cref="RefusalCode"/> null) or refused with a typed code.</summary>
public sealed record AssistantOpOutcome(int Index, GeometryEditOpKind Kind, string? RefusalCode, string Detail, double? LimitMeters = null, string? LimitRail = null)
{
    public bool Applied => RefusalCode is null;
}

/// <summary>
/// The bytes a geometry-edit proposal produces from its base revision (FR-002, G7). All or nothing: when any operation is refused,
/// <see cref="Bytes"/> are the base bytes and <see cref="RefusalCode"/> is that operation's code.
/// </summary>
public sealed record AssistantEditPlan(byte[] BaseBytes, byte[] Bytes, IReadOnlyList<AssistantOpOutcome> Ops)
{
    public AssistantOpOutcome? Refused => Ops.FirstOrDefault(op => !op.Applied);
    public string? RefusalCode => Refused?.RefusalCode;
    public bool Admitted => Refused is null;
}

/// <summary>
/// The pure function from a base document and a validated <see cref="GeometryEditDraftSpec"/> to the bytes the app commits (FR-002).
/// It reads no session state: the preview and the commit are the same bytes because the commit takes these bytes
/// (<see cref="AuthoringSession.CommitAssistantEdit"/>). Every operation is applied in order, each to the bytes the previous one left;
/// one refusal refuses the whole proposal. A delta acts on the point at its eta and never on a nearer one.
/// </summary>
public static class AssistantEditPlanner
{
    // Point and station etas are written to 7 decimals; a proposal's eta names a point when it is within this of one.
    internal const double EtaTolerance = 1e-6;

    private static readonly (string Channel, string Curve)[] EditableChannels =
    [
        ("elevation", "dihedral"),
        ("leading", "leading"),
        ("thickness", "thickness"),
        ("trailing", "trailing"),
        ("twist", "twist")
    ];

    public static AssistantEditPlan Plan(byte[] baseSource, GeometryEditDraftSpec draft) => Plan(baseSource, draft, null);

    public static IReadOnlyList<double> StationEtas(byte[] baseSource)
    {
        ArgumentNullException.ThrowIfNull(baseSource);
        return FoilSource.Parse(baseSource).Definition?.Assignments.Select(a => a.Eta).ToArray() ?? [];
    }

    public static IReadOnlyDictionary<string, IReadOnlyList<double>> MovableChannelEtas(byte[] baseSource)
    {
        ArgumentNullException.ThrowIfNull(baseSource);
        var result = new Dictionary<string, IReadOnlyList<double>>(StringComparer.Ordinal);
        if (FoilSource.Parse(baseSource).Definition is null)
            return result;
        foreach (var (channel, curve) in EditableChannels)
        {
            double[] etas = Channels.View(baseSource, curve, "Accepted", 0).Points
                .Where(p => p.Freedom is PointFreedom.Free or PointFreedom.ValueOnly &&
                            p.Role is not (PointRole.AnchorHandle or PointRole.RootHandle or PointRole.TipHandle))
                .Select(p => p.Eta)
                .ToArray();
            if (etas.Length > 0)
                result[channel] = etas;
        }
        return result;
    }

    internal static AssistantEditPlan Plan(byte[] baseSource, GeometryEditDraftSpec draft, StationGrid? grid)
    {
        ArgumentNullException.ThrowIfNull(baseSource);
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Operations.Count == 0)
            return new(baseSource, baseSource, [new(-1, GeometryEditOpKind.ChannelDelta, "AI-NO-OP", "The proposal has no edits. Nothing changed.")]);
        byte[] bytes = baseSource;
        var outcomes = new List<AssistantOpOutcome>(draft.Operations.Count);
        for (int index = 0; index < draft.Operations.Count; index++)
        {
            var op = draft.Operations[index];
            try
            {
                (bytes, string detail) = Apply(bytes, op, grid);
                outcomes.Add(new(index, op.Kind, null, detail));
            }
            catch (ContractError error)
            {
                outcomes.Add(new(index, op.Kind, error.Code, error.Message, error.Data[GuidedEditCompiler.LimitKey] as double?, error.Data[GuidedEditCompiler.RailKey] as string));
                return new(baseSource, baseSource, outcomes);
            }
        }
        return new(baseSource, bytes, outcomes);
    }

    private static (byte[] Bytes, string Detail) Apply(byte[] bytes, GeometryEditOp op, StationGrid? grid) => op.Kind switch
    {
        GeometryEditOpKind.ChannelDelta => ChannelDelta(bytes, op),
        GeometryEditOpKind.AddStation => AddStation(bytes, Eta(op), grid),
        GeometryEditOpKind.RemoveStation => RemoveStation(bytes, Eta(op), grid),
        GeometryEditOpKind.AssignProfile => throw new ContractError("AI-OP-UNSUPPORTED",
            "Assigning a section from the assistant isn't available yet. Use the section editor. Nothing changed."),
        GeometryEditOpKind.LockChange => throw new ContractError("AI-OP-UNSUPPORTED",
            "Locking a point from the assistant isn't available yet. Nothing changed."),
        _ => GuidedEditCompiler.Apply(bytes, op)
    };

    private static double Eta(GeometryEditOp op) =>
        op.Eta is { } eta && double.IsFinite(eta) && eta is >= 0 and <= 1 ? eta : throw new ContractError("DSL-RANGE", "The edit has no position along the span. Nothing changed.");

    private static (byte[] Bytes, string Detail) ChannelDelta(byte[] bytes, GeometryEditOp op)
    {
        string curve = op.Channel switch
        {
            "elevation" => "dihedral",
            "leading" or "trailing" or "twist" or "thickness" => op.Channel,
            _ => throw new ContractError("DSL-TARGET", $"Channel '{op.Channel}' can't be edited. Nothing changed.")
        };
        double eta = Eta(op);
        double delta = op.DeltaValue is { } value && double.IsFinite(value) ? value : throw new ContractError("DSL-UNIT", "The edit has no amount. Nothing changed.");
        // The curve's own units: metres for lengths, degrees for twist, a ratio for thickness.
        double amount = op.Unit switch
        {
            "m" or "deg" or "ratio" => delta,
            "mm" => delta / 1000.0,
            "%" => delta / 100.0,
            _ => throw new ContractError("DSL-UNIT", $"Unit '{op.Unit}' isn't valid for {op.Channel}. Nothing changed.")
        };
        var parsed = SessionSource.Parse(bytes);
        var point = Channels.View(bytes, curve, "Accepted", 0).Points
            .FirstOrDefault(p => Math.Abs(p.Eta - eta) <= EtaTolerance && p.Role is not (PointRole.AnchorHandle or PointRole.RootHandle or PointRole.TipHandle));
        if (point is null)
            throw new ContractError("AI-NO-POINT-AT-ETA",
                $"There is no {op.Channel} point at {Percent(eta)} of the span. Add one there first. Nothing changed.");
        var (next, _, _) = AuthoringSession.PlanGroupValue(parsed, new GroupValueCommand(curve, [point.Id], GroupValueMode.MoveBy, GroupValueAxis.Value, amount));
        return (next, $"{op.Channel} at {Percent(eta)}: moved by {delta.ToString("G", CultureInfo.InvariantCulture)} {op.Unit}");
    }

    private static (byte[] Bytes, string Detail) AddStation(byte[] bytes, double eta, StationGrid? grid)
    {
        string etaText = Percent(eta);
        var plan = StationEdits.Promote(bytes, eta, etaText, parsed => Geometry.Assess(parsed), grid);
        var report = plan.Preview;
        if (!report.Admitted) throw new ContractError(report.RefusalCode!, report.Reason!);
        if (report.Regime == "R2")
            throw new ContractError("STATION-INEXACT", $"A station at {etaText} would change the loft by " +
                (report.DeviationMeters * 1e6).ToString("F1", CultureInfo.InvariantCulture) + " µm, so the assistant doesn't add it. Nothing changed.");
        return (plan.Candidate!, $"station added at {etaText}");
    }

    private static (byte[] Bytes, string Detail) RemoveStation(byte[] bytes, double eta, StationGrid? grid)
    {
        var definition = SessionSource.Parse(bytes).Definition ?? throw new ContractError("DSL-PATCH");
        int index = Array.FindIndex(definition.Assignments, station => Math.Abs(station.Eta - eta) <= EtaTolerance);
        if (index < 0)
            throw new ContractError("AI-NO-STATION-AT-ETA", $"There is no station at {Percent(eta)} of the span. Nothing changed.");
        var plan = StationEdits.Remove(bytes, index, grid);
        if (!plan.Preview.Admitted)
            throw new ContractError("STATION-REMOVE-ACCEPTANCE", "Removing the station at " + Percent(eta) + " would change the loft by " +
                (plan.Preview.DeviationMeters * 1e6).ToString("F1", CultureInfo.InvariantCulture) + " µm, above the 10 µm limit. Nothing changed.");
        return (plan.Candidate!, $"station removed at {Percent(eta)}");
    }

    private static string Percent(double eta) => (eta * 100).ToString("0.##", CultureInfo.InvariantCulture) + " %";
}

using System.Globalization;
using CfdWorkbench.Core;

namespace CfdWorkbench.Azure;

/// <summary>One line of the consent view: what the person agrees to.</summary>
public sealed record ConsentFact(string Name, string Value);

/// <summary>
/// The one view that a person confirms before a burst run (spec, A3). Its lines are made from the plan and the price, never typed beside them.
/// No shipped code calls <see cref="Press"/>: there is no screen in this round, so nothing outside the tests can make a consent.
/// </summary>
public sealed class ConsentView
{
    private ConsentView(IReadOnlyList<ConsentFact> facts, DateTimeOffset priceReadAt) => (Facts, PriceReadAt) = (facts, priceReadAt);

    public IReadOnlyList<ConsentFact> Facts { get; }

    /// <summary>Shown beside the price. It is no fact of the consent: the same price read again changes nothing.</summary>
    public DateTimeOffset PriceReadAt { get; }

    public static ConsentView Of(BurstPlan plan, BurstPrice price)
    {
        BurstLimits.Check(plan, price);
        return new ConsentView(FactsOf(plan, price), price.ReadAt);
    }

    /// <summary>The press of the button.</summary>
    internal SpendConsent Press() => new(Facts);

    internal static IReadOnlyList<ConsentFact> FactsOf(BurstPlan plan, BurstPrice price)
    {
        string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        string Money(decimal value) => "$" + value.ToString("0.00##", CultureInfo.InvariantCulture);
        return
        [
            new("Subscription", plan.SubscriptionId.ToString("D")),
            new("Region", plan.Region),
            new("Solver", plan.Solver + " " + plan.SolverVersion),
            new("Case", plan.Kind == BurstCaseKind.Wing ? "3D wing" : "2D section"),
            new("Design revision", plan.Revision.ToString(CultureInfo.InvariantCulture) + " (" + plan.AcceptedId + ")"),
            new("Run key", plan.RunKey),
            new("Project", plan.ProjectId.ToString("D")),
            new("Speed", Number(plan.Op.Speed) + " m/s"),
            new("Angle", Number(plan.Op.AlphaDeg) + " deg"),
            new("Load", plan.Op.Load is { } load ? Number(load) + " N" : "none"),
            new("Depth", plan.Op.HRef is { } depth ? Number(depth) + " m" : "not set"),
            new("Water", Number(plan.Water.TemperatureC) + " C, " + Number(plan.Water.SalinityGPerKg) + " g/kg"),
            new("Computer type", plan.VmSize),
            new("Computers", plan.Computers.ToString(CultureInfo.InvariantCulture)),
            new("Price", Money(price.HourlyRate) + " an hour" + (price.Typed ? ", typed by you" : "")),
            new("Other costs of the run", price.OtherCosts is { } other ? Money(other) : "Not recorded"),
            new("Time limit", ((int)plan.TimeLimit.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " min"),
            new("Your limit", Money(plan.SpendLimit)),
            new("Highest cost", Money(BurstLimits.HighestCost(plan, price)) + ". This is an estimate, and no bound if Azure's own scaling fails while this computer is off."),
            new("What bills when idle", "The two private endpoints, their DNS zones and the storage, until you remove the setup."),
            new("What leaves this computer", "The shape of the wing with no name and no comment, and the settings of the run."),
            new("Where it stays", "In " + plan.Region + ". It is deleted once the result is saved here, or 7 days after the last write."),
            new("Comparison", "Not yet compared with results from Azure x64 computers.")
        ];
    }
}

/// <summary>The act of a person: one view, one use. It holds for exactly the facts that the view showed.</summary>
public sealed class SpendConsent
{
    private readonly IReadOnlyList<ConsentFact> facts;
    private int used;

    internal SpendConsent(IReadOnlyList<ConsentFact> facts) => this.facts = facts;

    /// <summary>Spends the consent on this plan and this price, or throws: it was used, or a fact changed since. Either way it is used up.</summary>
    public SpendPermit Use(BurstPlan plan, BurstPrice price)
    {
        if (Interlocked.Exchange(ref used, 1) != 0)
            throw new ContractError(AzureCodes.ConsentRequired, "This consent was used already. Nothing was started. Look at the cost again and confirm it.");
        var changed = facts.Zip(ConsentView.FactsOf(plan, price)).Where(f => f.First != f.Second)
            .Select(f => f.First.Name + ": it was " + f.First.Value + ", it is " + f.Second.Value).ToList();
        if (changed.Count > 0)
            throw new ContractError(AzureCodes.ConsentRequired, "Nothing was started, because this changed since you looked at it. " + string.Join(". ", changed) + ".");
        return new SpendPermit(plan.RunId);
    }
}

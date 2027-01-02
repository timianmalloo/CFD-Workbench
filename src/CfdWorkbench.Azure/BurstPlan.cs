using System.Globalization;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;

namespace CfdWorkbench.Azure;

/// <summary>The codes of the spec's section A7 that a burst run uses, and nine that it lacks: a run that lives, a busy store, an unreadable store, a lost result, one that is too large, one that is not saved, a changed design, no answer, an unknown answer.</summary>
public static class AzureCodes
{
    public const string ConsentRequired = "AZ-CONSENT-REQUIRED", SpendCap = "AZ-SPEND-CAP-EXCEEDED", RequestInvalid = "AZ-REQUEST-INVALID",
        Quota = "AZ-QUOTA-EXHAUSTED", SignIn = "AZ-AUTH-REQUIRED", Rights = "AZ-RBAC-INSUFFICIENT", Backend = "CFD-BACKEND-UNSUPPORTED",
        RunLives = "AZ-RUN-LIVES", StoreBusy = "AZ-STORE-BUSY", StoreUnreadable = "AZ-STORE-UNREADABLE", ResultMissing = "AZ-RESULT-MISSING",
        SetupMissing = "AZ-SETUP-MISSING", NoAnswer = "AZ-NO-ANSWER", Unexpected = "AZ-ANSWER-UNKNOWN",
        BundleHash = "AZ-BUNDLE-HASH", BundleUnsafe = "AZ-BUNDLE-PATH", ResultTooLarge = "AZ-RESULT-TOO-LARGE", NotSaved = "AZ-RESULT-NOT-SAVED", DesignChanged = "AZ-DESIGN-CHANGED";
}

public enum BurstCaseKind { Section, Wing }

/// <summary>What one burst run is: one point, one job, one computer. <paramref name="RunId"/> is a random value made here; it names the job and the run row.</summary>
public sealed record BurstPlan(
    Guid RunId, string RunKey, Guid ProjectId, string AcceptedId, int Revision, BurstCaseKind Kind, string Solver, string SolverVersion, Guid SubscriptionId, string Region,
    string VmSize, int Computers, TimeSpan TimeLimit, decimal SpendLimit, OperatingPoint Op, WaterRecord Water)
{
    public string JobId => JobIdOf(RunId);

    public static string JobIdOf(Guid runId) => BurstLimits.JobPrefix + runId.ToString("N");
}

/// <summary>
/// The rate for one computer and one hour. <paramref name="OtherCosts"/> are the private endpoints, the DNS zones and the disk for the time of
/// the run; null when the price service did not give them, and then the view says that they are not recorded.
/// </summary>
public sealed record BurstPrice(decimal HourlyRate, decimal? OtherCosts, bool Typed, DateTimeOffset ReadAt);

/// <summary>The limits of a burst run (spec, A4), checked before anything is sent.</summary>
public static partial class BurstLimits
{
    public const string JobPrefix = "cfdw-";

    /// <summary>The node starts before the task and stays after it, and Azure bills it for both.</summary>
    public static readonly TimeSpan NodeTail = TimeSpan.FromMinutes(30);

    /// <summary>The node ends its own work this long before the job's limit, so that the results still upload.</summary>
    public static readonly TimeSpan UploadReserve = TimeSpan.FromMinutes(15);

    /// <summary>A price that is older is read again before a run is sent.</summary>
    public static readonly TimeSpan PriceLife = TimeSpan.FromDays(1);

    public static TimeSpan LongestTime(BurstCaseKind kind) => kind == BurstCaseKind.Wing ? TimeSpan.FromHours(4) : TimeSpan.FromHours(1);

    /// <summary>With less than this left, the node ends before the mesh. Provisional: no run was timed there.</summary>
    public static TimeSpan LeastWork(BurstCaseKind kind) => TimeSpan.FromMinutes(kind == BurstCaseKind.Wing ? 60 : 20);

    /// <summary>The highest cost, rounded up to a cent. An estimate from the price at consent; it is no bound if Azure's own scaling fails.</summary>
    public static decimal HighestCost(BurstPlan plan, BurstPrice price) =>
        Math.Ceiling((price.HourlyRate * plan.Computers * (decimal)(plan.TimeLimit + NodeTail).TotalHours + (price.OtherCosts ?? 0)) * 100) / 100;

    /// <summary>Throws the first refusal. A plan that passes may be shown for consent.</summary>
    /// <param name="longest">The longest time of a run that is not the app's: the tool of the campaign has its own, by the cost that it shows. Null: <see cref="LongestTime"/>.</param>
    public static void Check(BurstPlan plan, BurstPrice price, TimeSpan? longest = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(price);
        if (plan is not { Solver: "openfoam-esi", SolverVersion: "v2512" })
            throw new ContractError(AzureCodes.Backend, "A burst run solves with OpenFOAM ESI v2512 only. Nothing was sent.");
        Valid(plan.RunId != Guid.Empty && plan.ProjectId != Guid.Empty, "run or project id");
        Valid(Key().IsMatch(plan.RunKey), "run key");
        Valid(Guid.TryParseExact(plan.AcceptedId, "D", out _) && plan.Revision >= 0, "design revision");
        Valid(RegionName().IsMatch(plan.Region), "region");
        Valid(SizeName().IsMatch(plan.VmSize), "computer type");
        Valid(plan.Computers == 1, "number of computers");
        Valid(double.IsFinite(plan.Op.Speed) && plan.Op.Speed > 0, "speed");
        Valid(double.IsFinite(plan.Op.AlphaDeg), "angle");
        Valid(plan.Op.Load is null || double.IsFinite(plan.Op.Load.Value), "load");
        Valid(plan.Op.HRef is null || double.IsFinite(plan.Op.HRef.Value), "depth");
        Valid(double.IsFinite(plan.Water.TemperatureC) && double.IsFinite(plan.Water.SalinityGPerKg), "water");
        Valid(plan.TimeLimit > UploadReserve + LeastWork(plan.Kind) && plan.TimeLimit <= (longest ?? LongestTime(plan.Kind)) && plan.TimeLimit.Ticks % TimeSpan.TicksPerMinute == 0, "time limit");
        Valid(plan.SpendLimit > 0, "spend limit");
        Valid(price.HourlyRate > 0 && price.OtherCosts is null or >= 0, "price");
        decimal cost = HighestCost(plan, price);
        if (cost > plan.SpendLimit)
            throw new ContractError(AzureCodes.SpendCap, string.Create(CultureInfo.InvariantCulture, $"This could cost up to ${cost:0.00}. Your limit is ${plan.SpendLimit:0.00}."));
    }

    /// <summary>The refusal names the field and never repeats its value, which may hold anything.</summary>
    private static void Valid(bool holds, string field)
    {
        if (!holds) throw new ContractError(AzureCodes.RequestInvalid, "A setting is not valid: " + field + ". Nothing was sent.");
    }

    [GeneratedRegex(@"\A[a-z][a-z0-9]{2,39}\z", RegexOptions.CultureInvariant)] private static partial Regex RegionName();
    [GeneratedRegex(@"\AStandard_[A-Za-z0-9_]{1,60}\z", RegexOptions.CultureInvariant)] private static partial Regex SizeName();
    [GeneratedRegex(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant)] private static partial Regex Key();
}

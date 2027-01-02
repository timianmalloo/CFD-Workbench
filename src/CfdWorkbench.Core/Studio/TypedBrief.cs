using CfdWorkbench.Core.Notebook;

namespace CfdWorkbench.Core.Studio;

/// <summary>
/// The brief as it is asked now: its document with the values that the person typed as flags in place of those that they replace. The
/// document itself keeps the words (Ruling 413 D7). Who shows or judges a value of the brief takes this one, so no surface sets an older
/// limit, weight or speed beside a newer answer.
/// </summary>
public static class TypedBrief
{
    private static readonly FoilReqTag Stated = new("@stated");

    public static FoilReq2Document Over(FoilReq2Document document, StudioWingBriefArgs typed)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(typed);
        var rider = document.Rider.Fields.ToList();
        var envelope = document.Envelope.ToList();
        var objectives = document.Objectives.ToList();

        // A load in newtons has no weight of a person in it. A typed kit takes the place of every older one, and 0 kg means none.
        if (typed.LoadN is not null) rider.RemoveAll(f => f.Key is "mass" or "kit" or "foil_mass");
        if (typed.MassKg is { } mass)
        {
            rider.RemoveAll(f => f.Key == "mass");
            rider.Insert(0, new("mass", new(mass, "kg"), Stated));
        }
        if (typed.KitKg is { } kit)
        {
            rider.RemoveAll(f => f.Key is "kit" or "foil_mass");
            if (kit > 0) rider.Add(new("kit", new(kit, "kg"), Stated));
        }

        // A flag replaces the size that it names, and the aspect ratio that follows from it.
        if (typed.MaxSpanM is not null || typed.TargetAreaM2 is not null) envelope.RemoveAll(c => c.Key == "target_ar");
        void Constrain(string key, string comparator, FoilReqQty quantity, params string[] replaced)
        {
            envelope.RemoveAll(c => c.Key == key || replaced.Contains(c.Key));
            envelope.Add(new(key, comparator, quantity, false, null, Stated));
        }
        if (typed.MaxSpanM is { } span) Constrain("max_span", "<=", new(Math.Round(span * 1000, 3), "mm"), "min_span");
        if (typed.TargetAreaM2 is { } area) Constrain("target_area", "~", new(Math.Round(area * 1e4, 3), "cm2"));
        if (typed.Taper is { } taper) Constrain("taper", "~", new(taper, null));

        // Typed speeds are the speeds of the wing. What stays is a goal of its own: a stated takeoff speed, drop speed or cavitation speed.
        if (typed.SpeedsKn is not null)
            objectives.RemoveAll(o => o.Key is "cruise_speed" or "top_speed" or "max_speed" || (o.Key == "takeoff_speed" && o.Tag.Kind != Stated.Kind));

        return document with
        {
            Brief = string.IsNullOrWhiteSpace(typed.Discipline) ? document.Brief : document.Brief with { Discipline = typed.Discipline.Trim() },
            Rider = new(rider), Envelope = envelope, Objectives = objectives,
            Water = typed.DepthM is { } depth ? document.Water with { DepthRef = new(depth, "m"), DepthRefTag = Stated, DepthExplicitUnknown = false } : document.Water
        };
    }
}

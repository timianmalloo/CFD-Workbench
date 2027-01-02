namespace CfdWorkbench.Core.WingDesign;

public enum PrincipleCategory
{
    SEC,
    PLAN,
    ARCH,
    TWIST,
    MFG
}

public enum PrincipleConfidence
{
    Verified,
    Inferred,
    Flagged
}

public sealed record DesignPrinciple(
    string RuleId,
    string Title,
    PrincipleCategory Category,
    string Rationale,
    string SourceRef,
    PrincipleConfidence Confidence);

/// <summary>
/// Versioned 20-rule hydrofoil design principle rulebook (<c>K3D-*</c>, <c>FR-146</c>, <c>k3d-wing/1</c>).
/// Pure zero-I/O Core dimension.
/// </summary>
public static class DesignPrincipleRulebook
{
    public const string RulebookVersion = "k3d-wing/1";
    private const string SourceDoc = "docs/knowledge/hydrofoil-3d-wing-optimization/principles-and-physics.md";

    private static readonly IReadOnlyList<DesignPrinciple> Rules =
    [
        new("K3D-SEC-01",
            "Root structural thickness and junction control",
            PrincipleCategory.SEC,
            "Root station carries peak bending moment and mast-junction interference, calling for 11-14% thickness with controlled Cm0.",
            SourceDoc + "#K3D-SEC-01",
            PrincipleConfidence.Verified),
        new("K3D-SEC-02",
            "Mid-span cavitation-bucket and cruise L/D section",
            PrincipleCategory.SEC,
            "Mid-span generates the majority of lift and sets cruise L/D and cavitation speed using an 8.5-11% bucket section screened across Ncrit 2 and 4.",
            SourceDoc + "#K3D-SEC-02",
            PrincipleConfidence.Verified),
        new("K3D-SEC-03",
            "Low-Reynolds tip recovery and ventilation resistance",
            PrincipleCategory.SEC,
            "Outboard tips operate at 2x-4x lower Reynolds number and benefit from thinner 7-9.5% sections with gentle pressure recovery and lower camber.",
            SourceDoc + "#K3D-SEC-03",
            PrincipleConfidence.Inferred),
        new("K3D-SEC-04",
            "Smooth spanwise aerodynamic lofting continuity",
            PrincipleCategory.SEC,
            "Loft root, mid, and tip stations with cubic B-spline continuity while avoiding abrupt jumps in max-thickness or max-camber chord location.",
            SourceDoc + "#K3D-SEC-04",
            PrincipleConfidence.Inferred),
        new("K3D-SEC-05",
            "Multi-Ncrit fragility and multi-CL screening",
            PrincipleCategory.SEC,
            "Screen every section across Ncrit 2 and 4 and multiple lift coefficients to expose fragile laminar buckets that jump in drag in turbulent chop.",
            SourceDoc + "#K3D-SEC-05",
            PrincipleConfidence.Verified),
        new("K3D-SEC-06",
            "Clean-room Gen catalog foundation before shape refinement",
            PrincipleCategory.SEC,
            "Seed every wing strictly from admitted clean-room Gen catalog sections rather than copying cite-only LINK or unlicenced coordinates.",
            SourceDoc + "#K3D-SEC-06",
            PrincipleConfidence.Verified),
        new("K3D-SEC-07",
            "Gentle bubble ramps for narrow high-AR tips",
            PrincipleCategory.SEC,
            "On narrow high-AR wingtips around Re 1.5e5-3.5e5, use gentle bubble-ramp recovery instead of flat rooftops ending in steep recovery cliffs.",
            SourceDoc + "#K3D-SEC-07",
            PrincipleConfidence.Verified),
        new("K3D-SEC-08",
            "Unloading aft camber for fuselage system trim",
            PrincipleCategory.SEC,
            "Forward-balanced or lightly reflexed trailing camber limits |Cm0| and reduces stabilizer trim-drag penalty on compact 560-700 mm fuselages.",
            SourceDoc + "#K3D-SEC-08",
            PrincipleConfidence.Flagged),
        new("K3D-SEC-09",
            "Suction-peak air-dam cap against surface ventilation",
            PrincipleCategory.SEC,
            "Capping upper-surface suction peak across alpha 0-6 deg with a moderately rounded leading edge resists inward air entrainment when a tip breaches.",
            SourceDoc + "#K3D-SEC-09",
            PrincipleConfidence.Flagged),
        new("K3D-PLAN-01",
            "Induced versus profile drag aspect-ratio balance",
            PrincipleCategory.PLAN,
            "High aspect ratio lowers induced drag at high takeoff and glide CL, whereas high-speed foils balance AR against low-Re chord shrinkage.",
            SourceDoc + "#K3D-PLAN-01",
            PrincipleConfidence.Verified),
        new("K3D-PLAN-02",
            "Elliptical versus Prandtl bell spanload targeting",
            PrincipleCategory.PLAN,
            "Elliptical spanload minimizes induced drag at fixed span, whereas Prandtl bell-shifted outlines unload tips to cap root bending moment.",
            SourceDoc + "#K3D-PLAN-02",
            PrincipleConfidence.Verified),
        new("K3D-PLAN-03",
            "Taper ratio and tip-Reynolds floor enforcement",
            PrincipleCategory.PLAN,
            "High taper reduces root bending moment and roll inertia, bounded by tip Reynolds number and the physical minimum tip chord.",
            SourceDoc + "#K3D-PLAN-03",
            PrincipleConfidence.Verified),
        new("K3D-PLAN-04",
            "Quarter-chord sweep coupling to trim and roll",
            PrincipleCategory.PLAN,
            "Aft sweep shifts aerodynamic center rearward, adds positive effective dihedral, and induces passive bend-twist washout under upward load.",
            SourceDoc + "#K3D-PLAN-04",
            PrincipleConfidence.Verified),
        new("K3D-ARCH-01",
            "Dihedral versus anhedral roll-sideslip response",
            PrincipleCategory.ARCH,
            "Positive dihedral increases restoring roll stability, while anhedral loosens rail-to-rail carving and keeps tips deeper during banked turns.",
            SourceDoc + "#K3D-ARCH-01",
            PrincipleConfidence.Verified),
        new("K3D-ARCH-02",
            "Outer wing droops: the tips stay deeper in a banked turn",
            PrincipleCategory.ARCH,
            "A flat inner span transitioning to progressive outer anhedral combines mast-junction orthogonality with deeper tip submergence and agility.",
            SourceDoc + "#K3D-ARCH-02",
            PrincipleConfidence.Inferred),
        new("K3D-ARCH-03",
            "Free-surface submergence and honest breach scope",
            PrincipleCategory.ARCH,
            "Steady VLM and strip models estimate tip submergence margin at bank angle, while two-phase ventilation physics requires targeted 3D multiphase RANS.",
            SourceDoc + "#K3D-ARCH-03",
            PrincipleConfidence.Flagged),
        new("K3D-TWIST-01",
            "Inboard-first stall progression via washout",
            PrincipleCategory.TWIST,
            "Moderate outer washout ensures the inboard root reaches stall first, relieving root bending moment and softening tip breach behavior.",
            SourceDoc + "#K3D-TWIST-01",
            PrincipleConfidence.Verified),
        new("K3D-TWIST-02",
            "High-speed negative tip-lift and lower-surface guard",
            PrincipleCategory.TWIST,
            "Bound total washout so outer strips stay at positive local Cl at V_max and avoid pressure-side suction spikes and inverted tip drag.",
            SourceDoc + "#K3D-TWIST-02",
            PrincipleConfidence.Verified),
        new("K3D-TWIST-03",
            "Sweep bend-twist hydroelastic awareness",
            PrincipleCategory.TWIST,
            "Swept high-AR carbon wings twist under flying load, so jig twist differs from loaded twist and calls for explicit deflection and FSI awareness.",
            SourceDoc + "#K3D-TWIST-03",
            PrincipleConfidence.Verified),
        new("K3D-MFG-01",
            "Finite trailing-edge floor (not modelled) and root spar/bolt volume",
            PrincipleCategory.MFG,
            "Maintain at least a 0.40 mm physical trailing-edge thickness floor across span and place root max thickness near 33-35% c for spar caps and M6/M8 bolts.",
            SourceDoc + "#K3D-MFG-01",
            PrincipleConfidence.Inferred),
    ];

    private static readonly IReadOnlyDictionary<string, DesignPrinciple> ById =
        Rules.ToDictionary(r => r.RuleId, StringComparer.Ordinal);

    public static IReadOnlyList<DesignPrinciple> GetAll() => Rules;

    public static IReadOnlyList<DesignPrinciple> ByCategory(PrincipleCategory category) =>
        Rules.Where(r => r.Category == category).ToArray();

    public static IReadOnlyList<DesignPrinciple> ByCategory(string category)
    {
        if (string.IsNullOrWhiteSpace(category) ||
            !Enum.TryParse<PrincipleCategory>(category.Trim(), ignoreCase: true, out var parsed) ||
            !Enum.IsDefined(parsed))
        {
            throw new ContractError("WING-RULE-UNKNOWN", $"Unknown design principle category '{category}'.");
        }
        return ByCategory(parsed);
    }

    public static bool TryGet(string ruleId, out DesignPrinciple? rule)
    {
        if (string.IsNullOrWhiteSpace(ruleId))
        {
            rule = null;
            return false;
        }
        return ById.TryGetValue(ruleId.Trim(), out rule);
    }

    public static DesignPrinciple RequireKnown(string ruleId)
    {
        if (!TryGet(ruleId, out var rule) || rule is null)
            throw new ContractError("WING-RULE-UNKNOWN", $"Unknown design principle rule '{ruleId}'.");
        return rule;
    }

    public static IReadOnlyList<DesignPrinciple> ValidateCitations(IEnumerable<string> ruleIds)
    {
        ArgumentNullException.ThrowIfNull(ruleIds);
        var resolved = new List<DesignPrinciple>();
        foreach (string id in ruleIds)
            resolved.Add(RequireKnown(id));
        if (resolved.Count == 0)
            throw new ContractError("WING-RULE-UNKNOWN", "At least one design principle rule ID is required.");
        return resolved;
    }
}

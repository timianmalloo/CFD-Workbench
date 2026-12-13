namespace CfdWorkbench.Core.Studio;

/// <summary>
/// The scope boundary every stiffness readout carries (ADR-0017 Decision 2): the numbers size a foil, they never sign it off. The
/// <see cref="Disclosure"/> sentence is the one copy every receipt, tooltip, 3D 2g ghost caption and verdict row shows; it holds none of
/// the LAB-01 banned words.
/// </summary>
public static class StiffnessScope
{
    /// <summary>The grammar token <c>FoilReq 2.0</c> writes as <c>scope : "…";</c> in every <c>StiffnessBlock</c>.</summary>
    public const string SizingOnly = "sizing-only-not-structural-signoff";

    public const string Disclosure =
        "Sizing estimate only: a 1D beam model, not a structural sign-off. Ply drop-offs, core shear, local buckling, joints and fatigue are not modelled.";
}

/// <summary>The two cross-section constructions the sizing model admits; the strings are the <c>FoilReq 2.0</c> grammar tokens.</summary>
public static class StiffnessConstructions
{
    /// <summary>One solid laminate section: bending inertia ∝ c·h³ (KB 12 §3).</summary>
    public const string MonolithicSpar = "monolithic_spar";

    /// <summary>A thin laminate skin over an inert core: bending inertia ∝ t_s·c·h², torsion by Bredt–Batho (KB 12 §3).</summary>
    public const string SkinOverCore = "skin_over_core";
}

/// <summary>How the semispan load is spread: <c>elliptic</c> is the induced-drag-optimal lift shape, <c>uniform</c> the closed-form check case.</summary>
public static class StiffnessLoadShapes
{
    public const string Elliptic = "elliptic";

    public const string Uniform = "uniform";
}

/// <summary>
/// One vetted KB 12 laminate. <see cref="YoungModulusPa"/> is the spanwise bending modulus (E1 for a UD laminate) and
/// <see cref="ShearModulusPa"/> the in-plane shear modulus that carries torsion (G12). <see cref="SupportsFiberBias"/> is false for an
/// isotropic metal, whose fibre bias is ignored because it has no fibres to couple bending into twist.
/// </summary>
public sealed record LaminatePreset(string Id, string Label, double YoungModulusPa, double ShearModulusPa, double DensityKgPerM3, bool SupportsFiberBias);

/// <summary>The five KB 12 laminate presets (table in KB 12 §5, epoxy 120 °C cure, dry, Vf 60 % UD / 50 % fabric; aluminium L65).</summary>
public static class StiffnessLaminates
{
    private static readonly LaminatePreset[] Presets =
    [
        new("ud-hm-carbon-175", "HM carbon UD, E1 175 GPa", 175e9, 5e9, 1600, true),
        new("ud-sm-carbon-135", "Standard carbon UD, E1 135 GPa", 135e9, 5e9, 1600, true),
        new("woven-carbon-70", "Standard carbon fabric 0/90, E 70 GPa", 70e9, 5e9, 1600, true),
        new("e-glass-40", "E-glass UD, E1 40 GPa", 40e9, 4e9, 1900, true),
        new("alu-6061-72", "Aluminium, E 72 GPa", 72e9, 25e9, 2700, false),
    ];

    public static IReadOnlyList<LaminatePreset> All => Presets;

    /// <summary>The preset with this id; an unknown id is a caller error, never a silent default.</summary>
    public static LaminatePreset GetLaminate(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        foreach (var preset in Presets)
            if (string.Equals(preset.Id, id, StringComparison.Ordinal)) return preset;
        throw new ContractError("STIFFNESS-LAMINATE", "unknown laminate preset '" + id + "'.");
    }
}

/// <summary>One point of a section outline: <paramref name="X"/> along the chord from the leading edge, <paramref name="Z"/> up, both in metres.</summary>
public readonly record struct SectionPoint(double X, double Z);

/// <summary>
/// Tier-0 properties of one section, about its own neutral axes (metres, m², m⁴). <see cref="Area"/> is the load-carrying material area
/// (the whole polygon for a monolithic spar, the skin ring for skin-over-core); <see cref="EnclosedArea"/> is the area inside the outline.
/// <see cref="Ixx"/> is flap bending (about the horizontal chordwise axis through <see cref="NeutralZ"/>), <see cref="Izz"/> edgewise
/// bending about <see cref="NeutralX"/>, and <see cref="J"/> the Saint-Venant / Bredt–Batho torsion constant.
/// </summary>
public sealed record SectionInertia(double Area, double EnclosedArea, double NeutralX, double NeutralZ, double Ixx, double Izz, double J);

/// <summary>
/// The Studio's stiffness request (the <c>StiffnessBlock</c> of <c>FoilReq 2.0</c>). <see cref="TotalLoadNewtons"/> is the system load W at
/// 1g; each semispan carries <c>load_factor · W / 2</c>. <see cref="FiberBiasDeg"/> is positive for fibres toward the leading edge, which
/// washes the tip out (nose-down); it is bounded to ±45°. The aerodynamic centre and elastic axis are chord fractions: their offset is the
/// torque arm, and the default of zero isolates the pure bend–twist effect (put the elastic axis aft of the centre to add the wash-in torque).
/// </summary>
public sealed record StiffnessSpecInput(string Construction, string LaminateId, double FiberBiasDeg, double TotalLoadNewtons)
{
    public double SkinThicknessMeters { get; init; } = 0.0012;

    public double AerodynamicCenterFraction { get; init; } = 0.25;

    public double ElasticAxisFraction { get; init; } = 0.25;

    public string LoadShape { get; init; } = StiffnessLoadShapes.Elliptic;
}

/// <summary>One spine station of a deflected beam: <paramref name="DeflectionZ"/> is metres in the lift direction, <paramref name="TwistDeg"/> degrees with the foil convention (positive is nose-up, so washout is negative).</summary>
public sealed record DeflectedStation(double Eta, double SpanY, double DeflectionZ, double TwistDeg)
{
    public double DeflectionMeters => DeflectionZ;

    public double TwistDegrees => TwistDeg;
}

/// <summary>One load case (1g or 2g) of the sizing: the tip readouts and the 21-station spine the 3D 2g ghost overlay draws.</summary>
public sealed record StiffnessLoadCase(double LoadFactor, double TipDeflectionMeters, double TipDeflectionPercentSemispan, double TipTwistDeg,
    IReadOnlyList<DeflectedStation> Spine);

/// <summary>
/// The derived sizing (never stored): root section, root stiffness, the smallest <c>EI·GJ − K²</c> over the elements (positive by
/// construction), and the 1g and 2g load cases. <see cref="Scope"/> and <see cref="Disclosure"/> travel with every result.
/// </summary>
public sealed record StiffnessSizingResult(string Scope, string Disclosure, string Construction, string LaminateId, double HalfSpanMeters,
    double RootThicknessRatio, SectionInertia RootSection, double RootEi, double RootGj, double RootCouplingK, double MinimumCompliance,
    StiffnessLoadCase OneG, StiffnessLoadCase TwoG);

/// <summary>
/// The beam's per-element data. Element <c>e</c> spans <c>NodeY[e]..NodeY[e+1]</c> and carries constant <c>EI</c> (N·m²), <c>GJ</c> (N·m²),
/// coupling <c>K</c> (N·m², positive washes out), a lift per length <c>q</c> (N/m, up) and a torque per length <c>t</c> (N·m/m,
/// washout-positive: nose-down). The constitutive law is <c>[M; T] = [EI, −K; −K, GJ] · [κ; φ′]</c>.
/// </summary>
public sealed record CoupledBeamInput(IReadOnlyList<double> NodeY, IReadOnlyList<double> ElementEi, IReadOnlyList<double> ElementGj,
    IReadOnlyList<double> ElementK, IReadOnlyList<double> ElementLiftPerLength, IReadOnlyList<double> ElementTorquePerLength);

/// <summary>The solved beam at its nodes, root clamped: deflection (m), slope (rad) and washout twist (rad, positive nose-down).</summary>
public sealed record CoupledBeamSolution(IReadOnlyList<double> NodeY, IReadOnlyList<double> Deflection, IReadOnlyList<double> Slope,
    IReadOnlyList<double> WashoutRadians);

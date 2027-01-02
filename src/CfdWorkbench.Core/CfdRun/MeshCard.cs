using System.Globalization;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// What a person reads after a mesh that failed, or that is not the drawing (FR-375): five parts, and the other choice where there is one. It is
/// worked out from the typed facts of the run and never stored. The window and the command line draw the same texts.
/// </summary>
public sealed record MeshCard(string WhatRan, string WhatHappened, string BestNextStep, string? AlsoPossible, string ChangeToTheFoil, string NotProven)
{
    /// <summary>The parts in order, each with its title.</summary>
    public IReadOnlyList<(string Title, string Text)> Parts =>
    [
        (MeshCardCopy.Ran, WhatRan), (MeshCardCopy.Happened, WhatHappened), (MeshCardCopy.Next, BestNextStep),
        .. AlsoPossible is null ? [] : new[] { (MeshCardCopy.Also, AlsoPossible) },
        (MeshCardCopy.Change, ChangeToTheFoil), (MeshCardCopy.Unproven, NotProven)
    ];
}

/// <summary>
/// How far the cells near the tip may lean before a solve (Ruling 457 D5, Ruling 458 D1). Past means over the product's own warning, unrounded; at
/// the warning itself a mesh is not past it. A winglet is solved only with both angles read and neither past; another wing is solved with a line.
/// </summary>
public static class CellLeanRule
{
    /// <summary>The failure of a winglet whose mesh passed the gate and is not solved.</summary>
    public const string HeldCode = "CFD-WINGLET-HELD";

    /// <summary>Stands on the mesh gate of a winglet that this rule holds and that was solved all the same, watched and outside the app (Ruling 459 D3).</summary>
    public const string WaivedCode = "CFD-WINGLET-WAIVED";

    public static bool OuterPast(CfdCellLean? lean) => lean?.Outer.Degrees > StructuredMeshQuality.OuterTiltWarningDegrees;
    public static bool CornerPast(CfdCellLean? lean) => lean?.Corner.Degrees > StructuredMeshQuality.CornerTiltWarningDegrees;
    public static bool Past(CfdCellLean? lean) => OuterPast(lean) || CornerPast(lean);

    /// <summary>One of the two was not read: no face was looked at, its angle is no number, or the mesher does not read it.</summary>
    public static bool NotMeasured(CfdCellLean? lean) => lean is not { Outer.Degrees: not null, Corner.Degrees: not null };

    /// <summary>Of a wing, never of a 2D section. A wing without a class is not known to be no winglet, so it is held as one.</summary>
    public static bool Holds(CfdFoilClass? foil, CfdCellLean? lean) => (foil is null || FoilClassRule.IsWinglet(foil)) && (Past(lean) || NotMeasured(lean));
}

/// <summary>The words of the foil's class, of every reason of the mesh gate, and of the card (DESIGN.md COPY-2800 to COPY-2927).</summary>
public static class MeshCardCopy
{
    public const string Ran = "What ran", // COPY-2800
        Happened = "What happened", // COPY-2801
        Next = "Best next step", // COPY-2802
        Also = "Also possible", // COPY-2803
        Change = "Change to the foil", // COPY-2804
        Unproven = "Not proven"; // COPY-2805

    public const string ClassNotRecorded = "Foil class not recorded."; // COPY-2806
    public const string NotProvenClause = "not proven for this class"; // COPY-2807
    public const string LeanNotMeasured = "The lean of the cells was not measured."; // COPY-2809
    public const string WingletSolved = "No winglet has been solved yet: forces not verified."; // COPY-2810
    public const string HeldReason = "The mesh passed its checks, but it is a winglet whose cells lean past the warning, or whose lean was not measured. No winglet has been solved yet, so it was not solved."; // COPY-2811
    public const string WingletForces = "The forces of a winglet are not verified."; // COPY-2950
    public const string Waived = "The app holds this winglet before the solve. The hold was waived once, for a watched solve outside the app."; // COPY-2951
    public const string PlaceNotRecorded = "Place not recorded."; // COPY-2812
    public const string WallFailedAfter = "The distance of the first cell from the wall failed its check after the solve."; // COPY-2928

    /// <summary>The names of the classes of every rule version that the product ever wrote.</summary>
    public static string ClassName(string foilClass) => foilClass switch
    {
        FoilClassRule.NotALoft => "Not a loft", // COPY-2813
        FoilClassRule.FrontCorner => "Corner in the front view", // COPY-2814
        FoilClassRule.ClosingTip => "Closing tip", // COPY-2815
        FoilClassRule.CorneredTip => "Cornered tip", // COPY-2816
        FoilClassRule.RoundedCap => "Rounded cap", // COPY-2817
        FoilClassRule.SteepWinglet => "Steep winglet", // COPY-2818
        FoilClassRule.ThinSection => "Thin section", // COPY-2819
        FoilClassRule.ThickSection => "Thick section", // COPY-2820
        FoilClassRule.Winglet => "Winglet", // COPY-2821
        FoilClassRule.PlainTip => "Plain open tip", // COPY-2822
        _ => foilClass
    };

    public static string MesherName(string mesher) => mesher switch
    {
        WingShapeDeviation.StructuredMesher => "The app's wing mesher", // COPY-2823
        FoilClassRule.ClosingTipMesher => "The closing-tip mesher", // COPY-2824
        "gmsh" => "Gmsh",
        "cfmesh" => "cfMesh",
        "snappy" => "snappyHexMesh",
        _ => mesher
    };

    /// <summary>The class with the measure that decided it, and the other rules that held.</summary>
    public static string Class(CfdFoilClass foil, bool computedAfter = false)
    {
        ArgumentNullException.ThrowIfNull(foil);
        string after = computedAfter ? string.Create(CultureInfo.InvariantCulture, $" (by today's rules, version {foil.RuleVersion}; computed after the run)") : ""; // COPY-2825
        string also = foil.Also.Count == 0 ? "" : " Also: " + string.Join(", ", foil.Also.Select(r => $"{ClassName(r).ToLowerInvariant()}{Why(foil, r)}")) + "."; // COPY-2826
        return $"{ClassName(foil.Class)}{after}{Why(foil, foil.Class)}.{also}";
    }

    public const string ClassNotKnown = "The class of this foil could not be worked out."; // COPY-2899

    /// <summary>What stands in the setup before a run.</summary>
    public static string Setup(CfdFoilClass foil, string mesher)
    {
        string line = $"{FoilClassTitle}: {Class(foil)} Mesher: {MesherName(mesher).ToLowerInvariant()}";
        return FoilClassRule.ProvenMesher(foil) == mesher ? line + "." : $"{line}, {NotProvenClause}.";
    }

    public const string FoilClassTitle = "Foil class"; // COPY-2900

    private static string Why(CfdFoilClass foil, string rule)
    {
        string? text = rule switch
        {
            FoilClassRule.FrontCorner => Measure("a corner of {0} degrees, limit {1}", FoilClassRule.Corner, 1, 2), // COPY-2827
            FoilClassRule.ClosingTip or FoilClassRule.CorneredTip => Measure("slope {0}, limit {1}", FoilClassRule.Slope, 1, 2) // COPY-2828
                + Measure("; tip face {0} % of the chord, closing up to {1} %", FoilClassRule.TipFace, 100, 1) // COPY-2829
                + Measure("; tightest turn {0} mm, closing from {1} mm", FoilClassRule.Turn, 1000, 1), // COPY-2830
            FoilClassRule.SteepWinglet or FoilClassRule.Winglet => Measure("front angle {0} degrees, limit {1}", FoilClassRule.Angle, 1, 1), // COPY-2831
            FoilClassRule.ThinSection => Value(FoilClassRule.Least) is { Value: { } least, Limit: { } from } && least < from
                ? Measure("{0} % at the thinnest, limit {1} %", FoilClassRule.Least, 100, 1) // COPY-2832
                : Measure("the tip is {0} mm thick, limit {1} mm for a tip this narrow", FoilClassRule.TipThickness, 1000, 2), // COPY-2833
            FoilClassRule.ThickSection => Measure("{0} % at the thickest, limit {1} %", FoilClassRule.Greatest, 100, 1), // COPY-2834
            FoilClassRule.PlainTip => Measure("slope {0}, limit {1}", FoilClassRule.Slope, 1, 2), // COPY-2901
            _ => null
        };
        return string.IsNullOrEmpty(text) ? "" : $" ({text})";

        CfdFoilMeasure? Value(string name) => foil.Measures.FirstOrDefault(m => m.Name == name);
        string? Measure(string format, string name, double scale, int places) =>
            Value(name) is { Value: { } value, Limit: { } limit } ? Filled(format, value * scale, limit * scale, places) : null;
    }

    /// <summary>A value with its limit. Where they would read alike and are not, places are added until they differ.</summary>
    internal static string Filled(string format, double value, double limit, int places)
    {
        string At(double v, int n) => v.ToString("0." + new string('#', n), CultureInfo.InvariantCulture);
        while (places < 12 && value != limit && At(value, places) == At(limit, places)) places++;
        return string.Format(CultureInfo.InvariantCulture, format, At(value, places), At(limit, places));
    }

    /// <summary>What a mesh that leans is called beside every result of it, and on its card.</summary>
    public static string Lean(CfdCellLean lean)
    {
        ArgumentNullException.ThrowIfNull(lean);
        var parts = new List<string>();
        if (CellLeanRule.OuterPast(lean)) parts.Add(Filled("by {0} degrees near the tip (warning {1})", lean.Outer.Degrees!.Value, StructuredMeshQuality.OuterTiltWarningDegrees, 0)); // COPY-2835
        if (CellLeanRule.CornerPast(lean)) parts.Add(Filled("by {0} degrees at the tip's front corner (warning {1})", lean.Corner.Degrees!.Value, StructuredMeshQuality.CornerTiltWarningDegrees, 0)); // COPY-2836
        return $"The cells lean {string.Join(" and ", parts)}. A run whose cells leaned by 58 degrees once stalled."; // COPY-2837
    }

    /// <summary>
    /// What a run's figures are to be read with, as whole sentences: a mesher that was never shown on its class, cells that lean, a wall distance that
    /// failed after the solve. The one source of these words: a surface that shows a figure of a run shows them, or their <see cref="Clause"/>.
    /// </summary>
    public static IReadOnlyList<string> Notes(CfdRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var notes = new List<string>();
        if (run.MeshChoice is not { } choice) return notes;   // a run saved before the class says nothing of it
        if (!choice.ProvenForClass)
            notes.Add(run.FoilClass is { } foil ? $"{MesherName(choice.Mesher)} is {NotProvenClause}: {ClassName(foil.Class).ToLowerInvariant()}." : ClassNotRecorded); // COPY-2838
        bool solved = run.Events.Any(e => e.State == CfdRunState.Solving);
        if (solved && run.FoilClass is { } winglet && FoilClassRule.IsWinglet(winglet)) notes.Add(Converged(run) ? WingletForces : WingletSolved);
        if (CellLeanRule.Past(run.CellLean)) notes.Add(Lean(run.CellLean!));
        if (solved && CellLeanRule.NotMeasured(run.CellLean)) notes.Add(LeanNotMeasured);
        if (WallFailed(run)) notes.Add(WallFailedAfter);
        return notes;
    }

    /// <summary>A winglet that converged cannot say of itself that none was ever solved.</summary>
    private static bool Converged(CfdRunRecord run) =>
        CfdRunStateMachine.FormatConvergedLabel(run.ResidualSummary, run.CurrentState == CfdRunState.Completed, run.MeshGate) is not null;

    /// <summary>The same sentences behind a figure or a label on one line: empty where there is nothing to say.</summary>
    public static string Clause(CfdRunRecord run) => string.Concat(Notes(run).Select(n => " · " + n.TrimEnd('.')));

    /// <summary>
    /// The mesh passed before the solve, and the gate's check of y+ failed after it: the run keeps its state, Completed, and has no converged label.
    /// Never of an SU2 run: its mesh is not proven (<see cref="CfdRunStateMachine.Su2ResultLimits"/>), so it has no passed checks to speak of.
    /// </summary>
    internal static bool WallFailed(CfdRunRecord run) => run is { IsSu2: false, CurrentState: CfdRunState.Completed or CfdRunState.CompletedResidualNotMet, MeshGate: { Passed: false, Failures.Count: > 0 } };

    private const string NoMeasure = " was not measured"; // COPY-2902

    /// <summary>One reason of the gate in plain words; null for a measure that has none, which a check refuses. A missing value is never a diagnosis.</summary>
    public static string? Reason(MeshGateFailure f, MeshGateResult gate)
    {
        ArgumentNullException.ThrowIfNull(f);
        ArgumentNullException.ThrowIfNull(gate);
        bool read = MeshFailureState.WasMeasured(f);
        string With(string format, double scale = 1, int places = 2) => Filled(format, f.Observed * scale, f.Threshold * scale, places);
        string Count(string format) => string.Format(CultureInfo.InvariantCulture, format, f.Observed);
        if (f.Measure.StartsWith("Region:", StringComparison.Ordinal) && f.Measure.Split(':') is [_, var region, var of])
            return of switch
            {
                "Faces" => $"No wall was found at the {region}, so its layers were not counted", // COPY-2839
                "FractionAtLeast10" => read ? With($"Too few thin layers at the {region}: {{0}} % has 10", 100, 1) : $"The layers at the {region} were not counted", // COPY-2840, COPY-2841
                _ => null
            };
        return f.Measure switch
        {
            "MinCellVolume" => read ? string.Create(CultureInfo.InvariantCulture, $"A cell is turned inside out: smallest volume {f.Observed:0.##e+00}") : "The volume of the cells" + NoMeasure, // COPY-2842, COPY-2843
            "InvalidFaces" => Count("{0} cell faces are bent too far for OpenFOAM"), // COPY-2844
            "ZeroAreaFaces" => Count("{0} cell faces have no area"), // COPY-2845
            "OpenCells" => Count("{0} cells are not closed"), // COPY-2846
            "FailedCheckMeshCount" => MeshGateEvaluator.RefusedChecks(gate) is { Count: > 0 } names
                ? Count("{0} of OpenFOAM's mesh checks failed: ") + string.Join(", ", names) // COPY-2847
                : Count("{0} of OpenFOAM's mesh checks failed; their names were not recorded"), // COPY-2848
            "MinFaceWeight" => read ? With("A cell sits beside one that is far larger: weight {0}, limit {1}", places: 3) : "The size step between cells" + NoMeasure, // COPY-2849, COPY-2850
            "MaxNonOrthogonalityDeg" => read ? With("The cells lean too much: {0} degrees, limit {1}", places: 1) : "The lean of the cells" + NoMeasure, // COPY-2851, COPY-2852
            "MaxInternalSkewness" => read ? With("The cells are too skewed: {0}, limit {1}") : "The skewness" + NoMeasure, // COPY-2853, COPY-2854
            "MaxBoundarySkewness" => read ? With("The cells at the edge of the mesh are too skewed: {0}, limit {1}") : "The skewness at the edge" + NoMeasure, // COPY-2855, COPY-2856
            "MinStructuredDeterminant" => read ? With("The worst cell is too flat: {0}, limit {1}") : "The flatness of the cells" + NoMeasure, // COPY-2857, COPY-2858
            "MeanStructuredDeterminant" => read ? With("The cells are too flat on the whole: {0}, limit {1}") : "The flatness of the cells" + NoMeasure, // COPY-2859
            "UpstreamChords" => read ? With("Too little water ahead of the wing: {0} chords, needs {1}", places: 1) : "The water ahead of the wing" + NoMeasure, // COPY-2860, COPY-2861
            "DownstreamChords" => read ? With("Too little water behind the wing: {0} chords, needs {1}", places: 1) : "The water behind the wing" + NoMeasure, // COPY-2862, COPY-2863
            "LayerExpansionRatio" => read ? With("The layers on the wall grow too fast: {0}, limit {1}") : "The growth of the layers" + NoMeasure, // COPY-2864, COPY-2865
            "LayerCoverage20PlusFraction" => read ? With("Only {0} % of the wall has 20 thin layers, needs {1} %", 100, 1) : "The layers on the wall were not counted", // COPY-2866, COPY-2867
            "LayerCoverage10PlusFraction" => read ? With("Only {0} % of the wall has 10 thin layers, needs {1} %", 100, 1) : "The layers on the wall were not counted", // COPY-2868
            "RegionCoverage" => "The layers were not counted by region", // COPY-2869
            "WingGeometry" => "The meshed wing was not compared with the drawn one", // COPY-2870
            "WingAreaDeviationFraction" => read ? With("The area of the meshed wing differs by {0} %, limit {1} %", 100, 1) : "The area was not compared", // COPY-2871, COPY-2872
            "WingBoxAxisDeviationMeters" => read ? With("The size of the meshed wing differs by {0} mm, limit {1} mm", 1000) : "The size was not compared", // COPY-2873, COPY-2874
            "YPlusP95" or "YPlusMax" => read ? With("The first cell is too tall for this speed: y+ {0}, limit {1}") : "y+" + NoMeasure, // COPY-2875, COPY-2876
            "WallFunctionFeasible" => "This speed and chord are too small for a wall function", // COPY-2877
            "YPlusMin" => read ? With("The first cell is too thin for a wall function: y+ {0}, needs {1}", places: 1) : "y+" + NoMeasure, // COPY-2878
            "WallFunctionLayerPoints" => read ? With("Too few points in the layer for a wall function: {0}, needs {1}", places: 0) : "The points in the layer were not counted", // COPY-2879, COPY-2880
            _ => null
        };
    }

    /// <summary>Where on the foil a cell or a face is.</summary>
    public static string Place(CfdMeshPlace? place)
    {
        if (place is null) return PlaceNotRecorded;
        string away = (place.AwayMeters * 1000).ToString("0.#", CultureInfo.InvariantCulture);
        string end = place.ChordFraction < 0.05 ? ", straight out from its nose" : place.ChordFraction > 0.95 ? ", straight out from its trailing edge" : ""; // COPY-2881
        return place.Part switch
        {
            "water beyond the tip" => $"In the water {away} mm beyond the tip{end}.", // COPY-2882
            "water behind" => $"In the water {away} mm behind the wing.", // COPY-2883
            "water round the wing" => $"In the water {away} mm off the wing.", // COPY-2884
            _ => $"At the {place.Part}, {away} mm in from the tip." // COPY-2885
        };
    }
}

/// <summary>Builds the card of a run from its facts (docs/design/foil-classes.md, section 8). No model is asked.</summary>
public static class MeshCards
{
    private const string Section = "Check one section instead: choose 2D section (root station)."; // COPY-2886
    private const string ChangeThenRun = "Change the foil as below, then choose Run."; // COPY-2887
    private const string CheckSolver = "Open Solver setup and check the solver, then choose Run again."; // COPY-2888
    private const string NothingOffered = "Nothing is offered for a shape that is no set of sections."; // COPY-2931
    private const string AppFault = "Choose Retry sample. If it happens again, keep the case folder: the fault is in the app and not in the foil."; // COPY-2889

    /// <summary>Of a refusal by y+ alone.</summary>
    public const string FirstCellTooTall = "The first cell on the wall is too tall for this speed. Lower the speed, then choose Run."; // COPY-2056

    private enum Came { NotClassified, TipQuestion, NoMesh, Refused, NotJudged, Held, WallFailed, PassedOff, Fault }

    /// <summary>
    /// The card, or null where the run needs none: a 2D section, a run that ended for another reason, a mesh that passed and is the drawing.
    /// <paramref name="foil"/> is the recorded class, or for an old run the one worked out now.
    /// </summary>
    public static MeshCard? Of(CfdRunRecord run, CfdFoilClass? foil, CfdShapeDeviation? shape, bool computedAfter = false)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (run.Section is not null || HowFar(run, shape) is not { } came) return null;
        string? change = foil is null ? null : ChangeOf(foil);
        bool loft = foil?.Class != FoilClassRule.NotALoft;
        string step = came switch
        {
            Came.WallFailed => WallStep(run.MeshGate!),
            Came.NotJudged => CheckSolver,
            Came.Fault => AppFault,
            Came.PassedOff => $"Read the result as one for a wing {Millimetres(shape)} mm from your design.", // COPY-2890
            Came.Held when loft => Section,
            Came.Refused when run.MeshGate!.Failures.All(f => f.Measure.StartsWith("YPlus", StringComparison.Ordinal)) => FirstCellTooTall,
            _ when !loft => NothingOffered,
            _ => change is null || foil!.Class == FoilClassRule.Winglet ? Section : ChangeThenRun
        };
        string? also = came != Came.TipQuestion || shape is null || !loft ? null
            : WingShapeCopy.SolveSquared(shape) + ". The result is then for that other shape, and the mesh checks still decide."; // COPY-2891
        string firstCell = run.MeshChoice?.FirstCellMeters is { } cell ? string.Create(CultureInfo.InvariantCulture, $", first cell {cell * 1e6:0.00} um") : ""; // COPY-2892
        return new MeshCard(
            $"{MeshCardCopy.MesherName(run.MeshChoice?.Mesher ?? WingShapeDeviation.StructuredMesher)}{firstCell}. {(foil is null ? MeshCardCopy.ClassNotRecorded : MeshCardCopy.Class(foil, computedAfter))}",
            WhatHappened(run, came, shape), step, also, change ?? NoChange(foil), NotProven(foil));
    }

    /// <summary>What the card says when the mesh passed before the solve and y+ failed its check after it; null otherwise.</summary>
    public static string? WallFailure(CfdRunRecord run, CfdShapeDeviation? shape = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        return MeshCardCopy.WallFailed(run) ? WhatHappened(run, Came.WallFailed, shape ?? run.ShapeDeviation) : null;
    }

    private static string WallStep(MeshGateResult gate) => !gate.Failures.Any(MeshFailureState.WasMeasured) ? CheckSolver
        : gate.Failures.Any(f => f.Measure is "YPlusP95" or "YPlusMax" && MeshFailureState.WasMeasured(f)) ? FirstCellTooTall : Section;

    private static Came? HowFar(CfdRunRecord run, CfdShapeDeviation? shape) => run.Events[^1].Code switch
    {
        FoilClassRule.RefusalCode => Came.NotClassified,
        WingShapeRule.RefusalCode => Came.TipQuestion,
        "CFD-MESH-TIP" => Came.NoMesh,
        "MESH-GATE-FAIL" => run.MeshGate?.Failures.Any(MeshFailureState.WasMeasured) == true ? Came.Refused : Came.NotJudged,
        CellLeanRule.HeldCode => Came.Held,
        "CFD-MESH-OPEN" or "CFD-MESH-DICT" or "CFD-MESH-PATCHES" or "CFD-MESH-DETERMINANT" or "CFD-MESH-FAILED" => Came.Fault,
        _ when MeshCardCopy.WallFailed(run) => Came.WallFailed,
        _ => run.CurrentState is CfdRunState.Completed or CfdRunState.CompletedResidualNotMet && WingShapeRule.Flagged(shape) ? Came.PassedOff : null
    };

    private static string Millimetres(CfdShapeDeviation? shape) => (1000 * (WingShapeRule.Worst(shape)?.MaxMeters ?? 0)).ToString("0.0", CultureInfo.InvariantCulture);

    private static string WhatHappened(CfdRunRecord run, Came came, CfdShapeDeviation? shape)
    {
        string where = WingShapeRule.Worst(shape) is { } worst ? worst.Region switch
        {
            WingShapeDeviation.Nose => ", at the nose", WingShapeDeviation.TrailingEdge => ", at the trailing edge", WingShapeDeviation.Cap => ", at the rounded tip", _ => "" // COPY-2893
        } : "";
        string distance = WingShapeRule.Flagged(shape) ? $" The meshed wing is {Millimetres(shape)} mm from the drawing{where}." : ""; // COPY-2894
        return came switch
        {
            Came.NotClassified => "Stopped before a mesh was made. " + run.Events[^1].Reason, // COPY-2929
            Came.WallFailed => "The mesh passed its checks before the solve. After the solve the distance of the first cell from the wall failed its check. " + Reasons(run.MeshGate!) + distance, // COPY-2930
            Came.TipQuestion => $"Stopped before the mesh checks. The mesh would be {Millimetres(shape)} mm from the drawing{where}. No mesh was made.", // COPY-2895
            Came.NoMesh => "No mesh was made. " + run.Events[^1].Reason, // COPY-2896
            Came.Refused => "The mesh was refused. " + Reasons(run.MeshGate!) + distance, // COPY-2903
            Came.NotJudged => "The mesh could not be judged. " + (run.MeshGate is { Failures.Count: > 0 } gate ? Reasons(gate) : "The mesh checks gave no result."), // COPY-2897
            Came.Held => "Stopped before the solve. The mesh passed its checks. " + (CellLeanRule.Past(run.CellLean) ? MeshCardCopy.Lean(run.CellLean!) : MeshCardCopy.LeanNotMeasured) + " No winglet has been solved yet.", // COPY-2904
            Came.PassedOff => (run.IsSu2 ? "The mesh is not proven." : "The mesh passed its checks.") + distance, // COPY-2934, COPY-2905
            _ => "The mesh step failed in the app. " + run.Events[^1].Reason // COPY-2906
        };

        static string Reasons(MeshGateResult gate) => string.Join(" ", gate.Failures
            .Select(f => (MeshCardCopy.Reason(f, gate) ?? f.Message).TrimEnd('.') + "." + (MeshFailureState.WasMeasured(f) ? " " + MeshCardCopy.Place(f.Place) : ""))
            .Distinct(StringComparer.Ordinal));
    }

    /// <summary>The one change that was made on this foil's drawing and gave it a class with a mesher in the product (<see cref="FoilEdit"/>), in words; null where none did.</summary>
    public static string? ChangeOf(CfdFoilClass foil)
    {
        ArgumentNullException.ThrowIfNull(foil);
        return foil.Edit switch
        {
            FoilEdit.SmoothCrest => "Replace the corner of the height curve by a smooth crest.", // COPY-2898
            FoilEdit.OpenTip => "Set the tip to open.", // COPY-2907
            FoilEdit.LowerAngle => "Bring the front angle to 19.2 degrees or less.", // COPY-2908
            FoilEdit.Thicker => "Raise the thickness to 9 % or more, all along the span.", // COPY-2909
            FoilEdit.ThickerTip => "Make the tip 5.28 mm thick.", // COPY-2910
            FoilEdit.Thinner => "Lower the thickness to 15 % or less.", // COPY-2911
            _ => null
        };
    }

    private static string NoChange(CfdFoilClass? foil) => foil?.Class switch
    {
        null => "Not known: the foil's class was not recorded.", // COPY-2912
        FoilClassRule.ClosingTip => "None is needed: this tip waits for a mesher that is not in the app yet.", // COPY-2913
        FoilClassRule.PlainTip => "None is known. Why a few plain wings fail is not tied to one measure.", // COPY-2914
        _ => "No single change is known that gives this foil a mesher." // COPY-2915
    };

    private static string NotProven(CfdFoilClass? foil)
    {
        if (foil is null) return "Whether any mesher fits this foil: its class was not recorded."; // COPY-2916
        string own = foil.Class switch
        {
            FoilClassRule.NotALoft => "The route for a shape that is no set of sections is not qualified: with the settings of the product snappyHexMesh grew no layers in one trial.", // COPY-2917
            FoilClassRule.FrontCorner => "No wing with a corner in the front view was tried.", // COPY-2918
            FoilClassRule.ClosingTip => "No mesher in the app keeps a closing tip, and no solve on a mesh that keeps one is known.", // COPY-2919
            FoilClassRule.CorneredTip => "No mesher has kept a tip of this kind as drawn.", // COPY-2920
            FoilClassRule.RoundedCap => "No mesher has kept a rounded tip: the app's mesher leaves it out.", // COPY-2921
            FoilClassRule.SteepWinglet => "No winglet this steep has passed the mesh checks.", // COPY-2922
            FoilClassRule.ThinSection => "No section thinner than the limit has passed the mesh checks. Between 7 and 9 % nothing was tried.", // COPY-2923
            FoilClassRule.ThickSection => "No section thicker than the limit has passed the mesh checks. Between 15 and 18 % nothing was tried.", // COPY-2924
            FoilClassRule.Winglet => "Whether a winglet can be solved. One watched solve decides it.", // COPY-2925
            _ => "Passing the mesh checks says nothing of the forces." // COPY-2926
        };
        return foil.Also.Count == 0 ? own : own + " Nobody tried it together with: " + string.Join(", ", foil.Also.Select(r => MeshCardCopy.ClassName(r).ToLowerInvariant())) + "."; // COPY-2927
    }
}

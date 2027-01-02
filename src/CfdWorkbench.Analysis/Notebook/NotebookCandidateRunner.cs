using System.Diagnostics;
using System.Globalization;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Notebook;

namespace CfdWorkbench.Analysis.Notebook;

/// <summary>
/// Direct in-process local physics evaluator for unaccepted notebook candidates
/// (<c>docs/design/ai-guided-design-notebook.md §3.4</c>).
/// Uses <see cref="NotebookRecords.MaterializeCandidateDsl"/> + <see cref="FoilSource.Parse"/> + <see cref="Geometry.Assess"/> +
/// <see cref="Placement.Sections"/> + <see cref="ProductWingMethod"/> (<c>VortexLattice</c> + <c>StripCoupler</c> + <c>NeuralFoilPolarSource</c>) +
/// <see cref="SectionTier.Evaluate"/> (<c>PanelMethod</c> 200p/400p + <c>Cavitation.Screen</c>).
/// ZERO <c>Envelope.Analysis</c> mutation and ZERO banned <c>ArchitectureTests</c> Core calls.
/// </summary>
public sealed class NotebookCandidateRunner : INotebookSolverRunner
{
    private readonly ProductWingMethod wingMethod;
    private readonly bool geometryCertificationOnly;

    public NotebookCandidateRunner(ProductWingMethod? wingMethod = null, bool geometryCertificationOnly = false)
    {
        this.wingMethod = wingMethod ?? new ProductWingMethod();
        this.geometryCertificationOnly = geometryCertificationOnly;
    }

    public Task<NotebookCandidateRunResult> EvaluateCandidateAsync(
        FoilReqDocument req,
        CandidateIntentDelta delta,
        IProgress<NotebookProgressUpdate>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(req);
        ArgumentNullException.ThrowIfNull(delta);
        return Task.Run(() => EvaluateSync(req, delta, progress, ct), ct);
    }

    /// <summary>
    /// Evaluates live accepted <c>FoilDSL</c> UTF-8 bytes directly (preserving arbitrary CAD planform and 2D section edits)
    /// across the 3 operating points derived from <paramref name="req"/> without mutating <c>Envelope.Analysis</c>.
    /// </summary>
    public Task<NotebookCandidateRunResult> EvaluateFoilBytesAsync(
        FoilReqDocument req,
        byte[] foilBytes,
        IProgress<NotebookProgressUpdate>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(req);
        ArgumentNullException.ThrowIfNull(foilBytes);
        byte[] snapshot = foilBytes.ToArray();
        return Task.Run(() => EvaluateCoreSync(req, snapshot, null, null, progress, ct), ct);
    }

    private NotebookCandidateRunResult EvaluateSync(
        FoilReqDocument req,
        CandidateIntentDelta delta,
        IProgress<NotebookProgressUpdate>? progress,
        CancellationToken ct)
    {
        var totalSw = Stopwatch.StartNew();
        ct.ThrowIfCancellationRequested();

        progress?.Report(new NotebookProgressUpdate("geometry", "Materializing two-profile FoilDSL and certifying geometry...", 0.1));

        byte[] foilBytes;
        try
        {
            foilBytes = NotebookRecords.MaterializeCandidateDsl(delta, "Notebook Candidate");
        }
        catch (ContractError ex)
        {
            totalSw.Stop();
            return new NotebookCandidateRunResult(
                Certified: false,
                SurfaceHash: "",
                GeometryStatus: "Refused",
                RefusalCode: ex.Code,
                FoilDslBytes: [],
                OperatingPoints: [],
                TotalWallMs: totalSw.Elapsed.TotalMilliseconds);
        }

        return EvaluateCoreSync(req, foilBytes, delta.RootChordMeters, delta.TipChordMeters, progress, ct, totalSw);
    }

    private NotebookCandidateRunResult EvaluateCoreSync(
        FoilReqDocument req,
        byte[] foilBytes,
        double? deltaRootChordM,
        double? deltaTipChordM,
        IProgress<NotebookProgressUpdate>? progress,
        CancellationToken ct,
        Stopwatch? existingSw = null)
    {
        var totalSw = existingSw ?? Stopwatch.StartNew();
        ct.ThrowIfCancellationRequested();
        var parsed = FoilSource.Parse(foilBytes);
        if (!parsed.IsParsed || parsed.SurfaceHash is null)
        {
            totalSw.Stop();
            return new NotebookCandidateRunResult(
                Certified: false,
                SurfaceHash: "",
                GeometryStatus: "Refused",
                RefusalCode: parsed.Diagnostics.FirstOrDefault()?.Code ?? "DSL-SYNTAX",
                FoilDslBytes: foilBytes,
                OperatingPoints: [],
                TotalWallMs: totalSw.Elapsed.TotalMilliseconds);
        }

        double rootChordM = deltaRootChordM ?? Placement.Frame(foilBytes, 0.0).ChordMeters;
        double tipChordM = deltaTipChordM ?? Placement.Frame(foilBytes, 1.0).ChordMeters;
        if (!TipChord.Meets(tipChordM, rootChordM))
        {
            totalSw.Stop();
            return new NotebookCandidateRunResult(
                Certified: false,
                SurfaceHash: parsed.SurfaceHash,
                GeometryStatus: "Refused",
                RefusalCode: TipChord.RefusalCode,
                FoilDslBytes: foilBytes,
                OperatingPoints: [],
                TotalWallMs: totalSw.Elapsed.TotalMilliseconds);
        }

        var assessment = Geometry.Assess(parsed);
        if (assessment.Status != GeometryStatus.Certified)
        {
            totalSw.Stop();
            return new NotebookCandidateRunResult(
                Certified: false,
                SurfaceHash: parsed.SurfaceHash,
                GeometryStatus: assessment.Status.ToString(),
                RefusalCode: assessment.Code,
                FoilDslBytes: foilBytes,
                OperatingPoints: [],
                TotalWallMs: totalSw.Elapsed.TotalMilliseconds);
        }

        ct.ThrowIfCancellationRequested();
        progress?.Report(new NotebookProgressUpdate("sections", "Sampling wing sections along span...", 0.25));

        var settings = wingMethod.Settings;
        var etas = settings.SectionEtas ?? throw new ContractError("ANA-INPUT-STATIONS", "SectionEtas missing.");
        var xs = settings.SectionXs ?? throw new ContractError("ANA-INPUT-STATIONS", "SectionXs missing.");
        var sections = Placement.Sections(foilBytes, etas, xs, ct);
        if (sections.Count >= 2)
        {
            double sampledRoot = sections[0].Frame.TrailingMeters - sections[0].Frame.LeadingMeters;
            double sampledTip = sections[^1].Frame.TrailingMeters - sections[^1].Frame.LeadingMeters;
            rootChordM = sampledRoot;
            if (!TipChord.Meets(sampledTip, sampledRoot))
            {
                totalSw.Stop();
                return new NotebookCandidateRunResult(
                    Certified: false,
                    SurfaceHash: parsed.SurfaceHash,
                    GeometryStatus: "Refused",
                    RefusalCode: TipChord.RefusalCode,
                    FoilDslBytes: foilBytes,
                    OperatingPoints: [],
                    TotalWallMs: totalSw.Elapsed.TotalMilliseconds);
            }
        }

        if (geometryCertificationOnly)
        {
            totalSw.Stop();
            progress?.Report(new NotebookProgressUpdate("done", "Candidate geometry certified.", 1.0));
            return new NotebookCandidateRunResult(
                Certified: true,
                SurfaceHash: parsed.SurfaceHash,
                GeometryStatus: nameof(GeometryStatus.Certified),
                RefusalCode: null,
                FoilDslBytes: foilBytes,
                OperatingPoints: [],
                TotalWallMs: totalSw.Elapsed.TotalMilliseconds);
        }

        var reference = wingMethod.Reference(foilBytes);

        // Resolve water record from ITTC WaterTable.
        double tempC = req.Water.Temp.TryToCelsius(out double tc) ? Math.Clamp(tc, 0.0, 50.0) : 15.0;
        double salinity = string.Equals(req.Water.Kind, "fresh", StringComparison.OrdinalIgnoreCase)
            ? 0.0
            : OperatingPoints.SaltSalinityGPerKg;
        WaterRecord water = WaterTable.At(tempC, salinity);

        double pAtm = req.Water.PAtm is { } pQty && pQty.TryToPa(out double pa) ? pa : DisciplinePresets.StandardAtmospherePa;
        bool depthUnset = req.Water.IsDepthUnset;
        double? hRef = (!depthUnset && req.Water.DepthRef is { } dQty && dQty.TryToMeters(out double dm) && dm > 0.0)
            ? dm
            : null;
        if (hRef is null) depthUnset = true;

        var val = FoilReqValidator.Validate(req);
        double? statedLoadN = val.ImpliedLoadNewtons;

        // Derive 3 operating points: takeoff, glide, steep_drop.
        var opSpecs = BuildOperatingPoints(req);
        var summaries = new List<CandidateOperatingPointSummary>(opSpecs.Count);

        // The zero-lift angles and the sweeps belong to the shape, so the points share them.
        Dictionary<double, double>? alphaL0 = null;
        double[]? sweeps = null;
        bool OutsideTheMethod(IReadOnlyList<StripLoad> strips)
        {
            alphaL0 ??= strips.DistinctBy(s => Math.Abs(s.Eta)).ToDictionary(s => Math.Abs(s.Eta),
                s => SectionEstimator.Estimate(foilBytes, Math.Abs(s.Eta), 0, s.ReLocal, PanelMethod.DefaultPanelCount, ct).AlphaL0Deg);
            sweeps ??= VortexLattice.StripSweeps(ProductWingMethod.Mirror(sections), strips.Select(s => (s.YLow!.Value, s.YHigh!.Value)).ToArray());
            return strips.Where((s, i) => !Labels.IsNotJudged(s) && !MethodRecord.JudgeStrip(s.AlphaEff, alphaL0[Math.Abs(s.Eta)], s.ClLocal, sweeps[i]).Inside).Any();
        }

        for (int idx = 0; idx < opSpecs.Count; idx++)
        {
            ct.ThrowIfCancellationRequested();
            var spec = opSpecs[idx];
            if (statedLoadN is not { } targetLoadN)
            {
                summaries.Add(NotSolved(spec, RequirementScorecard.NoRiderMass, 0.0, 0.0));
                continue;
            }
            progress?.Report(new NotebookProgressUpdate(
                "solver",
                string.Create(CultureInfo.InvariantCulture, $"Solving {spec.OpId} ({spec.SpeedKn:0.0} kn{(spec.Assumed ? ", assumed" : "")})..."),
                0.35 + 0.55 * (idx + 1) / opSpecs.Count));

            var opSw = Stopwatch.StartNew();
            var op = new OperatingPoint(spec.SpeedMps, pAtm, hRef, DisciplinePresets.RootLeadingEdgeDatum, 0.0, targetLoadN);

            try
            {
                // The angle that carries the load, by the goal seeker's search: the lattice solved again at each angle.
                double qS = 0.5 * water.Rho * spec.SpeedMps * spec.SpeedMps * reference.SRef;
                LatticeSolution? solution = null;
                double solvedAt = double.NaN;
                double LiftAt(double alpha)
                {
                    solution = wingMethod.Solve(sections, op with { AlphaDeg = alpha }, water, ct);
                    solvedAt = alpha;
                    return solution.Forces.Sum(f => Loads.Lift(f.Fx, f.Fz, alpha));
                }
                var found = OperatingSearch.FindAlpha(alpha => new StripValue(LiftAt(alpha) / qS, null), targetLoadN / qS,
                    StudioSolvePlan.MinHoldAlphaDeg, StudioSolvePlan.MaxHoldAlphaDeg, "deep water, uncorrected", ct);
                string point = string.Create(CultureInfo.InvariantCulture, $"Not assessed at {spec.SpeedKn:0.0} kn{(spec.Assumed ? " (assumed)" : "")}");
                if (found.Value is not { } trimmed)
                {
                    if (found.TerminationCode != "ANA-FIND-NO-SIGN-CHANGE") throw new ContractError(found.TerminationCode);
                    double lift = LiftAt(StudioSolvePlan.MaxHoldAlphaDeg);
                    string end = "10°";
                    if (lift > targetLoadN) (lift, end) = (LiftAt(StudioSolvePlan.MinHoldAlphaDeg), "−4°");
                    summaries.Add(NotSolved(spec, string.Create(CultureInfo.InvariantCulture,
                        $"{point}: no angle from −4° to 10° carries {targetLoadN:0} N. At {end} the wing lifts {lift:0} N."), 0.0, opSw.Elapsed.TotalMilliseconds)); // COPY-2482
                    continue;
                }
                if (solvedAt != trimmed) LiftAt(trimmed);
                op = op with { AlphaDeg = trimmed };
                var strips = wingMethod.Couple(foilBytes, sections, solution!, op, water, ct);
                if (OutsideTheMethod(strips))
                {
                    summaries.Add(NotSolved(spec, string.Create(CultureInfo.InvariantCulture,
                        $"{point}: carrying {targetLoadN:0} N takes part of the wing beyond what the lift method covers. Stall is not modelled, so the wing may not carry this load."),
                        trimmed, opSw.Elapsed.TotalMilliseconds)); // COPY-2483
                    continue;
                }
                var sectionTier = SectionTier.Evaluate(foilBytes, etas, strips, op, water, ct);
                opSw.Stop();

                double qDyn = 0.5 * water.Rho * spec.SpeedMps * spec.SpeedMps;
                double cl = strips.Sum(s => Loads.Lift(s.Fx, s.Fz, trimmed)) / qS;   // the strips' forces are in the wing's axes

                // Induced + profile drag from coupled strips (Ncrit 2 and Ncrit 4 bands).
                var induced = Loads.InducedDrag(strips, water.Rho, s => s.YHigh - s.YLow ?? 0);
                double inducedDrag = induced.Value ?? throw new ContractError(induced.UnavailableReason!);
                double? cdN2 = ComputeTotalCd(strips, inducedDrag, reference.SRef, qDyn, useNcrit4: false);
                double? cdN4 = ComputeTotalCd(strips, inducedDrag, reference.SRef, qDyn, useNcrit4: true);
                // Zero in the record means "no drag", as for a point that could not be solved; every reader writes that in words.
                double cdMid = 0.5 * (cdN2 + cdN4) ?? 0.0;

                double? ldN2 = cdN2 is { } d2 && d2 > 1e-6 && cl > 0 ? cl / d2 : null;
                double? ldN4 = cdN4 is { } d4 && d4 > 1e-6 && cl > 0 ? cl / d4 : null;
                double? wingOnlyLd = cdMid > 1e-6 && cl > 0 ? cl / cdMid : null;

                double reMac = spec.SpeedMps * reference.CRef / water.Nu;
                double? cpMin = sectionTier.Cavitation.CpMin;
                double? sigma = depthUnset ? null : sectionTier.Cavitation.Sigma;
                double? cavMargin = (!depthUnset && sigma is { } s && cpMin is { } cp && cp < 0.0) ? s / -cp : null;
                double? vCritKn = (!depthUnset && sectionTier.Cavitation.CriticalSpeed is { } vcs)
                    ? vcs / DisciplinePresets.KnotsToMps
                    : null;
                double? hOverC = (!depthUnset && hRef is { } h && rootChordM > 1e-9) ? h / rootChordM : null;
                double? frH = (!depthUnset && hRef is { } hr && hr > 1e-9)
                    ? spec.SpeedMps / Math.Sqrt(OperatingPoints.Gravity * hr)
                    : null;

                summaries.Add(new CandidateOperatingPointSummary(
                    OpId: spec.OpId,
                    SpeedKn: spec.SpeedKn,
                    AlphaDeg: trimmed,
                    Cl: cl,
                    StoredCd: cdMid,
                    StoredWingOnlyLd: wingOnlyLd,
                    StoredNcrit2Ld: ldN2,
                    StoredNcrit4Ld: ldN4,
                    ReMac: reMac,
                    CpMin: depthUnset ? null : cpMin,
                    Sigma: sigma,
                    CavMargin: cavMargin,
                    VCritKn: vCritKn,
                    GoverningEta: sectionTier.GoverningEta,
                    HOverCRoot: hOverC,
                    FrH: frH,
                    DepthUnset: depthUnset,
                    MethodVersion: $"{wingMethod.Method.Id}/{wingMethod.Method.Version}+PanelMethod200p{CandidateOperatingPointSummary.TrefftzDragMark}",
                    UnavailableReason: null,
                    SolverWallMs: opSw.Elapsed.TotalMilliseconds)
                {
                    SpeedAssumed = spec.Assumed
                });
            }
            catch (ContractError ex) when (ex.Code.StartsWith("ANA-", StringComparison.Ordinal))
            {
                opSw.Stop();
                summaries.Add(NotSolved(spec, $"Unavailable — {ex.Code}: {ex.Reason ?? ex.Message}", 0.0, opSw.Elapsed.TotalMilliseconds));
            }
        }

        // The record holds zeros for a point that was not solved; its reason says so.
        CandidateOperatingPointSummary NotSolved(OpSpec spec, string reason, double alphaDeg, double wallMs) => new(
            OpId: spec.OpId,
            SpeedKn: spec.SpeedKn,
            AlphaDeg: alphaDeg,
            Cl: 0.0,
            StoredCd: 0.0,
            StoredWingOnlyLd: null,
            StoredNcrit2Ld: null,
            StoredNcrit4Ld: null,
            ReMac: spec.SpeedMps * reference.CRef / water.Nu,
            CpMin: null,
            Sigma: null,
            CavMargin: null,
            VCritKn: null,
            GoverningEta: null,
            HOverCRoot: null,
            FrH: null,
            DepthUnset: depthUnset,
            MethodVersion: $"{wingMethod.Method.Id}/{wingMethod.Method.Version}",
            UnavailableReason: reason,
            SolverWallMs: wallMs)
        {
            SpeedAssumed = spec.Assumed
        };

        totalSw.Stop();
        progress?.Report(new NotebookProgressUpdate("done", "Local physics evaluation complete.", 1.0));

        return new NotebookCandidateRunResult(
            Certified: true,
            SurfaceHash: parsed.SurfaceHash,
            GeometryStatus: nameof(GeometryStatus.Certified),
            RefusalCode: null,
            FoilDslBytes: foilBytes,
            OperatingPoints: summaries,
            TotalWallMs: totalSw.Elapsed.TotalMilliseconds);
    }

    private sealed record OpSpec(string OpId, double SpeedKn, double SpeedMps, bool Assumed);

    private static bool IsStatedSpeedTag(FoilReqTag tag) =>
        tag.Kind == "@stated" ||
        (tag.Kind == "@inferred" && (tag.Rationale?.StartsWith(CfdWorkbench.Core.Studio.StudioBriefExtractor.RangeEnd, StringComparison.Ordinal) ?? false));

    private static (double SpeedKn, bool Stated)? PickSpeedObjective(FoilReqDocument req, params string[] keys)
    {
        (double SpeedKn, bool Stated)? fallback = null;
        foreach (string key in keys)
        {
            foreach (var obj in req.Objectives)
            {
                if (!string.Equals(obj.Key, key, StringComparison.Ordinal) || obj.IsUnknown || obj.Quantity is not { } qty) continue;
                if (!qty.TryToKnots(out double kn) || kn <= 0.0) continue;
                if (IsStatedSpeedTag(obj.Tag)) return (kn, true);
                fallback ??= (kn, false);
            }
        }
        return fallback;
    }

    private static List<OpSpec> BuildOperatingPoints(FoilReqDocument req)
    {
        var toPick = PickSpeedObjective(req, "takeoff_speed", "low_takeoff_speed");
        var glidePick = PickSpeedObjective(req, "cruise_speed", "glide_speed");
        var dropPick = PickSpeedObjective(req, "top_speed", "drop_speed");

        bool toStated = toPick?.Stated == true;
        bool glideStated = glidePick?.Stated == true;
        bool dropStated = dropPick?.Stated == true;

        double? minStatedUpper = (glideStated, dropStated) switch
        {
            (true, true) => Math.Min(glidePick!.Value.SpeedKn, dropPick!.Value.SpeedKn),
            (true, false) => glidePick!.Value.SpeedKn,
            (false, true) => dropPick!.Value.SpeedKn,
            _ => null
        };

        double toKn;
        if (toStated)
        {
            toKn = toPick!.Value.SpeedKn;
        }
        else
        {
            double candidateTo = toPick is { SpeedKn: > 3.0 } tp ? tp.SpeedKn : 10.5;
            toKn = minStatedUpper is { } upper && candidateTo >= upper
                ? Math.Round(Math.Max(3.0, upper * 0.75), 1)
                : candidateTo;
        }

        double maxLower = glideStated ? Math.Max(toKn, glidePick!.Value.SpeedKn) : toKn;
        double dropKn;
        if (dropStated)
        {
            dropKn = dropPick!.Value.SpeedKn;
        }
        else
        {
            double candidateDrop = dropPick is { SpeedKn: var dp } && dp > maxLower ? dp : 24.0;
            dropKn = candidateDrop > maxLower ? candidateDrop : Math.Round(maxLower + 4.0, 1);
        }

        double glideKn;
        if (glideStated)
        {
            glideKn = glidePick!.Value.SpeedKn;
        }
        else if (glidePick is { SpeedKn: var gp } && gp > toKn)
        {
            glideKn = gp;
        }
        else
        {
            double upper = dropKn > toKn ? Math.Max(toKn, Math.Min(dropKn, 20.0)) : dropKn;
            glideKn = upper > toKn ? Math.Round(0.5 * (toKn + upper), 1) : Math.Round(0.5 * (toKn + dropKn), 1);
        }

        return
        [
            new("takeoff", toKn, toKn * DisciplinePresets.KnotsToMps, Assumed: !toStated),
            new("glide", glideKn, glideKn * DisciplinePresets.KnotsToMps, Assumed: !glideStated),
            new("steep_drop", dropKn, dropKn * DisciplinePresets.KnotsToMps, Assumed: !dropStated)
        ];
    }

    /// <summary>The wing's drag coefficient, or null when any strip has no section drag: a sum over the rest reads too low.</summary>
    private static double? ComputeTotalCd(IReadOnlyList<StripLoad> strips, double inducedDragN, double sRef, double qDyn, bool useNcrit4)
    {
        if (sRef <= 1e-9 || qDyn <= 1e-9 || strips.Count == 0) return null;
        double profileDragN = 0.0;
        foreach (var s in strips)
        {
            double? cdStrip = useNcrit4 ? s.CdNcrit4.Value : s.CdNcrit2.Value;
            if (cdStrip is null || !double.IsFinite(cdStrip.Value)) return null;
            double width = (s.YHigh is { } yh && s.YLow is { } yl) ? Math.Abs(yh - yl) : (sRef / Math.Max(1, strips.Count) / Math.Max(1e-6, s.Chord));
            profileDragN += qDyn * s.Chord * width * cdStrip.Value;
        }
        return (inducedDragN + profileDragN) / (qDyn * sRef);
    }
}

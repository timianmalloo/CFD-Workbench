using System.Globalization;
using System.Text;

namespace CfdWorkbench.Core.Assistant;

/// <summary>
/// Pure zero-I/O deterministic Core compiler for Option A conversational CAD edits
/// (<c>docs/design/guided-ai-assistant.md §2</c>).
/// Compiles a validated <see cref="GeometryEditDraftSpec"/> against an accepted FoilDSL wing without mutating
/// <see cref="AuthoringSession"/>, verifying <see cref="Geometry.Assess"/> (including
/// <see cref="Bernstein.CertifyPositiveChord"/>), <see cref="TipChord.Admits"/>, <see cref="FoilSource.EnsureHeader42"/>,
/// feasible-bound refusal repair, 3-policy AR recomputation, exact span/AR invariance on profile tuning, and
/// atomic 1-step Undoable commit via <see cref="AuthoringSession.CommitGuidedEdit"/>.
/// </summary>
public static class GuidedAssistantCompiler
{
    public const double MaxCstResidual = 0.00065;
    public const string RoundedTipCapDisclosure =
        "3D rounded tip cap is geometric fairing only; tip-vortex roll-up and cap drag are not modelled in VLM/strip.";
    public const string ProfileLiftDisclosure =
        "Local PanelMethod + VLM/strip preview (attached-flow polar limit, not measured stall; pumping not modelled). Check 22 kn cavitation margin shift before Apply.";

    public static CadEditPreview CompilePreview(
        byte[] baseSourceBytes,
        string baseAcceptedId,
        string currentAcceptedId,
        GeometryEditDraftSpec draftSpec,
        ArHoldPolicy? holdPolicyOverride = null,
        IReadOnlyDictionary<string, string>? mySectionDatSnapshots = null)
    {
        ArgumentNullException.ThrowIfNull(baseSourceBytes);
        ArgumentNullException.ThrowIfNull(draftSpec);

        bool drifted = !string.Equals(baseAcceptedId, currentAcceptedId, StringComparison.Ordinal) ||
                       !string.Equals(draftSpec.BaseAcceptedId, currentAcceptedId, StringComparison.Ordinal) ||
                       draftSpec.BaseDriftDetected;

        var baseParse = FoilSource.Parse(baseSourceBytes);
        if (!baseParse.IsParsed || baseParse.Definition is not { Kind: "foil" } baseDef)
        {
            string code = baseParse.Diagnostics.FirstOrDefault()?.Code ?? "DSL-PATCH";
            return Refused(draftSpec, baseAcceptedId, drifted, code, "Current wing source could not be parsed.", null, null, null, null, []);
        }

        var baseEst = WingEstimates.From(baseSourceBytes, "accepted", 0);
        double baseRootChord = baseEst.RootChordMeters;
        double baseTipChord = baseEst.TipChordMeters;

        // Precompute hold-policy options when any SetDrivingDimension(AspectRatio) op is present.
        ArHoldPolicy? activePolicy = null;
        var holdPolicyOptions = new List<HoldPolicyOptionSummary>();
        var arOp = draftSpec.Operations.FirstOrDefault(o =>
            o.Kind == GeometryEditOpKind.SetDrivingDimension &&
            string.Equals(o.Dimension, "AspectRatio", StringComparison.Ordinal));
        if (arOp is not null)
        {
            activePolicy = holdPolicyOverride ?? ParseHoldPolicy(arOp.HoldPolicy);
            foreach (ArHoldPolicy policy in new[] { ArHoldPolicy.HoldSpan, ArHoldPolicy.HoldArea, ArHoldPolicy.HoldRootChord })
            {
                holdPolicyOptions.Add(EvaluateHoldPolicyOption(baseSourceBytes, baseEst, arOp.TargetValue!.Value, policy));
            }
        }

        byte[] workBytes = baseSourceBytes;
        var disclosures = new List<string>();
        bool profileTunedHoldSpanAndAr = false;

        for (int opIndex = 0; opIndex < draftSpec.Operations.Count; opIndex++)
        {
            var op = draftSpec.Operations[opIndex];
            var step = ExecuteSingleOp(
                workBytes,
                baseRootChord,
                baseTipChord,
                op,
                opIndex,
                draftSpec,
                activePolicy,
                mySectionDatSnapshots,
                disclosures,
                ref profileTunedHoldSpanAndAr);

            if (!step.Succeeded)
            {
                return Refused(
                    draftSpec,
                    baseAcceptedId,
                    drifted,
                    step.ErrorCode!,
                    step.ErrorMessage!,
                    step.MaxFeasibleLimitMm,
                    step.RepairDraft,
                    baseEst,
                    activePolicy,
                    holdPolicyOptions);
            }

            workBytes = step.Bytes!;
        }

        var finalParse = FoilSource.Parse(workBytes);
        if (!finalParse.IsParsed || finalParse.Definition is not { Kind: "foil" } finalDef || finalParse.SurfaceHash is null)
        {
            string code = finalParse.Diagnostics.FirstOrDefault()?.Code ?? "DSL-PATCH";
            return Refused(draftSpec, baseAcceptedId, drifted, code, "Compiled candidate failed FoilDSL parse.", null, null, baseEst, activePolicy, holdPolicyOptions);
        }

        var afterEst = WingEstimates.From(workBytes, "preview", 0);

        if (!TipChord.Admits(baseTipChord, baseRootChord, afterEst.TipChordMeters, afterEst.RootChordMeters))
        {
            return Refused(
                draftSpec,
                baseAcceptedId,
                drifted,
                TipChord.RefusalCode,
                TipChord.TypedRefusalReason(afterEst.RootChordMeters),
                null,
                null,
                baseEst,
                activePolicy,
                holdPolicyOptions);
        }

        var assessment = Geometry.Assess(finalParse);
        if (assessment.Status != GeometryStatus.Certified || assessment.Certificate is null)
        {
            string code = string.Equals(assessment.Reason, "Continuous chord is nonpositive.", StringComparison.Ordinal)
                ? "DSL-EDGES-CROSS"
                : assessment.Code ?? "DSL-GEOMETRY";
            return Refused(
                draftSpec,
                baseAcceptedId,
                drifted,
                code,
                assessment.Reason ?? "Geometry assessment did not certify candidate.",
                null,
                null,
                baseEst,
                activePolicy,
                holdPolicyOptions);
        }

        if (profileTunedHoldSpanAndAr)
        {
            if (Math.Abs(afterEst.SpanMeters - baseEst.SpanMeters) > 1e-6 ||
                Math.Abs(afterEst.AreaSquareMeters - baseEst.AreaSquareMeters) > 1e-6 ||
                Math.Abs(afterEst.AspectRatio - baseEst.AspectRatio) > 1e-4)
            {
                return Refused(
                    draftSpec,
                    baseAcceptedId,
                    drifted,
                    "DSL-INVARIANT-PLANFORM",
                    "Profile tuning with holdSpanAndAr=true unexpectedly altered span, area, or AR.",
                    null,
                    null,
                    baseEst,
                    activePolicy,
                    holdPolicyOptions);
            }
        }

        var diffRows = BuildDiffRows(baseDef, finalDef, baseEst, afterEst, draftSpec.Operations, activePolicy, profileTunedHoldSpanAndAr);

        return new CadEditPreview(
            ProposalId: draftSpec.ProposalId,
            BaseAcceptedId: baseAcceptedId,
            Succeeded: true,
            BaseDriftDetected: drifted,
            AcceptAllowed: !drifted,
            ErrorCode: drifted ? "AI-BASE-DRIFT" : null,
            ErrorMessage: drifted ? $"Accept disabled — base design revision moved from '{baseAcceptedId}' to '{currentAcceptedId}'." : null,
            MaxFeasibleLimitMm: null,
            RepairDraft: null,
            CandidateSourceBytes: workBytes,
            CandidateSurfaceHash: finalParse.SurfaceHash,
            CandidateFoilDslVersion: finalDef.Version,
            BeforeEstimates: baseEst,
            AfterEstimates: afterEst,
            ActiveHoldPolicy: activePolicy,
            HoldPolicyOptions: holdPolicyOptions,
            DiffRows: diffRows,
            Disclosures: disclosures.Distinct(StringComparer.Ordinal).ToArray(),
            Operations: draftSpec.Operations);
    }

    public static string CommitPreview(AuthoringSession session, string operationId, CadEditPreview preview)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(preview);
        if (!preview.Succeeded || preview.CandidateSourceBytes is null || preview.CandidateSourceBytes.Length == 0)
            throw new ContractError(preview.ErrorCode ?? "AI-PREVIEW-INVALID", preview.ErrorMessage ?? "Preview is not admissible.");
        if (preview.BaseDriftDetected || !preview.AcceptAllowed)
            throw new ContractError("AI-BASE-DRIFT", preview.ErrorMessage ?? "Base revision moved since preview.");

        return session.CommitGuidedEdit(operationId, preview.BaseAcceptedId, preview.ProposalId, preview.CandidateSourceBytes);
    }

    /// <summary>
    /// Deterministic starter plans for the 4 canonical Area 2 CAD conversational scenarios
    /// (<c>spec-guided-ai-assistant §A3</c>) — zero raw coordinates.
    /// </summary>
    public static GeometryEditDraftSpec BuildStarterPlan(string starterId, string baseAcceptedId, string? proposalId = null)
    {
        string id = string.IsNullOrWhiteSpace(proposalId) ? Guid.NewGuid().ToString("D") : proposalId.Trim();
        return starterId switch
        {
            "round-tip" => new GeometryEditDraftSpec(
                id,
                baseAcceptedId,
                [
                    new(GeometryEditOpKind.SetTipTangent, null, null, null, null, null, null, null, null, Rail: "leading", TangentKind: "Vertical"),
                    new(GeometryEditOpKind.SetTipRadius, null, null, null, "mm", null, null, null, null, Rail: "leading", RadiusMm: 24.0),
                    new(GeometryEditOpKind.SetTipTangent, null, null, null, null, null, null, null, null, Rail: "trailing", TangentKind: "Vertical"),
                    new(GeometryEditOpKind.SetTipRadius, null, null, null, "mm", null, null, null, null, Rail: "trailing", RadiusMm: 10.0),
                    new(GeometryEditOpKind.SetTipCap, null, null, null, null, null, null, null, null, TipMode: "Rounded", CapRatio: 1.0)
                ],
                [
                    new("edits[0..4]", ProvenanceTag.Stated, "Vertical LE 24 mm / TE 10 mm + Rounded cap 1.00", "Make the tip rounder (FoilDSL 4.2)")
                ],
                false, true, null),

            "ar-10" => new GeometryEditDraftSpec(
                id,
                baseAcceptedId,
                [
                    new(GeometryEditOpKind.SetDrivingDimension, null, null, null, "dimensionless", null, null, null, null,
                        Dimension: "AspectRatio", TargetValue: 10.0, HoldPolicy: nameof(ArHoldPolicy.HoldSpan))
                ],
                [
                    new("edits[0]", ProvenanceTag.Stated, "AspectRatio = 10.00 (HoldSpan default)", "Make the AR 10")
                ],
                false, true, null),

            "earlier-takeoff" => new GeometryEditDraftSpec(
                id,
                baseAcceptedId,
                [
                    new(GeometryEditOpKind.TuneSectionProfile, null, 0.0, null, null, "cfdw-surf-118", null, null, null,
                        StationScope: "root-mid", EtaStart: 0.0, EtaEnd: 0.70, ProfileMode: "CatalogReplace", HoldSpanAndAr: true, TargetSpeedKn: 9.2),
                    new(GeometryEditOpKind.TuneSectionProfile, null, 1.0, null, null, "cfdw-surf-105", null, null, null,
                        StationScope: "tip", EtaStart: 1.0, EtaEnd: 1.0, ProfileMode: "CatalogReplace", HoldSpanAndAr: true)
                ],
                [
                    new("edits[0..1]", ProvenanceTag.Inferred, "cfdw-surf-118 root-mid, cfdw-surf-105 tip (holdSpanAndAr=true)", "Higher camber for earlier takeoff while holding span and AR")
                ],
                false, true, null),

            "swept-le-straight-te" => new GeometryEditDraftSpec(
                id,
                baseAcceptedId,
                [
                    new(GeometryEditOpKind.AdjustRailSweep, null, null, null, "deg", null, null, null, null,
                        Rail: "leading", SweepDeltaDeg: 6.5, OuterCurvatureBias: 0.18, PreserveRootTangent: true, PreserveMinTipChord: true),
                    new(GeometryEditOpKind.AdjustRailSweep, null, null, null, "deg", null, null, null, null,
                        Rail: "trailing", SweepDeltaDeg: 8.5, StraightenFactor: 0.72, PreserveRootTangent: true, PreserveMinTipChord: true)
                ],
                [
                    new("edits[0..1]", ProvenanceTag.Stated, "+6.5 deg LE sweep, +8.5 deg TE sweep with 0.72 straightening", "Swept leading edge and straighter trailing edge")
                ],
                false, true, null),

            _ => throw new ArgumentOutOfRangeException(nameof(starterId), starterId, "Unknown guided starter id.")
        };
    }

    private sealed record StepOutcome(
        bool Succeeded,
        byte[]? Bytes = null,
        string? ErrorCode = null,
        string? ErrorMessage = null,
        double? MaxFeasibleLimitMm = null,
        GeometryEditDraftSpec? RepairDraft = null);

    private static StepOutcome ExecuteSingleOp(
        byte[] sourceBytes,
        double baseRootChord,
        double baseTipChord,
        GeometryEditOp op,
        int opIndex,
        GeometryEditDraftSpec draftSpec,
        ArHoldPolicy? activeHoldPolicy,
        IReadOnlyDictionary<string, string>? mySectionDatSnapshots,
        List<string> disclosures,
        ref bool profileTunedHoldSpanAndAr)
    {
        var parsed = FoilSource.Parse(sourceBytes);
        if (!parsed.IsParsed || parsed.Definition is not { Kind: "foil" } def)
            return new(false, ErrorCode: parsed.Diagnostics.FirstOrDefault()?.Code ?? "DSL-PATCH", ErrorMessage: "Could not parse wing source.");

        switch (op.Kind)
        {
            case GeometryEditOpKind.SetTipTangent:
                {
                    string rail = op.Rail ?? "leading";
                    bool vertical = string.Equals(op.TangentKind, "Vertical", StringComparison.Ordinal);
                    var original = def.Curves[rail];
                    bool CandidateOk(Curve c) => IsRailCandidateAdmitted(def, rail, c, baseTipChord, baseRootChord);
                    try
                    {
                        var updated = ChannelEdits.SetTipVertical(original, vertical, def.HalfSpan, CandidateOk);
                        byte[] printed = PrintUpdatedCurve(def, rail, updated);
                        return new(true, printed);
                    }
                    catch (ContractError ex)
                    {
                        return new(false, ErrorCode: ex.Code, ErrorMessage: ex.Reason ?? ex.Code);
                    }
                }

            case GeometryEditOpKind.SetTipRadius:
                {
                    string rail = op.Rail ?? "leading";
                    double targetRadiusM = (op.RadiusMm ?? 0.0) / 1000.0;
                    var original = def.Curves[rail];
                    bool CandidateOk(Curve c) => IsRailCandidateAdmitted(def, rail, c, baseTipChord, baseRootChord);

                    bool Admitted(Curve cand)
                    {
                        try
                        {
                            double rCand = Planform.TipRadiusMeters(cand, def.HalfSpan);
                            if (!ChannelEdits.WithinTipRadiusEnvelope(cand, rCand, def.HalfSpan, baseRootChord))
                                return false;
                            return IsRailCandidateAdmitted(def, rail, cand, baseTipChord, baseRootChord);
                        }
                        catch (ContractError) { return false; }
                    }

                    StepOutcome BuildRadiusRefusal(Curve baseCurve)
                    {
                        double maxFeasibleM = ChannelEdits.MaxFeasibleTipRadiusMeters(baseCurve, def.HalfSpan, targetRadiusM, Admitted);
                        double maxMm = Math.Floor(maxFeasibleM * 1000.0 * 100.0) / 100.0;
                        GeometryEditDraftSpec? repair = null;
                        if (maxMm >= 0.5)
                        {
                            var repairedOps = draftSpec.Operations.ToArray();
                            repairedOps[opIndex] = op with { RadiusMm = maxMm };
                            repair = draftSpec with { Operations = repairedOps };
                        }
                        string msg = string.Create(CultureInfo.InvariantCulture,
                            $"Tip radius {op.RadiusMm:0.0} mm exceeds feasible envelope (max {maxMm:0.00} mm at current tip chord and span). Use {maxMm:0.00} mm");
                        return new(false, ErrorCode: "DSL-TIP-RADIUS-BOUNDS", ErrorMessage: msg, MaxFeasibleLimitMm: maxMm > 0 ? maxMm : null, RepairDraft: repair);
                    }

                    try
                    {
                        if (!TipCapMath.IsVerticalTip(original) || !original.Tangents.Any(t => t.Id == original.Ids[^1] && t.Kind == "vertical"))
                        {
                            original = ChannelEdits.SetTipVertical(original, true, def.HalfSpan, CandidateOk);
                        }

                        var updated = ChannelEdits.WithTipRadius(original, targetRadiusM, def.HalfSpan);
                        if (!ChannelEdits.WithinTipRadiusEnvelope(updated, targetRadiusM, def.HalfSpan, baseRootChord))
                            return BuildRadiusRefusal(original);
                        byte[] printed = PrintUpdatedCurve(def, rail, updated);
                        var checkParse = FoilSource.Parse(printed);
                        if (!checkParse.IsParsed || checkParse.Definition is null)
                            return BuildRadiusRefusal(original);
                        if (!TipChord.Admits(baseTipChord, baseRootChord, WingEstimates.Chord(checkParse.Definition, 1), WingEstimates.Chord(checkParse.Definition, 0)))
                            return BuildRadiusRefusal(original);
                        if (Geometry.Assess(checkParse).Status != GeometryStatus.Certified)
                            return BuildRadiusRefusal(original);
                        return new(true, printed);
                    }
                    catch (ContractError)
                    {
                        return BuildRadiusRefusal(original);
                    }
                }

            case GeometryEditOpKind.SetTipCap:
                {
                    string mappedMode = string.Equals(op.TipMode, "Rounded", StringComparison.Ordinal) ? "rounded" : "open";
                    try
                    {
                        byte[] patched = FoilSource.PatchTipCap(sourceBytes, mappedMode, op.CapRatio);
                        if (mappedMode == "rounded")
                            disclosures.Add(RoundedTipCapDisclosure);
                        return new(true, patched);
                    }
                    catch (ContractError ex)
                    {
                        return new(false, ErrorCode: ex.Code, ErrorMessage: ex.Reason ?? ex.Code);
                    }
                }

            case GeometryEditOpKind.SetDrivingDimension:
                {
                    var currentEst = WingEstimates.From(sourceBytes, "preview", 0);
                    double targetVal = op.TargetValue ?? 0.0;
                    ArHoldPolicy policy = activeHoldPolicy ?? ParseHoldPolicy(op.HoldPolicy);

                    (double spanScale, double chordScale) = ComputeDimensionScales(op.Dimension ?? "AspectRatio", op.Unit, targetVal, policy, currentEst);
                    if (!double.IsFinite(spanScale) || spanScale <= 0 || !double.IsFinite(chordScale) || chordScale <= 0)
                        return new(false, ErrorCode: "DSL-UNIT", ErrorMessage: "Driving dimension produced a non-positive scale.");

                    byte[] scaled = ApplyPlanformScaling(def, spanScale, chordScale);
                    var scaledEst = WingEstimates.From(scaled, "preview", 0);
                    if (!TipChord.Admits(baseTipChord, baseRootChord, scaledEst.TipChordMeters, scaledEst.RootChordMeters))
                        return new(false, ErrorCode: TipChord.RefusalCode, ErrorMessage: TipChord.TypedRefusalReason(scaledEst.RootChordMeters));
                    return new(true, scaled);
                }

            case GeometryEditOpKind.TuneSectionProfile:
                {
                    string profileId = op.ProfileId ?? "";
                    if (!TryResolveProfileDat(profileId, mySectionDatSnapshots, out string? datText))
                        return new(false, ErrorCode: "unadmitted-profile", ErrorMessage: $"Profile '{profileId}' is not an admitted GEN or My section.");

                    double etaStart = op.EtaStart ?? 0.0;
                    double etaEnd = op.EtaEnd ?? 1.0;
                    var matchingIndices = SelectMatchingAssignments(def, op.StationScope ?? "all", etaStart, etaEnd);
                    if (matchingIndices.Count == 0)
                        return new(false, ErrorCode: "DSL-TARGET", ErrorMessage: "No section assignment matched the requested station scope.");

                    byte[] work = sourceBytes;
                    var targetSet = new HashSet<int>(matchingIndices);
                    var updatedProfiles = new HashSet<string>(StringComparer.Ordinal);

                    try
                    {
                        foreach (int idx in matchingIndices)
                        {
                            var curDef = FoilSource.Parse(work).Definition!;
                            string currentProfName = curDef.Profiles[curDef.Assignments[idx].Profile].Name;
                            bool sharedOutside = false;
                            for (int other = 0; other < curDef.Assignments.Length; other++)
                            {
                                if (!targetSet.Contains(other) &&
                                    string.Equals(curDef.Profiles[curDef.Assignments[other].Profile].Name, currentProfName, StringComparison.Ordinal))
                                {
                                    sharedOutside = true;
                                    break;
                                }
                            }

                            if (sharedOutside)
                            {
                                var indep = FoilSource.MakeIndependent(work, currentProfName, idx);
                                work = indep.Source;
                                currentProfName = indep.NewProfile;
                            }

                            if (!updatedProfiles.Add(currentProfName))
                                continue;

                            var imported = FoilSource.ImportDat(Encoding.UTF8.GetBytes(datText!), currentProfName);
                            if (!imported.Accepted || imported.MaxResidual > MaxCstResidual)
                            {
                                return new(false, ErrorCode: "ANA-POLAR-NONCOMPUTABLE",
                                    ErrorMessage: string.Create(CultureInfo.InvariantCulture,
                                        $"Unavailable — section fit residual {imported.MaxResidual:0.00000} c exceeds the limit 6.5 x 10^-4 c"));
                            }

                            work = FoilSource.ReplaceProfileBlock(work, currentProfName, imported.ProfileBlock);
                        }
                    }
                    catch (ContractError ex)
                    {
                        return new(false, ErrorCode: ex.Code, ErrorMessage: ex.Reason ?? ex.Code);
                    }

                    if (op.HoldSpanAndAr ?? true)
                        profileTunedHoldSpanAndAr = true;
                    disclosures.Add(ProfileLiftDisclosure);
                    return new(true, work);
                }

            case GeometryEditOpKind.AdjustRailSweep:
                {
                    string rail = op.Rail ?? "leading";
                    double sweepDeg = op.SweepDeltaDeg ?? 0.0;
                    double outerBias = op.OuterCurvatureBias ?? 0.0;
                    double straighten = op.StraightenFactor ?? 0.0;
                    bool preserveRoot = op.PreserveRootTangent ?? true;

                    var orig = def.Curves[rail];
                    var pts = orig.Points.Select(p => (double[])p.Clone()).ToArray();
                    int n = pts.Length;
                    bool verticalTip = TipCapMath.IsVerticalTip(orig);

                    double totalAftShift = def.HalfSpan * double.TanPi(sweepDeg / 180.0);
                    int startIdx = preserveRoot ? 2 : 1;
                    double tipDxApplied = 0.0;

                    for (int i = startIdx; i < n; i++)
                    {
                        if (verticalTip && i == n - 2)
                            continue; // Handled after tip end so tip handle rides TipEnd preserving R_tip.
                        double eta = Math.Clamp(pts[i][0], 0.0, 1.0);
                        // Smooth polynomial curvature weight in [0, 1] without Math.Pow (Ruling 156).
                        double weight = Math.Clamp(eta * (1.0 + outerBias * (eta - 1.0)), 0.0, 1.5);
                        double dx = totalAftShift * weight;
                        pts[i][1] += dx;
                        if (i == n - 1)
                            tipDxApplied = dx;
                    }

                    if (straighten > 0.0)
                    {
                        double xRoot = pts[0][1];
                        double xTip = pts[n - 1][1];
                        int endInterior = verticalTip ? n - 2 : n - 1;
                        for (int i = startIdx; i < endInterior; i++)
                        {
                            double eta = Math.Clamp(pts[i][0], 0.0, 1.0);
                            double xStraight = xRoot + eta * (xTip - xRoot);
                            pts[i][1] = (1.0 - straighten) * pts[i][1] + straighten * xStraight;
                        }
                    }

                    if (verticalTip)
                    {
                        pts[n - 2][1] += tipDxApplied;
                    }

                    var updatedCurve = orig with { Points = pts };
                    byte[] printed = PrintUpdatedCurve(def, rail, updatedCurve);
                    return new(true, printed);
                }

            case GeometryEditOpKind.ChannelDelta:
                {
                    string curveName = string.Equals(op.Channel, "elevation", StringComparison.OrdinalIgnoreCase)
                        ? "dihedral"
                        : (op.Channel ?? "twist").ToLowerInvariant();
                    if (!def.Curves.TryGetValue(curveName, out var orig))
                        return new(false, ErrorCode: "DSL-TARGET", ErrorMessage: $"Curve '{curveName}' not found.");
                    double targetEta = Math.Clamp(op.Eta ?? 0.5, 0.0, 1.0);
                    double delta = string.Equals(op.Unit, "mm", StringComparison.OrdinalIgnoreCase)
                        ? (op.DeltaValue ?? 0.0) / 1000.0
                        : (op.DeltaValue ?? 0.0);
                    var pts = orig.Points.Select(p => (double[])p.Clone()).ToArray();
                    int nearest = 0;
                    double bestDist = double.MaxValue;
                    for (int i = 0; i < pts.Length; i++)
                    {
                        double d = Math.Abs(pts[i][0] - targetEta);
                        if (d < bestDist) { bestDist = d; nearest = i; }
                    }
                    pts[nearest][1] += delta;
                    return new(true, PrintUpdatedCurve(def, curveName, orig with { Points = pts }));
                }

            case GeometryEditOpKind.AddStation:
                {
                    var orig = def.Curves["trailing"];
                    var added = ChannelEdits.Add(orig, op.Eta ?? 0.5);
                    return new(true, PrintUpdatedCurve(def, "trailing", added.Curve));
                }

            case GeometryEditOpKind.AssignProfile:
                {
                    var synth = op with
                    {
                        Kind = GeometryEditOpKind.TuneSectionProfile,
                        StationScope = "all",
                        EtaStart = op.Eta ?? 0.0,
                        EtaEnd = op.Eta ?? 0.0,
                        ProfileMode = "CatalogReplace",
                        HoldSpanAndAr = true
                    };
                    return ExecuteSingleOp(sourceBytes, baseRootChord, baseTipChord, synth, opIndex, draftSpec, activeHoldPolicy, mySectionDatSnapshots, disclosures, ref profileTunedHoldSpanAndAr);
                }

            default:
                return new(false, ErrorCode: "DSL-UNSUPPORTED-OP",
                    ErrorMessage: $"Operation '{op.Kind}' is not supported by the guided CAD compiler.");
        }
    }

    private static HoldPolicyOptionSummary EvaluateHoldPolicyOption(
        byte[] baseSourceBytes,
        WingEstimates baseEst,
        double targetAr,
        ArHoldPolicy policy)
    {
        var def = FoilSource.Parse(baseSourceBytes).Definition!;
        var (spanScale, chordScale) = ComputeDimensionScales("AspectRatio", "dimensionless", targetAr, policy, baseEst);
        if (!double.IsFinite(spanScale) || spanScale <= 0 || !double.IsFinite(chordScale) || chordScale <= 0)
        {
            return new(policy, baseEst.SpanMeters, baseEst.AreaSquareMeters, baseEst.AspectRatio,
                baseEst.RootChordMeters, baseEst.TipChordMeters, false, "DSL-UNIT");
        }

        byte[] scaled = ApplyPlanformScaling(def, spanScale, chordScale);
        var nextParse = FoilSource.Parse(scaled);
        if (!nextParse.IsParsed || nextParse.Definition is null)
        {
            return new(policy, baseEst.SpanMeters, baseEst.AreaSquareMeters, baseEst.AspectRatio,
                baseEst.RootChordMeters, baseEst.TipChordMeters, false, "DSL-PATCH");
        }
        var afterEst = WingEstimates.From(scaled, "preview", 0);
        if (!TipChord.Admits(baseEst.TipChordMeters, baseEst.RootChordMeters, afterEst.TipChordMeters, afterEst.RootChordMeters))
        {
            return new(policy, afterEst.SpanMeters, afterEst.AreaSquareMeters, afterEst.AspectRatio,
                afterEst.RootChordMeters, afterEst.TipChordMeters, false, TipChord.RefusalCode);
        }
        bool certified = Geometry.Assess(nextParse).Status == GeometryStatus.Certified;
        return new(policy, afterEst.SpanMeters, afterEst.AreaSquareMeters, afterEst.AspectRatio,
            afterEst.RootChordMeters, afterEst.TipChordMeters, certified, certified ? null : "DSL-GEOMETRY");
    }

    private static (double SpanScale, double ChordScale) ComputeDimensionScales(
        string dimension,
        string? unit,
        double targetValue,
        ArHoldPolicy policy,
        WingEstimates current)
    {
        if (string.Equals(dimension, "AspectRatio", StringComparison.Ordinal))
        {
            return policy switch
            {
                ArHoldPolicy.HoldSpan => (1.0, current.AspectRatio / targetValue),
                ArHoldPolicy.HoldArea =>
                    (Math.Sqrt(targetValue * current.AreaSquareMeters) / current.SpanMeters,
                     current.SpanMeters / Math.Sqrt(targetValue * current.AreaSquareMeters)),
                ArHoldPolicy.HoldRootChord => (targetValue / current.AspectRatio, 1.0),
                _ => (1.0, current.AspectRatio / targetValue)
            };
        }

        if (string.Equals(dimension, "Span", StringComparison.Ordinal))
        {
            double targetM = string.Equals(unit, "mm", StringComparison.OrdinalIgnoreCase) ? targetValue / 1000.0 : targetValue;
            double s = targetM / current.SpanMeters;
            return policy == ArHoldPolicy.HoldArea ? (s, 1.0 / s) : (s, 1.0);
        }

        // Area
        double targetAreaM2 = string.Equals(unit, "cm2", StringComparison.OrdinalIgnoreCase) ? targetValue / 1e4 : targetValue;
        double areaRatio = targetAreaM2 / current.AreaSquareMeters;
        return policy switch
        {
            ArHoldPolicy.HoldSpan => (1.0, areaRatio),
            ArHoldPolicy.HoldRootChord => (areaRatio, 1.0),
            _ => (Math.Sqrt(areaRatio), Math.Sqrt(areaRatio))
        };
    }

    private static byte[] ApplyPlanformScaling(Definition def, double spanScale, double chordScale)
    {
        double newHalfSpan = def.HalfSpan * spanScale;
        double xRef = def.Curves["leading"].Points[0][1];

        Curve ScaleRail(Curve c)
        {
            var pts = c.Points.Select(p => new[] { p[0], xRef + chordScale * (p[1] - xRef) }).ToArray();
            return c with { Points = pts };
        }

        var curves = new Dictionary<string, Curve>(def.Curves, StringComparer.Ordinal)
        {
            ["leading"] = ScaleRail(def.Curves["leading"]),
            ["trailing"] = ScaleRail(def.Curves["trailing"])
        };

        var updated = def with { HalfSpan = newHalfSpan, Curves = curves };
        byte[] printed = FoilSource.Print(updated);
        if (NeedsHeader42(updated))
            printed = FoilSource.EnsureHeader42(printed);
        return printed;
    }

    private static bool IsRailCandidateAdmitted(Definition def, string rail, Curve cand, double baseTipChord, double baseRootChord)
    {
        try
        {
            byte[] bytes = PrintUpdatedCurve(def, rail, cand);
            var next = FoilSource.Parse(bytes);
            if (!next.IsParsed || next.Definition is null) return false;
            if (!TipChord.Admits(baseTipChord, baseRootChord, WingEstimates.Chord(next.Definition, 1), WingEstimates.Chord(next.Definition, 0)))
                return false;
            return Geometry.Assess(next).Status == GeometryStatus.Certified;
        }
        catch (ContractError)
        {
            return false;
        }
    }

    private static byte[] PrintUpdatedCurve(Definition def, string rail, Curve changed)
    {
        var curves = new Dictionary<string, Curve>(def.Curves, StringComparer.Ordinal) { [rail] = changed };
        var updatedDef = def with { Curves = curves };
        byte[] printed = FoilSource.Print(updatedDef);
        if (NeedsHeader42(updatedDef))
            printed = FoilSource.EnsureHeader42(printed);
        else if (changed.Tangents.Length > 0 || changed.Points.Length > 10 || changed.Points.Length < 6)
            printed = FoilSource.EnsureHeader41(printed);
        return printed;
    }

    private static bool NeedsHeader42(Definition def) =>
        def.Tip == "rounded" ||
        TipCapMath.HasVerticalTip(def) ||
        def.Curves.Values.Any(c => c.Path is "leading" or "trailing" && c.Tangents.Any(t => t.Kind == "vertical"));

    private static bool TryResolveProfileDat(string profileId, IReadOnlyDictionary<string, string>? mySectionDatSnapshots, out string? datText)
    {
        if (mySectionDatSnapshots is not null && mySectionDatSnapshots.TryGetValue(profileId, out var custom) && !string.IsNullOrWhiteSpace(custom))
        {
            datText = custom;
            return true;
        }
        foreach (var entry in Catalog.Load())
        {
            if (string.Equals(entry.Id, profileId, StringComparison.OrdinalIgnoreCase) &&
                entry.DisabledReason is null &&
                entry.Coordinates is { Length: > 0 })
            {
                datText = Encoding.UTF8.GetString(entry.Coordinates);
                return true;
            }
        }
        datText = null;
        return false;
    }

    private static List<int> SelectMatchingAssignments(Definition def, string scope, double etaStart, double etaEnd)
    {
        var list = new List<int>();
        for (int i = 0; i < def.Assignments.Length; i++)
        {
            double eta = def.Assignments[i].Eta;
            bool match = scope switch
            {
                "root" => eta <= 0.05,
                "tip" => eta >= 0.95,
                "all" => true,
                _ => eta >= etaStart - 1e-6 && eta <= etaEnd + 1e-6
            };
            if (match) list.Add(i);
        }

        if (list.Count == 0 && def.Assignments.Length > 0)
        {
            double mid = 0.5 * (etaStart + etaEnd);
            int nearest = 0;
            double best = double.MaxValue;
            for (int i = 0; i < def.Assignments.Length; i++)
            {
                double d = Math.Abs(def.Assignments[i].Eta - mid);
                if (d < best) { best = d; nearest = i; }
            }
            list.Add(nearest);
        }

        return list;
    }

    private static ArHoldPolicy ParseHoldPolicy(string? raw) => raw switch
    {
        nameof(ArHoldPolicy.HoldArea) => ArHoldPolicy.HoldArea,
        nameof(ArHoldPolicy.HoldRootChord) => ArHoldPolicy.HoldRootChord,
        _ => ArHoldPolicy.HoldSpan
    };

    private static IReadOnlyList<BeforeAfterDiffRow> BuildDiffRows(
        Definition beforeDef,
        Definition afterDef,
        WingEstimates before,
        WingEstimates after,
        IReadOnlyList<GeometryEditOp> ops,
        ArHoldPolicy? activeHoldPolicy,
        bool holdSpanAndAr)
    {
        var rows = new List<BeforeAfterDiffRow>();

        if (!string.Equals(beforeDef.Version, afterDef.Version, StringComparison.Ordinal))
        {
            rows.Add(new("FoilDSL version", beforeDef.Version, afterDef.Version, null, GuidedDiffBadge.Derived));
        }

        bool spanPreserved = Math.Abs(before.SpanMeters - after.SpanMeters) < 1e-5;
        bool areaPreserved = Math.Abs(before.AreaSquareMeters - after.AreaSquareMeters) < 1e-6;
        bool arPreserved = Math.Abs(before.AspectRatio - after.AspectRatio) < 1e-3;
        bool rootPreserved = Math.Abs(before.RootChordMeters - after.RootChordMeters) < 1e-5;

        bool arStated = ops.Any(o => o.Kind == GeometryEditOpKind.SetDrivingDimension && o.Dimension == "AspectRatio");

        rows.Add(new(
            "Projected span",
            Format(before.SpanMeters * 1000.0, "0.0"),
            Format(after.SpanMeters * 1000.0, "0.0"),
            "mm",
            spanPreserved ? GuidedDiffBadge.Preserved : GuidedDiffBadge.Derived));

        if (afterDef.Tip == "rounded" || beforeDef.Tip == "rounded")
        {
            rows.Add(new(
                "Overall span (with cap)",
                Format(before.OverallSpanMeters * 1000.0, "0.0"),
                Format(after.OverallSpanMeters * 1000.0, "0.0"),
                "mm",
                GuidedDiffBadge.Derived));
        }

        rows.Add(new(
            "Projected area",
            Format(before.AreaSquareMeters * 1e4, "0.0"),
            Format(after.AreaSquareMeters * 1e4, "0.0"),
            "cm²",
            areaPreserved ? GuidedDiffBadge.Preserved : GuidedDiffBadge.Derived));

        rows.Add(new(
            "Aspect ratio",
            Format(before.AspectRatio, "0.00"),
            Format(after.AspectRatio, "0.00"),
            null,
            arStated ? GuidedDiffBadge.Stated : (arPreserved || holdSpanAndAr ? GuidedDiffBadge.Preserved : GuidedDiffBadge.Derived)));

        rows.Add(new(
            "Root chord",
            Format(before.RootChordMeters * 1000.0, "0.0"),
            Format(after.RootChordMeters * 1000.0, "0.0"),
            "mm",
            rootPreserved || activeHoldPolicy == ArHoldPolicy.HoldRootChord ? GuidedDiffBadge.Preserved : GuidedDiffBadge.Derived));

        rows.Add(new(
            "Tip chord",
            Format(before.TipChordMeters * 1000.0, "0.0"),
            Format(after.TipChordMeters * 1000.0, "0.0"),
            "mm",
            Math.Abs(before.TipChordMeters - after.TipChordMeters) < 1e-5 ? GuidedDiffBadge.Preserved : GuidedDiffBadge.Derived));

        if (!string.Equals(beforeDef.Tip, afterDef.Tip, StringComparison.Ordinal))
        {
            rows.Add(new(
                "3D tip cap",
                beforeDef.Tip == "rounded" ? $"Rounded ({Format(beforeDef.TipCapRatio, "0.00")})" : "Flat (open)",
                afterDef.Tip == "rounded" ? $"Rounded ({Format(afterDef.TipCapRatio, "0.00")})" : "Flat (open)",
                null,
                GuidedDiffBadge.Stated));
        }

        foreach (string rail in new[] { "leading", "trailing" })
        {
            bool bVert = TipCapMath.IsVerticalTip(beforeDef.Curves[rail]);
            bool aVert = TipCapMath.IsVerticalTip(afterDef.Curves[rail]);
            if (bVert || aVert)
            {
                double bR = bVert ? Planform.TipRadiusMeters(beforeDef.Curves[rail], beforeDef.HalfSpan) * 1000.0 : double.PositiveInfinity;
                double aR = aVert ? Planform.TipRadiusMeters(afterDef.Curves[rail], afterDef.HalfSpan) * 1000.0 : double.PositiveInfinity;
                string label = rail == "leading" ? "LE tip radius" : "TE tip radius";
                rows.Add(new(
                    label,
                    double.IsFinite(bR) ? Format(bR, "0.0") : "∞ (Free)",
                    double.IsFinite(aR) ? Format(aR, "0.0") : "∞ (Free)",
                    "mm",
                    GuidedDiffBadge.Stated));
            }
        }

        return rows;
    }

    private static string Format(double v, string fmt) =>
        v.ToString(fmt, CultureInfo.InvariantCulture);

    private static CadEditPreview Refused(
        GeometryEditDraftSpec draftSpec,
        string baseAcceptedId,
        bool drifted,
        string code,
        string message,
        double? maxFeasibleMm,
        GeometryEditDraftSpec? repairDraft,
        WingEstimates? baseEst,
        ArHoldPolicy? activePolicy,
        IReadOnlyList<HoldPolicyOptionSummary> holdPolicyOptions) =>
        new(
            ProposalId: draftSpec.ProposalId,
            BaseAcceptedId: baseAcceptedId,
            Succeeded: false,
            BaseDriftDetected: drifted,
            AcceptAllowed: false,
            ErrorCode: code,
            ErrorMessage: message,
            MaxFeasibleLimitMm: maxFeasibleMm,
            RepairDraft: repairDraft,
            CandidateSourceBytes: null,
            CandidateSurfaceHash: null,
            CandidateFoilDslVersion: null,
            BeforeEstimates: baseEst,
            AfterEstimates: null,
            ActiveHoldPolicy: activePolicy,
            HoldPolicyOptions: holdPolicyOptions,
            DiffRows: [],
            Disclosures: [],
            Operations: draftSpec.Operations);
}

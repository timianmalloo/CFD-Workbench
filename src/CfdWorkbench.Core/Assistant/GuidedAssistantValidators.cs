using System.Globalization;
using System.Text.Json;
using CfdWorkbench.Core.SolverSetup;

namespace CfdWorkbench.Core.Assistant;

/// <summary>
/// Pure zero-I/O validators for Option A Guided AI Assistant:
/// - <see cref="AssistantProposalKind.ContextualQa"/> (AI-03 numeral grounding, LAB-01 claim lint, SETUP-04 shell guard, KB/run citations)
/// - Six extended typed CAD command verbs in <see cref="AssistantProposalKind.GeometryEdit"/>:
///   <c>SetTipTangent</c>, <c>SetTipRadius</c>, <c>SetTipCap</c>, <c>SetDrivingDimension</c>,
///   <c>TuneSectionProfile</c>, and <c>AdjustRailSweep</c>.
/// </summary>
public static class GuidedAssistantValidators
{
    public static AssistantResponseValidation ValidateContextualQa(string rawJson, AssistantValidationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!AssistantValidators.TryParseStrictObject(rawJson, out var doc, out var err))
            return err!;

        using (doc!)
        {
            var root = doc.RootElement;
            IReadOnlySet<string> allowedRoot = AssistantResponseContracts.For(AssistantProposalKind.ContextualQa).Single.RootFieldNames;
            foreach (var prop in root.EnumerateObject())
            {
                if (AssistantValidators.ForbiddenGeometryOrPhysicsFields.Contains(prop.Name))
                    return Refused("forbidden-field:" + prop.Name, $"Proposal refused: field '{prop.Name}' is forbidden in contextual-qa.", input.FallbackText);
                if (!allowedRoot.Contains(prop.Name))
                    return Refused("extra-field:" + prop.Name, $"Proposal refused: unknown field '{prop.Name}' is not allowed in contextual-qa.", input.FallbackText);
            }

            if (!AssistantValidators.TryGetRequiredString(root, "kind", out string kind) || kind != "contextual-qa")
                return Refused("invalid-kind", "Proposal refused: kind must be 'contextual-qa'.", input.FallbackText);

            if (!AssistantValidators.TryGetRequiredString(root, "text", out string text))
                return Withheld("empty-text", "Response withheld: answer text is empty.", input.FallbackText);

            if (!AssistantValidators.TryResolveCitationsInternal(root, input, out var citations, out var citedLines, out string citMsg))
                return Withheld("unresolved-citation", citMsg, input.FallbackText);

            if (AssistantValidators.CheckExplanationTextSafetyInternal(text, input, citedLines) is { } safetyFail)
                return safetyFail;

            var disclosures = new List<string>();
            if (root.TryGetProperty("disclosures", out var discEl) && discEl.ValueKind != JsonValueKind.Null)
            {
                if (discEl.ValueKind != JsonValueKind.Array)
                    return Refused("invalid-field:disclosures", "Proposal refused: disclosures must be a string array.", input.FallbackText);
                foreach (var item in discEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
                        return Refused("invalid-field:disclosures", "Proposal refused: disclosures must contain non-empty strings.", input.FallbackText);
                    string d = item.GetString()!.Trim();
                    var lab = Lab01CopyLint.CheckText(d);
                    if (!lab.Passed)
                        return Withheld("lab01-forbidden-claim", $"Response withheld: forbidden LAB-01 claim '{lab.Violations[0].Snippet}' in disclosure.", input.FallbackText);
                    disclosures.Add(d);
                }
            }

            var qa = new ContextualQaProposal(text, citations, disclosures, input.CurrentAcceptedId);
            return new AssistantResponseValidation(
                Verdict: AssistantVerdict.Shown,
                Disposition: ProposalDisposition.Pending,
                Reason: "ok",
                Message: "Contextual Q&A verified.",
                DisplayText: text,
                Citations: citations,
                TriggersRun: false,
                ContextualQa: qa);
        }
    }

    internal static bool TryParseExtendedGeometryEditOp(
        string opName,
        JsonElement item,
        AssistantValidationInput input,
        out GeometryEditOp? op,
        out string reason,
        out string msg)
    {
        op = null;
        reason = "";
        msg = "";

        // Reject forbidden raw geometry/physics fields anywhere inside an edit op.
        foreach (var p in item.EnumerateObject())
        {
            if (AssistantValidators.ForbiddenGeometryOrPhysicsFields.Contains(p.Name))
            {
                reason = "forbidden-field:" + p.Name;
                msg = $"Proposal refused: field '{p.Name}' is forbidden in geometry-edit operation '{opName}'.";
                return false;
            }
        }

        switch (opName)
        {
            case "SetTipTangent":
                foreach (var p in item.EnumerateObject())
                {
                    if (p.Name is not ("op" or "rail" or "tangentKind"))
                    {
                        reason = "extra-field:" + p.Name;
                        msg = $"Proposal refused: unknown SetTipTangent field '{p.Name}'.";
                        return false;
                    }
                }
                if (!AssistantValidators.TryGetRequiredString(item, "rail", out string ttRail) || ttRail is not ("leading" or "trailing"))
                {
                    reason = "invalid-rail";
                    msg = $"Proposal refused: SetTipTangent rail '{ttRail}' must be 'leading' or 'trailing'.";
                    return false;
                }
                if (!AssistantValidators.TryGetRequiredString(item, "tangentKind", out string tKind) || tKind is not ("Free" or "Vertical"))
                {
                    reason = "invalid-tangent-kind";
                    msg = $"Proposal refused: SetTipTangent tangentKind '{tKind}' must be 'Free' or 'Vertical'.";
                    return false;
                }
                op = new GeometryEditOp(GeometryEditOpKind.SetTipTangent, null, null, null, null, null, null, null, null,
                    Rail: ttRail, TangentKind: tKind);
                return true;

            case "SetTipRadius":
                foreach (var p in item.EnumerateObject())
                {
                    if (p.Name is not ("op" or "rail" or "radiusMm"))
                    {
                        reason = "extra-field:" + p.Name;
                        msg = $"Proposal refused: unknown SetTipRadius field '{p.Name}'.";
                        return false;
                    }
                }
                if (!AssistantValidators.TryGetRequiredString(item, "rail", out string trRail) || trRail is not ("leading" or "trailing"))
                {
                    reason = "invalid-rail";
                    msg = $"Proposal refused: SetTipRadius rail '{trRail}' must be 'leading' or 'trailing'.";
                    return false;
                }
                if (!AssistantValidators.TryReadRequiredBoundedDouble(item, "radiusMm", 0.5, 500.0, out double radiusMm, out var rErr))
                {
                    reason = rErr.Reason; msg = rErr.Msg; return false;
                }
                op = new GeometryEditOp(GeometryEditOpKind.SetTipRadius, null, null, null, "mm", null, null, null, null,
                    Rail: trRail, RadiusMm: radiusMm);
                return true;

            case "SetTipCap":
                foreach (var p in item.EnumerateObject())
                {
                    if (p.Name is not ("op" or "tipMode" or "capRatio"))
                    {
                        reason = "extra-field:" + p.Name;
                        msg = $"Proposal refused: unknown SetTipCap field '{p.Name}'.";
                        return false;
                    }
                }
                if (!AssistantValidators.TryGetRequiredString(item, "tipMode", out string tipMode) || tipMode is not ("Flat" or "Rounded"))
                {
                    reason = "invalid-tip-mode";
                    msg = $"Proposal refused: SetTipCap tipMode '{tipMode}' must be 'Flat' or 'Rounded'.";
                    return false;
                }
                if (!AssistantValidators.TryReadOptionalBoundedDouble(item, "capRatio", TipCapMath.MinCapRatio, TipCapMath.MaxCapRatio, out double? capRatio, out var cErr))
                {
                    reason = cErr.Reason; msg = cErr.Msg; return false;
                }
                op = new GeometryEditOp(GeometryEditOpKind.SetTipCap, null, null, null, null, null, null, null, null,
                    TipMode: tipMode, CapRatio: capRatio ?? (tipMode == "Rounded" ? TipCapMath.DefaultCapRatio : null));
                return true;

            case "SetDrivingDimension":
                foreach (var p in item.EnumerateObject())
                {
                    if (p.Name is not ("op" or "dimension" or "targetValue" or "holdPolicy" or "unit"))
                    {
                        reason = "extra-field:" + p.Name;
                        msg = $"Proposal refused: unknown SetDrivingDimension field '{p.Name}'.";
                        return false;
                    }
                }
                if (!AssistantValidators.TryGetRequiredString(item, "dimension", out string dim) ||
                    dim is not ("AspectRatio" or "Span" or "Area"))
                {
                    reason = "invalid-dimension";
                    msg = $"Proposal refused: SetDrivingDimension dimension '{dim}' must be AspectRatio, Span, or Area.";
                    return false;
                }
                (double minVal, double maxVal) = dim switch
                {
                    "AspectRatio" => (2.0, 45.0),
                    "Span" => (0.35, 2.50),
                    _ => (0.02, 0.50) // Area in m^2 (or if unit == cm2 handled below)
                };
                string? dimUnit = null;
                if (item.TryGetProperty("unit", out var uEl) && uEl.ValueKind != JsonValueKind.Null)
                {
                    if (uEl.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(uEl.GetString()))
                    {
                        reason = "invalid-unit"; msg = "Proposal refused: unit must be a non-empty string."; return false;
                    }
                    dimUnit = uEl.GetString()!.Trim();
                }
                bool unitAllowed = dim switch
                {
                    "AspectRatio" => dimUnit is null || string.Equals(dimUnit, "dimensionless", StringComparison.OrdinalIgnoreCase),
                    "Span" => dimUnit is null || string.Equals(dimUnit, "m", StringComparison.OrdinalIgnoreCase) || string.Equals(dimUnit, "mm", StringComparison.OrdinalIgnoreCase),
                    "Area" => dimUnit is null || string.Equals(dimUnit, "m2", StringComparison.OrdinalIgnoreCase) || string.Equals(dimUnit, "cm2", StringComparison.OrdinalIgnoreCase),
                    _ => false
                };
                if (!unitAllowed)
                {
                    reason = "invalid-unit";
                    msg = $"Proposal refused: unit '{dimUnit}' is not allowed for dimension '{dim}'.";
                    return false;
                }
                if (dim == "Span" && string.Equals(dimUnit, "mm", StringComparison.OrdinalIgnoreCase))
                    (minVal, maxVal) = (350.0, 2500.0);
                else if (dim == "Area" && string.Equals(dimUnit, "cm2", StringComparison.OrdinalIgnoreCase))
                    (minVal, maxVal) = (200.0, 5000.0);

                if (!AssistantValidators.TryReadRequiredBoundedDouble(item, "targetValue", minVal, maxVal, out double targetVal, out var tvErr))
                {
                    reason = tvErr.Reason; msg = tvErr.Msg; return false;
                }
                string holdPolicy = nameof(ArHoldPolicy.HoldSpan);
                if (item.TryGetProperty("holdPolicy", out var hpEl) && hpEl.ValueKind != JsonValueKind.Null)
                {
                    if (hpEl.ValueKind != JsonValueKind.String || hpEl.GetString() is not ("HoldSpan" or "HoldArea" or "HoldRootChord"))
                    {
                        reason = "invalid-hold-policy";
                        msg = "Proposal refused: holdPolicy must be HoldSpan, HoldArea, or HoldRootChord.";
                        return false;
                    }
                    holdPolicy = hpEl.GetString()!;
                }
                op = new GeometryEditOp(GeometryEditOpKind.SetDrivingDimension, null, null, null, dimUnit, null, null, null, null,
                    Dimension: dim, TargetValue: targetVal, HoldPolicy: holdPolicy);
                return true;

            case "TuneSectionProfile":
                foreach (var p in item.EnumerateObject())
                {
                    if (p.Name is not ("op" or "stationScope" or "etaStart" or "etaEnd" or "profileMode" or "profileId" or "holdSpanAndAr" or "targetSpeedKn"))
                    {
                        reason = "extra-field:" + p.Name;
                        msg = $"Proposal refused: unknown TuneSectionProfile field '{p.Name}'.";
                        return false;
                    }
                }
                if (!AssistantValidators.TryGetRequiredString(item, "stationScope", out string scope) ||
                    scope is not ("root" or "root-mid" or "mid" or "tip" or "all"))
                {
                    reason = "invalid-station-scope";
                    msg = $"Proposal refused: stationScope '{scope}' must be root, root-mid, mid, tip, or all.";
                    return false;
                }
                if (!AssistantValidators.TryReadRequiredBoundedDouble(item, "etaStart", 0.0, 1.0, out double etaStart, out var esErr))
                {
                    reason = esErr.Reason; msg = esErr.Msg; return false;
                }
                if (!AssistantValidators.TryReadRequiredBoundedDouble(item, "etaEnd", 0.0, 1.0, out double etaEnd, out var eeErr))
                {
                    reason = eeErr.Reason; msg = eeErr.Msg; return false;
                }
                if (etaStart > etaEnd + 1e-9)
                {
                    reason = "invalid-eta-range";
                    msg = "Proposal refused: etaStart must be <= etaEnd.";
                    return false;
                }
                if (!AssistantValidators.TryGetRequiredString(item, "profileMode", out string pMode) ||
                    !string.Equals(pMode, "CatalogReplace", StringComparison.Ordinal))
                {
                    reason = "invalid-profile-mode";
                    msg = $"Proposal refused: profileMode '{pMode}' must be CatalogReplace.";
                    return false;
                }
                if (!AssistantValidators.TryGetRequiredString(item, "profileId", out string profileId) ||
                    !AssistantValidators.IsAdmittedProfileId(profileId, input.AdmittedMySectionIds))
                {
                    reason = "unadmitted-profile";
                    msg = $"Proposal refused: profileId '{profileId}' is not an admitted GEN or My section.";
                    return false;
                }
                bool holdSpanAndAr = true;
                if (item.TryGetProperty("holdSpanAndAr", out var hsEl) && hsEl.ValueKind != JsonValueKind.Null)
                {
                    if (hsEl.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    {
                        reason = "invalid-field:holdSpanAndAr";
                        msg = "Proposal refused: holdSpanAndAr must be boolean.";
                        return false;
                    }
                    holdSpanAndAr = hsEl.GetBoolean();
                }
                if (!AssistantValidators.TryReadOptionalBoundedDouble(item, "targetSpeedKn", 3.0, 50.0, out double? targetSpeedKn, out var tsErr))
                {
                    reason = tsErr.Reason; msg = tsErr.Msg; return false;
                }
                op = new GeometryEditOp(GeometryEditOpKind.TuneSectionProfile, null, etaStart, null, null, profileId.Trim(), null, null, null,
                    StationScope: scope, EtaStart: etaStart, EtaEnd: etaEnd, ProfileMode: pMode, HoldSpanAndAr: holdSpanAndAr, TargetSpeedKn: targetSpeedKn);
                return true;

            case "AdjustRailSweep":
                foreach (var p in item.EnumerateObject())
                {
                    if (p.Name is not ("op" or "rail" or "sweepDeltaDeg" or "outerCurvatureBias" or "straightenFactor" or "preserveRootTangent" or "preserveMinTipChord"))
                    {
                        reason = "extra-field:" + p.Name;
                        msg = $"Proposal refused: unknown AdjustRailSweep field '{p.Name}'.";
                        return false;
                    }
                }
                if (!AssistantValidators.TryGetRequiredString(item, "rail", out string swRail) || swRail is not ("leading" or "trailing"))
                {
                    reason = "invalid-rail";
                    msg = $"Proposal refused: AdjustRailSweep rail '{swRail}' must be 'leading' or 'trailing'.";
                    return false;
                }
                if (!AssistantValidators.TryReadRequiredBoundedDouble(item, "sweepDeltaDeg", -25.0, 25.0, out double sweepDelta, out var swErr))
                {
                    reason = swErr.Reason; msg = swErr.Msg; return false;
                }
                if (!AssistantValidators.TryReadOptionalBoundedDouble(item, "outerCurvatureBias", -0.5, 0.5, out double? outerBias, out var obErr))
                {
                    reason = obErr.Reason; msg = obErr.Msg; return false;
                }
                if (!AssistantValidators.TryReadOptionalBoundedDouble(item, "straightenFactor", 0.0, 1.0, out double? straighten, out var stErr))
                {
                    reason = stErr.Reason; msg = stErr.Msg; return false;
                }
                bool preserveRoot = true;
                if (item.TryGetProperty("preserveRootTangent", out var prEl) && prEl.ValueKind != JsonValueKind.Null)
                {
                    if (prEl.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    {
                        reason = "invalid-field:preserveRootTangent";
                        msg = "Proposal refused: preserveRootTangent must be boolean.";
                        return false;
                    }
                    preserveRoot = prEl.GetBoolean();
                }
                bool preserveMinTip = true;
                if (item.TryGetProperty("preserveMinTipChord", out var pmEl) && pmEl.ValueKind != JsonValueKind.Null)
                {
                    if (pmEl.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    {
                        reason = "invalid-field:preserveMinTipChord";
                        msg = "Proposal refused: preserveMinTipChord must be boolean.";
                        return false;
                    }
                    preserveMinTip = pmEl.GetBoolean();
                }
                op = new GeometryEditOp(GeometryEditOpKind.AdjustRailSweep, null, null, null, "deg", null, null, null, null,
                    Rail: swRail, SweepDeltaDeg: sweepDelta, OuterCurvatureBias: outerBias, StraightenFactor: straighten,
                    PreserveRootTangent: preserveRoot, PreserveMinTipChord: preserveMinTip);
                return true;

            default:
                reason = "unknown-edit-op:" + opName;
                msg = $"Proposal refused: unsupported geometry-edit operation '{opName}'.";
                return false;
        }
    }

    private static AssistantResponseValidation Refused(string reason, string message, string? fallbackText) =>
        new(AssistantVerdict.Refused, ProposalDisposition.Refused, reason, message, fallbackText ?? message, [], TriggersRun: false);

    private static AssistantResponseValidation Withheld(string reason, string message, string? fallbackText) =>
        new(AssistantVerdict.Withheld, ProposalDisposition.Withheld, reason, message, fallbackText ?? message, [], TriggersRun: false);
}

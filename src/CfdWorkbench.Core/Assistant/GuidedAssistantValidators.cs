using System.Text.Json;

namespace CfdWorkbench.Core.Assistant;

/// <summary>
/// The guided assistant's validators (pure, no I/O): the grounded Q&amp;A reply (<see cref="AssistantProposalKind.ContextualQa"/>,
/// AI-03 numerals from context, LAB-01 claims, resolved citations).
/// </summary>
public static class GuidedAssistantValidators
{
    public static AssistantResponseValidation ValidateContextualQa(string rawJson, AssistantValidationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!AssistantValidators.TryParseStrictObject(rawJson, out var doc, out var parseError))
            return parseError!;
        using (doc!)
        {
            var root = doc.RootElement;
            var allowed = AssistantResponseContracts.For(AssistantProposalKind.ContextualQa).Single.RootFieldNames;
            foreach (var property in root.EnumerateObject())
            {
                if (AssistantValidators.ForbiddenGeometryOrPhysicsFields.Contains(property.Name))
                    return AssistantValidators.Refused("forbidden-field:" + property.Name,
                        $"Proposal refused: field '{property.Name}' is not allowed in an answer.", input.FallbackText);
                if (!allowed.Contains(property.Name))
                    return AssistantValidators.Refused("extra-field:" + property.Name,
                        $"Proposal refused: unknown field '{property.Name}' in contextual-qa.", input.FallbackText);
            }
            if (!AssistantValidators.TryGetRequiredString(root, "kind", out string kind) || kind != "contextual-qa")
                return AssistantValidators.Refused("invalid-kind", "Proposal refused: kind must be 'contextual-qa'.", input.FallbackText);
            if (!AssistantValidators.TryGetRequiredString(root, "text", out string text))
                return AssistantValidators.Withheld("empty-text", "Response withheld: the answer is empty.", input.FallbackText);
            text = AssistantValidators.WithoutListMarks(text); // what is checked, here and by the caller, is what is shown
            if (!AssistantValidators.TryResolveCitations(root, input, out var citations, out var citedLines, out string citationError))
                return AssistantValidators.Withheld("unresolved-citation", citationError, input.FallbackText);
            if (AssistantValidators.CheckExplanationTextSafety(text, input, citedLines) is { } unsafeText)
                return unsafeText;
            if (!TryReadDisclosures(root, input, out var disclosures, out var disclosureError))
                return disclosureError!;

            return new AssistantResponseValidation(
                Verdict: SolverSetup.AssistantVerdict.Shown,
                Disposition: ProposalDisposition.Pending,
                Reason: "ok",
                Message: "Answer checked against the shared context.",
                DisplayText: text,
                Citations: citations,
                ContextualQa: new ContextualQaProposal(text, citations, disclosures, input.CurrentAcceptedId));
        }
    }

    private static readonly Dictionary<string, string[]> GuidedOpFields = new(StringComparer.Ordinal)
    {
        ["SetTipCornerRadius"] = ["op", "rail", "radiusMm"],
        ["SetTipCornerShape"] = ["op", "shape"],
        ["SetTipCap"] = ["op", "tipMode", "capRatio"],
        ["SetDrivingDimension"] = ["op", "dimension", "targetValue", "unit", "holdPolicy"],
        ["TuneSectionProfile"] = ["op", "profileId", "etaStart", "etaEnd", "holdSpanAndAr"],
        ["AdjustRailSweep"] = ["op", "rail", "sweepDeltaDeg", "straightenFactor"],
        ["SetChordDimension"] = ["op", "chord", "targetMm"],
    };

    /// <summary>
    /// Parses the guided edit ops (the 4.3 corner verbs, the tip cap, driving dimensions, a catalog section over a range, rail sweep).
    /// Called for any op name the base parser does not know. The 4.2 tip verbs are refused with
    /// <see cref="GuidedRefusalCodes.LegacyTipOp"/>. Every bound is a refusal, never a clamp; span and area are normalized to metres
    /// and square metres here so the compiler reads one unit.
    /// </summary>
    internal static bool TryParseGuidedOp(string opName, JsonElement item, AssistantValidationInput input,
        out GeometryEditOp? op, out string reason, out string message)
    {
        op = null;
        reason = "";
        message = "";
        if (opName is "SetTipTangent" or "SetTipRadius")
            return Fail(GuidedRefusalCodes.LegacyTipOp,
                $"Proposal refused: {opName} is a FoilDSL 4.2 tip verb. A 4.3 tip is rounded with SetTipCornerRadius or SetTipCornerShape.",
                out reason, out message);
        if (!GuidedOpFields.TryGetValue(opName, out var fields))
            return Fail("unknown-edit-op:" + opName, $"Proposal refused: unsupported geometry-edit operation '{opName}'.", out reason, out message);
        foreach (var property in item.EnumerateObject())
            if (Array.IndexOf(fields, property.Name) < 0)
                return Fail("extra-field:" + property.Name, $"Proposal refused: unknown {opName} field '{property.Name}'.", out reason, out message);

        var none = new GeometryEditOp(GeometryEditOpKind.ChannelDelta, null, null, null, null, null, null, null, null);
        switch (opName)
        {
            case "SetTipCornerRadius":
            {
                if (!TryEnum(item, "rail", ["leading", "trailing"], out string rail, out reason, out message)) return false;
                if (!Bounded(item, "radiusMm", 0, 500, out double radius, out reason, out message)) return false;
                op = none with { Kind = GeometryEditOpKind.SetTipCornerRadius, Unit = "mm", Rail = rail, RadiusMm = radius };
                return true;
            }
            case "SetTipCornerShape":
            {
                if (!TryEnum(item, "shape", ["sharp", "radius", "round"], out string shape, out reason, out message)) return false;
                op = none with { Kind = GeometryEditOpKind.SetTipCornerShape, CornerShape = shape };
                return true;
            }
            case "SetTipCap":
            {
                if (!TryEnum(item, "tipMode", ["open", "rounded"], out string mode, out reason, out message)) return false;
                if (!OptionalBounded(item, "capRatio", 0.25, 2.0, out double? ratio, out reason, out message)) return false;
                op = none with { Kind = GeometryEditOpKind.SetTipCap, TipMode = mode, CapRatio = ratio };
                return true;
            }
            case "SetDrivingDimension":
                return TryParseDrivingDimension(item, none, out op, out reason, out message);
            case "SetChordDimension":
            {
                if (!TryEnum(item, "chord", ["root-chord", "tip-chord"], out string chord, out reason, out message)) return false;
                if (!Bounded(item, "targetMm", 5, 2000, out double targetMm, out reason, out message)) return false;
                double si = double.Parse((targetMm * 1e-3).ToString("G12", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture);
                op = none with { Kind = GeometryEditOpKind.SetChordDimension, ChordKind = chord, TargetValue = si, Unit = "m" };
                return true;
            }
            case "TuneSectionProfile":
            {
                if (!AssistantValidators.TryGetRequiredString(item, "profileId", out string profileId) ||
                    !AssistantValidators.IsAdmittedProfileId(profileId, input.AdmittedMySectionIds))
                    return Fail("unadmitted-profile", $"Proposal refused: profileId '{profileId}' is not an admitted GEN or My section.", out reason, out message);
                if (!Bounded(item, "etaStart", 0, 1, out double start, out reason, out message)) return false;
                if (!Bounded(item, "etaEnd", start, 1, out double end, out reason, out message)) return false;
                if (!OptionalBool(item, "holdSpanAndAr", out bool? hold, out reason, out message)) return false;
                op = none with { Kind = GeometryEditOpKind.TuneSectionProfile, ProfileId = profileId.Trim(), EtaStart = start, EtaEnd = end, HoldSpanAndAr = hold };
                return true;
            }
            default: // AdjustRailSweep
            {
                if (!TryEnum(item, "rail", ["leading", "trailing"], out string rail, out reason, out message)) return false;
                if (!Bounded(item, "sweepDeltaDeg", -25, 25, out double sweep, out reason, out message)) return false;
                if (!OptionalBounded(item, "straightenFactor", 0, 1, out double? straighten, out reason, out message)) return false;
                op = none with { Kind = GeometryEditOpKind.AdjustRailSweep, Unit = "deg", Rail = rail, SweepDeltaDeg = sweep, StraightenFactor = straighten };
                return true;
            }
        }
    }

    private static bool TryParseDrivingDimension(JsonElement item, GeometryEditOp none, out GeometryEditOp? op, out string reason, out string message)
    {
        op = null;
        if (!TryEnum(item, "dimension", ["AspectRatio", "Span", "Area"], out string dimensionText, out reason, out message)) return false;
        if (!TryEnum(item, "unit", ["ratio", "mm", "m", "cm2", "m2"], out string unit, out reason, out message)) return false;
        var dimension = Enum.Parse<DrivingDimension>(dimensionText);
        // The unit's bounds and its factor to SI: AR 2..30; span 0.1..5 m; area 0.005..2 m².
        (double min, double max, double toSi, string siUnit)? scale = (dimension, unit) switch
        {
            (DrivingDimension.AspectRatio, "ratio") => (2, 30, 1, "ratio"),
            (DrivingDimension.Span, "m") => (0.1, 5, 1, "m"),
            (DrivingDimension.Span, "mm") => (100, 5000, 1e-3, "m"),
            (DrivingDimension.Area, "m2") => (0.005, 2, 1, "m2"),
            (DrivingDimension.Area, "cm2") => (50, 20000, 1e-4, "m2"),
            _ => null
        };
        if (scale is not { } s)
            return Fail("invalid-unit", $"Proposal refused: unit '{unit}' is not valid for {dimensionText}.", out reason, out message);
        if (!Bounded(item, "targetValue", s.min, s.max, out double target, out reason, out message)) return false;
        ArHoldPolicy? hold = null;
        if (item.TryGetProperty("holdPolicy", out var holdElement) && holdElement.ValueKind != JsonValueKind.Null)
        {
            if (!TryEnum(item, "holdPolicy", ["HoldSpan", "HoldArea", "HoldRootChord"], out string holdText, out reason, out message)) return false;
            hold = Enum.Parse<ArHoldPolicy>(holdText);
        }
        // Round the SI value to 12 significant digits so 950 mm is exactly 0.95 m, not 0.9500000000000001.
        double si = double.Parse((target * s.toSi).ToString("G12", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture);
        op = none with { Kind = GeometryEditOpKind.SetDrivingDimension, Unit = s.siUnit, Dimension = dimension, TargetValue = si, HoldPolicy = hold };
        return true;
    }

    private static bool TryEnum(JsonElement item, string name, string[] allowed, out string value, out string reason, out string message)
    {
        reason = message = "";
        if (AssistantValidators.TryGetRequiredString(item, name, out value) && Array.IndexOf(allowed, value) >= 0) return true;
        return Fail("invalid-field:" + name, $"Proposal refused: {name} must be one of {string.Join(", ", allowed)}.", out reason, out message);
    }

    private static bool Bounded(JsonElement item, string name, double min, double max, out double value, out string reason, out string message)
    {
        bool ok = AssistantValidators.TryReadRequiredBoundedDouble(item, name, min, max, out value, out var error);
        (reason, message) = ok ? ("", "") : error;
        return ok;
    }

    private static bool OptionalBounded(JsonElement item, string name, double min, double max, out double? value, out string reason, out string message)
    {
        bool ok = AssistantValidators.TryReadOptionalBoundedDouble(item, name, min, max, out value, out var error);
        (reason, message) = ok ? ("", "") : error;
        return ok;
    }

    private static bool OptionalBool(JsonElement item, string name, out bool? value, out string reason, out string message)
    {
        value = null;
        reason = message = "";
        if (!item.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null) return true;
        if (element.ValueKind is JsonValueKind.True or JsonValueKind.False) { value = element.GetBoolean(); return true; }
        return Fail("invalid-field:" + name, $"Proposal refused: {name} must be true or false.", out reason, out message);
    }

    private static bool Fail(string code, string text, out string reason, out string message)
    {
        reason = code;
        message = text;
        return false;
    }

    private static bool TryReadDisclosures(JsonElement root, AssistantValidationInput input, out List<string> disclosures,
        out AssistantResponseValidation? error)
    {
        disclosures = [];
        error = null;
        if (!root.TryGetProperty("disclosures", out var element) || element.ValueKind == JsonValueKind.Null) return true;
        if (element.ValueKind != JsonValueKind.Array)
        {
            error = AssistantValidators.Refused("invalid-field:disclosures", "Proposal refused: disclosures must be a list of text.", input.FallbackText);
            return false;
        }
        foreach (var item in element.EnumerateArray())
        {
            string? value = item.ValueKind == JsonValueKind.String ? item.GetString()?.Trim() : null;
            if (string.IsNullOrEmpty(value))
            {
                error = AssistantValidators.Refused("invalid-field:disclosures", "Proposal refused: each disclosure must be non-empty text.", input.FallbackText);
                return false;
            }
            var lint = Lab01CopyLint.CheckText(value);
            if (!lint.Passed)
            {
                error = AssistantValidators.Withheld("lab01-forbidden-claim",
                    $"Response withheld: the disclosure claims '{lint.Violations[0].Snippet}'.", input.FallbackText);
                return false;
            }
            disclosures.Add(value);
        }
        return true;
    }
}

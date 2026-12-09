using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// W4 item 2 (Ruling 311 Q2) and the guided op parser: a reply carrying the 4.2 tip verbs is refused at validation with
/// <c>AI-OP-LEGACY-TIP</c>; the 4.3 corner verbs and the driving-dimension, profile and sweep ops parse into typed fields. Expected
/// values are literals written here (H2).
/// </summary>
internal static class GuidedParserTests
{
    internal static void Run()
    {
        Check("GuidedParser_LegacyTipVerbs_RefusedAtValidation_TypedCode", LegacyRefused);
        Check("GuidedParser_CornerCapDimensionProfileSweep_ParseToTypedFields", NewOpsParse);
        Check("GuidedParser_OutOfRange_ExtraField_UnadmittedProfile_Refused_NeverClamped", Refusals);
    }

    private static AssistantValidationInput Input() => new(AssistantArea.Cad, AssistantProposalKind.GeometryEdit, CurrentAcceptedId: "rev-1",
        AdmittedMySectionIds: new HashSet<string>(StringComparer.Ordinal) { "my-thick-root" });

    private static AssistantResponseValidation Validate(string edits) => AssistantValidators.ValidateResponse(
        "{\"kind\":\"geometry-edit\",\"baseAcceptedId\":\"rev-1\",\"edits\":[" + edits +
        "],\"provenance\":[{\"fieldName\":\"edits[0]\",\"tag\":\"Stated\",\"valueDisplay\":\"x\",\"reason\":\"asked\"}]}", Input());

    private static void LegacyRefused()
    {
        var tangent = Validate("""{"op":"SetTipTangent","rail":"leading","tangentKind":"Vertical"}""");
        Equal(AssistantVerdict.Refused, tangent.Verdict);
        Equal("AI-OP-LEGACY-TIP", tangent.Reason);
        Equal(null, tangent.GeometryEdit);
        var radius = Validate("""{"op":"SetTipCornerRadius","rail":"leading","radiusMm":24},{"op":"SetTipRadius","rail":"trailing","radiusMm":10}""");
        Equal(AssistantVerdict.Refused, radius.Verdict);
        Equal("AI-OP-LEGACY-TIP", radius.Reason);
        Equal(true, radius.Message.Contains("SetTipCornerRadius", StringComparison.Ordinal));
    }

    private static void NewOpsParse()
    {
        var shown = Validate(string.Join(",",
            """{"op":"SetTipCornerRadius","rail":"leading","radiusMm":24}""",
            """{"op":"SetTipCornerShape","shape":"round"}""",
            """{"op":"SetTipCap","tipMode":"rounded","capRatio":1.0}""",
            """{"op":"SetDrivingDimension","dimension":"AspectRatio","targetValue":10,"unit":"ratio","holdPolicy":"HoldSpan"}""",
            """{"op":"SetDrivingDimension","dimension":"Span","targetValue":950,"unit":"mm"}""",
            """{"op":"SetDrivingDimension","dimension":"Area","targetValue":850,"unit":"cm2","holdPolicy":"HoldRootChord"}""",
            """{"op":"TuneSectionProfile","profileId":"my-thick-root","etaStart":0,"etaEnd":0.7,"holdSpanAndAr":true}""",
            """{"op":"AdjustRailSweep","rail":"trailing","sweepDeltaDeg":8.5,"straightenFactor":0.72}"""));
        Equal(AssistantVerdict.Shown, shown.Verdict);
        var ops = shown.GeometryEdit!.Operations;
        Equal(8, ops.Count);
        Equal(new GeometryEditOp(GeometryEditOpKind.SetTipCornerRadius, null, null, null, "mm", null, null, null, null, Rail: "leading", RadiusMm: 24), ops[0]);
        Equal(new GeometryEditOp(GeometryEditOpKind.SetTipCornerShape, null, null, null, null, null, null, null, null, CornerShape: "round"), ops[1]);
        Equal(new GeometryEditOp(GeometryEditOpKind.SetTipCap, null, null, null, null, null, null, null, null, TipMode: "rounded", CapRatio: 1.0), ops[2]);
        Equal(new GeometryEditOp(GeometryEditOpKind.SetDrivingDimension, null, null, null, "ratio", null, null, null, null,
            Dimension: DrivingDimension.AspectRatio, TargetValue: 10, HoldPolicy: ArHoldPolicy.HoldSpan), ops[3]);
        // Span and area are normalized to SI at the boundary: 950 mm is 0.95 m, 850 cm2 is 0.085 m2.
        Equal(new GeometryEditOp(GeometryEditOpKind.SetDrivingDimension, null, null, null, "m", null, null, null, null,
            Dimension: DrivingDimension.Span, TargetValue: 0.95), ops[4]);
        Equal(new GeometryEditOp(GeometryEditOpKind.SetDrivingDimension, null, null, null, "m2", null, null, null, null,
            Dimension: DrivingDimension.Area, TargetValue: 0.085, HoldPolicy: ArHoldPolicy.HoldRootChord), ops[5]);
        Equal(new GeometryEditOp(GeometryEditOpKind.TuneSectionProfile, null, null, null, null, "my-thick-root", null, null, null,
            EtaStart: 0, EtaEnd: 0.7, HoldSpanAndAr: true), ops[6]);
        Equal(new GeometryEditOp(GeometryEditOpKind.AdjustRailSweep, null, null, null, "deg", null, null, null, null,
            Rail: "trailing", SweepDeltaDeg: 8.5, StraightenFactor: 0.72), ops[7]);
    }

    private static void Refusals()
    {
        (string Edit, string Reason)[] table =
        [
            ("""{"op":"SetTipCornerRadius","rail":"leading","radiusMm":600}""", "out-of-range:radiusMm"),
            ("""{"op":"SetTipCornerRadius","rail":"leading","radiusMm":-1}""", "out-of-range:radiusMm"),
            ("""{"op":"SetTipCornerRadius","rail":"root","radiusMm":5}""", "invalid-field:rail"),
            ("""{"op":"SetTipCornerShape","shape":"oval"}""", "invalid-field:shape"),
            ("""{"op":"SetTipCap","tipMode":"rounded","capRatio":3}""", "out-of-range:capRatio"),
            ("""{"op":"SetDrivingDimension","dimension":"AspectRatio","targetValue":10,"unit":"mm"}""", "invalid-unit"),
            ("""{"op":"SetDrivingDimension","dimension":"AspectRatio","targetValue":45,"unit":"ratio"}""", "out-of-range:targetValue"),
            ("""{"op":"SetDrivingDimension","dimension":"Span","targetValue":950,"unit":"mm","holdPolicy":"HoldEverything"}""", "invalid-field:holdPolicy"),
            ("""{"op":"TuneSectionProfile","profileId":"unknown-x","etaStart":0,"etaEnd":0.7}""", "unadmitted-profile"),
            ("""{"op":"TuneSectionProfile","profileId":"my-thick-root","etaStart":0.8,"etaEnd":0.2}""", "out-of-range:etaEnd"),
            ("""{"op":"AdjustRailSweep","rail":"leading","sweepDeltaDeg":40}""", "out-of-range:sweepDeltaDeg"),
            ("""{"op":"AdjustRailSweep","rail":"leading","sweepDeltaDeg":4,"outerCurvatureBias":0.2}""", "extra-field:outerCurvatureBias"),
            ("""{"op":"SetTipCornerRadius","rail":"leading","radiusMm":5,"points":[1]}""", "extra-field:points"),
        ];
        foreach (var (edit, reason) in table)
        {
            var verdict = Validate(edit);
            if (verdict.Verdict != AssistantVerdict.Refused || verdict.Reason != reason)
                throw new InvalidOperationException($"{edit}: expected Refused {reason}; actual {verdict.Verdict} {verdict.Reason}");
        }
    }
}

using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// W4 step 0 (track D): the guided contracts E and F build on. Expected values are committed literals (H2): the receipt-kind table of
/// Ruling 311 Q8, and grounded / ungrounded Q&amp;A replies written by hand.
/// </summary>
internal static class GuidedContractTests
{
    internal static void Run()
    {
        Check("Guided_ReceiptKind_MajorVersionDecides_V3UnlocksGuided_V2KeepsProposals", ReceiptKinds);
        Check("Guided_ContractUnion_HasCornerVerbs_NoLegacyTipVerbs_TooltipDefaultOn", Union);
        Check("Guided_ContextualQa_GroundedShown_UngroundedNumeralWithheld_ForbiddenFieldRefused", ContextualQa);
    }

    private static void ReceiptKinds()
    {
        (string? Version, AssistantReceiptKind Kind)[] table =
        [
            ("2.0", AssistantReceiptKind.V2), ("2.1", AssistantReceiptKind.V2), (" 2.0 ", AssistantReceiptKind.V2),
            ("3.0", AssistantReceiptKind.V3), ("3.2", AssistantReceiptKind.V3),
            (null, AssistantReceiptKind.Unknown), ("", AssistantReceiptKind.Unknown), ("1.0", AssistantReceiptKind.Unknown),
            ("4.0", AssistantReceiptKind.Unknown), ("3", AssistantReceiptKind.Unknown), ("v3.0", AssistantReceiptKind.Unknown),
            ("30.0", AssistantReceiptKind.Unknown), ("3.x", AssistantReceiptKind.Unknown)
        ];
        foreach (var (version, kind) in table)
        {
            var actual = AssistantEvalThresholds.KindOf(version);
            if (actual != kind) throw new InvalidOperationException($"KindOf('{version}') expected {kind}; actual {actual}");
        }
        Equal("2.0", AssistantEvalThresholds.V2);
        Equal("3.0", AssistantEvalThresholds.V3);
        Equal(AssistantReceiptKind.V3, AssistantEvalThresholds.KindOf(AssistantEvalThresholds.V3));
        Equal(true, AssistantEvalThresholds.Unlocks(AssistantReceiptKind.V2, AssistantFeatureSet.Proposals));
        Equal(false, AssistantEvalThresholds.Unlocks(AssistantReceiptKind.V2, AssistantFeatureSet.Guided));
        Equal(true, AssistantEvalThresholds.Unlocks(AssistantReceiptKind.V3, AssistantFeatureSet.Proposals));
        Equal(true, AssistantEvalThresholds.Unlocks(AssistantReceiptKind.V3, AssistantFeatureSet.Guided));
        Equal(false, AssistantEvalThresholds.Unlocks(AssistantReceiptKind.Unknown, AssistantFeatureSet.Proposals));
        Equal(false, AssistantEvalThresholds.Unlocks(AssistantReceiptKind.Unknown, AssistantFeatureSet.Guided));
    }

    private static void Union()
    {
        string names = string.Join(",", Enum.GetNames<GeometryEditOpKind>());
        Equal("ChannelDelta,AddStation,RemoveStation,AssignProfile,LockChange,SetTipCornerRadius,SetTipCornerShape,SetTipCap," +
              "SetDrivingDimension,TuneSectionProfile,AdjustRailSweep,SetChordDimension", names);
        string schema = AssistantResponseContracts.For(AssistantProposalKind.GeometryEdit).RenderPromptText();
        // The 4.2 tip verbs appear once each, in the rule that refuses them, and never as an op.
        Equal(1, System.Text.RegularExpressions.Regex.Matches(schema, "SetTipTangent").Count);
        Equal(1, System.Text.RegularExpressions.Regex.Matches(schema, "SetTipRadius").Count);
        Equal(true, schema.Contains("SetTipCornerRadius", StringComparison.Ordinal));
        Equal(true, schema.Contains("SetChordDimension", StringComparison.Ordinal));
        Equal(true, AssistantSettings.CreateDefault().ShowContextualTooltips);
        Equal(false, (AssistantSettings.CreateDefault() with { ShowContextualTooltips = false }).ShowContextualTooltips);
    }

    private static AssistantValidationInput QaInput() => new(AssistantArea.Cad, AssistantProposalKind.ContextualQa,
        CurrentAcceptedId: "rev-7",
        KnownKnowledgeIds: new HashSet<string>(StringComparer.Ordinal) { "kb:tip-chord-minimum" },
        SharedContextText: "Tip flat edge 26.0 mm; minimum tip chord 5.0 mm; aspect ratio 9.25.");

    private static void ContextualQa()
    {
        var shown = AssistantValidators.ValidateResponse(
            """{"kind":"contextual-qa","text":"The tip flat edge is 26.0 mm, above the 5.0 mm minimum.","citations":["kb:tip-chord-minimum"],"disclosures":["Planform estimate, not a flow solution."]}""",
            QaInput());
        Equal(AssistantVerdict.Shown, shown.Verdict);
        Equal("The tip flat edge is 26.0 mm, above the 5.0 mm minimum.", shown.ContextualQa!.Text);
        Equal("kb:tip-chord-minimum", string.Join(",", shown.ContextualQa.Citations));
        Equal("Planform estimate, not a flow solution.", string.Join(",", shown.ContextualQa.Disclosures));
        Equal("rev-7", shown.ContextualQa.BaseAcceptedId);

        // 31.5 is nowhere in the shared context: AI-03 withholds the answer.
        var ungrounded = AssistantValidators.ValidateResponse(
            """{"kind":"contextual-qa","text":"The tip flat edge is 31.5 mm.","citations":["kb:tip-chord-minimum"]}""", QaInput());
        Equal(AssistantVerdict.Withheld, ungrounded.Verdict);
        Equal(null, ungrounded.ContextualQa);

        var forbidden = AssistantValidators.ValidateResponse(
            """{"kind":"contextual-qa","text":"Fine.","citations":["kb:tip-chord-minimum"],"coordinates":[[0,0]]}""", QaInput());
        Equal(AssistantVerdict.Refused, forbidden.Verdict);
        Equal("forbidden-field:coordinates", forbidden.Reason);

        var unknownCitation = AssistantValidators.ValidateResponse(
            """{"kind":"contextual-qa","text":"Fine.","citations":["kb:not-a-doc"]}""", QaInput());
        Equal(AssistantVerdict.Withheld, unknownCitation.Verdict);

        var claim = AssistantValidators.ValidateResponse(
            """{"kind":"contextual-qa","text":"Fine.","citations":["kb:tip-chord-minimum"],"disclosures":["This tip is cavitation-free."]}""", QaInput());
        Equal(AssistantVerdict.Withheld, claim.Verdict);
    }
}

using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// W4 item 6 (FR-003, Ruling 311 Q9): every root field of every response contract lands in a typed member of the validated
/// proposal (its consumer) or has a typed refusal; a planted field that nothing reads fails the inventory; <c>tier: cfd</c> is
/// refused with a code that names W6.
/// </summary>
internal static class GuidedInventoryTests
{
    internal static void Run()
    {
        Check("GuidedInventory_EveryResponseFieldHasConsumerOrRefusal_PlantedUnreadFieldFails", Inventory);
        Check("GuidedInventory_TierCfd_RefusedWithCodeNamingW6", TierCfd);
        Check("GuidedInventory_TierCfd_GuidedSectionCheckOnePointAccepted_OtherCfdRefused", TierCfdGuidedSectionCheck);
    }

    /// <summary>A one-point cfd sweep: the guided loop's 2D-section CFD check at 7 m/s and 3 degrees (the receipt case).</summary>
    internal const string OnePointCfdSweep =
        """{"kind":"experiment-config","mode":"sweep","speeds":[7],"speedUnit":"m/s","anglesDeg":[3],"waterTemperatureC":15,"isSaltWater":true,"tier":"cfd","provenance":[{"fieldName":"speeds","tag":"Stated","valueDisplay":"7 m/s","reason":"User prompt"}]}""";

    // Ruling 311 Q9, lifted for FR-038's CFD step only (W6 round 3, track R2): tier: cfd is accepted when the input marks the guided
    // 2D-section check and the sweep is one speed by one angle; every other cfd reply keeps AI-TIER-CFD-W6.
    private static void TierCfdGuidedSectionCheck()
    {
        var plain = new AssistantValidationInput(AssistantArea.Experiment, AssistantProposalKind.ExperimentConfig);
        var check = plain with { GuidedSectionCfdCheck = true };

        var accepted = AssistantValidators.ValidateResponse(OnePointCfdSweep, check);
        Equal(AssistantVerdict.Shown, accepted.Verdict);
        Equal("cfd", accepted.ExperimentConfig?.Tier);
        Equal(1, accepted.ExperimentConfig?.Speeds?.Count ?? -1);
        Equal(1, accepted.ExperimentConfig?.AnglesDeg?.Count ?? -1);
        Equal(false, accepted.TriggersRun);   // the sidebar's button runs the case; a reply never starts a run

        var outsideTheStep = AssistantValidators.ValidateResponse(OnePointCfdSweep, plain);
        Equal(AssistantVerdict.Refused, outsideTheStep.Verdict);
        Equal(GuidedRefusalCodes.CfdTierUntilW6, outsideTheStep.Reason);

        string example = AssistantResponseContracts.For(AssistantProposalKind.ExperimentConfig).Variants.Single(v => v.Label == "sweep").Example;
        var grid = AssistantValidators.ValidateResponse(example.Replace("\"tier\":\"vlm-strip\"", "\"tier\":\"cfd\"", StringComparison.Ordinal), check);
        Equal(AssistantVerdict.Refused, grid.Verdict);
        Equal(GuidedRefusalCodes.CfdTierUntilW6, grid.Reason);
        Equal(null, grid.ExperimentConfig);
    }

    private static void Inventory()
    {
        var map = AssistantContractInventory.Map(AssistantResponseContracts.All);
        Equal("", string.Join(", ", AssistantContractInventory.Unread(AssistantResponseContracts.All)));
        Equal(88, map.Count); // observed at f589d0b5: 13 variants over 11 kinds; a dropped or added root field moves it
        Equal("ExperimentConfig/sweep.tier=cfd:AI-TIER-CFD-W6",
            string.Join(", ", map.Where(d => d.RefusalCode is not null).Select(d => d.Path + ":" + d.RefusalCode)));
        Equal("CaseDiffProposal.Changes", map.Single(d => d.Path == "CaseDiff/case-diff.changes").Consumer);
        Equal("ExperimentConfigProposal.Objectives", map.Single(d => d.Path == "ExperimentConfig/optimize.objectives").Consumer);

        // A planted field that no member reads is unread.
        var geometry = AssistantResponseContracts.For(AssistantProposalKind.GeometryEdit);
        var variant = geometry.Variants[0];
        var planted = geometry with
        {
            Variants = [variant with { Fields = variant.Fields.Append(new ContractField("plantedField", variant.Fields[0].Type, false, "x")).ToList() }]
        };
        var contracts = AssistantResponseContracts.All.Where(c => c.Kind != AssistantProposalKind.GeometryEdit).Append(planted).ToList();
        Equal("GeometryEdit/geometry-edit.plantedField", string.Join(", ", AssistantContractInventory.Unread(contracts)));
    }

    private static void TierCfd()
    {
        string example = AssistantResponseContracts.For(AssistantProposalKind.ExperimentConfig).Variants.Single(v => v.Label == "sweep").Example;
        Equal(true, example.Contains("\"tier\":\"vlm-strip\"", StringComparison.Ordinal));
        var input = new AssistantValidationInput(AssistantArea.Experiment, AssistantProposalKind.ExperimentConfig);
        Equal(AssistantVerdict.Shown, AssistantValidators.ValidateResponse(example, input).Verdict);
        var cfd = AssistantValidators.ValidateResponse(example.Replace("\"tier\":\"vlm-strip\"", "\"tier\":\"cfd\"", StringComparison.Ordinal), input);
        Equal(AssistantVerdict.Refused, cfd.Verdict);
        Equal("AI-TIER-CFD-W6", cfd.Reason);
        Equal(true, cfd.Message.Contains("W6", StringComparison.Ordinal));
        Equal(null, cfd.ExperimentConfig);
    }
}

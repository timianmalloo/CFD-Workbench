namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Which part of a suite runs a check. The long checks are dealt first, the longest first, each to the part with the least work. Every other
/// check then goes to the part with the least work as it registers. A suite without named checks is dealt in turn, 1, 2, 3, 1, 2, 3.
/// Each part is its own process and comes to the same answer, because all of them see the same names in the same order.
/// </summary>
internal sealed class PartDeal
{
    /// <summary>What a check counts that is not named: about the mean of those on the slow hosted runner.</summary>
    private const int Other = 3;

    private readonly int[] work;
    private readonly Dictionary<string, int> dealt = [];

    internal PartDeal(string suite, int count)
    {
        work = new int[count];
        foreach (var (name, seconds) in suite == "--studio-desktop" ? StudioDesktop : []) dealt[name] = Next(seconds);
    }

    /// <summary>The part of this check, counted from 1. Ask once for each registered check.</summary>
    internal int Of(string name) => (dealt.TryGetValue(name, out int part) ? part : Next(Other)) + 1;

    private int Next(int seconds)
    {
        int part = Array.IndexOf(work, work.Min());
        work[part] += seconds;
        return part;
    }

    /// <summary>Seconds on the hosted x64 runner (runs 53208621255 and 53258409982), for each check of 10 s and more. A wrong or missing entry makes a part longer and nothing else.</summary>
    private static readonly (string Name, int Seconds)[] StudioDesktop =
    [
        ("StudioDesktop_OpenWingCreateWingBrief_RoutesToAiDecompNotCadEdit_AndCadEditSupportsSectionAndMoustacheDihedral", 78),
        ("StudioDesktop_FreeTextWorkflowIsAiFirst_InitialFoilNeverSilentlySeedsPreset_OfflineOffersExplicitSlashChip_AndSlashCommandsStayZeroNetwork", 63),
        ("StudioVerdict_EachSurfaceAnswersTheQuestionOnTheScreen_1", 55),
        ("StudioVerdict_CardAndVerdictShowOneDepth", 54),
        ("WingEllipse_ARunPromotesNothingBesideTheWingOfTheWords", 53),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_18", 52),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_19", 52),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_20", 52),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_13", 50),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_14", 50),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_15", 50),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_16", 50),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_17", 50),
        ("StudioDesktop_WingCouncil_DefaultEndToEndBriefLoop_SessionAutoApprove_LiveConsole_AndSkipSlowSeat", 46),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_12", 46),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_1", 44),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_10", 44),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_11", 44),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_2", 44),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_3", 44),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_7", 44),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_8", 44),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_9", 44),
        ("StudioVerdict_EachSurfaceAnswersTheQuestionOnTheScreen_2", 43),
        ("StudioVerdict_EachSurfaceAnswersTheQuestionOnTheScreen_3", 43),
        ("StudioVerdict_FlaggedStandsBesideTheChecked", 42),
        ("WingWords_Both", 42),
        ("StudioDesktop_PostSeedRefinementGrilling_ReturnAutoRun_DraftPreservation_AndViewSiblings", 41),
        ("StudioVerdict_Cells_SolvedPoint", 41),
        ("WingWords_RoundedTipsAndAStraightTrailingEdge", 41),
        ("WingWords_TheEllipse", 41),
        ("WingGull_TheCardAndTheStiffnessSayWhatTheCurveDoes", 40),
        ("StudioWing_DominatedPreview_RevisionScopedUndo", 39),
        ("WingRecipe_ASpeedTooLowIsNamedAndTheWingIsOffered", 39),
        ("StudioDesktop_PlainEnglishWaveFreerideBrief_ExtractsFoilReqAndSeedsNonRaceUnder950Mm", 38),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_4", 38),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_5", 38),
        ("StudioVerdict_Cells_NoConsumerKeepsAnOlderValue_6", 38),
        ("StudioWing_ACouncilWithoutTheShapeOfTheWords_SaysSoFirstAndPromotesNothing", 38),
        ("WingGull_AFirstThatIsNoGullIsNotPromotedForWhoAsksForOne", 37),
        ("WingGull_AWingThatRisesToItsTipIsNone", 37),
        ("WingRecipe_ASpeedTooLowInAListIsNamedAndTheWingIsOffered", 37),
        ("WingWords_TheGull", 37),
        ("StudioVerdict_Cells_EveryFieldAndConsumerHasItsPlace_AndARunWithoutAMassComesBack", 35),
        ("StudioVerdict_TheAssistantIsAskedAndAnswersForOneQuestion", 35),
        ("WingRecipe_TheMauiPromptGetsAWing", 35),
        ("StudioVerdict_Cells_AFailedPressureScreenEnds", 34),
        ("StudioVerdict_EachSurfaceAnswersTheQuestionOnTheScreen_4", 34),
        ("StudioDesktop_WingCouncil_ZeroPreConsent_EscAndHeadingEnter_FourStageStreamingAndConvergenceCard", 33),
        ("StudioDesktop_WingCouncil_StoredWordsAreTheLiveWords_AfterEachAct", 32),
        ("StudioVerdict_EverySurfaceHoldsOnePoint", 32),
        ("StudioVerdict_TwoSpeedsAreNotCompared", 32),
        ("WingEllipse_ItsButtonNamesTheTipStrips", 32),
        ("StudioSolve_SquaredTip_TheConfirmNamesIt_AndOnlyThatStartsTheSolve", 28),
        ("StudioDesktop_ByokConsentGate_CadEditAndOptInVerdictNarrative_ZeroPreConsentBytes_DriftAndDecline", 27),
        ("StudioWing_ProductionReceipts_ConfidenceBreaksATie", 27),
        ("WingBrief_NothingStatedChangesInSilence", 25),
        ("WingRecipe_TheStructuredBriefHoldsItsRanges", 25),
        ("StudioWing_CardPick_IsTheEnginesWing", 24),
        ("WingEllipse_AnAddedSpeedIsNotCalledStated", 24),
        ("WingRecipe_AWingOutsideAConstraintIsNotPromoted", 24),
        ("StudioDesktop_WingCouncil_RestoredSessionKeepsTheWordsWhole", 23),
        ("StudioWing_ProductionReceipts_ProjectTheMeasuredValues", 23),
        ("WingRecipe_EachOutlineHoldsTheStatedArea", 23),
        ("StudioWing_NoCavitationValueAtAFlownSpeed_IsRuledOutAndNotOffered", 22),
        ("WingRecipe_AStoredSearchSelectsNothing", 21),
        ("StudioDesktop_ThreePartVerdict_SideBySideDelta_Ruling329D1_ClickableAction_AndCopyHygiene", 20),
        ("StudioDesktop_WingCouncil_RealEngineSchemaProjection_5ParamCtorReflection_AndHighContrastCards", 19),
        ("StudioWing_PickAndNoRunnerUp_ShowsOnePromote", 19),
        ("StudioDesktop_ContinuousMultiLineTerminalPrompt_VisualTreeKeybindingsBatchHistoryAndInlineReplies", 18),
        ("StudioDesktop_LiveProgressReporting_PendingConsentRunNudge_InFlightLlmPhaseModelTimerAndCancel", 18),
        ("StudioSweep_FR170_ReopenedStudy_PointChipsByRunId_EachSelectsItsOwnRun_MissingMiddleBundleIsANamedGap", 18),
        ("StudioDesktop_ExplainCommand_SlashAutocomplete_AiFirstContextualQaWithOfflineFallback_AndZeroMutation", 16),
        ("StudioGrill_FR131_StiffnessTension_UnansweredKeepsP1Unmet_AnsweredFlagsOrResolvesP1_AndReviseReopens", 16),
        ("StudioVerdict_BeforeItStands_NothingIsLostAndNothingIsInvented", 16),
        ("StudioDesktop_WingSlashWorkflow_PaletteInlineDocked_BriefStrategizeGoalSeekPromoteAndSingleStepUndo", 15),
        ("StudioVerdict_ANewBriefReplacesTheEstimate", 15),
        ("StudioVerdict_AStoppedRunIsNotShownAsWhole", 15),
        ("StudioWing_CandidateWithoutConfidence_RanksLast_LoadsPromotesAndSaves", 15),
        ("StudioWing_LoadClosestCandidate_ShowsIt_AddsNoRevision", 15),
        ("SbStudio_FR181_ActiveChartLeadsPlottedTable_SecondaryStaysInParity", 14),
        ("StudioDesktop_WingCouncil_DegradedQuorum_LeanSkip_AllVetoed_CancelUnder2s_AndDataETamperRefusal", 14),
        ("StudioVerdict_ANewerEditCancelsTheOlderRun", 14),
        ("StudioWing_CoordinatorLostAtTheEnd_NamesNoPick", 14),
        ("WingBrief_RefusedBriefChangesNothing_free_text", 14),
        ("BriefStyles_AQuotation_ReachesNoSeat", 13),
        ("StudioSimSetup_FR161_RevisedSpeed_VisibleEarlierSetupBand_GeometryUnchanged_FreshRunClears", 13),
        ("StudioWing_QuorumLostInReview_OffersNothingAndPromotesNothing", 13),
        ("StudioDesktop_WingPromote_TamperAndCertificationRefusal_LeavesSessionUnchanged", 12),
        ("StudioVerdict_OneUnitThatOfTheSetting", 12),
        ("WingBrief_OldProjectTakesTheLastWords", 12),
        ("WingBrief_OldProjectTakesTheLastWords_command", 12),
        ("StudioSetup_LiveGpuHandOff_ReopenedSession_KeepsTheBriefsDepth", 11),
        ("StudioVerdict_TheFlowPreviewFollowsIt", 11),
        ("WingBrief_NewWordsReplaceTheCompiledBrief_free_text", 11),
        ("BriefStyles_TheStudioShowsWhatIsScored", 10),
        ("StudioDesktop_SlashCommandAst_EveryViewAndDomainFieldPerturbsAuthoritativeStudioState", 10),
        ("StudioSimSetup_FR132_ReviseAnswer_ReopensSlotAndDerivesDownstreamGatesOutOfDate", 10),
        ("StudioSolve_NextSetup_StartsWithoutTheLastOnesProof", 10),
        ("StudioSolve_Sampling_FailureKeepsForcesAndClearsPriorStreamlines", 10),
        ("StudioSolve_Solving_FollowedLive_BesideOtherWork", 10),
        ("StudioWing_Water_SetupExact", 10),
        ("WingBrief_NewWordsReplaceTheCompiledBrief_other_goal", 10),
        ("WingBrief_NewWordsReplaceTheCompiledBrief_question", 10),
        ("WingBrief_NewWordsWithdrawAnOpenConsent", 10),
    ];
}

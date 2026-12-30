---
id: design-council-native-design
title: "Designing with the full FoilDSL grammar"
type: design
status: proposed
owner: "@timianmalloo"
tags: [council, evidence, design, foildsl]
links:
  - { to: spec-council-native-design, rel: implements }
  - { to: architecture-council-native-design, rel: refines }
  - { to: design-wing-candidate-tip-and-taper, rel: relates-to }
  - { to: proof-council-intent-rev4, rel: relates-to }
review-by: "2027-01-29"
summary: >-
  Trace the designer’s words through consent, provider text parts, blind review and a draft-only assessment.
review-suggested: []
---

# Designer-led council interactions

**Delivery boundary.** First make the full source and the model's answer visible, assess geometry and prevent spurious eligibility. A design with incomplete evidence remains available for inspection. Eligibility, shape comparison and promotion require their own passing proofs. Keep the historical recipe evaluator intact for runs without a designer turn.

## Surface list before implementation

| Surface | Change and executable oracle |
|---|---|
| Composer → WingBriefCompiler | Carry original text including whitespace. Keep the physical brief digest independent of phrasing. N1 |
| Packet → consent | Freeze redacted text once. Explain the shared packet and separate instructions, show redactions, versions and call ceilings. Refuse stale terms. N1–2 |
| AssistantService → PromptRedactor → ByokLlmTransport | Separate fixed system instructions, approved designer part and quoted context. Prove both OpenAI dialects, Anthropic, Gemini and xAI via captured fake HTTP. N1–3 |
| Stage → local validator | Use the versioned contract below, retain the original independent answers, validate binding and field set before use. N3–4 |
| Parser → geometry → report | Reuse FoilSource.Parse, Geometry.Assess, TipCornerState and placed upper and lower surfaces. Refuse identity mismatch and report invalid syntax without a recipe substitute. N4–6 |
| History → CLI → Studio | Read the same source and answer facts. Separate model statements and local assessments. Never substitute a hypothetical reviewer. N6–7 |
| Eligibility → authoring → compute | No source draft enters the recipe promotion path. Recheck gates at preview and commit, preserve undo and separate execution authority. N7–8 |

## Response decoration

Give each seat the entire approved user turn. Ask it to answer freely, including concerns, contrary recommendations or novel numeric predictions. Use a complete self-contained FoilDSL document for a design, or an empty source for commentary. Supply the stage, packet digest and a per-call challenge. Require one JSON object. The names below describe the envelope, never the wing.

| Field | Meaning |
|---|---|
| stage, packetBlake3, challenge | Echo the current binding exactly. A wrong or duplicate value refuses the response. |
| answer | Free model text, displayed as a quotation with seat and stage. No numerical grounding filter. |
| foilDsl | Whole declarative source in design rounds, empty for a discussion or review. A syntax error cannot invalidate an otherwise sound explanation. |

Open independently. Share blinded original contributions in collaboration. Retain the original and any new designs. Disconfirm with other seats and their actual local measurements. Converge with a single synthesis and exact, visible gaps. Do not invite an author to independently validate its own revision. A successful response alone supplies no evidence of independent clearance.

## Assessment and proof

A 20% limit stated as “less than” excludes equality. Divide corner chord and flat edge separately by root. Check both and show both values, even if rounding shortens the flat. Check the requested outline radius and upper and lower projection after placement. A thickness cap alone fails. An unnamed aspect or unconfirmed extracted preference stays unassessed. No model prediction is used to infer a force, threshold or score. Include a distinct non-preset fixture so a hard-coded Maui solution fails.

Run the pinned Release harness. Plant a changed user part, forged challenge, unsupported source, added score, stale digest and fabricated approval. Repeat decisive cases with a different model. Observe calls, requests, latency, token counts, failures and cancellation through CouncilTelemetry and per-attempt audits. No source or prompt in operational logs. Measure payload bytes on the actual adapter. A fake provider can establish outgoing text and local behavior only.

## Interaction direction

Keep Studio's existing single-column disclosure and report. Read the answers in parallel by seat and stage, then inspect a source. Give the full approved text a selectable region. Keep the assessment beside each attributed reply, with evidence gaps visible before details. Use theme brushes, keyboard scrolling and wrapping. Refusal, cancellation and draft-only are terminal states. No hidden promotion affordance. A discussion may end without a wing.

## Round r4: the loop from a draft to a wing

**Commit 1, documents only.** Contract CN r4, base `e2e9cfc9`. Requirements L1 to L13 are in the [spec](../specs/council-native-design.html), authority and storage in the [architecture](../architecture/council-native-design.html). Code positions were read at `e2e9cfc9`.

### The loop

1. The consent card shows the original and the redacted text, the limits that Workbench read, and the operating points.
2. `open`: each seat answers, with or without a draft.
3. Workbench checks each draft: geometry, limits, operating points.
4. `collaborate`: each seat sees the blind drafts with their checks. A new draft names the drafts it builds on. Step 3 runs again.
5. `disconfirm`: each seat gives one verdict for each draft that it may review.
6. `converge`: the coordinator sums up. It picks nothing.
7. The report is sealed and stored in the project.
8. The person opens **Preview change** on a draft. Workbench checks the draft again and measures the open wing at the same points.
9. The person presses **Promote**. The gates are read again and one revision is committed.
10. One Undo restores the wing from before.

The stages, the call ceiling and the quotas stay as they are. The number of requests does not change.

### 1. One evaluator

**Which.** `MultiFidelityGoalSeeker.EvaluateCandidateVector` with no search variables. With an empty edit list it measures the given bytes themselves (`MultiFidelityGoalSeeker.cs`, `edits.Count == 0 ? baselineBytes`). A public `EvaluateSource(brief, source, cancellation)` calls it. `ICouncilMeasurer` (`CouncilComputeBarrier.cs:13`) gets the matching member, so a test can pin values as it does today.

**Why not `Measure` with one evaluation.** `Run` needs a `WingStrategyCandidateRecord` with an outline family, an arch family and profile ids. A free draft has none, and inventing them is forbidden here. `Run` also writes its search variables into the source. For the four recipe wings of the probe the bytes stayed the same. That is no promise for a source written by a model.

**With what.** The brief of the run: `LoadN`, `DepthM`, `Water` and every row of `OperatingTargets`. For the test prompt that is 98 kg (961 N), 0.40 m (the surf preset, assumed), seawater at 22 °C, and 10, 15 and 20 kn. At the base the Studio brief does not pass the stated temperature. ST r2f adds it (`StatedWater`), so step A starts after that branch has joined.

**Which rows.** `CouncilComputeBarrier.Receipts` makes the rows and `Blocks` and `LacksCavitationValue` say which one blocks. `Receipts` takes the measured values and the floor check, not the strategy record, so recipe wings and drafts share it.

**Trailing edge.** A recipe reports the thickness that was asked for (`EvaluateManufacturingFloor` copies `spec.TeThicknessMm`). A draft has no such input. Its row shows the least thickness that `StlExport.TrailingEdge` measures on `Placement.Surface`. That helper becomes public.

Two facts from the probe make a gate on this value impossible today. All four recipe wings, asked for 0.5 mm, measure 0.000 mm. And the panel method refuses an open edge: a valid draft with `closure open` measured 0.376 mm and stopped with `ANA-PANEL-GEOMETRY`, "The trailing edge must close." So a wing with a thick edge cannot be measured, and a wing that can be measured has no thickness there. The value is shown and does not block (decision 2). The instruction to the models says that Workbench can measure only a closed edge. A draft with an open edge reads "Not assessed".

**Speeds above the checked range.** The section estimate is checked up to a chord Reynolds number of one million. A root of 115 mm in 22 °C seawater reaches it at 16.95 kn ([range design](section-reynolds-range.html), section 1). At 20 kn the evaluator refuses the drag with `ANA-POLAR-RE-OUTSIDE` and stops before it screens cavitation. In the probe no wing passed at 10, 15 and 20 kn. Three of the four recipe wings with rounded corners passed at 10, 15 and 16.5 kn. **As the code stands, the test prompt can never give a wing that may be promoted, once the stated 22 °C reaches the brief.** Ruling 409 D4 chose the answer for the recipe search: compute, flag, never rank. Its build, CN r3e, waits behind this round. For a draft this design does the smaller half: above the range the drag reads "Not assessed above the checked range", and the trim and the cavitation margin are still computed and still block. No flagged drag is shown. Decision 1.

**What it cannot judge.** Strength and stiffness. Ventilation, waves and the free surface: the method is for deep water and is not corrected. Stall, take-off and pumping. Stability of the whole foil. The flow around the corner blend: the lattice has 24 strips on each half and the blend is a few millimetres, so the measured drag does not show what the rounding does. The tip cap. A 3D solve. The brief needs at least two speeds. With one speed every draft reads "Not assessed".

### 2. Limits of the request

`WingBriefLimits.Read(approvedText)` is a new file in `CfdWorkbench.Core/WingDesign`. It is pure and returns rows of name, comparison, value and the quoted words.

The extractor cannot serve here. `StudioBriefExtractor` writes "less than 20 %" as `<=` (line 316) because its grammar has no strict sign (`FoilReq2Parser.cs:813`). It turns the area range into one target. It does not read the root chord. The compiled brief is worse as a source: for the test prompt `BuildWingBriefRequest` replaces the stated 950 mm by a derived span. In the probe, 950 mm became 883.2 mm.

| Words of the test prompt | Row | Measured by | Blocks |
|---|---|---|---|
| total span under 950mm | span < 950 mm | `WingEstimates.OverallSpanMeters` (with the cap) | yes |
| AR above 8.5 but no more than 11 | 8.5 < AR ≤ 11 | `WingEstimates.AspectRatio` | yes |
| between 700cm2 and 900 cm2 | 700 ≤ area ≤ 900 cm² | `WingEstimates.AreaSquareMeters` | yes |
| tip chord less than 20% of root chord | corner chord / root < 20 % | `CornerChordMeters`, `RootChordMeters` | yes |
| the same words | flat tip edge / root < 20 % | `FlatTipEdgeMeters`, `RootChordMeters` | yes |
| rounded at leading edge | leading radius > 0, on both placed surfaces | `LeadingRadiusMeters`, `OutlineProjectionVerified` | yes |
| can be rounded at trailing edge | trailing radius, shown | `TrailingRadiusMeters` | no |
| root chord around 115mm | root chord, shown beside 115 mm | `RootChordMeters` | no |

"The tip must be rounded" with no corner named asks for both corners. A value within 1e-9 of a limit, relative, is the limit: 25 mm of 125 mm is 20 %, and floating-point error does not decide it. Words that are not read as a limit are not judged. The card says so, and the person sees the rows before anything is sent.

A second reader of the same text is a cost. A check runs both readers over the prompts of the test corpus and fails when a span or an aspect ratio differs. `simplify:` it ends when the requirement grammar has a strict sign and ranges.

### 3. Identity

The assessment holds the source digest, the surface hash, the brief digest and the evaluator version. A review holds the draft id and the digest of the bytes that were sent. The table in the architecture says what makes each stale. A comment in the source changes the source digest and not the surface: the draft is then another draft without a review, and its author stays excluded by the surface.

At the preview the evidence is measured again in this session. At the commit the same object is checked against the digest, the brief digest and the version. It is not measured a third time: the function is deterministic and the object cannot be changed.

### 4. Independent review

**Reply.** `open` and `converge` keep their contract and version 1. `collaborate` becomes `council-source-collaborate/2` with a required list `basedOn`. `disconfirm` becomes `council-source-disconfirm/2` with a required list `reviews`: `draft`, `verdict` (`object`, `no-objection`, `cannot-judge`) and `reason`. The version is part of the consent, so an old consent cannot carry the new contract. `open` keeps version 1 because three readers detect a source run by it.

**Binding.** The reply names the draft by its short id. Workbench writes the digest of the bytes it sent under that id. The per-call challenge already ties the reply to that request. A 64-character digest copied by a model would add errors and no proof.

**Refusals.** An unknown draft, a draft that the seat was not given, or two verdicts for one draft makes that verdict void and leaves the answer. `cannot-judge` is shown and is not a review.

**Who.** As in the architecture. With two seats a draft that builds on both has no reviewer left. The reason then reads "No independent model was left to review this draft."

**What a reviewer gets.** The source, the limits with their values, and the rows at each speed. Today it gets geometry only (`MultiModelRigorCouncil.Source.cs:74`). The new numbers come from the design and from the load, which the packet already holds.

A number in an answer or a reason is stored inside the quotation. No code reads it.

### 5. Eligibility

`CouncilDraftEligibility.Of(report, draftId, evidence)` in `CfdWorkbench.Analysis/WingDesign` returns the list of reasons. An empty list means that the draft can be promoted.

| Reason | Holds when |
|---|---|
| run | the review is failed, cancelled or stopped, or partial (decision 4) |
| geometry | the draft is not certified |
| limit, by name | a stated limit is missed |
| operating point, by speed | no trim, a missing cavitation value, a margin below zero, a failed guard, or no drag for a cause other than the checked range. At least two speeds must have a drag |
| review | no counted review of this digest |
| recorded | the evidence was not measured in this session, or by another evaluator version |
| request | an active brief in Studio differs from the brief of the run |

Readers: the card, the preview, the promotion, `wing explain`, and a reopened review. The CLI and a reopened review always have the reason "recorded".

An objection is not a reason. It stands beside the button (decision 3).

### 6. Promotion

`/wing promote idea-3` finds a draft of the active review first. The branch then joins the existing commit in `ExecuteWingPromoteAsync`: `ApplyCadPreviewAsync`, `CommitAssistantEdit`, the decision row, the Undo button.

- **Preview.** A new check, the outline and the front view of both wings from `Placement.Frame`, the rows of `WingDelta` with the corner, the flat edge and the radii, and the drag and the cavitation margin of both wings at each speed from the same function. The single critical speed is not shown: it is the least over the trimmed states, and 12.0 kn beside a margin of +2.05 at 16.5 kn misleads. `PlanformPreviewControl` is not used: it draws a recipe from four numbers and cannot show a corner.
- **Base.** The preview holds the accepted id of the open wing. The recipe path uses the id from the start of the run. A draft is a whole wing, so an edit after the run does not make it wrong. It makes the shown change wrong. So an edit after the preview refuses with `AI-BASE-DRIFT` and offers the preview again.
- **Act.** The button is off until a preview without reasons is shown. No session approval, no consent and no end of a run presses it. No solve starts.
- **Undo.** One step, because `CommitAssistantEdit` adds one revision. With no wing open the promotion opens a new wing and the preview says that there is no earlier revision.
- **Record.** The decision row that exists today, with `<run id>/idea-3` as the selected candidate.

### 7. Storage

One row of `studio.councils` is one sealed run: `runId`, `turnId`, `reportBlake3`, `utf8Base64Chunks`. The bytes are those of `WingCouncilReport.ToJsonBytes`. New facts in the report: `council-setup` (approved text, brief request), `draft-evaluation` (rows), `draft-review`, and `draft` and `basedOn` on `model-answer`. The reader recompiles the brief from the setup and compares its digest with `BriefBlake3`. It derives the limits from the text.

On reopen each stored review puts a button **Open review** under its turn. The report is read and verified when the button is pressed. A review whose turn has left the 250 stored turns is listed first.

The reader of `e2e9cfc9` opens an exported report of this round, because it skips fact kinds that it does not know. It opens no project that holds a review (`AuthoringSession.cs:5027`, `Exact` of `studio`). Decision 5.

### 8. Cost

Measured on this machine (ARM64, 20 processors, Release, one slot, other tracks at work, so the times are not clean evidence), on December 30 with a probe outside the product tree. It called the existing evaluator by reflection.

| Work | Time |
|---|---|
| geometry check of one draft | 66 to 127 ms |
| evaluator, one draft, three speeds | 0.7 to 1.5 s. 0.3 s when the first speed does not trim |
| station screen, one draft | 15 to 32 ms |
| round of 3 drafts, one by one / side by side | 2.7 s / 1.4 s |
| round of 6 | 4.7 s / 1.7 s |
| round of 8, the most that four seats can bring in two rounds | 6.0 s / 2.1 s |

Most of these drafts stopped at the third speed, before its cavitation screen. A full pass costs somewhat more (Inferred). The build measures it under the lock and records it in `CouncilTelemetry`.

The drafts of a round are checked side by side, on at most half of the processors, off the UI thread. The person sees "Checking 3 drafts at 10, 15 and 20 kn." A preview needs two evaluations, one for the draft and one for the open wing: about 1.5 s with the words "Measuring both wings". No cache is needed.

### Surfaces and named checks

Each check is red first, at the assertion that it names. Suites: `MultiModelRigorCouncilTests` and `CouncilSourceAssessmentTests` (Analysis), the session tests (Core), `WingCouncilCliTests` (Cli), `StudioWingCouncilTests` (Desktop). No new suite.

| Step | Surface | Named check | Fails when |
|---|---|---|---|
| A | `MultiFidelityGoalSeeker.EvaluateSource`, `ICouncilMeasurer` | `CouncilDraft_MeasuredByTheGoalSeekEvaluator` | a value differs from the goal seeker's trial of the same bytes |
| A | same | `CouncilDraft_SubmittedBytesAreMeasured` | the measured digest is not the draft's |
| A | brief to evaluator | `CouncilDraft_EachConditionReachesTheEvaluator` | a change of water, depth, load or speed changes no row |
| A | `CouncilComputeBarrier.Receipts` | `CouncilDraft_MissingValueIsNotAssessed` | a refused trim gives a number or passes |
| A | trailing edge | `CouncilDraft_TrailingEdgeIsMeasured` | a closed edge reads 0.5 mm, or an open edge reads as measured drag |
| A | speed above the checked range | `CouncilDraft_AboveTheCheckedRange` | a drag is shown at 20 kn, the trim or cavitation row is missing there, or another missing drag passes |
| A | evaluator version | `CouncilDraft_VersionMovesWithTheNumbers` | a golden value moves under the same version |
| A | `WingBriefLimits` | `CouncilLimits_CanonicalPrompt` | a row of the table in part 2 is missing or has another comparison |
| A | same | `CouncilLimits_TwentyPercentIsNotLess` | 25 mm of 125 mm passes, or a good flat edge hides a long corner chord |
| A | same | `CouncilLimits_RoundingNeedsBothSurfaces` | a cap alone, a trailing corner alone or one surface passes |
| A | same | `CouncilLimits_DerivedSpanIsNoLimit` | the derived span or the default taper of the brief blocks a draft |
| A | two readers | `CouncilLimits_AgreeWithTheExtractor` | span or aspect ratio differ on a prompt of the corpus |
| A | `SourceStagesAsync` | `CouncilDraft_StopDuringTheCheck` | Stop waits for the end of a round, or a finished answer is lost |
| B | reply contracts, consent | `CouncilReview_ContractIsVersionedAndBound` | an old consent sends the new contract, or an unknown or double draft counts |
| B | `SourcePrompt`, facts | `CouncilReview_AuthorsAndParentsAreExcluded` | the seat of a draft, of its parent or of the same surface counts |
| B | facts | `CouncilReview_BoundToTheBytesSent` | a review counts for a changed source, for a withheld source or for a successor |
| B | `WingCouncilReport` | `CouncilReport_SetupMustMatchItsBrief` | a changed load or text in the file is accepted |
| B | `StudioSessionRecord`, `NativeProject` | `StudioReview_ProjectWithoutReviewsKeepsItsBytes` | a project with no review changes by one byte |
| B | same | `StudioReview_DamagedRowLeavesTheProjectOpen` | a changed chunk refuses the project or shows the review |
| B | `WindowsProjectStore` | `StudioReview_FirstSaveKeepsTheEarlierFile` | the earlier bytes are not beside the project, or a later save replaces them |
| B | earlier build | proof `docs/proof/council-old-build` | the build of the base opens or changes a project with a review, or cannot open the kept file |
| B | Studio restore | `StudioDesktop_WingCouncil_ReviewOpensAfterRestart` | the answers, drafts or reviews are missing, or a draft can be promoted without a new check |
| C | `CouncilDraftEligibility` | `CouncilEligibility_EachReasonAlone` | taking one condition away does not give exactly its reason |
| C | same | `CouncilEligibility_ModelNumbersChangeNothing` | an answer with "8 % less drag" or a forged approval changes the list |
| C | card, preview, promotion, CLI | `StudioDesktop_WingCouncil_OneListOfReasons`, `WingCouncilCli_ReasonsMatchTheReport` | a surface shows another list |
| C | preview and commit | `StudioDesktop_WingCouncil_PreviewedBytesAreCommitted` | the committed bytes differ, more than one revision is added, or one Undo does not restore the earlier bytes |
| C | commit | `StudioDesktop_WingCouncil_EditAfterPreviewRefuses` | the edit is replaced |
| C | run and consent | `StudioDesktop_WingCouncil_NothingAppliesWithoutTheAct` | the wing, the ledger or the solver changes before Promote |
| C | whole loop | `StudioDesktop_WingCouncil_CanonicalPromptToWing`, `StudioDesktop_WingCouncil_NonPresetToWing` | any step from the typed text to Undo and restart fails, with a fake transport and the real evaluator |
| D | consent card | `StudioDesktop_WingCouncil_OriginalBesideRedacted` | a redaction shows no original, or the original leaves the machine |
| D | CLI preview | `WingCouncilCli_PreviewPrintsApprovedText` | the text, the limits or the points are missing in the text or JSON form |
| D | `StudioWorkspaceView.Session.cs:41` and `:52` | `StudioDesktop_WingCouncil_RestoredTextIsUnchanged` | a leading or final line break is lost |

Also touched: the instruction on the trailing edge in `SourceInstructions`, `CouncilDesignReview` (words), `DESIGN.md` rows, `CouncilTelemetry` (count and time of draft checks, count of promotions and refusals by reason), the proof page, and Amendment 2 of ADR-0020 when the readers have cleared this design.

### Seams

| File | Holder | Need |
|---|---|---|
| `AuthoringSession.cs:5027` | ST r2b | `councils` in the list of optional members of `studio`, and its length in the count of rows |
| `StudioWorkspaceView.Wing.cs`, `.axaml.cs` | ST r2f | start after it has joined. It supplies the stated water |
| `StudioBriefExtractor.cs` | ST r2f | none. It is read by one check |
| `StudioOrchestrator.cs`, `Contracts.cs` | ST r1c, ST r2b | none |
| `WindowsProjectStore.cs`, `StlExport.cs` | no running round found | one condition for the kept file, one helper made public |

**Copy.** `DESIGN.md` holds COPY-2150 already. The branches of OP hold COPY-2160 to 2164, and Ruling 411 D9 gives OP r2b the numbers from 2165. This round uses COPY-2130 to 2149 and, if they run out, 2151 to 2159.

### Left out, and why

- **A repair round after the review.** The person can ask again with the draft in the text. A loop needs more requests and a new consent.
- **A ranking or a pick.** The request asks for a wing that the person chooses. A score needs weights that nobody gave.
- **Search around a draft.** The optimizer can start from the promoted wing.
- **A stiffness value.** The goal seeker computes one only with free thickness and a stated deflection limit. The card says that it is not assessed.
- **A check from the CLI.** The CLI shows recorded values. Promotion is in Studio.
- **An endpoint for reviews of earlier runs without an evaluation.** Their drafts have the reason "recorded" and can be checked again only when the report holds its setup.

### Decisions needed

**DECISION NEEDED 1. May a draft be promoted when its drag at a stated speed is above the checked range?**
- Options: (a) yes, when trim and cavitation pass at every stated speed, at least two speeds have a drag, and the missing drag is named in the card and the preview; (b) no; (c) wait for CN r3e and its flagged value.
- Evidence: part 1. Under (b) the test prompt cannot be met: 115 mm at 20 kn and 22 °C is Re 1.18 million. Ruling 409 D4 bars a flagged value from a gate and lets a missing cavitation value bar a promotion. Both hold under (a).
- Recommendation and fallback: (a). Reversible, one condition. The hydrodynamics lens clears the words.

**DECISION NEEDED 2. Is the trailing-edge thickness of a draft a gate?**
- Options: (a) shown, not a gate; (b) a gate at 0.40 mm.
- Evidence: part 1. Under (b) nothing can be both measured and promoted. The recipe wings have the same closed edge today while their report says 0.5 mm. That is a finding on the recipe path, for a row of its own.
- Recommendation and fallback: (a), with "The trailing edge closes to 0 mm. Give it thickness before you make the wing."

**DECISION NEEDED 3. Does an objection of a reviewer block?**
- Options: (a) no: it is shown, and the button reads "Promote with 1 objection"; (b) yes, until another reviewer has none.
- Evidence: ADR-0020 lets a veto stand only on a crossed local threshold. Under (b) one model can stop every wing with words.
- Recommendation and fallback: (a).

**DECISION NEEDED 4. May a draft of a partial review be promoted?**
- Options: (a) only from a complete review; (b) also from a partial one, when this draft has its own review.
- Evidence: Ruling 413 D7 (3) makes the present states draft-only. Under (a) one lost closing answer costs the person a second paid run, although every fact about the draft is there.
- Recommendation: (b). Fallback: (a), the stricter reading of the ruling.

**DECISION NEEDED 5. Where is the review stored?**
- Options: (a) in the project, as `studio.councils`; (b) in a file of its own on this computer, with its digest in the project.
- Evidence: (a) keeps the review with the design and follows ADR-0011, but an earlier build refuses the project. (b) keeps every build working, but the review is lost when the project moves to the other laptop, and it stays when the project is deleted.
- Recommendation and fallback: (a), with the earlier file kept beside it at the first such save. Not reversible for a saved file without that copy. This is why two Data reads are due.

**DECISION NEEDED 6. What is the least radius that counts as rounded?**
- Options: (a) any radius above zero that both surfaces follow, with the radius shown; (b) a least radius or a least share of the tip.
- Evidence: the request names none. 0.01 mm would pass under (a). In the probe 2 mm took the flat edge from 19.60 % to 18.89 % of the root.
- Recommendation and fallback: (a). The person sees the radius and the outline before the act.

### Not verified

No product code was built for this design and no check of the table exists yet. Not run: Studio, a stored project with a review, the earlier build. The probe used recipe wings with a 2 mm leading corner and the custom test foil, and no draft from a model. One of them, the outline "fast-reef-point", met every limit of the test prompt. Whether the evaluator is right for wings far from the recipe family is a question for the hydrodynamics lens.

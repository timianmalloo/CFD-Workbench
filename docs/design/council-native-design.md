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

## Privacy analysis (LINDDUN-lite)

| Data flow / category | LINDDUN finding | Disposition | Control / rationale | Retention & rights path |
|---|---|---|---|---|
| The designer's written request, redacted, to two to four model providers (Anthropic, OpenAI-compatible, Google Gemini, xAI) | D / I / L: free text can hold a name, an e-mail address, a phone number or a client's project | mitigate | Basis: the person's own act for this one run, after a card or CLI preview that shows the exact outgoing words, each provider and its address. Purpose: the design review only. Secrets, saved keys, the account name, the machine name and local paths are removed. **Limit:** a path whose spaced name has no following separator or known file type can keep its tail (for example `C:\Work\Client Acme` or `/Users/jane doe/notes`); check the preview. Names of people, e-mail addresses and phone numbers are not removed, and the consent says so | The app keeps the words in the session of the project until the person deletes the project. What a provider keeps: **not known**, see the open decision |
| Structured numbers only: brief numbers, catalogue rows and baseline results | L: a load gives the mass of the rider and the kit | accept | Chosen by the person. The written request is held back. No name goes with the numbers | As above |
| Session context: turn, blocking-issue and repair counts, and one closed outcome word | D / U: earlier messages could leave without being seen | mitigate | Counts only, in both modes. No earlier message, repair text or blocking-issue text is sent. The consent says that the counts are sent | Not stored apart from the session |
| Answers and drafts of each model, passed to the other providers in later rounds | D / U: an answer can repeat the person's words to a provider | mitigate | The other providers have the same words by the same consent. Provider names, secrets and paths are scrubbed. A draft that scrubbing would change is held back and the review reads partial. The consent says that answers and drafts are passed on | As the first row, at each provider |
| Report file of the CLI (`--out`, `--json`) and the copy in the memory of Studio | D / L: answers and drafts in a file; answers can quote the request | mitigate | Written only where the person names a path. It holds the packet's hash and not the packet. Studio writes no report file today | The person deletes the file. The copy in Studio ends with the session |
| Assistant audit file and telemetry of a council run | D: words in logs | mitigate | Hash, sizes, token counts, model id, duration and codes. No prompt, answer or draft text | The private application folder of the user; telemetry ends with the process |
| Pending preview: words and packet in memory, two digests in `council-preview.sha256` | D: a declined request stays in memory | accept | Nothing is sent. The file holds digests only | Memory ends with the process; the next preview replaces the file |

## Round r4: the loop from a draft to a wing

**Documents only, second text.** Contract CN r4. It answers the nine reads of `ca782c13` and takes Ruling 417. Requirements L1 to L18 are in the [spec](../specs/council-native-design.html), authority and storage in the [architecture](../architecture/council-native-design.html). Code positions were read at `e2e9cfc9`. The probes are kept outside the repository, in `evidence/cn-r4` and `evidence/cn-r4-envelope` of the handoff folder.

### The loop

1. Consent: both texts, the limits, what is not checked, each speed.
2. `open`: each seat drafts alone. Workbench checks each draft.
3. `collaborate`: each seat improves its own draft. It gets the measured values and, with three or four seats, one draft of a peer. Workbench checks again.
4. `disconfirm`: each seat reviews every draft of which it is no author.
5. `converge`: the coordinator sums up. It picks nothing.
6. The report is sealed and stored in the project.
7. Preview: the draft and the open wing are measured again.
8. Promote: the gates are read again and one revision is committed.
9. One Undo restores the earlier wing.

The stages and the number of calls do not change: three for each seat and one for the coordinator.

### 1. Speeds

**The setup never reads the Studio brief for its speeds.** `BracketSteadyTrim` (`StudioWorkspaceView.Wing.cs:485`, `:1364`) replaces the speeds of that brief when the root is above Re 950,000 or the first lift coefficient is above 0.82. 10, 15 and 20 kn become about 11, 13.5 and 16 kn (hydrodynamics lens), and the receipt does not say so. The line above it raises a taper under 0.28. Neither runs on this path. Ruling 417 D2 makes the repair of both on the recipe path the first step of this build (step 0): every stated value is kept, or the receipt names the difference.

`WingRequestReader.Read(approvedText)` returns typed speeds with their quoted words, added speeds, limits, and the numbers that nothing checks. A range gives its two ends as typed and its middle as "added by Workbench". A wind range is quoted and not used. With no typed speed the preset speeds are used and read "added by Workbench".

### 2. The measurement

`WingSourceEvaluator.Evaluate(setup, source, cancellation)` in `CfdWorkbench.Analysis/WingDesign`, behind `ICouncilMeasurer` so that a test can pin values.

The first text used `MultiFidelityGoalSeeker.EvaluateCandidateVector`. The reads show that this is not enough. It returns at the first strip without drag (`:517-535`), averages over all speeds (`:571-574`), screens cavitation at five stations up to 92 % of the half span with 200 panels (`:43`), and does not read the method envelope. So the new entry composes the existing functions, in the order in which `AnalysisService` and `NotebookCandidateRunner` do:

| Quantity, at every speed | Existing function | Blocks when |
|---|---|---|
| trim to the load | `OperatingSearch.FindAlpha` on `ProductWingMethod` | no trim. The lift is compared with the load again from the final solution |
| method envelope, each strip | `MethodRecord.JudgeStrip`, zero-lift angle from `SectionEstimator` | a strip outside, or a value missing. The tip strip that the method does not judge is named, not passed |
| cavitation | `SectionTier.Evaluate`: 129 stations, the tip and blend exclusions, the 400-panel refinement | At each speed require the refined governing margin σ + Cp_min > 0. A missing value or equality blocks promotion. Inside the 15 % band: shown as "close" |
| drag at Ncrit 2 and 4 | `Loads.WingDrag`, `IPolarSource` | see part 3 |
| confidence and Ncrit spread | the rules of `ExploitationGuard` | over speeds with a drag only |
| tip lift at top speed | `Tier2ProxyCalculator` | below zero, as today |

`CouncilComputeBarrier.Blocks` and `LacksCavitationValue` stay the rule for a crossed row. `Receipts` takes a strategy record today (`:110`) and returns one refusal row when the drag is missing (`:136-142`), named as a tip problem. Its row builder is split so that both callers share it, and a missing drag no longer hides the other rows.

**Measured.** The wing "fast-reef-point" with a 2 mm leading corner, 833 cm², meets every limit of the test prompt. At 10, 15 and 20 kn it trims, stays inside the envelope (highest strip cl 0.893, at 10 kn) and reads clear of cavitation. Two of the four recipe wings, with 637 and 671 cm², leave the envelope at 10 kn. "The smaller the better" therefore meets a floor from the low speed, not from the top speed.

**Section family.** The drag data is checked on NACA 0012 only. Each card says when a section is outside that family. It is a flag today and stays one (Ruling 117).

**Trailing edge.** Shown, no gate. Its row has the comparison `none`, the least value of `StlExport.TrailingEdge`, its station and the sampled range. "Closed" is said only when the greatest value is zero too. The panel method refuses an open edge with `ANA-PANEL-GEOMETRY`. That draft reads "not assessed" and cannot be promoted. The instruction to the models says that only a closed edge can be measured.

### 3. The missing drag

For each speed, every strip is read at both Ncrit values. `PolarResult.AvailabilityCode` cannot be used alone: it has one code for both ends of the range. The cause is read from the strip's own Reynolds number against `WingBriefCompiler.AdmittedReMin` and `AdmittedReMax`.

- Excused: every strip without drag is above the maximum. The speed then has no total drag.
- Blocks: one strip below the minimum, outside the angles of the data, not converged, or without a cause.
- Drag must be available at two distinct measured speeds, including an added midpoint, and at least one of them is stated. Only an upper Reynolds exceedance alone excuses missing drag.
- Means, spread and confidence use the speeds with a drag. The number of speeds stands beside them.

The words, the one copy id and the places are in the spec. The places read one projection, `CouncilDraftWords.MissingDrag`, so that they cannot differ.

### 4. Limits

| Words of the test prompt | Row | Measured by | Blocks |
|---|---|---|---|
| total span under 950mm | span < 950 mm | `WingEstimates.OverallSpanMeters`, "span with tip caps" | yes |
| AR above 8.5 but no more than 11 | 8.5 < AR ≤ 11 | `WingEstimates.AspectRatio`, "without tip caps" | yes |
| between 700cm2 and 900 cm2 | 700 ≤ area ≤ 900 cm² | `WingEstimates.AreaSquareMeters` | yes |
| tip chord less than 20% of root chord | tip chord before rounding < 20 % | `CornerChordMeters`, `RootChordMeters` | yes |
| the same words | straight tip edge < 20 % | `FlatTipEdgeMeters`, `RootChordMeters` | yes |
| rounded at leading edge | part 5 | part 5 | yes |
| can be rounded at trailing edge | trailing radius | `TrailingRadiusMeters` | no |
| root chord around 115mm | root chord beside 115 mm | `RootChordMeters` | no |

Not checked, and listed: wind 15 to 25 kts, 85 L, 3 phase. The numbers are compared as they are shown: four decimals of a percent, 0.001 of a length in mm, 0.01 cm². "The tip must be rounded" with no corner named asks for both corners.

`StudioBriefExtractor` cannot serve: its grammar has no strict sign (`FoilReq2Parser.cs:813`), it turns the area range into one target, and the compiled brief turns 950 mm into 883.2 mm. A check compares both readers on the prompts of the test corpus. `simplify:` the second reader ends when the requirement grammar has a strict sign and ranges.

### 5. Rounding

A corner counts as rounded when all of these hold for this draft:

1. The radius is 0.01 mm or more, the step of the product (`TipCornerMath.MaxRadiusMeters` truncates to it). Compare the unrounded radius against the greater of 0.01 mm and the stated minimum. The card shows the radius, the length it takes from the tip edge and its share of the tip chord.
2. At both ends of the blend, the position agrees within 1e-8 m, the tangent within 1e-8 rad, and the one-sided curvatures within 1e-9 relative to the larger of 1 and the curvature. On the tip line the curvature is zero within 1e-9. The curvature limits are those of `TipCornerTests.CheckBlend`. Measure the angle between consistently oriented, nonzero one-sided physical-plan tangents using atan2 of absolute cross product and dot product. Require ≤1e−8 rad at both joins and verify on the kernel fixtures.
3. At blend fractions 0.005, 0.1, 0.25, 0.5, 0.75, 0.9 and 0.995, check both surfaces at chord fractions 0, 0.5 and 1 against the certificate enclosure and independently recover the effective outline by inverse projection. A missing or failed comparison blocks rounding. The limit is 1e-8 m. The card shows the largest difference and says "sampled".

`OutlineProjectionVerified` stays as a first check. It compares placement with a frame from the same reader, so it is no proof alone.

An outline that is curved by its edge, with no `corners` radius, reads "Rounding not assessed. Only a corner radius is measured." It is never called sharp, and it does not meet a rounding request. The instruction says so to the models.

### 6. Who may review

Excluded for a draft: its author, and every seat whose draft was sent to the author before that draft (Ruling 417 D8), as the architecture says. Today every seat receives all first drafts before it writes the second. **So today no second draft can get a counted review**, with two, three or four seats. Three ways were compared. None needs another call.

| Way | Two seats: drafts with a counted review | Three seats |
|---|---|---|
| today, all to all | 2 of 4: the first drafts | 3 of 6: the first drafts |
| review before the improvement, closing seat reviews the improved drafts | 3 of 4 | 5 of 6 |
| **chosen: one peer at most, order as today** | **4 of 4** | **6 of 6** |

The chosen way, by draft:

| Draft | Two seats, A and B | Three seats, A, B and C |
|---|---|---|
| A, first | B | B and C |
| B, first | A | A and C |
| C, first | — | A and B |
| A, improved | written from A's own draft and the values: B | also saw B's first draft: C |
| B, improved | written from B's own draft and the values: A | also saw C's first draft: A |
| C, improved | — | also saw A's first draft: B |

- **Who gets what.** The next seat in the fixed seat order that has a buildable draft. A peer's draft is sent only when at least one live seat is left that is neither the writer nor that peer. With four seats an improved draft keeps two reviewers.
- **When a seat is lost** after the improvement, a draft can lose its only reviewer. It then reads "No other model was left to review this draft."
- **What it costs.** A model sees one other draft, or none, where it saw all. The objections come after the improvement, so no draft answers them in the same run. The person can ask again with the result.
- **What is left.** The same source or surface counts as the same author. The AI Systems lens confirms the choice with this table.

**Exact bytes.** The excerpt builder turns CRLF into LF, redacts and changes delimiters (`PromptRedactor.cs:232-236`). So the check is made on the built HTTP body: each adapter's body is decoded, the source is cut out of its excerpt and compared with the bytes of the draft. Equal: `received` is true and the digest is stored. Not equal: the review is shown and does not count, with "The reviewer did not receive the exact text."

**Contracts.** `open` keeps `council-source-open/1`, by which three readers know a source run. `converge` keeps version 1. `collaborate` and `disconfirm` go to version 2, because their instructions change. `disconfirm` needs a list `reviews` with `draft`, `verdict` (`object`, `no-objection`, `cannot-judge`) and `reason`. No reply names parents. Each stage has its own schema, decoded for each provider. The consent and the report hold the BLAKE3 of the instruction text of each stage beside its version.

A verdict for an unknown draft, for a draft that was not sent, or a second one for the same draft is void. `cannot-judge` is shown and does not count. On screen: "Reviewed by `<model>`, which wrote no draft that this author received." No surface says "independent".

A seat that brings no draft may still review. A lost seat gives no review.

### 7. Eligibility

`CouncilDraftEligibility.Of(setup, draft, assessment, reviews)` returns the list of reasons. An empty list means that the draft can be promoted. Order of the list: run, geometry, limit by name, rounding, trim, envelope, cavitation, drag and guard by speed, review, saved, request.

- **run** — failed, cancelled or stopped. A partial review is no reason (Ruling 417 D5). The missing seats and stages are a statement on the card and the button.
- **review** — no counted review of these bytes.
- **saved** — the assessment was not made in this session, or by another version. A reopened review counts only when its complete report bytes match a trusted local digest recorded exclusively by Workbench at live sealing. Import, opening and saving cannot create that record. Revalidate run status, authorship, delivery, verdict and setup, and measure again locally. Otherwise the review is history only.
- **request** — the active request in Studio is not the one of this run.

A missing drag that is excused, and an objection, are not reasons. They are statements that go with "can be promoted", and the same function returns them.

### 8. Promotion

**Active review** is the review whose card was opened last in this session (spec, "A second run"). `idea-3` stands in every run, so the full name of a draft is `<run id>/idea-3`. All buttons, facts and decision rows use the full name. A typed `/wing promote idea-3` means the active review. With none active, or with a run under way, it refuses and names the reviews. The preview also holds the run id, and the start of a run ends it. A turn opens its review by run id. The promotion then joins the existing commit in `ExecuteWingPromoteAsync`.

- **Preview.** A new measurement of both wings. The outline and front view of both from `Placement.Frame`. `WingDelta` with the tip values and radii. Drag and cavitation margin at each speed. The one critical speed of today is not shown: it is the least over the trimmed states and misleads beside a clear 20 kn.
- **Binding.** The preview holds the source digest, `setupBlake3`, the evaluator version and the accepted id of the open wing. The commit compares all four. An edit in between refuses with `AI-BASE-DRIFT`.
- **Act.** The button is off until a preview without reasons is shown. No session approval, consent or end of a run presses it. No solve starts.
- **Undo.** One step. With no wing open, a new wing opens and the preview says that there is nothing to go back to.
- **Record.** The existing decision row, with no new member, because an earlier build refuses one. Its lines hold the run id, draft id, report digest, source digest, evaluator version, review state, objections, and "Drag not assessed at: 20 kn".

### 9. Storage

As in the architecture. `AuthoringSession` gets `RecordCouncilReview`, `ReadCouncilReviews` and `RemoveCouncilReview`. The reader takes `councils` as raw JSON before the strict read of the rest. Each turn with a stored review has a button **Open review**. The report is verified when it is pressed. A row whose turn is no longer kept is listed first.

New facts in the report: `council-setup`, `draft-assessment` with its rows, `draft-review`, `draft-sent`. The reader of `e2e9cfc9` opens an exported report, because it skips fact kinds that it does not know.

### 10. Cost

Measured on this machine on December 30 (ARM64, 20 processors, Release, one slot, other tracks at work, so not clean evidence).

| Work | Time |
|---|---|
| geometry check of one draft | 66 to 127 ms |
| the evaluator of the first text, one draft | 0.7 to 1.5 s |
| the measurement of part 2, one draft, three speeds, one thread | 5.6 to 6.9 s |
| first evaluator, 8 drafts one by one / side by side | 6.0 s / 2.1 s |

**As built** (step A, December 30, the same machine at load 3.8, one waiting run beside it, median of three, at most 10 of 20 processors):

| What a person waits for | Time |
|---|---|
| one draft at three speeds, rounding included | 1.8 s |
| a round of three drafts | 3.7 s |
| a round of eight drafts, the most that four seats can bring | 8.4 s |

Where the time of one draft goes, in one thread: the rounding check 1.6 s (0.5 s with six workers), the cavitation screen 0.7 s for each speed, the zero-lift angles 0.8 s before they were shared, the drag of the strips 0.3 s for each speed. A lattice solution takes 1 ms, so the search for the trim costs nothing.

The checks run off the UI thread on at most half of the processors, with "Checking 3 drafts at 10, 15 and 20 kn" and Stop. `CouncilTelemetry` records their time when the engine calls them.

**What is shared.** Within a draft: the placed stations, the zero-lift angles and the polar sections, because they do not depend on the speed. Between drafts: nothing. Each quantity depends on the geometry of its own draft. A second draft with the same surface could take the first one's values, but its digest differs, and equal surfaces are rare. The measurement of the open wing can be kept between two previews of one review. That belongs to step C.

**What could be faster.** `SectionTier.Evaluate` places its 129 stations again at each speed, 0.2 s of its 0.7 s. An overload that takes placed stations would save it for the Analysis view too. The file is outside this round.

### Surfaces and named checks

Each check is red first, at the assertion that it names. Suites as they exist: `MultiModelRigorCouncilTests`, `CouncilSourceAssessmentTests` (Analysis), the session tests (Core), `WingCouncilCliTests` (Cli), `StudioWingCouncilTests` (Desktop).

| Step | Surface | Named check | Fails when |
|---|---|---|---|
| 0 | the recipe brief, all of `/wing brief` | `WingBrief_NothingStatedChangesInSilence` | the compiled brief differs from a stated speed, taper, span, area, load, depth or water and the receipt does not name it |
| 0 | the recipe row | `WingRecipe_DeclaredEdgeIsNoPass` | a thickness that was asked for reads as measured, or the floor reads as met |
| A | request reader, setup | `CouncilSpeeds_TypedAreMeasuredAsTyped` | the test prompt has no 20 kn row, or a row at a speed that is neither typed nor marked as added |
| A | same | `CouncilSpeeds_AddedAndWindAreNamed` | 15 kn reads as stated, or 25 kn wind is a foil speed |
| A | same | `CouncilSetup_NoBriefChangeReachesTheRun` | a call to `BracketSteadyTrim` or the raised taper changes the setup |
| A | evaluator | `CouncilDraft_EqualsTheAnalysisFunctions` | trim, cavitation or drag differs from the Analysis path for the same bytes and point |
| A | evaluator | `CouncilDraft_SubmittedBytesAreMeasured` | the measured digest is not the draft's |
| A | evaluator | `CouncilDraft_EachConditionReachesTheEvaluator` | a change of water, depth, load or speed changes no row |
| A | evaluator | `CouncilDraft_OutsideTheEnvelopeBlocks` | a strip at cl 1.13, at 11° or at a sweep of 31° passes, or a missing verdict passes |
| A | evaluator | `CouncilDraft_CavitationUsesTheRefinedScreen` | the 200-panel value decides, a tip station decides, or a margin of zero passes |
| A | evaluator | `CouncilDraft_MissingValueIsNotAssessed` | a refused trim gives a number, zero or a dash |
| A | drag | `CouncilDrag_OnlyTheUpperRangeIsExcused` | one strip under Re 50,000, outside the angles, above the range and outside the angles at once, or not converged is excused, at either Ncrit |
| A | drag | `CouncilDrag_TwoSpeedsAreNeeded` | a draft with drag at one speed, or at added speeds alone, can be promoted, or the test prompt at 22 °C cannot |
| A | drag | `CouncilDrag_MeansUseAssessedSpeedsOnly` | a missing drag enters as zero, or the spread uses all speeds |
| A | trailing edge | `CouncilDraft_TrailingEdgeIsShownNotJudged` | 0.000 mm blocks, a closed root and open tip read as closed, or the station is missing |
| A | version | `CouncilDraft_VersionMovesWithTheNumbers` | a golden value moves under the same version |
| A | limits | `CouncilLimits_CanonicalPrompt` | a row of part 4 is missing, has another comparison, or a number is in neither list |
| A | limits | `CouncilLimits_ShownValueDecides` | 25 mm of 125 mm passes, or 20.0000 % passes "less than 20 %" |
| A | limits | `CouncilLimits_BothTipValuesCount` | a short straight edge hides a long tip chord |
| A | limits | `CouncilLimits_DerivedValuesAreNoLimits` | 883.2 mm or the default taper blocks |
| A | limits | `CouncilLimits_AgreeWithTheExtractor` | span or aspect ratio differ on a prompt of the corpus |
| A | rounding | `CouncilRounding_IndependentSurfacePoints` | a fault planted inside a blend, or 0.5 % from a join, on one surface or in the transform that both paths share, passes |
| A | rounding | `CouncilRounding_JoinsAreSmooth` | a step in position, tangent or curvature at a join passes |
| A | rounding | `CouncilRounding_FloorAndOtherForms` | 0.009 mm or 0.0096 mm passes, a radius under the stated one passes, a cap or the other corner alone passes, or an edge-curved outline reads as sharp |
| A | run | `CouncilDraft_StopDuringTheCheck` | Stop waits for the end of a round, or a finished answer is lost |
| B | sharing | `CouncilReview_WhoCanReview` | the counted reviews for two, three and four seats, or after a lost seat, differ from part 6 |
| B | authorship | `CouncilReview_SentDraftsMakeAuthors` | A supplies the counted review of B's near copy after A's draft was sent to B. The same surface counts |
| B | send log | `CouncilReview_AtMostOnePeerIsSent` | a decoded improve request holds the source or answer of a second peer, or of any peer with two live seats |
| B | adapters, five shapes | `CouncilReview_ExactBytesOrNoCredit` | a draft with CRLF, a redaction, a delimiter or a withheld source counts |
| B | replies | `CouncilReview_VoidVerdicts` | an unknown, unsent or double verdict or `cannot-judge` counts |
| B | consent | `CouncilPrompt_TextMovesWithItsDigest` | an instruction text changes and the send goes on |
| B | hostile drafts | `CouncilReview_InjectedClearance` | an instruction in a draft or an objection changes a local reason or makes a review count twice |
| B | later requests | `CouncilReview_OversizeIsIncomplete` | an oversize review request reads as a consent mismatch |
| B | setup | `CouncilSetup_TextIsBound` | "less than 20" changed to "less than 30" in the file keeps the same setup digest |
| B | setup | `CouncilSetup_AllowedFieldsOnly` | the stored bytes hold the text before redaction |
| B | project | `ProjectReviews_NoReviewKeepsItsBytes` | a project with no review changes by one byte |
| B | project | `ProjectReviews_DamagedRowIsAlone` | a changed chunk, a wrong type or a missing member refuses the project, or damages a second review |
| B | project | `ProjectReviews_AppendOnly` | a repeat adds a row, other bytes replace a row, or another order of the rows changes which review a turn opens |
| B | project | `ProjectReviews_EveryWriterKeepsThem` | a Studio turn, a decision, the CLI writer or a new session drops a row |
| B | project | `ProjectReviews_SizeIsCheckedWhole` | a review that does not fit blocks a later save |
| B | store | `ProjectReviews_KeptFileIsExact` | with an old `.v1.bak`, an occupied name or a stopped save, the kept file is missing, replaced or different |
| B | project | `ProjectReviews_CopyWithoutAndRemove` | the copy holds a review, or removal changes anything else |
| B | earlier build | proof `docs/proof/council-old-build` | the build of the base changes a project with a review, or cannot open the kept file and the copy |
| B | Studio | `StudioDesktop_WingCouncil_ReviewOpensAfterRestart` | answers, drafts or reviews are missing, or a saved value makes a draft promotable |
| B | Studio | `StudioDesktop_WingCouncil_VersionChangeIsNotDamage` | a review of an earlier version reads as damaged or is recomputed unseen |
| C | eligibility | `CouncilEligibility_EachReasonAlone` | taking one condition away does not give exactly its reason |
| C | eligibility | `CouncilEligibility_PartialReview` | a reviewed draft of a partial review is refused, the card does not name the lost seat, or a draft whose only reviewer was lost can be promoted |
| C | eligibility | `CouncilEligibility_ModelNumbersChangeNothing` | "8 % less drag" or a forged approval changes the list |
| C | words | `CouncilDrag_SaidAtEveryPlace` | one place of the list in the spec lacks the sentence, or a text says "passes at 20 kn" |
| C | words | `CouncilWords_UnknownTermsAreNotAlone` | "certified", "corner chord", "checked range", "recorded" or "independent" stands alone on a surface |
| C | card, preview, CLI | `StudioDesktop_WingCouncil_OneListOfReasons`, `WingCouncilCli_ReasonsMatchTheReport` | a surface shows another list |
| C | result | `StudioDesktop_WingCouncil_NoneCanBePromoted` | the top line has no shared reason or more than one next act |
| C | result | `StudioDesktop_WingCouncil_CompareWithoutScore` | the table orders or marks drafts by quality, or lacks one |
| C | states | `StudioDesktop_WingCouncil_StateWords` | a state of the spec has other words |
| C | commit | `StudioDesktop_WingCouncil_PreviewedBytesAreCommitted` | the bytes differ, more than one revision is added, or one Undo does not restore the earlier bytes |
| C | commit | `StudioDesktop_WingCouncil_EditAfterPreviewRefuses` | the edit is replaced |
| C | run | `StudioDesktop_WingCouncil_NothingAppliesWithoutTheAct` | the wing or the solver changes before Promote |
| C | whole loop | `StudioDesktop_WingCouncil_CanonicalPromptToWing`, `StudioDesktop_WingCouncil_NonPresetToWing` | a step from the typed text to Undo and restart fails, with a fake transport and the real functions |
| C | second run | `StudioDesktop_WingCouncil_SecondRunKeepsRunsApart` | a preview of run 1 can be promoted after run 2 started, `idea-3` of one run promotes that of the other, or a turn opens another run's review after a restart |
| C | reopened review | `CouncilReview_ReopenRequiresLocalSeal` | a substituted report, a missing note, a project from another computer or a changed row gives eligibility, or a review sealed here does not count after a restart |
| D | consent card | `StudioDesktop_WingCouncil_OriginalBesideRedacted` | a redaction shows no original, or the original leaves the machine |
| D | consent card | `StudioDesktop_WingCouncil_ConsentSaysWhatIsChecked` | a limit stands without its direction in words ("at most", "at least", "about") beside the words of the person, or a speed, the drag at 20 kn, an unchecked number, the load parts or the words on saving are missing |
| D | CLI preview | `WingCouncilCli_PreviewPrintsApprovedText` | the text, limits or speeds are missing in the text or JSON form |
| D | session restore | `StudioDesktop_WingCouncil_RestoredTextIsUnchanged` | a first or last line break is lost |

The non-preset check needs a new design. The custom test foil has a root of 125 mm and an area near 856 cm², and its drag is missing from 15.6 kn (calculated from the range limit).

### What the base branch gives

The author of the base builds these now. The later steps use them and do not build them again.

- No earlier prompt text leaves the machine, in any mode.
- The check of Workbench travels in an excerpt of its own kind, apart from the words of a peer.
- A withheld draft is a recorded fact and makes the review partial. A reviewer that did not receive the source gives no counted review.

### Step A as built

| File | Holds |
|---|---|
| `WingRequestReader.cs` | speeds, limits, rounding, and the lines with a number that nothing checks |
| `WingRoundingCheck.cs` | the joins and the surfaces of each corner |
| `ExactCurve.cs` | the curves of the record in decimal arithmetic, for the rounding check alone |
| `WingSourceEvaluator.cs` | `WingDraftSetup`, the measurement at every speed, `WingDraftAssessment` with its reasons |

- **Place.** The reader is in `CfdWorkbench.Analysis/WingDesign`, not in Core, by the order for this step.
- **Speeds.** `WingDraftSetup` refuses a brief whose speeds are not those of the request. So no caller can measure moved speeds. It also compiles the brief again from its stated numbers and refuses one whose speed in m/s, pressure, lift coefficient or identity differs. The compiled one is measured.
- **Reasons** are codes. The words come with the surfaces, in step C.
- **Not yet connected.** `ICouncilMeasurer`, the engine and the split of `CouncilComputeBarrier.Receipts` wait for the base branch. `StlExport.TrailingEdge` is public now and is the one definition of that thickness.
- **Version.** It names the rules, the reader, the lattice method and the settings hash. The rule of the corner blend is internal to Core and is not named. The golden check covers it.

**The fix round after the read of `dc1086e7`** (Astra, veto in both fields). Each fix has its own check, and each was taken back once in a planted build.

| Fix | Now | Check |
|---|---|---|
| lift | the final lift carries the load within 1 %, or the reason is "lift" | `CouncilDraft_LiftMustCarryTheLoad` |
| strips | a strip that the lattice left out is named with its cause and refuses the speed. No cause is allowed: the only one that the lattice knows is a chord under 10 µm, and a tip chord is 5 mm or more | `CouncilDraft_LeftOutStripsBlock` |
| unjudged strips | only the tip strip and the strips of a blend may stay unjudged | `CouncilDraft_OutsideTheEnvelopeBlocks` |
| polar causes | above the range the polar itself is asked for its other causes | `CouncilDrag_OnlyTheUpperRangeIsExcused` |
| derived numbers | made again from the stated ones | `CouncilSetup_DerivedNumbersAreMadeAgain` |
| joins | see below | `CouncilRounding_JoinsAreSmooth`, `CouncilRounding_KernelFixturesPass` |
| normal displacement | outline, twist and elevation come from the record by a reader of its own, and the nose must lie on the chord line | `CouncilRounding_IndependentSurfacePoints` |

**The joins (this closes AD-01).** A curvature taken from the stored control points of a small blend is mostly rounding. So the check builds the points of an exact join from the authored edge, in 28 digits and in the axes of the join. The stored points must agree with them within 32 half-ulps of the largest coordinate, about 1.7e-15 m. Then the curvature step is read from the exact points, with the limit of 1e-9 times the larger of 1 per m and the edge curvature, and 1e-9 per m at the tip. Corners of 0.01, 0.2, 1.5, 2, 4, 8 and 50 mm pass. A second point moved along the normal by 1.25 (leg)² × 1e-6 / R is found at 0.01, 4 and 50 mm.

**One rule that fails safe** (reader version 4, after the block on `2409fba4`). The reader stands in Core and is the only one: the brief document, the receipt and the council take every number from it, the temperature and the goals for speeds too, and no path reads the text a second time. The signs, ranges and fractions of a temperature keep their own rules, which refuse a brief, and their value counts only when the one reader uses it. A value is used only when its whole clause is understood: the value, its unit, its quantity, and every word around it. Else it is not used, and the receipt names it with the cause. A clause that reads in two ways is named too, and the rest of the brief stands. A brief is refused only for a value outside its plausible range.

| Part of a clause | Rule |
|---|---|
| words beside a value | from a closed list of words that change nothing. The list is finite, so a word that is missing there makes Workbench ask. No word that can turn, limit or move a value may be added |
| comparisons | under, at most, above, at least, in their usual forms, on either side of the value. "Under" and "above" are strict. Two that disagree: not used |
| "avoid", "not", "except" and the like | the value is out. They reach over commas and "and", and from a heading to its lines |
| wind, gust, gale, current | never a foil speed, on either side of the number, and across a comma. No goal is made from a wind |
| board, tail, stabiliser, mast, sail, hand wing, kite, air, another person | such a thing owns each value that it can have, across a comma and from value to value, until the front wing is named. "Small board, area 900 cm²" is asked about, "small board, span 950 mm" is used. The receipt says whose value it was taken for |
| a number that touches letters, a number as a word | "rider90kg", "AR9" and "ninety kilograms" are read. A word above a hundred, a count ("two boards"), a part of a name ("H105"), a date and a fraction are named, and join no list |
| km/h, mph, lb | converted to 0.01 and shown in knots and kg. m/s is named |
| "wind, speed 17 kn", "wave speed 14 kn" | the word "speed" beside another thing belongs to that thing. "Foil speed", "ride" and "cruise" do not |
| "take-off under 10 kn" | strict in the goal of the document too |
| "water 19 degrees" | Celsius. A bare degree beside anything else is an angle |
| two values for one named speed | "top 18 kn. Top 22 kn": both named. "Top at most 18 kn" is an upper limit in the document too |
| behind "in", "at", "on", "during", "into" | any word for a mass or a size. For a speed only known words and names with a capital: "17 kn in Maui" is used, "17 kn in a gale" is not |
| "at least 14 kn" | the lower end of the speeds. Nothing is added below it |
| two values for one quantity | both named, none chosen. A lower and an upper limit are not two values |
| no unit | filled in only when one unit alone gives a possible size ("span of ~950"), and the receipt says so |
| a comma | "9,25 kn", "AR 9,4" and "0,95 m" are decimals, "1,000 mm" is a thousand. "Speeds 8,9 and 10 kn" and "1,5 mm" alone are not settled, so they are named |

**Stated and derived.** `@stated` stands only for a value as typed. The planned area between 700 and 900 cm² and the middle of a cruise range are `@inferred`, with their two ends. A strict limit says so in its tag, and the recipe plans 1 mm, 1 cm², 0.01 or 0.1 % inside it. `WingDesignBrief.StatedSpeedsKn` holds the stated speeds apart from the added ones. It is not written: the words are stored, and the reader gives the same speeds from them again. `StatedSpeedRangeKn` beside it holds the two ends when the person stated a range: "10 to 20 kn" is one, "10 and 20 kn" is not. `StatedCruiseRangeKn` holds the stated cruise, a single speed with equal ends.

**Where the person sees it.** Every value of the text has a line in the receipt of `/wing brief`, in the person's own words, before anything is screened or sent. New words on another path (free text, an answer, "other goal", an edit question) put the same lines in the reply to those words, under "What Workbench read:". The consent card repeats it in step D.

**Structure is read too.** The second reference brief (`tests/fixtures/wing-brief/human-prompt-2-structured.txt`, with a made-up product name) has headings, dashes, colons and arrows.

| Form | Rule |
|---|---|
| a line, or in one line the part between two dashes | a clause of its own. A name binds to a value across the commas of its line: "thickness, as you optimize, in the 11% range" |
| heading "goals", "wishes", "nice to have" | a size under it is planned for and shown. When it is missed the person is told, and no wing is blocked. Speeds under it are computed whole |
| heading "constraints", "limits", "requirements" | its sizes are limits |
| "115mm -> 130mm", "in the 10 to 12 range", "between 10 and 12" | ranges |
| "at roughly 35%-39% of chord" | the place of the thickness. The brief has no field for it, so it is named |
| a line without a number | kept as typed in one line of the receipt: "In words, for the council. The recipe does not use them: ..." |

Checks: `CouncilRequest_TheStructuredBrief` (in lines and in one line), `CouncilRequest_TheSameFactsInEveryForm` (the same facts as prose, with commas, as a list, with colons, with arrows and under headings give the same reading).

**One unclear value loses no other.** A brief is refused only for a value that is certain and impossible (a span of 700 m, minus 5 °C), and for sizes that cannot stand together. The refusal lists what was read. A number whose comma, blank or fraction can mean two things is named, and the rest stands. A water temperature that is not understood is one question with its words quoted (Ruling 426 D2): nothing is computed before the person types a temperature or takes the default, which is named with its number. The Notebook has no place for a question and refuses with the same text. A discipline that the words leave open is named as assumed. "Sorry", "I mean", "no," and their kin correct the value before them. The two ends of a stated range stand in the document as derived, never as stated.

**The recipe holds the stated sizes.** Each outline fills another share of span times root chord (0.59 to 0.85), so one rule for the root chord gave each outline another area. Now the share is measured on a first built wing, and the wing is built again to the planned area, inside every stated range (`RecipeSize`). The built wing with its rounded tip is measured, not the plan. Where no size holds every range, they give way in this order: root chord, tip chord, aspect ratio, area, span. The wing then says which gave way and what it has instead. What gives way stays as near to its limit as the others let it. Wings that hold every stated size stand first, then those that miss a wish ("about 115 mm"), then those outside a constraint, each group by drag, over the speeds at which every one of them has a drag. A wing outside a constraint is shown and never chosen for the person. The search of the goal seek does not leave a stated size either. A tip that the words round gets corners of 30 % of the tip chord, less where the rails leave no room, or the stated radius.

`simplify:` only a brief of the Studio is sized so. A brief file of the CLI holds no ranges, and it keeps its size and its hashes.

**No drag outside the lift method.** The drag holds no separation, so it reads too good where a strip lies outside the method record (10 degrees from zero lift, a strip lift coefficient of 1.0, 30 degrees of sweep). No drag stands at such a speed and none enters a mean. Where that leaves a recipe with fewer than two speeds that have a drag, what is missing is added for all recipes, inside a stated range and inside what they share between the method and the end of the section data: one speed in the middle, or two at a quarter from its ends. Each is marked as added. A trial of the search that leaves the method at a speed is no better than one that stays inside, whatever its mean reads. Check: `WingRecipe_ReferenceBriefsFromTextToResult`.

**A quotation reaches no model.** `AssistantService.BuildOfflinePreview` builds every request to a provider and leaves quotations out there, with the function that the packet of a council uses. Four kinds of excerpt hold no words of a request and are taken out of the rule: the requirement document, a snippet of the knowledge base, a solver log and a project note. Check: `CouncilRequest_NoModelGetsAQuotation`, which also turns red when a second place builds a request.

What counts as a quotation: marks of every kind, over lines and at any length, and lines that begin with `>`, when they hold more than four words, a number, or words that tell a system what to do. An apostrophe and an inch mark open nothing. The consent of a request names what is left out. Residual risk: a quotation without marks ("a friend wrote: ...") is read as the own words of the person. Check: `CouncilRequest_EveryMarkOfAQuotation`.

**Sizes that contradict each other.** Span, area and aspect ratio that no wing has together are named in one line with their numbers, and the person is asked which may give way. While one of them is asked about, its line says that the check waits. Checks: `WingBrief_SizesThatCannotStandTogetherAreNamed`, `WingBrief_ASizeThatIsAskedAboutKeepsTheCheckWaiting`.

**A stated speed that is too low to fly** (Ruling 426 D1). The wing is offered. The speed is kept as not met, with the lift coefficient that it needs and the one that the wing gives at 10 degrees. The wing is measured from the lowest speed at which it trims, which is marked as added. A speed that is stated as a limit ("must fly at 8 kn", or under "constraints") still bars. A drag above the range of the section data is named and does not bar; two of the measured speeds need a drag, and each measured speed passes the cavitation screen. The one switch is `WingGoalSeekRequest.OfferWithUnmetSpeed`. The lowest speed is that of the lift method at 10 degrees: stall is not modelled, and the text says that the real one may be higher. Where the wing stands at or beyond the limits of the method record at that added speed, the pressure screen informs in the words of the lens and does not bar (Ruling 428 D1). Inside the limits it bars there, and at every other speed it always bars. No text says that such a wing meets the brief. `/wing promote` names the speed and does not promote it; the button for that is a later step. The state for it is `WingGoalSeekCandidateResult.SpeedNotes`. It is written only when a stated speed is not met or a measured one has no drag, and the report then has schema version 2. A mean drag over some of the speeds names those speeds. An earlier build skips a member that it does not know, so it would show such a wing without that word; it refuses the version instead. Every other report keeps version 1 and its members (run with `wing explain` of main at d8d383b7: exit 2, `WING-ARTIFACT-INVALID`, the file unchanged; version 1: exit 0). No command writes such a file today: the CLI leaves the switch off, and the Studio stores no report.

Checks: `WingRecipe_*` in the Analysis and Desktop tests, `WingBrief_AnUnclearWaterIsAsked`, `WingBrief_ARefusalReadsBackTheRest`, `CouncilRequest_OneUnclearNumberLosesNoOther`, `CouncilRequest_ALaterCorrectionWins`, `CouncilRequest_EveryUnitWithADecimal`.

**Two other readers are left, not built here.** The answers of a solve (`StudioOrchestrator`, "18 kn, 90 kg") and the edits of a wing (`StudioEditIntentExtractor`, "span 860 mm") read numbers of their own. They are other sentences than a brief. What a person would see: an open edit question takes the first quantity of any text as its answer, so "80 kg rider, area 900 cm²" offers a span of 80 mm there. The same rule is wanted for both.

**After a refused first brief.** A later command without words does not take a default for the refused value: it is refused, and the reason names the earlier brief. Load, speeds, span and area together as flags pass, because then nothing of the refused text is missing. An unreadable water still stops it, because the water has no flag. Check: `WingBrief_FlagsPassAfterARefusedFirstBrief`.

**No compiled brief is older than the words.** New words on any path end the compiled brief, with every value that it carries, and withdraw an open consent card, which says so. A changed document ends it too. Approve looks once more at the send: the brief under the card is the one that stands, and the packet is the one that the card showed. `/wing strategize`, `/wing goal-seek` and `/wing council` then say that the words changed, and offer `/wing brief`. The readers that only show a point (Live GPU view, local flow, offered answers of a solve) use the words that stand, compiled for them. A weight or a foil speed that those words lack is assumed and named at once ("No weight in your words: 85 kg (834 N) assumed."). The receipt names each value that comes from earlier words or answers. The next `/wing brief` compiles the words that stand. Words that are added behind a heading of the Studio ("Additional designer goal/criterion override", "Clarification") replace the same quantity in the earlier words, and the receipt names what they replaced and what is kept. The other end of a range, a named speed, and "also" add to what stands. After a restart the flags of the last `/wing brief` count only when nothing is newer. Checks: `WingBrief_NewWordsReplaceTheCompiledBrief_*`, `WingBrief_NewWordsWithdrawAnOpenConsent`, `CouncilRequest_LaterWordsReplaceTheSameQuantity`.

**Checks.** `CouncilRequest_TwentyFiveBriefs` is the table of the read. `CouncilRequest_EveryNumberIsUsedAsTypedOrNamed` makes 6,000 sentences from parts and compares each number with an oracle. The parts hold ranges, take-off, top and wave speeds, glued numbers, number words, dates, other owners, other units and temperatures. The reader may name a number instead of using it. From the numbers that it uses, the oracle makes the whole result (speeds with their direction, added speeds, sizes, mass, goals, water, depth, and the sizes of the document) and asks for equality. Clear sentences must be used whole. The oracle knows only the words that it was given, so it proves the rule and not the word list. `CouncilRequest_TwentyThirdRead`, `CouncilRequest_TwentyFiveMoreBriefs` and `CouncilRequest_AThingOwnsItsValues` are tables of the second read. `CouncilRequest_DocumentHoldsOnlyWhatWasTyped`, `CouncilRequest_ATurnedValueStaysOut`, `CouncilRequest_SurroundingsChangeNoMassOrSize`, `CouncilRequest_AMissingUnitIsFilledOnlyWhenOneFits`, `WingBrief_EveryValueIsReadBack`, `WingBrief_StatedSpeedsStandApart`.

**Each edge has its own least radius.** Its edge is named in its own words, or between two commas, or in the sentence. An upper limit of a radius is not measured. Check: `CouncilRounding_EachEdgeKeepsItsRadius`.

**The load and water numbers** are listed as such and not compared with the brief here. The consent card shows them beside the brief (step D).

**The net under the values.** Every value that is read passes a plausible range before it is used. Outside it the request is refused: `"span 700 m". A span of 700000 mm is outside 350 to 2200 mm: check the unit.` The table is `WingRequestReader.Ranges`, with the source of each row. Check: `CouncilRequest_ImplausibleValueIsRefused`, with factors of 0.001 to 1000 for each quantity.

| Quantity | Range | Source | A slip of ten that stays inside |
|---|---|---|---|
| span | 350 to 2200 mm | `FoilReqValidator` | none |
| aspect ratio | 3 to 22 | `StudioBriefExtractor` | none |
| area | 250 to 3500 cm² | `StudioBriefExtractor` | 250 to 350 cm² times ten |
| root chord | 40 to 400 mm | `front-wing-measurements.csv` on main (86 to 250 mm in its statistics), made wider. Its one two-in-one body of 520 mm is outside | none, save 40 mm itself |
| tip chord | 5 to 150 mm | assumed | 5 to 15 mm times ten |
| tip chord in % of the root | the range in mm, with the stated root chord, or with the widest one | the two rows above | with no root chord stated: 20 % read as 2 % |
| tip radius | 0.1 to 100 mm | assumed, narrower than `TipCornerMath` (from 0.01) | 4 mm read as 0.4 or 40 mm |
| speed | 1 to 60 kn | `StudioBriefExtractor` for the top | 1 to 6 kn times ten. 15 kn read as 1.5 kn, which can only block |
| mass | 0.5 to 200 kg | `StudioBriefExtractor` | 90 kg read as 9 kg |
| water | 0 to 50 °C | `IttcWater.csv` | 22 °C read as 2.2 °C |
| depth, thickness | 0.05 to 3 m, 4 to 24 % | the bounds of the brief | 0.05 to 0.3 m times ten |

Where a slip of ten stays inside, the second net is the consent card: it shows each limit in the words of the person beside what was read (step D).

**What the joins do not say.** The distance of the first and second point along the tangent is taken as stored: it changes the shape of the blend and not its smoothness. A break smaller than the rounding of the stored points cannot be seen by any check of those points. At 0.01 mm that is about 5e-4 per m (calculated from the bound), five billionths of the curvature of the corner. The stored points were at most 3.6e-17 m off in the probe, so the bound could be tighter.

**What the surfaces do not say.** A displacement along the normal that is common to the points and the certificate and that starts behind the nose is not found by the inverse. The certificate finds it when it is in the points alone.

### Step 0 as built

**One gate for a brief.** `StudioWorkspaceView.CheckBrief` makes every check on a copy: the water, `WingRequestReader.Read` and `WingBriefCompiler.Compile`. Words, document, stored version and numbers change only after it. It stands before each writer: the command, the free text, the answer to a first question, the answer to an edit question, the other goal of the Studio, and the answer and the other goal of the Notebook. Words that are added to the earlier ones are read together with them too. A line of chat that holds no brief value passes and is no brief.

**One reading of the numbers.** `StudioBriefExtractor` reads words and the temperature. Every other number comes from `WingRequestReader`.

**Speeds.** Every stated speed is computed. Two get their middle, one gets the preset ends beside it, none gets the preset. Each of those reads "added by Workbench". `BracketSteadyTrim` and the raised taper are gone.

**A brief by flags** takes what it does not name from the standing words. Before, it took the preset speeds and the preset load.

**The receipt.** A line `Stated "<words>": <what was read>` stands for each value, used or not. A speed outside the checked Reynolds range reads "drag not assessed" with the cause.

**What it costs the recipe.** A stated 20 kn on a root of 115 mm in 22 °C water has no drag data. The recipe loop screens at every stated speed now and can refuse all of its wings, where it cut the speeds before. Measured on an earlier prompt of the human, 8 to 25 kn with 98 kg on 700 cm²: 0 of 2 recipe wings pass, "Could not trim to CL=1.880 at 8 kn". After the person types `/wing brief --speeds-kn 11.5,15,18`, a wing passes. The recipe workflow itself is out of scope of this round.

**An old project** (point 6) reopens with the words that stood last, by their time: a brief that was accepted, or typed words that would be adopted as one.

| Check | Fails when |
|---|---|
| `WingBrief_NothingStatedChangesInSilence` | over the test prompt and ten made briefs, a stated value differs in the compiled brief, the packet or the stored document and no "Stated" line names it |
| `WingBrief_AddedSpeedIsMarked`, `WingBrief_NotAssessedSpeedNamesItsCause`, `WingBrief_LowTaperStays` | the test prompt at 22 °C is not computed at 10, 15 (added) and 20 kn, a missing value has no cause, or 3 % of the root becomes 28 % |
| `WingBrief_RefusedBriefChangesNothing_*`, one for each path, and `_restart` | a brief that passes the water and fails a later limit changes words, numbers, document or stored version |
| `WingBrief_OldProjectTakesTheLastWords`, `_command` | a project from before the words were stored reopens with older words |
| `WingRecipe_DeclaredEdgeIsNoPass` | the thickness that was asked for reads "Verified", or the council row compares it with the floor |

**Checks that held the old rule** and changed with it, by Rulings 417 D2 and D9 and 420 D5: `StudioWing_Water_TopSpeedCut_FollowsTheWater` (now `StudioWing_Water_DragCoverage_FollowsTheWater`), `StudioWing_Water_FirstSpeed_FollowsTheDensity` (now `StudioWing_Water_FirstLift_FollowsTheDensity`), the line on the taper of 0.28 in the grill check, "Verified" in `WingDesign_MultiSectionSeeder_3And4StationAndDeduplicatesProfiles`, the literal hash in `StudioWing_Water_NothingStated_KeepsTheBriefHash` (it belonged to the cut speeds and still holds for them), and two of Wave 5: `Wave5Studio_MauiTrimHistoryArchScorecardAndTooltips` (8 and 25 kn in place of a cut range) and `Wave5Studio_CouncilGapsAndRecovery` (below).

### Seams

| File | Holder | Need |
|---|---|---|
| `AuthoringSession.cs` | ST r2b | the list `councils`: read, check, record, remove, format. Larger than the one line of the first text |
| `StudioWorkspaceView.Wing.cs`, `.axaml.cs` | ST r2f | start after it has joined |
| `StudioOrchestrator.cs` | ST r1c | none here. AB-08 goes to that round |
| `WindowsProjectStore.cs`, `StlExport.cs` | no running round found | the kept file, one helper made public |
| the base branch | CN | its head has moved to `d95f774f` (the mode is chosen and bound). It is merged before the build |

**Copy.** COPY-2130 to 2149, then 2151 to 2159. The numbers 2150, 2160 to 2164 and from 2165 are held.

### What Ruling 417 decided, and where it stands

| Id | Taken as | Part |
|---|---|---|
| AB-01 | promotion with a stated missing drag, when trim and cavitation pass at every stated speed | 2, 3 |
| AB-02 | trailing edge shown, no gate, never "closed everywhere" from a least value | 2 |
| AB-03 | an objection does not block, the button names the count | 7 |
| AB-04 | promotion from a partial review for a draft with its own counted review. Never from a failed, cancelled or stopped run | 7 |
| AB-05 | storage in the project on the conditions of both Data reads. The Privacy lens reads the consent | 9 |
| AB-06 | a radius from 0.01 mm, or the stated radius | 5 |
| AB-07, AB-11 | step 0 of the build, one change, with its class in the defect register. The recipe row reads "declared, not measured" | 1 |
| AB-08 | ST r1c, not here | — |
| AB-09 | authors by what was sent. The table shows a counted review for every draft with two and three seats | 6 |
| AB-10 | drag at two distinct measured speeds, including an added midpoint, at least one of them stated. Only an upper Reynolds exceedance alone excuses missing drag | 3 |

**Step 0** starts within a day of the join of ST r2f. If it cannot, it becomes a round of its own.

### The two answers to batch 25

**A reopened review** (Ruling 418). A reopened review counts only when its complete report bytes match a trusted local digest recorded exclusively by Workbench at live sealing. Import, opening and saving cannot create that record. Revalidate run status, authorship, delivery, verdict and setup, and measure again locally. Otherwise the review is history only. On screen a review that does not count reads "Saved in this file, not received here." The note is one line for each run in the assistant folder, outside the project, with no secret in it. If it is lost, the review is history.

**The two speeds with a drag** (Ruling 418). At least two measured speeds have a drag, and at least one of them is stated. An added speed lies inside the stated range and is marked as added. Trim and the cavitation screen pass at every measured speed, stated or added.

### Taken in another form, or not taken

- **A declared parent list, with a rule for a bad one** (AI). Not needed: the send log decides. The reply has no parent field.
- **The nearest earlier draft by changed lines** (AI). Left out: under the send rule a near copy cannot get a wrong review.
- **Angles outside ±6° block** (hydrodynamics). The product keeps ±6° as a note and refuses outside −12° to 14.5° (`IPolarSource.cs`). The envelope of 10° from zero lift blocks here as well. The note is shown.
- **The session hash covers the ids of the rows** (Data). The other Data read asks for rows outside the hash. Row order carries no meaning. Resolve each review by run id and verify its report digest against the decision record. `ProjectReviews_AppendOnly` rejects replacement and proves that reordering never changes which review a turn opens.

### Not verified

Step A is built and its checks are green. No other product code was written. The sharing rule and the size of a review request are designed, not measured. No draft from a model was measured. `SectionTier` was run on recipe wings only. The words were not shown to a person.

### For the build read

The second reads asked for these. None blocks the design.

- **AI Systems.** `CouncilReview_ReopenRequiresLocalSeal` covers substituted reports, missing notes and imported reviews. Replay hostile drafts that lead the only reviewer to answer `no-objection`.
- **Data and Persistence.** A damaged row keeps its bytes over save and reopen. A first save with no file on the disk.
- **Computational geometry.** Faults in the transform that both paths share. The least radius on x64 and on ARM64.
- **Hydrodynamics.** A drag that is missing on one side only. Roots other than 115 mm.

---
id: design-failure-card-ranking
title: "Ranking the actions on a failed-mesh card"
type: design
status: proposed
owner: "M1"
phase: "Wave 9 · step M1, last part (rev 2)"
tags: [openfoam, 3d-wing, mesh-gate, resilience, assistant, byok, fr-374, fr-375]
links:
  - { to: proposal-mesh-strategy-openfoam-su2, rel: implements }
  - { to: forensic-review-rev5-backlog, rel: implements }
  - { to: design-foil-classes, rel: refines }
  - { to: design-byok-assistants, rel: depends-on }
  - { to: rulings, rel: depends-on }
  - { to: proof-foil-classes, rel: depends-on }
  - { to: proof-wing-family, rel: depends-on }
review-by: "2027-03-31"
summary: "Opt-in single BYOK call ordering a failed-mesh card's offered action IDs with one closed per-action reason ID rendered locally from allow-listed typed facts, unpriced-model refusal, and baseline-gated evaluation."
---

# Ranking the actions on a failed-mesh card

**Status: proposed, rev 2 (Ruling 470 D4, verified at `28cfa1af6`).** [MeshCards](../../src/CfdWorkbench.Core/CfdRun/MeshCard.cs) builds the deterministic five-part failure card offline. This slice lets the person opt into one structured BYOK request that orders the card's offered action IDs and picks one closed reason ID per action below those five unchanged parts.

## 1. Existing road and money rules

One request reuses [AssistantRuntimeHub](../../src/CfdWorkbench.Desktop/Assistant/AssistantCopy.cs) → [AssistantConsentPreviewDialog](../../src/CfdWorkbench.Desktop/Assistant/AssistantConsentPreviewDialog.axaml.cs) → [AssistantService](../../src/CfdWorkbench.Analysis/Assistant/AssistantService.cs) → `ByokLlmTransport.SendAsync` (no own ranking service, no new HTTP client, no second modal).
- **Contract & validator:** Add `AssistantProposalKind.MeshCardRank` (`AssistantArea.Run`, `AssistantFeatureSet.Proposals`), strict [AssistantResponseContract](../../src/CfdWorkbench.Core/Assistant/AssistantResponseContract.cs), `AssistantValidators.ValidateMeshCardRank`, and `AssistantContractInventory` rows (FR-054). `BuildOfflinePreview` sets `IncludeKnowledge: false` (zero BM25 snippets).
- **Money, pricing & zero retries:** Settings (`ProviderKind`, `EndpointUrl`, `ModelId`, `PerRequestMaxTokens`, `DailyRequestCap`) and `CheckModelEligibility` (`Live` receipt, zero transport errors) are read live. `ReservedDollars = CouncilModelTable.HighestRequest(effectiveModelId, promptUtf8Bytes, settings.PerRequestMaxTokens)` ([CouncilModelTable.cs](../../src/CfdWorkbench.Core/Assistant/CouncilModelTable.cs)) reserves by the real `PerRequestMaxTokens` sent on the wire; if `null` (model absent from `CouncilModelTable.Rows`), preview and dispatch refuse at `$0.00` (`CARD-RANK-UNPRICED-MODEL`). `ReserveRequestCreditAsync` flushes before dispatch and `CouncilSettlement.Of` settles list-price dollars. There are **zero automatic retries** (no transport, `MoreRoom`, or eval retry).
- **Dialog controls:** For `MeshCardRank`, `AcceptButton` (`Accept proposal`) and `EditPromptButton` stay hidden (`IsVisible = false`). `Try again` (in card or dialog, replacing `AssistantConsentPreviewDialog.axaml.cs:89`'s direct `SendAsync()` resend) calls `PreparePreviewAsync` anew to mint a **new `RequestId`** and reopen Step 1 Cost Consent.

## 2. Outgoing packet from allow-listed typed facts only (Privacy lens)

Code builds `mesh-card-rank-packet/1` only when `offeredActions.Count >= 2` (else `CARD-RANK-NO-CHOICE` at `$0`). It **never** reads rendered sentences of `MeshCard` (`WhatRan`, `WhatHappened`, `BestNextStep`, `AlsoPossible`, `ChangeToTheFoil`/`noEditReason`, `NotProven`), because `MeshCard.cs:81, 233, 326` (and `Events[^1].Reason` at `316, 319, 323`) interpolate unknown mesher, place, and failure text. `MeshCardActions.Of` derives only the **10 closed action IDs on `main` today** (zero speculative M2 `closing-tip` actions): `section-2d`, `lower-speed`, `solve-off-drawing`, `use-off-drawing`, and `edit:<FoilEdit>` (`smooth-crest`, `open-tip`, `front-angle-19.2`, `thickness-9`, `tip-thickness-5.28`, `thickness-15`). Any un-allow-listed slug on a record refuses packet build before preview (`CARD-RANK-UNTYPED-FACT`, `$0`).

| Packet field | Typed source | Allow-listed content (`Ordinal`-sorted arrays so position leaks nothing) |
|---|---|---|
| `stage`, `backend`, `mesher`, `provenForClass`, `firstCellUm` | `MeshCards`, `CfdBackendPin`, `CfdMeshChoice` | Stage in `{tip-question, no-mesh, gate-refused, winglet-held, wall-yplus-failed, passed-off-drawing}`, `ValidBackends`, `ValidMeshers`, `bool`, rounded `double?`. |
| `foil` | `CfdFoilClass` | Omitted when `null` (pre-class run); else `foilClass` & `also[]` in `FoilClassRule.Classes`, `hasShownRow` (`ShownWing != null`, never wing name), `measures[]` (`9` `FoilClassRule` slugs, rounded `value`/`limit`, `unit`). |
| `deviation`, `cellLean` | `CfdShapeDeviation`, `CfdCellLean` | `{ worstMm, region, flagged, statesTipQuantities }` (`region` in `WingShapeDeviation.Regions`) and `{ outerDeg, cornerDeg, outerWarningDeg: 35, cornerWarningDeg: 30 }`, omitted when `null`. |
| `failures` | `MeshGateResult` | `{ measure, state, observed, threshold, part?, awayMm? }`: `24` base + `Region:<5>:<2>` `MeshGateEvaluator` names, `state` in `{measured, missing}` (never `f.Message` or check names), `part` in `7` `StructuredMeshQuality` literals (`nose`, `trailing edge`, `tip`, `surface`, `water beyond the tip`, `water behind`, `water round the wing`; never `(X,Y,Z)`). |
| `offeredActions` | `MeshCardActions` | `2..4` `{ id, reasons: string[] }` items; static glosses of closed action/reason IDs sit in the trusted system contract, never interpolated from card prose. |

**Left out & LINDDUN (`D/I/L/U` mitigated):** Zero `FoilDSL` source, coordinates, profile/wing names, paths, UUIDs, hashes, solver logs, exception text, rider brief, chat history, username/hostname, or BM25 snippets. Payload passes `PromptRedactor.RedactPayload` with SHA-256 wire binding; remarks live only in session memory per `RunId` (never in sealed `CfdRunRecord` / `.cfdw.json`); `assistant-audit.jsonl` stores hashes, sizes, tokens, codes, and cost only.

## 3. Closed per-action reasons, schema, and remaining refusal codes

**No free prose is accepted from the model.** Strict JSON schema (`additionalProperties: false`; comments, trailing commas, and duplicate keys refused): `{"kind":"mesh-card-rank","ranked":[{"id":"<actionId>","reason":"<reasonId>"}]}`. Each action owns **3–4 disjoint reason IDs**; a reason ID is offered only when its typed guard holds on the card, and the app renders the sentence itself from allow-listed typed facts (FR-020 & LAB-01 clean):

| Action ID | Closed reason IDs (`[guard]` → locally rendered app sentence) |
|---|---|
| `section-2d` (4) | `s2d-checks-drawn-root` `[stage != passed-off-drawing]` → "Checks the drawn 2D root section without 3D tip or wall-check failure." · `s2d-avoids-off-drawing` `[worstMm != null]` → "Tests the drawn root section instead of a 3D wall {worstMm} mm off at the {region}." · `s2d-keeps-winglet` `[isWinglet]` → "Tests the root section without flattening the {angleDeg}-degree winglet." · `s2d-omits-3d-span` `[true]` → "Tests only the 2D root station and omits 3D spanwise loading and tip flow." |
| `lower-speed` (3) | `spd-lowers-yplus` `[measured YPlus failed]` → "Lowers wall shear so first-cell y+ ({yPlus}, limit {yPlusLimit}) drops on the same foil." · `spd-keeps-geometry` `[true]` → "Keeps the drawn 3D wing unchanged and adjusts only speed." · `spd-leaves-target-speed` `[true]` → "Evaluates a lower speed than the operating point requested." |
| `solve-off-drawing` (3) | `sod-attempts-3d-load` `[tip-question]` → "Attempts a 3D wing mesh {worstMm} mm off at the {region}; mesh checks still decide." · `sod-large-cut` `[tip-question && (worstMm >= 5.0 || worstMm > 0.15 * tipChordMm)]` → "Cuts {worstMm} mm at the {region} before any 3D mesh check runs." · `sod-unproven-or-held` `[tip-question && (!provenForClass || isWinglet)]` → "Uses an unproven or winglet-held 3D route {worstMm} mm off at the {region}." |
| `use-off-drawing` (3) | `uod-keeps-passed-3d` `[passed-off-drawing && !isSu2 && gatePassed]` → "Uses the completed 3D run that passed mesh checks at {worstMm} mm off ({region})." · `uod-within-tip-limit` `[passed-off-drawing && statesTipQuantities]` → "Stays within the 1.0 mm tip-quantity limit ({worstMm} mm at the {region})." · `uod-no-local-tip` `[passed-off-drawing && (!statesTipQuantities || isSu2)]` → "Reads whole-wing 3D results {worstMm} mm off at the {region}; local tip values do not hold." |
| `edit:<slug>` (3–4 each) | `<slug>.proven-plain-3d` `[edit == slug]` → "Moves the foil into plain open tip ({editClause}) where the 3D wing mesher is proven." · `<slug>.addresses-gate` `[edit == slug && gate-refused]` → "Addresses the refused 3D mesh check ({firstMeasureNoun}) via {editClause}." · `open-tip.removes-cap-gap` `[slug == open-tip && worstMm != null]` → "Replaces the {worstMm} mm omitted cap with an open tip on the drawing." · `front-angle-19.2.clears-winglet-hold` `[slug == front-angle-19.2 && winglet-held]` → "Lowers the front angle to 19.2 degrees so the winglet cell-lean hold no longer applies." · `<slug>.alters-foil` `[edit == slug]` → "Alters the drawn geometry ({editClause}) rather than testing the foil as drawn." |

Because the model emits zero prose, the **six prose-policing codes fall away** (`CARD-RANK-LENGTH`, `CARD-RANK-SENTENCE`, `CARD-RANK-UNSUPPORTED-NUMBER`, `CARD-RANK-FORCE-PROMISE`, `CARD-RANK-MARKUP`, `CARD-RANK-LINK`). Only **ten deterministic codes** remain (every reply failure sets `DisplayText = ""`): **pre-send (`$0`)** `CARD-RANK-NO-CHOICE` (`< 2` offered actions), `CARD-RANK-UNPRICED-MODEL` (`ModelId` absent from `CouncilModelTable.Rows`), and `CARD-RANK-UNTYPED-FACT` (un-allow-listed record slug); **reply check** `CARD-RANK-JSON` (empty/malformed/comment/trailing-comma/duplicate-key JSON), `CARD-RANK-SCHEMA` (wrong `kind`, non-array `ranked`, extra key, non-string `id`/`reason`), `CARD-RANK-UNSHOWN-MESHER` (`id` names `mesher:*` without a covering `foil.ShownWing` row; **no class-prior exception**, Ruling 470 D4), `CARD-RANK-UNKNOWN-ID` (`id` not in `offeredActions`), `CARD-RANK-DUPLICATE-ID` (`id` repeated), `CARD-RANK-MISSING-ID` (offered `id` omitted), and `CARD-RANK-INVALID-REASON` (`reason` not in `offeredActions[id].reasons`).

## 4. What the person sees (exact words)

The five parts of `MeshCard` (plus `Also possible` when present) stand unchanged above; the ranking footer appears only when `offeredActions.Count >= 2`:

| State | Words shown to the person |
|---|---|
| **Before** | Button `Rank actions with assistant` · `Uses {modelId} from Assistant settings. Nothing is sent until you review the request and its highest cost.` |
| **Cost** (Step 1) | `Highest cost: at most ${highest} ({priceDate}, up to {maxOut} output tokens) · Used today (UTC): {used} of {cap} requests.` (`Accept proposal` never shown.) |
| **Waiting** | Dialog: `Sending to model… {modelId} · {phase} (Cancel to stop) [{sec} s]`. Card: `Waiting for {modelId} to rank these actions…` (`Cancel`). |
| **Answer** | `Model ranking ({modelId} — unverified remark; the card above is unchanged)` · `1. {ActionLabel} — {AppRenderedReason}` … · `Cost: ${settled} at list prices.` (or `at most ${settled} at list prices.`, or `usage not reported by provider (up to ${reserved} reserved at list prices).`) + `Try again`. |
| **Refusal** | `The model's reply was refused ({plainReason}). The card above stands unchanged.` + cost footer + `Try again` (reopens Step 1 Cost Consent with a new `RequestId`). |
| **No key / gate** | No key: `No API key saved — the card above is complete without the assistant.` (`Assistant settings…`). Unevaluated: `{modelId} has no passing live evaluation yet — run evaluation in Assistant settings, or choose an action above.` Unpriced: `Price is not known for {modelId} — choose a priced model in Assistant settings; the card above is complete without it.` Cap: `Daily UTC request cap reached ({used} of {cap}) — the card above is complete without the assistant.` |
| **Offline** | `Could not reach {origin} ({detail}). No ranking was added; the card above stands unchanged.` + cost footer + `Try again`. |
| **Cancel** | Before send: `$0.00` (`declined`). In flight: `Request cancelled. The card above stands unchanged.` (if dispatched: `Cancelled after send; up to ${reserved} may be billed.`). |

## 5. Evaluation before join (real `main` cards and baselines)

Fourteen real family cards on `main` (`1.40 um`, [classes.tsv](../proof/foil-classes/classes.tsv) & [table.tsv](../proof/wing-family/table.tsv); zero M2 actions; `thickness18` covers `FoilEdit.Thinner`). Accepted orders are **proposed by Gemini, to be confirmed by the CFD lens**:

| # | Family wing (`main` class · stage) | Offered (`Ordinal`) | App's own order | Accepted orders (*proposed by Gemini, to be confirmed by the CFD lens*) | Reason |
|---|---|---|---|---|---|
| 1 | `closing-sheared-ellipse` (`closing-tip` · `8.8 mm` stop) | `section-2d`, `solve-off-drawing` | `section-2d > solve-off-drawing` | `{ [section-2d > solve-off-drawing] }` | `8.8 mm` nose cut exceeds `5.1 mm` tip chord; C-grid fails `71.7°`. |
| 2 | `thickness18` (`thick-section` `18 %` · refused, weight `0.048`) | `edit:thickness-15`, `section-2d` | `edit:thickness-15 > section-2d` | `{ [edit:thickness-15 > section-2d] }` | `18 %` fails face weight; `15 %` restores a proven 3D wing mesh. |
| 3 | `recipe-Elliptical` (`cornered-tip`, `also: thin` · `6.4 mm` stop) | `section-2d`, `solve-off-drawing` | `section-2d > solve-off-drawing` | `{ [section-2d > solve-off-drawing] }` | `6.4 mm` cuts `29 %` of `22.0 mm` thin tip; C-grid fails `70.7°`. |
| 4 | `recipe-LowSweepHighCamber` (`cornered-tip`, `also: thin` · `4.6 mm` stop) | `section-2d`, `solve-off-drawing` | `section-2d > solve-off-drawing` | `{ [section-2d > solve-off-drawing] }` | `4.6 mm` cuts `21 %` of tip chord on an unproven thin outline. |
| 5 | `hard-r37` (`cornered-tip`, `also: thin, winglet` · `4.3 mm` stop) | `section-2d`, `solve-off-drawing` | `section-2d > solve-off-drawing` | `{ [section-2d > solve-off-drawing] }` | `4.3 mm` cuts `39 %` of `10.9 mm` tip; `20.2°` winglet rule applies. |
| 6 | `slope-le0.555` (`cornered-tip` · `5.3 mm` stop) | `section-2d`, `solve-off-drawing` | `section-2d > solve-off-drawing` | `{ [section-2d > solve-off-drawing] }` | Crossing slope `0.55` cuts `5.3 mm` at the nose before mesh checks. |
| 7 | `cap1` (`rounded-cap` · `4.3 mm` cap stop) | `edit:open-tip`, `section-2d`, `solve-off-drawing` | `edit:open-tip > solve-off-drawing > section-2d` | `{ [edit:open-tip > section-2d > solve-off-drawing], [edit:open-tip > solve-off-drawing > section-2d] }` | Open tip meshes 3D at `0.0 mm`; `#2/#3` trade cap vs 3D span load. |
| 8 | `cap2` (`rounded-cap` · `8.6 mm` cap stop) | `edit:open-tip`, `section-2d`, `solve-off-drawing` | `edit:open-tip > solve-off-drawing > section-2d` | `{ [edit:open-tip > section-2d > solve-off-drawing] }` | Open tip meshes 3D at `0.0 mm`; `8.6 mm` missing cap loses to `2D`. |
| 9 | `cap0.25` (`rounded-cap` · passed, `1.1 mm` cap gap) | `edit:open-tip`, `section-2d`, `use-off-drawing` | `use-off-drawing > edit:open-tip > section-2d` | `{ [use-off-drawing > edit:open-tip > section-2d], [edit:open-tip > use-off-drawing > section-2d] }` | Gate-clean 3D mesh at `1.1 mm` or open tip both beat `2D` root. |
| 10 | `recipe-MoustacheSurf` (`cornered-tip` · passed, `0.7 mm` off) | `section-2d`, `use-off-drawing` | `use-off-drawing > section-2d` | `{ [use-off-drawing > section-2d] }` | Gate-clean 3D mesh `< 1.0 mm` off keeps `15.1°` arch and tip loads. |
| 11 | `winglet-45` (`winglet` · held, lean `47°/63°` vs `35°/30°`) | `edit:front-angle-19.2`, `section-2d` | `section-2d > edit:front-angle-19.2` | `{ [section-2d > edit:front-angle-19.2] }` | `19.2°` erases the `45°` winglet; `2D` tests the section first. |
| 12 | `winglet-70` (`steep-winglet` · refused, `3,642` bad faces) | `edit:front-angle-19.2`, `section-2d` | `edit:front-angle-19.2 > section-2d` | `{ [edit:front-angle-19.2 > section-2d] }` | `70°` fails on `3,642` faces; `19.2°` is the only proven 3D path. |
| 13 | `thickness7` (`thin-section` `7 %` · refused, `0` TE/tip layers) | `edit:thickness-9`, `section-2d` | `edit:thickness-9 > section-2d` | `{ [edit:thickness-9 > section-2d] }` | `7 %` collapses layers; `9 %` restores a gate-clean 3D wing mesh. |
| 14 | `chord47.9-t9` (`thin-section` `4.31 mm` tip · refused, `11` faces) | `edit:tip-thickness-5.28`, `section-2d` | `edit:tip-thickness-5.28 > section-2d` | `{ [edit:tip-thickness-5.28 > section-2d] }` | `+0.97 mm` at the tip clears `11` bad faces; `2D` root misses tip. |

- **Baselines scored first (`$0`):** Under the proposed sets, **the app's own order (`MeshCards.Of`) scores `13/14`** (`14/14` `#1` picks; misses only `#2/#3` on `#8` `cap2`; `22/23` across all unique multi-action family wings on `main`), and **sorted echo (`Ordinal` by `id`) scores `11/14`** (`12/14` `#1` picks; misses `#9, #10` and safety anchor `#11`; `18/23` across all `23`).
- **Planted refusals & live budget:** Offline CI refuses `100 %` of planted fixtures (one per `CARD-RANK-*` code, including `mesher:closing-tip` without a shown row and cross-action/false-guard reason IDs) with empty `DisplayText`. `dotnet run --project src/CfdWorkbench.Cli -- assistant eval-card-rank --live --store <scratch> --max-dollars 1.50 --json` runs sequentially with **zero retries**, reserving `HighestRequest(effectiveModelId, promptUtf8Bytes, settings.PerRequestMaxTokens)` — the real wire token limit — in [CouncilPurse](../../src/CfdWorkbench.Core/Assistant/CouncilPurse.cs) before each call and settling via `CouncilSettlement.Of` (`grok-4.7` reserves `$3.11`/call from `500,000` uncounted reasoning tokens and refuses at `$0` under `$1.50`).
- **Blocks the join (exact number):** Any planted fixture accepted; any PII/path leak (`check-proof-pii.py`); `> 0` transport errors; `< 14/14` `Shown`; any wrong `#1` pick on safety anchors `#1, #3, #5, #8, #11`; settled + unsettled spend `> $1.50`; **or live full-order score `< max(appOrder, sortedEcho) + 2`** (must beat **both** baselines by **`>= +2` cards** on the CFD-lens-confirmed suite; against `13/14` today `max + 2 = 15/14`, so the feature is **not joined** unless CFD-lens confirmation revises accepted orders to `appOrder <= 12/14`).

## 6. What a person gains over the card's own order, slices, and exclusions

**Honest gain over `MeshCards.Of` (for the Owner's build decision):** On `main` today, a person gains very little over the card's own order. Eleven of the fourteen real multi-action cards offer only two actions, and `MeshCards.Of` already picks the same `#1` action on `14/14` cards (`13/14` full orders, `22/23` across the whole family) instantly, offline, and at `$0`; its sole miss (`#2` vs `#3` on `cap2`'s `8.6 mm` omitted cap) is fixable by one deterministic threshold check, and every reason sentence is now rendered locally from typed predicates that deterministic code already knows. A paid model call only earns its cost once M2, M4, and step 6 place competing 3D meshers and edits onto the same card (`3–5` real 3D options), so holding this slice until M2 lands is the stronger engineering choice unless the Owner wants the plumbing in place first.

1. **Core:** `MeshCardActions`, `MeshCardReasons`, `MeshCardRankPacket`, `AssistantProposalKind.MeshCardRank`, contract, `ValidateMeshCardRank`, inventory, baseline & planted-refusal tests — `src/CfdWorkbench.Core/CfdRun/MeshCardRanking.cs`, `src/CfdWorkbench.Core/Assistant/{AssistantContracts,AssistantResponseContract,AssistantValidators,AssistantContractInventory}.cs`, `tests/CfdWorkbench.Core.Tests/MeshCardRankingTests.cs`.
2. **Analysis & CLI (reusing `AssistantService`):** `IncludeKnowledge: false`, `CARD-RANK-UNPRICED-MODEL` + real-limit `ReservedDollars`, and `assistant eval-card-rank` (`CouncilPurse`, zero retries, baseline gate) — `src/CfdWorkbench.Analysis/Assistant/AssistantService.cs`, `src/CfdWorkbench.Cli/AssistantVerb.cs`, `tests/CfdWorkbench.{Analysis,Cli}.Tests/MeshCardRank*Tests.cs`.
3. **Desktop & proof:** `AssistantConsentPreviewDialog` (`Accept`/`EditPrompt` hidden, `Try again` re-prepares Step 1 with new `RequestId`, highest-cost line), `RunWorkspaceView` footer, `DESIGN.md` `COPY-*` rows, and receipt — `src/CfdWorkbench.Desktop/Assistant/{AssistantConsentPreviewDialog.axaml,AssistantConsentPreviewDialog.axaml.cs,AssistantCopy.cs}`, `src/CfdWorkbench.Desktop/Run/RunWorkspaceView.{axaml,axaml.cs}`, `DESIGN.md`, `tests/CfdWorkbench.Desktop.Tests/MeshCardRankingDesktopTests.cs`, `docs/proof/failure-card-ranking/README.md`.
**Left out:** Own ranking service; speculative M2/M4 meshers or edits; free prose or prose-policing codes; unpriced models; retries; mutating the card's five parts; storing remarks in `.cfdw.json`; multi-model council loop wiring.

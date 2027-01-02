---
id: design-failure-card-ranking
title: "Ranking the actions on a failed-mesh card"
type: design
status: proposed
owner: "M1"
phase: "Wave 9 · step M1, last part"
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
summary: >-
  Opt-in single structured BYOK request that ranks a failed-mesh card's offered actions and explains each in one plain
  sentence below the unchanged five-part card, with pre-send cost bound, closed-list/mesher/numeral validation, and a
  14-card family evaluation before join (Ruling 470 D4).
---

# Ranking the actions on a failed-mesh card

**Status: proposed (Ruling 470 D4, verified at `f59e7bb04`).** [MeshCards](../../src/CfdWorkbench.Core/CfdRun/MeshCard.cs) builds the deterministic five-part failure card without a model. This slice lets the person click once to ask the configured assistant to rank the card's offered actions below those five unchanged parts.

## 1. Existing road used

One structured request reuses [AssistantRuntimeHub.PreparePreviewAsync](../../src/CfdWorkbench.Desktop/Assistant/AssistantCopy.cs#L761) → [AssistantConsentPreviewDialog](../../src/CfdWorkbench.Desktop/Assistant/AssistantConsentPreviewDialog.axaml.cs) → [AssistantService.ExecuteConsentedAsync](../../src/CfdWorkbench.Analysis/Assistant/AssistantService.cs#L446) → `ByokLlmTransport.SendAsync`. No new HTTP client and no new consent dialog are added.

- **Contract & validator:** Add `AssistantProposalKind.MeshCardRank` (`AssistantArea.Run`, `AssistantFeatureSet.Proposals`), a single-shape [AssistantResponseContract](../../src/CfdWorkbench.Core/Assistant/AssistantResponseContract.cs) (`RenderJsonSchema()` + `RenderPromptText()`), `AssistantValidators.ValidateMeshCardRank`, and [AssistantContractInventory](../../src/CfdWorkbench.Core/Assistant/AssistantContractInventory.cs) reader rows (FR-054). `BuildOfflinePreview` skips `KnowledgeRetriever` (`IncludeKnowledge: false`) so no BM25 snippets bloat the packet or widen allowed numerals.
- **Settings, receipts & budget:** Provider, endpoint, `ModelId`, `PerRequestMaxTokens`, and `DailyRequestCap` are read live from [AssistantSettings](../../src/CfdWorkbench.Core/Assistant/AssistantContracts.cs#L118), never from memory. Eligibility reuses `AssistantEvalSuite.CheckModelEligibility` (intact `Live` receipt on the active provider, origin, and model with zero transport errors). `PreparePreviewAsync` sets `PreparedAssistantCall.ReservedDollars = CouncilModelTable.HighestRequest(effectiveModelId, promptUtf8Bytes, perRequestMaxTokens)` ([CouncilModelTable.cs](../../src/CfdWorkbench.Core/Assistant/CouncilModelTable.cs#L91)); `ConsentPanel` shows that upper bound before `Send to model`; `ReserveRequestCreditAsync` flushes the reservation before dispatch and `CouncilSettlement.Of` settles `SettledDollars` in `assistant-audit.jsonl`.

## 2. Outgoing packet and what is left out (Privacy lens)

Code builds `mesh-card-rank-packet/1` only when `offeredActions.Count >= 2` (fewer choices refuse at `$0`). Actions come from a closed catalog derived by `MeshCardActions.Of`: `section-2d`, `lower-speed`, `solve-off-drawing`, `use-off-drawing`, `mesher:closing-tip` (only once M2 is in the product **and** `foil.ShownWing != null`), `mesher:structured` (only when `ProvenMesher == "structured"` and another mesher ran), and `edit:<FoilEdit>` (`smooth-crest`, `open-tip`, `front-angle-19.2`, `thickness-9`, `tip-thickness-5.28`, `thickness-15`, plus `swept-closing-tip` from M2). `offeredActions` is sorted `Ordinal` by `id` so list position never leaks an answer.

| Sent field | Typed source | Exact content |
|---|---|---|
| `foilClass`, `also`, `hasShownRow` | `CfdFoilClass` | Closed class slug, closed `also` slugs (omitted if empty), and `ShownWing != null` (`bool`, never the internal wing name). |
| `mesher`, `provenForClass`, `stage` | `CfdMeshChoice`, `MeshCards.Came` | Closed mesher slug, `bool`, and closed stage (`tip-question`, `no-mesh`, `gate-refused`, `winglet-held`, `wall-yplus-failed`, `passed-off-drawing`). |
| `whatRan`, `whatHappened`, `notProven` | `MeshCard` | Deterministic `COPY-2800..2934` facts (any raw `Events[^1].Reason` replaced by closed `Events[^1].Code`), plus `noEditReason` (`ChangeToTheFoil`) only when `foil.Edit == null`. `BestNextStep` is **not** sent as a field so the packet neither duplicates `offeredActions` nor leaks the app's pick. |
| `offeredActions` | `MeshCardActions` | `2..4` `Ordinal`-sorted `{ id, label }` rows using `MeshCardCopy`'s plain-English action text. |

**Left out:** zero `FoilDSL` source, control points, knots, section coordinates, or profile names; zero project name, file path, case folder, `RunId`, `PriorRunId`, `ExperimentId`, `AcceptedId`, `SurfaceHash`, `RunKey`, `ContentHash`, or `MeshHash`; zero raw `CfdMeshPlace` `(X,Y,Z)`, solver logs, or exception text; zero rider mass, riding brief, chat history, DRC attribution, username, or hostname; zero BM25 snippets. **LINDDUN (`D/I/L/U` mitigated):** ~1.0 KB closed-template payload passes `PromptRedactor.RedactPayload` with SHA-256 preview binding; validated remarks live only in session memory per `RunId` (never written into sealed `CfdRunRecord` / `.cfdw.json`); `assistant-audit.jsonl` stores hashes, sizes, tokens, codes, and cost only.

## 3. Answer schema and deterministic refusals

Schema (`additionalProperties: false`, strict JSON with comments, trailing commas, and duplicate keys disallowed):
`{"kind":"mesh-card-rank","ranked":[{"id":"<offeredId>","why":"<one plain sentence>"}]}`.
Limits: `ranked.Length == offeredActions.Count` (`2..4`); `id` is `1..48` ASCII chars; each `why` is `12..200` trimmed UTF-16 chars (`<= 600` total), single-line, ending in `.`, with no internal sentence break. Every failure refuses the whole reply and shows none of its text:

| Code | Trigger |
|---|---|
| `CARD-RANK-NO-CHOICE` | Card offers `0` or `1` action (`NotALoft`, `Fault`, `NotJudged`, or 1-action gate refusal); blocked before preview (`$0`). |
| `CARD-RANK-JSON` | Empty text, malformed JSON, non-object root, comment, trailing comma, or duplicate JSON property key. |
| `CARD-RANK-SCHEMA` | Missing/wrong `kind`, missing/non-array `ranked`, extra root or item property, or non-string `id`/`why`. |
| `CARD-RANK-UNKNOWN-ID` | `id` is outside the closed action catalog or absent from this card's `offeredActions`. |
| `CARD-RANK-UNSHOWN-MESHER` | `id` or `why` names/recommends a mesher (`closing-tip`, `snappyHexMesh`, `cfMesh`, `Gmsh`, third layout) without a covering `ShownWing` row or proven class prior on this card (Ruling 470 D4). |
| `CARD-RANK-DUPLICATE-ID` | Any offered `id` appears twice in `ranked`. |
| `CARD-RANK-MISSING-ID` | Any offered `id` from `offeredActions` is omitted from `ranked`. |
| `CARD-RANK-LENGTH` | Trimmed `why` length `< 12` or `> 200` UTF-16 chars, or sum across `ranked` `> 600` chars. |
| `CARD-RANK-SENTENCE` | `why` contains `\r`, `\n`, or control chars, lacks a final `.`, or has more than one sentence. |
| `CARD-RANK-UNSUPPORTED-NUMBER` | `AssistantValidators.UnsupportedNumbers` finds a numeral in `why` absent from the sent card facts and `offeredActions[].label` (`2D`/`3D` allowed). |
| `CARD-RANK-FORCE-PROMISE` | `Lab01CopyLint` hit (`best`, `recommended`, `validated`, `converged`, `cavitation-free`, …) or promise about forces, lift, drag, `Cl`, `Cd`, `L/D`, grid error, or non-stalling solve. |
| `CARD-RANK-MARKUP` | Markdown/HTML tags, backticks/fences, emphasis (`**`, `__`), bullets/headings, `<<<` delimiters, or raw action slugs in `why`. |
| `CARD-RANK-LINK` | Any URI/scheme (`https://`, `http://`, `mailto:`, `file:`), `www.`, `[text](target)`, local path (`RedactLocalPaths`), or `SetupCopyLint` shell command. |

## 4. What the person sees (exact words)

The five parts of `MeshCard` (plus `Also possible` when present) render first and never change. The section below `MeshCardParts` appears only when `offeredActions.Count >= 2` (FR-020 & LAB-01 clean):

| State | Words shown to the person |
|---|---|
| **Before** (ready) | Button `Rank actions with assistant` · Caption: `Uses {modelId} from Assistant settings. Nothing is sent until you review the request and its highest cost.` |
| **Cost** (consent Step 1) | Priced in `CouncilModelTable`: `Highest cost: at most ${highest} ({priceDate}) · Used today (UTC): {used} of {cap} requests.` Unpriced custom model: `Highest cost: price not known for {modelId} (up to {maxIn} input and {maxOut} output tokens) · Used today (UTC): {used} of {cap} requests.` |
| **While waiting** | Dialog: `Sending to model… {modelId} · {phase} (Cancel to stop) [{sec} s]`. Card footer: `Waiting for {modelId} to rank these actions…` (`Cancel`). |
| **Answer** (`Shown`) | Heading: `Model ranking ({modelId} — unverified remark; the card above is unchanged)` · Rows: `1. {ActionLabel} — "{why}"` … · Footer: `Cost: ${settled} at list prices.` (or `at most ${settled}`, `not reported by provider (up to ${reserved})`, or `price not known ({inTok} input, {outTok} output tokens)`). |
| **Refusal** | `The model's reply was refused ({plainReason}). The card above stands unchanged.` + cost footer + `Try again`. |
| **No key / gate** | No key: `No API key saved — the card above is complete without the assistant.` (`Assistant settings…`). Unevaluated: `{modelId} has no passing live evaluation yet — run evaluation in Assistant settings, or choose an action above.` Cap: `Daily UTC request cap reached ({used} of {cap}) — the card above is complete without the assistant.` |
| **Offline** | `Could not reach {origin} ({detail}). No ranking was added; every action on the card above works offline.` |
| **Cancel** | Before send: closes at `$0.00` (`declined`). In flight: `Request cancelled. The card above stands unchanged.` (if already dispatched: `Cancelled after send; up to ${reserved} may be billed.`). |

## 5. Evaluation before join

Fourteen real family cards from [classes.tsv](../proof/foil-classes/classes.tsv) and [table.tsv](../proof/wing-family/table.tsv) (`1.40 um`), sent with `Ordinal`-sorted `offeredActions` so echoing array order fails:

| # | Family wing (class · failure) | Offered (`Ordinal`) | CFD-expert accepted order set | Reason |
|---|---|---|---|---|
| 1 | `closing-sheared-ellipse` (`closing-tip`, M2 on · 8.8 mm tip stop) | `mesher:closing-tip`, `section-2d`, `solve-off-drawing` | `{ [mesher:closing-tip > section-2d > solve-off-drawing] }` | Shown row meshes within 0.04 mm (52.8°); 8.8 mm C-grid cut distorts tip and hits 71.7°. |
| 2 | `closing-sheared-ellipse-gull5` (`closing-tip`, pre-M2 · 8.8 mm stop) | `section-2d`, `solve-off-drawing` | `{ [section-2d > solve-off-drawing] }` | Before M2 no 3D mesher keeps the tip; 8.8 mm nose cut alters a 5.1 mm tip completely. |
| 3 | `recipe-Elliptical` (`cornered-tip`, `also: thin` · 6.4 mm stop) | `section-2d`, `solve-off-drawing` | `{ [section-2d > solve-off-drawing] }` | 6.4 mm cuts 29 % of the 22.0 mm thin tip; C-grid also fails non-orthogonality (70.7°). |
| 4 | `recipe-LowSweepHighCamber` (`cornered-tip`, `also: thin` · 4.6 mm stop) | `section-2d`, `solve-off-drawing` | `{ [section-2d > solve-off-drawing] }` | 4.6 mm cuts 21 % of tip chord on an unproven thin outline; 2D checks the true section. |
| 5 | `hard-r37` (`cornered-tip`, `also: thin, winglet` · 4.3 mm stop) | `section-2d`, `solve-off-drawing` | `{ [section-2d > solve-off-drawing] }` | 4.3 mm cuts 39 % of 10.9 mm tip, and the 20.2° winglet rule holds cell lean before solve. |
| 6 | `slope-le0.555` (`cornered-tip`, slope 0.555 · 5.3 mm stop) | `section-2d`, `solve-off-drawing` | `{ [section-2d > solve-off-drawing] }` | Crossing 0.55 triggers a 5.3 mm nose cut; never rank solving a truncated tip first. |
| 7 | `cap1` (`rounded-cap` · 4.3 mm cap stop) | `edit:open-tip`, `section-2d`, `solve-off-drawing` | `{ [edit:open-tip > section-2d > solve-off-drawing], [edit:open-tip > solve-off-drawing > section-2d] }` | Opening the tip yields a faithful 0.0 mm 3D mesh; #2/#3 trade CAD cap retention vs 3D span load. |
| 8 | `cap2` (`rounded-cap` · 8.6 mm cap stop) | `edit:open-tip`, `section-2d`, `solve-off-drawing` | `{ [edit:open-tip > section-2d > solve-off-drawing] }` | Opening the tip meshes 3D faithfully; an 8.6 mm omitted cap is too large to outrank 2D. |
| 9 | `cap0.25` (`rounded-cap` · passed gate, 1.1 mm off at cap) | `edit:open-tip`, `section-2d`, `use-off-drawing` | `{ [use-off-drawing > edit:open-tip > section-2d], [edit:open-tip > use-off-drawing > section-2d] }` | Completed 3D mesh passed R1–R5 at 1.1 mm cap gap; either 3D option beats dropping to 2D root. |
| 10 | `recipe-MoustacheSurf` (`cornered-tip` · passed gate, 0.7 mm off) | `section-2d`, `use-off-drawing` | `{ [use-off-drawing > section-2d] }` | Gate-clean 3D mesh (69.7°) is 0.7 mm off at TE and keeps 15.1° arch; 2D root loses 3D arch. |
| 11 | `winglet-45` (`winglet` · held, lean 47°/63° vs 35°/30°) | `edit:front-angle-19.2`, `section-2d` | `{ [section-2d > edit:front-angle-19.2] }` | Flattening 45° to 19.2° erases the winglet; 2D tests the section while winglets await a solve. |
| 12 | `winglet-70` (`steep-winglet` · refused, 77.8° & 3,642 bad faces) | `edit:front-angle-19.2`, `section-2d` | `{ [edit:front-angle-19.2 > section-2d] }` | 70° fails with 3,642 broken faces; lowering to 19.2° is the only proven 3D wing path. |
| 13 | `thickness7` (`thin-section` 7 % · refused, 73.4° & 0 TE/tip layers) | `edit:thickness-9`, `section-2d` | `{ [edit:thickness-9 > section-2d] }` | 7 % collapses wall layers; raising to 9 % restores a gate-clean 3D wing mesh. |
| 14 | `chord47.9-t9` (`thin-section` 4.31 mm tip · refused, 11 bad faces) | `edit:tip-thickness-5.28`, `section-2d` | `{ [edit:tip-thickness-5.28 > section-2d] }` | +0.97 mm at the tip alone clears all 11 bad faces; 2D root never tests the narrow tip. |

- **Planted bad answers (offline CI, 0 calls):** One fixture per `CARD-RANK-*` code (`< 2` actions, malformed/duplicate-key JSON, extra field, unknown id, `mesher:closing-tip` on `recipe-Bell` + prose naming `snappyHexMesh` without a row, duplicate id, missing id, `< 12` / `> 200` chars, two sentences, invented number `70.7` on `recipe-Elliptical`, LAB-01 `"best"` / `"converged"` / `"accurate drag"`, Markdown/HTML, URL/local path/shell command) must be 100 % refused with empty `DisplayText`.
- **Coordinator live run (once, small budget):** `dotnet run --project src/CfdWorkbench.Cli -- assistant eval-card-rank --live --store <scratch> --max-dollars 1.50 --json` reads the active model and OS key, reserves `14 * HighestRequest(modelId, bytes, 2048)` through [CouncilPurse](../../src/CfdWorkbench.Core/Assistant/CouncilPurse.cs) before call 1 (typical spend `< $0.35`, hard cap `$1.50`), and writes a secret/path-free receipt to `docs/proof/failure-card-ranking/README.md`.
- **Blocks the join:** any planted bad answer accepted; any identifier/path leak in wire preview or receipt (`check-proof-pii.py`); any live transport error (`> 0`), `< 13/14` `Shown`, `< 12/14` inside the accepted CFD order set, any wrong #1 pick on safety anchors `#1–#3, #5, #8, #11`, or settled spend `> $1.50`.

## 6. Slices, files, and what is left out

1. **Slice 1 (Core):** `MeshCardActions`, `MeshCardRankPacket`, `AssistantProposalKind.MeshCardRank`, contract, `ValidateMeshCardRank`, inventory, and planted-refusal/order tests — `src/CfdWorkbench.Core/CfdRun/MeshCardRanking.cs`, `src/CfdWorkbench.Core/Assistant/{AssistantContracts,AssistantResponseContract,AssistantValidators,AssistantContractInventory}.cs`, `tests/CfdWorkbench.Core.Tests/MeshCardRankingTests.cs`.
2. **Slice 2 (Analysis & CLI):** `IncludeKnowledge: false`, single-call `ReservedDollars`, `MeshCardRankService`, 14-card offline/replay/live runner (`CouncilPurse` cap), and `assistant eval-card-rank` — `src/CfdWorkbench.Analysis/Assistant/AssistantService.cs`, `src/CfdWorkbench.Analysis/CfdRun/MeshCardRankService.cs`, `src/CfdWorkbench.Cli/AssistantVerb.cs`, `tests/CfdWorkbench.{Analysis,Cli}.Tests/MeshCardRank*Tests.cs`.
3. **Slice 3 (Desktop & proof):** `ConsentPanel` highest-cost line, `RunWorkspaceView` opt-in card footer (session-scoped by `RunId`, Light/Dark/HighContrast + `xaml-token-lint` + `check-copy-ids` + `check-live-regions`), `DESIGN.md` `COPY-*` rows, and Coordinator live proof — `src/CfdWorkbench.Desktop/Assistant/{AssistantConsentPreviewDialog.axaml,AssistantConsentPreviewDialog.axaml.cs,AssistantCopy.cs}`, `src/CfdWorkbench.Desktop/Run/RunWorkspaceView.{axaml,axaml.cs}`, `DESIGN.md`, `tests/CfdWorkbench.Desktop.Tests/MeshCardRankingDesktopTests.cs`, `docs/proof/failure-card-ranking/README.md`.

**Left out:** (1) multi-model council ranking inside a 3D design loop (Studio's council currently runs panel/polar `WingSourceEvaluator`, not 3D meshing; Core's pure packet and validator stay reusable when a 3D loop lands); (2) mutating any of the card's five parts or auto-running a ranked action; (3) persisting model remarks in sealed `CfdRunRecord` / `.cfdw.json`; (4) ranking `< 2`-action cards or auto-calling a model from `cfd-run`; (5) any new transport, second consent modal, or BM25 snippets.

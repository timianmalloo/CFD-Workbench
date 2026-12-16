---
id: investigation-studio-refinement-prompt-no-effect
title: "Investigation: Post-seed plain-English geometry refinement prompt has no effect and repeat Run clicks do nothing"
type: investigation
status: resolved
owner: "@timianmalloo"
phase: implement
tags: [studio, cli-shell, geometry-edit, slash-commands, byok, planform, wingtip, return-key, ux]
links:
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
  - { to: architecture-cfd-studio, rel: relates-to }
  - { to: adr-0015-studio-primary-shell-and-durable-envelope, rel: relates-to }
  - { to: design-tip-corner-fillet, rel: relates-to }
  - { to: investigation-rounded-tip-not-applied, rel: relates-to }
  - { to: defect-classes, rel: relates-to }
review-by: "2027-01-13"
summary: >-
  Three verified compound root causes explain why a post-seed natural-language geometry refinement prompt
  ("make the tip chord smaller and more rounded, add more leading edge sweep and straighter trailing edge")
  left seeded revision r1 (7ae9f782) unchanged and why repeated clicks on Run did nothing: (1)
  StudioWorkspaceView.ExecuteCommandAsync routes non-slash text exclusively to Stage-1 brief extraction,
  wired to neither a Tier-0 edit-intent compiler nor BYOK GuidedAssistantService.CadEdit, and silently
  swallows unhandled prompts as Succeeded=true "Recorded design note..."; (2) SubmitCommandInputAsync
  clears CommandInputBox.Text before execution while leaving RunCommandButton enabled as a silent no-op on
  empty input, making Return appear to only record a note rather than auto-run; and (3) neither Studio's
  /edit slash grammar nor BYOK GeometryEdit exposes full planform parity (tip-chord, taper, sweep,
  straighten, dual-rail corner rounding) even though Core FoilDSL 4.3 already certifies all four edits.
  Generalized to UNHANDLED-INTENT-SWALLOWED-AS-NOTE, CLEARED-INPUT-DEAD-SUBMIT-BUTTON, and ten swept
  siblings (S1-S10), with a 4-phase repair plan cleared by independent SRE, Security, and Test Architect
  adversary review.
---

# Investigation: `studio-refinement-prompt-no-effect` — Post-seed plain-English refinement prompt has no effect and repeat `Run` clicks do nothing

> This investigation is resolved; its HTML view was retired on 2026-12-16 to keep the docs under the 100-page cap, and this Markdown file is the whole record.

- **Status:** Root causes verified · **Phases 1–4 implemented & verified** (with Operator Ruling #2: comparative words enter serial inline grilling and auto-run on final `Return`)
- **Severity / tier:** T1. Requested multi-clause geometry refinements silently fail to mutate the active hydrofoil while reporting `Succeeded = true`, and subsequent `↵ Run` clicks fail silently with zero UI feedback. Zero data corruption or `.cfdw.json` loss.
- **Reported by / date:** Operator (`@timianmalloo`), 2026-12-13 (with live Studio screenshot + `/also hitting "return" should auto-run`)
- **Related spec/architecture/design:** [`../specs/cli-centric-cfd-studio.md`](../specs/cli-centric-cfd-studio.md) (§A3.2, §A5, §A6, §A7 `STU-01`/`STU-04`, §B2, §B3, §C3 `offline`, §C5.3) · [`../architecture/cfd-studio.md`](../architecture/cfd-studio.md) (§2, §4) · [`../adr/0015-studio-primary-shell-and-durable-envelope.md`](../adr/0015-studio-primary-shell-and-durable-envelope.md) · [`../design/tip-corner-fillet.md`](../design/tip-corner-fillet.md)

Confidence labels used throughout: **`[Verified]`** (observed directly in source `file:line` and deterministic runtime probe execution), **`[Inferred]`** (reasoned from observed structure), **`[Flagged]`** (open choice for human approval).

---

## Symptom

1. **Turn 1 (worked):** Operator entered a 23-line plain-English wingfoil freeride / wave brief (`90KG rider`, `8kts to 20+ kts`, `cavitation speed ~30kts`, `Limit span to under 950mm`, `AR > 8`, `Area in range of 600-800 cm2`). Studio seeded `wingfoil-freeride` revision `r1 · 7ae9f782` (`800 mm span, 800 cm2, AR 8.00`) and rendered the 3D wing. *(Note: `AR > 8` was omitted from the `Brief targets:` receipt summary and `600-800 cm2` matched `800 cm2` — captured as sibling `S2` below.)*
2. **Turn 2 (failed — zero geometry effect):** Operator entered:
   > `make the tip chord smaller and more rounded, add more leading edge sweep and straighter trailing edge`

   and pressed `Return`. Instead of auto-running a geometry edit (`r1 → r2`), Studio cleared the prompt input, kept `RevisionChip` at `r1 · 7ae9f782`, left the 3D hydrofoil untouched, and printed:
   > `▸ Recorded design note. Use /seed, /edit, /grill, /solve, /slice, /compare, or /verdict for deterministic actions.`
3. **Turns 3+ (failed — dead `↵ Run` clicks & `Return` auto-run expectation):** Seeing `"Recorded design note..."` and zero 3D geometry change, the operator clicked `↵ Run` multiple times expecting it to run the recorded prompt (and added `/also hitting "return" should auto-run`). Clicking `↵ Run` repeatedly produced zero geometry change, zero new transcript entries, and zero status/error messages.

---

## Reproduction

Executed deterministically against the live compiled assemblies in a headless/offscreen Avalonia harness (`scratch/repro-turn2/Program.cs`, `.NET 10.0`, `Release`) driving `StudioWorkspaceView.CommandInput`, `Key.Return` (`KeyDownEvent` + `TextInputEvent`), and `RunCommandButton.Click` under both `HasApiKey = false` and `HasApiKey = true` **`[Verified]`**:

| Step / Probe | Observed Runtime Measurement | Confidence |
|---|---|---|
| Turn 1 exact 23-line brief via `RunCommandButton` / `Key.Return` | Compiles `/seed wingfoil-freeride --max-span 950mm --area 800cm2 --rider-kg 90 --acknowledge-flagged`; commits **`r1 · 7ae9f782`** (`Span = 800.0 mm`, `Area = 800.0 cm2`, `AR = 8.00`, `RootChord = 119.40 mm`, `TipChord = 41.79 mm`, `MinTip = 5.00 mm`, `Corners = (0.00, 0.00, sharp)`, `LE_TipX = 19.40 mm`, `TE_CurveDev = 38.806 mm`); sets `UxState = Candidate` and `OfflineBanner.IsVisible = false`. | **`[Verified]`** |
| Turn 2 (`make the tip chord smaller...`) with `HasApiKey = false` | `CommandInput.Text` wiped to `""`; `Outcome = { Succeeded: true, MutatedGeometry: false, CommandKind: "prompt", ReceiptLine: "Recorded design note..." }`; `SurfaceHash` stays **`7ae9f782`**; `OnStatusReported` count = `0`. | **`[Verified]`** |
| Turn 2 (`make the tip chord smaller...`) with `HasApiKey = true` | **Byte-identical failure**: `GuidedActions.Count = 0` (`0` calls to `GuidedAssistantService` / `StudioOrchestrator`), `Outcome.Succeeded = true`, `MutatedGeometry = false`, `SurfaceHash` stays **`7ae9f782`**. | **`[Verified]`** |
| Clicks 2, 3, 4 on `RunCommandButton` (`↵ Run`) | `RunCommandButton.IsEffectivelyEnabled == true`, yet each click yields `StreamDelta = 0`, `OutcomeCallbacksDelta = 0`, `StatusDelta = 0`, and `TerminalStatus` remains idle (`"Enter run · Shift+Enter newline..."`). | **`[Verified]`** |
| `Return` / `Enter` keyboard probe (`/also` check) | `Key.Return == Key.Enter == 6`; `KeyDown(Key.Return)` (both main keyboard and `PhysicalKey.NumPadEnter`) invokes `SubmitCommandInputAsync()` (`Handled = true`), which on Turn 2 printed `"Recorded design note..."` without running an edit; bare `TextInput("\r")` (IME / touch keyboard commit without `KeyDown` match) inserts raw `"\r"` (`TextLen = 1`) instead of submitting; `Return` while `SlashPalettePopup` is open ignores user-highlighted (`↑`/`↓`) rows. | **`[Verified]`** |
| Core 4-stage geometric sufficiency proof on exact `r1 · 7ae9f782` bytes | Running Stage 1 `AdjustRailSweep("leading", +3.0 deg)` → Stage 2 `ChordDimension.Evaluate("tip-chord", "35.522")` → Stage 3 `AdjustRailSweep("trailing", 0.0 deg, StraightenFactor: 0.85)` → Stage 4 `SetTipCornerShape("radius")` + `SetTipCap("rounded", 1.0)` succeeds with **`GeometryStatus.Certified`** (**`r2 · 085caef6`**): `LE_TipX` sweeps aft `19.40 → 42.25 mm`, `TE_CurveDev` straightens `38.806 → 21.283 mm`, rounded corners commit `(12.00 mm, 8.00 mm)` with `TipFlat = 18.59 mm`, and follow-up `tip-chord` edits remain unlocked (`Certified`). | **`[Verified]`** |

---

## Timeline

- **2026-11-30 (`feat/tip-corner-fillet` & Wave 11–14 Guided Assistant):** `CfdWorkbench.Core` lands `FoilDSL 4.3` `TipCornerMath`, `ChordDimension.Evaluate("tip-chord")`, and `GuidedEditCompiler` (`SetTipCornerRadius`, `SetTipCornerShape`, `SetTipCap`, `SetDrivingDimension`, `AdjustRailSweep` with `SweepDeltaDeg` and `StraightenFactor`), plus BYOK `GuidedAssistantService.CadEdit` wired into Area 2 `GuidedAssistantSidebar`.
- **2026-12-12 (`studio/v2-cli-centric` Waves 1–3):** `spec-cli-centric-cfd-studio.md` specifies unified Studio `/edit` + NL `TypedCadOperation[]` compilation (`§A5`, `§A6`, `§B3`) and honest inline offline prompts on free-text turns (`STU-01`, `§C3`). Wave 1 implements a narrow 5-target `/edit` grammar (`washout|tc|tip|area|span`), Wave 2 implements BYOK only for narrative rewriting (`StudioOrchestrator.PrepareNarrativeAsync`), and Wave 3 (`StudioWorkspaceView.axaml.cs`) stubs non-slash prompts outside grilling to `"Recorded design note..."` (`Succeeded: true`).
- **2026-12-13 (earlier fix `BRIEF-SEED-DROPS-PARSED-CONSTRAINTS`):** `StudioBriefExtractor` is added ahead of `"Recorded design note..."` in `StudioWorkspaceView.ExecuteCommandAsync` (`lines 544–597`), covering Stage-1 `FoilReq 2.0` brief & `/seed` extraction (allowing Turn 1 to seed `r1 · 7ae9f782`), while leaving post-seed geometry refinement prompts falling through to `lines 599–605`.
- **2026-12-13 (live smoke test):** Operator seeds `r1 · 7ae9f782` on Turn 1, types the 4-clause planform/tip refinement on Turn 2, hits `Return`, sees `"Recorded design note..."` with zero foil mutation, and clicks `↵ Run` multiple times with zero effect.

---

## System map

```mermaid
flowchart TD
    UserKey["User types Turn 2 prompt in CommandInputBox<br/>Presses Return (Key.Enter == Key.Return) or clicks ↵ Run"] --> Submit["StudioWorkspaceView.SubmitCommandInputAsync<br/>(StudioWorkspaceView.axaml.cs:1744)"]
    Submit -->|"1. Unconditionally wipes CommandInputBox.Text = '' (line 1752)<br/>before knowing if command ran or refused"| Exec["StudioWorkspaceView.ExecuteCommandAsync<br/>(StudioWorkspaceView.axaml.cs:525)"]

    Exec -->|"Empty text on repeat ↵ Run clicks 2..N"| SilentEmpty["lines 530-531: returns Succeeded=false 'empty'<br/>Caller discards return value · 0 stream rows · 0 status updates"]
    Exec -->|"Non-slash text in UxState.Candidate"| BriefExt["StudioBriefExtractor.ExtractFromPlainText<br/>(StudioBriefExtractor.cs:109 — Stage-1 FoilReq 2.0 slots only)"]

    BriefExt -->|"MatchedAnyField=false, RequestsImmediateSeed=false"| Swallow["lines 599-605: Succeeded=true, MutatedGeometry=false<br/>'Recorded design note. Use /seed, /edit...'<br/>OfflineBanner hidden by Turn 1 SetUxState(Candidate)"]

    Swallow -.->|"MISSING SEAM A (Tier-0)"| MissingT0["No StudioEditIntentExtractor -> AssistantEditPlanner / ChordDimension<br/>& /edit lacks tip-chord, taper, ar, tip round, sweep, straighten"]
    Swallow -.->|"MISSING SEAM B (Tier-2 BYOK)"| MissingT2["Zero call to controller.AssistantComponent.Guided.PrepareAsync(CadEdit)<br/>& GeometryEdit schema lacks SetChordDimension (tip-chord)"]
```

- **Stocks:** `AuthoringSession` (`FoilDSL 4.3` accepted revisions, stuck at `r1 · 7ae9f782`), `CommandInputBox.Text` (prematurely drained to `""`), `terminalHistory` (holds submitted string, hidden unless user presses `↑`), `streamEntries` (accumulates 1 deceptive `"Recorded design note..."` receipt).
- **Broken Feedback Loops:**
  1. *False-positive acknowledgement loop:* `ExecuteCommandAsync` returns `Succeeded: true` with `"Recorded design note..."`, which reads to the operator as *"staged note — press Run to execute"* while hiding `OfflineBanner`.
  2. *Drained-buffer dead-button loop:* Because `SubmitCommandInputAsync` already cleared `CommandInputBox.Text` on `Return`, every subsequent click on the still-enabled `↵ Run` button hits the silent early return at `lines 530–531`, giving zero visual feedback.

---

## Hypotheses considered

**RCA Method Selected:** **Fault Tree + Events-and-Causal-Factors** (compound interaction between non-slash prompt routing, premature input clearing + silent empty submit, and command/contract vocabulary coverage across `Desktop`, `Analysis`, and `Core`).

| Hypothesis | Predicts we'd see… | Evidence for | Evidence against | Verdict |
|---|---|---|---|---|
| **H1 (`RC-1`): Post-seed free-text prompts are routed only to `StudioBriefExtractor` and swallowed into a `Succeeded: true` `"Recorded design note..."` fallback, with neither Tier-0 NL edit extraction nor BYOK `CadEdit` wired.** | Both `HasApiKey=false` and `HasApiKey=true` emit `"Recorded design note..."` with `GuidedActions=0` and `SurfaceHash` unchanged (`7ae9f782`). | `StudioWorkspaceView.axaml.cs:536-605`; `ReproTurn2` measured `GuidedActions=0` under both `HasApiKey=false` and `HasApiKey=true`. | None. | **Confirmed (`[Verified]`)** |
| **H2 (`RC-2`): `SubmitCommandInputAsync` clears `CommandInputBox.Text` unconditionally before execution, and `RunCommandButton` stays enabled while `ExecuteCommandAsync("")` returns silently with zero UI feedback.** | Screenshot shows 1 transcript entry + empty input box; clicks 2..4 on `↵ Run` produce `StreamDelta=0, StatusDelta=0`; `"Recorded design note..."` makes `Return` look like note-staging rather than auto-run. | `StudioWorkspaceView.axaml.cs:530-531, 1472, 1744-1764`; `ReproTurn2` clicks 2..4 measured `0` stream/status deltas. | None. | **Confirmed (`[Verified]`)** |
| **H3 (`RC-3`): Even deterministic `/edit` and BYOK `GeometryEdit` lack complete vocabulary/ordering for the 4 requested edits (`tip-chord`, `more rounded`, `LE sweep`, `TE straighten`), despite `Core` having all 4 primitives.** | `/edit tip-chord`, `/edit taper`, `/edit tip round`, `/edit sweep`, `/edit straighten` fail `Parse`; `/edit tip 6mm --rail both` drops trailing rail; `DrivingDimension` lacks `TipChord`. | `StudioSlashCommandParser.cs:276-323, 775`; `GuidedAssistantContracts.cs:16-21`; `ReproTurn2` verified all 5 parse failures + trailing-rail drop + `Core` 4-stage `Certified` success (`085caef6`). | None. | **Confirmed (`[Verified]`)** |
| **H4: `Key.Return` and `Key.Enter` have distinct enum values in Avalonia so pressing physical `Return` failed to fire `OnCommandInputKeyDown`.** | `Key.Return != Key.Enter`, leaving text still inside `CommandInputBox` in the screenshot. | Some Desktop files write `Key.Enter or Key.Return`; bare `TextInput("\r")` (IME) and `SlashPalettePopup` selection are real edge cases. | `Key.Enter == Key.Return == 6` in Avalonia 11.3.14 (`ReproTurn2` verified); screenshot shows `CommandInputBox` was cleared and Turn 2 logged once, proving `Return` *did* fire `SubmitCommandInputAsync`. | **Ruled out as primary cause (`[Verified]`); 2 keyboard edge cases folded into Phase 2** |
| **H5: Missing BYOK API key on the operator's machine is the sole cause.** | Configuring a BYOK API key causes Studio to invoke `GuidedAssistantService.CadEdit`. | Operator screenshot runs offline/local revision `r1`. | `ReproTurn2` (`HasApiKey=true`) proved `GuidedActions=0`; `StudioWorkspaceView.axaml.cs` has zero calls to `Guided.PrepareAsync` / `SendCadEditAsync`. | **Ruled out (`[Verified]`)** |
| **H6: `SplitBatchCommands` shattered Turn 2 across commas/conjunctions or `WorkbenchController.IsAnalysis` blocked the edit.** | Multiple partial turns in transcript or an analysis-lock refusal message. | None. | `SplitBatchCommands` (`StudioSlashCommandParser.cs:118-119`) returns `[normalized.Trim()]` (`Count == 1`); `ExecuteGeometryEditCommandAsync` (`line 841`) auto-toggles `IsAnalysis` off and was never reached. | **Ruled out (`[Verified]`)** |
| **H7: `StudioFlowViewportControl` failed to redraw `CandidateSurface` after `AuthoringSession` mutated.** | `RevisionChip` advances to `r2` while 3D viewport stays stale. | Prior defect `CANDIDATE-VIEWPORT-REQUIRES-SOLVER-BUNDLE` existed before recent fix. | Screenshot shows `RevisionChip` still at `r1 · 7ae9f782`; `SurfaceHash` did not change. | **Ruled out (`[Verified]`)** |

---

## Verified root cause

Three compound structural defects are jointly **necessary and sufficient** to produce the full observed failure **`[Verified]`**:

1. **`RC-1` — Silent Catch-All Swallow of Post-Seed Natural-Language Refinement Turns (`StudioWorkspaceView.axaml.cs:536–606`):**
   - `ExecuteCommandAsync` passes non-slash turns outside `Grilling`/`CfdGrilling` only to `StudioBriefExtractor.ExtractFromPlainText` (`line 544`), which extracts Stage-1 `FoilReq 2.0` brief targets and knows nothing about planform/section/tip edits on an open wing.
   - Neither a Tier-0 deterministic edit-intent compiler nor Tier-2 BYOK `controller.AssistantComponent.Guided.PrepareAsync(GuidedAssistantService.CadEdit(...))` is wired anywhere in `StudioWorkspaceView.axaml.cs` (`0` guided calls even when `HasApiKey == true`).
   - Instead of executing an edit, invoking BYOK `CadEdit`, or failing closed with an honest offline/syntax refusal (`spec-cli-centric-cfd-studio.md` `STU-01` & `§C3 offline`), `lines 599–605` return `Succeeded: true, MutatedGeometry: false` with `"Recorded design note..."` after Turn 1's `SetUxState(StudioUxState.Candidate)` (`line 827`) already hid `OfflineBanner`.
   - *Necessary & sufficient:* Present, every post-seed plain-English geometry refinement prompt leaves `AuthoringSession` untouched (`7ae9f782`) while claiming `Succeeded: true`. Removing the catch-all and routing through Tier-0 edit extraction (with BYOK `CadEdit` fallback / honest offline refusal) eliminates the silent swallow.

2. **`RC-2` — Premature Prompt Clearing + Permanently Enabled Silent Dead `↵ Run` Button (`StudioWorkspaceView.axaml.cs:530–531, 1472, 1744–1764`):**
   - When the user presses `Return`, `SubmitCommandInputAsync` (`line 1752`) wipes `CommandInputBox.Text = ""` *before* `ExecuteCommandAsync(text)` runs, destroying the draft even when zero domain action occurred, and prints `"Recorded design note..."` — making `Return` appear to have merely recorded a note rather than auto-running it.
   - `RunCommandButton` (`↵ Run`, `StudioWorkspaceView.axaml:358–361`) stays enabled when `CommandInputBox.Text` is empty, and `ExecuteCommandAsync("")` (`lines 530–531`) returns an unlogged `StudioCommandOutcome(false, false, "empty", ...)` that `SubmitCommandInputAsync` (`line 1761`) discards without updating `TerminalStatusText`, `StreamEntries`, or `OnStatusReported`.
   - *Necessary & sufficient:* Explains why the screenshot contains exactly one Turn 2 transcript row with an empty composer and why clicking `↵ Run` multiple times produced zero visible response (`StreamDelta = 0, StatusDelta = 0`).

3. **`RC-3` — Outer Command & BYOK Schema Vocabulary / Ordering Gap Over Complete `Core` Primitives (`StudioSlashCommandParser.cs:276–323, 775`; `GuidedAssistantContracts.cs:16–21`):**
   - `CfdWorkbench.Core` already implements deterministic `GeometryStatus.Certified` primitives for all four clauses in Turn 2 (`ChordDimension.Evaluate("tip-chord")`, `SetTipCornerShape("radius"|"round")` / `SetTipCornerRadius` + `SetTipCap("rounded")`, and `GuidedEditCompiler.SweepBytes` with `SweepDeltaDeg` and `StraightenFactor`).
   - However: (a) `/edit` rejects `tip-chord`, `root-chord`, `taper`, `ar`, `tip round|radius|sharp`, `sweep`, and `straighten`, and `ExecuteTipCornerEdit` (`line 775`) silently drops the trailing corner when `--rail both` is supplied; (b) BYOK `GeometryEdit` (`DrivingDimension`) omits `TipChord` / `RootChord` (`SetChordDimension`) and `GuidedAssistantService.CadEdit` (`GuidedAssistantService.cs:87–89`) passes `SharedContextText: null` (leaving a model blind to current `tip_chord` / `span`); and (c) multi-clause planform edits require a **Canonical 4-Stage Geometric Execution Order** (`1. Rail Sweep → 2. Driving/Chord Dimensions + AdmitRailEdit → 3. Rail Straightening → 4. Tip Corners & Tip Cap`, using `"radius"` rather than `"round"` for comparative `"more rounded"` so `tip-chord` is neither overwritten to `5.00 mm` nor locked with `DSL-LOCK`).

---

## Causes ruled out

- **`Key.Return` vs `Key.Enter` enum mismatch as the primary Turn-2 failure (`H4`):** Verified `Key.Enter == Key.Return == 6` in Avalonia 11.3.14; Turn 2 appeared in the screenshot transcript and cleared `CommandInputBox`, proving `Return` fired `SubmitCommandInputAsync()`. (Two genuine `Return` edge cases — IME `TextInput("\r")` newline insertion and `SlashPalettePopup` arrow-selected `Return` — were discovered during the probe and included in Phase 2.)
- **Missing BYOK API key alone (`H5`):** Verified `StudioWorkspaceView` makes `0` calls to `GuidedAssistantService` even when `HasApiKey == true`.
- **Multi-line batch splitting or `IsAnalysis` mode lock (`H6`):** Verified `SplitBatchCommands` keeps non-slash input as a single string and `ExecuteGeometryEditCommandAsync` was never entered.
- **3D viewport candidate rendering regression (`H7`):** Verified `SurfaceHash` remained `7ae9f782`; no new revision was committed for the viewport to render.

---

## Specific fix(es) for this instance

- **Fix:**
  1. **Tier-0 Planform Vocabulary & All-or-Nothing 4-Stage NL Refinement Compiler (`Core.Studio`):** Expand `/edit` to cover `tip-chord`, `root-chord`, `taper`, `ar`, `tip sharp|radius|round|<mm>` (fixing `--rail both` to round both rails atomically), `sweep`, and `straighten` (honoring `IsDelta` and `GuidedEditCompiler.AdmitRailEdit`), and add pure zero-I/O `StudioEditIntentExtractor` executing recognized multi-clause plain-English refinements immediately on `Return` / `↵ Run` in the **Canonical 4-Stage Order** (`Sweep → Chord/Dimension → Straighten → Corners/Cap`), echoing the exact compiled `/edit` batch and before→after metrics (`§C5.3`).
  2. **Honest `Return` Auto-Run & Non-Silent `↵ Run` Lifecycle (`Desktop.Studio`):** Remove the `Succeeded: true` `"Recorded design note..."` catch-all. Unmodified `Return` (`Key.Return`/`Key.Enter`/`NumPadEnter` and bare single-newline `TextInput`) auto-runs immediately; when a free-text prompt cannot be resolved deterministically and BYOK is unavailable, fail closed (`Succeeded: false`), **preserve `CommandInputBox.Text`**, surface actionable `/edit` examples + `Configure assistant` (`Action? OnConfigureAssistant` → `view.settings`), and make `↵ Run` on an empty prompt emit explicit status guidance instead of a silent no-op.
  3. **Sanctioned BYOK `CadEdit` Fallback + `SetChordDimension` (`Core.Assistant`, `Analysis`, `Desktop.Studio`):** Add typed `SetChordDimension` (`root-chord` | `tip-chord`) to `GeometryEditOpKind` / `AssistantResponseContract`, pass scalar-only `LiveContext` + `AdmittedMySectionIds` + full `RedactionContext` to `GuidedAssistantService.CadEdit`, and wire `StudioWorkspaceView`'s unresolved free-text path through an inline `Classes="cli-inline-gate"` `AI-04` byte-exact consent block (auto-focusing **Send** so `Return → Return` runs keyboard-first without bypassing pre-transmit consent).
- **Why systemic (not a band-aid):** Eliminates the silent catch-all note sink across all post-seed prompts, aligns Tier-0 `/edit`, Tier-0 NL extraction, and Tier-2 BYOK `GeometryEdit` onto the same canonical 4-stage `AuthoringSession` transaction pipeline, and pairs the fix with an authoritative-state AST perturbation gate (`Phase 4`).
- **Blast radius & rollback:** Scoped to `Core/Studio/*`, `Core/Assistant/*`, `Analysis/Assistant/GuidedAssistantService.cs`, `Desktop/Studio/StudioWorkspaceView.axaml(.cs)`, `Desktop/Shell/ShellHost.cs`, and `Cli/StudioVerb.cs`. Does not alter `.cfdw.json` schema (`Envelope.Studio` remains backward-compatible) or `FoilDSL 4.3` storage rules. Clean per-phase `git revert` rollback.
- **Failing-first regression tests (all observed RED on current code via `ReproTurn2`):**
  1. `StudioDesktop_PostSeedPlainEnglishPlanformRefinement_AutoRunsOnReturnAndCommitsCertifiedR2`: seeds `r1 · 7ae9f782` from the 23-line brief, types Turn 2 into `CommandInput`, dispatches `Key.Return` (`KeyDownEvent`), and asserts `RevisionOrdinal == 2`, `TipFlatEdgeMeters < 41.79 mm`, `LE_TipX > 19.40 mm`, `TE_CurveDev < 38.806 mm`, `TipCornerShape == "radius"`, and echoed `/edit` receipt (RED today: `RevisionOrdinal` stays `1`, prints `"Recorded design note..."`).
  2. `StudioDesktop_UnresolvedPromptAndEmptyRunButton_PreserveDraftAndSurfaceExplicitFeedback`: submits an unrecognized prompt via `RunCommandButton.Click` without BYOK, asserting `Succeeded == false`, `CommandInput.Text` preserved, and `Configure assistant` surfaced; clears input and clicks `RunCommandButton` asserting non-idle empty-prompt guidance in `TerminalStatus` + `OnStatusReported` (RED today: `Succeeded == true`, `CommandInput.Text == ""`, `StatusCount == 0`).
  3. `StudioCore_SlashEditPlanformParity_DualRailTipSweepStraightenAndTipChord`: asserts `/edit tip 6mm --rail both` sets both `Leading == 6.0 mm` and `Trailing == 6.0 mm`, and `/edit tip-chord`, `/edit taper`, `/edit sweep`, `/edit straighten`, `/edit span +20mm` commit `Certified` geometry (RED today: trailing corner `0.0 mm`, parse refusals, `/edit span +20mm` sets `20 mm`).

---

## Generalization — the failure class

- **Failure classes named:**
  1. **`UNHANDLED-INTENT-SWALLOWED-AS-NOTE` (new):** An interactive command/prompt dispatcher routes free-text input through a partial recognizer (covering only initial setup/brief slots) and terminates in a catch-all branch that records unhandled user imperatives as an inert `"note"` with `Succeeded = true` instead of executing them, forwarding to the configured assistant tier, or failing closed with an actionable refusal.
  2. **`CLEARED-INPUT-DEAD-SUBMIT-BUTTON` (new):** A composer clears the user's input text *before* verifying that submission executed or was admitted, while leaving its submit/`Run` button visually enabled as a silent early-return no-op on empty input.
  3. **`ACCEPTED-FIELD-NEVER-CONSUMED` (recurrence of `docs/investigations/rounded-tip-not-applied.md` Class A on `StudioSlashCommand`):** A command parser validates and populates typed AST properties/flags (`--rail both`, `Edit.IsDelta`, `Solve.PointCount`, `Solve.PressureArm`, `Compare.BaseRevision/ComparedRevision`, `Flow.Field = wake|vcrit`, `/solve status`) that downstream executors silently ignore or collapse to a default.
- **Broader systemic solution:**
  - **No `Succeeded = true` catch-all on user imperatives:** Every Studio submission must either (a) mutate or query authoritative domain/view state, (b) enter an explicit clarification/consent gate, or (c) fail closed (`Succeeded = false`) preserving user input text and naming valid commands / assistant configuration.
  - **Authoritative-state AST perturbation contract test (`Phase 4`):** Extend the `AssistantContractInventory` / perturbation discipline to `StudioSlashCommand`: every parameter of every slash command variant must measurably change authoritative domain or view state (`SurfaceHash`/bytes, `SimReqDocument`, `FlowViewport` flags, `TableComparisonRows`) or return a typed refusal — never passing on `ReceiptLine` text difference alone.
- **`simplify:` and `assume:` marker harvest (`CI9`):**
  - Harvested all 63 `simplify:` / `assume:` markers across `src/**` and `tests/**`.
  - Relevant markers inspected: `StudioContracts.cs:193` (`0..1 StudioSessionRecord <= 250 turns` — within ceiling), `FoilReq2Parser.cs:1161,1175,1181` (P1 beam screening ratios — superseded at P2 by 20-element `StiffnessSizingEngine`), `FlowArtifactExtractor.cs:521,593` (post-solve flow sampling — not on pre-solve edit path), and **`AssistantComponent.cs:89`** (`// simplify: the Desktop passes no physics probe, so a guided preview reads "Not evaluated"... Upgrade trigger: a synchronous local physics tier the host can run on candidate bytes` — relevant to Phase 3 BYOK `CadEdit` preview in Studio, which already has `StudioOrchestrator.EvaluateLocal`!). Notably, `StudioWorkspaceView.axaml.cs:599–605` ("Recorded design note...") and `StudioSlashCommandParser.cs:775` (`rail == "both" ? "leading" : rail`) were **unmarked shortcuts** (violating `L5`/`NG4`), confirming why automated AST perturbation and non-swallow controls are required.

### Codebase Sibling Sweep

| Candidate sibling (where) | Same class because… | Verdict | Evidence |
|---|---|---|---|
| **`S1`:** `StudioBriefExtractor.SeedIntentRegex` + `StudioWorkspaceView.ExecuteCommandAsync` (`StudioBriefExtractor.cs:33-35`, `StudioWorkspaceView.axaml.cs:553`) | Matches `\bmake\b...\b(?:foil\|wing)\b` (`"make the foil tip chord smaller"`) → `RequestsImmediateSeed = true`, destructively re-seeding over an open edited wing! | **Confirmed (`[Verified]`)** | `ReproTurn2` measured `RequestsImmediateSeed = true` on `"make the foil tip chord smaller and rounder"`. |
| **`S2`:** `StudioBriefExtractor` comparator & range regexes (`StudioBriefExtractor.cs:61-71, 191-234`) | `AspectRatioRegex` & `RootThicknessRegex` omit `>`/`>=`/`<`/`<=` (dropping Turn 1's `AR > 8`), and `AreaRegex` matches `800 cm2` in `600-800 cm2` instead of midpoint `700 cm2` (note `FoilReq2Parser.cs:810` requires normalizing `>`/`<` to `>=`/`<=`). | **Confirmed (`[Verified]`)** | Turn 1 screenshot & `ReproTurn2` omitted `AR` from `Brief targets:` and compiled `--area 800cm2`. |
| **`S3`:** `StudioEditExecutor.ExecuteTipCornerEdit` `--rail both` (`StudioSlashCommandParser.cs:308, 775`) | `ParseEdit` admits `--rail both`; `ExecuteTipCornerEdit` sets `effectiveRail = rail == "both" ? "leading" : rail`, silently dropping trailing corner (`ACCEPTED-FIELD-NEVER-CONSUMED`). | **Confirmed (`[Verified]`)** | `ReproTurn2` `/edit tip 6mm --rail both` produced `StoredLE = 6.00 mm, StoredTE = 0.00 mm` with `Succeeded = true`. |
| **`S4`:** `StudioSlashCommand.Solve.PointCount` & `PressureArm` (`StudioSlashCommandParser.cs:43-44, 390-400`) | `--points <1..3>` and `--arm <cpu\|gpu>` are parsed and validated, with zero readers anywhere in `src/` (`ACCEPTED-FIELD-NEVER-CONSUMED`). | **Confirmed (`[Verified]`)** | Repo-wide `git grep` confirmed zero consumers outside `StudioSlashCommandParser.cs`. |
| **`S5`:** `StudioWorkspaceView.ExecuteCompareCommand` (`StudioWorkspaceView.axaml.cs:1017-1028`) | `/compare r1 r2` interpolates `r1`/`r2` into `ReceiptLine` while `RefreshTableSurface()` renders only the active single revision (`ACCEPTED-FIELD-NEVER-CONSUMED`). | **Confirmed (`[Verified]`)** | Direct inspection of `ExecuteCompareCommand` and `RefreshTableSurface` (`lines 2283-2377`). |
| **`S6`:** `StudioOrchestrator.PrepareNarrativeAsync` / `SendNarrativeAsync` (`StudioOrchestrator.cs:604-662`) | BYOK consent-gated narrative enrichment exists in `Analysis.Studio` and tests, with zero callers in `StudioWorkspaceView.axaml.cs`. | **Confirmed (`[Verified]`)** | Repo-wide `git grep` found callers only in `StudioAnalysisTests.cs`. |
| **`S7`:** `StudioSlashCommand.Edit` ignored `--rail`/`--sweep` on `washout\|tc\|area\|span` (`S7a`) and ignored `IsDelta` (`+`/`-`) on `span\|area\|tip` (`S7b`) (`StudioSlashCommandParser.cs:294-322, 597-604, 756, 830`) | Parser accepts flags/signs that executors drop: `/edit span 920mm --rail trailing` drops `--rail`, and `/edit span +20mm` sets total span to `20 mm` instead of adding `20 mm`! | **Confirmed (`[Verified]`)** | Direct inspection of `ParseEdit`, `ExecuteTipCornerEdit`, and `ExecuteDrivingDimensionEdit`. |
| **`S8`:** `StudioSlashCommandParser.ParseTweak` (`StudioSlashCommandParser.cs:340-367, 879`) | Ignores trailing tokens unless `tokens[3] == "--rail"`, skips rail enum validation (coercing invalid rails to `"leading"`), and omits `/tweak` from `SlashCatalog`. | **Confirmed (`[Verified]`)** | Direct inspection of `ParseTweak` and `ExecuteSweepEdit`. |
| **`S9`:** `StudioWorkspaceView.ExecuteFlowCommand` (`StudioWorkspaceView.axaml.cs:978-996`) | `ParseFlow` accepts `cp\|vcrit\|shear\|wake`, yet `ExecuteFlowCommand` maps both `wake` and `vcrit` to `SurfaceCp` without toggling streamlines/vortex or `V_crit` mode, and `y+` lacks `/flow yplus`. | **Confirmed (`[Verified]`)** | Direct inspection of `ExecuteFlowCommand` (`lines 980-985`). |
| **`S10`:** `StudioWorkspaceView.ExecuteSolveCommand` on `/solve status` (`StudioSlashCommandParser.cs:379`, `StudioWorkspaceView.axaml.cs:957-976`) | `ParseSolve` admits `status`, which falls into `StartSimReqGrill` in `ExecuteSolveCommand`, wiping `activeSimReqStep` back to Question 1 instead of reporting status! | **Confirmed (`[Verified]`)** | Direct inspection of `ExecuteSolveCommand` (`lines 959-975`). |
| **`R1`:** `NotebookWorkspaceView.SubmitPromptAsync` draft preservation (`NotebookWorkspaceView.axaml.cs:450, 561`) | Checked for premature `PromptInputBox.Text = ""` clearing before execution. | **Ruled out (`[Verified]`)** | `NotebookWorkspaceView` clears `PromptInputBox.Text` only *after* decomposition or synthesis succeeds. |
| **`R2`:** `StudioWorkspaceView` Stage 1 (`/grill`) & Stage 2 (`/solve`) free-text replies (`StudioWorkspaceView.axaml.cs:539-542, 1030-1126`) | Checked whether free-text answers during active grilling are swallowed as notes. | **Ruled out (`[Verified]`)** | Both route to `HandleStage1CustomAnswer` / `HandleStage2Answer` and mutate `activeFoilReq` / `activeSimReqStep`. |
| **`R3`:** `Cli/StudioVerb.cs` free-text handling (`StudioVerb.cs:80-89, 112-158`) | Checked whether CLI `studio cmd --exec "<free-text>"` silently succeeds like Desktop. | **Ruled out (`[Verified]`)** | `StudioVerb.cs` fails closed (`exit 2`, `STU-CMD-SYNTAX`) rather than reporting `succeeded: true` (Phase 1 can optionally expose explicit NL edit flag or keep `cmd` deterministic). |

---

## Phased repair plan

Each phase is a self-contained, independently deployable vertical slice of **code + red-first tests**, respecting all repository floors (`store_subset.py` zero-I/O `Core`, `ArchitectureTests`, `0` C# `event`s, `0` 4-sided CLI `Border`s, `0` new `AutomationProperties.LiveSetting`, `0` new theme brushes, `0` `Math.PI / 180` sites, `LAB-01` & `FR-020` copy hygiene, and `SEC-1..SEC-6` BYOK security invariants).

| Phase | Repair item (code + tests) | Failure mode it eliminates | Validation | Depends on |
|---|---|---|---|---|
| **1** | **Core Planform Slash Parity, Canonical 4-Stage NL Refinement Compiler, & `S1`/`S2`/`S3`/`S7`/`S8` Fixes** (`Core/Studio/StudioSlashCommandParser.cs`, new pure zero-I/O `Core/Studio/StudioEditIntentExtractor.cs`, `Core/Studio/StudioBriefExtractor.cs`, `Core/Assistant/GuidedEditCompiler.cs` + `StudioCoreTests.cs` & `StudioCliTests.cs`):<br>• Add `/edit` targets `tip-chord`, `root-chord` (via `ChordDimension.Evaluate` wrapped in `GuidedEditCompiler.AdmitRailEdit`), `taper`, `ar`, `tip sharp\|radius\|round\|<mm>` (applying **both** rails on `--rail both`, fixing `S3`), `sweep` (`--rail leading\|trailing`), and `straighten` / `--straighten <0..1\|%>`; honor `IsDelta` (`+`/`-`) across `span`, `area`, `tip`, `tip-chord`, `root-chord` (`S7b`); reject inapplicable `--rail`/`--sweep` flags (`S7a`, updating `StudioCoreTests.cs:395` positive continuation fixture to `/edit tip 18mm \ --rail trailing`); validate `/tweak` flags (`S8`).<br>• Implement `StudioEditIntentExtractor` with **all-or-nothing clause segmentation** (`\n`, `,`, `;`, `and`, `then`), mapping comparative `"more rounded"` on sharp corners to `SetTipCornerShape("radius")` + `SetTipCap("rounded")`, executing multi-op plans in the **Canonical 4-Stage Order** (`1. Sweep → 2. Driving/Chord Dimensions → 3. Straighten → 4. Corners/Cap`), and echoing compiled `/edit` commands + before→after metrics without `@stated` on unstated deltas (`§C5.3`, `NG1`).<br>• Guard `S1` (tighten `SeedIntentRegex` + require explicit new-wing/reset phrasing when a wing is open) and fix `S2` (`>=`/`<=` normalized comparators + `<min>-<max>` range midpoints on AR, area, and `t/c`). | `RC-3` (Tier-0 vocabulary & ordering deadlock), `S1` (destructive re-seed on `"make the foil..."`), `S2` (dropped `AR > 8` & area range), `S3` (`--rail both` trailing drop), `S7`, `S8`. | Red-first `StudioCoreTests` & `StudioCliTests` (exact Turn 1 + Turn 2 4-clause transformation `7ae9f782 → Certified r2`, `--rail both`, `IsDelta`, partial-clause refusal, `store_subset.py`). | Human approval of this report |
| **2** | **Studio `Return` Auto-Run, Honest Refusal/Offline Lifecycle, Non-Silent `↵ Run`, & View Siblings (`RC-1`, `RC-2`, `S4`, `S5`, `S9`, `S10`)** (`Desktop/Studio/StudioWorkspaceView.axaml(.cs)`, `Desktop/Studio/StudioCopy.cs`, `Desktop/Shell/ShellHost.cs` + `StudioDesktopTests.cs`):<br>• Route post-seed non-slash turns through `StudioEditIntentExtractor` so pressing **`Return`** (`Key.Return`/`Key.Enter`/`NumPadEnter`) or clicking `↵ Run` **auto-runs immediately** and updates the 3D wing.<br>• Delete the `Succeeded: true` `"Recorded design note..."` catch-all: when unresolved and BYOK is not `GuidedReady`, fail closed (`Succeeded: false`), **preserve `CommandInputBox.Text`** (keeping `terminalHistory` recall intact and updating `StudioDesktopTests.cs:662-689`), surface `/edit` syntax examples + `Configure assistant` via `Action? OnConfigureAssistant` (`0` C# `event`s) wired in `ShellHost.EnsureStudioView()` → `RunCommand("view.settings")`, and invoke `OnStatusReported`.<br>• Harden `Return` & `↵ Run`: guard async re-entrancy (`isSubmittingCommand`); intercept bare single-newline `TextInput` (`"\r"`/`"\n"`/`"\r\n"` without `Shift`/`Alt`/`\`) for IME/touch `Return` without breaking multi-line paste; track `paletteNavigatedByUser` so `↑`/`↓` + `Return` completes selected `/` palette items without clobbering bare `/seed` or `/grill`; make `↵ Run` / `Return` on empty input surface explicit empty-prompt status guidance.<br>• Wire `S4` (`Solve.PointCount` & `PressureArm` into `StudioSimReqDraft` / `SimReqDocument`), `S5` (`/compare rA rB` multi-revision diff rows in `TableComparisonRows`), `S9` (`/flow wake`, `/flow vcrit`, `/flow yplus`), and `S10` (`/solve status` non-destructive status readout). | `RC-1` (silent `"Recorded design note"` swallow), `RC-2` (wiped draft + dead `↵ Run` button + `Return` appearing not to auto-run), `S4`, `S5`, `S9`, `S10`. | Red-first `StudioDesktopTests` driving `CommandInput.Text` + `Key.Return` / `TextInput` / `RunCommandButton.Click` (zero `ExecuteCommandAsync` helper bypass), `xaml-token-lint.py`, `check-copy-ids.py`, `check-live-regions.py`. | Phase 1 |
| **3** | **Sanctioned BYOK `GuidedAssistantService.CadEdit` & Consent-Gated Narrative Wiring (`SEC-1..SEC-6`, `S6`)** (`Core/Assistant/*`, `Analysis/Assistant/GuidedAssistantService.cs`, `Desktop/Studio/StudioWorkspaceView.axaml(.cs)` + `Analysis.Tests` & `Desktop.Tests`):<br>• Add typed `SetChordDimension` (`root-chord` \| `tip-chord`, `mm` \| `m`, backed by `ChordDimension.Evaluate` + `GuidedEditCompiler.AdmitRailEdit` + canonical 4-stage ordering, zero raw coordinates `COMMIT-04`) to `GeometryEditOpKind`, `AssistantResponseContract` (zero banned JSON-schema keywords), `GuidedAssistantValidators`, `AssistantContractInventory`, and `AssistantEvalSuite` (preserving 15-item `V3` receipt integrity per `SEC-4`).<br>• Pass scalar-only `LiveContext` + station `eta`s (`COMMIT-02`), `AdmittedMySectionIds`, and full `RedactionContext` into `GuidedAssistantService.CadEdit` (`SEC-3`), routed strictly via `controller.AssistantComponent.Guided.PrepareAsync` (`SEC-1`).<br>• Render an inline `Classes="cli-inline-gate"` (`0` 4-sided borders) `AI-04` byte-exact consent block in `StudioWorkspaceView` when Tier-0 defers to `GuidedReady` BYOK, auto-focusing **Send** so `Return → Return` runs keyboard-first (`Cancel`/`Esc` calls `RecordDeclinedAsync`, `SEC-2`; wire preview excluded from `CollectRenderedCopy()` when hidden/raw per `SEC-6`; `AI-BASE-DRIFT` enforced per `SEC-5`), plus explicit opt-in consent-gated BYOK narrative rewrite (`S6`). | Freeform natural-language CAD refinements beyond Tier-0 patterns failing even when an evaluated BYOK API key is configured (`RC-1` Tier-2 half, `RC-3` BYOK `tip-chord` gap, `S6`). | Red-first loopback `HttpListener` BYOK wire + consent + decline + base-drift + `AI-03`/`LAB-01`/`FR-020` tests across `Core.Tests`, `Analysis.Tests`, and `Desktop.Tests`. | Phases 1 & 2 |
| **4** | **Class-Prevention Authoritative-State Perturbation & Non-Swallow Contract Suite** (`tests/CfdWorkbench.Core.Tests/StudioCoreTests.cs`, `tests/CfdWorkbench.Desktop.Tests/StudioDesktopTests.cs`):<br>• Exhaustive reflection + perturbation gate over every constructor parameter of every `StudioSlashCommand` variant (`Seed`, `Edit`, `Tweak`, `Slice`, `Solve`, `Flow`, `Compare`, `Revert`), requiring each field perturbation to change authoritative domain/UI state (`SurfaceHash`/bytes, `SimReqDocument`, `FlowViewport` flags, `TableComparisonRows`) or produce `Succeeded == false` — **never passing on `ReceiptLine` text alone**.<br>• UI-boundary invariant check asserting no non-slash input outside explicit note commands ever returns `Succeeded == true` with `MutatedGeometry == false` and zero spec/gate state change. | Recurrence of `UNHANDLED-INTENT-SWALLOWED-AS-NOTE`, `CLEARED-INPUT-DEAD-SUBMIT-BUTTON`, and `ACCEPTED-FIELD-NEVER-CONSUMED` on any future Studio command or prompt path. | Perturbation suite observed RED against pre-fix `S3`/`S4`/`S5`/`S7`/`S9`/`S10` and GREEN across full `bash tools/run-tests.sh` + `python tools/check-docs.py`. | Phases 1–3 |

> **STOP — human review gate.** `/investigate` ends here, even when running autonomously.
> Review the root cause, the generalization, and this plan; explicitly approve which phases
> to execute. Implementation begins only after approval (→ `/implement` per approved phase).

---

## Residual risk & follow-ups

- **Comparative step sizing in Tier-0 (`StudioEditIntentExtractor`):** Resolved by explicit Operator Ruling #2 (`"comparative words should be followed with grilling"`): qualitative words without explicit numbers (`"smaller"`, `"more rounded"`, `"more leading edge sweep"`, `"straighter"`) never guess deltas; they enter serial inline grilling (`EditGrillCard`, `Classes="cli-inline-gate"`, `1` question at a time with `[1]..[3]` dynamically feasible bounds or custom unit entry) and auto-run the canonical 4-stage edit transaction immediately upon the final answer via `Return`, whereas fully quantified prompts (`"set tip chord to 26mm and add 1.5 deg leading edge sweep"`) auto-run immediately in one `Return`.
- **What would change the diagnosis:** Nothing in the causal spine remains unverified (`r1 · 7ae9f782` and all failure paths reproduced byte-for-byte in-process). Only product preference on comparative Tier-0 default step sizes vs. inline clarification could adjust Phase 1's UX policy.

---

## Gate record

`GATE investigate · 2026-12-13 · SRE & Systems Diagnostician, Security & Identity Architect, Test Architect (independent Adversary subagent, 2 rounds) · root cause verified: y · verdict: PASS · vetoes→resolution: Round-1 HOLD (4-stage Sweep→Chord→Straighten→Corners("radius") ordering to prevent DSL-LOCK and sweep chord collapse; AdmitRailEdit wrapper on ChordDimension; all-or-nothing multi-clause parsing + S2 >=/<= comparator normalization + S1 open-wing guard; siblings S7-S10; SEC-1..SEC-6 BYOK consent/context/CollectRenderedCopy invariants; authoritative-state perturbation oracle + UI-boundary Key.Return/RunCommandButton tests) → empirically verified in task-628 (r2 · 085caef6 Certified) and folded into Phases 1–4 → Round-2 PASS`

`GATE implement · 2026-12-13 · Test Architect, Security & Identity Architect, SRE & Systems Diagnostician, Simplifier (independent Adversary subagent 410f2fd3, 2 rounds) · red-first TDD: y · verdict: PASS · vetoes→resolution: Round-1 HOLD (HOLD-1 check-docs.py HTML/index sync; HOLD-2 default Environment.UserName/MachineName + DRC attribution redaction and AdmittedMySectionIds in Studio BYOK; HOLD-3 explicit ByokConsentSendButton-only consent activation + auto-decline on new prompt; HOLD-4 /compare stored 3D SurfaceHash + GuidedAssistantCompiler 4-stage multi-op canonicalization; HOLD-5 reflection exhaustiveness gate on view-consumed StudioSlashCommand AST properties) → resolved and re-verified green in task-1222 → Round-2 PASS`

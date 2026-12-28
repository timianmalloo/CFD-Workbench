---
id: investigation-infeasible-grilling-parameter-conflicts
title: "Investigation: Infeasible Council Grilling Self-Contradictory 950 cm2 Loop, Span/AR Desync, Dropped Levers & Stage-4 Oversize"
type: doc
status: active
owner: "@neon-coordinator"
phase: "investigation — /investigate + owner-approved remediation"
tags: [investigation, rca, studio, grilling, council, wing-design, aspect-ratio, cavitation, prompt-oversize]
links:
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
  - { to: defect-classes, rel: relates-to }
  - { to: kb-modern-wingfoil-benchmarks, rel: depends-on }
review-by: "2027-06-28"
summary: >-
  Evidence-verified root-cause investigation of the 2026-12-28 live smoke-test council grilling failures
  (session fab3fa6b-0b33-4b8a-b7cc-49f6a199ed1f in workbench-audit.jsonl and assistant-audit.jsonl):
  proves five interacting causes behind the repeating "Current: 950 cm2" takeoff-area prompt, conflicting
  950 mm span vs higher-AR recommendations, dropped washout/thickness levers, top-speed bracket desync,
  and turn-3 Stage-4 WING-COUNCIL-PROMPT-OVERSIZE, with a systemic 3-phase repair and regression suite.
---

# Investigation: Infeasible Council Grilling Self-Contradictory `950 cm²` Loop & Span/AR Conflicts

## 1. Symptom & Live Smoke-Test Reproduction

During live CFD Studio smoke testing (`2026-12-28T10:59:58Z` – `11:19:55Z`, `sessionId = fab3fa6b-0b33-4b8a-b7cc-49f6a199ed1f`), the operator entered a wave-wingfoil design brief (`90 kg` rider + `< 8 kg` gear, `10–25 kn` foiling range, `span < 950 mm`, `AR 8.5–11`, `area 700–900 cm² smaller the better`) and went through three consecutive `all-vetoed` / `stopped-oversize` council + parameter-walkthrough (`InfeasibleGrillCard`) cycles:

1. Setting a `~950 mm` span and requesting `"i would rather a higher AR if possible once not above 11, also a span of ~950 would be ideal"` produced conflicting adjustments (`Area: 800 cm² → 950 cm² · Span: 883 mm → 950 mm`, lowering `AR` from `9.75` to **`9.50`** instead of raising `AR` toward `10.6–11.0`).
2. When the re-run again failed solely on **high-speed cavitation at `18 kn`**, the next grilling card opened with:
   > **`1. Front-wing area vs low-end takeoff load · Current: 950 cm²`**
   even though **`950 cm²` was the previous grilling session's own applied value** and required takeoff $C_L$ was only `0.58` (well below `SafeTakeoffClCeiling = 1.06`).
3. Selecting `Washout: -1.5° → -0.8°` and `Top speed: 21 kn → 19.5 kn` in Grilling Round 2 produced an identical `10, 14, 18 kn` screening envelope and terminated at `176.3 s` in Stage 4 (`Converge`) with `stopped-oversize` (`WING-COUNCIL-PROMPT-OVERSIZE`).

---

## 2. Events-and-Causal-Factors Timeline (`Verified` from `workbench-audit.jsonl` & `assistant-audit.jsonl`)

| Seq | UTC Timestamp | Action & Outcome | Exact Recorded Evidence |
|---|---|---|---|
| `1` | `10:59:58Z` | `wing-brief` (`completed`) | Extracted `span 883 mm, area 800 cm2, AR 9.75, taper 0.20`; `BracketSteadyTrim` clamped `10–25 kn` to **`11, 15, 19 kn`**. |
| `2` | `11:03:52Z` | `council` (`all-vetoed`) | All candidates failed **high-speed cavitation** (`critical speed 15.17–16.31 kn < 19 kn`; zero low-speed takeoff failures). |
| `3–5` | `11:11:21Z` | `grill.apply` → `wing-brief` | User entered `Other`: `"i would rather a higher AR if possible once not above 11, also a span of ~950 would be ideal"` + `Area: 800 → 950 cm²`, `Span: 883 → 950 mm`, `Taper: 0.20 → 0.28`, `Top speed: 25 → 21 kn`. Resulting brief had `AR = 9.50` (`< 9.75`!) and `BracketSteadyTrim` clamped `10–21 kn` to **`10, 14, 18 kn`** (`Re_root = 9.50e5` at `122.0 mm` root chord). |
| `6` | `11:14:32Z` | `council` (`all-vetoed`) | Failed **cavitation at `18 kn`** (`Vcrit = 17.46 kn < 18 kn`); reviewer rationales contained the phrases `"at the low lift coeff"` and `"outer panel still carries positive lift"`. |
| `7–8` | `11:16:57Z` | `grill.apply` → `wing-brief` | Grilling card displayed `1. Front-wing area vs low-end takeoff load · Current: 950 cm²` (`[Suggested] Raise target area to 950 cm²`!). User kept `950 cm²` / `950 mm` and accepted `Washout: -1.5° → -0.8° · Top speed: 21 → 19.5 kn`. `Washout` was dropped from `WingBriefRequest`; `19.5 kn` was clamped right back to **`18.0 kn`**. |
| `9` | `11:19:55Z` | `council` (`stopped-oversize`) | `assistant-audit.jsonl` shows Stage 1 = `21,027 B`, Stage 2 = `28,428 B`, Stage 3 = `23,494 B` (with `claude-fable-5-2` emitting `6,233` output tokens of verbose findings); Stage 4 (`Converge`) exceeded `32,768 B` (`WING-COUNCIL-PROMPT-OVERSIZE`). |

---

## 3. Verified Root Causes (Necessary & Sufficient) and Disconfirmed Hypotheses

1. **RC-1 (`Verified`, Necessary & Sufficient for the repeating `Current: 950 cm²` prompt) — Broad `"lift"` Substring Trigger + `Math.Max(suggestedAreaCm2, areaCm2)` Self-Suggestion in `InfeasibleParameterGriller.cs:238-295`:**
   - `InfeasibleParameterGriller.BuildPlan` (`line 257`) set `takeoffConflict = requiredClTakeoff > SafeTakeoffClCeiling || ContainsAny(joinedFailures, "takeoff", "stall", "cl_req", "lift")` and gated `q-area-takeoff` on `if (takeoffConflict || areaCm2 < 850.0)`.
   - Because high-speed cavitation findings in `sequence 6` contained `"low lift coeff"` and `"carries positive lift"`, `ContainsAny(..., "lift")` fired falsely at `areaCm2 = 950 cm²` (`requiredClTakeoff = 0.58 <= 1.06`), and `Math.Max(suggestedAreaCm2, areaCm2)` emitted `[Suggested] Raise target area to 950 cm²` when `Current` was already `950 cm²`!
2. **RC-2 (`Verified`, Necessary & Sufficient for the `950 mm` Span vs Higher-AR Conflict) — Uncoupled Span/Area Adjustments & Missing Unitless Span / Natural AR Extraction (`StudioBriefExtractor.cs:96-119`, `InfeasibleParameterGriller.cs:296-346, 698-711`):**
   - `MaxSpanAfterWordRegex` required an explicit `(mm|cm|m)` unit token, so `"a span of ~950 would be ideal"` failed to extract `950 mm`; `AspectRatioRegex` required the number immediately after `AR`, missing `"higher AR if possible once not above 11"`.
   - Even when both span and AR match in `CompileAdjustment`, lines `698–704` used `if (customSpan) ... else if (customAr) ...` (`else if`!), discarding the AR target whenever span was present instead of deriving the compatible area `S = b^2 / AR` (`~835 cm²` for `b = 950 mm, AR = 10.8`). Furthermore, `q-span-ar` recommended changing span (`960 mm` / `900 mm`) even when `950 mm` was already inside `[minAr, maxAr]`.
3. **RC-3 (`Verified`, Necessary & Sufficient for No-Op Round-2 Adjustments) — Dropped `WashoutDeg` / `RootThicknessPercent` Levers & Pre-Bracketed Top-Speed Desync (`InfeasibleParameterGriller.cs:134-161, 800-805`, `StudioWorkspaceView.Wing.cs:1214`):**
   - `FromWingBrief` hardcoded `WashoutDeg: -1.5` and `RootThicknessPercent: 10.5` on every turn, and `WingBriefRequest` had no fields to carry either value into `OfflineWingStrategist` or `CouncilContextPacketBuilder`.
   - `FromWingBrief` read `request.SpeedsKn[^1]` (`21 kn`) instead of `compiled.OperatingTargets[^1].SpeedKn` (`18 kn` after `BracketSteadyTrim`), so lowering `21 → 19.5 kn` left the actual `18.0 kn` screening speed completely unchanged.
4. **RC-4 (`Verified`, Necessary & Sufficient for Turn-3 `stopped-oversize`) — Unbounded Finding Rationale Fences & Multi-Turn Veto History at Stage 4 `Converge` (`MultiModelRigorCouncil.cs:544`, `CouncilContextPacketBuilder.cs:148`):**
   - Forwarding full multi-paragraph reviewer `Rationale` strings as separate `UntrustedExcerpt` fences in `ConvergePrompt` alongside accumulated `sessionContext.priorStandingVetoes` pushed Stage 4 past the fail-closed `32,768`-byte wire ceiling.
5. **Disconfirmed Hypothesis:** UI radio-button state loss in `InfeasibleGrillCard` was **disconfirmed** by `workbench-audit.jsonl` `sequences 3, 4, 7`, which recorded exact radio/custom selections on every commit.
6. **Harvested `simplify:` / `assume:` Markers (`CI9`):** Swept `Explain/`, `WingDesign/`, and `Studio/` (6 markers total: `CouncilComputeBarrier.cs:292`, `MultiModelRigorCouncil.cs:1405`, `WingCouncilBenchmarkRunner.cs:72`, `StudioWorkspaceView.axaml.cs:4010`, `StudioWorkspaceView.Sweep.cs:172`, `StudioWorkspaceView.Table.cs:76`); none were the cause, confirming an unmarked assumption in `InfeasibleParameterGriller` that substring `"lift"` implied low-speed stall and that `RevisedRequest` carried every grilled lever.

---

## 4. Generalization & Phased Repair Plan (Owner-Approved Under Standing `/goal`)

- **Failure Class (`GRILL-FALSE-CONFLICT-AND-DROPPED-LEVER`):** An advisory tradeoff engine triggers parameter questions on unanchored English substrings (`"lift"`) or unconditional thresholds, allows `Suggested == Current`, evaluates coupled geometric invariants ($AR = b^2 / S$) independently per question, and offers adjustment levers (`WashoutDeg`, `RootThicknessPercent`, pre-clamped `TopSpeedKnots`) that are not round-tripped into the downstream solver/packet contract.

| Phase | Scope (Code + Tests) | Failure Mode Eliminated | Verification |
|---|---|---|---|
| **Phase 1** | `InfeasibleParameterGriller.cs`, `StudioBriefExtractor.cs`, `Wave6GrillerAndProjectExtTests.cs` | Eliminates false `"lift"` trigger, bans `Suggested == Current` questions, extracts unitless `span ~950` (`mm`) + `"higher AR ... not above 11"`, jointly reconciles `(Span, AR) -> Area`, and adds high-speed cavitation root-thickness relief when takeoff area is already adequate. | Failing-first unit reproduction of exact `950 mm / 950 cm²` smoke-test state + full `Core.Tests`. |
| **Phase 2** | `WingBriefModels.cs`, `WingBriefCompiler.cs`, `OfflineWingStrategist.cs`, `CouncilContextPacketBuilder.cs`, `MultiModelRigorCouncil.cs`, `StudioWorkspaceView.{Wing,Performance}.cs` | Round-trips `TargetWashoutDeg` & `TargetRootThicknessPercent` into strategy compilation, council packet, and subsequent `/grill` sessions; anchors `FromWingBrief` speeds to `compiled.OperatingTargets`; bounds Stage-4 finding fences & `sessionContext` history well under `32,768 B`. | `MultiModelRigorCouncilTests` + `StudioWingCouncilTests`. |
| **Phase 3** | `CouncilConsentCard.cs`, `MultiModelRigorCouncil.cs` (`RebindSeats`), `StudioWorkspaceView.Wing.cs`, `StudioWingCouncilTests.cs` | Adds in-situ backend model checkboxes (`>= 2` quorum) + Coordinator picker directly on `CouncilConsentCard` before running the council without opening Settings. | Desktop UI harness check toggling seats & coordinator in-situ and verifying rebound `ConsentId` & persisted roster. |

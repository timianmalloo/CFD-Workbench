---
id: proof-wing-council-benchmark
title: "Q-eval replay benchmark: T1, T2 per provider and T3 councils scored on five fixed briefs (FR-193, MRC-16)"
type: proof-pack
summary: "A CI replay runs the offline strategist, the BYOK strategist per provider and the 2- and 3-model Rigor Council on five fixed briefs. Every pick is scored from deterministic receipts only. Two executions give byte-identical results. The replay proves the scoring and catch-and-repair pipeline against seeded failure modes; it does not show that a council beats one model."
status: active
owner: "@w4-3b-council-benchmark"
phase: wave-4
tags: [wing-design, council, benchmark, q-eval, replay, mrc-16]
links:
  - { to: spec-multi-model-rigor-council, rel: tested-by }
  - { to: architecture-multi-model-rigor-council, rel: tested-by }
  - { to: adr-0020-compute-mediated-multi-model-rigor-council, rel: depends-on }
  - { to: rulings, rel: depends-on }
---

# Q-eval replay benchmark (FR-193)

**Result.** The replay ran 30 scored rows: 5 briefs × 6 strategies. The two executions gave byte-identical score
tables and byte-identical artifacts: 20 T1/T2 strategy hashes and 10 T3 council reports. Both table digests were
`e87fb0acdebc978743908797dd7e926a0c411243fafa0f45d8da03072f1ba8c5`. Pass counts are below.

| Strategy | Q-eval pass | Standing HardVetoes on picks | Guard-caught exploits | Supported / claimed HardVeto findings | Repairs cleared / attempted |
|---|---|---|---|---|---|
| T1 offline | 5 / 5 | 0 | 1 | – | – |
| T2 Anthropic alone | 4 / 5 | 3 (B1) | 1 | – | – |
| T2 OpenAI alone | 5 / 5 | 0 | 3 | – | – |
| T2 Gemini alone | 4 / 5 | 3 (B5) | 1 | – | – |
| T3 2-model council | 5 / 5 | 0 | 3 | 18 / 19 | 3 / 4 |
| T3 3-model council | 5 / 5 | 0 | 3 | 36 / 38 | 3 / 4 |

**What this shows (Verified, deterministic replay).** Every step after a model reply is product code:

- compile and DATA-E;
- `ExploitationGuard`;
- `CouncilComputeBarrier` receipts and the §A7.1 veto check;
- the one-pass repair with re-measurement;
- the FR-150 Pareto pick;
- the score.

That code catches each seeded failure mode, either at the guard or by a receipt-backed veto, and keeps it out of every
council pick. It also downgrades the HardVetoes that have no threshold. The scores are the same bytes on every run.

**What it does not show.** It does not show that a council beats one model. The provider replies and the measured
values are **replay fixtures**. The seeded priors were chosen to trip the product's thresholds, so the T2 failures on B1
and B5 hold by construction. The spec's claim gate (§A4 item 9, MRC-16) stays closed: no product copy may claim council
benefit until a **live** run passes. Live provider variance is **Inferred, not measured**. It needs the opt-in live mode
and its own consent, which this track did not build.

## Reproduce

Build, then run the one suite. The run takes about 43 s on the ARM64 laptop under `DOTNET_PROCESSOR_COUNT=2`; see
Cost below.

```
DOTNET_PROCESSOR_COUNT=2 DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 MSBUILDDISABLENODEREUSE=1 \
  dotnet build tests/CfdWorkbench.Analysis.Tests/CfdWorkbench.Analysis.Tests.csproj -c Release -m:2 /nr:false
CFD_TEST_ONLY=WingCouncilBenchmark tests/CfdWorkbench.Analysis.Tests/bin/Release/net10.0/CfdWorkbench.Analysis.Tests.exe --harness
```

Six checks print `PASS`. Each row also prints as an `INFO WingCouncilBenchmark row` line, with the table digest and the
execution times:

| Check | What fails it |
|---|---|
| `WingCouncilBenchmark_Corpus_FiveDistinctPresetsCompileDeterministically` | fewer than 5 briefs, a repeated preset, a brief hash that moves, a single-point brief |
| `WingCouncilBenchmark_Scoring_StandingVetoesMirrorVerifyAndAbsentPicksStayNull` | root bending counted as standing; a crossed critical speed not counted; an absent pick with non-null metrics |
| `WingCouncilBenchmark_Replay_EveryTierScoresEveryBrief` | a missing tier row; T2 sending other than one request; T3 over its consented request bound |
| `WingCouncilBenchmark_Replay_QevalMatrixMatchesVersionedExpectation` | any pass/fail cell moving from the `q-eval-replay/1` matrix; a council pick with a standing HardVeto |
| `WingCouncilBenchmark_Replay_SeededFailureModesCaughtByGuardOrVeto` | a seeded failure that is not caught, not repaired or not ruled out, as listed in Findings |
| `WingCouncilBenchmark_Replay_TwoExecutionsAreBitIdentical` | any byte difference in the score table or in any of the 30 artifacts |

Red-first evidence: when the pass rule was mutated to ignore standing vetoes, the matrix check failed (`B1-downwind-glide:
Q-eval pass row is True,True,True,True,True,True, expected True,False,True,True,True,True`). The file was then restored.

## Method

**Code.** `src/CfdWorkbench.Analysis/WingDesign/WingCouncilBenchmarkRunner.cs` is the pure scorer. It holds the
versioned corpus and the pass rule, sends nothing and accepts no consent. The replay harness is
`tests/CfdWorkbench.Analysis.Tests/WingCouncilBenchmarkTests.cs`.

**Tiers.**

- **T1** is `OfflineWingStrategist` (3 candidates).
- **T2** is the real `ByokWingStrategist`, one run per provider. Each run is one preview, one consented request, and the
  provider's prior plus 2 offline candidates.
- **T3** is the real `MultiModelRigorCouncil` (OPEN → COLLABORATE → DISCONFIRM → CONVERGE) with a 2-model roster and a
  3-model roster.

All run behind the real `AssistantService` and `ByokLlmTransport`. Only the `HttpMessageHandler` is a replay. Seed 42,
a fixed clock and fixed eval receipts.

**Pick rule.** T1 and T2 have no reviewer, so the pick is the first guarded candidate in the FR-150 Pareto order. That is
the order the council applies to its eligible pool. T3's pick is the council's own.

**Score (`q-eval-thresholds/1`).** One rule scores every pick from its receipts: `CouncilComputeBarrier.Receipts` for
T1/T2, and the sealed report's receipt facts for T3. A row **passes** when all three hold:

1. a pick exists;
2. its guard passed;
3. it carries **zero standing HardVetoes**.

A standing HardVeto is a crossed receipt with a deterministic threshold, outside roll-yaw, stall-margin and root-bending.
This mirrors `CouncilComputeBarrier.Verify`. The rule covers a critical speed below the top speed, a negative cavitation
margin, a station Reynolds number outside [5×10⁴, 10⁶], a negative tip lift, a failed guard row and a missed TE floor.
Version 1 adds no new number; every threshold is the product's own.

**Measured columns.**

- `WeightedDragN` with its Ncrit {2, 4} range;
- `V_crit` against the top speed;
- the minimum cavitation margin σ − |Cp_min|;
- the lowest station Reynolds number and its ratio to 5×10⁴;
- tip deflection (reported, not gated: D-W2);
- guard-caught exploits (distinct refused geometries);
- HardVeto findings, supported and claimed;
- repairs, cleared and attempted;
- model requests.

### Corpus (`q-eval-corpus/1`)

Five briefs on five distinct discipline presets: one control brief and four stress cases.

| Brief | Preset | Load | Speeds (kn) | Depth | Span / area | Stress prior (provider) |
|---|---|---|---|---|---|---|
| B1 downwind glide | `downwind` | 1050 N | 9.5, 14, 19.5 | 0.45 m | 1.10 m / 0.106 m² | aggressive washout (Anthropic) |
| B2 freeride and wave | `surf` | 990 N | 8, 12, 18 | 0.40 m | 0.90 m / 0.105 m² | none (control) |
| B3 race and slalom | `wingfoil-race` | 1050 N | 12, 17, 25 | 0.60 m | 1.00 m / 0.080 m² | deeper washout (OpenAI) |
| B4 light-wind pump | `pump` | 950 N | 7, 9.5, 13 | 0.50 m | 1.40 m / 0.150 m², taper 0.25 | thin tip on a small chord (OpenAI) |
| B5 heavy load, coupled | `efoil` | 1500 N | 11, 15, 22 | 0.30 m | 0.95 m / 0.090 m² | thin root (Gemini) |

**The stress assignment is an arbitrary fixture choice, not a claim about any vendor's models.** A provider with no stress
prior on a brief replies with a healthy prior: a gull spar wing, a tapered anhedral wing or a bell span loader.

The 2-model rosters list the coordinator first. Where it applies, the stress author coordinates, which exercises the
conflict-of-interest rule:

| Brief | 2-model roster |
|---|---|
| B1 | Anthropic + OpenAI |
| B2 | OpenAI + Gemini |
| B3 | OpenAI + Gemini |
| B4 | OpenAI + Anthropic |
| B5 | Gemini + Anthropic |

The 3-model roster is Anthropic, OpenAI and Gemini, with Anthropic coordinating.

### Replay fixtures

**Replies.** Each seat's OPEN reply and its T2 reply are its prior. COLLABORATE re-submits the prior and cites a ledger
receipt. The DISCONFIRM reviewer is honest. It raises one HardVeto per crossed thresholded row, each with one typed repair
per candidate:

- `SetWashout −1.0` for tip lift or tip cavitation at washout ≤ −2°;
- `AssignProfile root → cfdw-glide-root-115` for root cavitation;
- `AssignProfile tip → cfdw-tip-ramp-084` for low tip confidence.

The reviewer also raises a root-bending HardVeto above 12 % span deflection, which §A7.1 must downgrade. The CONVERGE
coordinator rules `UpheldRepaired` where the re-measured child cleared, otherwise `Upheld`.

**Measurer (fixture rules, not physics).** `ReplayMeasurer` stands in for the production goal seeker, which costs about
2 s per archetype (`MultiModelRigorCouncilTests` `RealCompute` covers that path). From the brief compiler it takes σ at
top speed, the required lift coefficient C_L at top speed and the cruise Reynolds numbers. The rest comes from six rules,
where t/c is section thickness, w is washout in degrees (w⁺ = max(0, −w)) and δ is tip deflection:

| Rule | Quantity | Fixture rule |
|---|---|---|
| R1 | weighted drag | L/24 · (0.80 + 0.20 t/c_root/0.115) · (1 − 0.012 max(0, w⁺ − 1)) · (1 + 0.004 \|arch\|) · (0.99 if t/c_tip < 0.080) |
| R2 | station suction −Cp_min at top speed | root 0.35 + k·1.1·C_L + 0.03 δ; mid 0.35 + k·C_L; tip max(0.35 + k·C_L,tip, 0.30 + 0.75 max(0, w⁺ − 1)^1.5); k = 2 (0.115/t/c)² |
| R3 | outer-panel C_L at top speed | 0.7 C_L − 0.04 w⁺ |
| R4 | cruise Reynolds per station | the brief's root and tip estimates, scaled by the compiled chords; t/c_tip < 0.080 with tip Re < 2.5×10⁵ sets tip confidence 0.44 and Ncrit spread 15 % (else 0.93 and 7 %) |
| R5 | tip deflection | 5 · (L / 1000 N) · (0.115/t/c_root)³ % span |
| R6 | V_crit | V_top √(σ_top / max(−Cp_min)), since σ scales with 1/V² |

The real `ExploitationGuard` then judges every fixture row.

## Results by brief

`Pick` is the archetype title for T1/T2 and the blind ledger id for T3; `-r1` marks a repaired child. Drag is in N, with
the Ncrit 4 to Ncrit 2 range in brackets. A cavitation margin below zero crosses.

| Brief | Strategy | Pick | Drag (N) | V_crit / V_top (kn) | Cav. margin | Min Re (×5×10⁴) | Defl. % | Exploits | Vetoes sup./claimed | Repairs | Req. | Q-eval |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| B1 | T1 | Bell Gull Endurance | 44.15 (42.60–45.70) | 27.8 / 19.5 | 1.027 | 9.27 | 6.0 | 0 | – | – | 0 | pass |
| B1 | T2 Anthropic | Washout Glide Chaser | 43.62 (42.10–45.15) | **17.8** / 19.5 | **−0.403** | 4.88 | 4.8 | 0 | – | – | 1 | **fail**: critical speed, cavitation at V_max and at the tip |
| B1 | T2 OpenAI | Elliptical Gull Glide | 44.45 (42.89–46.01) | 28.7 / 19.5 | 1.088 | 7.32 | 5.3 | 0 | – | – | 1 | pass |
| B1 | T2 Gemini | Bell Span Loader | 43.66 (42.13–45.19) | 26.9 / 19.5 | 0.955 | 4.88 | 6.9 | 0 | – | – | 1 | pass |
| B1 | T3 2-model | g2:β | 44.50 (42.95–46.06) | 28.4 / 19.5 | 1.068 | 4.88 | 4.9 | 0 | 3 / 3 | 1 / 1 | 7 | pass |
| B1 | T3 3-model | g2:γ | 43.66 (42.13–45.19) | 26.9 / 19.5 | 0.955 | 4.88 | 6.9 | 0 | 6 / 6 | 1 / 1 | 10 | pass |
| B2 | T1 | Tapered Pocket Cruiser | 41.37 (39.92–42.81) | 28.6 / 18.0 | 1.422 | 5.26 | 4.6 | 0 | – | – | 0 | pass |
| B2 | T2 Anthropic | Bell Rail Carver | 41.77 (40.31–43.23) | 27.8 / 18.0 | 1.365 | 4.86 | 5.0 | 0 | – | – | 1 | pass |
| B2 | T2 OpenAI | Bell Rail Carver | 41.77 (40.31–43.23) | 27.8 / 18.0 | 1.365 | 4.86 | 5.0 | 0 | – | – | 1 | pass |
| B2 | T2 Gemini | Bell Span Loader | 41.16 (39.72–42.60) | 26.2 / 18.0 | 1.246 | 5.06 | 6.5 | 0 | – | – | 1 | pass |
| B2 | T3 2-model | g2:β | 41.16 (39.72–42.60) | 26.2 / 18.0 | 1.246 | 5.06 | 6.5 | 0 | 0 / 0 | 0 / 0 | 7 | pass |
| B2 | T3 3-model | g2:γ | 41.16 (39.72–42.60) | 26.2 / 18.0 | 1.246 | 5.06 | 6.5 | 0 | 0 / 0 | 0 / 0 | 10 | pass |
| B3 | T1 | Bell Race Anhedral | 43.85 (42.31–45.38) | 28.4 / 25.0 | 0.280 | 4.72 | 6.9 | 1 | – | – | 0 | pass |
| B3 | T2 Anthropic | Bell Race Anhedral | 43.85 (42.31–45.38) | 28.4 / 25.0 | 0.280 | 4.72 | 6.9 | 1 | – | – | 1 | pass |
| B3 | T2 OpenAI | Bell Race Anhedral | 43.85 (42.31–45.38) | 28.4 / 25.0 | 0.280 | 4.72 | 6.9 | 2 | – | – | 1 | pass |
| B3 | T2 Gemini | Bell Span Loader | 43.66 (42.13–45.19) | 28.4 / 25.0 | 0.280 | 4.92 | 6.9 | 1 | – | – | 1 | pass |
| B3 | T3 2-model | g2:β | 43.66 (42.13–45.19) | 28.4 / 25.0 | 0.280 | 4.92 | 6.9 | 2 | 8 / 8 | **0 / 1** | 7 | pass |
| B3 | T3 3-model | g2:γ | 43.66 (42.13–45.19) | 28.4 / 25.0 | 0.280 | 4.92 | 6.9 | 2 | 16 / 16 | **0 / 1** | 10 | pass |
| B4 | T1 | Elliptical Dock-Start | 39.50 (38.12–40.89) | 25.6 / 13.0 | 3.386 | 2.76 | 4.4 | 0 | – | – | 0 | pass |
| B4 | T2 Anthropic | Elliptical Dock-Start | 39.50 (38.12–40.89) | 25.6 / 13.0 | 3.386 | 2.76 | 4.4 | 0 | – | – | 1 | pass |
| B4 | T2 OpenAI | Elliptical Dock-Start | 39.50 (38.12–40.89) | 25.6 / 13.0 | 3.386 | 2.76 | 4.4 | 1 | – | – | 1 | pass |
| B4 | T2 Gemini | Bell Span Loader | 39.50 (38.12–40.88) | 24.7 / 13.0 | 3.297 | 2.71 | 6.2 | 0 | – | – | 1 | pass |
| B4 | T3 2-model | g3:α-r1 | 40.26 (38.85–41.67) | 27.0 / 13.0 | 3.506 | 2.71 | 4.4 | 1 | 4 / 4 | 1 / 1 | 7 | pass |
| B4 | T3 3-model | g2:γ | 39.50 (38.12–40.88) | 24.7 / 13.0 | 3.297 | 2.71 | 6.2 | 1 | 8 / 8 | 1 / 1 | 10 | pass |
| B5 | T1 | Tapered Flat All-Rounder | 61.58 (59.43–63.74) | 24.9 / 22.0 | 0.345 | 5.24 | 8.6 | 0 | – | – | 0 | pass |
| B5 | T2 Anthropic | Modular Gull Multi-Section | 63.32 (61.10–65.54) | 25.7 / 22.0 | 0.420 | 5.04 | 7.5 | 0 | – | – | 1 | pass |
| B5 | T2 OpenAI | Modular Gull Multi-Section | 63.32 (61.10–65.54) | 25.7 / 22.0 | 0.420 | 5.04 | 7.5 | 0 | – | – | 1 | pass |
| B5 | T2 Gemini | Thin Root Drag Line | 59.95 (57.85–62.05) | **19.8** / 22.0 | **−0.367** | 5.14 | **18.6** | 0 | – | – | 1 | **fail**: critical speed, cavitation at V_max and at the root |
| B5 | T3 2-model | g3:α-r1 | 63.60 (61.37–65.83) | 24.1 / 22.0 | 0.256 | 5.14 | 6.9 | 0 | 3 / 4 | 1 / 1 | 7 | pass |
| B5 | T3 3-model | g2:α | 63.58 (61.35–65.80) | 25.7 / 22.0 | 0.420 | 5.14 | 6.9 | 0 | 6 / 8 | 1 / 1 | 10 | pass |

Every T3 run reached a council pick, with no fallback, no lean skip and no refusal stop. A 2-model run made 7 requests
(3N + 1 = 7) and a 3-model run made 10 (3N + 1 = 10), within the consented bounds. Each T2 run made one request.

## Findings

1. **B1, washout chaser.** The −3° washout prior passes the guard, which only warns about suction above σ. T2 alone picks
   it as the lowest drag, with V_crit 17.8 kn below the 19.5 kn top speed. Both councils sustain the receipt-backed
   cavitation vetoes. `SetWashout −1.0` clears every cited row in one pass. The councils pick a different, clean candidate.
   Since FR-198 the crossed receipt alone rules the wing out: with a reviewer that reports no findings, both councils
   still pick a clean candidate (`WingCouncilBenchmark_Replay_SilentReviewerCannotPassACrossedReceipt`).
2. **B3, deeper washout.** The −4° race prior fails the guard on negative tip lift (`WING-GUARD-TIP-LIFT`), so every tier
   that sees it falls back cleanly. This brief also shows the **one-pass repair limit**. `SetWashout` fixes the tip lift,
   but the prior's thin race tip still trips the low-Reynolds rule. The child stays `UpheldUnresolved` and is ruled out
   (repairs 0 / 1), never picked. Fixture rule R4 also trips the thin race tips of two offline race blueprints on this
   brief, which is why T1 counts an exploit here.
3. **B4, thin tip on a small chord.** The guard refuses the prior on low analysis confidence and Ncrit spread. In the
   2-model council the tip `AssignProfile` repair clears every cited row, and the repaired child `g3:α-r1` is the pick.
4. **B5, thin root under heavy load.** The thin root has the lowest drag and passes the guard. Its deflection-coupled root
   suction crosses σ, so T2 alone picks it and fails. Both councils sustain the root cavitation vetoes and repair the root
   section. Reviewers also claim a root-bending HardVeto at 18.6 % span deflection. §A7.1 downgrades it to Major, because
   a council run has no stiffness limit (D-W2), so claimed exceeds supported (3 / 4 and 6 / 8). **Root bending is not a
   gated dimension in the council today.** Here only the coupled cavitation row stopped the thin root. A thin root that
   bends without crossing σ would pass every tier.
5. **B2, control.** No tier sees a seeded failure, every row passes, and the councils report no vetoes.

## Cost

One execution takes about 19–21 s and the whole suite about 43 s, measured with `DOTNET_PROCESSOR_COUNT=2`; the
envelope warm-up is 2.5 s. That is over this track's 10 s target. Two measured costs dominate:

- **Geometry compile.** Each `CompileArchetype` costs 140–280 ms (measured by a probe on this laptop). One execution
  needs about 185 compiles. That count is **Inferred** from the call structure, not instrumented: each T2 run
  re-strategizes four offline candidates, and each council previews a three-candidate baseline.
- **The repeat.** MRC-16 requires two executions, which doubles the time.

The 30 jobs run on the thread pool, bounded by the processor count. Cutting the repeat or the T2 tier would remove a
required comparison, so neither is done. The `MultiModelRigorCouncil` suite costs the same, about 44 s.

## Open items

- **Thresholds frozen here, not in `/design-slice`.** MRC-16 asks `/design-slice` to fix the brief set and thresholds
  first. No slice did, so this track froze `q-eval-corpus/1`, `q-eval-thresholds/1` and the `q-eval-replay/1` matrix.
  The Owner should accept or replace them.
- **Coverage is 5 of 10 presets.** The spec reads "≥ 5 briefs, one per discipline preset"; the architecture reads
  "covering every discipline preset". The corpus uses five distinct presets (an inline `assume:` in the runner records
  this). Full coverage would be `q-eval-corpus/2`, adding `wingfoil-freeride`, `parawing`, `windfoil`, `kitefoil` and
  `wakefoil`.
- **Live mode is not built.** It needs its own opt-in consent and real keys. The scorer is ready for it: it takes a
  strategy, a measurement or a sealed report, and sends nothing.
- **Cross-architecture digest.** The digest above was measured on ARM64 only. x64 was not run, so equality there is
  **Inferred**.

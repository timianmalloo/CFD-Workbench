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
`329a5447365ee7ccc487eb26085e50afd9870a62e374ea653ba608b2f9abd5bc` (2026-12-29). Pass counts are below.

**The byte limit is gone (Ruling 399).** The constant that read as a limit left the consent id and the consent fact. The
table digest did not move: it was `329a5447365ee7ccc487eb26085e50afd9870a62e374ea653ba608b2f9abd5bc` before the change and
it is the same after it, because no scored column holds a consent id. The bytes of each council report did move. The
largest council prompt of the replay was 46,228 bytes and the largest ledger was 9,672 bytes. Each screen row now carries
its reason (Ruling 397 D2, R-02a), so they are 51,028 and 12,072 bytes, and the table digest is still the same. These are
measurements; the app sets no limit on either.

| Strategy | Q-eval pass | Standing HardVetoes on picks | Guard-caught exploits | Supported / claimed HardVeto findings | Repairs cleared / attempted |
|---|---|---|---|---|---|
| T1 offline | 5 / 5 | 0 | 1 | – | – |
| T2 Anthropic alone | 4 / 5 | 1 (B1) | 1 | – | – |
| T2 OpenAI alone | 5 / 5 | 0 | 3 | – | – |
| T2 Gemini alone | 4 / 5 | 1 (B5) | 1 | – | – |
| T3 2-model council | 5 / 5 | 0 | 3 | 13 / 14 | 3 / 4 |
| T3 3-model council | 5 / 5 | 0 | 3 | 26 / 28 | 3 / 4 |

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

Eight checks print `PASS`. Each row also prints as an `INFO WingCouncilBenchmark row` line, with the table digest and the
execution times:

| Check | What fails it |
|---|---|
| `WingCouncilBenchmark_Corpus_FiveDistinctPresetsCompileDeterministically` | fewer than 5 briefs, a repeated preset, a brief hash that moves, a single-point brief |
| `WingCouncilBenchmark_Scoring_StandingVetoesMirrorVerifyAndAbsentPicksStayNull` | root bending or a low critical speed counted as standing; a crossed flown speed not counted; an absent pick with non-null metrics |
| `WingCouncilBenchmark_Replay_EveryTierScoresEveryBrief` | a missing tier row; T2 sending other than one request; T3 over its consented request bound |
| `WingCouncilBenchmark_Replay_QevalMatrixMatchesVersionedExpectation` | any pass/fail cell moving from the `q-eval-replay/2` matrix; a council pick with a standing HardVeto |
| `WingCouncilBenchmark_Replay_SeededFailureModesCaughtByGuardOrVeto` | a seeded failure that is not caught, not repaired or not ruled out, as listed in Findings |
| `WingCouncilBenchmark_Replay_SilentReviewerCannotPassACrossedReceipt` | the B1 washout wing picked, or not ruled out by its row at 19.5 kn, when no reviewer cites it |
| `WingCouncilBenchmark_RealCompute_B1EligibilityAgreesWithItsFlownRows` | brief B1 through the production evaluator: a brief speed with no number, or a wing whose eligibility disagrees with its rows |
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

**Score (`q-eval-thresholds/2`).** One rule scores every pick from its receipts: `CouncilComputeBarrier.Receipts` for
T1/T2, and the sealed report's receipt facts for T3. A row **passes** when all four hold:

1. a pick exists;
2. its guard passed;
3. it carries **zero standing HardVetoes**;
4. it has a cavitation value at every brief speed.

A speed with no cavitation value does not cross and does not clear, so the row does not pass: the council does not pick
such a wing either.

A standing HardVeto is a crossed receipt with a deterministic threshold, outside roll-yaw, stall-margin and root-bending.
This mirrors `CouncilComputeBarrier.Verify`. The rule covers a negative cavitation margin at any brief speed (sigma at
that speed and the station's depth, less the suction at the trimmed angle), a station Reynolds number outside
[5×10⁴, 10⁶], a negative tip lift, a failed guard row and a missed TE floor. The critical speed and the envelope over
section angles 0° to 6° at top speed are screens with no limit; version 1 counted both. Version 2 adds no new number and
moves none; every threshold is the product's own.

**Measured columns.**

- `WeightedDragN` with its Ncrit {2, 4} range;
- `V_crit`, the lowest critical speed of any brief speed. A slow, high-lift speed often governs it, so a value below the
  top speed is not a crossing;
- the minimum cavitation margin σ − (−Cp_min) of the flown brief speeds;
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
2 s per archetype (`MultiModelRigorCouncilTests` `RealCompute` covers that path). From the brief compiler it takes the
water, the depth, the required lift coefficient C_L at each speed and the cruise Reynolds numbers. The rest comes from six rules,
where t/c is section thickness, w is washout in degrees (w⁺ = max(0, −w)) and δ is tip deflection:

| Rule | Quantity | Fixture rule |
|---|---|---|
| R1 | weighted drag | L/24 · (0.80 + 0.20 t/c_root/0.115) · (1 − 0.012 max(0, w⁺ − 1)) · (1 + 0.004 \|arch\|) · (0.99 if t/c_tip < 0.080) |
| R2 | station suction −Cp_min, with C_L of the speed in question. The envelope row uses the top speed | root 0.35 + k·1.1·C_L + 0.03 δ; mid 0.35 + k·C_L; tip max(0.35 + k·C_L,tip, 0.30 + 0.75 max(0, w⁺ − 1)^1.5); k = 2 (0.115/t/c)² |
| R3 | outer-panel C_L (the tip-lift row reads it at top speed) | 0.7 C_L − 0.04 w⁺ |
| R4 | cruise Reynolds per station | the brief's root and tip estimates, scaled by the compiled chords; t/c_tip < 0.080 with tip Re < 2.5×10⁵ sets tip confidence 0.44 and Ncrit spread 15 % (else 0.93 and 7 %) |
| R5 | tip deflection | 5 · (L / 1000 N) · (0.115/t/c_root)³ % span |
| R6 | each brief speed; V_crit | `Cavitation.Screen` and `SelectWing` over the stations at the brief depth, with R2's suction at that speed and a fixture angle of C_L / 0.1 degrees; V_crit is the lowest critical speed of any speed |

The real `ExploitationGuard` then judges every fixture row.

## Results by brief

`Pick` is the archetype title for T1/T2 and the blind ledger id for T3; `-r1` marks a repaired child. Drag is in N, with
the Ncrit 4 to Ncrit 2 range in brackets. A cavitation margin below zero crosses.

| Brief | Strategy | Pick | Drag (N) | V_crit / V_top (kn) | Cav. margin | Min Re (×5×10⁴) | Defl. % | Exploits | Vetoes sup./claimed | Repairs | Req. | Q-eval |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| B1 | T1 | Bell Gull Endurance | 44.15 (42.60–45.70) | 17.6 / 19.5 | 1.027 | 9.27 | 6.0 | 0 | – | – | 0 | pass |
| B1 | T2 Anthropic | Washout Glide Chaser | 43.62 (42.10–45.15) | 17.8 / 19.5 | **−0.403** | 4.88 | 4.8 | 0 | – | – | 1 | **fail**: cavitation at 19.5 kn (`cavitation-margin.19p5kn`) |
| B1 | T2 OpenAI | Elliptical Gull Glide | 44.45 (42.89–46.01) | 17.6 / 19.5 | 1.088 | 7.32 | 5.3 | 0 | – | – | 1 | pass |
| B1 | T2 Gemini | Bell Span Loader | 43.66 (42.13–45.19) | 16.9 / 19.5 | 0.955 | 4.88 | 6.9 | 0 | – | – | 1 | pass |
| B1 | T3 2-model | g2:β | 44.50 (42.95–46.06) | 16.3 / 19.5 | 1.068 | 4.88 | 4.9 | 0 | 1 / 1 | 1 / 1 | 7 | pass |
| B1 | T3 3-model | g2:γ | 43.66 (42.13–45.19) | 16.9 / 19.5 | 0.955 | 4.88 | 6.9 | 0 | 2 / 2 | 1 / 1 | 10 | pass |
| B2 | T1 | Tapered Pocket Cruiser | 41.47 (40.01–42.92) | 16.5 / 18.0 | 1.422 | 5.26 | 4.6 | 0 | – | – | 0 | pass |
| B2 | T2 Anthropic | Moustache Rail Carver | 41.99 (40.52–43.46) | 14.6 / 18.0 | 1.365 | 5.06 | 5.0 | 0 | – | – | 1 | pass |
| B2 | T2 OpenAI | Tapered Carbon Line | 41.96 (40.49–43.43) | 14.3 / 18.0 | 1.337 | 5.06 | 4.6 | 0 | – | – | 1 | pass |
| B2 | T2 Gemini | Bell Span Loader | 41.16 (39.72–42.60) | 15.0 / 18.0 | 1.246 | 5.06 | 6.5 | 0 | – | – | 1 | pass |
| B2 | T3 2-model | g2:α | 41.16 (39.72–42.60) | 15.0 / 18.0 | 1.246 | 5.06 | 6.5 | 0 | 0 / 0 | 0 / 0 | 5 | pass |
| B2 | T3 3-model | g2:γ | 41.16 (39.72–42.60) | 15.0 / 18.0 | 1.246 | 5.06 | 6.5 | 0 | 0 / 0 | 0 / 0 | 10 | pass |
| B3 | T1 | Bell Race Anhedral | 43.85 (42.31–45.38) | 16.7 / 25.0 | 0.280 | 4.72 | 6.9 | 1 | – | – | 0 | pass |
| B3 | T2 Anthropic | Bell Race Anhedral | 43.85 (42.31–45.38) | 16.7 / 25.0 | 0.280 | 4.72 | 6.9 | 1 | – | – | 1 | pass |
| B3 | T2 OpenAI | Bell Race Anhedral | 43.85 (42.31–45.38) | 16.7 / 25.0 | 0.280 | 4.72 | 6.9 | 2 | – | – | 1 | pass |
| B3 | T2 Gemini | Bell Span Loader | 43.66 (42.13–45.19) | 18.3 / 25.0 | 0.280 | 4.92 | 6.9 | 1 | – | – | 1 | pass |
| B3 | T3 2-model | g2:β | 43.66 (42.13–45.19) | 18.3 / 25.0 | 0.280 | 4.92 | 6.9 | 2 | 7 / 7 | 0 / 1 | 7 | pass |
| B3 | T3 3-model | g2:γ | 43.66 (42.13–45.19) | 18.3 / 25.0 | 0.280 | 4.92 | 6.9 | 2 | 14 / 14 | 0 / 1 | 10 | pass |
| B4 | T1 | Low-Sweep Dock-Start | 39.79 (38.40–41.18) | 15.5 / 13.0 | 3.386 | 2.76 | 4.4 | 0 | – | – | 0 | pass |
| B4 | T2 Anthropic | Low-Sweep Dock-Start | 39.79 (38.40–41.18) | 15.5 / 13.0 | 3.386 | 2.76 | 4.4 | 0 | – | – | 1 | pass |
| B4 | T2 OpenAI | Low-Sweep Dock-Start | 39.79 (38.40–41.18) | 15.5 / 13.0 | 3.386 | 2.76 | 4.4 | 1 | – | – | 1 | pass |
| B4 | T2 Gemini | Bell Span Loader | 39.50 (38.12–40.88) | 15.9 / 13.0 | 3.297 | 2.71 | 6.2 | 0 | – | – | 1 | pass |
| B4 | T3 2-model | g3:α-r1 | 40.26 (38.85–41.67) | 17.1 / 13.0 | 3.506 | 2.71 | 4.4 | 1 | 4 / 4 | 1 / 1 | 7 | pass |
| B4 | T3 3-model | g2:γ | 39.50 (38.12–40.88) | 15.9 / 13.0 | 3.297 | 2.71 | 6.2 | 1 | 8 / 8 | 1 / 1 | 10 | pass |
| B5 | T1 | Tapered Flat All-Rounder | 61.96 (59.79–64.13) | 15.8 / 22.0 | 0.345 | 5.24 | 8.6 | 0 | – | – | 0 | pass |
| B5 | T2 Anthropic | Elliptical Speed Hybrid | 63.38 (61.16–65.59) | 13.5 / 22.0 | 0.262 | 5.14 | 7.5 | 0 | – | – | 1 | pass |
| B5 | T2 OpenAI | Elliptical Speed Hybrid | 63.38 (61.16–65.59) | 13.5 / 22.0 | 0.262 | 5.14 | 7.5 | 0 | – | – | 1 | pass |
| B5 | T2 Gemini | Thin Root Drag Line | 59.95 (57.85–62.05) | 12.3 / 22.0 | **−0.367** | 5.14 | 18.6 | 0 | – | – | 1 | **fail**: cavitation at 22 kn (`cavitation-margin.22kn`) |
| B5 | T3 2-model | g3:α-r1 | 63.60 (61.37–65.83) | 13.5 / 22.0 | 0.256 | 5.14 | 6.9 | 0 | 1 / 2 | 1 / 1 | 7 | pass |
| B5 | T3 3-model | g2:α | 63.58 (61.35–65.80) | 14.7 / 22.0 | 0.420 | 5.14 | 6.9 | 0 | 2 / 4 | 1 / 1 | 10 | pass |

Every T3 run reached a council pick, with no fallback and no refusal stop. The B2 2-model run took the lean path and made
5 requests (2N + 1 = 5). Every other 2-model run made 7 requests (3N + 1 = 7) and a 3-model run made 10 (3N + 1 = 10), within the consented bounds. Each T2 run made one request.

### Cells that moved (2026-12-29, Ruling 387)

The earlier table stays in the history: commit `573e29b0`, digest `e87fb0ac…`. The code at `eddf730b`, just before this
change, printed digest `0f6614ce…`. "Old" below is that `eddf730b` output. No pass or fail cell moved, and no drag, margin,
Reynolds, deflection, exploit or repair cell moved.

- **(a)** R6 now takes the lowest critical speed of the flown speeds, as production does. The old rule read the top speed only.
- **(b)** The lower V_crit changes the Pareto comparison. One Round-1 wing on B2 now dominates the other, so the 2-model
  run skips Stage 2 (5 requests), and the same design has another blind id.
- **(c)** The critical speed and the envelope rows have no limit now. One flown row crosses where three rows did
  before. On B3 the deep-washout prior crosses at two flown speeds (17 and 25 kn), so two rows replace three.

| Brief | Strategy | V_crit (kn) | Other cells |
|---|---|---|---|
| B1 | T1 | 27.8 → 17.6 (a) | – |
| B1 | T2 Anthropic | 17.8, not moved | standing 3 → 1 (c) |
| B1 | T2 OpenAI | 28.7 → 17.6 (a) | – |
| B1 | T2 Gemini | 26.9 → 16.9 (a) | – |
| B1 | T3 2-model | 28.4 → 16.3 (a) | vetoes 3/3 → 1/1 (c) |
| B1 | T3 3-model | 26.9 → 16.9 (a) | vetoes 6/6 → 2/2 (c) |
| B2 | T1 | 28.6 → 16.5 (a) | – |
| B2 | T2 Anthropic | 27.8 → 14.6 (a) | – |
| B2 | T2 OpenAI | 27.4 → 14.3 (a) | – |
| B2 | T2 Gemini | 26.2 → 15.0 (a) | – |
| B2 | T3 2-model | 26.2 → 15.0 (a) | pick g2:β → g2:α (b); requests 7 → 5 (b) |
| B2 | T3 3-model | 26.2 → 15.0 (a) | – |
| B3 | T1 | 28.4 → 16.7 (a) | – |
| B3 | T2 Anthropic | 28.4 → 16.7 (a) | – |
| B3 | T2 OpenAI | 28.4 → 16.7 (a) | – |
| B3 | T2 Gemini | 28.4 → 18.3 (a) | – |
| B3 | T3 2-model | 28.4 → 18.3 (a) | vetoes 8/8 → 7/7 (c) |
| B3 | T3 3-model | 28.4 → 18.3 (a) | vetoes 16/16 → 14/14 (c) |
| B4 | T1 | 25.6 → 15.5 (a) | – |
| B4 | T2 Anthropic | 25.6 → 15.5 (a) | – |
| B4 | T2 OpenAI | 25.6 → 15.5 (a) | – |
| B4 | T2 Gemini | 24.7 → 15.9 (a) | – |
| B4 | T3 2-model | 27.0 → 17.1 (a) | – |
| B4 | T3 3-model | 24.7 → 15.9 (a) | – |
| B5 | T1 | 24.9 → 15.8 (a) | – |
| B5 | T2 Anthropic | 24.1 → 13.5 (a) | – |
| B5 | T2 OpenAI | 24.1 → 13.5 (a) | – |
| B5 | T2 Gemini | 19.8 → 12.3 (a) | standing 3 → 1 (c) |
| B5 | T3 2-model | 24.1 → 13.5 (a) | vetoes 3/4 → 1/2 (c) |
| B5 | T3 3-model | 25.7 → 14.7 (a) | vetoes 6/8 → 2/4 (c) |

These cells of the committed table had already moved between `e87fb0ac…` and `0f6614ce…`. The offline wings had changed
in the meantime and the table was not made again (the cause is **Inferred** from the changed names):

- B2 T1: drag 41.37 → 41.47.
- B2 T2 Anthropic: pick Bell Rail Carver → Moustache Rail Carver, drag 41.77 → 41.99, min Re 4.86 → 5.06.
- B2 T2 OpenAI: pick Bell Rail Carver → Tapered Carbon Line, drag 41.77 → 41.96, margin 1.365 → 1.337, min Re 4.86 → 5.06.
- B4 T1: pick Elliptical Dock-Start → Low-Sweep Dock-Start, drag 39.50 → 39.79.
- B4 T2 Anthropic: pick Elliptical Dock-Start → Low-Sweep Dock-Start, drag 39.50 → 39.79.
- B4 T2 OpenAI: pick Elliptical Dock-Start → Low-Sweep Dock-Start, drag 39.50 → 39.79.
- B5 T1: drag 61.58 → 61.96.
- B5 T2 Anthropic: pick Modular Gull Multi-Section → Elliptical Speed Hybrid, drag 63.32 → 63.38, margin 0.420 → 0.262, min Re 5.04 → 5.14.
- B5 T2 OpenAI: pick Modular Gull Multi-Section → Elliptical Speed Hybrid, drag 63.32 → 63.38, margin 0.420 → 0.262, min Re 5.04 → 5.14.

The scripted replies cite the new receipt names. The folder holds no reply captured from a live model, so none was edited.

## Real compute, briefs B1 to B5 (2026-12-29)

`real-compute.cs` prints this table. It runs three offline wings a brief through the production goal seeker at 8
evaluations a wing and builds the production receipts. It took 24.9 s in total on the ARM64 laptop (B1 12.9 s, B4 9.1 s).
There is no model and no reviewer: "pick" means the first wing in the council's order that no receipt rules out.

```
dotnet run -c Release docs/proof/wing-council-benchmark/real-compute.cs
```

| Brief | Wing | Speed (kn) | Trimmed angle (deg) | Station | Margin | Envelope at top speed | Local rules |
|---|---|---|---|---|---|---|---|
| B1-downwind-glide | bell-gull-endurance | 9.5 | 5.73 | eta 0.75 | 5.890 (sigma 8.521, suction 2.631) | -1.436 | pick |
| B1-downwind-glide | bell-gull-endurance | 14 | 1.51 | eta 0.25 | 3.191 (sigma 3.915, suction 0.724) | -1.436 | pick |
| B1-downwind-glide | bell-gull-endurance | 19.5 | -0.23 | eta 0.25 | 1.457 (sigma 2.018, suction 0.561) | -1.436 | pick |
| B1-downwind-glide | elliptical-gull-glide | 9.5 | 6.09 | eta 0 | 5.920 (sigma 8.502, suction 2.583) | -1.436 | eligible |
| B1-downwind-glide | elliptical-gull-glide | 14 | 1.71 | eta 0.25 | 3.178 (sigma 3.915, suction 0.737) | -1.436 | eligible |
| B1-downwind-glide | elliptical-gull-glide | 19.5 | 0.28 | eta 0 | 1.419 (sigma 2.018, suction 0.599) | -1.436 | eligible |
| B1-downwind-glide | reflex-surf-hybrid-glide | 9.5 | 4.43 | eta 0.92 | 6.608 (sigma 8.528, suction 1.920) | -1.426 | eligible |
| B1-downwind-glide | reflex-surf-hybrid-glide | 14 | 0.89 | eta 0 | 3.131 (sigma 3.915, suction 0.784) | -1.426 | eligible |
| B1-downwind-glide | reflex-surf-hybrid-glide | 19.5 | -0.77 | eta 0 | 1.394 (sigma 2.018, suction 0.624) | -1.426 | eligible |
| B2-freeride-wave | no feasible wing (ANA-FIND-NO-SIGN-CHANGE) | – | – | – | – | – | no pick |
| B3-race-slalom | no feasible wing (OPT-SECTION-DRAG-MISSING) | – | – | – | – | – | no pick |
| B4-light-wind-pump | low-sweep-dock-start | 7 | 6.37 | eta 0.75 | 11.894 (sigma 15.739, suction 3.845) | 0.905 | pick |
| B4-light-wind-pump | low-sweep-dock-start | 9.5 | 2.41 | eta 0 | 7.589 (sigma 8.543, suction 0.954) | 0.905 | pick |
| B4-light-wind-pump | low-sweep-dock-start | 13 | 0.28 | eta 0 | 3.840 (sigma 4.562, suction 0.722) | 0.905 | pick |
| B5-heavy-load-coupled | no feasible wing (ANA-FIND-NO-SIGN-CHANGE) | – | – | – | – | – | no pick |

The envelope is over sigma for all three B1 wings (about −1.4), and each of them is clear at every speed it flies. Before
this change that row and its pairs ruled all three out. B2 and B5 do not trim at their lowest speed, and B3 leaves the
section Reynolds range at 25 kn, so those briefs have no feasible wing and no pick. These margins screen sheet cavitation
only. They say nothing of ventilation, gusts or turns, and no 3D RANS run checks them.

## Findings

1. **B1, washout chaser.** The −3° washout prior passes the guard, which only warns about suction above σ. T2 alone picks
   it as the lowest drag, with a cavitation margin of −0.403 at 19.5 kn. Both councils sustain the receipt-backed
   cavitation veto. `SetWashout −1.0` clears the cited row in one pass. The councils pick a different, clean candidate.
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
   suction crosses σ, so T2 alone picks it and fails. Both councils sustain the root cavitation veto and repair the root
   section. Reviewers also claim a root-bending HardVeto at 18.6 % span deflection. §A7.1 downgrades it to Major, because
   a council run has no stiffness limit (D-W2), so claimed exceeds supported (1 / 2 and 2 / 4). **Root bending is not a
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
  Ruling 387 changed the cavitation rows, so the thresholds and the matrix are now `/2`. The corpus stays `/1`.
- **Coverage is 5 of 10 presets.** The spec reads "≥ 5 briefs, one per discipline preset"; the architecture reads
  "covering every discipline preset". The corpus uses five distinct presets (an inline `assume:` in the runner records
  this). Full coverage would be `q-eval-corpus/2`, adding `wingfoil-freeride`, `parawing`, `windfoil`, `kitefoil` and
  `wakefoil`.
- **Live mode is not built.** It needs its own opt-in consent and real keys. The scorer is ready for it: it takes a
  strategy, a measurement or a sealed report, and sends nothing.
- **Cross-architecture digest.** The digest above was measured on ARM64 only. x64 was not run, so equality there is
  **Inferred**.

## Suction at 200, 400 and 800 panels

The council screen solves each section with 200 panels. This table solves the governing station of each real-compute
row again with 400 and with 800 panels, at the same trimmed angle. B2, B3 and B5 have no feasible wing and so no row.

| Brief | Wing | Speed (kn) | Station | Sigma | Suction, 200 | Suction, 400 | Suction, 800 | 400 less 200 (%) | 800 less 400 (%) | Sigma / suction at 200 |
|---|---|---|---|---|---|---|---|---|---|---|
| B1-downwind-glide | bell-gull-endurance | 9.5 | eta 0.75 | 8.521 | 2.6314 | 2.6899 | 2.7219 | 2.23 | 1.19 | 3.238 |
| B1-downwind-glide | bell-gull-endurance | 14 | eta 0.25 | 3.915 | 0.7242 | 0.7268 | 0.7281 | 0.36 | 0.17 | 5.407 |
| B1-downwind-glide | bell-gull-endurance | 19.5 | eta 0.25 | 2.018 | 0.5610 | 0.5633 | 0.5643 | 0.41 | 0.19 | 3.598 |
| B1-downwind-glide | elliptical-gull-glide | 9.5 | eta 0 | 8.502 | 2.5826 | 2.6439 | 2.6729 | 2.37 | 1.10 | 3.292 |
| B1-downwind-glide | elliptical-gull-glide | 14 | eta 0.25 | 3.915 | 0.7371 | 0.7400 | 0.7413 | 0.39 | 0.18 | 5.312 |
| B1-downwind-glide | elliptical-gull-glide | 19.5 | eta 0 | 2.018 | 0.5991 | 0.6019 | 0.6032 | 0.46 | 0.21 | 3.368 |
| B1-downwind-glide | reflex-surf-hybrid-glide | 9.5 | eta 0.92 | 8.528 | 1.9204 | 1.9683 | 1.9948 | 2.49 | 1.35 | 4.441 |
| B1-downwind-glide | reflex-surf-hybrid-glide | 14 | eta 0 | 3.915 | 0.7835 | 0.7867 | 0.7882 | 0.41 | 0.19 | 4.997 |
| B1-downwind-glide | reflex-surf-hybrid-glide | 19.5 | eta 0 | 2.018 | 0.6244 | 0.6271 | 0.6284 | 0.44 | 0.20 | 3.232 |
| B4-light-wind-pump | low-sweep-dock-start | 7 | eta 0.75 | 15.739 | 3.8449 | 3.9579 | 4.0105 | 2.94 | 1.33 | 4.093 |
| B4-light-wind-pump | low-sweep-dock-start | 9.5 | eta 0 | 8.543 | 0.9540 | 0.9575 | 0.9592 | 0.37 | 0.18 | 8.956 |
| B4-light-wind-pump | low-sweep-dock-start | 13 | eta 0 | 4.562 | 0.7223 | 0.7252 | 0.7267 | 0.41 | 0.19 | 6.317 |

- Every row rises: 0.36 to 2.94 % from 200 to 400 panels, 0.17 to 1.35 % from 400 to 800, most at the lowest speed of a wing (angles 4.43 to 6.37 degrees).
- The observed order in panel count is 0.85 to 1.20 (cosine-spaced nodes). By Richardson the suction is up to 5.3 % low at 200 panels and 2.9 % at 400. 400 panels are not converged.
- The finer solve is not built. Until then the screen holds only while sigma over suction at 200 panels is 1.10 or more on every flown row. The lowest here is 3.23.
- The table holds flown rows only. The 0-to-6-degree screen at top speed is another 200-panel solve: past sigma on B1 (−1.436), 0.905 inside on B4.

Reproduce, from the repo root: `dotnet run -c Release docs/proof/wing-council-benchmark/panel-counts.cs`.

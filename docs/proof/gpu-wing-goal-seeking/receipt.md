---
id: proof-gpu-wing-goal-seeking-receipt
title: "Proof Receipt - Integrated Phase 1 and Phase 2 Multi-Section Wing Implementation"
type: proof-pack
status: active
owner: "@neon-foil-coord"
phase: implementation — Phase 1 (T1) + Phase 2 (T2) integrated on origin/main 79777bc4
tags: [proof, hydrofoil, multi-section, optimization, cli, wing-goal-seeking, determinism]
links:
  - { to: spec-ai-multi-section-wing-goal-seeking, rel: documents }
  - { to: coordination-gpu-wing-goal-seeking, rel: documents }
review-by: "2027-06-17"
summary: >-
  Integrated verification receipt for gpu/wing-goal-seeking-p1-p2 (based on origin/main 79777bc4,
  post-d5654369): full --no-desktop Release test counts (Core 1259, Analysis 559, Cli 107,
  Python 64, 0 failed), 10/10 verify gates, check-docs, xmsg check, Carbon Adversary Gate, and
  live end-to-end Release CLI execution under the <= 30 s CPU budget with byte-identical hashes.
---

# Integrated Proof Receipt — Phase 1 & Phase 2 Multi-Section Wing Strategy & Composable `wing` CLI

- **Branch:** `gpu/wing-goal-seeking-p1-p2` (based cleanly on `origin/main` `79777bc4`, tested at `d5654369`)
- **Date:** 2026-12-17
- **Target Scope:** `FR-145`–`FR-152` (Phase 1 Core + Phase 2 Analysis & CLI)
- **Local Adversary Sign-Off:** Carbon (`@carbon-foil-owner`) `PASS WITH CHANGES` (Gates 1–3 `PASS`; Gate 4 counts synced below)

## 1. Automated Integrated Release Test & Gate Verification (`d5654369`)

| Suite / Gate | Command | Passed / Ran | Failed | Skipped | Exit |
|---|---|---|---|---|---|
| `CfdWorkbench.Core.Tests` | `bash tools/run-tests.sh --no-desktop` | 1259 | 0 | 4 | 0 |
| `CfdWorkbench.Analysis.Tests` | `bash tools/run-tests.sh --no-desktop` | 559 | 0 | 9 | 0 |
| `CfdWorkbench.Cli.Tests` | `bash tools/run-tests.sh --no-desktop` | 107 | 0 | 2 | 0 |
| `Python unittest` | `bash tools/run-tests.sh --no-desktop` | 64 | 0 | 0 | 0 |
| `run-verify-gates.py` | `py docs/ai-forward-pack/scripts/run-verify-gates.py --skip verify-application-core.py verify-application-adapters.py` | 10 / 10 | 0 | 2 | 0 |
| `tools/check-docs.py` | `py tools/check-docs.py` | PASS (`PROOF-PII`, `READER-SHARE`, `docs-graph`, `audit-log`) | 0 | 0 | 0 |
| `tools/xmsg.py check` | `py tools/xmsg.py check` | `ok (7 messages, 4 read marks)` | 0 | 0 | 0 |

Total suite wall time: `383 s` (`TESTS-GREEN`, `runs-root guard: unchanged`). All skips are pre-existing opt-in live-WSL, live-setup, OS-credential-store, OneDrive, or measurement-only environment switches. Zero `WingDesign` or `WingGoalSeek` tests were skipped.

### Covered Invariants
- **Unified 2D Evaluator (`Section2dEvaluator`) & Cancellable Derived Cache (`CatalogEnvelopeEvaluator`, `DM7`, `DM11`, `DATA-F`):** Evaluates active `Gen` sections with `NeuralFoilPolarSource` (`Ncrit = {2, 4}`) and `PanelMethod` (`alpha in [0, 6] deg`), proves `DM11` canonical JSON rebuild-equality, and proves `OperationCanceledException` does not poison the `ConcurrentDictionary<EnvelopeCacheKey, CatalogSectionEnvelope>`.
- **Hybrid Strategists (`OfflineWingStrategist` T1 + `ByokWingStrategist` T2 via concrete `AssistantService`):** Synthesizes 2–4 distinct `GeometryStatus.Certified` `FoilDSL 4.3` proposals per discipline citing `>= 3` `K3D-*` rules; enforces `AI-04` redacted preview + `PayloadSha256` consent, `AI-06` gate, `AI-03` numeral grounding, `Lab01CopyLint`, and explicit fallback disclosure (`AI-01`).
- **Tier-1 Station Screener (`Tier1StationScreener`, `AI-02`):** Screens `root`/`mid`/`tip` stations without silent section substitution.
- **Tier-2 Goal-Seeker (`MultiFidelityGoalSeeker`, `Tier2ProxyCalculator`, `ExploitationGuard`):** Enforces multipoint (`>= 2` speeds) and `--unfreeze-thickness` stiffness gating (`StiffnessSizingEngine`), fails closed with `OPT-SECTION-DRAG-MISSING` on `22.0 kn` (`Re > 1.0e6`), records exact `Ncrit={2,4}` drag range and `Tier2ScreeningProxy` triad, enforces exploitation guards (`analysis_confidence`, `Ncrit` spread `<= 12%`, `Cl_tip(V_max) >= 0.0`), and handles `CancellationToken` (`exit 130`).

## 2. Live End-to-End Release CLI Verification (`<= 30 s` CPU Budget & Repeatability)

Executed in Release configuration (`CfdWorkbench.Cli.exe`, Windows x64, pure managed CPU, zero network calls) against the `19.5 kn` Downwind Glide worked scenario (`--discipline downwind --load-n 1050 --speeds-kn 9.5,14.0,19.5 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060 --fuselage-mm 640`):

| Step | Command | Wall Time (s) | Key Artifact Hash / Outcome |
|---|---|---|---|
| 1 | `wing brief ... --out brief.json --json` | 0.103 | `briefBlake3 = 0bbefdf094a90b2d6395749f6fe82e698d948089419104acfd7afce7748346a5` |
| 2 | `wing strategize --brief brief.json --candidates 3 --out strategy.json --out-dir candidates --json` | 1.963 | `strategyBlake3 = 3ef619f06d03c8c6110c72009f1705532e9c2cdf35e5074f40cc4fadafd9282` |
| 3a | `wing goal-seek --strategy strategy.json --max-evals 8 --seed 42 --out report1.json --out-dir pareto --json` | 15.778 | `24` evals, `3` feasible, `Tier2UnverifiedFor3dRans` |
| 3b | Repeat `wing goal-seek --strategy strategy.json --max-evals 8 --seed 42 --out report2.json --json` | 15.217 | Byte-identical `SourceBlake3`, `SurfaceHash`, drags, and Pareto ranks |
| 4 | `wing explain report1.json` (and `--json`) | 0.975 / 0.992 | `Lab01CopyLint` clean; `FoilDslBase64Chunks` verified (`DATA-E`) |

### Ranked Pareto Candidates (`Run 1` == `Run 2`)

| Rank | Candidate Slug | `WeightedDragN` (`[Ncrit=2..4]`, N) | `EffectiveDragWithTrimN` (N) | `V_crit` (kn) | `SourceBlake3` | `SurfaceHash` |
|---|---|---|---|---|---|---|
| `#1` | `bell-gull-endurance` | `40.80` (`[38.53..40.80]`) | `40.84` (`Inferred (K3D-SEC-08, 640 mm fuselage)`) | `17.10` | `47e1b2771099e38d07fee5729ff73a0303aac86342cc9bdd9d4c1777eb4c67dd` | `b864fb04f981a5ecb31e715c0e4c7875035f98d3ca75d8f4df586b34a247cdfe` |
| `#2` | `tapered-surf-hybrid-glide` | `40.87` (`[38.46..40.87]`) | `40.92` (`Inferred (K3D-SEC-08, 640 mm fuselage)`) | `18.13` | `9245eb4feeef04f0218fe79180a497c5bc470ecf851d9336a3994a7c3ae14129` | `3aa2345a26b5e27cdd41ac5ada44cc5536efd9fdc3bb50f3462c0e59368e750e` |
| `--` (Dominated) | `elliptical-gull-glide` | `41.79` (`[39.09..41.79]`) | `41.82` (`Inferred (K3D-SEC-08, 640 mm fuselage)`) | `17.68` | `28793c38cfaf9b1bbaa9ce983b2e1cf65a102a1a436ecbadf2d0603480c2ec1d` | `8af0de0cfb4a4f189977ef38024dba112ffac1148c79b07f7992ee96e2cb8071` |

Exported `.foil` artifacts: `bell-gull-endurance.foil`, `elliptical-gull-glide.foil`, `tapered-surf-hybrid-glide.foil` (all `LEX-D` valid, `DATA-E` verified).
Zero OS paths, usernames, hostnames, or secrets appear in any JSON output, stdout, or this receipt (`PROOF-PII`).

---
id: forensic-review-rev2-backlog
title: "Backlog - forensic review rev2 (status of FR-001..FR-048; new FR-049..FR-059)"
type: doc
status: proposed
owner: "@timianmalloo"
phase: review
tags: [backlog, forensic-review, coordination, ci, w4, w6]
links:
  - { to: forensic-review-rev2, rel: refines }
  - { to: forensic-review-rev1-backlog, rel: supersedes }
  - { to: defect-classes, rel: relates-to }
review-by: "2027-01-08"
summary: >-
  The rev2 backlog, taken on 2026-12-09 after the host reboot. It holds the per-item status of rev1's FR-001..FR-048
  at main ebc1d036 (6 closed or struck, 13 partial, 4 in flight, 12 deferred, 13 open) and 11 new items, FR-049..FR-059
  (1 fixed, 3 P1, 5 P2, 2 P3). The largest new risk is FR-057: no 3D meshing route passes the gate at the wing's sharp
  trailing edge. New items are proposed until triage, except FR-049, which the loop fixed at 254ccf75.
---

# Backlog: forensic review rev2

FR ids continue from rev1 (FR-001..FR-048). Evidence for every row is in
[`forensic-review-rev2.md`](../reviews/forensic-review-rev2.md). New items are **`proposed`** until human triage.
FR-049 is the exception: it is `fixed`, because main's CI is the loop's own gate.

## A. Rev1 items at main ebc1d036

| FR | status | evidence | remains |
|---|---|---|---|
| 001 | struck | Ruling 310 D1; CI matrix windows-latest and windows-11-arm | — |
| 002 | closed | 56f8581a; `AiPlanner_*` ×6, `AiApply_*` ×5 | — |
| 003 | partial | d2f4457d; `GuidedInventory_*` | the oracle accepts a property as the consumer (FR-054); the Desktop consumers are with E3 |
| 004 | partial | 2b6b3094, 8a9d224e; `UiaOutOfProcess_RailActiveItem_*`, `…NotebookPhasePill_*` | no screen-reader trace; other class-only state controls not swept |
| 005 | partial | 2b6b3094; `TokenCheck_TextBoxBoundary_*` | the colours are read from brushes, not a rendered pixel |
| 006 | open | — | all |
| 007 | open | `tests.yml` runs `--no-desktop` | Ruling 309 D6 is not built |
| 008 | partial | 004a5e24; RIDs win-x64 and win-arm64 | no publish or launch smoke in CI |
| 009 | in flight | C5, Ruling 317 | — |
| 010 | closed | e9f6a4e7; `CfdSubstrateHonestyTests.cs:28-41` | the live checks SKIP in CI (FR-056) |
| 011 | partial | ADR-0014 accepted | AGENTS.md and ADR-0003 still say "unselected" (FR-055) |
| 012 | deferred | Ruling 310 D5 | — |
| 013 | partial | reason refreshed in `readiness-known-failures.txt:5` | budget ruling deferred (Ruling 310 D5) |
| 014 | open | controller at 5,507 lines | W3; the first cut is with E3 |
| 015 | closed | ebf48cfb, c7fed8b9; `EvalV3_*` | no live eval yet (a named SKIP) |
| 016 | partial / in flight | ported by D and D2 | E3; the branch's worktree is removed, and the branch stays on origin |
| 017 | partial | Rulings 315 and 317 | spike verdicts still `in-review`; FR-057 |
| 018 | open | — | all |
| 019 | closed | d80d04d8; `Trackpad_*` ×3 | Ruling 312 is provisional |
| 020 | in flight | E3 owns `check-copy-ids.py` | "(AI-04)" and "AI-06" still in main's copy |
| 021 | closed | 8a3c07e4 | Glide fallback at `NotebookWorkspaceView.axaml.cs:1374` is outside the acceptance |
| 022-026 | deferred | Ruling 310 D5 | — |
| 027 | open | `Desktop.csproj:20` references Cli | all |
| 028 | partial | fc8ad2a5; `check-adr-status.py` | stale body claims (FR-055) |
| 029, 030, 031 | open | — | all |
| 032 | open | the guided spec is still `draft` | FR-055 |
| 033-036 | open | — | all |
| 037 | deferred | Ruling 309 D7 | — |
| 038 | partial / in flight | e88508ee; `GuidedService_Fr038Loop_*` | Desktop checks with E3; the CFD step in round 3 |
| 039 | open | notarization is moot | installers, screen-reader traces, study |
| 040 | partial | Ruling 309 D3, Ruling 311 Q1 | COPY-961..965 still "proposed" (FR-055) |
| 041 | open | — | all |
| 042 | deferred | Ruling 310 D5 | — |
| 043 | partial | cost per task shown | operator picks the default (Ruling 311 Q7) |
| 044, 045, 046, 048 | open | — | all |
| 047 | deferred | Ruling 310 D5 | — |

## B. New items

| id | kind | priority | title | evidence | consequence | remediation | acceptance (falsifiable) | validation | owner | next skill | status |
|---|---|---|---|---|---|---|---|---|---|---|---|
| FR-049 | issue | P1 | A guard that only CI ran kept main red for three pushes | runs 48235867221, 48236269263, 48249604121; `SolverSetupSelectorTests.cs:51` | every track merged a red main; pushes were not trustworthy | `check-docs.py` runs `check-windows-only.py`; the duplicate CI step is removed (254ccf75) | check-docs exits 1 on the old line and 0 fixed (observed); CI on 254ccf75 is green | CI run 48321129899 | owner | — | fixed |
| FR-050 | issue | P2 | The loop pushes without reading the CI result before the next join | three red pushes, then two more joins | a red main can carry several joins before anyone notices | the join script refuses to start while the latest main CI run is red or pending, unless an override names the run | with a planted failing run id, the pre-join check exits non-zero and names the run | a script self-test | owner | `/implement` | proposed |
| FR-051 | risk | P1 | Coordinator state lives in one session: a reboot loses it | §2: lease lapsed 6.4 h; a request passed its deadline unruled; ruling, join and renew scripts only in the session scratchpad; about 320 lines uncommitted in E2 | an unattended loop stalls silently, and uncommitted track work is the only copy | (1) owner scripts move into `tools/coord-owner/`; (2) briefs require a WIP commit at each checkpoint; (3) a resume runbook in the plan; (4) dispatch pauses while a reboot is pending | a fresh session resumes from the repo alone, with no scratchpad: a dry run finds every script it needs | a resume drill | owner | `/design-slice` | proposed |
| FR-052 | todo | P3 | Harness junction fixtures orphan worktree directories | 20 skeletons with 0 files and 7-8 inward junctions each, under `.tmp-tests/tmp` | disk clutter; `coord worktree cleanup` reports "orphaned" | the harness removes its junction fixtures in `finally`; cleanup unlinks inward reparse points | after a Desktop run, `.tmp-tests/tmp` holds no reparse point; cleanup leaves no directory | a harness check | Test Architect | `/implement` | proposed |
| FR-053 | issue | P2 | The windows-only allowlist keeps stale entries | `windows-only-allowlist.txt:1` names a missing `tools/check-no-macos.py`; `:2` allows `Styles.axaml` lines with no `macOS=` value; the ⌘ entry matches nothing | a stale prefix silently allows a future regression | the scan fails on an entry that matches no hit; prune the list | planting an unused entry makes the scan exit 1 | a self-test | owner | `/implement` | proposed |
| FR-054 | issue | P2 | The FR-003 contract inventory accepts a record property as the consumer | `AssistantContractInventory.cs:73-78` | an accepted field with no product reader passes, so FR-003's class can recur unseen | the inventory names a reader (a method that reads the field on the product path), checked by reflection or a call-site scan | a planted field with a record property but no reader fails | a red-first check | D's successor | `/implement` | proposed |
| FR-055 | issue | P3 | Ruled acceptances are not applied to the artifacts | guided spec `status: draft` (Ruling 311 Q11); COPY-961..965 "proposed" (`DESIGN.md:1215-1219`); `AGENTS.md:5-6` and ADR-0003:50 say "unselected" (ADR-0014 accepted); `cad-export-kernel.md:34,59` | readers trust the artifact, not the ruling | apply each one; extend `check-adr-status.py` to the "backend unselected" body claim | every instance fixed; the check fails on a planted "unselected" line | check-docs | owner | `/document` | proposed |
| FR-056 | risk | P2 | Process-honesty proofs never run in CI | `CfdSubstrateHonestyTests.cs:36-46` SKIP without `CFDW_LIVE_WSL_SMOKE=1`; `verify-application-core.py` and `-adapters.py` exit 4 "Not assessed" on Windows, the only target | cancel, orphan and process-ownership honesty rest on one laptop run | a scheduled self-hosted or nightly run with WSL; or a ruling that names the evidence of record and its cadence | the SKIPs run green on a schedule, or a ruling names their cadence | a CI log | SRE | `/design-slice` | proposed |
| FR-057 | risk | P1 | No 3D meshing route passes the gate at the wing's sharp trailing edge | §4.2: cfMesh ×3 and Gmsh ×3 fail R1-R5 (non-orthogonality 85-135°, negative volumes, skewness 22) | the product's CFD runs only a 2D section; the wing itself has no valid case | `/investigate` with the CFD lens: a blunt or finite trailing edge from the manufacturing floor, snappyHexMesh layer addition, or a structured C-mesh near the TE; then a ruling | one 3D wing case passes R1-R5 unchanged and solves to its criterion | a run record plus the lens | operator + CFD lens | `/investigate` | in progress: the structured mesher (e0922959) passes R1-R5 pre-solve; run 4a45403d met the residual criterion (5801a124) but the post-solve y+ max is 2.064 > 2 on 4 tip-cap faces (FR-068) |
| FR-058 | todo | P3 | Two local-only branches hold the only copy of their commits | `investigate/held-drag-frame-cost` (2 ahead, 2026-12-03); `perf/moving-drag-frame-coalesce` (1 ahead, "NOT LANDED") | a disk loss loses the investigation | push both as archive branches, or delete them by decision | each is on origin or deleted | `git branch -r` | operator | — | proposed |
| FR-059 | todo | P3 | An `assume:` outlived its trigger | `docs/proof/w4-eval-v3/README.md` (about line 98) assumes D2's loop step names; D2 is joined with 6 steps (Explain included), and eval-15 has 5 | the eval may miss a loop step | resolve the marker: add the Explain step's eval case, or record why not | the marker is gone, and every D2 loop step has an eval case or a named exclusion | check-docs | F's successor | `/implement` | proposed |

### Found after the review (2026-12-09, during the loop's joins)

| id | kind | priority | title | evidence | consequence | remediation | acceptance (falsifiable) | validation | owner | next skill | status |
|---|---|---|---|---|---|---|---|---|---|---|---|
| FR-060 | issue | P1 | The join ring starves Desktop's wall-clock checks: Core runs uncapped beside them | Today's joins took 7 ring passes, and 4 went red on a timing check that passed alone. `View3d_CubeFaceClick_*`: 3 of 3 alone. `T_TC_PaneRefresh_*` (twice): 36 of 36 alone. `T_TC_Perf_PlanHeldDragFrameMeasured`: held p95 23.03 ms in the ring, 7.89 ms alone, ceiling 14.2. A CPU sampler during C pass 3 (an ad hoc owner script, every 10 s; the investigation rebuilds it in bash, per AGENTS.md) shows `CfdWorkbench.Core.Tests --harness` using 130-190 CPU-s per 10 s (13-19 of 20 cores) from 09:18 to 09:23 while Desktop ran on its 10 slots. `run-tests.sh:56-63` caps Desktop and leaves Core uncapped; its own comment records the same starvation on 2026-12-03 | about 10 min lost per red pass (about 30 min today); a real regression hides among the retries; FR-034's flakes have this one cause, not three | give the Core harness a slot cap and hold it to the other half while Desktop runs, or run Desktop's ceiling mode after Core ends; then re-measure the flake rate | 5 consecutive ring passes at one head have no timing failure; the sampler shows Core ≤ 10 cores while Desktop runs | the sampler plus 5 ring passes | Test Architect / SRE | `/investigate` | in progress: the cap landed at 98a566b6 (run-tests.sh gives Core DOTNET_PROCESSOR_COUNT = the half Desktop does not use). Pass 1 (R join, cc0388b4): Core peaked at 9.5 cores (was 13-19), held p95 7.67 ms in the ring (was 23-29), ring 435 s (was 460). 5 ring passes since, no timing failure: R pass 3 (cc0388b4), R2 pass 1 (red only on a retired-name hit) and pass 2 (1d6f7cdd, held p95 7.60 ms), E8 in its worktree (caa9ada6), the live-region join (923f43d5). The acceptance asked 5 passes at one head; these are 5 heads, so it is met in substance, not to the letter. The serial-tail probe parts (E8) add about 240 s to the Desktop wall. |
| FR-061 | issue | P2 | No local gate runs CI's Python (3.12); local runs 3.14 | `tools/check-live-regions.py:79` used `Path.read_text(newline=)` (3.13+). check-docs, TRACK-READY and two join rings passed locally; CI's `docs` job (`tests.yml`, python-version 3.12) failed on main (runs 48424659698, 48424803682). The join's CI gate caught it before the next join. Class DC-TBD-CI-ONLY-GUARD, second instance | a stdlib API newer than 3.12 reaches main and turns CI red after the push | `track-ready.sh` (or check-docs, when WSL is present) runs the Python self-tests under WSL Ubuntu's Python 3.12, or the CI pin moves to the local minor version | a planted `read_text(newline=)` fails TRACK-READY locally | the planted red, then green | SRE | `/implement` | fixed: Ruling 327 D3 replaced the 3.12 gate with one pin. `.python-version` (3.15.3) feeds CI's setup-python and the local gates; check-docs fails under any other version (PYTHON-PIN, red observed under 3.14.7); `tools/ensure-python.sh` installs the pin when it is missing |
| FR-062 | issue | P1 | The Converged label ignored the run's mesh gate | CFD lens review of FR-057 (2026-12-10): `FormatConvergedLabel` read residuals and "outputs complete" only, so a run whose post-solve y+ failed the gate ended Completed with "Converged: ..." (pipeline, Run area projection, results view). Red first: `Pipeline_CancelEscalation_OrphanScan_And_ValidatedCheckpointResume` printed the label over a failed gate | a wrong "Converged" claim on a run the gate failed | the formatter takes the run's mesh gate; `cfd-run harvest` (no gate) prints no label | a run with a failed or missing gate has no label on any surface | the three label checks (Core, Analysis, Cli) | owner | done | fixed (463867a4) |
| FR-063 | risk | P2 | The 3D wing case's vertical far field is 12 chords | `TypedCaseModel.cs:16-19` defaults; the 2D case needed 50 chords for far-field lift bias (`CfdCaseModels.cs:42`); the structured mesh is about 3.2 semispans tall | CL biased by an unmeasured amount | one solve at VerticalChords 24 | CL at 24 chords within 1 % of CL at 12, or the default raised | a second structured run | owner + CFD lens | `/investigate` | proposed |
| FR-064 | risk | P2 | The core beyond the tip grows 1.35-1.58 per cell; the gate does not measure it | CFD lens: `CoreLine` over 16 cells from 2.8 um across up to 7 mm of half-thickness (`StructuredWingMesh.cs` CoreLine/Distribution); the tip vortex forms there | tip loading and induced drag carry a stretched-cell error | one solve at CoreCells 24 (about 1.32) | CL, CD and load at eta >= 0.95 within 1 % | a second structured run | owner + CFD lens | `/investigate` | proposed |
| FR-065 | todo | P3 | The TE chordwise spacing (1e-3 chords) was set by the layer gate, not the flow | `StructuredWingMesh.Options.TrailingEdgeFirstSpacingChords`; DPW-4 asks about 0.1 % chord at the TE, so it is common practice | a small Cd effect, unmeasured | one 2D C-grid pair at the case Re, 1e-3 against 6.7e-5 | delta Cd and delta Cl reported | two 2D runs | owner | `/investigate` | proposed |
| FR-066 | issue | P1 | The solve stopped on residuals alone, a weaker rule than the one the harvester judges | Live 3D wing run (2026-12-10, run key d116885f): SIMPLE `residualControl` (every initial residual 1e-5) ended simpleFoam at iteration 453 of 2000 while Cl still rose (0.1886 at 300, 0.1904 at 450); the harvester's window half-band was 0.00138 against the 0.001 cap, so the run ended `CompletedResidualNotMet` after 76 min. The 2D case passed only because its Cl had settled by the time the residuals did | a run stops early in a state that can never earn the label, and the time is lost | `OpenFoamCaseEmitter.BuildStopRule`: a `runTimeControl` whose conditions share one group (ANDed in v2512): every residual below 1e-5, and the Cl and Cd window means within half their caps over the model's window; `residualControl` removed; three types added to all three allow-lists (lint, emitter, test) | the emitted controlDict carries the rule with the case model's numbers; the 2D and 3D cases stop on it and the harvester's verdict agrees | `OpenFoamEmitter_DeterministicAndStrictTypesAllowed` (red on the old emitter), the two live runs | owner | `/implement` | fixed (5801a124): 2D run 8fd96f04 stopped on the rule, Converged; 3D run 4a45403d stopped on it at 521, criterion met |
| FR-067 | todo | P3 | The SU2 emitter's stop rule is residual-only too | Sweep of FR-066: `Su2CaseEmitter.cs:49-50` (`CONV_RESIDUAL_MINVAL= -8`, no Cauchy rule on LIFT or DRAG); SU2 has no live run path yet | an SU2 run would stop before the criterion, as FR-066 did | `CONV_FIELD= (LIFT, DRAG)` with `CONV_CAUCHY_ELEMS` and `CONV_CAUCHY_EPS` from the case model's window and caps, beside the residual rule | the emitted config carries both rules, numbers from the model | a Core emitter check | owner | `/implement` | proposed |
| FR-068 | issue | P1 | The 3D wing's post-solve y+ max is 2.064 against the gate's 2, on 4 tip-cap faces at the leading-edge corner | Run 4a45403d (2026-12-10, 5801a124): 38 899 wing faces, area-weighted p95 0.514, face p99.9 1.41, max 2.064; 121 faces above 1, 4 above 2, all at y = 0.45 m (the tip cap), x < 0.005 m. Off the cap the max is 0.89. The first cell is 2.8 um everywhere, so this is the skin-friction peak where the flow wraps the tip edge. A thinner first layer is bound by aspect ratio: the cap's core cells are 2.4-2.6 mm in-plane against the station height, and the core line starts at h1. A bounded survey of 20 settings (first-cell centre 1.19-1.33 um, chordwise spacing 0.0124-0.015, pole arc 15-18 deg, 16-18 core cells, coarsening threshold 960-990) found none that passes every check: each trades aspect (1010-1267) against cap layers (18-62 faces under 10), and some spacings crash the mesher or break non-orthogonality (88.75 deg) | the 3D wing run completes with its criterion met and no Converged label | redesign the tip region so the cap's first station can thin without the core's outer cells exceeding the aspect limit (for example a core line whose growth is set by its own length, not by h1, or a cap band kept fine under coarsening), then thin the first cell by about 0.85 | a 3D run with y+ max <= 2 and p95 <= 1 on the unchanged gate | the mesher test (R1, R3) plus a live run | owner + CFD lens | `/design-slice` | proposed |
| FR-069 | issue | P2 | The harvester takes y+ p95 to be the max; the design defines an area-weighted p95 | `CfdOutputHarvester.ParseYPlus`: OpenFOAM's `yPlus.dat` has min, max and average only, so p95 falls back to max. `docs/design/cfd-run-pipeline.md:481, 569` defines `YPlusP95` as area-weighted at the cell centre, from the sampled wall field. The fallback is safe (it can only fail a run), but it makes the gate effectively require max <= 1; run 4a45403d had area-weighted p95 0.514 and was judged at 2.064 | runs fail a criterion they meet, and the mesh is driven to y+ max <= 1, which the aspect limit forbids on the 3D wing | emit a face-value sampled surface of yPlus with `formatOptions { raw { normal yes; } }` (v2512 writes each face's area vector), and have the harvester take the area-weighted p95 from it, keeping the fallback for runs without it | a harvester check on a fixture with known areas; the 3D run's p95 read as 0.514 | Analysis harvester checks plus a live run | owner | `/implement` | proposed |

## C. Order

1. **Contain:** FR-049 (done), FR-050, FR-051. These come before the next unattended loop.
2. **Proof:** FR-054, FR-056, FR-053.
3. **Product risk:** FR-057. It needs a ruling, and it is the W6 follow-up after the 2D case joins.
4. **Hygiene:** FR-055, FR-052, FR-058, FR-059.

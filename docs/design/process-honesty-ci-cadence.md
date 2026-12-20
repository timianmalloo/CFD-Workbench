---
id: design-process-honesty-ci-cadence
title: "Design: Process-Honesty Evidence-of-Record Cadence (FR-056, Ruling 368)"
type: design
status: proposed
owner: "@t26-fr056"
phase: design — Wave 3d (Ruling 368)
tags: [fr-056, wsl, process-honesty, cadence, ci, openfoam]
links:
  - { to: rulings, rel: depends-on }
  - { to: design-cfd-run-pipeline, rel: refines }
  - { to: proof-w6a-valid-case, rel: depends-on }
  - { to: proof-fr060-ring-isolation, rel: relates-to }
review-by: "2027-06-20"
summary: >-
  Ruling 368 names the evidence of record for the two live WSL process-honesty checks that
  GitHub-hosted windows-latest and windows-11-arm CI skip, and for the Windows-only exit-4
  skip of verify-application-core.py and verify-application-adapters.py. The committed receipt
  is the PASS pair in docs/proof/w6a-valid-case/HANDOFF.md at 8faa09b4. tools/check-process-honesty-cadence.py
  pins the launch, tree-kill, and orphan-scan files and fails closed when those bytes change
  without a new receipt or a ruling authorize line. The gate launches no WSL and no dotnet.
---

# Design: Process-Honesty Evidence-of-Record Cadence (`FR-056`, Ruling 368)

**Status:** Proposed (`IO1`). Ruling 368 authorizes this note in place of a scheduled self-hosted WSL runner. The note names the committed receipt, the files a later change must re-prove, and the gate that fails closed when those files move.

## 0. Decision

`FR-056` gives two remediations: run the skipped live checks on a schedule, or have a ruling name the evidence of record and its cadence. Ruling 368 takes the second. This design is that naming. It does not edit the workflow, `join.json`, or the backlog row. The coordinator updates the `FR-056` status at join.

The cadence window is the tree itself. A byte change to a watched substrate file is stale in that same tree unless the tree also updates the pin from a new live receipt, or adds an authorize line that cites a ruling heading. There is no calendar grace.

## 1. Why GitHub-hosted CI skips the live honesty checks

| Fact | Observation | Source | Confidence |
|---|---|---|---|
| The two live checks are opt-in | `CfdSubstrate_Live_OrphanScanAndTreeKillEscalation` and `CfdSubstrate_Live_CancelDuringSimpleFoam_IndependentObserver` run only when the process is Windows and `CFDW_LIVE_WSL_SMOKE` is exactly `1`. Otherwise the harness prints `SKIP` for both names. | `tests/CfdWorkbench.Analysis.Tests/CfdSubstrateHonestyTests.cs:48-58` | **Verified** |
| CI never sets that variable | The harness job on `windows-latest` and `windows-11-arm` runs `bash tools/run-tests.sh --no-desktop`. The job env sets telemetry opt-out and `DOTNET_NOLOGO` only. | `.github/workflows/tests.yml:14-32` | **Verified** |
| The live path needs a qualified WSL 2 distro | `LiveDistro` is `CfdSubstrateQualification.SetupDistro`. With no stored survey that is `RouteCatalogue.WslDistroName`, `cfdw-openfoam2512`. A stored survey uses `PickWslDistro`, so the neutral name comes first and a hand-installed `cfdw-openfoam2512-arm64` still qualifies (Ruling 339). The live methods start `wsl.exe -d` that distro. | `CfdSubstrateHonestyTests.cs:29`, `CfdRunSubstrateFactory.cs:59-66`, `RouteCatalogue.cs:30-36`, `CfdSubstrateHonestyTests.cs:292-306` | **Verified** |
| Hosted runners do not satisfy the opt-in | A GitHub-hosted Windows runner has neither the env flag nor the qualified distro, so the two checks take the `SKIP` branch and never launch `wsl.exe`. | The two rows above, together | **Verified** |

The other checks in `CfdSubstrateHonestyTests.Run` stay in CI. They use a scripted runner. Only the two live names are outside the hosted signal.

What those two checks observe, when someone sets the flag on a machine that has the distro:

- Orphan scan and tree-kill: plant a distro process whose command line holds the run key, cancel, and require an independent `ps` observer to see no remaining pid. A stubborn plant must escalate. `CfdSubstrateHonestyTests.cs` records the pass with `LIVE_TREEKILL_PASS`.
- Cancel during simpleFoam: mesh a coarse case, start the solve, wait until the independent observer sees at least one `simpleFoam` pid, cancel, and require the solve to report `Cancelled`, the observer to see zero `simpleFoam` pids, and `OrphanScan.Clean`.

## 2. Why the application verify gates are skipped on Windows

`docs/coordination/join.json` runs the pack gates as:

`python3 docs/ai-forward-pack/scripts/run-verify-gates.py --skip verify-application-core.py verify-application-adapters.py`

Both programs return exit 4 on Windows before they launch a child:

- `tools/verify-application-core.py` prints `Windows gate/runtime: Not assessed; no dotnet process launched` and raises `SystemExit(4)` when `os.name == "nt"`. The comment calls this a temporary capability guard: Windows ownership and cleanup still need a native proof. The POSIX path uses `start_new_session` and a process-group observation the Windows branch does not run.
- `tools/verify-application-adapters.py` prints `Windows-host process ownership and runtime: Not assessed; no child launched` and returns 4 on the same condition.

Windows x64 and Windows ARM64 are the only product targets (Ruling 310 D1). On the only target, those two gates are "Not assessed", and the join skips them so the ring is not red for a check the programs refuse to run. This design does not turn them on. Their skip is part of the evidence map: process-ownership honesty for the application verify scripts is not a CI signal on Windows.

## 3. Evidence of record

The committed receipt is `docs/proof/w6a-valid-case/HANDOFF.md` (`id: proof-w6a-valid-case`).

The handoff records harnesses at `8faa09b4` with `CFDW_LIVE_WSL_SMOKE=1`, and the live lines on that commit (first seen at `8660be69`):

`PASS CfdSubstrate_Live_OrphanScanAndTreeKillEscalation`

`PASS CfdSubstrate_Live_CancelDuringSimpleFoam_IndependentObserver`

`git log -1` resolves `8faa09b4` to `8faa09b401c196c8373d55e6b872b26c22cef360` (2026-12-08, `test(w6a): route catalogue cause count pinned for the Windows-only catalogue`). **Verified** this session. The handoff also records an earlier `FAIL` of the orphan check on `main` at `9f2dfbbe`, before the fix. The PASS line is the evidence of record. The FAIL line is history.

No later file under `docs/proof/` records another PASS of those two names. **Verified** by search.

## 4. Substrate the cadence watches

The touch rule in the task names `CfdRunSubstrate.cs` and `WslProcessRunner.cs`. `git ls-files` has neither name. **Verified.** The launch, tree-kill, and orphan-scan behavior lives in these two files:

| Watched file | What it owns | Last commit that touched it | Confidence |
|---|---|---|---|
| `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs` | `LocalCfdRunSubstrate.CancelRunAsync` (signal, bounded wait, escalation), `ScanOrphansAsync`, `DistroAsync` | `565f88969ce5a250efcab7c21d908df23df8b97c` (2026-12-16) | **Verified** |
| `src/CfdWorkbench.Analysis/SolverSetup/SolverLauncher.cs` | `SystemProcessRunner`: argv-only runner that escalates cancel and timeout to a process-tree kill | `03f7c2f92c635631f0090b955cd5edee0fd60370` (2026-12-16) | **Verified** |

`git log 8faa09b4..HEAD` for those two paths lists commits after the receipt, including the distro-name rule (Ruling 339), mesh and resume work, and the sweep study. **Verified.** Those commits are not a fresh live smoke of the two checks. That gap is the residual `FR-056` still records.

Ruling 368 does not re-run the smoke. It authorizes this cadence. The gate therefore pins the bytes measured on this branch and fails the next change. The pin is a newline-normalized SHA-256 (CRLF and LF are the same digest), so a checkout's line endings do not look like a logic change.

| File | Newline-normalized SHA-256 |
|---|---|
| `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs` | `a3920a068865c1b398900358aff10cc2da3664370bf8a82cb92eb73f54aad220` |
| `src/CfdWorkbench.Analysis/SolverSetup/SolverLauncher.cs` | `ae7ca921727c6f761bab98e0d0b2afc824b9b945bdf6d96b079d9bb09ef5d75b` |

**Verified** by hashing the files in this tree.

## 5. Cadence contract

1. The proof file named below must exist under `docs/proof/`, must contain `proof_commit`, and must contain a `PASS` line for each live check name.
2. `docs/notes/rulings.md` must define `Ruling 368` as a `##` or `###` heading, and this design must cite it.
3. Each watched file's newline-normalized SHA-256 must equal its pin.
4. A different digest is accepted only when this same record contains `authorize: <path> sha256:<new-digest> ruling:368` and the ruling heading still exists. That line is the explicit ruling citation for a drift the owner has accepted without a new smoke.
5. A new live receipt updates the proof file (a `PASS` line and the new commit token) and replaces the pin with the hash of the substrate that was smoked. The authorize line is not a substitute for a receipt when a receipt was produced. It is the other door Ruling 368 leaves open.

The machine record the gate reads:

```text
process-honesty-cadence:begin
proof: docs/proof/w6a-valid-case/HANDOFF.md
proof_commit: 8faa09b4
ruling: 368
check: CfdSubstrate_Live_OrphanScanAndTreeKillEscalation
check: CfdSubstrate_Live_CancelDuringSimpleFoam_IndependentObserver
substrate: src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs sha256:a3920a068865c1b398900358aff10cc2da3664370bf8a82cb92eb73f54aad220
substrate: src/CfdWorkbench.Analysis/SolverSetup/SolverLauncher.cs sha256:ae7ca921727c6f761bab98e0d0b2afc824b9b945bdf6d96b079d9bb09ef5d75b
process-honesty-cadence:end
```

## 6. The gate

`tools/check-process-honesty-cadence.py` implements section 5. Default mode scans the repository that contains the script (`Path(__file__).resolve().parents[1]`). `--self-test` plants four temporary trees and does not read the real repository: a matching pin passes, a changed substrate file fails with `CADENCE-SUBSTRATE-CHANGED`, the same change plus an authorize line passes, and a missing proof file fails with `CADENCE-PROOF-MISSING`.

`tests/test_fr056_honesty_cadence.py` calls the same evaluator on clean, stale, and ruling-authorized fixtures, and runs the `--self-test` CLI.

The program does not start `wsl.exe`, does not build, and does not list processes. It reads text as UTF-8 and hashes bytes after newline normalization.

Exit 0 prints `process-honesty-cadence: ok`. Exit 1 prints one `CADENCE-*` line per failure.

## 7. Out of scope

- A self-hosted or nightly runner that sets `CFDW_LIVE_WSL_SMOKE=1`. Ruling 368 chose the receipt and the gate.
- Editing `.github/workflows/tests.yml`, `docs/coordination/join.json`, or `docs/backlog/forensic-review-rev2.md`.
- Re-running the two live checks in this session. The budget forbids live WSL and dotnet.
- Wiring the new gate into `tools/check-docs.py`. That file is outside this track's path fence. The coordinator can add the invocation at join.

## 8. Surface list

```
docs/design/process-honesty-ci-cadence.md   (this contract, plus the machine record)
docs/design/process-honesty-ci-cadence.html (rendered sibling)
tools/check-process-honesty-cadence.py      (the gate)
tests/test_fr056_honesty_cadence.py         (clean, stale, ruling-authorized)
docs/proof/w6a-valid-case/HANDOFF.md        (read-only receipt)
docs/notes/rulings.md                       (read-only Ruling 368 heading)
```

`docs/proof/fr060-ring-isolation/README.md` is the sibling `FR-060` evidence note from the same ruling. It does not feed this gate.

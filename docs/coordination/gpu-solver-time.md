---
id: coordination-gpu-solver-time
title: "Coordination plan - local solver and device timing"
type: plan
status: proposed
owner: "@sol-ttc"
phase: planning
tags: [coordination, gpu, su2, openfoam, timing, wsl2]
links:
  - { to: spec-solver-time, rel: implements }
  - { to: design-solver-time, rel: depends-on }
  - { to: plan-gpu-solver-time, rel: depends-on }
  - { to: coordination-second-machine-gpu, rel: depends-on }
  - { to: proof-gpu-solver-time-decisions, rel: depends-on }
review-by: "2027-01-15"
summary: >-
  Freeze the evidence contract, run the x64 qualification and build the standalone selector in
  separate trees, then join on a gpu branch and hand off the repeatable Surface workflow.
---

# Coordination plan for local solver and device timing

Choose a compatible route based on time to an accepted result, with a conservative CPU choice when
the evidence cannot establish a win. Finish with the measured x64 receipt, a tested CLI and a
repeatable Surface procedure. The [specification](../specs/solver-time.md) governs the scope.
The [slice contract](../design/solver-time.md) was frozen at `8c91f818` with design SHA-256
`7f192ecf9a631841bec8c4f6ada8e7879dca0efed0301ae83c9f81a3ff0af9fc`.
The [acceptance limits](../proof/gpu-solver-time/decisions.md) bind the first campaign.
The [execution graph](../plans/gpu-solver-time.md) records the dependencies and cost model.
Production admission follows [ADR-0014](../adr/0014-openfoam-wsl2-windows-nvidia.md).

Astra is Owner (`ttc-owner`), Sol is Coordinator (`sol-ttc`), and `astra-ttc` executes the x64
qualification. The Owner rules on scope and accepts or rejects evidence from an independent
review. The author of a track does not clear its veto. The [Surface coordinator](second-machine-gpu.md)
alone joins and pushes `main` and numbers project rulings. Write x64 decision requests in the proof
branch's `decisions.md` and any cross-machine file request in `seams.md`.

## Layer state

| check | result | meaning |
|---|---|---|
| Compilation | Verified `al-01M9ZG6FJNWPRAAWPNZ16YZ9NE`, `dispatchable: true`, zero unanswered decisions | The compiled goal and exclusions govern the plan. |
| Worktrees | Verified on 16 December. `gpu/coord-solver-time` fast-forwarded from `4eb9b519` to accepted spec `2cc17432`. The calibration and review trees have their own sessions. | Use one tree per writer. Sol's tree exists before a worker is launched. |
| `coord doctor` | Verified on 16 December. Seven classified patterns. `coord-regen`, `coord-register` and `defect-register` declared and registered, zero overlapping live leases, no leader designation. | Installation happened once in the primary checkout. Linked worktrees inherit it. Read it back in the selector tree before dispatch. |
| `pack-doctor.py --json` | Verified 20 passes, four warnings, zero failures in the original checkout probe. The probe PATH lacked Node. Node 24.18.0 resolved after its path was added. The other warnings covered Windows `python3`, graph freshness and Copilot settings. Doorbells unrecorded. | Codex filesystem readiness is verified. Native ownership hooks and automatic doorbells are unsupported for this plan. |
| Windows baseline | Verified Git Bash, pinned Python 3.15.3, .NET 10.0.402, and uv 0.11.26. Documentation, conflict-marker and ruling-citation gates passed at `4eb9b519`. Windows reported a visible window station and one monitor. | The real docs gate needs uv on PATH for the case schema. A visible station permits testing the full Release Desktop suite at the join. |
| Fetched main | Verified `e833e753` adds the accepted x64 guided setup follow-up. Its two-commit advance from `4eb9b519` changes the rendezvous, rulings and generated index. | Astra reconciles it on the GPU branch. Sol incorporates that work through the common-base fast-forward. |

## Artifact classes

| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/specs/solver-time.md`, change to the GPU proposal and its existing HTML, `docs/plans/gpu-solver-time.md`, `docs/architecture/solver-time.md`, solver-time ADR, `docs/design/solver-time.md` | Authored inputs or single-source companion views | Astra freezes the interface, including schema, fingerprints and examples. | Yes. One author and a committed common base. |
| `docs/coordination/gpu-solver-time.md`, `views/gpu-solver-time/coordination.html` and `docs/coordination/briefs/gpu-select-solver.md` | Authored plan and rendered companion, Git default | Sol renders the accepted Markdown. The [HTML placement decision](../proof/gpu-solver-time/decisions.md) covers the external view. | Yes. Sol owns these files. |
| `tools/solver_time/**`, `tests/test_solver_time*.py`, `docs/proof/gpu-solver-time/**`, `docs/proof/gpu-x64-setup/**`, GPU solver-time views other than coordination | Authored harness, receipts and views, Git default | Astra owns generated case recipes and the retained proof. Machine captures and build caches stay local. Each companion uses one Markdown source. | Yes. Astra owns this authored set. |
| `src/CfdWorkbench.Core/SolverTime/**`, `src/CfdWorkbench.Cli/SolverTime/**`, `src/CfdWorkbench.Cli/Program.cs`, `tests/CfdWorkbench.Core.Tests/SolverTime/**`, `tests/CfdWorkbench.Core.Tests/IdentityTests.cs`, `tests/CfdWorkbench.Cli.Tests/SolverTime/**`, `tests/CfdWorkbench.Cli.Tests/CliTests.cs` | Authored selector, composition and tests, Git default | Selector worker owns new files and narrow registration edits. Core has no launcher. | Yes. One worker owns the set. |
| `docs/docs-index.js`, `docs/audit/audit-data.js`, `docs/audit/index.html` | Derived | `coord-regen` regenerates after the merge through the registered commands. | None. Regenerate at the join. |
| `docs/audit/audit-log.jsonl`, `docs/audit/change-log.jsonl`, `.agents/log/*.jsonl`, `.agents/requests.jsonl` | Register | `coord-register` unions committed appends. Writers use pack commands. | None. Append without claiming. |
| `docs/lessons/defect-classes.md` | Register with repository-specific driver | `defect-register` merges by class and retains independent appends. Use the GPU prefix if a new class is necessary. | None for appends. New controls use the responsible track's files. |
| Release build and gate logs, raw solver logs, experimental WSL installations and the shared x64 solver lock | Local | Keep timing data scoped to its process and machine. Publish redacted, hash-bound proof under the proof directory. | Yes for local machine time. One campaign or heavy gate at a time. |

## Tracks

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| A. Calibration and staged evidence (`astra-ttc`, `gpu/solver-time`) | Harness, Python tests, proof and evidence views in the table above. Proposal, architecture and slice artifacts are the upstream contract. | Owner-approved spec and frozen schema. | T2 | 0 | Up to 350 tool calls, 180k tokens and 15 h elapsed, including serial live runs. Return by 17 Dec 09:30 UTC. | Red-first malformed or poisoned evidence and failed numerical or process state. Matched case generator and runner. Receipt records installed builds, mesh, resource and device checks, full elapsed attempt series, agreement checks and exclusions. Replayable Surface CPU-only instructions. Report any blocked arm with the observed reason and next qualifying proof. | Existing Windows Codex session in its assigned worktree. Delivery and diff observed. |
| B. Selector and CLI (`ttc-selector`, `gpu/select-solver`) | C# and test paths in the table above. In existing files, only one command dispatch, its usage line, and test registration. | Same spec, frozen schema and reviewed plan commit. The fixtures allow implementation without waiting for live evidence. | T2 | 0 | Up to 120 tool calls, 120k tokens and 6 h elapsed from dispatch. Return by 16 Dec 21:00 UTC. | Pure selection, typed parsing, and a reachable `solver-time select` command. Red-first and passing selector, parser, capability and CLI checks below. Return exact commit, test result, exercised entry point and owned-path diff. | Native Codex sub-agent with an explicit, pre-created worktree. Branch and receipt verified by Sol. |
| Conditional x64 guided setup proof (`astra-ttc`) | `docs/proof/gpu-x64-setup/receipt.md` and its approved companion view | Surface coordinator identifies a main commit containing FR-119 and the inspected guided run can preserve existing solver distros. | T1 | 0 | Up to 25 calls and 90 min once the qualifying signal and machine window arrive. | Tested app commit, steps run, distro made, elapsed time to Ready and read-only package check. Read back the pre-existing `cfdw-openfoam2512` before and after. If the proviso is not met, record the dependency or safe blocker for the handoff. | Existing x64 session and the interactive Windows app. |

A new native worker costs a separate context plus qualification and review. The pack's roughly
15× token multiplier is historical, with no measured multiplier for this run. Keeping CLI and
selection together avoids a parser and policy handoff. Splitting it from calibration isolates
solver machine time and lets the selector author work from frozen fixtures. At most two work
tracks execute at once and only one new worker is dispatched, within the compiled cap of three.
The join and any selector tests that build or load the machine wait for the calibration lease.

**Control and fallback.** The local fleet is S2. Native messages and immutable git evidence give
observable assignments and receipts. The worktree keeps each checkout and index separate.
Assignment text and path checks are observed controls, with no claimed runtime edit prevention.
Use the typed request flow with a brief hash, deadline and fallback when evidence crosses an
independent session. Use the Owner seat for disputed scope and `docs/proof/gpu-solver-time/decisions.md`
for its record. A decision that needs a numbered ruling goes to the Surface coordinator. If the FR-119 signal is pending at the main-line
handoff, record it as a triggered follow-up on the rendezvous.

**Dispatch limits.** Begin each assignment or resume with its audit marker. Use absolute working
paths and short claims during edits to authored files. Before work, acknowledge the brief's
commit and hash and confirm owner, paths and base. Exit on the named evidence or a typed blocker.
Retry a transient infrastructure failure once, and bound fixes to two review cycles. Preserve
failed solver attempts. At the 400k context ceiling hand back a clean checkpoint with exact status.
At a missed deadline Sol collects the available evidence, stops further claims and requests an
Owner decision on the blocked branch. The open-work variant is unreturned branch evidence plus
open review items and the predetermined trials left to record. A cap firing marks a defect in
the plan or execution. Integrated handoff waits for both main tracks.

**Exit oracles.**

- A's isolated campaign checks native OpenFOAM GAMG, paired PETSc CPU/CUDA pressure, and SU2 CPU on the specified
  annular cylinder at three resolutions. A separately witnessed SU2 GPU forward solve may enter on the same terms.
  One warm-up and five fresh serial timed attempts per admitted arm and size are required. The stored grain is one
  attempt identified within its campaign. Check terminal residuals and forces, actual device use, native agreement,
  full wall time and process teardown. Profiling and diagnostics carry separate identities. Unavailable,
  failed and incomplete routes remain visible. A positive claim fails if its CPU control or matching evidence is missing.
- B's test oracles cover conditional CPU availability, incompatible host/build/size, invalid and duplicate records,
  terminal failures, memory and slot exclusions, native reference absence, noisy or overlapping times, paired
  controls and the 1.20× GPU threshold against both native and the fastest comparable CPU. Check that full wall time can
  reverse a solve-only ranking and that the measured fastest route and the advised route are two distinct fields.
  Read a shared payload through the real command and assert that text and JSON
  agree on status, recommendation, evidence and recovery. Include available/unsupported capability cases for direct
  multipoint search, discrete gradients, LM transition adjoints, static coupled FSI, CAD return, submerged assembly and
  full-span transient two-phase work. An unsupported case remains unavailable for production. Use local fixtures for
  bounded parser and policy tests. The real CLI must never execute a profile string or launch a solver.
- Integrated proof passes an actual producer receipt through the selector and checks negative controls on that same contract.
  Review what reached the published CLI from the immutable facts, including durable route identity, units, missing values
  and timing scope. Verify preserved production entry points and the no-touch diff.

### Wave gates

| wave | shared design decision | gate before advancing |
|---|---|---|
| 1. Eligibility | The explicit current machine snapshot and named task establish eligible routes. | Validate a CPU-only snapshot, a changed build and unavailable physics through the real CLI. |
| 2. Calibration and selection | The case recipe, workload and observed attempts establish comparable whole-run timing. | Read the real trial witnesses, reject invalid samples, and check the shared golden packet and ranking limits. |
| 3. Handoff | The portable JSON and terminal result explain the same decision. Production study stages retain their separate qualification. | Replay the actual packet, reject cross-machine evidence, verify the protected paths, run the integrated join and give the Surface operator a repeatable receipt. |

Astra records the architecture decision and slice contract for each wave. A material contract change
returns the affected wave to review before either writer or reader advances.

## Serial spine

| item | why it cannot be parallel | who owns it |
|---|---|---|
| Contract freeze before dispatch | Any edit changes both the Python writer and C# reader. The same fixture and schema SHA bind both sides. | Astra freezes the architecture and slice. Sol records the SHA and incorporates it by fast-forward before committing this plan. |
| Exclusive x64 timing window | Builds, Release/GUI tests, solver installs and another live arm can alter whole-run wall time or machine state. | Astra owns the x64 `.tmp-cfd/SOLVER-BUSY` lease and records owned-process teardown. Sol reserves a quiet gate window after return. |
| Guided setup after FR-119 | The user accepted it on a future Surface signal. The pinned x64 distro was provisioned before that instruction reached this checkout. | Astra first inspects the guided app route and package checks. Preserve the existing distro. If setup cannot run independently, record that blocker in the receipt. |
| Qualification proof before production claims | Spec scope is detached from production. ADR-0014 decision 4 states “The arm comparison needs a valid case first (G10: both arms at equal Cl and Cd), so the default stays native GAMG until that measurement exists.” | Independent Owner and CFD/Test/Security lenses read the samples and limits. Surface owns production rules and handles the later gate. |
| Single integration | Integrated tests must see the actual producer and reader together. A full gate consumes the same machine as measurement. | Sol fast-forwards to the returned benchmark tip, then runs one conductor join of the selector branch with `--no-push`. |

## Seams

| from -> to | the request | resolved by |
|---|---|---|
| A -> B | Transfer versioned `cfdw.machine/1` and `cfdw.solver-time/1` JSON, route-specific snapshot matching, implementation SHA-256, units, rejection reasons and one complete fixture. | Astra commits `docs/design/solver-time.md` with the examples and tells Sol its SHA. B reads the common base. No track edits the shared contract after dispatch without an Owner decision. |
| B -> A | Report writer/reader mismatch or a missing fact with the smallest failing fixture and contract clause. | Typed request to Astra, then Sol resolves it as a versioned contract correction or escalates the scope. Retain the failing receipt. |
| Both -> Surface | Supply the integrated GPU branch SHA, timing scope, CLI command, CPU-only replay and any remaining staging or qualification gap. No hostname or user path in any commit. | Owner transmits the GPU handoff. Surface verifies Windows ARM64 on its own fingerprint and decides the main join. Keep calibration evidence separate across machines pending the Surface cross-processor check. |

**Shared-surface guards.** A and B compare changed tracked paths against the frozen common base
recursively, using the path allowlists in Artifact classes. Include additions, edits, deletes
and both sides of renames. The only permitted existing code edits in B are the three entry/test
registration files named there. A may extend the named proof and harness roots and may append pack
registers. Concurrent edits to plan/schema sources are a seam. At the join, check the combined
diff as well as each branch. The freeze rejects changes anywhere under `src/CfdWorkbench.Analysis/CfdRun/`,
`src/CfdWorkbench.Desktop/Studio/` or the `StudioWorkspaceView*` files, and rejects changes to the
case emitter, typed case model, structured wing mesher, `RunSetupRefusals.cs` and `RunsFolderSetting.cs`.
Preserve the existing `cfd-run` and Studio behavior. The narrow command registration and proof-only
roots satisfy all of these guards. The app setup proof exercises the published entry point without
authoring any setup code.

## Struck tracks

| track | why it was not worth its multiplier |
|---|---|
| Separate OpenFOAM, PETSc and SU2 agents | One timing lease and one comparable numerical protocol. Parallel authors would duplicate input generation and qualification. |
| Separate C# policy, parser and CLI agents | One input contract and one user-facing decision. Splitting them adds a second serializer and integration handoff risk. |
| Production solver integration | A separate architecture, safety and physics decision. The study workflow exposes fit and gaps before a production launch. |
| Separate app setup worker | It needs the Surface signal, the same x64 machine and a check against the existing distro. Astra can take the conditional proof in a distinct window. |

## Order of operations

| # | action | cost | why now |
|---|---|---|---|
| 1 | Fetch and compare main. Owner reconciles upstream on `gpu/solver-time`. Read the accepted spec and layer state. | Measured preflight and a docs check. | Keep the ARM work visible and reserve its paths. |
| 2 | Finish Define Architecture and Design Slice. The Owner and independent reviewers close vocabulary, protocol, schema and fixture gates. Sol fast-forwards to that contract, commits this plan plus its view, and hands the common SHA back to Astra. | One brief and one immutable interface checkpoint. | Both branches begin with the same accepted inputs. |
| 3 | Create and doctor the selector worktree from the common SHA. Dispatch its contract. Execute A beside B while enforcing quiet measurement and build windows. | One new worker. Live timing dominates. | Use independence only after the writer/reader seam is frozen. |
| 4 | Collect commits and evidence. Verify numerical and execution witnesses, replay the actual receipt through both CLI formats, check paths and mandate, and close outstanding findings. | Independent adverse checks. | A claim without oracles stays unavailable. |
| 5 | Fast-forward clean `gpu/coord-solver-time` to the completed benchmark tip. Run the ruling citation gate. Run `conductor-join.py gpu/select-solver --no-push` in Git Bash with pinned Python, .NET, uv, a real display and the actual join contract. | One code join. The checked-in contract runs the full Release ring, its readiness checks and the integrated verify set. | Keep the final tested candidate together and preserve the Surface integration boundary. |
| 6 | Record the tested SHA, passes, proof and planned-versus-actual ledger. Confirm the final `gpu/*` handoff with the Owner. Surface owns main and CI on its join. | One handoff plus a cleanup report. | Expose the ARM verification status and remaining qualification. |
| 7 | When the qualifying FR-119 signal arrives, execute or record the conditional setup receipt in a separate window. | Triggered work only. | Astra preserves the current calibration distro and reports whichever evidence the guided flow can safely produce. |

## Planned versus actual

### Upstream integration blocked on 16 December 2026

The first upstream join merged `4cf6e2bd` into calibration `6dc8d6de` at `a1c0b8f5`.
The Release ring stopped the join after 750 s (ring exit 1, conductor exit 4). On the 150% host
profile Desktop reported four named assertion failures in Save dialog geometry, View3d pointer
bindings and Properties alignment. Core reported a junction classification failure. Two Analysis
lint checks could not start Windows `py`. The CLI and Python checks passed.

The recovery added upstream `8b1cb636` at `84cfd359`. The defect register was the sole conflict.
A byte comparison proved both sides were pure appends. The result preserves the entire upstream
register followed by the ten exact GPU entries in order. The marker gate passed. Merge `1695056f`
added the reviewed `7dd18082` junction prerequisite. Its two approved persistence files are the only
source changes from upstream. Desktop source and tests match upstream exactly.

The unchanged Release ring ran with process-local `__COMPAT_LAYER=DPIUNAWARE`. The harness measured
`RenderScaling=1` and `PrimaryScaling=1`. The native Windows launcher on PATH made `py -3` resolve to
Python 3.15.3. Checks for conflict markers, regeneration, the conductor self-test and documentation
passed before the test ring.

| recovery project | passed | skipped | outcome |
|---|---:|---:|---|
| Core | 1,216 | 3 | Passed, including the junction test and both new fail-closed checks. |
| Desktop | 1,293 | 6 | Failed on two named assertions. Platform totals also contain failed suite and harness wrappers. |
| Analysis | 527 | 9 | Passed, including both real dictionary-lint checks. |
| CLI | 80 | 2 | Passed. |
| Python | 50 | 2 | Passed, 52 collected. The real product runs folder was unchanged. |

At 100% the four earlier Desktop assertions passed. Two different assertions failed.
`Controller_Promote_SelectedEverywhereAndRenumbered` observed 2 pixels of station color against a
threshold of 3. `T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged` recorded zero changed-value
writes on free-drag frame 16. Astra reproduced the station failure in a focused 100% control on
clean `8b1cb636`. The drag check passed in that control, so its failure remains open.

The recovery ring exited 1 after 747 s. The conductor exited 4 before readiness and integrated
verification. The Owner retained the merged work as a blocked candidate and closed additional DPI
retries and unrelated UI changes. The first composite selector integration uses the existing
conductor and normal Desktop profile. Surface owns main admission.

Both original raw runs and checkable SHA-256 manifests are retained locally in
`.tmp-cfd/upstream-join-150pct` and `.tmp-cfd/upstream-recovery-100pct`. The conductor log digests
are `2c46ea7aee93a2b2825f75a2ee36b3cdc748ea81a204121ea8ea137e628593e8` and
`7805283f186302f4270f66ad16ba4f434c32b26feb2161d83f315bd4e5215b79`, respectively.

## Status

| Completed | Remaining | Best next action |
|---|---|---|
| Calibration, selector, `fa8fa1ff` mesh-count fix and replay, FR-119 x64 guided-setup proof, `origin/main` (`9d6147be`) reconciliation (`e064a044`), `run-verify-gates` portability fix (`69cfe54a`), 1-to-1 150% Desktop/readiness upstream control parity, and `xmsg` `ready` handoff completed under [gpu-solver-time-finish.md](gpu-solver-time-finish.md). | ARM64 Surface interactive Desktop conductor gate, numbered admission ruling in `docs/notes/rulings.md`, and `main` join (owned exclusively by `arm64`). | Surface coordinator reviews Draft PR #41 and `xmsg.jsonl` handoff, runs the unchanged full conductor gate on ARM64, and decides `main` admission. |

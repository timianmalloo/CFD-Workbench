---
id: forensic-review-rev2
title: "Forensic review rev2 - where the Ruling 310 loop stood after the host reboot (main ebc1d036 to 254ccf75)"
type: doc
status: superseded
owner: "@timianmalloo"
phase: review
tags: [forensic-review, coordination, reboot, baseline, ci, w4, w6, worktrees]
links:
  - { to: forensic-review-rev1, rel: supersedes }
  - { to: forensic-review-rev2-backlog, rel: relates-to }
  - { to: defect-classes, rel: relates-to }
  - { to: spec-guided-ai-assistant, rel: relates-to }
review-by: "2027-01-08"
summary: >-
  A delta forensic review taken on 2026-12-09, after a host reboot killed the owner session of the Ruling 310 loop
  and its two live tracks. It reconstructs where every track stopped and gives the status of rev1's 48 items at main
  ebc1d036: 6 closed or struck, 13 partial, 4 in flight, 12 deferred, 13 open. It finds main's CI red for three pushes
  (a guard that only CI ran; fixed at 254ccf75) and records 11 new items, FR-049..FR-059. Verdict: the loop can
  resume. The W6 3D wing case is the largest open risk: every meshing route so far fails at the sharp trailing edge.
---

# Forensic review rev2: the Ruling 310 loop after the host reboot (2026-12-09)

**Verdict: RESUMABLE. The reboot lost no committed work. Main was red in CI for three pushes, and that is now fixed.**

**Scope.** This is a *delta* review of rev1 ([`forensic-review-rev1.md`](forensic-review-rev1.md), main `6dbc35bb`,
2026-12-08). Rev1's architecture and UX lenses still stand: one day of loop work did not change the container map
(§2). The review asks three questions:
- Where did each track of the loop stop when the host rebooted?
- What is the status of rev1's 48 items now?
- Which new defects did the loop's 114 commits bring in?

The canonical backlog is [`docs/backlog/forensic-review-rev2.md`](../backlog/forensic-review-rev2.md).

## 1. Scope and baseline

| field | value |
|---|---|
| Commit | `ebc1d036` on `main` when the review started (Ruling 317 on top of `origin/main` `0558290f`); `254ccf75` after the CI fix (§5) |
| Dirty state | `.agents/log/claude-nextwaves-owner.jsonl` (the leader renew loop) and the C4 track log. No code changes. |
| Baseline: CI | `gh run list --branch main`: runs 48235867221, 48236269263 and 48249604121 **failed** (the `docs` job). The harness jobs passed on windows-latest and windows-11-arm. The last green run was 48223205886 (Ruling 315). |
| Baseline: local gates | `tools/check-docs.py`: exit 0 (it did not run the Windows-only scan, §5). `run-verify-gates.py`: 10 of 12 pass. The two others, `verify-application-core.py` and `verify-application-adapters.py`, exit 4 "Not assessed" on Windows by design; `track-ready.sh:29` skips them. |
| Baseline: tests | Not re-run. Two tracks were building and solving on the machine, and the full suite is run only in a quiet window. The last integrated run is the F join (0558290f): TESTS-GREEN plus the ring. |
| Method | The owner reconstructed track state from git, coordination logs, run records and the killed agents' transcripts. One read-only agent audited rev1's items against the code. The owner then checked that agent's load-bearing claims (§6). |
| Not changed by the review | No production code, dependencies or schemas. The CI fix in §5 is loop work done after the baseline, and is recorded as such. |

## 2. What the reboot interrupted

The host rebooted at about 07:30Z on 2026-12-09. The owner log's last renew is seq 208 at 07:27:38Z, and the lease
lapsed for 6.4 hours. A Windows reboot had been pending since round 2, and the loop chose not to reboot.

| track | branch | state at the reboot (Verified) | lost | resumed as |
|---|---|---|---|---|
| Owner `claude-nextwaves-owner` | main | F joined and pushed (0558290f). Decision request `req-01M9CT7P…` from C4 unruled past its 07:25Z deadline. Ruling 317 pre-written in the session scratchpad, not issued | the session, the renew loop and the lease (epoch 46) | lease reclaimed at epoch 47; Ruling 317 issued (ebc1d036), amended with the rerun results |
| C4 (W6 valid case) | `feat/w6c-valid-case` | All three Gmsh reruns **finished** and **failed** R1-R5 (§4.2). No commits after the C3 merge | nothing: the run records are on disk in `.tmp-cfd/c4-config{1,2,3}/run.json` | C5: fallback (d), the 2D-section case, under Ruling 317 |
| E2 (W4 guided desktop) | `feat/w4-guided-desktop` | Red checks committed at 267cd69c. About 320 lines of green work **uncommitted and never built** | nothing, because the tree survived; it was the only copy | E3: committed it as 03d11be2, then continued |
| F, D2, D, A, B, C, C2 | merged | joined and pushed | — | worktrees removed (§7) |

## 3. System map: changes since rev1

Rev1's container map (§2 there) still holds. The changes are inside the containers:
- **Analysis** gained `Assistant/GuidedAssistantService.cs`: the receipt gate, CAD preview, Q&A, the FR-038 loop, and
  timeout and rate-limit states (D2, e88508ee).
- **Core** gained the guided compiler, validators, `GuidedNextActions` and the contract inventory (D, be701a67), plus
  `AssistantEditPlanner` (FR-002).
- **Analysis and Cli** gained the WSL OpenFOAM substrate, STL staging, observed mesh metrics, the R1-R5 mesh gate and
  the cfMesh route (C, C2; ADR-0014 accepted, ADR-0012 superseded).
- **CI** runs only Windows x64 and ARM64 (Ruling 310 D1).

**Docs that still disagree with the code (Verified):**
- `AGENTS.md:5-6` and ADR-0003:50 say the backend "remains unselected", while ADR-0014 is accepted.
- `cad-export-kernel.md:34,59` still names macOS as a target and claims "zero `src/` edits".

## 4. Assessment

### 4.1 Rev1 items at main ebc1d036

| status | count | items |
|---|---|---|
| closed or struck | 6 | FR-001 (struck by Ruling 310 D1), 002, 010, 015, 019, 021 |
| partial | 13 | 003, 004, 005, 008, 011, 013, 016, 017, 028, 038, 040, 043, plus 016/038 in part in flight |
| in flight | 4 | 009 (C5), 020 (E3), and the Desktop parts of 016 and 038 (E3) |
| deferred | 12 | 012, 022-026, 037, 042, 047 (Ruling 310 D5 or 309 D7) |
| open | 13 | 006, 007, 014, 018, 027, 029-036, 039, 041, 044-046, 048 |

The per-item evidence is in the backlog's status table. Rev1's backlog had no per-item status column, so five closed
items still read "proposed" there. The real closure record was the plan's planned-vs-actual table. The rev2 backlog
now carries the status.

### 4.2 W6: the 3D wing case (CFD numerical-verification lens, from run records)

Every 3D meshing route tried so far fails the unchanged gate. The failures sit at the same place: the sharp
trailing edge and the tip edges.

| route | run | cells | failing gate values | passing |
|---|---|---|---|---|
| cfMesh (e), 3 configurations | d20b202a and others (C2) | — | TE coverage 0.575, ratio p95 6.32 | — |
| Gmsh config 1 | b0663fa1 | 6.87 M | non-orthogonality 85.1°, skewness 22.2, minimum face weight 0.0052, 7 invalid faces | layers 20 (min 15), cov20 0.9995, ratio p95 1.18 |
| Gmsh config 2 | 8c3ac28e | 6.31 M | negative cell volume, non-orthogonality 135.2°, skewness 22.2 | layers, coverage, ratio |
| Gmsh config 3 | 70a6b913 | 3.46 M | negative cell volume, non-orthogonality 104.5°, skewness 22.8 | layers, coverage 1.0, ratio |

Ruling 317 moved the valid case to a 2D section. That meets Ruling 310 D6 as written. But the product's subject is
a wing, and no 3D route has passed. This is the largest open product risk (FR-057).

### 4.3 Lenses

| lens | result |
|---|---|
| Architecture | No new container or dependency direction. The Desktop→Cli reference (FR-027) is unchanged. Reviewed |
| Design | Guided service contracts: the inventory's oracle is weaker than the class it guards (FR-054). Reviewed |
| Implementation | No TODO, FIXME or HACK added. One unbuilt WIP commit (fc84bedf) is in main's history through the C merge, so bisect must skip it. Reviewed |
| Traceability | Ruled acceptances not applied to the artifacts (FR-055). Reviewed |
| Testing | New live-only SKIPs keep FR-010's proofs out of CI (FR-056). Reviewed |
| Coordination and operations | The session-loss exposure (FR-051), the unread CI result (FR-050) and orphaned worktree skeletons (FR-052). Reviewed |
| CI | A guard that only CI ran (FR-049), and a stale allowlist (FR-053). Reviewed |
| Security, privacy, data | No new trust boundary. BYOK retention (FR-048) stays open. N/A for new findings |
| Accessibility, UX | Unchanged since rev1 except W0's fixes. E3's ux-accessibility review is pending. Deferred to the E join |
| Performance | W5 is deferred (Ruling 310 D5). N/A |
| Supply chain | FR-029 is unchanged. N/A for new findings |

## 5. Found and fixed during the review: main red in CI (FR-049)

- **Cause.** The CI `docs` job ran `tools/check-windows-only.py` as a separate step. No local gate ran it: not
  `check-docs.py`, not `track-ready.sh`, not the join. Track C2's comment in `SolverSetupSelectorTests.cs:51` named
  the removed platform. Every local gate passed, and main stayed red for three pushes. Nobody read the CI result
  before the next join (FR-050).
- **Fix (254ccf75).**
  - The comment is reworded.
  - `check-docs.py` runs the scan. Observed: exit 1 with the old line restored, exit 0 fixed.
  - The duplicate CI step is removed.
  - Class **DC-TBD-CI-ONLY-GUARD** is in the register.
- **Sweep.** The CI `docs` job had three steps. The readiness-ring self-test is the one other step outside
  `check-docs.py`. It has not drifted, and it is recorded with an upgrade trigger.

## 6. Adversarial gate

| claim (from the audit agent) | check by the owner | result |
|---|---|---|
| The FR-003 inventory counts a record property as the consumer | Read `AssistantContractInventory.cs:73-78` | **Confirmed** |
| The windows-only allowlist has stale entries | Header names `tools/check-no-macos.py`, which does not exist; `Styles.axaml:174,184` have no `macOS=` value | **Confirmed** |
| The verify gates fail on main | `track-ready.sh:29` skips the two Windows "Not assessed" gates by design | **Corrected**: not a regression, so no finding |
| FR-002, 010, 015, 019, 021 are closed | The agent opened each named check (it labels them V) | Accepted. The owner did not re-run the checks |

| persona | verdict | condition or residual |
|---|---|---|
| Test Architect | PASS-WITH-CONDITIONS | FR-054 (a weak oracle) and FR-056 (live-only proofs) before W6 claims a verified run |
| CFD numerical verification (from the run records) | BLOCK on any 3D wing claim | FR-057. The 2D case goes through C5's lens review |
| SRE | PASS-WITH-CONDITIONS | FR-050 and FR-051 before the next unattended loop |
| Simplifier | PASS | FR-055 merges three "ruled but not applied" instances. The WIP commit is noted, not backlogged: history is not rewritten |

## 7. Worktrees

The cleanup ran after the baseline.
- **Removed:** 8 registered worktrees.
  - 6 were merged, clean and unheld: A, B, C/C2, D, D2 and F.
  - 2 were superseded: `feat/guided-ai-and-eval-hardening`, whose head is on origin, and `feat/w6b-gmsh-route`, whose
    commits are all in `feat/w6c-valid-case`. Their branch refs are kept.
- **Removed:** 20 orphaned directory skeletons. Each held zero files, only `.tmp-tests` junction trees whose targets
  pointed inside the same tree (FR-052).
- **Left on disk:** the primary, `feat/w4-guided-desktop` (E3) and `feat/w6c-valid-case` (C5).

## 8. Confidence ledger

| claim | confidence | how it was checked |
|---|---|---|
| The three Gmsh reruns failed R1-R5 | Verified | `run.json` read through the gate extractor; values in §4.2 |
| E2's green work was uncommitted and unbuilt | Verified | `git status` in the tree; E2's last transcript steps |
| The reboot time is about 07:30Z | Inferred | The last renew was at 07:27:38Z, and renews ran every 90 s |
| Rev1 item statuses | Verified per item by the audit agent (it opened each file); spot-checked by the owner | §6 |
| Main CI is green after 254ccf75 | Pending | run 48321129899 |

## 9. Residual risk

- No suite was re-run for this review (§1).
- Closures rest on the joins' evidence and the audit's reads, not on a fresh ring.
- The Docs Explorer HTML surface budget is now full: 100 of `SURFACE_LIMIT` 100. The rev2 backlog has no HTML view
  for that reason, so the next human-facing HTML needs a ruling on the budget or a retired surface.
- The two "Not assessed" Windows gates never run on the only target platform. Rev1 did not list them, and they are
  folded into FR-056.

## 10. Status

| Completed | Remaining | Best next action |
|---|---|---|
| Baseline, track reconstruction, rev1 status for all 48 items, 11 new items, CI fixed, worktrees cleaned | Joins of E3 and C5; round 3 (the W6 product path); FR-057 needs a ruling on the 3D route | Continue the loop: join E3, then C5; then round 3. Raise FR-057 for the operator at the loop's stop |

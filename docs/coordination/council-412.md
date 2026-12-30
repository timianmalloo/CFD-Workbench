---
id: coordination-council-412
title: "Coordination plan - full FoilDSL council and open waves"
type: plan
status: proposed
owner: "@timianmalloo"
tags: [coordination, worktrees, parallelism, council]
links:
  - { to: design-council-native-design, rel: implements }
  - { to: coordination-continuation-2026-12-30-codex, rel: relates-to }
  - { to: coordination-eight-waves-rev3, rel: relates-to }
  - { to: rulings, rel: depends-on }
  - { to: decision-council-independent-review, rel: relates-to }
review-by: "2027-01-29"
summary: >-
  Fable owns the decisions and Opus coordinates since Ruling 413. The full council contract comes before recipe changes.
review-suggested: []
---

# The council and the remaining waves

**December 30 handover.** Use [Ruling 412](../notes/rulings.html) with the [continuation](continuation-2026-12-30-codex.html) and the [source design](../design/council-native-design.html). The rule change applies to the seats and review process. Existing technical objections stand. The private handoff stays local.

## Since Ruling 413

Codex lost its connection on December 30 and left no handoff. [Ruling 413](../notes/rulings.html) binds wherever a line below differs.

| Subject | Now |
|---|---|
| Seats | Owner `fable-owner-8w` (Fable 5.2). Coordinator `opus-coord-8w` (Opus 5.6), who alone joins and pushes. The rows that name Astra as Owner or Sol as Coordinator are history. |
| Reader of record | Astra or Fable, on a model that wrote none of the round. Then Opus or Sol. A veto lens reads once, and twice for a change of a stored record, of what is sent to a provider or of what a gate admits. |
| Grok | On Windows with `read_file` as its only tool, through one launcher with a kept test. Physics, numerics, formulas, sources. Advice only. |
| Antigravity | Bounded mechanical tasks with an exact oracle. It writes nothing until a planted-file test shows it confined. |
| Second Claude account | Overflow for bounded rounds. No seat, no join, no push. |
| Parallel work | A round starts when its files are free. Four machine slots for builds and focused checks. A whole harness run takes all four. One Desktop, one solver. A join stops every build. |
| Joins | Up to three cleared branches with one full ring. The first such join takes two. A change of the join tools joins alone. |
| Running | ST r1c, ST r2b, RL r2 (on MS r2b), OP r2b (on OP r2a), GV r3f, the council review states, ST r2f. |

## Layer state

| check | result | meaning |
|---|---|---|
| coord doctor after install and regeneration | registry ok, 8 patterns. coord-regen, coord-register and defect-register declared and registered | Install once in the primary checkout. Every worktree inherits it. Never overwrite the custom registry. |
| designation | sol-coord-1230, epoch 150, live at check | Recheck before any dispatch and join. Pause on expiry or changed designation. |
| heartbeat snapshot | 20 session(s) beating, newest beat 69534 s ago, 7 stalled, 0 live, 0 blocked, 0 done | Carried cards do not establish live ownership. Check the actual holder. |
| requests and leases | 144 requests, 144 terminal, 0 open. No overlap and 0 live leases | The handover decision is recorded. Recheck claims before work. |
| pack-doctor | revision 120. Use pinned py -3.15. Doorbells not recorded. Historical hook spikes do not establish current enforcement. | Poll the board and require explicit acknowledgements. |
| graph and worktrees | proposal context included 12 chunks, none omitted. 57 clean, merged worktrees removed | Preserve five open branches and the permanently local XS history. Reclaim isolated reviews only after a clean readback. |

## Artifact classes

| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| docs/docs-index.js, docs/audit/audit-data.js, docs/audit/index.html | derived | coord-regen from authored nodes and logs | none |
| .agents/log/*.jsonl, .agents/requests.jsonl, docs/audit/audit-log.jsonl, docs/audit/change-log.jsonl, docs/coordination/xmsg.jsonl | register | coord-register and official append tools | none |
| docs/lessons/defect-classes.md | register | defect-register driver for class entries | none for independent additions |
| docs/notes/rulings.md and its view | authored decision register | coord decide rule, then render | Astra serializes decisions |
| src, tests, DESIGN.md, docs specs, designs, architecture, plans and proof | authored | one writer per file, including each rendered view | Sol allocates paths. Stop at an unowned seam. |

## Tracks

Every row runs under epoch 150 with the Owner **astra-owner-1230** (GPT-6.3 Astra), register **docs/notes/rulings.md**. Address decisions with `coord decide request --to astra-owner-1230`. **sol-coord-1230** (GPT-6.2 Sol) alone integrates. Budgets are calls, maximum planned tokens and deadline from acknowledgement. A deadline stops work for a status message, never implies success. Each row exits on its proof or reports a blocker and a clean handoff. One transient retry. No downstream reader may clear its own work.

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| CN wire · Astra 6.2 | PromptRedactor, ByokLlmTransport, GeminiTransportAndSettingsV2Tests | N1 and N2 | T2 | 0 | 62 / 36k / 33 min | five decoded dialects, empty and populated context, redaction and changed hash | Codex observed-only, 150 |
| CN geometry · Astra 6.3 | CouncilSourceAssessment and focused Analysis tests | N3–5 | T2 | 0 | 50 / 32k / 25 min | original Maui control, independent rails, cap-only and one-sided mutation | Codex observed-only, 150 |
| CN integration · Sol | AssistantService, CouncilSourceReply, council engine, compiler, report, CLI, consent and result cards, integration tests | wire, geometry. ST water before the shared Studio join | T2 | 0 | 180 / 88k / 100 min | refusal, identity, claims, actual review, archive, Studio and CLI proof plus independent gates | Codex observed-only, 150 |
| RL r1c · Astra 6.2 | CfdRunProgressTests and WIN32-POWER class | existing reader condition C1 | T1 | 0 | 30 / 16k / 20 min | foreign display holder, wrong request red, correct release green | Codex observed-only, 150 |
| ST r2f · Astra 6.3 | StudioBriefExtractor, Studio water adoption, setup, receipt copy and tests | existing water review list | T2 | 0 | 45 / 30k / 30 min | signed and comma temperatures, precision, preserved state, three plants, both water lenses and reader | Codex observed-only, 150 |
| OP r2a · Astra 6.3 | optimizer historical receipt and refusal-count readers, copy and tests | existing OP veto list | T2 | 0 | 45 / 30k / 25 min | older record shows missing gate and actual result, counted refusals, repeat veto checks | Codex observed-only, 150 |
| MS r2b · Sol | read-only verification of a43eb773 and determinant evidence | original CFD correction | T2 | 0 | 22 / 15k / 20 min | Analysis and CLI results, independent CFD lens and reader. Drag unassessed | Codex observed-only, 150 |
| Independent read · Opus | sanitized source excerpts and measured results only | frozen revision | T2 | 0 | 1 / 16k / 5 min per packet | criterion, uncertainty, falsifier and new test. Fresh verifier repeats decisive faults | Claude Code 2.1.358 observed-only, 150 |

All doorbells unproven. Fallback for any unavailable worker is another qualified Codex worker on the same contract. For a reviewer change the model and keep the author out. Claude Opus 5.6 ran a restricted print-only review with no tools, no MCP configuration, disabled commands and no persisted session. This exercises excerpt review only. Sonnet, Grok and Antigravity execution are unsupported until qualified. No Windows Grok invocation or new WSL install. An ambiguous issue stays with Codex or Opus. A bounded task for a newly qualified harness must include allowed files, revision, exact expected outputs, negative controls and a stopping condition.

## Serial spine

| item | why it cannot be parallel | who owns it |
|---|---|---|
| AI contract and vocabulary | Changes affect all seats and both readers. No narrow recipe work precedes the decision. | Astra |
| Consent, source facts, Studio and CLI | One report must have one meaning. Water changes touch the same Studio file. | Sol |
| Desktop proof, full ring and push | Shared display, compute capacity, origin head and main CI | Sol, one holder, at most two builders outside the ring |
| Acceptance and veto challenges | An advisory read cannot approve the change | Astra and independent non-author technical reader |

## Seams

| from -> to | the request | resolved by |
|---|---|---|
| Wire -> integration | One native part for the text, add the quoted part only when populated. Bind all parts before dispatch. | Decode every shape and refuse changed parts. |
| Geometry -> integration | Exact source digest, certified geometry, both chords and upper/lower outline check. Missing observations remain absent. | Recompute locally and keep drafts out of the promotion ledger. |
| ST -> CN | Preserve accepted operating conditions and exact submitted text in StudioWorkspaceView.Wing.cs. No overlap in the water, prompt and receipt sections. | Sol reconciles after ST. Run both focused suites on the joined file. |
| ST -> OP | DESIGN.md additions stay on assigned copy rows. | One row per string, review the merged table. |
| Reviewer -> Owner | A challenge names the veto, revision, test, expected and observed result and uncertainty. | A fresh verifier repeats. Astra records sustain, amend or withdraw. An Astra veto requires independent technical clearance even when challenged. |

Retain the exact existing controls in [ADR-0020](../adr/0020-compute-mediated-multi-model-rigor-council.html) line 63, “Only `/wing promote` may reconstruct, check both digests, parse and assess certified geometry, preview and commit one undoable revision through `AuthoringSession`”, and Amendment 1, “The app sets no size limit on a council request.” The existing no-size scan in MultiModelRigorCouncilTests enumerates its own finite paths, tokens and allowed evidence. Run it unchanged. No new recursive scan or exception. Draft checks and measured legacy candidate checks can both hold because drafts do not occupy promotion rows.

## Struck tracks

| track | why it was not worth its multiplier |
|---|---|
| Separate tip recipe, generic prompt translator and extra model arbitrator | Would introduce the bottleneck the proposal removes. |
| One writer per provider or per client | The adapters share a file. The clients share an evidence definition. One contract and one integration owner. |
| A new Grok runtime in WSL | Excerpt review needs no repository or solver permissions. |

Plan for a possible 15× token multiplier in distributed reasoning. Maximum three active delegates, two build slots and one Desktop lock. Wire and geometry earn separate work by isolated failure modes. In-flight fixes keep the author's context. Machine tests can overlap a read. Approval requires independent context. More authors add contention.

## Order of operations

| # | action | cost | why now |
|---|---|---|---|
| 1 | `coord leader pin sol-coord-1230` and confirm epoch 150. Renew while live. | single ref | Prevent stale control. |
| 2 | Reject an undispatchable compiled prompt or unanswered DR item. Read current claims, approve scope and assign a clean tree before spawning. | one preflight per owner | Contain drift. |
| 3 | Finish RL r1c, then ST r2f, OP r2a and MS r2b when reviews clear. Verify fetched CI at the exact head, all holds, full local ring, push and read back. | one join at a time | Old red and unresolved findings remain binding. |
| 4 | Prove the source contract against the canonical Studio prompt and a separate non-preset design. Run independent review before exposing the new disclosure or report. | CN budget above | No live key use or cloud spend. |
| 5 | Release downstream work only against joined seams. | replan with current heads | Avoid a decision cycle. |

## Remaining wave dependencies

Use the contract files in [continuation §4](continuation-2026-12-30-codex.html). These are queued dependencies, with no implicit dispatch.

- RL r1c and MS r2b unlock RL r2 start, harvest and recovery. Then XS r3, MS r3, OP r2 and later RL r3. Keep cloud, x64 and live solver authority separate.
- ST r1c addresses GPU truthfulness. ST r2b requires the UX read, then ST r2d and r2c. ST r3 waits on ST r1c, the new council Studio seam and ST r2b. ST r3c owns disambiguating air and water. ST r4 remains queued.
- OP r2b waits for r2a. The replacement CN seam gates CN r2b, r3d, r3e and the eight mesh-only wings. Write missing contracts before CN r2c, r3d, MS r3, OP r2, ST r3c or eight meshes. Reassign LG r2 under 412.
- GV r3f at 457596b2 retains items 1, 4, 5 and the backlog rows. Recheck all registers, starting at FR-321 after rev4. GV r3g follows the CI rehearsal for each branch. GV r3c part B remains. Keep private XS r2 unpublished.

## Status

| Completed | Remaining | Best next action |
|---|---|---|
| Ownership, clean worktree sweep, contract, isolated adapter and geometry tests, first excerpt read | Independent repeats, unresolved technical gates, complete integration and protected joins | Confirm green CI and repeat the smallest decisive failure on each exact head. |

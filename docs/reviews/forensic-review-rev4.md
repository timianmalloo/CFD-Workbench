---
id: forensic-review-rev4
title: "CFD-Workbench rev4 • what reached main and where the council loses intent"
type: doc
status: superseded
owner: "@timianmalloo"
tags: [forensic-review, council, foildsl, solver, handover]
links:
  - { to: forensic-review-rev3, rel: supersedes }
  - { to: forensic-review-rev4-backlog, rel: relates-to }
  - { to: architecture-entry, rel: relates-to }
  - { to: proof-council-intent-rev4, rel: relates-to }
  - { to: plan-council-intent-rev4, rel: relates-to }
  - { to: coordination-eight-waves-rev3, rel: relates-to }
  - { to: design-wing-candidate-tip-and-taper, rel: relates-to }
  - { to: design-section-reynolds-range, rel: relates-to }
  - { to: rulings, rel: relates-to }
  - { to: proposal-council-designer-intent, rel: relates-to }
review-by: "2027-01-29"
summary: >-
  Review at b3f41186 of the December 28–30 handover and the two Maui briefs. A certified corner is expressible in FoilDSL but blocked by the council response format. Four proposed items, FR-317 through FR-320.
review-suggested: []
---

# What reached main, and where the council loses intent

**30 December 2026 · Windows ARM64 · Rev4**

The council now does a better job of ruling out a bad candidate. It still restricts what a model can propose before Workbench sees the design. **The same geometry engine certified a rounded wing that the reply contract has no way to submit directly.** The user does not need a more carefully worded version of the Maui request to demonstrate that limitation.

[Read the proposal](../proposals/council-designer-intent.html) · [Reproduce the result](../proof/council-intent-rev4/README.html) · [Triage four items](../backlog/forensic-review-rev4.html) · [System map](../architecture.html)

**Verdict — Continue development. Hold acceptance of unrestricted AI design and end-to-end solver readiness.** One new P1, two P2 and one P3. No new P0 substantiated. This is a delta from [rev3](forensic-review-rev3.html). Its assigned work and tests remain in the [eight-wave plan](../coordination/eight-waves-rev3.md).

## What changed in two days

**Verified** means observed at the target or in a named record. A historical measurement is attributed to its record. **Inferred** identifies an interpretation. **Flagged** identifies missing proof. All times below use Pacific time unless marked UTC.

| Work | Verified at the snapshot | What still matters |
|---|---|---|
| Council and Studio | Dec 28 commit `3c2fb383` preserved designer text. CN r1 `2173d941` moved eligibility to local rules. ST r1b `c677fce8` aligned Studio with the engine. CN r2 `cb7c9eb4` removed the product byte ceiling and clarified cavitation screens. | The [benchmark](../proof/wing-council-benchmark/README.md) uses seeded replies. Its 5/5 picks for two and three seats do not prove live superiority. Providers can still refuse large messages. |
| Geometry and requests | ADR-0002 accepted at `76b3ebe1`. GE r1 `b18409c5` corrected the certificate work count. CN r3a `7cf51dd8` joined a [tip and taper design](../design/wing-candidate-tip-and-taper.md). CN r3c `e41bab46` joined a [Reynolds range design](../design/section-reynolds-range.md). | Designs are documents. The reviewed compiler still lacks the new fields. FR-310 covers edge shaping and unread preferences. FR-313 covers area behavior. A design for three more fields cannot guarantee general expressivity. |
| Solver and setup | RL r1 `12948eb1` and r1b `069fca9d` strengthened failure handling and missing-output checks. ST r1 `715d896e` addressed setup. ST r3a `76b66299` designed the longer dialogue. | The [timing proof](../proof/stop-run-timing/README.md) records a 21 s median wing iteration on that machine and a 5 s Stop criterion. Crash recovery and full setup remain open. No new solve here. |
| Mesh, optimization and preview | MS r2 `ad3691e9` measured determinant on 19 meshes. OP r1 `cc6b52fc` added a thickness gate. LG r1 `1a6c7e23` records the preview tier. | The [mesh study](../proof/structured-determinant/README.md) locates small determinants near the tip. A low value alone does not quantify drag error. Preview is a separate tier. Older optimization results need truthful labels. |
| Other work | The [SU2 spike](../proof/su2-stage0/README.md), import studies and Azure specifications are evidence or plans. GV r3e `831f1cea` changed join checks. | OpenFOAM remains the primary 3D route. No SU2 product backend or Azure deployment follows from those documents. |

**At handover.** Claude's [December 30 continuation](../coordination/continuation-2026-12-30-codex.html), sections 2 and 9, landed during the review at `2728fce6`. That commit changed documentation only. The five branch heads match local Git. The findings below are attributed to the handoff, separate from verified main behavior.

| Branch head | What Claude reported |
|---|---|
| `33bbe3d9` • awake check | Conditional pass. Check the release call and correct the register before the first join. |
| `936e38a5` • water | Blocked. The reader found decimal-comma and negative temperatures treated as positive 5 °C. This is material to design fidelity. |
| `99dccaa0` • optimizer | Blocked. A statement about excluding softer wings can misdescribe saved results from before the gate. |
| `a43eb773` • determinant | CFD correction in place. Analysis and CLI checks at this head and independent reads remain. No new solver evidence. |
| `457596b2` • governance | Join checks and backlog numbering in progress. This review uses FR-317–320 after the previous maximum of 316. |

The eight-wave plan at lines 189–205 records the interim Owner and independent review arrangement. Ruling 411 holds the **joins** of CN r3b, CN r2b, RL r2 and ST r3 for Fable review. That does not establish that those builds are complete. This review makes no ruling and starts no round.

## Reconstructing the conversation

**Verified from the local Claude project transcript**, session prefix `1d1b3483`, and cross-checked with the repository audit. The line numbers refer to that session's JSONL. The repository contains the relevant findings without a new copy of the transcript.

| Dec 29 | Exchange | What survived checking |
|---|---|---|
| 16:14 • 20827 | The designer reported repeated failures to taper and round the tip. The request included a strict ratio, leading rounding required and trailing rounding optional, section-first exploration, a pressure-recovery preference and wave-riding trade-offs. | Audit `al-01MB24SBG3HNYN5E8MP5NXBW2V`. This was already precise about the edges. |
| 16:20 and 16:35 • 21465, 21894 | Claude initially conflated a rounded cap with outline corners and counted nine families. Its correction cited Ruling 407. | Eight names in the opening directive. The outline fillet and cap are independent. The design language can express both. |
| 16:35–16:36 • 21908, 21987 | The revision substituted “tapered” for the starting outline and `Tip style must be "rounded"` for the two edge instructions. Claude suggested the family name might steer a model. | Audit `al-01MB27HBCA2Z4FYX013B341S0B`. That steering effect was conjecture. The shorter sentence no longer distinguishes the mandatory edge. |
| 18:33 • 23947 | The later answer separated operating range, load versus area and the interpretation of “rounded”. | [Rulings 407–408](../notes/rulings.md) and the two designs preserve these trade-offs. The speed figures were calculations, not a replay of Studio or an observed model answer. |

**What I ran.** Both complete pasted briefs, stripped only of their chat wrappers, survived the council sanitizer exactly. Both extracted “less than 20%” as a soft ≤ 0.20. With identical controlled physical inputs the offline generator emitted the same four sources for both wordings. Their ratios were 20.0%, 20.0%, 20.8% and 19.6%. All four lacked outline fillets. Even the family named Tapered exceeded the requested upper bound.

**Disconfirming control.** A 2 mm leading corner added to the fourth source parsed and certified. The larger of the corner ratio (19.6%) and flat ratio (18.7768%) remained below 20%. The current validator refused both `tipStyle` and `foilDsl` in separate first-field probes. These are controlled inputs, not the user's original provider calls. The test does not establish that every requested feature is feasible or that a model would generate this wing.

## Where the loss occurs

| Layer | Observed contract and consequence | Countercheck |
|---|---|---|
| Input and storage | StudioWorkspaceView.Wing.cs:1142–1176 and 1275–1276 passes a typed taper and text. WingBriefCompiler.cs:185–187 normalizes text. StudioBriefExtractor.cs:312–318 weakens the comparator. | The sanitizer preserved both actual pastes. The physical brief identity deliberately ignores prose. A shared physical key cannot establish identical intent. |
| Request | CouncilContextPacketBuilder.cs:27–44, 90–105 and 190–192 carries a cleaned string. MultiModelRigorCouncil.cs:628–708 explicitly directs attention to it, then maps preferences onto eight outline families and five arches. | The four-stage replay test passes. The current user message is a wrapped packet. Neither deletion of the entire prompt nor model indifference is demonstrated. |
| **FR-317** • issue, P1, Verified | The closed shape in AssistantValidators.cs:165–183, 1729–1735 and CouncilComputeBarrier.cs:311–319 limits construction. OfflineWingStrategist.cs:178–202 leaves the tip defaults in MultiSectionWingModels.cs:44–47. This meets the old closed contract but conflicts with the user's new design principle. | MultiSectionRecipeSeeder.cs:103–138 already emits both features. A channel repair is a bounded later operation. It does not admit an arbitrary original design. The local control certified. |
| **FR-318** • risk, P2, Inferred impact | MultiModelRigorCouncil.cs:649–651 asks for fidelity, yet :1459–1471 records the proposed order separately. CouncilComputeBarrier.cs:269–280 sorts fronts by drag, critical speed, hash and slug. The pick may look like a full preference match. | This is intentional T0 authority under council spec A6, line 197. CouncilConvergenceCard.cs:665–667 labels a pick. No evidence that a user misread it. Unmeasured preferences need their own status. |
| **FR-319** • issue, P3, Verified source | CouncilConsentCard.cs:430 says “exact request”. Lines 287–292 show the shared packet. The stage label, target list, instructions, later quoted material and provider envelope can differ. | Spec A9.1 permits shared packet plus versioned templates. The packet includes template versions at CouncilContextPacketBuilder.cs:186. The finding concerns the tooltip, with no allegation of an unauthorized send. |
| **FR-320** • todo, P2, Verified coverage gap | MultiModelRigorCouncilTests.cs:97–221 checks prompt clauses across the stages. FR-208's replay checks evidence and vetoes. Neither proves that unfamiliar legal FoilDSL survives a full proposal round trip. | The actual green prompt test and failing field probes coexist. Add this oracle to the existing evaluation suite when the contract changes. |

## Grok and WSL are separate decisions

**Verified record.** The December 30 transcript at 31294–31350 explains the installation confusion. Claude reported that the default Ubuntu user changed after a root-only install and that it installed the CLI for the normal user. The handover listed sign-in as open. This review did not inspect credentials or run Grok.

The [defect register](../lessons/defect-classes.md) records a CLI review deleting the scratch directory that also held its output and exiting successfully. Ruling 410 D2 records failed Windows isolation checks. It allows physics and solver reviews with the designated Claude reviewer alone, recording the missing Grok read. Resuming **that external CLI** requires the stated WSL isolation proof. The optional reviewer has no runtime role in OpenFOAM. The app's xAI path uses HTTP in ByokLlmTransport.cs:506 and 682–708.

**Human direction adopted for this review.** For a second opinion, send only approved excerpts and test results. Request missing evidence by reference. Keep the reply separate, verify it is nonempty and independently reproduce decisive checks. Any external disclosure still needs permission. Changing the assigned veto holder requires a separate ruling. No Grok installation or login is needed. [The decision note](../notes/council-independent-review.html) records what the reviewer received.

## Baseline and scope

**Verified target** — `main b3f41186`, clean after fetch and fast-forward check, two local commits ahead of origin. Windows ARM64. Separate review tree because the primary was active. There are 457 reachable commits since rev3's `0eb9f4ef`, including branch history. The 44 first-parent subjects starting with `chore(join)` since Dec 28 include documentation and recovery entries. Neither number measures feature completion.

```text
Reviewed commit b3f411861bd89155d6de2b650b31778152235709
```

**Baseline checks** — Release built with four warnings and no errors. Three Avalonia loader warnings and one duplicate loopback source warning. The non-Desktop ring and documentation results are recorded below. A first documentation check correctly rejected a reviewer-created test log containing a local path. The scratch log was excluded from delivery. No production defect is attributed to that failure.

**Graph** — Initial inventory, 869 artifacts, zero defects or orphans, 468 past review and 171 flagged entries. Counts can overlap. The one-hop council packet was bounded. The cited sources were opened separately. A passing graph does not clear document drift. README.md:3–35 still names macOS, a sixth Export project and an undecided CFD backend. The solution, ADR-0014, Ruling 310 and the five project manifests supersede that overview. Track under FR-229.

| Lens | Verified scope and remaining uncertainty |
|---|---|
| Architecture, APIs and ownership | [Architecture entry](../architecture.html) covers the context, containers, sequence and type relationships. Desktop references CLI and Analysis. CLI references Core, Persistence and Analysis. Both libraries depend on Core. The five manifests form an acyclic graph. CLI entry WingGoalSeekVerb.cs:18–60 and 419 onward. No new service. |
| Data and recovery | ProjectStore.cs:12–73 exposes expected disk hash, publication and durability state. Reports carry reconstructible source chunks and separate surface identity (WingReportModels.cs:7–45). New replies would require explicit versioning. No migration or crash injection exercised. |
| Security, privacy and concurrency | Consent, redaction, coverage, retry and cancellation at MultiModelRigorCouncil.cs:815–1061. The [threat model](../security/threat-model.md) and [privacy register](../security/privacy-review.md) remain the baseline. Never equate a model message with consent. No live endpoint, credential or penetration testing. |
| Reliability, latency and cost | The [solver proof](../proof/stop-run-timing/README.md) and benchmark distinguish local time from provider time. The replay measured a largest prompt of 51,028 bytes. No fresh model spend or production latency estimate. |
| UX and accessibility | Consent preview and convergence card checked at source including accessible naming and copy. No new Desktop pixel, focus or screen-reader evidence. Render checks here cover the documents. |
| Supply chain and release | global.json pins SDK 10.0.402 with patch roll-forward. Core references Blake3 and Rhino3dm. Desktop includes Avalonia and has a lock file. The temporary file-based probe initially emitted NU1903 for the SDK's implicit AOT compiler. The proof runs managed with AOT publishing disabled. No product exposure inferred. CI tests x64 and ARM64 without Desktop and runs docs checks on Ubuntu (.github/workflows/tests.yml:14–56). No signed release or x64 run verified here. |
| Maintainability and traceability | Inventory included 392 source and 308 test C# files. The TODO/FIXME/HACK scan found a Todo enum and its use. Detailed code review concentrated on the changed path. Adjacent subsystem status relies on the linked joins and proof notes. |

## Independent checks and readiness

**Verified local baseline.** Git Bash `bash tools/run-tests.sh --no-desktop` completed in 610 s. Core 1,330 passed and 5 skipped. Analysis 679 passed and 10 skipped. CLI 130 passed and 2 skipped. Zero C# failures. Python ran 89, skipped 2 and reported OK. The runs-root guard found no change. The prompt-preservation and silent-reviewer tests both passed. Desktop was excluded. The four warnings belong to the Release build.

**Independent Test Architect and SRE — PASS for plan and evidence.** The reviewer checked the logs and source and requested a missing-control guard and exact refusal checks. Both now fail closed. This is a snapshot probe. It must be revised when the response contract changes.

**Independent model review — PASS for the excerpt method. BLOCK activation for AI, data, privacy and security.** A separate GPT-6.2 Astra session received only the [evidence packet](../notes/council-independent-review.html) in its instructions and used no tools. It called for a real adapter check, a non-preset round trip, evaluation identity and coverage, bounded parsing, and refusal without authoring mutation. A shared packet can omit decisive evidence. The geometry check is local. Actual provider behavior and independence remain unverified.

**Architecture, Simplifier and UX — PASS for exploration.** Retain packet freshness, preview and undo. **Documentation Steward — conditional PASS** on correcting the determinant branch status. The table above now follows the committed handover. **Distributed review — PASS for the read-only method.** Its reviewer still requires separate verification. No product activation veto was cleared.

| Completed | Remaining | Best next action |
|---|---|---|
| Traced both briefs, exercised the parser and validator, reconciled main with Claude's work and isolated four proposals | Human triage, head-specific branch fixes, Desktop and live model evidence | Decide whether to replace the reply boundary before further extending the recipe. Keep the local geometry and evidence checks. |

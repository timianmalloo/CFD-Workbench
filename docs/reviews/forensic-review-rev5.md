---
id: forensic-review-rev5
title: "Forensic review rev5: the wish is read well and then lost (main 2d4550d20)"
type: doc
status: in-review
owner: "@timianmalloo"
phase: review
tags: [forensic-review, council, studio, solver, governance, continuation]
links:
  - { to: forensic-review-rev4, rel: supersedes }
  - { to: forensic-review-rev5-backlog, rel: relates-to }
  - { to: architecture-entry, rel: relates-to }
  - { to: coordination-continuation-2027-01-01, rel: relates-to }
  - { to: proposal-gull-and-polyhedral-height, rel: relates-to }
review-by: "2027-02-01"
summary: >-
  Review of main 2d4550d20, 654 commits after rev4. Tests and hosted checks are green and the solver side is much more
  honest. Five new P1: after the brief is read correctly, every route to a wing drops or hides stated limits, and a council
  run can be lost on close. Compares the result with the session history of the interrupted run.
review-suggested: []
---

# Forensic review rev5: the wish is read well and then lost

1 January 2027. Main `2d4550d20`, Windows ARM64.

**Verdict: main is healthy to test and to build on. It is not ready as the place where a person's brief becomes their wing.** No P0. Five new P1, all on the way from a brief to a wing.

| | rev4 (30 December) | rev5 (today) |
|---|---|---|
| Tests without Desktop | 2,139 passed | **2,468 passed, 0 failed** (Core 1,391, Analysis 893, Cli 184) |
| Desktop tests | excluded, not in CI | **on GitHub in eight parts, x64 and ARM64, all green** |
| New findings | 1 P1, 2 P2, 1 P3 | 5 P1, 8 P2, 5 P3 |
| Of rev4's four rows | | 1 fixed, 1 partly fixed, 2 open |

**Labels.** *Verified*: the line was opened or the command run in this review. *Inferred*: reasoned. The lead re-opened the evidence of each new P1.

## 1. The main result

The brief reader is strong. It uses each number or says why not. **The loss comes after it, and it depends on how many model keys are ready.**

| You have | What you get | What is lost |
|---|---|---|
| Two or more keys, a worded brief | The models see your full words and may answer with any FoilDSL wing | **No wing.** No draft is compared with your numbers, previewed or applied (FR-356) |
| One key | A wing, committed at once | Only the maximum span is enforced. Other misses are not said (FR-357) |
| No key, "Run offline preset" | A wing | Tip share, rounding, root chord and speeds. For "tip under 20 %" it drew **38.0 %** (121.8 mm root, 46.3 mm tip) (FR-360) |
| `--structured-only`, two keys | Recipe wings | A wing that misses a stated limit can be applied without a word (FR-358) |
| Command line with `--prompt` | Recipe wings | Every stated number except the water, in silence (FR-361) |

This explains the report of 29 December: "I have continuously asked for a tapered wing and rounded tip, yet I don't get either". The ellipse branch improves **which** recipe is offered. It does **not** close the gaps above: I checked `cn-r4c-ellipse`, `cn-r7-on-joint10` and `st-r6-joint-mends`, and none changes these lines.

The part that would close most of it already exists. `WingSourceEvaluator` compares a wing with the stated limits, and would call 20.0 % a miss for "less than 20 %". **Nothing in the product calls it.**

## 2. New findings

Full rows with acceptance checks are in the [backlog](../backlog/forensic-review-rev5.html).

| Id | Priority | Finding | Evidence |
|---|---|---|---|
| FR-356 | P1 | A council draft is never judged against the brief, previewed or drawn | `MultiModelRigorCouncil.Source.cs:87-101`, `StudioWorkspaceView.Wing.cs:2263` |
| FR-357 | P1 | With one key, a wing is applied with only the maximum span enforced | `CandidateIntentValidator.cs:128-131`, `StudioWorkspaceView.axaml.cs:2444-2480` |
| FR-358 | P1 | The structured council can apply a wing outside a stated limit; breaks Ruling 428 D2 | `StudioWorkspaceView.Wing.cs:996, 2263, 2344-2368` |
| FR-359 | P1 | A council run in a project without a wing cannot be saved, and closing asks nothing | `WorkbenchController.cs:371, 4677`, `MainWindow.axaml.cs:550` |
| FR-360 | P1 | The offline preset drops limits that the same reply says it has read | `StudioBriefExtractor.cs:620-672`; command run |
| FR-361 | P2 | The command line ignores the numbers in `--prompt` in silence | `WingGoalSeekVerb.cs:174-246`; run |
| FR-362 | P2 | "Rounded tips and a straight trailing edge" rounds only the trailing corner | `WingRequestReader.cs:346` |
| FR-363 | P2 | The Notebook ignores "cruise" and "top" speeds | `NotebookCandidateRunner.cs:364-376` |
| FR-364 | P2 | The council card checks each draft three times on the window's thread | `CouncilConvergenceCard.cs:632, 641` |
| FR-365 | P2 | Analysis, Run and sweeps start in salt water at 15 °C, whatever the project states | `WorkbenchController.cs:327`, `RunWorkspaceView.axaml.cs:736` |
| FR-366 | P2 | Opening Run or Results measures old 3D runs on the window's thread | `RunWorkspaceView.axaml.cs:369`, `CfdRunShape.cs:22-46` |
| FR-367 | P3 | The daily Desktop run can be green for a commit that it did not test | `tools/desktop-daily.sh:14-45` |
| FR-368 | P3 | A notebook hand-off records a default water as the person's choice | `AuthoringSession.cs:4493-4504` |
| FR-369 | P2 | Stated heights along the span cannot be required or checked (gull) | `Geometry.cs:351, 354`; run |
| FR-370 | P2 | Removing the solver can remove a Linux that the person made, in one narrow case | `SetupExecutor.cs:456-472, 520-540` |
| FR-371 | P3 | The command line makes a project at a path from which it then refuses to open it | run |
| FR-372 | P3 | The architecture documents hold about 120 stale source pointers, and no gate runs their check | `tools/check-architecture-docs.py` |
| FR-373 | P3 | A planted test fault can hang for hours, and finished fixes wait outside git | fr006 run of 31 December |

**FR-370 in plain words.** It needs three things at once: the app once installed its own Linux, that Linux is gone, and you then made one yourself with the same special name in the app's own folder. The reader of the setup branch ranked it first. I rank it P2 because the case is rare. The fix is written on `8w/setup-r1-resilience`.

## 3. Compared with the session history

The session history says what the run **believed**. This review says what the code **does**.

| Topic | Session history and backlog | This review |
|---|---|---|
| Council | "The models get the designer's own words and may return any shape" (done) | True, and it ends there: no step leads from a draft to a wing. Known as design round r4, but **no backlog row** existed |
| Ruling 428: a missed limit blocks promotion | Recorded as in force | Holds offline. Does **not** hold in the structured council |
| FR-199: stated water counts "on every path" | Done, 31 December | True for the command line, notebook and optimizer. **Not** for the app's Analysis, Run and sweep forms |
| Council results "are kept" | Said in the app's own text | Only until the app closes, when no wing is open |
| Backlog | 224 open rows | About 36 rows are done on main and still listed; 64 rows were never filed |
| Waves | 1 done, 2 and 8 mostly, 3, 5 and 7 partly, 4 designed only, 6 at stage 0 | Agrees. The code shows no more and no less |
| Solver honesty | Claimed: no lost output reads as converged, stop ends the solver, tips measured | **Confirmed by reading** |
| Main is green | Claimed | **Confirmed**: local run and hosted run of the exact commit |

**What this changes in the plan.** The run's next steps were mostly new abilities: ellipse, second live council run, Azure, SU2. The review adds one thing in front of the second live council run: **connect the evaluator that already exists** (FR-356 to FR-360). Without it a paid run again gives text and no wing, as the first one did.

## 4. Rows with a wrong status

| Row | Now | Evidence |
|---|---|---|
| FR-317 | Partly fixed: full FoilDSL is accepted. The rest is FR-356 | `CouncilSourceReply.cs` |
| FR-318 | Open | The card does not show what decided the pick |
| FR-319 | **Fixed**, no test holds the sentence | `CouncilConsentCard.cs:462` |
| FR-320 | Open | No comparison of brief and result exists |
| FR-200, 204, 210, 212, 226, 321, 322, 323, 332 | **Fixed**, no status recorded | read in source |
| FR-222 | **Fixed** | the pick stands without a stage-4 answer |
| FR-313 | Fixed in Studio, not on the command line | `OfflineWingStrategist.cs:224-237` |
| FR-197, FR-211 | Partly fixed | no disk check before one run; no "write now" on a user's Stop |

About 24 more rows are done by their join text and were not re-read here. They are listed in the continuation plan.

## 5. What is better than at rev3

- **Runs.** A run leaves a record before its first step. `Converged` needs a whole log. A crash is reported at the next start.
- **Mesh.** Each result states how far the meshed tip is from the drawing. A tip squared off by more than 3 mm is not solved unasked.
- **Estimates.** A wing drag with a missing part is no longer summed from the rest. One water table serves all.
- **Checks.** Each pushed commit is read for private data. The Desktop tests run on GitHub on both processors.

## 6. Lenses

| Lens | State |
|---|---|
| Architecture | Five projects, no new one, no cycle. **Not regenerated**: the entry document was kept, and its pointers are stale (FR-372). Two very large files remain: `StudioWorkspaceView.axaml.cs` at 6,792 lines and `WorkbenchController.cs` above 5,000 (FR-014) |
| Implementation and design | Reviewed in the delta. Solver half: two P2, two P3. Council half: five P1, four P2 |
| Data and recovery | Persistence did not change in this delta. FR-359 is the one loss path found |
| Security and privacy | Consent, redaction and the money limits were read and stand. No key was read and no model was called. A link in a brief would still reach a provider (known, unfiled) |
| Performance | Two paths block the window (FR-364, FR-366). Lengths are not measured |
| Supply chain and release | No new dependency. The software notices check is still open (FR-029) |
| Accessibility | **Left out**, by the user's word of 29 December |
| Tests | Strong. Gap: no test follows one brief to one wing (FR-320) |

**Not covered.** Nothing was clicked in the Desktop app. No 3D solve, no live model, no x64 computer, no timing. The section, elevation, results and optimizer views were not read in full.

## 7. Who checked what

Two independent reviewers each read one half and dropped the findings that failed their own counter-check. The lead did not write those findings. It re-opened the evidence for the five P1, ran the preset case, and searched three unfinished branches for a fix. It lowered FR-370 from the branch reader's first place to P2. FR-369, FR-371, FR-372 and FR-373 are the lead's own and **have had no second reader**.

| Completed | Remaining | Best next action |
|---|---|---|
| Baseline, two-sided code review, comparison with the session history, 18 rows | Your triage. A hand test of the app. Second reader for the lead's four rows | Decide whether FR-356 to FR-360 go in front of the second live council run. I recommend yes |

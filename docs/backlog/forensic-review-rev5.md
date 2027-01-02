---
id: forensic-review-rev5-backlog
title: "Rev5 backlog: from a read brief to the wing that was asked for"
type: doc
status: proposed
owner: "@timianmalloo"
tags: [forensic-review, backlog, council, studio, solver, governance]
links:
  - { to: forensic-review-rev5, rel: relates-to }
  - { to: forensic-review-rev4-backlog, rel: relates-to }
  - { to: forensic-review-rev3-backlog, rel: relates-to }
  - { to: coordination-continuation-2027-01-01, rel: relates-to }
  - { to: proposal-mesh-strategy-openfoam-su2, rel: relates-to }
review-by: "2027-02-01"
summary: >-
  Eighteen rows of the review, FR-356 to FR-373, and seven of the accepted mesh strategy, FR-374 to FR-380. Five P1 on the
  way from a brief to a wing come first. The next free number is FR-381. The 64 collected rows of the interrupted run still have to be filed from there.
review-suggested: []
---

# Rev5 backlog

[Review](../reviews/forensic-review-rev5.html) · [Continuation plan](../coordination/continuation-2027-01-01.html)

**You triage.** All rows are proposed. The rows of rev3 and rev4 keep their numbers. The next free number is **FR-381**.

| ID | Kind | Priority | What and why it matters | Evidence | Status |
|---|---|---|---|---|---|
| FR-356 | issue | P1 | A council draft is never judged against the brief, previewed or drawn. A person pays for up to 3n+1 calls and gets text | `MultiModelRigorCouncil.Source.cs:87-101`, `StudioWorkspaceView.Wing.cs:270, 2263`; `WingSourceEvaluator` has no caller | proposed |
| FR-357 | issue | P1 | With one key a wing is applied with only the maximum span enforced, and no miss is said | `CandidateIntentValidator.cs:128-131`, `StudioWorkspaceView.axaml.cs:2444-2480` | proposed |
| FR-358 | issue | P1 | The structured council can apply a wing outside a stated limit, because the missed limits are not carried over | `StudioWorkspaceView.Wing.cs:996, 2263, 2344-2368` | proposed |
| FR-359 | risk | P1 | A council run in a project without a wing cannot be saved, and closing asks nothing, also while paid requests run | `WorkbenchController.cs:371, 4677, 5021`, `MainWindow.axaml.cs:550` | proposed |
| FR-360 | issue | P1 | "Run offline preset" drops tip share, rounding, root chord and speeds under a reply that says they were read | `StudioBriefExtractor.cs:620-672` | proposed |
| FR-361 | issue | P2 | `wing strategize` and `goal-seek` ignore stated numbers in `--prompt` in silence | `WingGoalSeekVerb.cs:174-246` | proposed |
| FR-362 | issue | P2 | "Rounded tips and a straight trailing edge" rounds only the trailing corner | `WingRequestReader.cs:346` | proposed |
| FR-363 | issue | P2 | The Notebook ignores stated "cruise" and "top" speeds and does not mark its own as assumed | `NotebookCandidateRunner.cs:364-376` | proposed |
| FR-364 | risk | P2 | The council card checks each draft three times on the window's thread | `CouncilConvergenceCard.cs:632, 641`, `StudioWorkspaceView.Wing.cs:2401` | proposed |
| FR-365 | issue | P2 | Analysis, Run and the sweep form start in salt water at 15 °C whatever the project states. Against fresh water at 22 °C the density differs by 2.8 % and the Reynolds number by 24 % | `WorkbenchController.cs:327`, `RunWorkspaceView.axaml.cs:736`, `SweepController.cs:53` | proposed |
| FR-366 | risk | P2 | Opening Run or Results measures the tip of every older 3D run on the window's thread | `RunWorkspaceView.axaml.cs:369`, `ResultsWorkspaceView.axaml.cs:433`, `CfdRunShape.cs:22-46` | proposed |
| FR-367 | risk | P3 | The daily Desktop run can be recorded green for a commit that it did not test | `tools/desktop-daily.sh:14-45` | proposed |
| FR-368 | issue | P3 | A notebook hand-off records a default water as the person's own choice | `AuthoringSession.cs:4493-4504` | proposed |
| FR-369 | todo | P2 | Heights along the span (gull, polyhedral) can be drawn but not required or checked | `Geometry.cs:351, 354` | proposed |
| FR-370 | risk | P2 | Removing the solver can remove a Linux that the person made, in one narrow case | `SetupExecutor.cs:456-472, 520-540` | proposed; fix written on `8w/setup-r1-resilience` |
| FR-371 | issue | P3 | `seed --out` writes a project to a relative or forward-slash path that `inspect` then refuses | run on this build | proposed |
| FR-372 | todo | P3 | About 120 source pointers in the architecture documents are stale; their check runs only on itself | `tools/check-architecture-docs.py`, `tools/check-docs.py:72` | proposed |
| FR-373 | todo | P3 | A planted fault has no time limit, steps that waited hours for the display ended without running, and finished fixes lay only in ignored folders | fr006, setup r1, CN r7 on 31 December | proposed |

### Wave 9, mesh strategy

Direction accepted on 1 January 2027. These rows come from the [proposal](../proposals/mesh-strategy-openfoam-su2.html) and not from the review. They start when the meshing work in flight has merged: section 5 of the [continuation plan](../coordination/continuation-2027-01-01.html).

| ID | Kind | Priority | What and why it matters | Done when | Status |
|---|---|---|---|---|---|
| FR-374 | todo | P1 | **Classify before meshing.** Each foil gets a class and the mesher proven for it. The run records both. Includes a class for a corner in the front view | Each of the 88 family wings has one class. The 57 good ones keep today's mesh, node for node | accepted, not started |
| FR-375 | todo | P1 | **A failed mesh shows a card**: what ran, the best next step, a foil edit, what is not proven. The person chooses. No silent switch | For each kind of failure in the family the card names at least one action. A planted bare error turns a check red | accepted, not started |
| FR-376 | todo | P1 | **The closing-tip mesher in the product**, edges rounded by 0.04 mm and said so | Both closing wings of the family mesh within 0.3 mm. No good wing is lost. Runs of two meshers refuse to be compared | accepted, needs a usable first solve |
| FR-377 | todo | P1 | **One mesh for both solvers.** SU2 takes the accepted mesh and no longer defaults to Gmsh. Takes in FR-246, FR-290 and FR-304 | The same mesh identity stands in the OpenFOAM and the SU2 record of one wing | accepted, not started |
| FR-378 | todo | P2 | **One trial of an unstructured mesher** on a blunt trailing edge, first snappyHexMesh, for foils that are not lofts | The unchanged mesh gate passes, or the failure is recorded and the next engine is named | accepted, not started |
| FR-379 | todo | P2 | **The campaign on Azure**: both solvers over the classes, with the three long solves of MS r6 | Each class has a judged run for each solver, or a named reason | accepted, **waits for a spending limit** |
| FR-380 | todo | P2 | **A third layout for cut tips.** Serves the eight recipe outlines that both meshers miss. Takes in R-53 | At least one recipe outline meshes within 0.3 mm in a trial with a stop rule | accepted, after the first solve |

## Phase 1. The brief reaches the wing

Do these as **one round** with one owner. They share `StudioWorkspaceView.Wing.cs`, which the ellipse branch also changes, so start after that branch has joined. FR-359 is independent and can start now.

**FR-356 · Council and Studio** · `/implement` from the accepted design r4. With a stored reply that holds a certified, tapered, rounded wing, Studio shows each stated limit as met or missed, previews the draft, and applies it as one Undo step. A wing at 20.0 % for "less than 20 %" shows as missed and cannot be applied. *Check:* one test from typed brief to drawn wing; also closes FR-320.

**FR-357 · Studio** · `/implement`. A reply that misses the area, the aspect ratio, the tip share or the rounding, one at a time, is refused or applied with that miss named in the receipt. Use the same comparison as FR-356.

**FR-358 · Studio** · `/implement`. A council pick that misses a stated hard limit is not applied, by button, command or on its own. The card names the limit and the built value.

**FR-360 · Studio** · `/implement`. For "span at most 900 mm, 900 cm2, aspect ratio above 8.5, tip under 20 %, rounded", the offered button gives a wing inside all of them, or the reply names each value that the button will not use.

**FR-359 · Studio and storage** · `/design-slice`, then `/implement`. After a finished council run with no wing, closing asks. Saving and opening again shows every answer and draft unchanged. Closing during a run says that sent requests may be billed.

## Phase 2. Say the same thing everywhere

**FR-365 · Analysis and Run** · `/implement`. Open a project whose brief states fresh water at 22 °C. The Run area, Analysis and the sweep form hold that water, equal to what `cfd-run emit` prints. Without a stated water they say "default".

**FR-361, FR-362, FR-363, FR-368 · Council and Notebook** · `/implement`. Each stated value is used or named as not used. "Tapered with rounded tips and a straight trailing edge" rounds both corners. "Cruise 14, top 22" is measured at 14 and 22 knots. A water that nobody stated is stored as a default.

**FR-369 · Geometry** · `/implement` after triage. See the [proposal](../proposals/gull-and-polyhedral-height.html). A true height statement certifies, a false one is refused with both numbers.

## Phase 3. The window stays free

**FR-364, FR-366 · Studio and Run** · `/implement`. Measure first. Six drafts and seven old runs each leave the window free within the product's 50 ms limit. Raise either to P1 if it is over one second.

## Phase 4. Tools and records

**FR-370** closes with the setup branch: a Linux made by hand under the same name survives. **FR-367:** an old program gives a red and no record. **FR-371:** what `seed` writes, `inspect` opens. **FR-372:** pointers name symbols and not lines, and a daily run reports the drift. **FR-373:** each planted run has a time limit that counts as "hung", a step that never ran is listed as open, and a track commits its work before it waits.

## Close these older rows

Read in the source and fixed: FR-200, FR-204, FR-210, FR-212, FR-222, FR-226, FR-319, FR-321, FR-322, FR-323, FR-332. The others that are done by their join text are in the continuation plan and need one look each.
| FR-9999 | done today | P1 | planted | x |

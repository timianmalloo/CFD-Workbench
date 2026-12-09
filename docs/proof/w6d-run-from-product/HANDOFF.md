---
id: proof-w6d-run-from-product-handoff
title: "W6 track R handoff: FR-038's CFD step (item 3) waits for the Assistant paths"
type: proof-pack
status: active
owner: "@w6-openfoam"
phase: W6 round 3 (Ruling 311 Q10)
tags: [w6, fr-038, guided-assistant, handoff]
links:
  - { to: proof-w6d-run-from-product, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2027-01-08"
summary: >-
  Track R finished items 1, 2, 4 and 5 (TRACK-READY ok). Item 3, FR-038's "Run a CFD check" step in the guided loop, is not
  started: src/CfdWorkbench.Desktop/Assistant/** belongs to track E5 until the owner sends "E5 joined" or "Assistant free".
  This note is where the next session starts.
---

# Track R handoff: item 3 (FR-038's CFD step)

**State.** Not started. No file under `src/CfdWorkbench.Desktop/Assistant/**` is changed on `feat/w6d-run-from-product`.
The owner had not sent "E5 joined" or "Assistant free" when items 1, 2, 4 and 5 were done.

**Start.** `git merge main` in the worktree after the message; then red first.

**What exists (read, not changed):**
- `AssistantComponent.cs` (about line 142 and 175): after an applied CAD edit it re-reads the committed wing (the FR-038
  re-analysis). The CFD step goes after it.
- `GuidedAssistantSidebar.axaml.cs` (about line 576): each applied iteration's re-analysis, newest last (the trend).
- `GuidedAssistantService.cs` (Analysis): the FR-038 loop steps; `AssistantEvalSuite.cs` (Core, about line 1103) titles
  the loop suite "CFD step excluded". The eval case for the CFD step goes there.
- Ruling 311 Q9: `tier: cfd` is refused with a typed code that names W6 "until round 3 lifts it". Item 3 lifts it.

**The intended shape (Inferred; check before building):**
- The sidebar offers "Run a CFD check" on the current candidate after re-analysis. It calls the same path as the Run
  area: `ICfdRunSubstrateFactory.Create()`, then `CfdCaseModels.Section(session, 0, op, water)`, then
  `CfdCasePipelineService.ExecuteAsync`. A refusal shows `RunCopy.Refusal(...)`; never a second substrate path.
- The result returns to the loop with `RunCopy.SectionCaseLabel(...)`, the converged label, and the reference line only
  when `CfdSectionReferences.Compare` returns one (C1/C2 gates). Never "the wing", never validated.
- Checks: a Desktop check with `StubSubstrateFactory` (in `RunFromProductTests.cs`), red first; an eval case in the FR-038
  suite; the "CFD step excluded" title changes.
- New copy takes the next free COPY id after main's highest (track R holds up to COPY-1033).

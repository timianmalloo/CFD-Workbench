---
id: investigation-rounded-tip-not-applied
title: "Investigation: a rounded tip asked for in the Notebook, or set in CAD, does not appear"
type: investigation
status: active
owner: "@timianmalloo"
phase: investigate
tags: [notebook, assistant, wingtip, planform, cad, properties, validator, dropped-field]
links:
  - { to: spec-rounded-wing-tips, rel: relates-to }
  - { to: design-rounded-wing-tips, rel: relates-to }
  - { to: spec-ai-guided-design-notebook, rel: relates-to }
  - { to: defect-classes, rel: relates-to }
review-by: "2026-12-30"
summary: >-
  Two operator reports. (1) Verified: the Notebook's candidate contract asks the model for LE/TE tip radii and the
  validator accepts them, but the candidate builder never passes them on, so the generated wing is byte-identical to
  one without radii. A sweep found the same shape (validated, then dropped) in four more proposal kinds. (2) Verified:
  the CAD Tip group shows each tip radius as a read-only number until a separate "tip tangent" choice is set to
  "Vertical (G1)"; the edit itself works through Core. The repair is the corner-point + radius redesign the operator
  approved on 2026-11-30, plus a field-consumption control.
---

# Investigation: rounded-tip-not-applied

- **Status:** Root causes verified · repair folded into the approved tip redesign (branch `feat/tip-corner-fillet`) · the sibling repairs (P3) wait for operator approval
- **Severity / tier:** T1. A requested shape is silently not built. No data loss.

## Symptom

1. In the AI-Guided Design Notebook the operator asked for a rounded tip with a radius. The candidate opened in CAD with square tip corners.
2. In CAD the operator tried to set the tip rounding and could not.

## Reproduction (executed 2026-11-30)

A scratch console program (session scratchpad `tiprepro/Program.cs`, referencing Core and Desktop) did this:
- It validated a candidate-intent-delta with and without `tipLeRadiusMm: 25, tipTeRadiusMm: 10`.
- It materialized each one with `NotebookRecords.MaterializeCandidateDsl`, then opened the result in an `AuthoringSession`.
- It built the CAD Properties model and tried the tip edits.

| Observation | Result |
|---|---|
| `DeltaHash` with and without radii | differs (`a99dc454…` vs `6b4147dd…`), so the radii are stored |
| DSL bytes, radii vs no radii | **identical** (also identical with `tipStyle: rounded` on both) |
| DSL contains a `vertical` tip tangent | no |
| Tip radius of the generated rails | LE 2092.96 mm, TE 758.34 mm, the same as without radii (the tip is effectively straight) |
| CAD Tip group rows (Foil selected) | `tip:le-radius` and `tip:te-radius` are kind **Fact** (read-only); `tip:le-tangent` is a Choice `free` |
| `SetTipRadius(leading, 25 mm)` before the tangent is set | refused `DSL-LOCK` ("Vertical tip tangent requires a nonzero handle length…") |
| `SetTipTangent(vertical)` then `SetTipRadius` | committed, and measured 25.00 / 10.00 mm |

## Root cause 1 (verified): the Notebook drops the tip radii

- `AssistantResponseContract.cs:636-637` asks the model for `tipLeRadiusMm` / `tipTeRadiusMm` (1 to 200 mm).
- `CandidateIntentValidator.cs:156-159` validates them and stores them on `CandidateIntentDelta` (`:30-31`), and they enter `DeltaHash` (`:56-57`).
- `NotebookRecords.MaterializeCandidateDsl` (`:285-296`) passes `tipStyle` and `tipCapRatio` to `RecipeSeeder.EmitFoilDsl`, but not the radii. `EmitFoilDsl` (`RecipeSeeder.cs:390-399`) has no parameter for them. No other file in `src/` reads them.
- **Necessary and sufficient.**
  - Removing the radii from the delta leaves the DSL bytes unchanged, so they have no effect.
  - The same seeded wing given the same radii through the session API (`SetTipTangent` + `SetTipRadius`) does produce the rounded tip, so the only missing link is the materializer.
  - `tipStyle: rounded` only adds the 3D thickness cap (`tip rounded 1`), which is invisible in plan view. That is why "rounded" appeared to do nothing in CAD.
- **Why it survived.**
  - The design deferred the wiring explicitly: spec A4 lists "wiring optional `tip_le_radius`… into `RecipeSeeder`" as a non-blocking follow-on.
  - The response contract was nevertheless extended to ask for the fields, so the model was invited to send values the app would discard.
  - The only Notebook test of the tip seam (`NotebookTests.cs:272-279`) checks `tipStyle`/`tipCapRatio` and never the radii.

## Root cause 2 (verified): the CAD radius is read-only until a separate mode is set

- `PropertiesView.TipRadiusRow` (`:823-830`) makes the radius an input only when the rail already has a vertical tip tangent. Otherwise it shows the measured end radius as a read-only Fact (for a straight-ish rail, thousands of mm).
- The enabling control is a separate "LE tip tangent: Free / Vertical (G1)" choice. Spec B1 specified exactly this, so it is a UX specification defect, not a code slip.
- **Necessary and sufficient.** With the tangent left at Free, the radius cannot be entered (Fact row; Core refuses with `DSL-LOCK`). With it set to Vertical, the same values commit.
- **Not ruled out (Inferred).** No Desktop test drives the Tip choice through the pane control. `RoundedTipDesktopTests` call `controller.ApplyTipTangentAsync` directly. The pane-to-controller dispatch (`PropertiesPane.axaml.cs:2029-2060`) is therefore untested. It may also have failed for the operator; the redesign replaces it and its tests must drive the pane.

## Competing causes ruled out

- The 4.2 Core tip math is not broken: radii 25 and 10 mm commit and measure exactly (repro).
- Geometry checking does not refuse the radii: both seeds stay Certified after the edits.

## Generalization

### Class A: ACCEPTED-FIELD-NEVER-CONSUMED

A field is requested from a producer and validated at a boundary, and no downstream consumer reads it.

The sweep covered every proposal kind in `AssistantResponseContract.cs` (sub-agent report, then spot-checked by hand).

| Sibling | Evidence | Status |
|---|---|---|
| candidate-intent-delta `tipLeRadiusMm`/`tipTeRadiusMm` | this investigation | **Verified** |
| geometry-edit: every operation after the first applied; `RemoveStation`, `AssignProfile`, `LockChange` never applied; `AddStation` always on `trailing` | `WorkbenchController.cs:1537-1577` (loop `break`s; no branches for the other kinds) | **Verified** |
| case-diff `changes[]` (the purpose of the kind) | `RunWorkspaceView.axaml.cs:116-126` creates an empty draft version; changes reach only a message | **Verified** |
| experiment optimize fields (`objectives`, `operatingPointIds`, `maxEvaluations`, `seed`, …) | `ExperimentSetupView.axaml.cs:69-98` reads none of them | **Verified** |
| experiment sweep `tier: "cfd"` accepted then ignored | `ExperimentSetupView.axaml.cs:92-95` | **Verified** |
| FoilReq `min_span`, `max_chord`, `min_tip_chord`, `root_tc`, `skill` | sub-agent report only | Inferred |
| run-failure `observations`/`hypotheses` (kind not requested by the app) | sub-agent report only | Inferred |

### Class B: PREREQ-MODE-HIDES-EDIT

The value the user wants to set is shown as a read-only readout until an unrelated-looking mode control is changed first.

- Swept the Properties rows for `Fact` rows that become `Input` under another row's value. The Tip radius rows are the only instance found.
- Locked rows in Analysis mode are intended (they carry a reason).

## Repair plan

| Phase | Scope (code + tests) | Failure mode removed | Validation | Depends on |
|---|---|---|---|---|
| P1 | Tip redesign (corner point + G2 corner radius, `docs/specs/rounded-wing-tips.md` revision 2). The Notebook's `tipLeRadiusMm`/`tipTeRadiusMm` map to the new corner radii in `MaterializeCandidateDsl`. The CAD radius is directly editable (0 = sharp) with no prerequisite mode. | Root causes 1 and 2 | red-first: materialized DSL with radii ≠ without; Desktop test types a radius through the pane on a fresh wing and the outline changes | operator approval (given 2026-11-30) |
| P2 | Control for class A on `CandidateIntentDelta`: a perturbation test that changes each non-provenance field and requires the materialized DSL bytes to change, or the field to be on an explicit display-only list with a reason | Re-occurrence on the Notebook path | the test fails on today's code (radii) | P1 |
| P3 | The verified siblings (geometry-edit multi-op and unsupported ops, case-diff changes, optimize fields, `tier: cfd`), each as its own repair, refusing at validation where the app cannot apply a field rather than accepting it | Silent no-ops on four more AI paths | per-kind red-first tests | **operator approval needed** |
| P4 | Contract-wide inventory test: every field in `AssistantResponseContract` must be classified in a consumption table (consumer, or display-only with a reason); an unclassified field fails | New fields added without a consumer | the test fails until the P3 fields are classified | P3 |

## Residual risk and what would change the diagnosis

- If the operator's CAD attempt failed at the pane level (a choice that did not commit), that is a second, unverified cause. It would show in a pane-driven test of today's code. That test is not written, because P1 replaces the controls.
- The Inferred siblings need a check before their repair.

## Gate record

Diagnosis by the investigating session. Adversarial review of the fix is part of the P1 design review (computational-geometry, marine-CAD UX and hydrodynamics personas) and the Test Architect red-first floor.

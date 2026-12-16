---
id: design-fr082-thinner-cell
title: "FR-082: a thinner first cell above the Ruling 342 limit (design, pass rule, mesh survey plan)"
type: design
status: in-review
owner: "@w2m1-fr082"
phase: design
tags: [openfoam, 3d-wing, y-plus, mesh-gate, water-temperature, structured-mesh]
links:
  - { to: proof-fr082-warm-water, rel: refines }
  - { to: proof-fr077-speed-range, rel: depends-on }
  - { to: proof-fr084-angles, rel: relates-to }
review-by: "2027-03-15"
summary: >-
  A third first-cell height for the 3D wing, used only above the speed over viscosity of Ruling 342's limit (1.29909e7 per metre),
  so every checked case keeps its mesh and its mesh hash (Ruling 347 item 9). The height is 1.10 or 1.15 um, chosen by a 4-mesh probe.
  Written before any run: the predictions, the pass rule (four runs), the mesh-hash checks, and the mesh survey. Read by the CFD lens
  on 2026-12-16 (go with conditions 1 to 6, written in below).
---

# FR-082: a thinner first cell above the Ruling 342 limit

**Result first.** Add a third first-cell height, used only where speed over viscosity is above Ruling 342's limit. Below the
limit nothing moves, so no checked run is voided except def899b6, which failed. A 4-mesh probe chooses the height: 1.10 or 1.15 um.
Four runs at 25 knots in 25 C water then test it on two wings and two angles. The limit itself is the Owner's: this design brings
evidence and does not edit it. The CFD lens read draft 1 on 2026-12-16 and gave a go with six conditions. They are written in
below, marked "(lens 1)" to "(lens 6)".

## 1. The first-cell rule

The rule keys on speed over viscosity, X = U / nu (per metre), never on knots. Water enters only through nu. The lens confirmed
that at equal X, fresh and salt water give the same y+.

| X, per metre | First-cell centre | Cases on it today |
|---|---|---|
| up to 1.103e7 | 1.4 um (standard, unchanged) | 6 to 25 kn at 15 C salt (FR-077); FR-084's two points; FR-086's three levels (7 m/s, r = 1, 1.15, 1.3225) |
| above 1.103e7, up to 1.29909e7 | 1.25 um (thin, unchanged) | 30 kn at 15 C salt: 8c31ebd5, 5da10f9f, f1014ab6; the Ruling 343 run (30 kn, 6 deg) |
| above 1.29909e7 | h3, thinner (1.10 or 1.15 um, by the probe) | none passes today. def899b6 failed here (section 6). Every product surface refuses this range (Ruling 342). |

- **Where the switch sits.** The new switch is the thin cell's own checked point: 30 kn over the 15 C salt viscosity, times 1.001.
  It is a Core constant that carries this derivation, and a check ties it to the water table's value. It is not tied to
  `RunSetupRefusals.SpeedOverViscosityLimit`. If the Owner moves the limit, the switch stays where it is, so no checked case moves
  a second time.
- **What gates a mesher change.** Any change in the mesher is gated on the requested first-cell height, never on h1 after
  refinement. FR-086's refined levels have an h1 below h3, and they are not touched.
- **The revision and the hash.** `StructuredWingMesh.Revision` stays 4. The mesh hash already carries `firstLayerHeightMeters`,
  so an h3 case gets its own hash. No node of an existing setting moves, and the node pins in section 5 prove it. (lens 3) A or B
  (section 2) is chosen before any recorded h3 run, and the chosen h3 mesh's nodes are pinned then. After that, any change that
  moves an h3 node bumps `Revision`.
- **The refusal.** `RunSetupRefusals` is not edited. Until the Owner moves the limit, h3 is reached only through
  `cfd-run run --beyond-checked-limit`, which labels such runs.
- **What the designer sees.** The note above 6 deg (COPY-1203) keys on "thinner than standard", so it covers h3 with no change. No
  new UI copy is planned.
- **The Cd step.** A Cd curve across X = 1.29909e7 crosses a change of mesh, as it does at 1.103e7. At 15 C salt the switch lies
  past 30 kn, so no 6 to 30 kn curve at 15 C crosses it. In warm water, one speed curve can cross both switches. The Cd step at
  1.29909e7 is not measured (lens 6).

## 2. What resists a thinner cell

These lengths already scale with the requested cell (FR-077): the wing station spacing (850 h1), the chordwise maximum spacing
and the far beyond-tip step (both times h / 1.4 um; the far step also times R x 16 / M, which is below 1 wherever a thin cell
raised M, the CFD lens's reading of B), and the core cell count (`CoreCellsFor`).

These do not scale:
- the cap's first beyond-tip step (h1), measured against `CoarsenAbove` (960 steps);
- the 20 um tip station spacing;
- the trailing-edge and nose spacings.

The layer stack does not shrink. Its count comes from the 2 mm handover (`StructuredWingMesh.cs:285`): 40 to 42 layers, with a
last layer of 1.7 to 2.0 mm (lens). The lens named two things that bind first on the tapered wing. Skewness rose from 3.68 to
3.89 (limit 4) and non-orthogonality from 64.8 to 66.7 degrees (limit 70) between 1.4 and 1.25 um. The cap's seam ratio passes
960: 1148 at 1.15 um and 1200 at 1.10 um. `CoreCellsFor` compensates, at a cost in cells.

- **A.** Only `FirstLayerHeightFor` changes. The probe tries A first.
- **B.** If A fails: the lengths that the probe shows binding follow the requested cell below 1.25 um, behind the same gate. B
  returns to the lens with the probe's numbers before any code. (lens 4) If B is taken, a check pins the derived settings exactly
  at 1.4 and 1.25 um for every pinned wing, and that check is seen red first. Inferred, and corrected by the lens: only the
  settings made by multiplications, divisions, minimums and maximums compare exactly on x64 and ARM64; those from `Math.Pow` or
  `Math.Log` (the core count M, the layer count j1) need a stated tolerance (see "Option B as coded"). The node-sum tolerance (about 4.4e-4 m) is too coarse to see
  a local move.
- **Not proposed: the grid-study refinement path.** `Refined(r)` applied to the thin mesh would need about 8.3 M cells at
  r = 1.136 (Inferred). It would put a study setting into product cases and cost about 45 % more solve time.

**Cost, Inferred.** Cells grew as h^-1.45 between 1.4 and 1.25 um (4.83 M to 5.69 M). By that rate, 1.15 um gives about 6.4 M
cells and about 2.4 h on 16 ranks; 1.10 um gives about 6.9 M cells and about 2.6 h. 8c31ebd5 took 2 h 6 min on 5.69 M cells.

## 3. Predicted y+ (Inferred)

The p95 law is anchored on def899b6:

    p95(X, h, 3 deg) = 1.005 x (h / 1.25 um) x (X / 1.37239e7)^0.93

The lens checked it. The law gives 0.955 and 0.935 for FR-077's step from 1.4 to 1.25 um, against 0.954 and 0.934 measured, and
the exponent recomputes to 0.932.

- **6 degrees.** Multiply by 1.047. This factor was measured on the standard cell only (FR-084b, at 25 kn); the Ruling 343 run
  measures it on the thin cell.
- **y+ max.** Max does not follow the law. Its exponent was 1.07 between one pair of runs and 0.79 between another. Read every
  max figure below as about +/- 5 %.

| Point | X | 1.25 um (today) | 1.15 um | 1.10 um |
|---|---|---|---|---|
| Ruling 342 limit, 3 deg | 1.29909e7 | 0.954 measured (at 1.2978e7) | 0.879 | 0.841 |
| 25 kn, 25 C salt, 3 deg (def899b6) | 1.37239e7 | 1.005 measured | 0.925 | 0.884 |
| same, 6 deg | 1.37239e7 | 1.052 | 0.968 | 0.926 |
| 25 kn, 25 C fresh, 3 deg | 1.44076e7 | 1.052 | 0.967 | 0.925 |
| same, 6 deg | 1.44076e7 | 1.101 | 1.013 (fails) | 0.969 |
| p95 reaches 1, 3 deg | | 1.366e7 | 1.493e7 | 1.566e7 |
| y+ max, example, 25 kn 25 C fresh, 3 deg | 1.44076e7 | 1.97 | 1.81 | 1.73 |

On the tapered wing (`tapered.foil`), p95 ran 2 % below the example and max 4 % above it (1.889 against 1.819, at 30 kn on the
thin cell). The tapered wing at 6 deg is the binding y+ max: 1.84 to 2.02 predicted at the target, at 1.10 um (lens 1).

## 4. Pass rule (written before the runs)

**Every run** goes through `cfd-run run --beyond-checked-limit` with its own `--runs` folder (no space in the path) and `--water`
set. Each uses mesh revision 4, emitter revision 3, 2000 iterations and the default bands. The lens confirmed that 2000 iterations
is enough: the earlier runs stopped between 901 and 987 iterations, with no trend in X.

**A run passes** when the mesh gate passes, including y+ (p95 at most 1, max at most 2), AND the run is labelled Converged. No run
is repeated with a relaxed gate, wider bands or a higher iteration limit.

**Target, if the probe admits 1.10 um:** 25 kn in fresh water at 25 C, X = 1.44076e7. Salt water at 25 C lies below this point.

| Run | Wing | Angle | Why |
|---|---|---|---|
| R1 | example | 3 deg | the row's done-when: a 25-knot run at 25 C passes |
| R2 | tapered.foil | 3 deg | the second wing, as FR-077 had |
| R3 | example | 6 deg | the angle, so the limit carries no angle term up to 6 deg |
| R4 | tapered.foil | 6 deg | the binding y+ max (lens 1) |

- **All four pass.** The evidence for the Owner is a limit of 1.44076e7 x 1.001 = 1.44220e7 per metre. 25 kn would then run up to
  about 27.4 C in salt water and 25.0 C in fresh; 30 kn up to about 19.3 C in salt (Inferred from the table; the exact figures
  are taken from the table at the time).
- **R1 and R2 pass, R3 or R4 fails.** The evidence is that limit at 3 deg only, with the measured angle factor, for the Owner to
  decide.
- **R1 or R2 fails.** The limit's evidence stays as it is today, and the failure is reported with its numbers.

**Fallback target, if only 1.15 um passes the probe:** the row's own point, 25 kn in salt water at 25 C (X = 1.37239e7), with the
same four runs. If all four pass, the evidence is 1.37376e7 per metre: 25 kn up to about 25.0 C salt and 23.0 C fresh.

**The angle threshold (lens 5), fixed before the Ruling 343 run reads.** Let f be the Ruling 343 run's p95 divided by 0.954 (run
8c31ebd5's p95: the same mesh and the same X, at 3 deg).
- If f times the predicted 3 deg p95 at the chosen target is above 0.98, the target drops to the fallback point. At 1.10 um and
  25 kn fresh this happens when f > 0.98 / 0.925 = 1.059.
- If f times the predicted p95 at the fallback point is also above 0.98, R3 and R4 are not run, and the limit goes to the Owner
  at 3 deg only. At 1.10 um this happens when f > 1.109; at 1.15 um, when f > 1.059.
- If the Ruling 343 run fails its own gate, no rule is derived from it without a ruling (Ruling 343 item 2), and the angle runs
  wait.

**Recommended by the lens, not planned.** A 30 kn, 3 deg, 15 C run on h3, paired with 8c31ebd5, would test linear-in-h at equal
X and measure the Cd step. It needs a flag that forces the first-cell height. The only place for that flag is `cfd-run`, a
product surface, and the lens allows the run only if the flag stays out of product surfaces. So it is not planned. A decision
request goes to the Owner.

## 5. Mesh-hash invariance (Ruling 347 item 9): checks before any live run, red first

- **The checked cases' hashes** (`MeshHash_CheckedWingCases_FirstCellAndHashUnchanged`, Analysis harness). Each case is built as
  `cfd-run run` built it (`CfdCaseModels.WingRun`, at the proof scripts' own speeds), and its first-cell height and mesh hash are
  pinned. The cases are FR-077's seven, FR-084's two, the Ruling 343 case, FR-086's three levels, and 18 kn at 15 C. Five hashes
  come from the saved case files of runs 8378bf14, 8c31ebd5, 5da10f9f, afe30d36 and e272b6f4 (under each proof script's out
  folder). The others are the code's hash at main e833e753, labelled as such. Seen red with a temporary edit that bumps the
  revision or moves the new switch down to 1.103e7.
- **The meshes' nodes** (Core harness). The node pin (revision, points, faces, cells, coordinate sums) covered the example on the
  standard and thin cells. It now covers every mesh the harness builds:
  - the example, refined 1.15 and 1.3225 (FR-086's levels);
  - the swept wing;
  - the long root (the tapered geometry), on both cells;
  - the thin section.

  Each pin is taken on main before any mesher change. Seen red with a temporary ungated variant of the change.
- **The first-cell rule check** gains the third height: 6, 8, 25, 26 and 30 kn at 15 C are unchanged, and 25 kn at 25 C salt
  takes h3.

## 6. Runs this change voids, and how the results are labelled (lens 6)

- **def899b6** (25 kn, 3 deg, 25 C salt, thin cell, failed its gate) is the one recorded case whose mesh changes. Its settings
  now give the h3 mesh. Its record stays as the measurement of the thin cell at that point and is not rerun under that name.
- **A rerun of any R-run** is allowed only after an infrastructure failure (not a gate or convergence result). It uses the same
  settings, and both records are kept.
- **The proof note gives Converged in three parts:** the residual criterion, the gate passed, and "grid uncertainty not
  quantified, single mesh". It also says the Cd step at 1.29909e7 is unmeasured.

## 7. Mesh survey (Ruling 349 b): mesh only, in-process, its own window

**The check.** `StructuredWingMesh_Survey_OptIn`, in the Core harness, prints a SKIP line unless `CFDW_MESH_SURVEY` names the
first cells. It builds 32 random flat-tip wings from seed 82:
- root 100 to 200 mm;
- tip 50 to 120 mm, and not above the root;
- sweep 0 to 80 mm, dihedral -25 to 0 mm;
- t/c 9 to 15 %.

A wing is kept only when the product's geometry check certifies it. Each wing is built at 1.4 and 1.25 um and at h3, and every
limit it fails is recorded: the in-process OpenFOAM measures, the two tilt tripwires, and the gate's layer probe by region.

**The baselines.** assume: the survey of 2026-12-14 (28 and 23 of 32) used these in-process measures. Its seed and its sweep and
dihedral ranges are not recorded, so these 32 wings are new. If my counts for the standard and thin cells land near 28 and 23,
that supports the assumption. If they do not, the counts are reported as this survey's own and compared only within it.

**Cost.** 96 builds. The probe measures the time per build. If the window is short, the survey builds h3 and the thin cell only
(64 builds).

**What a designer sees when a wing fails it** (Inferred from FR-083 and `MeshGateEvaluator`). The run stops at the mesh step,
within minutes and before the solve. Its state is Failed, with the gate's own line, for example "Max non-orthogonality 71.2 deg
exceeds 70 deg." or "Region 'tip' has faces with fewer than 10 layers." It gets no Converged label and no result. Until the limit
moves, the same wing in the same water is refused at setup instead (Ruling 342).

**What the survey does not show:** y+ on the other wings. It checks the mesh only (lens).

## 8. Probe: 4 meshes in a coordinator window, from a Release build made beforehand, never taking SOLVER-BUSY

The probe builds A at 1.15 and 1.10 um, on the example and on the tapered geometry (Wing 200/100/60/0/0.12). (lens 2) For each
mesh it records:
- aspect ratio, skewness, non-orthogonality, minimum weight, face tets and non-positive volumes;
- the two tilt tripwires;
- the layer probe by region, and the layer expansion (p95, and the ratio at the 2 mm handover);
- the counts of cells, core cells, layers and stations;
- the written first-cell height: the median, at the tip edge, and at the corner;
- the build time and the measure time.

h3 is the thinner height at which both wings pass every limit. If neither height passes, B is drafted from the failures and goes
back to the lens.

### Probe result (2026-12-16, 09:12 to 09:15 PST, under the solver lease, Release build of 21b65e32)

**Result: option A fails on both wings at both heights.** h3 is not chosen yet: option B goes to the lens first. The rule keeps
1.10 um as a placeholder, marked `assume:`. A run above the limit, reached only with `--beyond-checked-limit`, stops at the mesh
gate until B lands.

Each mesh took 2.3 to 2.7 s to build and 6.3 to 6.9 s to measure, in-process.

| Wing, cell | Cells | Result | Failed limits | Near limits |
|---|---|---|---|---|
| example, 1.15 um | 6 333 480 | fail | aspect 1026.3; tip faces with 10+ layers 0.9998 of 9271 (min 0) | non-orthogonality 69.00, weight 0.0518, skewness 3.79 |
| example, 1.10 um | 6 814 359 | fail | aspect 1062.6; non-orthogonality 70.11; weight 0.0494; tip faces with 10+ layers 0.9998 of 9757 (min 0) | skewness 3.87 |
| tapered, 1.15 um | 6 714 137 | fail | skewness 4.04 | non-orthogonality 68.30 |
| tapered, 1.10 um | 7 275 762 | fail | skewness 4.14 | non-orthogonality 69.50 |

- **Layers.** Every other region keeps 10 or more layers on every face (leading edge at least 18, trailing edge at least 16).
  The layer expansion p95 is 1.192 and the growth at the 2 mm handover is 1.180.
- **Where the example fails.** The tip faces under ten layers are on the example only. Inferred, not located: they fit the
  lens's cap-seam reading (the seam ratio passes `CoarsenAbove`), but no measure placed them.
- **Cell counts.** The written first layer (median) is 2.30 and 2.20 um, as asked. The core lines hold 21 and 22 cells on the
  example, 17 and 18 on the tapered wing. The example has 254 and 264 wing stations.
- **The node-pin capture** ran in the same window. All 8 meshes the Core harness builds now carry a pin, and all 8 checks pass
  (66 s).

### Where the worst cells are (diagnostic slot, 2026-12-16, 09:17 to 09:18 PST)

The same 4 meshes were built again under the solver lease (37 s), and `OpenFoamQuality.Where` recorded where each worst value
sits. Positions are measured from the tip's leading edge: x in mm along the chord, y in mm past the tip plane, z in mm. "C"
marks a C-grid column (tau, j); "core" marks the core inside the outline beyond the tip.

| Wing, cell | Worst aspect | Worst non-orthogonality | Worst skewness | Lowest weight |
|---|---|---|---|---|
| example, 1.15 um | 1026.3: core, x 110, y +1584 (far beyond the tip, by the trailing edge) | 69.0: C tau 156, j 0, x 2.3, y +0.001 (first cap step, at the LE corner) | 3.79: core, x -24, y +490 (the nose pole) | 0.0518: C tau 51, j 0, x 120, y +0.33 (trailing edge, cap steps) |
| example, 1.10 um | 1062.6: core, x 110, y +1647 | 70.11: C tau 159, j 0, x 2.3, y +0.001 | 3.87: core, x -24, y +2504 | 0.0494: C tau 51, j 0, x 120, y +0.32 |
| tapered, 1.15 um | 925: C tau 200, j 0, y -443 (on the wing) | 68.3: core, x -6, y +121 (near the nose pole) | 4.04: core, x -20, y +490 (the nose pole) | 0.0544: C tau 54, j 0, x 100, y +0.33 (trailing edge) |
| tapered, 1.10 um | 924: C tau 37, j 37, x 113, y +0.001 | 69.5: core, x -7, y +133 | 4.14: core, x -20, y +468 | 0.0520: C tau 54, j 0, x 100, y +0.32 |

What binds, by place:
1. **The far core behind the trailing edge** binds the example's aspect. The step there is the far beyond-tip step against the
   core's cell thickness.
2. **The core's nose pole**, 0.1 to 2.5 m past the tip, binds the tapered wing's skewness and non-orthogonality.
3. **The first cap step at the LE corner** binds the example's non-orthogonality at 1.10 um.
4. **The cap steps at the trailing edge** bind the lowest weight.

The tip faces under ten layers are not located by this measure. The lens's cap-seam reading stands for them, labelled Inferred.

B is drafted against these four places and goes to the lens before any code.

### Option B, draft for the CFD lens (not coded)

*The draft as the lens read it at 5ae46763. "Option B as coded" below supersedes it where they differ.*

**Result first.** Two changes, each gated on a requested cell under 1.25 um. Inferred: no existing mesh moves. The node pins and
the derived-settings pin are to show it; they have not run on B yet. Every effect on the limits below is Inferred until a probe
measures it.

**B1. Beyond the tip, keep the thin cell's station series.** The first step past the cap and the station sets that follow are
built from the thin cell's first layer (2.5 um at R = 1, divided by R), not from h1. This targets places 3 and 4 and the tip-layer
loss: the cap steps, the LE-corner and TE cells at the cap, and the cap seam ratio against `CoarsenAbove`, which (Inferred, not measured) then returns to
the thin mesh's value, under 960.
- The wing's own wall cells and the core lines keep h1. The core lines must meet the C-grid's first wall cell at the tip edge.
- **Cost on y+.** The cap's first cell stays at the thin cell's height, about 2.5 um, against 2.2 um at h3 (14 % taller). The cap
  is about 1 % of the wing's area, so p95 should not move (Inferred: the area share is an estimate and no run measured it). The cap's y+ does. At 1.25 um in def899b6 the rest of the cap read 1.663
  and the corner region 1.884. At the target X these grow to about 1.74 and 1.97 at 3 deg (Inferred; max is +/- 5 %).
- **The corner max is on the cap.** This was measured offline from the saved y+ samples, read only (`y-plus.py`'s faces and
  corner test, split by whether a face lies in the tip plane):

  | Run | Corner faces | Corner max, on the cap | Corner max, on the wing |
  |---|---|---|---|
  | def899b6 (25 kn, 25 C, thin) | 291 | 1.884 (154 faces) | 1.500 (137 faces) |
  | 8c31ebd5 (30 kn, 15 C, thin) | 291 | 1.819 | 1.439 |
  | e272b6f4 (25 kn, 6 deg, standard) | 262 | 1.717 | 1.465 |

  The five highest faces in each run are all cap faces at the corner. So B1 as drafted would leave the binding y+ max at about
  1.97 (3 deg) and about 2.02 (6 deg) at the target (Inferred), which fails.
- **B1 therefore also thins the cap's corner cells from h3.** The corner cap cell follows h3 / 1.25 um. That is the station
  compression at the corner (`CornerThinning` applied to the nodes past the tip). The rest of the cap keeps the thin series. This
  pulls against place 3 (non-orthogonality at the first cap step at the LE corner). The probe measures both, and the lens decides
  if they conflict.

**B2. A shorter far step past the tip.** For place 1 (the far core behind the TE), the far beyond-tip step is multiplied by
another h / 1.25 um below 1.25 um. That is 0.88 at 1.10 um, so the aspect ratio goes from about 1063 to about 935 if it scales
with the step (Inferred). Cost: a few more far stations.
- Place 2 (the core's nose pole, the tapered wing's skewness 4.04 to 4.14) is far past the tip, where the steps are at or near
  the far maximum. B2's shorter step should lower it (Inferred: a smaller step moves the pole fan less between stations).
- If the probe shows otherwise, the fallback for place 2 is to hold the core cell count M at its 1.25 um value past the cap. The
  pole's skewness rose with M (17 and 18 against the thin mesh's count). This trades against the layer coverage that
  `CoreCellsFor` protects, so it would come back to the lens.

### The CFD lens on B (2026-12-16): pass with conditions

The lens read the draft at 5ae46763. Its findings, as the coordinator relayed them:
1. **B does not reach place 4**, the weight at the trailing-edge cap steps. The cell at +0.32 mm sits in the 1.18 growth zone
   past the 14 fine cap layers, which end near 49 um. The limit is 0.05 (`MeshGateEvaluator.cs`). A candidate cause is the switch
   between the wall height and `stepHeight` at the trailing edge (`StructuredWingMesh.cs`, the `stepHeight` and `hFirst` lines). It
   is not located.
2. **The amended corner cap cell is option A's corner cell** (0.6 x 2 h3), reached by a steeper compression. Expect 70.1 degrees
   or more at 1.10 um, and about 1 degree of margin at 1.15 um.
3. **B2's premise is contradicted.** The far step already shrinks by h / 1.4 um and by 16 / M, yet the aspect rose, so the
   dimension that thins is something else. The nose-pole skewness sits at `MorphSpanMeters` (0.5 m) and tracks M, so B2 is unlikely
   to fix it. (This draft's section 2 omitted the 16 / M factor, and the mesher's comment called it 1 unrefined; both are corrected.)
4. **The fallback (M from the thin cell) is sounder under B1** than drafted.
5. **The 1.25 um pin cannot go red** under a B that is continuous at 1.25 um.

### Option B as coded (not built or run; supersedes the draft above)

**Decision rule, fixed before the probe (lens condition 1).** h3 = 1.10 um only if the probe reads the first cap step at the
LE corner at or under 70.0 degrees **and** both wings pass every limit at 1.10 um. Otherwise h3 = 1.15 um, and the pass rule takes
its fallback target (salt water at 25 C).

**The weight (condition 2).** No cause is located, so no weight fix is in B. The reversible choice taken: if the weight fails at
1.10 um, the rule above already gives h3 = 1.15 um. Option A's weight passed there (0.0518 example, 0.0544 tapered). Under B that
is Inferred until the probe reads it.

**What changes, only below 1.25 um** (`StructuredWingMesh.DerivedFor`, used by `Build`):
- **The beyond-tip quantum** hB = max(h1, 2 x 1.25 um / R). Every beyond-tip use of h1 switches to it together (condition 5):
  `BeyondStations` (the first step past the cap and its series), the coarsening level `Log2(need / hB)`, and the nested station sets
  `hB x 2^L` (the sets count in the levels' quantum, so the two must agree). The core's first cell and the C-grid's first cell
  beyond the tip stay h1: they meet at the outline, and the lens kept the core's.
- **The cap's corner rule, exact.** The compression of the stations past the tip at the LE corner is the fraction
  0.6 x (h1 / hB) of the beyond-tip step, in place of 0.6. The corner's first cap cell is therefore 0.6 x h1 = 0.6 x 2 h3 / R
  absolute: option A's corner cell, as the lens read. The wing-side corner thinning (`CornerThinning`) does not change.
- **B2, kept for the probe:** the far beyond-tip step is also multiplied by min(1, h / 1.25 um). The lens doubts it reaches place
  1 or place 2. The probe's edge sets are to show which dimension thins.
- **The second arm, thin M:** `Options.CoreCellsFromBeyondQuantum` takes the core count from hB, not h1. It is a probe switch,
  marked `simplify:` in the code, and is deleted when the probe picks an arm.

**Identity at 1.25 um and above.** There hB = h1 (the maximum returns h1 itself), the corner fraction is 0.6 x (h1 / h1) = 0.6
exactly, and the far factor is 1. These are claimed, not yet run.

**Pins (condition 4).** `StructuredWingMesh_DerivedSettings_Pinned_IdentityAt125AndAbove`:
- h1, hB, the corner fraction and the far factor at 1.4, 1.25, 1.24 (just below), 1.15 and 1.10 um, at R = 1 and 1.15. They are
  compared exactly: they come only from products, quotients, minimums and maximums. The reference values are IEEE doubles from the
  same operations.
- At 1.25 um and above it also checks identity against the formulas the mesher used before B.
- j1 before its ceiling (from `Math.Log`) is compared within 1e-12 relative, and its ceiling exactly. M (from a `Math.Pow` loop)
  needs a tip section, so it is held by the node pins (the point and cell counts move with M) at 1.4 and 1.25 um, not pinned on
  its own.
- Red first is "red at 1.4 um; identity at 1.25 um": with B ungated (no maximum, no minimum), the 1.4 um rows must fail.

**The probe (condition 3).** `probe-b.sh` in this folder runs it in one window, mesh only:
1. The red step.
2. The green pins: the derived settings and the 8 node-pinned meshes.
3. Two arms on the example and tapered wings: B at 1.25, 1.15 and 1.10 um, and B with thin M at 1.15 and 1.10 um. (At 1.25 um
   thin M is the same mesh.)

Each worst cell's line now carries its edge set: the cell's extent in x (chordwise), y (the station step) and z (thickness, for a
cap or core cell). The 1.25 um rows give the baseline the lens asked for.

**After the probe.**
- h3 follows the decision rule.
- The arm not taken is deleted.
- h3's two meshes are node-pinned (lens condition 3), and any later move of them bumps `Revision`.
- The 96-mesh survey and the live runs R1-R4 follow, each in its own window.

The y+ split above is reproduced by `corner-y-plus.py` in this folder (read only, on saved run folders).

### Option B probe result (2026-12-16, 09:39 to 09:42 PST, lease held and released, 172 s, mesh only)

`probe-b.sh` exited 0.
- **Red first.** With B ungated, the derived-settings pin failed at 1.4 um. The file was restored and touched, and both builds were
  `--no-incremental`.
- **Pins.** `CFD_TEST_ONLY=StructuredWingMesh` gave 13 PASS, 0 FAIL: the derived-settings pin and all 8 node-pinned meshes,
  unchanged at 1.4 and 1.25 um.

Edge sets are each worst cell's extents: x chordwise, y the station step, z thickness. "Pole" is the core's nose pole past the tip;
"corner" is the first cap step at the LE corner, a C-grid cell (tau 151 to 159, j 0).

| Wing, cell, arm | Gate | Limits failed | Worst cells (where: x, y, z extents) |
|---|---|---|---|
| example, 1.25 um (thin mesh) | PASS | - | non-orthogonality: corner (582 um, 2.02 um, 318 um); skewness: pole +451 mm (11.1 mm, 63.0 mm, 7.0 mm); aspect: far core +901 mm (4.9 mm, 113 mm, 192 um) |
| example, 1.15, B | PASS | - | corner (589 um, 1.97 um, 320 um); pole +519 mm (9.1 mm, 72.4 mm, 6.0 mm); aspect: far core +1717 mm (4.9 mm, 86.3 mm, 150 um) |
| example, 1.10, B | FAIL | non-orthogonality 70.15, weight 0.0498 | corner (591 um, 1.94 um, 320 um); weight: TE cap step +0.31 mm (174 um, 47.8 um, 30 um) |
| example, 1.15, thin M | PASS | - | corner (589 um, 1.97 um, 320 um); aspect moves to the wing's C grid at the tip |
| example, 1.10, thin M | FAIL | non-orthogonality 70.03 | corner (591 um, 1.94 um, 320 um) |
| tapered, 1.25 um (thin mesh) | PASS | - | skewness: pole +451 mm (11.4 mm, 63.0 mm, 6.9 mm) |
| tapered, 1.15, B | FAIL | skewness 4.04 | pole +519 mm (10.0 mm, 72.4 mm, 6.3 mm) |
| tapered, 1.10, B | FAIL | skewness 4.13 | pole +519 mm (9.4 mm, 72.4 mm, 5.7 mm) |
| tapered, 1.15, thin M | FAIL | skewness 4.04 | pole +451 mm (11.5 mm, 63.0 mm, 6.7 mm) |
| tapered, 1.10, thin M | FAIL | skewness 4.13 | pole +597 mm (10.8 mm, 83.3 mm, 6.6 mm) |

What it shows (measured unless marked):
- **Places 1, 3 and 4 move as intended on the example at 1.15 um.**
  - The far-core aspect no longer binds.
  - The tip layers hold 16 or more everywhere.
  - The weight passes (the example's lowest weight is 0.05 or more at 1.15 um).
- **The corner (place 3) binds at 1.10 um in both arms.** The cell's x and z hold (589 to 591 um and 320 um) while its station step
  falls with the cell (2.02 to 1.94 um), and non-orthogonality crosses 70.0.
- **The pole (place 2) binds the tapered wing at 1.15 and 1.10 um in both arms.** The step at the pole station is longer under B
  (72.4 mm, against 63.0 mm on the thin mesh). In the thin-M arm at 1.15 um it is 63.0 mm with M = 16, and the skewness is still 4.04.
  So the skewness does not follow M or the step alone (Inferred from two points).
- **The weight (place 4)** fails only at 1.10 um in arm B (0.0498). Its station step is 47.8 um against 56.4 um at 1.15 um.

**The decision rule applied.** At 1.10 um the corner reads 70.15 and 70.03 degrees, over 70.0, so h3 = 1.15 um and the pass rule
takes its fallback target. `ThinnerFirstLayerHeightMeters` is now 1.15e-6. Its `assume:` marker stays open: the tapered wing still
fails at 1.15 um (pole skewness 4.04), so a run on that wing stops at the mesh gate. No h3 mesh is pinned (not in this window's
scope), and no arm is deleted until the lens reads this table.

### The CFD lens's second read (2026-12-16): pass with conditions

h3 = 1.15 um and the fallback target are correct.

**The lens's finding.** The pole skewness is driven by the chordwise node count:
- `MaxSpacingChords` x thin feeds `ChordFractions`.
- More nodes shrink the teardrop's even arc spacing (the bisection after the fixed 16-degree LE arc).
- The pole angle then moves toward the nose, the graded seam gap beside the pole (`SeamGrading` 1.3) closes, and the pole fan
  narrows.

The elimination is Verified from this probe's logs. The tapered wing at 1.25 um against 1.15 um with thin M has the same M (16), the
same 63.0 mm step, the same station and the same pole cell, yet skewness 3.894 against 4.044. The mechanism is Inferred. The mesher's
own note bounds the fix: a 12-degree LE arc gave skewness 4.3, and 20 degrees gave non-orthogonality 69.9. Holding the chordwise
spacing itself is ruled out, because the tip-edge aspect is near 1000.

**Conditions.**
1. Code the pole fix gated below 1.25 um.
2. Keep thin M, and delete the B-arm switch.
3. The next probe shows:
   - the new value pinned, red at 1.4 um and identity at 1.25 um, with the 13 pins green;
   - the fan arc, the pole angle, the lines into the pole and the first seam gap, at 1.25 and 1.15 um;
   - both wings at 1.15 um with skewness at or under 4.0 **and** near-pole non-orthogonality at or under 70. The tapered core near
     the pole reads 67.76 to 68.24 today, so about 2 degrees of margin.
4. Pin both h3 meshes only after both wings pass at 1.15 um. No R-run before that: Ruling 349 1(a) needs two wings, and the pole fix
   moves the example's h3 nodes too.
5. Update the `assume:` on `ThinnerFirstLayerHeightMeters` with the measured mechanism once it is confirmed.
6. If the pole fix fails both limits, the tapered wing goes to the Owner as a named exception with its numbers. The limit does not
   move on one wing.

### The pole fix as coded (not built or run)

- **The rule.** Below 1.25 um, `Build` also lays out the chord fractions the thin cell uses (the same wing, the thin cell's
  `MaxSpacingChords`). The pole fan's arc on that layout, at the 16-degree LE arc, is the target. `PoleFanLeArc` then solves the LE
  arc on the requested layout so its fan arc (half-perimeter less the pole's arc position) meets the target. It uses bisection; the fan
  grows with the LE arc. At 1.25 um and above `PoleFanLeArc` returns 16 degrees exactly, and the thin layout is never built, so
  nothing there moves.
- **One approximation, Inferred.** The thin layout's pole index uses the requested layout's pole reach. That reach is the half-thickness
  near 2 % chord, clamped to 0.024 to 0.03, and its node can differ by one place between the two layouts.
- **Shared code.** `ArcPositions` (the teardrop's node positions, moved out of `Build` unchanged) and `PoleIndex` (moved out of
  `TipSeams` unchanged) serve both layouts.
- **Thin M is now the rule.** The core count is always `CoreCellsFor(tip, hB)`. The B-arm switch, its `simplify:` marker and the
  survey's arm variable are deleted.
- **The pin.** `StructuredWingMesh_DerivedSettings_PoleFanArc_Pinned_IdentityAt125AndAbove` uses synthetic inputs (r 72 mm,
  half-perimeter 0.25 m, 90 pairs with the pole at 86, against the thin layout's 80 and 76).
  - At 1.4 and 1.25 um the LE arc is exactly 16 degrees.
  - At 1.15 um it widens to 1.0508 times 16 degrees, and the fan arc meets the thin layout's within 1e-9 relative. These values come
    from logarithm-free IEEE arithmetic, but `Math.Pow` may differ in its last bits across platforms, hence the tolerance.
  - Red first: `probe-b.sh` deletes the gate's early return, so the 1.4 um row must fail, beside the derived-settings pin's own fault.
- **The survey line** now carries the pole fan: arc, pole angle, lines into the pole, first seam gap and LE arc.
- **Not done:** the optional diagnostic arm with the old chordwise spacing. It would need a product-code switch again, and the
  elimination above already holds.

**Next probe:** `bash docs/proof/fr082-warm-water/probe-b.sh`, in one window, mesh only, about 3 minutes (two builds, 13 pin checks, 4
meshes).

### Pole-fan probe result (2026-12-16, 09:51:47 to 09:54:55 PST, lease held and released, mesh only)

`probe-b.sh` exited 0 after 115 s.
- **Red first.** 2 of 2 derived-settings pins failed with the three gates removed.
- **Pins.** 14 PASS, 0 FAIL.

| Wing, cell | Gate | Skewness | Worst non-orthogonality (where) | Fan arc | Pole angle | Lines into pole | First seam gap | LE arc |
|---|---|---|---|---|---|---|---|---|
| example, 1.25 um | PASS | 3.651 | 66.34 (LE-corner cap step) | 41.917 mm | 146.623 deg | 9 | 0.0837 mm | 16.0 deg |
| example, 1.15 um | PASS | 3.656 | 68.95 (LE-corner cap step) | 41.917 mm | 146.623 deg | 9 | 0.0772 mm | 17.03 deg |
| tapered, 1.25 um | PASS | 3.894 | 66.68 (core near the pole, +128 mm) | 33.243 mm | 148.236 deg | 9 | 0.0571 mm | 16.0 deg |
| tapered, 1.15 um | PASS | 3.904 | 67.63 (core near the pole, +128 mm) | 33.243 mm | 148.236 deg | 9 | 0.0524 mm | 17.00 deg |

**Reading the table.**
- The fan arc and the pole angle at 1.15 um equal the 1.25 um values. The LE arc widened by 6 %, and the tapered skewness returned to
  3.904 (4.044 without the fix). The lens's mechanism is confirmed on this wing.
- The first seam gap still closes by 8 %, so the arc held, not the gap.
- **A readout fix.** The survey printed the LE arc as 1.151 / 1.225 / 0.959 / 1.019: an arc length (m) divided by radians per degree.
  The table gives degrees from the ratio to the 16-degree rows. The readout now divides by r.

**The h3 node pins.** Both wings passed at 1.15 um, so the two meshes were pinned in the same window, as allowed:
- `example thinner`: 6,277,509 cells.
- `long root thinner`: 6,745,794 cells.

The capture run was red ("no node pin yet") and printed the values. With the pins in, the node pins passed, but both checks then
failed one assertion: the cap's first cell, 2.510 and 2.507 um, against 1.05 x h1 (2.415 um). That bound predates option B, under
which the cap keeps the thin cell's series by design. The bound now uses the beyond-tip quantum (1.05 x 2.5 um).

That change was made after the window and is **not yet run**, so the two h3 checks are not green until that run. Inferred to pass from the measured first cells:
- tip edge 1.614 and 1.611 um against 1.725;
- inboard 2.292 and 2.267 against 2.185;
- LE corner on the wing 1.039 and 1.033 against 1.196;
- LE corner on the cap 1.503 and 1.553 against 1.656.

**Seen green (2026-12-16, 10:12:34 to 10:14:07 PST, lease held and released):** a Release `--no-incremental` rebuild, then `CFD_TEST_ONLY=StructuredWingMesh` gave 16 PASS, 0 FAIL, 4 SKIP. Both h3 checks pass (the skips are three environment-gated checks and the opt-in survey). **Next:** the 96-mesh
survey and R1-R4.

### The 96-mesh survey (2026-12-16, 10:15:11 to 10:26:41 PST, lease held and released, mesh only)

The run: `CFDW_MESH_SURVEY=1.4,1.25,1.15 CFDW_MESH_SURVEY_SEED=82 CFD_TEST_ONLY=StructuredWingMesh_Survey CfdWorkbench.Core.Tests.exe
--harness`, on the build of 0689d6e2. It took 690 s, and all 96 meshes finished. All 32 wings were certified (none rejected).

| Cell | Wings that pass every limit |
|---|---|
| 1.4 um (standard) | 20 of 32 |
| 1.25 um (thin) | 17 of 32 |
| 1.15 um (h3) | 16 of 32 |

**Against the thin cell, h3 loses one wing and gains none.** The 15 wings that fail at 1.25 um also fail at 1.15 um. One more fails
at 1.15 um only:
- **w04** (root 124, tip 73, sweep 67, dihedral -2.6, t/c 0.094): non-orthogonality 70.56, in the core near the nose pole, 73 mm
  past the tip.

**Failures in all three cells** (12 wings; the mesher's limits before FR-082, not h3's):
- The outer-tilt tripwire near the tip (36 to 52 degrees): w07, w11, w12, w13, w14, w21, w22, w25, w26, w29. Several of these also
  exceed 70 degrees of non-orthogonality in the core near the pole (55 to 73 mm past the tip) at 1.25 and 1.15 um.
- Non-orthogonality at the LE-corner cap step (C grid, j 0): w23 and w27. They read 71.6 and 71.4 at 1.4 um, and 74.4 and 74.9 at
  1.15 um, with weights 0.046 at 1.15 um.

**Failures at 1.25 and 1.15 um, not at 1.4 um** (the thin cell's, unchanged by h3):
- w05: aspect 1115.5 at 1.25 um; at 1.15 um, weight 0.0480 at the TE cap step and the corner tripwire (30.6 degrees).
- w10: non-orthogonality 71.1 and 72.6, in the core near the pole, 63 mm past the tip.
- w16: aspect 1029.7 at 1.25 um; weight 0.0486 at the TE cap step at 1.15 um.

**The baseline assumption fails.** The 2026-12-14 survey counted 28 and 23 of 32. These wings count 20 and 17. These wings are new
(seed 82, sweep to 80 mm, dihedral to -25 mm), so the counts are this survey's own and compared only within it. The `assume:` stays
falsified.

**What it means for FR-082 (Inferred).** The thinner cell is as meshable as the thin cell, less one wing in 32 (w04, at the pole).
The ceiling on random wings is the mesher's own tip geometry (tilt and pole non-orthogonality on strongly swept or dihedral tips), not
the first cell. The pass rule's two wings both pass. The 1.4 um failures are FR-083's territory, not this track's.

## Not claimed

- No grid study for the new cell. The proof note says so.
- No angle above 6 deg.
- No wings beyond the two that are solved and the mesh survey.
- No edit of the limit.

Residual risks named by the lens:
- Transition, at a chord Reynolds number of about 1.7e6, under a fully turbulent model.
- The survey checks the mesh, not y+, on other wings.

---
id: proposal-mesh-strategy-openfoam-su2
title: "Proposal: meshing strategies for OpenFOAM and SU2"
type: doc
status: accepted
owner: "@timianmalloo"
phase: "proposal, direction accepted 2027-01-01; not yet a specification"
tags: [proposal, openfoam, su2, meshing, structured-mesh, resilience]
links:
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: proof-wing-family, rel: depends-on }
  - { to: proposal-solver-resilience-and-council, rel: relates-to }
  - { to: coordination-continuation-2027-01-01, rel: relates-to }
  - { to: forensic-review-rev5-backlog, rel: relates-to }
review-by: "2027-03-31"
summary: >-
  Exploratory proposal, updated with review answers. Closing tips are in scope. A mesh may
  round an edge by 0.04 mm. Classify each foil, apply the strategy with a passing prior,
  and on a gate failure open a guided recommendation from the application and the models.
  One unstructured coupon qualifies the import route. Azure burst and the run scenarios
  are today's work. The next 10 days are simulations and optimizations on SU2 and OpenFOAM
  in Azure, until both are supported and robust in the application.
---

# Proposal: meshing strategies for OpenFOAM and SU2

> **Direction accepted by the user on 1 January 2027.** The order of work is wave 9 of the [continuation plan](../coordination/continuation-2027-01-01.html):
> the meshing work in flight is finished and merged first, and Azure spending follows the limit that the user has set. Where this page says "today", the plan decides.
> It is not a specification yet. Written by a Grok Build session.
> Read at main `2d4550d20` (joint 11, 2027-01-01) unless a row names another branch.
> **Verified** means this session opened the file or the git history and saw the line.
> **Inferred** is a reading of those measurements, not a new measurement.
> Written in worktree `D:\Projects\CFD-Workbench-grok-mesh-strategy` on branch `grok/mesh-strategy-proposal`, so it does not touch the Claude session still writing on main.

- **Status:** Proposed, revised after review on 2027-01-01
- **Audience:** the person deciding the next meshing round, and the owner of the next coordinated run
- **Question:** which strategies must be in hand so an imported or designed foil can be meshed, and what the product does when the chosen strategy fails the gate

## Decisions from this review

| # | Decision |
|---|---|
| 1 | Closing tips are in scope. Imports can carry them, and designs can ask for them. |
| 2 | A mesh may round an edge by 0.04 mm. The radius stays in the run record. |
| 3 | A winglet that passes the numeric gate with cells leaning past the warning (a 45° winglet leaned 47–63°) stays unsolved until one such wing has been solved and has not stalled. |
| 4 | SU2 and OpenFOAM both run the foil classes on Azure burst, so the laptop stays free. |
| 5 | Azure burst and the run scenarios are done today. The next 10 days are for running simulations and optimizations on SU2 and OpenFOAM in Azure, until both are fully supported and robust in the application. The owner of the next coordinated run starts that campaign today. |
| 6 | A gate failure opens a guided recommendation. The application and the models name the best next action. A bare error is a defect. |

## 1. What was in flight when Claude stopped

Two Claude Code sessions were on this repo today.

| Session | What it was | Where it stopped |
|---|---|---|
| `64f72fad` (the account that hit the weekly limit) | Coordinator for the eight-waves tracks, including MS r3 through MS r6 and the SU2 mesh track | Last recoverable assistant line: weekly limit, resets 6 Jan 2027, 05:00 America/Los_Angeles. The last mesh note from you in that session was that the closing-tip picture looks right. |
| `bccb018a` (the session that picked the work up) | Continuation plan, clean build, forensic review, pack update, gull-wing grammar | Still running on main. It has untracked `docs/proposals/gull-and-polyhedral-height.md` and `.html`. This proposal does not edit those files. |

The mesh tracks themselves, as git has them:

| Track | On main? | State |
|---|---|---|
| MS r3, FR-200 | Yes, joint 11 (`d792d798b`) | A run records how far the meshed wall is from the drawing. A tip squared off by more than 3 mm is solved only after you ask. |
| MS r5 wing family | Yes, joint 10 (`af09a92a4`) | 88 drawable wings, mesh only. The table below. |
| MS r4 closing-tip mesher | No. Branch `8w/ms-r4-closing-tip` at `e69839a80` | A second structured topology. Meshes and `checkMesh` are done. The first solve is scripted and has not been started. |
| MS r5 surface branch | Stale relative to joint 11 | The surface-distance measure landed with FR-200. The family table on main still measures distance in plan. |
| MS r6 cancellation | No. Branch `8w/ms-r6-cancellation` at `57a62687f` | A rule for whether grid error cancels between two wings. Written before any solve. Three solves of a second wing are left, about 13 hours. |
| SU2 r1–r3 | No. Branch `8w/su2-r1-section-mesh` at `4722c080e` | A section mesh has run 10 iterations. A full product wing mesh converts to SU2 elements. No 3D SU2 solve has started. |

You had already asked that session, once the round-tip mesher was underway, what else would make meshing resilient as new outlines appear, and what a mesh strategy can do for solve cost. Those two questions are what this proposal answers. The broader backlog view that request also asked for is the other session's job.

## 2. What the product meshes with today

**OpenFOAM, 3D wing.** The route of record is `StructuredWingMesh`: the 2D C-grid, extended along the span, with a flat tip cap, a wake cut from the sharp trailing edge, hanging-node coarsening away from the wing, and a first-cell centre chosen for y+ (1.40, 1.25, 1.15 or 1.00 µm). Mesh revision on main is 5. The CLI default for OpenFOAM is `structured`.

ADR-0014 Amendment 1 (Ruling 381) keeps that route and records why the others left: cfMesh and Gmsh failed gate R1–R5 at the sharp trailing edge and the tip, in three configurations each; snappyHexMesh produced no full layers at the trailing edge or the tip. They remain selectable (`--mesher gmsh|cfmesh|snappy`). They are not the wing route.

**SU2.** The CLI default is still Gmsh (`CfdRunVerb.cs`: SU2 defaults to `gmsh`, OpenFOAM to `structured`). `Su2CaseEmitter` writes an SU2 v8.5.0 config and refuses free-surface, cavitation, and the Spalding wall law. The SU2 branch does not use that Gmsh default for the wing. It converts the product's own polyMesh.

**The gate both have to pass** (`MeshGateEvaluator`, evaluator version 5): non-orthogonality at most 70 degrees, plus the skewness, determinant, layer, area and bounding-box checks of R1–R5. A small-determinant count is reported and does not fail the mesh.

### 2.1 How far the current mesher actually reaches

From `docs/proof/wing-family/README.md` on main. Meshes only, no solve, revision 5, ARM64, 2026-12-31. "Within 0.3 mm" is the number that matches the honesty rule: the mesh is the drawing.

| | Wings | Pass the gate at 1.40 µm | Pass and stay within 0.3 mm | Pass the gate at 1.15 µm | Pass and stay within 0.3 mm |
|---|---:|---:|---:|---:|---:|
| All 88 | 88 | 70 | **57** | 54 | **44** |
| Recipe outlines | 8 | 3 | **0** | 0 | **0** |
| Random survey | 32 | 28 | 28 | 20 | 20 |
| Closing tips (sheared ellipse, plain and gull 5%) | 2 | 0 | 0 | 0 | 0 |

What that table says, in classes:

| Class | What the mesher does |
|---|---|
| Plain open tip, tip chord about 44–120 mm, section about 9–15% thick, moderate sweep, twist and crest | Meshes as drawn. Span, sweep, twist and a crest of 8% move the worst angle by about 0.1 degree. This is the robust class. |
| Outline slope near the tip steeper than 0.55, including rounded corners, recipe outlines and a closing tip | Squared off by 0.7 to 8.7 mm. Ten of those 18 still pass the gate. A slope of 0.54 and 0.55, 0.01 apart, sit 0.02 mm and 5.3 mm off the drawing. The gate passes both. |
| Rounded cap | The cap is left out (1.1, 4.3 and 8.6 mm). The gate passes. |
| Five recipe outlines, and the sheared ellipse | 70.7 to 71.7 degrees, limit 70, in the core beside the nose pole or at the leading-edge corner of the tip. At 1.15 µm all eight recipe outlines fail. |
| Thin (7%) or thick (18%) sections | Trailing-edge layer or face-weight failure. |
| Winglet of 70 degrees | 78 degrees, aspect 1300, thousands of faces OpenFOAM cannot split. A 45 degree winglet passes the limits with cells leaning 47 to 63 degrees. A run at 58 degrees once stalled. |

**Passing the gate is not the same as meshing the drawing.** FR-200, now on main, is what stops a squared tip above 3 mm from being solved without a question. It does not make the mesh follow the drawing.

**Solved evidence is narrower than the family.** The structured route has real solves (FR-057, FR-077, FR-086). FR-086 is one wing, one angle, three grids. The family of 88 has no solve and no y+.

### 2.2 The second topology, measured and not solved

Branch `8w/ms-r4-closing-tip`. It treats the wing as a disc: a rim band, wall layers, and outer blocks, with no pole and no collapsed cell. The price is a named rule: edges rounded by 0.04 mm in the mesh (trailing edge and the tip face), recorded on the run, never written back into the foil. Step 6 numbers, from `docs/proof/closing-tip-mesh/volume.md`:

| Wing | Cells at 1.40 µm | Largest angle (limit 65 in that spike) | Off the drawing |
|---|---:|---:|---:|
| Sheared ellipse, the drawn closing tip | 6.69 M | 52.8 | 0.039 mm |
| Same outline, gull 5% | 6.69 M | 61.1 | 0.042 mm |
| Same outline, gull 3% | 6.69 M | 57.2 | 0.040 mm |

`checkMesh` on OpenFOAM v2512 agrees on angle, aspect and weight. The same writer can emit the product's polyMesh and an SU2 file of type-12 hexahedra. On gull 5% the SU2 read-back found 6,549,476 hexahedra, no hanging side, volume agreeing to about 1e-14. SU2 itself has not opened that file.

The same spike fails the wings the current mesher is good at, and the wings the current mesher refuses for the pole:

| Wing | Current mesher | Closing-tip mesher |
|---|---|---|
| Ordinary cut tips (four tried, including ones just under slope 0.55) | Keeps the outline, or squares a rounded corner | Folded wall quads, thousands of inverted cells |
| Bell, Tapered, Elliptical (the pole failures, 70.7–71.2 degrees) | Refused | Thousands of inverted cells at the front corner of the tip |

No wing in the twelve probes was a control that both meshers mesh faithfully. A solve of the drawn closing tip is prepared (`first-solve/start.sh`, `judge.py`) and has not run. Time, memory and whether the residuals fall are unknown. The judge already treats y+ over 2 away from a named edge, or p95 over 1, as worthless.

### 2.3 SU2, as a consumer of a mesh

| Stage | Evidence | What it does not show |
|---|---|---|
| Section | Product root C-grid, 75,716 nodes. Five checks pass, including 10 iterations, after one rank is given Open MPI `osc pt2pt`. | Forces, y+, agreement with OpenFOAM. |
| 3D conversion | Tapered product mesh: **6,202,868** positive elements (5,780,439 hexes, plus tets, pyramids and prisms), 0 new nodes, 0 hanging sides, volume error about 3e-14. 444 s, peak about 0.9 GB. | SU2 has not started on it. |
| 3D start protocol | `docs/proof/su2-wing-run/README.md` on that branch: settings, a stop rule, a record per run. | Nothing solved. |
| Closing-tip file | Written and read back, section 2.2. | SU2 has not opened it. |

Two codes on one mesh share that mesh's grid error. Agreement would test the setup and the harvest. It would not validate the mesh. That limit is already written in the forensic review.

## 3. Is the current strategy robust enough?

**For the class it was built for, yes.** A plain open tip of ordinary thickness is meshed as drawn, the gate passes, and that is the only 3D route with a grid study and a y+ record. Span, sweep, twist and a modest crest do not move it. Hanging-node coarsening is what keeps the far field from putting 0.3 m cells on micrometre steps. FR-200 is the right resilience feature for the failure you can already see: it refuses to pretend a squared tip is the drawing.

**For the wings the product is now drawing, no.** Zero of eight recipe outlines stay within 0.3 mm. Both of your closing tips are refused. The failure is a cliff at slope 0.55, not a gradual loss of quality, so small outline changes flip the mesh from faithful to 5 mm off while the gate stays green. Thinner first cells, which the y+ rule asks for above the checked range, make the family worse (57 of 88 down to 44 of 88), so "refine and retry" is not a resilience strategy.

**The two structured layouts are complements.** The closing-tip topology passes the wings the C-grid squares, and it fails the wings the C-grid keeps. A silent switch from one to the other would hide which shape was solved. The review answer is a guided card: the application and the models recommend the next action, and the person chooses.

**OpenFOAM and SU2 share the mesh the person accepted.** They need that mesh written twice. The product's SU2 default still points at Gmsh, which is the route the wing amendment retired. The variety of those runs goes to Azure.

## 4. Alternatives

### A. Stay on one C-grid and keep disclosing the squared tip

What main does now. Honest, and solved for plain open tips. Closing tips, recipe outlines, caps and steep winglets stay outside it.

### B. Two structured topologies, chosen by the outline

Today's C-grid for the plain-open class. The closing-tip blocks for outlines that turn into the tip, which imports and new designs will both carry. The 0.04 mm edge round is an allowed mesh rule, named in the record.

### C. An unstructured engine (snappyHexMesh, cfMesh, or Gmsh prisms)

Already selectable, and already failed at the sharp trailing edge and the tip. A blunt trailing edge of real thickness is the coupon that could make one of them a strategy with a passing prior. Three engines enabled together add three copies of that failure.

### D. A surface route for a foil that is not a loft

A fillet, tubercles, a scan, a mast. Both block layouts start from placed sections, so a non-loft import has no structured strategy to fit. D is that strategy. Its engine is whichever single member of C first passes the coupon.

### E. Fit, then a guided next action

Classify the foil, apply the strategy with a passing prior for that class, and mesh it. When the gate fails, the application and the models open a short recommendation: what failed, which one alternate is worth trying, which foil edit would move it into a class that passes, and what is still unqualified. The person chooses. This is the resilience. B, and D once it has a coupon, are the strategies E can recommend.

## 5. Recommendation

**Build E on top of B. Qualify D with one coupon from C. Put the solve variety on Azure.**

Coverage comes from a strategy that has passed for that kind of foil, plus a guided way forward when it does not. Turning every mesher on as a silent fallback would spend the gate on meshes we have already seen fail, and it would hide which shape was solved.

### What the product does when a foil arrives

1. **Classify before meshing.** Loft or not. Tip class (plain-open, closing, rounded cap). Section thickness. Winglet angle. Anything a section loft cannot hold (fillet, tubercles, a second body). The record stores the class and the strategy.

2. **Apply the strategy that has a passing prior.**

| Class | Strategy | Prior |
|---|---|---|
| Plain open tip, about 9–15% thick, modest sweep and crest | Today's C-grid | 57 of 88 within 0.3 mm at 1.40 µm, and the solved cases |
| Closing tip, including a gull that closes | Closing-tip blocks, edges rounded by 0.04 mm in the mesh | Step 6: gate-clean, 0.04 mm off the drawing. Solve still to be run |
| 45° winglet whose cells lean past the warning | Hold | Numeric pass with 47–63° lean. One watched solve, and a stall check, before it becomes solvable |
| Cut tip with a ~2 mm corner, 7% or 18% section, 70° winglet | No passing prior yet | Both structured layouts fail these. The card recommends a foil edit or the coupon, and does not launch a third mesher |
| Not a loft | Surface route (D) | Usable after one unstructured coupon passes R1–R5. Until then the card says the route is the right fit and is not qualified |

3. **On a gate failure, recommend the next action.** The card carries four parts, and nothing else:

| Part | What it shows |
|---|---|
| What ran | Strategy name, the check that failed, the distance to the drawing, the class the classifier chose |
| Best next action | One pre-registered alternate that has a passing prior for a nearby class, when one exists. A squared closing tip recommends the closing-tip blocks. Inverted cells on a cut tip recommend the C-grid. |
| Foil edit | The smallest change that moves this foil into a class with a prior: ease the tip slope under 0.55, bring thickness into 9–15%, or reduce a 70° winglet. The 0.04 mm round is offered as an allowed mesh rule, not as a geometry edit. |
| Still unqualified | For a non-loft, or for a class both layouts fail: the coupon or the third block layout is the action, with the statement that solving now would use a mesh that has not passed |

The models (the assistant, and the council when the foil is in a design loop) rank those actions and say why, on that same card. They stay inside the list. A shape change above 3 mm still asks, as FR-200 already does. The person chooses. The run record stores the choice. A bare error string, with no action on it, is the behaviour this replaces.

4. **One mesh for both solvers.** The strategy that the person accepts is the polyMesh OpenFOAM solves and the mesh SU2 receives, converted as `su2-wing-mesh` already converts (original point ids, positive volumes, no new nodes). The SU2 CLI default moves off Gmsh for a 3D wing.

### Order of work

1. **Today: Azure burst, and the run scenarios on it.** Branch `8w/az-r1-burst` is the track Ruling 439 left ready for a first live run. Today that burst path accepts an OpenFOAM case and an SU2 case, and the scenarios for the 10-day campaign are launched. Mesh classification and `checkMesh` stay local. Volume solves, refinements, and optimizer loops go to burst. The owner of the next coordinated run starts this today.

2. **The next 10 days: simulations and optimizations on both solvers.** The campaign's aim is full support and robustness in the application: the same foil classes, the same accepted meshes, OpenFOAM and SU2, including the closing-tip solve, the SU2 variety, the unstructured coupon, and MS r6. Each failed or weak run comes back as a guided card and a change in the strategy, the setup, or the foil, then runs again on burst. The closing-tip solve is first among those cases. It is already prepared: 7 m/s, 3 degrees, salt water at 15 °C, 1.40 µm, the product's bands, at most 4000 iterations, `judge.py` in `docs/proof/closing-tip-mesh/first-solve/` on `8w/ms-r4-closing-tip`. Decision 1 says this shape is in scope. Decision 2 says the 0.04 mm round is allowed. If the judge calls the solve worthless, the card for a closing tip says so and recommends staying on the C-grid with FR-200's question, until the layout is repaired.

3. **Specify the classifier and the failure card against the family table.** The 57 faithful wings go to today's mesher. The closing pair goes to the closing-tip blocks. Re-measure the family, including the twelve held-back wings, with `table.py judge`. Move the family distance from plan-only to the FR-200 surface measure before that comparison, so a gull is judged on the surface and not only in plan.

4. **SU2 variety, same meshes, on burst, inside the 10 days.** Cover the classes, in this order: the tapered wing (conversion already passed, 6,202,868 positive elements), the plain example, the closing tip after its OpenFOAM solve, a gull, one winglet held for the stall check, and one foil each strategy fails, kept as a negative. Compare forces only after both solvers meet their own stop. Agreement checks the setup and the harvest. It shares the mesh's grid error.

5. **One unstructured coupon, then D.** One wing, one engine, a trailing edge of real thickness, R1–R5 unchanged. snappyHexMesh is the first engine, because its recorded failure was layer collapse at a sharp edge and a blunt edge is the change that speaks to that failure. A pass makes that engine the surface route for a non-loft import, and the failure card can recommend it. A fail recommends the next engine on the card. cfMesh and Gmsh stay recorded failures until their own coupon.

6. **A third block layout for the corner both structured meshes fail.** The front of a cut tip with about a 2 mm radius, and the nose pole just outboard of it. Loosening the pole already made three refused outlines pass and lost one that had passed, so the layout is local. It starts after the closing-tip solve, and the failure card names it as the mitigation for that class.

7. **MS r6 inside the same 10-day campaign.** About 13 hours, three solves of a second wing, on burst. The example's three grids from FR-086 are reused. Coarse and medium alone cannot bring the difference bar under 4%. It uses the mesher the router will actually apply to those two wings.

### What this does for solve cost

| Lever | Effect | Where it runs |
|---|---|---|
| C-grid for the 57 | Meshes already solved stay the cheap path. Closing-tip meshes are 6.7–8.0 M cells against about 4.8 M for the example. | Azure for new solves |
| Fit before any volume solve | A foil launches one mesh, plus one alternate only after the person accepts the card | Local, seconds to minutes |
| One mesh per angle, wall numbering unchanged | Two angles compare cell by cell. About 2 degrees off the wake's angle, the wake leaves the refined band. | Keep |
| Vortex corridor | The spike measured 12–14 M extra cells for 0.5 mm steps over 120 mm, and made no claim about the tip vortex | Out of this round |
| Shared mesh for SU2 | One geometry. Tapered conversion was 444 s and about 0.9 GB once. | Convert locally, solve on Azure |
| Grid-error cancellation | May tighten the drag difference you can trust between two wings | Azure, step 7 |

## 6. Trade-offs

| Choice | What you take on |
|---|---|
| Closing tips in the product | A second block layout, its own pins, and the family table run on both. The twelve probes found no wing both meshers keep faithfully. |
| 0.04 mm edge round | An allowed, recorded difference. The 0.03 / 0.04 mm pair remains the sensitivity after the first solve. |
| Guided card on failure | Every gate failure needs a real mitigation in the list. An empty list is the case the card must still explain, with the coupon or the foil edit as the action. |
| Models on that card | They rank the prepared actions. A recommendation of a mesher with no passing prior is a defect in the card, the same way a bare error is. |
| Burst today, then 10 days of runs | Today is the path and the scenarios. The 10 days are the simulations and optimizations that make both solvers robust, and they depend on burst actually taking a case today. |
| One unstructured coupon | Imports that are not lofts stay on the card as "right route, not qualified" until that coupon passes. |

## 7. Settled, and what `/specify` still decides

Settled in this review: decisions 1–6 above. `/specify` inherits them.

| Still open | Needed for | Recommendation |
|---|---|---|
| Which foil edit the card offers first when several would work | The failure card | The edit that changes one quantity into a class with a prior, and leaves the planform the person asked for as intact as that allows. |
| Whether the third block layout is in the same specify as the classifier | Step 6 | A separate specify, after the closing-tip solve. The card can name it before it exists. |

## 8. Handoff

`/specify` the classifier, the failure card, and the closing-tip strategy. A second specify covers the unstructured coupon and the surface route. Azure burst and the first run scenarios are today's work, beside that specify. The following 10 days are the OpenFOAM and SU2 simulations and optimizations on burst.

The specify run should take, as already measured and not to be re-argued:

- the family table at 1.40 and 1.15 µm
- the closing-tip step 6 table, and the result that cut tips and pole-failure wings fail that layout
- ADR-0014 Amendment 1 on the unstructured attempts already recorded
- FR-200: a shape change above 3 mm is a question
- decisions 1–6 of this review

It should leave open, because they are not measured:

- forces, y+, or time for the closing-tip solve
- any 3D SU2 residual
- any claim that grid error cancels
- any claim that a blunt trailing edge makes snappyHexMesh pass R1–R5

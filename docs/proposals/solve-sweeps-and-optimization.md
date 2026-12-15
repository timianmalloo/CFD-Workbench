---
id: proposal-solve-sweeps-and-optimization
title: "Proposal: sweeps and optimization runs from Studio's /solve"
type: doc
status: proposed
owner: "@timianmalloo"
phase: proposal — /create-proposal (exploratory, not an accepted specification)
tags: [proposal, studio, solve, sweep, optimization, openfoam, wing, simreq]
links:
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
  - { to: architecture-cfd-studio, rel: depends-on }
  - { to: design-local-sweeps, rel: depends-on }
  - { to: design-local-optimization, rel: depends-on }
  - { to: proof-fr077-speed-range, rel: depends-on }
review-by: "2027-06-14"
summary: >-
  What Studio's /solve needs before it can configure a set of 3D wing runs: a sweep over speed, angle or a wing dimension, or an
  optimization. Recommends three steps: a queue that runs a 3D sweep overnight; then an optimization that searches with the fast
  lattice method and solves only the starting wing and the two leading candidates in 3D; then, if wanted, OpenFOAM's own adjoint
  optimizer. Names four faults in today's fast optimizer to repair first. Nothing here is built.
---

# Proposal: sweeps and optimization runs from Studio's /solve

> **Exploratory, not an accepted specification.** It compares ways to do this and recommends one. Nothing here is built or binding until it goes through `/specify`.

## In short

Today `/solve` sets up one to three operating points of **one wing** and solves them one after another. A sweep or an optimization is a **study**: many runs under one question, which can take a night or a week. `/solve` needs six things to configure one:

1. **What varies**: speeds, angles, or named dimensions of the wing, each with limits.
2. **What stays fixed**: the load to carry, the water, the depth, the dimensions you want kept.
3. **What better means** (optimization only): the goal, at two or more speeds, and the limits it may not cross.
4. **Which method does the searching** and which runs are solved in 3D.
5. **A time budget**, shown before you confirm, with a rule for what happens when a run fails.
6. **A queue** that survives a stop, a closed window or a restart.

**Recommendation: build it in three steps, each useful alone.**

| Step | You can type | Time for a usual study |
|---|---|---|
| 1. 3D sweep | `/solve sweep --speeds 10..30/5 --hold 90kg` | 5 runs, about 8.5 hours: one night |
| 2. Optimization, searched fast and checked in 3D | `/solve optimize --hold 90kg --points 10,16,25 --vary area,twist` | about 20 minutes of search, then 9 runs, about 15 hours; up to 18 runs with angle corrections |
| 3. Optimization with 3D gradients | the same command with `--method adjoint` | days; only after steps 1 and 2 have shown the need |

**Faults in today's fast optimizer come first** (see [What has to be repaired first](#what-has-to-be-repaired-first)). The most serious, ranking wings on part of their drag, was repaired on 2026-12-14 (FR-088): such a point is now refused. That leaves the fast optimizer unable to rank wings where the section data has no drag, so its range is the next gap.

## Who this is for

A foil designer working alone on one computer, who wants to know how a wing does across its speed range, or which of a few changes helps, without watching each run.

## What we know

Measured on this computer unless marked.

### One 3D run

| | |
|---|---|
| Time for one point, 16 cores | 1 h 36 min to 1 h 55 min (four runs, 8 to 25 knots) |
| Runs at once | 1. Two would share the same cores. |
| Disk for one run | 3.8 GB |
| Speeds | 6 to 30 knots. The runs that prove 6 and 30 were still solving when this was written. |
| Angles | **3° only** (FR-084) |
| Wings whose mesh passes | 28 of 32 random wings up to 25 knots, 23 of 32 above |
| Left out | cavitation, the water surface, the mast |

### The fast method beside the 3D result

The lattice method takes about 2 seconds for a point. Same wing, 3°, salt water at 15 °C:

| Wing and speed | Lift coefficient, lattice | 3D | Drag coefficient, lattice | 3D |
|---|---|---|---|---|
| Example, 8 knots | 0.1915 | 0.1895 | 0.0093 to 0.0103 | 0.0143 |
| Example, 13.6 knots | 0.1915 | 0.1910 | 0.0086 to 0.0097 | 0.0133 |
| Example, 25 knots | 0.1915 | 0.1926 | **no section drag** | 0.0124 |
| Tapered, 25 knots | 0.1859 | 0.1854 | **no section drag** | 0.0123 |

- **Lift agrees within about 1 %** at these four points. The lattice can therefore find the angle that holds a load.
- **Drag is about a third lower** in the lattice. Part of that is expected: its sections are partly laminar and the 3D run is turbulent from the nose (Inferred). A steady offset would not matter for ranking wings. Whether it *is* steady from wing to wing is **not measured**.
- **Section drag is missing at both ends of the speed range.** The section data is used only up to a Reynolds number of one million, which the example wing passes near 19 knots, and only within 6° of local angle. At 10 knots and 8°, where the example lifts 87 kg, 46 of 128 strips have none.

### What the product already has

| Piece | State |
|---|---|
| Fast sweep, speeds × angles, up to 120 cases | Built: lattice only |
| Fast optimizer, 2 to 16 operating points, cavitation and bending limits, up to 120 designs | Built: lattice only, in its own area and on the command line |
| Run record | Already has fields for a study and a case number |
| Studio's `/solve` | One wing, one to three points; start, follow, stop, result |
| OpenFOAM's adjoint optimizer (`adjointOptimisationFoam`) | Installed with the solver. Never tried here. |

One fast optimization of 12 designs at two speeds took 174 seconds beside a running 3D solve, so 120 designs take about half an hour, and 60 designs at three speeds about 20 minutes (Inferred).

## What has to be repaired first

1. **Repaired 2026-12-14 (FR-088): the point is now refused by name, `OPT-SECTION-DRAG-MISSING`.** It was: **the fast optimizer quietly changes what it minimizes.** When even one strip has no section drag, it uses induced drag alone (`OptimizationEngine.cs`, the drag fallback) and still reports a feasible design. With 90 kg on the example wing that happens at 10 knots (angle) and above about 19 knots (Reynolds number). At 25 knots the part it keeps is at most an eighth of the drag. **Repair:** refuse such a point, or extend the section data and check it. At 30 knots the example wing is at a Reynolds number of 1.6 million.
2. **Repaired 2026-12-14 (FR-088): the search now stops at the starting wing and says why.** A missing depth was already stated in the setup's preview, so it stays a note. It was: **a starting wing that fails a limit switches the comparison off.** The starting wing's drag is then not kept, so every design scores the same, and the bending limit is skipped. **Repair:** refuse the search and name the limit. Refuse it also when no depth is set, because the cavitation limits are then skipped.
3. **There is no stall limit.** Since 2026-12-14 a stall margin is refused by name (FR-088), where it was accepted and ignored. Applying one needs a stall model, which the product does not have (FR-092). The lattice has no stall, so a search for less area runs straight towards it at takeoff. **Repair:** apply it. The optimizer also searches to 14°, and `/solve` refuses above 10°: use one limit.
4. **The bending limit is off unless asked for.** **Repair:** on by default. Still open.
5. **The section data's range now limits the fast optimizer (FR-091).** Section drag exists only for Reynolds numbers from 200,000 to 1,000,000. The default new wing's narrow tip strips are below that at every speed from 6.5 to 9.5 m/s, so it cannot be ranked at all, and the example wing passes the top between 18 and 20 knots. **Repair:** section data over the whole speed range and the tip's chords, with a check against 2D results.

And one gap in the 3D runs: **only 3° has been checked.** Holding 90 kg on the example wing needs about 8° at 10 knots and under 2° at 30. A run at each of those two (FR-084) should come before any study that leaves 3°.

## Options

### A. 3D sweep only
`/solve` gains a queue and a grid of speeds, angles or one wing dimension. Optimization stays in its own area, with the lattice.
- **For:** smallest change. Every number is a 3D result.
- **Against:** you still choose the wings by hand, and nothing connects a fast candidate to a 3D check.

### B. Search fast, check in 3D (recommended, with A as its first step)
The lattice optimizer proposes wings. The starting wing and the two leading candidates are then solved in 3D at every operating point.
- **For:** a night or two instead of weeks. It reuses the optimizer, the run record and the queue. It shows whether the 3D result keeps the gain.
- **Against:** it finds only what the lattice can see. It cannot find a gain that comes from thick or separated flow.

### C. Search directly in 3D
Every design is a 3D run, with a statistical model choosing the next one.
- **For:** every comparison is a 3D result.
- **Against:** 60 designs at two speeds are 120 runs, about **8.5 days**. Candidates whose mesh fails leave holes in the search.

### D. 3D gradients with the adjoint optimizer
The solver computes how drag responds to every part of the surface at once, for about the price of one more run (Inferred).
- **For:** the only method here whose cost does not grow with the number of dimensions.
- **Against:** unproven on this mesh and this wing. It moves surface points, and the wing must stay described by its curves, so a step back to curves is needed. Ten to fifteen steps at two speeds are 40 to 60 runs, 3 to 4 days (Inferred).

| | A. Sweep | B. Fast search, 3D check | C. 3D search | D. Adjoint |
|---|---|---|---|---|
| 3D runs, two speeds | 2 per wing | 6, up to 12 with angle corrections | about 120 | 40 to 60 |
| Time | one night | 10 to 20 hours | about 8.5 days | 3 to 4 days |
| Finds wings by itself | no | yes, as far as the lattice sees | yes | yes |
| New parts | queue, study record | plus named dimensions mapped to the wing's curves, an area rule and a link to the optimizer | plus a model and a hole-tolerant search | plus a trial, and a way back to curves |

## What /solve would ask

Studio asks only for what you did not type. Each question has a default.

### For a sweep

| Setting | Typed as | Default | Refused when |
|---|---|---|---|
| Speeds | `--speeds 10..30/5` or `10,15,25` | five, across your brief's range | outside 6 to 30 knots |
| Angle or load | `--hold 90kg` or `--angles 2,3,4` | hold the brief's rider mass | the angle would be outside −4° to 10° |
| One wing dimension | `--vary tip-chord 60..100mm/20` | none | the wing does not pass the shape checks |
| Water and depth | `salt 15C`, `45cm` | from the brief | — |
| Number of runs | — | at most 12 | more than 12 |
| If a run fails | `--on-fail next` or `stop` | go on with the next | — |

### For an optimization, also

| Setting | Typed as | Default | Why |
|---|---|---|---|
| Goal | fixed for now | at the held load, each point's drag divided by the starting wing's, added up by weight | Drag at a fixed angle rewards a wing that lifts less. Plain drag added up lets the fastest point decide alone. At a held load, least drag and most glide are the same goal. |
| Operating points | `--points 10,16,25`, with `--weights` | takeoff, cruise and top speed from the brief | **One point is refused.** A wing tuned to one speed gets worse at the others (Drela 1998; Garg 2017). |
| What may change | `--vary area,twist` | area (through the chord) ±15 %, twist ±2° | Twist and taper alone mostly change induced drag, and the example wing is already within about 3 % of the least possible for its span. They could gain about half a percent (Inferred): too little to see in 3D. More than about four dimensions makes the search long and its result fragile. |
| What must not change | `--keep span` | span and thickness | Otherwise the search grows the span without end. |
| Takeoff margin | `--stall-margin` | always on | Less area means less drag at speed and a later takeoff. Without this limit the search always shrinks the wing. |
| Cavitation | `--ceiling 25kn` | the brief's ceiling | The 3D run leaves cavitation out, so it is a limit, not part of the goal. It is checked at the angle the wing flies at that speed. |
| Stiffness | always on | root bending no higher than now; thickness fixed | A search without it thins the wing until it would break. These are estimates, not a strength check. |
| Candidates to solve in 3D | `--check 2` | 2, plus the starting wing | Without the starting wing solved the same way, a gain cannot be shown. |

### The setup, as text

One new block in the setup text. The example shows the intent, not a final grammar:

```text
study {
  kind: optimize;
  hold: 90 kg;
  goal: relative_drag;
  points { takeoff: 10 kn weight 0.3; cruise: 16 kn weight 0.5; top: 25 kn weight 0.2; }
  vary { area: 920 .. 1240 cm2; tip_twist: -2 .. +2 deg; }
  keep { span; thickness; }
  limits {
    cavitation_ceiling: >= 25 kn; root_bending: <= baseline;
    stall_margin: 15 %; angle: <= 10 deg;
  }
  search { method: lattice; designs: 60; seed: 1; }
  check { method: wing-3d; candidates: 2; with_baseline: yes; }
  budget { runs: 18; hours: 30; on_fail: next; }
}
```

### What you see before it starts

```text
Optimization: least drag holding 90 kg, at 10, 16 and 25 knots
  Search    60 designs with the lattice method            about 20 minutes
  3D check  starting wing and 2 candidates, 3 points each  9 runs, about 15 hours, 34 GB
            up to 9 more when a run's lift misses the load
  Uses 16 of 20 cores until about 10:00 tomorrow. Keep the computer on and plugged in.
  Not checked: angles other than 3°.
  Not modelled: cavitation in the 3D runs, the water surface.
Type /solve confirm to start.
```

### While it runs, and after

| Command | What it does |
|---|---|
| `/solve status` | `Run 4 of 9, candidate 1 at 10 knots. About 8 hours left.` |
| `/solve pause` | ends after the current run |
| `/solve stop` | cancels the current run; finished runs stay |
| `/solve resume` | goes on with the first run that has no result, also after a restart |
| `/solve results` | the table and curves so far |

## What would have to be built

| Part | Sweep | Optimization |
|---|---|---|
| **Setup text and questions** | `study` block; more than three points; load-hold over a list | vary, keep, limits, check |
| **Named dimensions** | one, such as tip chord, mapped to the wing's curves | area and twist with limits. Today's optimizer moves single curve points and has no rule for area. |
| **Record** | one study, fixed once confirmed. One case is **one wing at one operating point** and points to its run. Curves and rankings are worked out from the runs, never stored. | the search's designs (the optimizer stores these today) and which candidates went to 3D |
| **Queue** | one run at a time; pause, resume, restart; skip a case that already has a result; on failure go on or stop | the same |
| **Check before the hours** | mesh every wing first, so a wing that cannot pass is reported before the first solve | the same for candidates; take the next candidate if one fails |
| **Equal lift** | the lattice gives the angle; if the 3D lift misses the load by more than 0.5 %, correct the drag to the exact load, or the angle and solve once more. At takeoff speed a 2 % miss in lift moves the drag by about 2 % (Inferred). | the same. Candidates are compared at equal lift, never at equal angle. |
| **Result** | drag, lift and lift-to-drag against speed, with failed cases shown as gaps | starting wing beside candidates: fast and 3D numbers in separate columns, and whether the ranking held |
| **Proof** | the solve gate is met when every case has converged on a mesh that passed | a candidate is called *checked in 3D* only with its own run at **every** point, and the starting wing's |
| **Taking a result** | — | you accept a candidate as a new revision; nothing changes the wing by itself |

### Rules to hold

- **No claim beyond the evidence.** A candidate is "lower drag than the starting wing in these 3D runs". It is never called optimal, best or validated.
- **Small gains are not gains.** The drag of one run has an uncertainty of 4 to 8 % from its mesh alone (FR-074, an earlier solver setting). Two similar wings on similar meshes should differ by less, but that is **not measured**. Until it is, a 3D gain below 4 % reads "too close to call".
- **One mesh size in one comparison.** Above about 25 knots the mesh has a thinner wall layer. Compare wings at the same speed; a drag curve across that speed includes a mesh change (FR-086).

## Order of work

| Step | Content | Done when |
|---|---|---|
| 0 | Repair the fast optimizer's remaining faults (bending limit, section data range, stall model). Run 8° at 10 knots and 1.5° at 30 knots in 3D. | no design is ranked on part of its drag; a starting wing outside a limit is refused; the checked angles are stated |
| 1 | Study record, queue, `/solve sweep`, curves | a five-speed sweep runs overnight, survives a restart, and shows its curve |
| 2a | **Does the fast method rank wings as 3D does?** Six wings whose fast drags differ by more than 4 %, at two speeds: 12 runs, about 20 hours, using step 1 | the pass rule is written before the runs, and the agreement is a number. If the rankings disagree, stop and reconsider C or D. |
| 2b | `/solve optimize`, with the 3D check | one real study ends with the starting wing and two candidates solved at every point |
| 3 | Trial of the adjoint optimizer on the example wing | its gradient agrees with the difference between two ordinary runs, or the option is closed |

Step 2a decides whether step 2b is worth building. It costs a day of computing and no new code beyond the sweep.

**One cheaper run is worth trying in step 1.** About half of the pressure work of a solve falls in its first 200 iterations. Starting a case from its neighbour's result could cut that. How much it saves is not measured.

## Questions for you

| # | Question | Recommendation |
|---|---|---|
| 1 | Is the first aim a speed curve of one wing, or a better wing? | The curve. It is useful alone, and the other needs it. |
| 2 | What does *better* mean for you: glide at cruise, early takeoff, or a higher cavitation speed? | Least relative drag at the held load over takeoff, cruise and top speed, with cavitation and takeoff as limits. The weights 30/50/20 are a guess; yours decide the result. |
| 3 | What may the search change? | Area and twist first. Span and thickness stay. |
| 4 | May a study use the computer for more than one night? | At most 12 runs (about 20 hours) without a second confirmation, so the usual optimization asks twice. |
| 5 | If the fast method ranks wings differently from 3D, do you want days-long 3D searches? | Decide after step 2a. |

## Handoff

If you choose a direction, run `/specify` on step 0 and step 1. It must settle the final setup grammar, where a study's record lives in the project file beside today's sweeps, what happens to a queue when the wing is edited (recommendation: the study keeps the wing it was confirmed for), and the limits on runs and disk.

## Sources

- Run times, mesh checks and 3D coefficients: [the speed-range proof](../proof/fr077-speed-range/README.md).
- Lattice numbers: `cfd-workbench analyse` on 2026-12-14, at the four solved points. The two drag values are for the two water-turbulence settings.
- Optimizer timing: `cfd-workbench optimize run example`, lattice tier, 12 designs, two points, 2026-12-14.
- Single-point pitfalls, adjoint and multi-method evidence: [optimization strategies](../knowledge/hydrofoil-workbench/09-optimization-strategies.md), findings 1, 2, 6, 11 and 12.
- Existing engines: [local sweeps](../design/local-sweeps.md), [local optimization](../design/local-optimization.md).

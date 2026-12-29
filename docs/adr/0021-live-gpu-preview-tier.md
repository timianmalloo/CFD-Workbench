---
id: adr-0021-live-gpu-preview-tier
title: "ADR-0021: Live GPU qualitative preview tier"
type: adr
status: proposed
owner: "@timianmalloo"
phase: "review — Ruling 381 D5"
tags: [adr, live-gpu, lbm, d3q19, preview]
links:
  - { to: rulings, rel: depends-on }
  - { to: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, rel: depends-on }
  - { to: live-gpu-tier-review, rel: relates-to }
review-by: "2027-06-29"
summary: >-
  The Live GPU path at commit 04eeca62 is a qualitative D3Q19 preview, separate from
  the OpenFOAM tier. Ruling 381 D5 (c) sets that every shown number carries that
  label. FR-206 adds the word qualitative to the label. On this base the status
  line still prints the blended coefficients. The output is not a design authority
  or a stored verdict. Slash-command receipts in the Studio session record do hold
  the blended Cl and Cd. That record is not a run record.
---

# ADR-0021: Live GPU qualitative preview tier

**Proposed · 29 December 2026.** Accepted only by a ruling, after the reads named in Ruling 381 D5 (b).

Base commit `04eeca62bb1ec5e8d98a31202f8d6b56811480ac`. This ADR reads that tree. The evidence is the [Live GPU tier review](../reviews/live-gpu-tier-review.md).

Commit `f727c852` on `8w/st-r1-setup-quick-fixes` is not on this base. `git merge-base --is-ancestor f727c852 HEAD` is false. `git branch -a --contains f727c852` prints only that branch. Its subject is `fix(studio): FR-206 Live GPU writes the steady estimate and calls itself qualitative`. The diff does not touch `src/CfdWorkbench.Desktop/Studio/StudioFlowViewportControl.cs`.

## Context

OpenFOAM ESI is the launched 3D RANS route. Beside it, the analysis assembly registers an in-process D3Q19 lattice when it loads. FR-206 says the lift Studio prints is a blend of a steady estimate and a lattice integral, and that the label does not say qualitative. FR-206 prescribes one remedy: show the steady estimate as the number and the lattice field as the picture, delete the blend, add the word qualitative to the label, and record the limits (`docs/backlog/forensic-review-rev3.md:76` (`delete the blend`)). Ruling 381 D5 (c) is what makes narrowing the tier, removing the blend, or widening its use a finding with options (`docs/notes/rulings.md:3359` (`finding with options`)). This ADR records the built path. It does not choose that remedy.

## Decision

The Live GPU path is a qualitative preview tier, separate from the OpenFOAM tier. Ruling 381 D5 (c) sets that every number it shows carries that qualitative label (`docs/notes/rulings.md:3359` (`every number carries`)). FR-206 adds the word qualitative to the label (`docs/backlog/forensic-review-rev3.md:76` (`qualitative`)). Its output is not a design authority or a stored verdict (`docs/notes/rulings.md:3359` (`design authority`), `docs/notes/rulings.md:3359` (`stored verdict`)).

| What | Built on this base | Confidence |
| --- | --- | --- |
| Lattice | D3Q19 with BGK collision. `LatticeU0` is 0.085 and `LatticeOmegaBgk` is 1.93. Neither reads knots or chord `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:18` (`LatticeU0`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:19` (`LatticeOmegaBgk`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2430` (`collided`) | Verified |
| Reported lift | `0.78` times the steady estimate plus `0.22` times the lattice integral, then scaled `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:874` (`0.78`) | Verified |
| Coloured pressure | Half the lattice Cp and half a panel Cp. The force sum uses the lattice Cp `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:814` (`cpUp`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:838` (`fxLbm`) | Verified |
| Fallback | Windows only `src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs:60` (`OperatingSystem.IsWindows`): hardware, then WARP. A null device allocates the managed arrays `src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs:79` (`DriverTypeHardware`) `src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs:99` (`DriverTypeWarp`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:224` (`cpuFA`) | Verified |
| Not the verdict bundle | `ActiveFreshFlowBundle` returns null unless `IsLiveGpuSimulation` is false `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:3344` (`IsLiveGpuSimulation: false`) | Verified |
| Registration on load | `[ModuleInitializer]` calls `RegisterDefault` with `LiveGpuLbmSimulator` `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuModuleInitializer.cs:12` (`ModuleInitializer`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuModuleInitializer.cs:15` (`RegisterDefault`) | Verified |

Limits of this base are facts of the opened lines. They are not a new ruling.

Ruling 385 D4 (H-33) states the usage rules, and this ADR cites that ruling for them. Use the picture to see how the flow responds to a change of section shape or of angle (`src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:407` (`SyncLiveGpuWithActiveGeometry`), `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml:874` (`LiveGpuAlphaSlider`)), not to a change of span or of aspect ratio. Do not use the tier to choose between wings on drag, or to read a cavitation margin, a critical speed, a separation point, a stall angle or a side force as a design value; a number to design with comes from a solve. Drag is the steady estimate plus small additives (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:875` (`cdTrans`)), and `kInd` is fitted on `Cl6^2 - Cl0^2` then applied to `(Cl - Cl0)^2` (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1723` (`kInd`)). Cavitation pockets are a threshold on blended Cp (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1501` (`thresholdNegCp`)). Critical speed uses that blended Cp (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:829` (`vCritUp`)). Separation is the algebraic test `cfUp <= 0` (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:826` (`cfUp <= 0.0`)). The interpolated Cl has no stall break on its line (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1720` (`clSteady`)). Side force is the yaw formula, which has neither a dihedral term nor a sweep term (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:881` (`sideForceN`)).

Inferred lattice chord Reynolds number on a rectangular unswept wing, not a measurement: `nu = (1/1.93 - 0.5)/3 = 0.00604491`, then `0.085 * (128/3.80) / nu = 473.65` interactive and `0.085 * (64/3.80) / nu = 236.82` compact. A few hundred. The literals are `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:18` (`LatticeU0`) and `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:19` (`LatticeOmegaBgk`). Inferred lattice Mach number: `0.085 * sqrt(3) = 0.1472`, and `0.23 * sqrt(3) = 0.3984` at the speed cap (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1881` (`0.23f`)). `sqrt(3)` is the D3Q19 sound-speed factor and is not a literal in the opened lines. Inferred lattice aspect ratio for a rectangular unswept wing: `(96/1.32)/(128/3.80) = 2.159`. It does not read the wing's aspect ratio, because `dx`, `dy` and `dz` are set separately and the stream moves one index per axis (`src/CfdWorkbench.Analysis/LiveGpu/WingVoxelizer3D.cs:291` (`dx`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1864` (`C19X`)). Inferred thin-wing thickness stretch: `dx/dz = (3.80/128)/(1.70/64) = 1.118`, from a streamwise domain of 0.60 + 1 + 2.20 chord on that wing (`src/CfdWorkbench.Analysis/LiveGpu/WingVoxelizer3D.cs:283` (`0.60 * cRef`), `src/CfdWorkbench.Analysis/LiveGpu/WingVoxelizer3D.cs:284` (`2.20 * cRef`)), a vertical domain of 2 * 0.85 chord when that floor binds (`src/CfdWorkbench.Analysis/LiveGpu/WingVoxelizer3D.cs:271` (`0.85 * cRef`)), and the interactive grid (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:144` (`128, 96, 64`)).

A search of `src/CfdWorkbench.Analysis/LiveGpu` for free surface, water surface, ventilation and Froude printed nothing. No water surface and no ventilation are modelled in those sources.

Critical speed and the pockets come from a half-lattice pressure (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:814` (`cpUp`)). Inferred: a less negative Cp raises `vCrit`, and the lattice half is probed off the wall, so critical speed would read high (optimistic); not measured.

CPU and GPU share the collide-stream step and differ in the harvest. The CPU field writes the constants `0.12` and `0.20`, and when the far probe is not fluid, the CPU uses freestream even if the near probe is fluid (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2005` (`0.12f`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1978` (`mFar.W`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1979` (`uInfX`)). No opened line claims the two routes are equivalent. The numeric delta is Not recorded.

A comparison of these coefficients with a RANS value is Not recorded. The route table withholds 3D OpenFOAM RANS support for this tier (`docs/proposals/solver-resilience-and-council.md:62` (`Live GPU LBM`)).

Lifecycle, as far as the review confirmed it. A new start is refused while a solve or a confirm is in progress. The running tier is stopped after the confirm record is written and before the solve task (`src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:5409` (`PersistTurnToEnvelope`), `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:5413` (`StopLiveGpuFlow`)). Closing the window stops it. The timer discards four exception types and does not set a solve flag. Searches named in the review, of the run record, the optimizer, the council, and the flow extractor, printed no store of this tier as a solved result. Slash-command receipts that hold the blended Cl and Cd are written to the Studio session record (`src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:992` (`ReceiptLine`), `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:3377` (`receiptSummary`), `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.Session.cs:134` (`PersistTurnToEnvelope`)). That record is not a run record. The council's prior context reads turn bodies, not receipts (`src/CfdWorkbench.Core/Studio/StudioProofAndNarrative.cs:686` (`BodyLines`)).

Ruling 385 D4 (H-33) makes the usage rules above rules of that ruling. The words are the ruling's: use the picture to see how the flow responds to a change of section shape or of angle, not to a change of span or of aspect ratio. Do not use the tier to choose between wings on drag, or to read a cavitation margin, a critical speed, a separation point, a stall angle or a side force as a design value; a number to design with comes from a solve.

Ruling 385 D3 rules the Live GPU blend deleted, on both lines. Line 874 mixes 0.78 of a vortex-lattice lift with 0.22 of a lattice integral under a start-up factor (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:874` (`0.78`)). Lines 814 and 815 mix half lattice pressure into the Cp that colours the wing (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:814` (`cpUp`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:815` (`cpLo`)) and that gives the critical speed at lines 829 and 830 (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:829` (`vCritUp`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:830` (`vCritLo`)). That deletion is ruled and not yet built. Both blends are still those lines.

Ruling 385 D4 (H-23) is the position this ADR records: a number from this tier is never written to a run record, a verdict bundle, an optimisation record, a decision record or an export; it is never ranked on, compared in Compare or read by a gate; it is never given to the council or to the assistant as evidence. The Studio session stores the receipt text that the user saw; that text may hold the labelled steady estimate and nothing from the lattice.

Ruling 385 D4 (H-30) rules that this ADR is accepted only by a later ruling, and only when these exist, run in the ring and are named in this ADR by test name: the checks (a) to (f) of Ruling 385 D3; a guard that the run-record path, Compare, the optimiser input and the council context refuse or never receive a bundle or a receipt of this tier, by one test for each reader or by a cited search that finds no reader; and the as-built lines checked against the commit that joined ST r1b. Those controls are open. This amends the end of Ruling 381, part D5 (c): the acceptance request follows ST r1b, not ST r1.

## Rejected options

Only options a repository document already records. FR-206's remedy includes deleting the blend (`docs/backlog/forensic-review-rev3.md:76` (`delete the blend`)). This ADR does not choose that remedy. Ruling 381 D5 (c) keeps it a finding with options (`docs/notes/rulings.md:3359` (`finding with options`)). It is not rejected here.

| Option | Where a repository document already records it | Confidence |
| --- | --- | --- |
| Use as 3D OpenFOAM RANS | The route table withholds that support. The badge says the same `docs/proposals/solver-resilience-and-council.md:62` (`Live GPU LBM`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuContracts.cs:11` (`TierBadgeLabel`) | Verified |
| Design authority | Listed as a non-goal `docs/proposals/solver-resilience-and-council.md:233` (`design authority`) | Verified |
| A Live GPU lock file for the CLI | Listed as a cut `docs/proposals/solver-resilience-and-council.md:246` (`lock file`) | Verified |

## Consequences

On this base the qualitative label is not what the strings do. The status line and the HUD print the blended Cl and Cd. Neither badge contains the word qualitative. That break is FR-new-LG-1 and FR-new-LG-6. The blend line itself is unchanged.

`/solve` stops the tier when the command opens, before a confirm (`src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:1311` (`StopLiveGpuFlow`)), and that stop disposes the simulator (`src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:1106` (`liveGpuSimulator = null`)). The proposal's inventory sentence says the tier is stopped before a Studio confirm. On the confirm path the code writes the confirm, then stops the tier only if it is active again, then calls `BeginSidePaneRun`. The solve task is the next line. That second stop matters only if the tier was restarted. That break is FR-new-LG-13.

The turbulence label says regularized Smagorinsky LES and an immersed SDF wall. The opened collision is BGK with a Smagorinsky `tauEff` term (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1903` (`tauEff`)). That term is a basis for the words Smagorinsky and LES. Regularized does not appear in the collision store (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2430` (`collided`)). SDF does not appear on the occupancy line (`src/CfdWorkbench.Analysis/LiveGpu/WingVoxelizer3D.cs:389` (`isSolid`)). The break for those two words is FR-new-LG-3.

No speed figure is adopted. A grid comment and a proposal state throughput numbers. No separate capture was found. The operating Reynolds number at the default water query is Not recorded.

## Verification controls

These controls do not test tier behaviour. That is an open item before acceptance.

`tools/check-architecture-docs.py` does not read this ADR or the review. It checks `docs/architecture.md` (`tools/check-architecture-docs.py:217` (`docs/architecture.md`)) and `ACCEPTED_ARCH_DOCS` (`tools/check-architecture-docs.py:43` (`ACCEPTED_ARCH_DOCS`)), which are `docs/architecture/application.md` and `docs/architecture/cfd-studio.md`. `main` runs `check_repo` or `--self-test` (`tools/check-architecture-docs.py:418` (`def main`)). `tools/check-docs.py` runs only that self-test (`tools/check-docs.py:66` (`--self-test`)).

What was run on these two documents is a one-off script, `.tmp-cfd/track/cite.py`. It calls `strip_code_fences` and `check_table_lines` from that tool. It is not a standing control. A Verified row in that one-off run has to name a symbol on the cited source line. That checks the citation. It does not run the lattice, and it does not compare a printed coefficient with a flow solution.

FR-206 names a copy check for the label. On this base the status format still contains `f.Telemetry.Cl` (`src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:854` (`f.Telemetry.Cl`)). That check was not executed as a test. It would test a string, not the tier's behaviour.

Acceptance waits on the reads named in Ruling 381 D5 (b). This author does not clear those reads.

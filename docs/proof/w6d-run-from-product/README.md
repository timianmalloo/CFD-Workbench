---
id: proof-w6d-run-from-product
title: "W6 track R: the 2D section valid case runs from the Desktop Run area (FR-009)"
type: proof-pack
status: active
owner: "@w6-openfoam"
phase: W6 round 3 (Ruling 310 D6 and D7, Ruling 317)
tags: [w6, openfoam, wsl2, fr-009, run-area, 2d-section, desktop]
links:
  - { to: proof-w6a-valid-case-receipts, rel: depends-on }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: implements }
  - { to: rulings, rel: depends-on }
review-by: "2027-01-08"
summary: >-
  The Desktop Run area builds the production LocalCfdRunSubstrate through a factory (no test hook) and runs the Ruling 317
  2D section case. Live run 4b49dbe1, launched by the real Run button, passed R1-R5 and converged at iteration 1614.
  Final iteration: Cl 0.320913, Cd 0.0123188 (f2ced503: 0.32091, 0.012319). 200-iteration window mean, which the record
  holds and the Run area shows: Cl 0.320809 (-0.09 % against XFOIL 6.99), Cd 0.01232117 (+1.33 %) (f2ced503: 0.32081,
  0.012321). Inside the band the CFD lens fixed before the run. A 2D section case, single mesh; never the wing.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
---

# W6 track R: the valid case runs from the product

**Result first.** Run `4b49dbe1-da66-433f-b222-76e0c7006121` was launched through the Desktop Run area's real Run button,
on the product path: `RunWorkspaceView.SubstrateFactory` is the production `LocalCfdRunSubstrateFactory`, which built a
`LocalCfdRunSubstrate` in the distro `cfdw-openfoam2512-arm64`. No test hook was set. The run passed the unchanged R1-R5
gate and converged. Its coefficients equal the CLI receipt run `f2ced503`'s to the digits the receipts print, when the
same quantity is compared: final iteration with final iteration, window mean with window mean (table below). **It is a 2D section case at the root
station, on one mesh. It is not the wing.**

## Rerun after the CFD lens conditions (run of record)

The CFD lens (Adversary, PASS-WITH-CONDITIONS) set C1 (compare only a Completed run that met its criterion before the
limit and passed the mesh gate) and C2 (key the reference on a case recipe id; a record without one fails closed). Run
4b49dbe1 predates C2 and carries no recipe, so it now reads "No independent reference". After 71e746f9 the live check ran
again through the Run button: run `694fec06-83d4-4952-916b-89f5d56fd840`, same run key `25eaa1da...1f20`, Completed,
R1-R5 passed, 75,078 cells, max initial-residual ratio 9.941e-06, not at the iteration limit, sealed, recipe
`section-case/1`, window mean Cl 0.320809 and Cd 0.01232117 (the same as 4b49dbe1), solve 265.7 s. The screen read:

- `2D section case - root station, one cell deep, one mesh. Not the wing.`
- `Cl 0.32081 · reference 0.3211 (XFOIL 6.99, transition fixed at 1 % chord; code-to-code) · -0.09 % · inside the ±5 % band`
- `Cd 0.0123212 · reference 0.01216 (XFOIL 6.99, transition fixed at 1 % chord; code-to-code) · +1.33 % · inside the ±10 % band`

## Reproduce

```
bash docs/proof/w6d-run-from-product/run-live.sh
```

Without `CFDW_LIVE_WSL_SMOKE=1` the check prints `SKIP RunFromProduct_LiveWsl_RunButton_SectionCaseConverges live-wsl-only`.
`CFDW_LIVE_RUNS_ROOT` stages the case under `.tmp-cfd/` (git-ignored; the logs carry the host name); without it the
factory stages under `%LOCALAPPDATA%\CFD Workbench\cfd-runs`, as the product does.

## The live run against the receipt run

| | Desktop run 4b49dbe1 (this track) | CLI run f2ced503 (track C5) |
|---|---|---|
| Launched by | the Run button, production factory | `cfd-workbench cfd-run run example --section root` |
| State | Completed, record sealed (`VerifyRun` true) | Completed |
| Section .dat BLAKE3 | `a2dfc739...cf6a7b3` | `a2dfc739...cf6a7b3` |
| Run key | `25eaa1da619d041c...1f20` | not compared (the Desktop op carries its own h_ref) |
| Mesh gate R1-R5 | passed; 75,078 cells; max skewness 1.5703; 1 failed check (the report-only determinant) | passed; 75,078 cells; skewness 1.57; same failed check |
| Solver build | `_bd2b6720-20260127 OPENFOAM=2512` | same |
| SIMPLE | converged in 1614 iterations | converged in 1614 iterations |
| Max initial-residual ratio (window) | 9.941e-06 | 9.94e-6 |
| Cl, final iteration (`postProcessing/forceCoeffs/0/coefficient.dat`, time 1614) | 0.320912968 | 0.32091 |
| Cd, final iteration (same file) | 0.0123188172 | 0.012319 |
| Cl, window mean (200 iterations; the record and the Run area) | 0.320809 | 0.32081 |
| Cd, window mean (same window) | 0.01232117 | 0.012321 |
| Solve wall time | 277.5 s (one rank, track E5's Desktop checks on the machine) | 260.9 s |

The final value and the window mean differ by about 0.0001 in Cl (0.03 %) in both runs. That is the averaging window, not
a difference between the runs: the receipts' Cl 0.32091 is the final iteration, and 0.32081 is the window mean. The
receipts print five significant figures, so the two runs agree to that resolution and no further; this run's extra digits
are not compared. Inferred cause of the agreement (not checked by a diff): the same section bytes, mesh, schemes and
build, and a deterministic single-rank solve (the receipts record the same determinism between `f8d4f98d` and
`f2ced503`). Inferred, not checked: the code changed since `a44d1cfe` (lens F2-F4 harvester fixes, this track's builder
move) touches the record's labels and resources, not the coefficients.

## What the Run area showed for run 4b49dbe1, as read at e2b6e535 (superseded)

- Lens label: `2D section case - root station, one cell deep, one mesh. Not the wing.` (COPY-1024)
- Converged label: `Converged: residuals <= 9.9e-06 · outputs complete · grid uncertainty not quantified (single mesh)`
- `Cl 0.3208 · reference 0.3211 (XFOIL 6.99, transition fixed at 1 % chord) · -0.09 % · inside the ±5 % band`
- `Cd 0.01232 · reference 0.01216 (XFOIL 6.99, transition fixed at 1 % chord) · +1.33 % · inside the ±10 % band`

Since 71e746f9 run 4b49dbe1 has no recipe, so it reads "No independent reference for this case, so no deviation is
shown." The screen text of the run of record, 694fec06, is in the rerun section above.

The deviation uses the window mean (the value the record holds): -0.09 % and +1.33 %. On the final iteration this run
gives -0.06 % and +1.31 %, the same as the receipts, which quote the final iteration. A run is compared only when it
completed, met its residual criterion before the iteration limit and passed the mesh gate; otherwise the area reads "Not
compared with the reference: the run did not converge or did not pass the mesh gate." The reference then applies only to
the same case recipe (`section-case/1`, whose fingerprint a check pins), the same section bytes, the same angle, and a
Reynolds number within 0.1 % (`CfdSectionReferences`). Any other 2D section run reads "No independent reference for this
case, so no deviation is shown."

## FR-009: what changed

- `SubstrateOverride` is **replaced** by `SubstrateFactory` (`ICfdRunSubstrateFactory`). Checks inject a stub factory.
- Qualification (owner request req-01M9DYG47VC1VSVH5P00RXZ8GW, fallback (a), pending a ruling): on Windows, Solver setup's
  latest survey lists the distro as WSL 2. The build is proved at the solve by the banner check against the pin. Solver
  setup's own Ready status needs smoke facts that no product path records today, so it cannot be the rule yet.
- A refused Run shows why and what to do in the Run area, in plain words (COPY-1027..1031), and records no run.
- Run builds the root 2D-section case with `CfdCaseModels.Section`, the builder the CLI now calls too. The placeholder wing
  model (chord fixed at 0.12 m) is removed.
- The resources line formats seconds with `"0.0"`: it printed `2611 s wall` for 260.9 s.

| Check | Red (e1b7cd71) | Green (e2b6e535) |
|---|---|---|
| RunFromProduct_Refused_SaysWhyAndWhatToDo_NoRunRecorded | FAIL: the refusal banner must show in the Run area | PASS |
| RunFromProduct_Qualified_FactoryBuildsSubstrate_SealedSectionRecord | FAIL: badge 'Solver: Not ready' | PASS |
| RunArea_SectionRun_ShowsLensLabel_ClCdDeviationFromReference | FAIL: lens label '' | PASS |
| RunArea_ResourcesLine_SecondsShowOneDecimal | FAIL: '... 2611 s wall · 12351 cpu-s' | PASS |
| RunFromProduct_LiveWsl_RunButton_SectionCaseConverges | n/a (live) | PASS (run 4b49dbe1) |

## Open

- The qualification rule waits for the owner's ruling on req-01M9DYG47VC1VSVH5P00RXZ8GW; a product smoke of the distro is
  the stronger rule (W6 follow-up).
- Run folders are one per Run and are never removed (a `simplify:` note in the factory names the retention trigger).
- Run offers only the root 2D section; the 3D wing case stays open (Ruling 317).

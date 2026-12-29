---
id: live-gpu-tier-review
title: "Live GPU tier review (base 04eeca62)"
type: doc
status: in-review
owner: "@timianmalloo"
phase: review
tags: [live-gpu, lbm, d3q19, preview, review]
links:
  - { to: forensic-review-rev3, rel: relates-to }
  - { to: forensic-review-rev3-backlog, rel: relates-to }
  - { to: proposal-solver-resilience-and-council, rel: relates-to }
review-by: "2027-06-29"
summary: >-
  Review of the Live GPU D3Q19 preview at commit 04eeca62. The printed lift mixes a
  steady low-order estimate with a lattice pressure integral. Lattice speed and
  relaxation do not follow the wing. CPU and GPU share the collide-stream step and
  differ in field harvest. No searched run, optimizer, council, or extractor root
  stores the tier as a solved result.
review-suggested: []
---

# Live GPU tier review

Base commit `04eeca62bb1ec5e8d98a31202f8d6b56811480ac`. This review reads that tree. It does not merge `8w/st-r1-setup-quick-fixes`.

Confidence in tables is one of Verified (the line was opened), Inferred (arithmetic or a consequence of opened lines), or Flagged (not settled). A comment is evidence of the comment, not of a measurement.

## Result

The tier is a D3Q19 lattice on a fixed 128×96×64 or 64×48×32 tunnel, with BGK collision and a Smagorinsky relaxation, beside a vortex-lattice and panel estimate. The Cl Studio prints is `0.78 * aero.ClSteady + 0.22 * clLbmRaw`, then scaled. Lattice speed `0.085` and relaxation `1.93` do not follow knots, chord, or water. On a rectangular unswept wing the chord Reynolds number is 473.6 (interactive) or 236.8 (compact). The tunnel-length Reynolds number is 1799.9 or 899.9. The operating Reynolds number at the default water query is Not recorded. CPU and GPU share the collide-stream step. They do not share field Q, the surface-probe fallback, or the NaN reset. Searches of the run record, the optimizer, the council, and the flow extractor found no store of this tier as a solved result. On this base the status line and the HUD print the blended Cl and Cd. The badge does not say qualitative.

## What the tier computes

### Lattice, collision, and closure

| Item | What the line does | Confidence |
| --- | --- | --- |
| Lattice | D3Q19 velocities, opposites, and weights `1/3`, `1/18`, `1/36` `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:33` (`C19X`) | Verified |
| Lattice speed | `LatticeU0 = 0.085f`. Rebuild writes `UInfX/Y/Z` from this times angle, not from knots `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:18` (`LatticeU0`) | Verified |
| BGK rate | `LatticeOmegaBgk = 1.93f`, uploaded as `OmegaBgk` `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:19` (`LatticeOmegaBgk`) | Verified |
| Smagorinsky constant | `LatticeCsSmag = 0.14f` `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:20` (`LatticeCsSmag`) | Verified |
| Equilibrium | `W * rho * (1 + 3*cu + 4.5*cu*cu - 1.5*uu)` on the CPU and in `Feq` `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2045` (`3.0f * cu`) | Verified |
| Grids | Auto on a hardware device is `128×96×64`. Compact, and Auto otherwise, is `64×48×32` `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:144` (`Interactive`) | Verified |

Citations: `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:33` (`C19X`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:37` (`W19`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:18` (`LatticeU0`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:661` (`uInfX`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:19` (`LatticeOmegaBgk`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:20` (`LatticeCsSmag`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2045` (`3.0f * cu`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2230` (`3.0f * cu`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:144` (`Interactive`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:145` (`Compact`).

The class comment and `TurbulenceModelLabel` say "Regularized Smagorinsky LES". The step does not regularize. Both kernels form the second moment of `f - feq` and use it only inside `tauEff`. The stored population is BGK: `f - omega * (f - feq)`. `tauEff = 0.5 * (tau0 + sqrt(tau0*tau0 + 18*Cs*Cs*piNorm/rho))`, then `omega = 1 / clamp(tauEff, 0.510, 1.95)`.

| Path | Collision line | Confidence |
| --- | --- | --- |
| CPU | `col = fq[q] - omega * (fq[q] - eq[q])` `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1909` (`col`) | Verified |
| GPU | `collided = f[q3] - omega * (f[q3] - feqArr[q3])` `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2430` (`collided`) | Verified |

Citations: `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuContracts.cs:14` (`TurbulenceModelLabel`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1903` (`tauEff`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1909` (`col`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2422` (`tauEff`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2430` (`collided`).

### Relaxation and the conversion to physical units

Knots never enter `LatticeU0` or `OmegaBgk`. Physical dynamic pressure is `q = 0.5 * rho_water * (knots * 0.5144444444444445)^2`. Lattice pressure coefficient is `(rho - 1) / (1.5 * U0 * U0)`.

That denominator matches `(cs^2 * (rho - 1)) / (0.5 * U0^2)` if `cs^2 = 1/3`, because `0.5 / cs^2 = 1.5`. The equilibrium's `3 * cu` is the same `1/cs^2`. This identity is Inferred from those two opened expressions. It is not a recorded check that the harvested coefficient matches a force.

The steady estimate is a different model. `BuildGeometryAeroBasis` solves a product vortex lattice and a panel method at −4°, 0°, and +6°, at 16 knots. Viscous coupling is off at −4°. `EvaluateAeroFromBasis` interpolates Cl in angle and rebuilds Cd. The interpolation fraction `t` is not clamped, and the live effective angle runs from −12° to +20°, so angles outside [−4°, +6°] are an extrapolation. Per-station operating Reynolds number is `speedMps * chord / water.Nu`. That value is not written back into `OmegaBgk`.

| Step | Line | Confidence |
| --- | --- | --- |
| Dynamic pressure | `q = 0.5 * currentWater.Rho * speedMps * speedMps` `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:727` (`q`) | Verified |
| Lattice Cp denominator | `cpDenom = 1.5f * LatticeU0 * LatticeU0` and the same in the harvest kernel `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1971` (`cpDenom`) | Verified |
| Anchors | −4° with `includeViscousCoupling: false`, 0° and +6° with it true, reference 16 knots `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1606` (`includeViscousCoupling: false`) | Verified |
| Extrapolation | `t = alphaDeg / 6.0` when `alphaDeg >= 0`, with no clamp `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1711` (`t`) | Verified |
| Operating Re | `speedMps * chord / water.Nu`, floored at 25,000 `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1740` (`reByEta`) | Verified |
| Effective angle clamp | `Math.Clamp(currentAlphaDeg + currentPitchDeg, -12.0, 20.0)` `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:730` (`effectiveAlphaDeg`) | Verified |

Citations: `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:31` (`KnotsToMps`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:727` (`q`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:741` (`invCsScale`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1971` (`cpDenom`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2542` (`cpDenom`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1592` (`refSpeedKnots`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1606` (`includeViscousCoupling: false`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1711` (`t`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1740` (`reByEta`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:730` (`effectiveAlphaDeg`).

### Derived lattice Mach and Reynolds numbers

Inputs are the opened literals `U0 = 0.085` and `omega = 1.93`, and `cs^2 = 1/3` from the equilibrium. Decimal evaluation, not a float32 run:

- `tau = 1/1.93 = 0.518134715026`
- `nu = (tau - 0.5) / 3 = 6.044905008636e-3`
- `Ma = 0.085 * sqrt(3) = 0.147224318643`
- `Ma^2 = 3 * 0.085^2 = 0.021675`

Tunnel length from `TunnelDomainBounds`: `SizeX = (maxTeX - minLeX) + 0.60*cRef + 2.20*cRef`. Cells per reference chord are `nx * cRef / SizeX`. When the planform's streamwise extent equals `cRef` (rectangular, unswept, constant chord), `SizeX = 3.80 * cRef` and `N = nx / 3.80`. A larger extent, from sweep or from a root chord above the mean, gives fewer cells per mean chord. This rectangular case is the upper count, not a measured wing.

| Case | N across cRef | Re = U0 * N / nu | Re using nx as the length | Confidence |
| --- | --- | --- | --- | --- |
| Interactive, rectangular | 128/3.80 = 33.684211 | 473.648 | 0.085*128/nu = 1799.863 | Inferred |
| Compact, rectangular | 64/3.80 = 16.842105 | 236.824 | 0.085*64/nu = 899.931 | Inferred |

The forensic review's "about 10³ against a real 10⁶" is not this chord Reynolds number. 1799.9 is the interactive tunnel-length Reynolds number. The chord figure on the rectangular case is 473.6. A 10⁶ operating Reynolds number is not produced by these lattice constants.

The operating Reynolds number needs `water.Nu` and a chord. The simulator's default water call is `WaterTable.At(18.0, 35.0)`. That table is a hashed binary resource. Its 18 °C, 35 g/kg row is not a numeric literal in the source opened here, and this review ran no program that evaluates it. Not recorded.

A different row is recorded: 15 °C standard seawater, salinity 35.16504 g/kg, `Nu = 1.1892e-6` (`src/CfdWorkbench.Core/DisciplinePresets.cs:79` (`1.1892e-6`)). That is not the default query. Using it as the 18 °C value would be a different fluid. No chord is paired with it here, so no operating Reynolds number is stated.

Smagorinsky raises `tau` wherever `piNorm > 0`, so the local Reynolds number is at most the BGK value above. That inequality is Inferred from the `tauEff` formula. No field of `tauEff` is recorded.

### What this resolution can and cannot show

Interactive `nx*ny*nz = 128*96*64 = 786,432` cells. Compact is `64*48*32 = 98,304`. Two population buffers at interactive size are `786,432 * 19 * 2 * 4 = 119,537,664` bytes (114 MiB). The macro buffer is `786,432 * 16 = 12,582,912` bytes (12 MiB). Compact populations, two buffers, are `14,942,208` bytes. These products use the opened grid constants. They are not a measured allocation.

On the thin-wing branch, `halfTunnelZ = 0.85 * cRef`, so the vertical domain is `1.70 * cRef` (`src/CfdWorkbench.Analysis/LiveGpu/WingVoxelizer3D.cs:271` (`halfTunnelZ`)). Cells per reference chord in z are then `64/1.70 = 37.65` (interactive) or `18.82` (compact). That branch applies only when `0.85 * cRef` is at least the wing's own vertical extent plus `0.45 * cRef`. Inferred from the `Math.Max`.

The wall is an occupancy test. A cell is solid when its z lies inside the interpolated section thickness, thickened by a camber-slope shell of at least `0.62 * dz` (`src/CfdWorkbench.Analysis/LiveGpu/WingVoxelizer3D.cs:386` (`minShellHalfThick`), `src/CfdWorkbench.Analysis/LiveGpu/WingVoxelizer3D.cs:389` (`isSolid`)). There is no stored signed-distance field in the lines opened. The label's "SDF" is a name. Streaming uses link bounce-back: a population that would arrive from a solid cell is replaced by the opposite population already at the fluid cell.

At a few tens of cells per chord, D3Q19 on this stencil can carry a low-Mach (`Ma` 0.147) momentum field around a stair-step of that occupancy, a freestream Dirichlet state on five outer faces, and a six-cell sponge on the outflow. It cannot represent a water boundary layer, because `OmegaBgk` does not read `water.Nu`, and the wall condition is one cell thick. It does not advect a vapor fraction. Cavitation marks are thresholds on the mixed pressure coefficient. `YPlus` on each surface sample is `null` (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:853` (`YPlus: null`)).

### Boundaries and force

| Face or body | Treatment | Confidence |
| --- | --- | --- |
| Solid cell | Rest equilibrium, velocity 0, density 1 `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1821` (`CpuFeq`) | Verified |
| Newly uncovered cell (`mask & 3 == 2`) | One step filled from face-neighbor fluid, then the bit is cleared `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2317` (`HealWasSolidFlag`) | Verified |
| `x = 0` and the four side faces | Freestream equilibrium at `UInf`. The GPU comment says "slip-free". The assignment is a Dirichlet state, not a slip wall `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2362` (`id.x == 0u`) | Verified |
| Last six `x` cells | Sponge `0.35 * (ix - (nx - 6)) / 6` toward freestream equilibrium `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1905` (`sponge`) | Verified |
| Fluid cell whose source is solid | Opposite population (link bounce-back) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1869` (`Opp19`) | Verified |
| Lattice speed cap | If the speed magnitude exceeds 0.23, scale to 0.23 `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1881` (`0.23f`) | Verified |
| Density cap | `rho` clamped to `[0.78, 1.30]` `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1878` (`0.78f`) | Verified |

Citations: `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1821` (`CpuFeq`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2311` (`Feq`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1853` (`ix == 0`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2362` (`id.x == 0u`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1905` (`sponge`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2425` (`sponge`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1869` (`Opp19`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2384` (`OPP19`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1881` (`0.23f`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1878` (`0.78f`).

Operating-point clamps, separate from the lattice: speed to `[4, 45]` knots, with a non-finite or `<= 1` input replaced by 16 first; geometric angle `[−8, 18]`; pitch `[−12, 12]`; yaw `[−20, 20]`; effective angle `[−12, 20]`. Depth used for `sigma` is clamped to `[0.05, 5]` m, defaulting through 0.45 m. Citations: `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:270` (`clampedSpeed`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:726` (`depthM`).

The lattice force uses the unblended lattice Cp, not the coloured Cp. `fx` and `fz` sum `-q * cpLbm * n * area` on upper and lower samples, then rotate into lift and drag directions. `clLbmRaw` divides that lift by `max(1, q*S)` and clamps to `[−1.8, 1.8]`. Citations: `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:838` (`fxLbm`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:873` (`clLbmRaw`).

### Do the CPU and GPU paths do the same thing?

The collide-stream step is the same algorithm: same equilibrium, same BGK-plus-Smagorinsky formula, same outer faces, same bounce-back, same sponge, same 0.23 speed cap, same density cap. Three harvest and safety differences are in the opened lines.

| Difference | CPU | GPU | Confidence |
| --- | --- | --- | --- |
| Non-finite momentum | Only non-finite `rho` is replaced, by 1, before `u = mom/rho` | Non-finite `rho` or momentum is replaced by freestream `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2391` (`Finite1`) | Verified |
| Heal | Averages stored macro velocity. No extra 0.23 cap on the neighbors | Rebuilds each neighbor from populations and caps each at 0.23 before the average `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1843` (`rAvg`) | Verified |
| Surface probe if only the near sample is fluid | Falls through to freestream. No `4*h` sample | Uses the near sample. If both fail, samples at `4*h`, then freestream `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1977` (`mNear.W`) | Verified |
| Field Q and vorticity | Writes the constants `0.12` and `0.20` | Computes `Q` and vorticity from velocity differences `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2005` (`0.12f`) | Verified |

Citations: `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1878` (`float.IsFinite(rho)`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2391` (`Finite1`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1843` (`rAvg`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2344` (`0.23f`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1977` (`mNear.W`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2569` (`mNear.w`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2005` (`0.12f`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2651` (`qCrit`).

When both near and far surface samples are fluid, both paths blend velocity `0.55/0.45` and density `0.65/0.35` at `1.65*h` and `2.80*h`. Citations: `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1978` (`0.55f`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2561` (`0.55f`).

The default water query is `WaterTable.At(18.0, 35.0)` at `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:118` (`WaterTable.At`). A caller can replace it. The 18 °C row itself is Not recorded, as stated above.

## Every number and its readers

A search of `docs/**/*.md` for `0.78`, `0.074`, `0.0090`, `CsSmag`, and `1.93f` found restatements of the lift blend and unrelated numerals. It found no derivation and no paper next to these weights. Recorded source below means a source in this repository other than the expression itself. "none found" means that search plus the opened comments.

`wagner = 1 - 0.28 * exp(-max(1, stepsSinceChange) / 52)` (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:771` (`wagner`)). The name is a code identifier. No Wagner-function citation was found. It multiplies the steady part of Cl, the panel part of Cp, and the steady part of the spanwise local Cl.

| Number | Where it is made | What is mixed in | Who can read it | What a person can wrongly take it to be | Recorded source | Confidence |
| --- | --- | --- | --- | --- | --- | --- |
| Lift coefficient | `yawDynamicScale * wagner * (0.78 * aero.ClSteady + 0.22 * clLbmRaw)`, with `yawDynamicScale = max(0.75, cos^2 beta)` | 78% of the interpolated vortex-lattice Cl and 22% of the lattice pressure integral, then a startup factor and a yaw factor. Fallback if non-finite: the steady term without the 0.22 | HUD and `/visualize` status print it to three decimals. `FlowArtifactBundle.Cl` and the telemetry `Cl` carry it. Live curves append it | A lattice coefficient, or a solved coefficient, at the printed decimals | none found `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:874` (`0.78`) | Verified |
| Drag coefficient | `max(0.0045, CdSteady * (1 + 0.14*exp(-steps/45)) + 0.06*clamp(\|form drag\|/(qS), 0, 0.05) + 0.005*sin^2 beta)` | Mostly the rebuilt steady Cd. The lattice form-drag term is capped at 0.003 of Cd. A yaw term is added | HUD prints four decimals. Bundle `Cd`, telemetry `Cd`, live curves | A viscous drag from the lattice | none found `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:875` (`cdTrans`) | Verified |
| Side force, N | `-0.22 * sin(beta) * q * S * (0.35 + \|Cl\|)` | The blended Cl and the yaw angle. No lattice side-force integral | Telemetry `SideForceNewtons`. The 2D slice check reads a per-metre force that is a different field | A lattice side force | none found `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:881` (`sideForceN`) | Verified |
| Surface Cp | `0.50 * cpLbm + 0.50 * wagner * (cpPanel ± yaw bias)`, clamped to `[−4.8, 1.15]` | Half the lattice probe Cp (itself clamped to `[−4.5, 1.15]`) and half the interpolated panel Cp, times startup, plus `yawPanelBias = -0.18 * eta * sin(beta)` (lower surface uses `0.8` times that bias) | Coloured surface, section plot, min Cp on the HUD, cavitation tests | The pressure the force integral used. The integral uses `cpLbm` only | none found `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:814` (`cpUp`) | Verified |
| Skin friction `CfX` and `TauW` | `cfBase = 0.074 / max(30000, Re_local)^0.2`, then `cfBase * (0.62*ut + 0.62 - 1.38*rec)` on the upper side, with floors near the leading edge | A flat-plate-shaped expression, the lattice tangential-speed ratio, and a recovery term from the mixed Cp | `FlowSurfaceSample.CfX` and `TauW = \|Cf\| * q`. Spanwise local Cd adds these `CfX` values | A wall shear from a resolved boundary layer. `YPlus` is null | none found `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:788` (`cfBase`) | Verified |
| Critical speed, knots | If `Cp < -0.05`, `sqrt(2 * deltaP / (rho * -Cp)) / KnotsToMps`. `deltaP` is atmosphere plus hydrostatic pressure minus vapour pressure, floored at 500 Pa | The mixed Cp, the water record, and the depth clamp | Sample `VCritKnots`. The minimum is `FlowArtifactBundle.MinVCritKnots` | A measured inception speed | The atmosphere constant `101325` and `g = 9.80665` are literals. No citation beside them `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:829` (`vCritUp`) | Verified |
| Lift and drag, N | `Cl * q * S` and `Cd * q * S` | The mixed coefficients and dynamic pressure | Telemetry `LiftNewtons` and `DragNewtons` | A force balance on the lattice alone | Follows from the coefficients. The `q*S` floor inside `clLbmRaw` uses `max(1, q*S)`, which is a different floor `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:879` (`liftN`) | Verified |
| Spanwise force per metre | `localCl = 0.55*cn + 0.45*wagner*LocalClByEta`, `localCd = max(0.005, cf + 0.010*localCl^2)`, then `q*chord*localCl`. Drag per metre is at least 0.25 N/m. Chord is at least 0.012 m | Integrated mixed Cp (`cn`) and the steady local Cl | `FlowSpanForceVector3D` on the bundle, drawn as force arrows | The same lift as the headline Cl | none found for 0.55, 0.45, 0.010, 0.25, or 0.012 `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1469` (`localCl`) | Verified |
| Vortices | GPU field stores `clamp(Q*0.06, -1, 1)` and `clamp(\|curl\|*0.16, 0, 1)`. CPU field stores `0.12` and `0.20` for every fluid probe. If no iso-splat was chosen, two tip splats are inserted at `±0.96 * half-span` | A normalised kinematic quantity, or a constant, plus a planted tip marker | Iso-cloud splats and `FlowVortexRibbon3D` (the ribbon body was not opened line by line; the call is at the frame assembly) | A resolved tip-vortex core, and on the CPU path a computed Q | none found for 0.06, 0.16, 0.12, or 0.20 `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2654` (`qNorm`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1059` (`splats.Count`) | Verified |
| Cavitation pockets | A pocket where `-Cp >= sigma/1.25`. If none and the peak `-Cp` exceeds 0.32, pockets use 86% of that peak. Iso-clouds use `sigma/1.20` and stop at 48 splats | The mixed Cp and `sigma = deltaP / max(1, q)`. Not a vapor field | `FlowArtifactBundle.CavitationPockets` and iso-splats with `IsCavitationPocket: true` | A vapor volume or a cavitation-free judgement | none found for 1.25, 1.20, 0.32, or 0.86 `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1501` (`thresholdNegCp`) | Verified |
| Residual | RMS of the change in probe density, clamped to `[1e-6, 0.5]`. Field density is rebuilt as `1 + 1.5*U0^2*Cp`. The field starts at `lastResidualRms = 0.015` | A frame-to-frame probe change. The first frame compares with density 1 | Telemetry `DensityResidualRms` and `FlowRunSeries` | A solver residual that has gone to a small value, or a stop test | The 0.015 initial value has none found `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:767` (`lastResidualRms`) | Verified |
| MLUPS and frame time | After an unpaused step, `(steps * nCells / 1e6) / computeSeconds`. Before any such step the field is `120`. A non-finite value is replaced by `25`. Frame time is the whole assemble stopwatch, or `1` if non-finite | A wall-clock ratio of the step call, or the initial literal | HUD prints one decimal. Telemetry `Mlups` and `FrameComputeMs` | A recorded benchmark. The proposal's MLUPS sentence is not this field | The code computes a ratio. No log of that ratio is in this review. The literals 120 and 25 have none found `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:488` (`lastMlups`) | Verified |

Citations for the rows, in order: `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:874` (`0.78`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:872` (`yawDynamicScale`), `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:1239` (`tel.Cl`), `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:854` (`f.Telemetry.Cl`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:941` (`Cl: cl`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:875` (`cdTrans`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:881` (`sideForceN`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:814` (`cpUp`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:811` (`yawPanelBias`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:788` (`cfBase`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:819` (`cfUp`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:829` (`vCritUp`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:29` (`StandardAtmospherePa`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:879` (`liftN`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1469` (`localCl`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1472` (`dragPerM`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2654` (`qNorm`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2005` (`0.12f`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1059` (`splats.Count`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:892` (`vortexRibbons`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1501` (`thresholdNegCp`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1071` (`cavThreshold`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:767` (`lastResidualRms`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:127` (`lastResidualRms`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:488` (`lastMlups`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:126` (`lastMlups`).

The section plot's series names are `Live GPU preview, suction side` and `Live GPU preview, pressure side` (`src/CfdWorkbench.Analysis/Studio/StudioFlowCharts.cs:78` (`LiveGpuUpper`), `src/CfdWorkbench.Analysis/Studio/StudioFlowCharts.cs:79` (`LiveGpuLower`)). Those words say preview. They do not say that the curve is half panel and half lattice. The curve labels do not contain the word qualitative on this base.

Steady Cl's own inputs, opened and not repeated as a second coefficient above: anchor profile drag starts at `0.0090 * q * S` and a missing strip Cd falls back to `0.0085` (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1639` (`profileDragN`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1647` (`0.0085`)). Anchor `cdSteady` divides `max(0.1, |induced| + profile)` by `q*S`. The `0.1` is a force floor in newtons, then divided (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1654` (`cdSteady`)). `EvaluateAeroFromBasis` then replaces that with `cdZero + kInd * (cl - cl0)^2`, with `kInd` at least `0.018` (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1723` (`kInd`)). Sources for 0.0090, 0.0085, 0.1 N, and 0.018: none found.

## Where the numbers go

Each answer is a command run in this worktree and the lines it printed.

Stored in a run record. Command: `git grep -n "IsLiveGpuSimulation" -- src/CfdWorkbench.Core src/CfdWorkbench.Cli src/CfdWorkbench.Analysis/CfdRun src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs`. Exit 0. The only line is `src/CfdWorkbench.Core/Studio/StudioContracts.cs:219` (`IsLiveGpuSimulation`), the property on the in-memory bundle. `RunRecord.cs` is under `src/CfdWorkbench.Core` and would have matched. It did not. `src/CfdWorkbench.Cli` and `src/CfdWorkbench.Analysis/CfdRun` printed nothing.

Compared as equal to a solved value. The same command's single hit is a Boolean property, not a comparison of coefficients. A second command, `git grep -n -E "LiveGpu|IsLiveGpu" -- src/CfdWorkbench.Analysis/Optimization/OptimizationEngine.cs src/CfdWorkbench.Analysis/WingDesign/MultiModelRigorCouncil.cs src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs src/CfdWorkbench.Core/RunRecord.cs`, exited 1 and printed nothing. No equality test against a solved coefficient was found in those roots.

Exported. `FlowArtifactExtractor.cs` is in both commands and printed nothing. This review did not find a writer of a case file from the live bundle in those roots. The desktop Results view keeps the flag set when it enriches a live bundle (`src/CfdWorkbench.Desktop/Results/ResultsFieldCanvas.cs:244` (`IsLiveGpuSimulation`)). That is a display binding. It is not a run record.

Read by the optimizer or the council. The second command's roots are `OptimizationEngine.cs` and `MultiModelRigorCouncil.cs`. Both printed nothing.

The verdict bundle. `ActiveFreshFlowBundle` returns null unless `IsLiveGpuSimulation` is false (`src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:3344` (`IsLiveGpuSimulation: false`)). The comment on that method says the verdict is not written from transient Live GPU. The comment is evidence of the comment. The Boolean test is evidence of the exclusion.

## Lifecycle

The inventory sentence names three items: stopped before a Studio confirm, not stored as the verdict bundle, and a viz failure is not a solve failure (`docs/proposals/solver-resilience-and-council.md:189` (`Studio confirm`)). It does not name registration on load. Registration is in the code.

| Item | What the opened line does | Confidence |
| --- | --- | --- |
| Registration on load | `[ModuleInitializer]` calls `RegisterDefault` with `LiveGpuLbmSimulator` `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuModuleInitializer.cs:12` (`ModuleInitializer`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuModuleInitializer.cs:15` (`RegisterDefault`) | Verified |
| Inventory sentence | Names the stop, the verdict exclusion, and the viz-failure claim `docs/proposals/solver-resilience-and-council.md:189` (`Studio confirm`) | Verified |
| Confirm is recorded first | `PersistTurnToEnvelope` writes `sim-confirm`, then `RecordDecision`, then `StopLiveGpuFlow` if the tier is active, then `BeginSidePaneRun` `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:5409` (`PersistTurnToEnvelope`) `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:5411` (`RecordDecision`) `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:5413` (`StopLiveGpuFlow`) `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:5414` (`BeginSidePaneRun`) | Verified |
| Plan-making does not stop the tier | `confirmingSolve = true` wraps the plan and `PersistSimReqVersion`. The stop call is after that try `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:5385` (`confirmingSolve = true`) `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:5392` (`PersistSimReqVersion`) | Verified |
| A new start is refused | While a solve, a confirm, a live run, or `CfdRunInProgress` is set, start returns `STU-SOLVE-BUSY` `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:883` (`IsSolveRunning`) `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:891` (`STU-SOLVE-BUSY`) | Verified |
| A running tick is not stopped by the flag | The tick guard tests activity, pause, visibility, and a null simulator. `confirmingSolve` is not on that line `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:407` (`IsLiveGpuActive`) | Verified |
| Verdict bundle | Returns null unless `IsLiveGpuSimulation` is false. The comment says never transient Live GPU `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:3344` (`IsLiveGpuSimulation: false`) `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:3341` (`never transient Live GPU`) | Verified |
| Four exception types | The step task catches four types. The comment says they are discarded. The catch body does not set a solve flag `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:423` (`OperationCanceledException`) `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:425` (`discarded`) | Verified |
| Window close | `Closed` stops the tier `src/CfdWorkbench.Desktop/MainWindow.axaml.cs:200` (`StopLiveGpuFlow`) | Verified |
| `/solve` while the tier is on | Stops the tier, then keeps the live speed and angle `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:1311` (`StopLiveGpuFlow`) `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:1309` (`handoffSpeedKn`) | Verified |
| Interface attitude default | Calls `HotSwapOperatingState` with `alpha + pitch` clamped to [-8, 18] and does not pass yaw `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuContracts.cs:79` (`HotSwapOperatingState`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuContracts.cs:84` (`Math.Clamp`) | Verified |
| Registered simulator | Overrides the attitude method and clamps yaw to [-20, 20] `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:252` (`HotSwapOperatingAttitude`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:273` (`clampedYaw`) | Verified |
| Unregistered fallback | `FallbackPreviewLiveSimulator` declares `HotSwapOperatingState` and no attitude method of its own, so the interface default applies `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuContracts.cs:129` (`FallbackPreviewLiveSimulator`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuContracts.cs:161` (`HotSwapOperatingState`) | Verified |

Flag against the inventory sentence. The stop at line 5413 is after the confirm record at line 5409 and before the solve task at line 5414. It is not before the confirm is written. While `confirmingSolve` is set, a new start is refused and an already running tick is not stopped by that flag. Whether a tick still advances during plan-making was not run. That timing is Inferred from the guard at line 407.

The four-type filter does not make every visualisation failure a non-event. An exception outside those four types leaves the discarded `Task.Run`. This review did not open a process-wide handler for an unobserved task. What that exception does to a solve is Not recorded.

A search of `void HotSwapOperatingAttitude` under `src/CfdWorkbench.Analysis/LiveGpu` printed the interface at line 69 and `LiveGpuLbmSimulator` at line 252. The fallback class is the line 129 type. Its opened method is line 161.

## Compute route and failure modes

| Item | What the opened line does | Confidence |
| --- | --- | --- |
| Windows gate | `TryCreate` returns false when the OS is not Windows `src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs:60` (`OperatingSystem.IsWindows`) | Verified |
| Device order | Hardware driver type, then WARP, feature level 11_0 `src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs:79` (`DriverTypeHardware`) `src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs:99` (`DriverTypeWarp`) `src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs:70` (`FeatureLevel11_0`) | Verified |
| Hardware bit | True only when the device is not WARP and not a software adapter `src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs:123` (`isHardwareGpu`) | Verified |
| One method for both targets | `TryCreate` is the creation method. A search of this file for `Architecture`, `ARM64`, and `RuntimeInformation` printed nothing `src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs:55` (`TryCreate`) | Verified |
| Grid | Interactive is 128×96×64. Compact is 64×48×32. Auto follows the hardware bit `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:144` (`Interactive`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:145` (`Compact`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:146` (`hw`) | Verified |
| Creation failure | A buffer exception disposes the device and sets it null. The CPU arrays are then allocated `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:218` (`d3d = null`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:224` (`cpuFA`) | Verified |
| Step choice | A non-null device takes the GPU step. Null takes the managed step `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:471` (`d3d is not null`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:477` (`ExecuteManagedFallbackStepAndHarvest`) | Verified |
| Dispatch | The dispatch pointer returns void. The call does not store an HRESULT `src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs:436` (`ctxVt[41]`) | Verified |
| GPU non-finite values | Resets rho and momentum when either fails the finite test `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2391` (`Finite1`) | Verified |
| CPU non-finite rho | Replaces a non-finite rho with 1 and clamps it. The next line divides `mx` by rho with no finite test on `mx` `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1878` (`float.IsFinite(rho)`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1879` (`mx / rho`) | Verified |
| HUD tag | WARP and the managed path share `CPU preview`, because the tag follows `IsHardwareGpu` `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:1232` (`IsHardwareGpu`) | Verified |
| Axis guard | Rejects an axis outside 16 to 512 `src/CfdWorkbench.Analysis/LiveGpu/WingVoxelizer3D.cs:210` (`nx > 512`) | Verified |
| Population buffers | `popCount` is `nCells * 19`. Two buffers use stride 4. The macro buffer uses stride 16 `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:174` (`popCount`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:177` (`fABuf`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:181` (`fBBuf`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:185` (`macroBuf`) | Verified |
| CLI beside a solve | The proposal says a hardware adapter during a CLI solve is Not recorded, and it lists a lock file as not recommended `docs/proposals/solver-resilience-and-council.md:189` (`Not recorded`) `docs/proposals/solver-resilience-and-council.md:246` (`lock file`) | Verified |

A search of `src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs` for `GetDeviceRemovedReason` printed nothing. A device lost after `TryCreate` returns is not a named path in that file. Construction failure is the null-device path above. What a later lost device does is Not recorded.

A search of `src/CfdWorkbench.Analysis/LiveGpu/*.cs` for `JOIN-HOLD`, `SOLVER-BUSY`, and `lock file` printed nothing. The opened stops are in-process: the confirm path and the `/solve` command. The stop lines do not name a rank count. A solve in another process is Not recorded. Whether WARP creation succeeds on ARM64 is Not recorded. An observed step with a non-finite momentum on the CPU path is Not recorded.

Buffer sizes below are products of the preset and the strides. They are not a measured working set.

| Preset | Product | Confidence |
| --- | --- | --- |
| Interactive populations | `128 * 96 * 64 = 786432` cells. `786432 * 19 * 4 * 2 = 119537664` bytes | Inferred |
| Interactive macro | `786432 * 16 = 12582912` bytes | Inferred |
| Compact populations | `64 * 48 * 32 = 98304` cells. `98304 * 19 * 4 * 2 = 14942208` bytes | Inferred |
| Compact macro | `98304 * 16 = 1572864` bytes | Inferred |

The working set while a multi-rank solve runs in another process is Not recorded.

## What is measured

The step path computes a rate when a step runs and the stopwatch reads more than `1e-7` seconds: `(steps * nCells / 1e6) / computeSec` (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:488` (`lastMlups`)). That is a formula on the frame. This review did not run a step, and it did not find a committed log of that ratio.

| Item | What was opened | Confidence |
| --- | --- | --- |
| Rate formula | Written from the step stopwatch when a step runs `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:488` (`lastMlups`) | Verified |
| Field initializer | `lastMlups` starts at `120` before any timed step `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:126` (`lastMlups`) | Verified |
| Comment on the grid | The grid comment states `~915 MLUPS`. A comment is evidence of the comment `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuContracts.cs:24` (`915`) | Verified |
| Interface comment | The interface comment states `10 ms`. A comment is evidence of the comment `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuContracts.cs:40` (`10 ms`) | Verified |
| Proposal figure | The proposal states `915.3 MLUPS` for one spike write-up. This review does not adopt that figure `docs/proposals/gpu-realtime-flow-visualization.md:93` (`915.3 MLUPS`) | Verified |
| Test print | The hardware check formats adapter, grid, mlups, and frame time to stdout when it runs. The format is not a stored number `tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs:63` (`mlups=`) | Verified |

A search of `*.md`, `*.cs`, `*.json`, and `*.txt` for `SPIKE-GPU-D3D11-LBM` printed only `docs/proposals/gpu-realtime-flow-visualization.md`. No separate capture of that spike was in those roots.

Not recorded, each one a gap a later backlog row can close. This review does not add the row.

- Kinematic viscosity returned by `WaterTable.At(18, 35)`, the simulator's default water query. Operating Reynolds number for a named foil at that query.
- A committed MLUPS or frame-time log from one named step, apart from the proposal prose and the grid comment.
- Behaviour after the device is lost, once `TryCreate` has returned.
- Working-set bytes while a multi-rank solve runs in another process.
- A field of `tauEff` from a real step, and a numeric delta between CPU and GPU coefficients on one foil.
- Whether WARP creation succeeds on ARM64.
- Whether a tick still advances while `confirmingSolve` is set.
- What an exception outside the four-type filter does to a solve.
- Whether a hardware adapter was running during a CLI solve. The proposal already says that is Not recorded.

## What the tests pin

These checks were not executed this turn. The rows are what the source asserts. A "still passes" note is a reading of that assertion. It is not a run with a wrong force.

| Check | What the opened assertion does | Confidence |
| --- | --- | --- |
| `LiveGpu_HardwareAndWarpCreation_ExecutesRealD3Q19StepsWithZeroNaNs` | Factory type, grid 128 or 64, `TotalSteps == 124`, MLUPS above 10 or 0.1, then WARP grid 64 and `TotalSteps == 6`, and a finite frame. The floor is a liveness bound in the test. It does not name a force `tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs:55` (`TotalSteps`) `tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs:56` (`minExpectedMlups`) | Verified |
| `LiveGpu_PositiveLiftSlopeAndCavitationResponse` | On compact, alphas `-2, 0, 3, 6, 8`, `Telemetry.Cl` strictly increases, `Cl(6) > Cl(0)`, `MinCp(6) < MinCp(0)`, and at 28 kn a pocket count and an iso splat. The Cl value is telemetry, not the lattice term `tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs:95` (`alphas`) `tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs:114` (`cls[i]`) `tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs:126` (`CavitationPockets`) | Verified |
| `LiveGpu_HotSwapGeometryAndAlpha_PreservesWakeWithoutReset` | Step counts, geometry-update counts, pause does not advance steps, `ResetFlow` clears the series. No force bound `tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs:175` (`IsPaused`) `tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs:179` (`TotalSteps`) | Verified |
| `LiveGpu_AllFivePresetCollectionsAndSlashVisualizeParser` | Bundle flags, probe and streamline counts, `VortexRibbons.Count == 2`, parser ranges. The ribbon line checks the count. This review did not open the ribbon builder body `tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs:217` (`VortexRibbons.Count`) `tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs:227` (`vDefault.Action`) | Verified |
| `LiveGpu_DeterministicDispose_IdempotentAndRejectsAfterDispose` | Step and hot-swap after dispose throw. No force bound `tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs:301` (`threwStep`) | Verified |
| `LiveGpu_PitchYawAttitudeAnd2DSliceForceVectors` | Pitch changes `EffectiveAlphaDeg` and `Cl` increases. Absolute side force at yaw 12 deg is above 1 N. Root chord exceeds the outboard chord. Lift and drag per metre are positive and the resultant matches the hypotenuse. The side-force line does not read a lattice side force `tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs:366` (`SideForceNewtons`) `tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs:381` (`ChordMeters`) | Verified |
| `StudioLiveGpu_Progression_SeedAnalyzeVisualizeEditAndSolveHandoff` | Real compact options, hardware off. Badge equals `CompactBadgeLabel`. Curves have a Cl series. Geometry updates and steps increase. The solve draft keeps 18 kn. No comparison of Cl to a known value `tests/CfdWorkbench.Desktop.Tests/LiveGpuStudioDesktopTests.cs:118` (`CompactBadgeLabel`) `tests/CfdWorkbench.Desktop.Tests/LiveGpuStudioDesktopTests.cs:179` (`GeometryUpdates`) `tests/CfdWorkbench.Desktop.Tests/LiveGpuStudioDesktopTests.cs:210` (`seededKn`) | Verified |
| `StudioLiveGpu_ResultsHandoff_PreservesSnapshotAndE10ProvenanceBadge` | Real compact options. The controller keeps `LatestLiveGpuFrame`. The results badge is the compact label `tests/CfdWorkbench.Desktop.Tests/LiveGpuStudioDesktopTests.cs:243` (`LatestLiveGpuFrame`) `tests/CfdWorkbench.Desktop.Tests/LiveGpuStudioDesktopTests.cs:262` (`CompactBadgeLabel`) | Verified |
| `StudioLiveGpu_CopyAndStopCleanup_DisposesAndRestoresPreview` | Wraps the real factory. Stop disposes once. The assertion is the dispose count, not a coefficient `tests/CfdWorkbench.Desktop.Tests/LiveGpuStudioDesktopTests.cs:303` (`DisposeTrackingLiveSimulator`) `tests/CfdWorkbench.Desktop.Tests/LiveGpuStudioDesktopTests.cs:346` (`disposeCount`) | Verified |
| `StudioLiveGpu_VisibilityPauseStartFailureAndE10Labels` | A failing fake refuses the start. The override is then cleared and a real start checks the timer, the 38 kn and 15 deg sliders, and the badge text `tests/CfdWorkbench.Desktop.Tests/LiveGpuStudioDesktopTests.cs:386` (`FailingStartLiveSimulator`) `tests/CfdWorkbench.Desktop.Tests/LiveGpuStudioDesktopTests.cs:402` (`LiveGpuSimulatorFactoryOverride = null`) `tests/CfdWorkbench.Desktop.Tests/LiveGpuStudioDesktopTests.cs:406` (`IsLiveGpuTimerRunning`) | Verified |
| `StudioLiveGpu_Slice2DVisualizer_SpanDragAll5ModesForceVectorsAndPitchYawSliders` | Real compact options. Inboard lift per metre exceeds the near-tip value, and lift per metre rises after a pitch change. The comparison is that inequality, not a lattice-only term `tests/CfdWorkbench.Desktop.Tests/LiveGpuStudioDesktopTests.cs:446` (`CompactTestOptions`) `tests/CfdWorkbench.Desktop.Tests/LiveGpuStudioDesktopTests.cs:543` (`LiftPerMeterN`) | Verified |

`AssertFrameAllFinite` requires finite telemetry, including Cl, Cd, MinCp, and the residual. It does not bound them against a known solution (`tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs:399` (`t.Cl`)).

The monotonic Cl check can still pass if the lattice term is wrong, because the printed Cl is the blend in the earlier section and this assertion reads `Telemetry.Cl` only. That reading was not executed. The pocket count can still pass from the panel half of the coloured Cp, or from the peak fallback, for the same reason. The side-force floor can still pass from the algebraic side-force formula. Those three sentences are Inferred. The finite-frame checks pass whenever the numbers are finite. The count checks pass whenever the counts match. The two desktop checks that inject `DisposeTrackingLiveSimulator` or `FailingStartLiveSimulator` do not pin the lattice on those injected calls.

## Findings

Ranked. A row that lists options does not choose one. GV numbers these ids. This review does not edit the backlog.

| id | kind | finding | evidence | smallest remediation | check that can fail | owner | Confidence |
| --- | --- | --- | --- | --- | --- | --- | --- |
| FR-new-LG-1 | issue | Printed Cl is `0.78 * steady + 0.22 * lattice`, then scaled. The weights have no recorded source. FR-206 already lists the options: show the steady estimate, delete the blend, add the word qualitative, record the limits. This review does not choose. | `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:874` (`0.78`) `docs/backlog/forensic-review-rev3.md:76` (`FR-206`) | Leave the options in FR-206. Do not treat that row as done on this base. | A check that the status string is not the blended Cl. Not run here. The current monotonic-Cl check can still pass. | Owner | Verified |
| FR-new-LG-6 | issue | On this base the status line and the HUD print the blended Cl and Cd, and neither badge says qualitative. The section-plot names say preview and do not say the curve is mixed. | `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:854` (`f.Telemetry.Cl`) `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:1239` (`tel.Cl`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuContracts.cs:11` (`TierBadgeLabel`) | Same options as FR-206. A wording change is not a solver change. | The copy check FR-206 names, against this base. Not run here. | Owner | Verified |
| FR-new-LG-2 | issue | Coloured Cp is a half lattice, half panel mix. The force integral uses the unblended lattice Cp. Spanwise local Cl is a further 0.55 / 0.45 mix. A reader can think the colour is the force. | `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:814` (`cpUp`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:838` (`fxLbm`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1469` (`localCl`) | Options: colour the lattice Cp, colour the panel Cp, or label the mix. This review does not choose. | No current check compares coloured Cp to the force Cp. | ST | Verified |
| FR-new-LG-7 | risk | Side force does not use a lattice side force. Most of Cd is the steady estimate plus small additives. Lattice form drag is capped, then scaled by 0.06. Spanwise drag per metre has a 0.25 N/m floor. Sources: none found. | `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:881` (`sideForceN`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:875` (`cdTrans`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1472` (`dragPerM`) | Options: label the formulas as estimates, or stop emitting them. This review does not choose. | `LiveGpu_PitchYawAttitudeAnd2DSliceForceVectors` only requires absolute side force above 1 N. | ST | Verified |
| FR-new-LG-5 | gap | Lattice speed and relaxation do not follow knots, chord, or water. In the rectangular unswept case the chord Reynolds number is 473.6 (interactive) or 236.8 (compact). The tunnel-length Reynolds number is 1799.9 or 899.9. The earlier review's about 10^3 matches the tunnel length, not the chord. Operating Reynolds number at `WaterTable.At(18, 35)` is Not recorded. | `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:18` (`LatticeU0`) `src/CfdWorkbench.Analysis/LiveGpu/WingVoxelizer3D.cs:283` (`0.60 * cRef`) `docs/reviews/forensic-review-rev3.md:235` (`10`) | A backlog row that records one named foil, the nu from that water query, and the operating Re beside these lattice numbers. This review does not add the row. | No current check bounds lattice Re. | ST | Inferred |
| FR-new-LG-3 | gap | The turbulence label says regularized Smagorinsky LES and an immersed SDF wall. The opened collision is BGK plus a Smagorinsky relaxation. The wall is an occupancy test plus link bounce-back. No stored SDF was found on the occupancy line. | `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuContracts.cs:14` (`TurbulenceModelLabel`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2430` (`collided`) `src/CfdWorkbench.Analysis/LiveGpu/WingVoxelizer3D.cs:389` (`isSolid`) | Options: rename the label to the kernel, or change the kernel. This review does not choose. | The preset check expects `TurbulenceModelLabel` verbatim, so a rename fails that check. | ST | Verified |
| FR-new-LG-10 | risk | Cavitation pockets are a threshold on blended Cp (`sigma / 1.25`), with a fallback at 86 percent of the peak. Iso clouds use `sigma / 1.20`. This is not a phase-change model. | `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1501` (`thresholdNegCp`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1508` (`0.86`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1071` (`cavThreshold`) | Options: label the pockets as a screen, or stop drawing them. This review does not choose. | The pocket-count check can pass from the panel half or the 0.86 fallback. | ST | Verified |
| FR-new-LG-11 | gap | Steady Cl interpolates with an unclamped `t` outside the anchors at -4, 0, and +6 deg. Effective alpha spans [-12, 20]. Viscous coupling is off at the -4 anchor. | `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1711` (`alphaDeg / 6.0`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:274` (`effectiveAlpha`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1606` (`includeViscousCoupling: false`) | Options: clamp `t` to the anchor span, or label the values outside it. This review does not choose. | No current check steps past the anchors and compares to the anchor value. | ST | Verified |
| FR-new-LG-4 | gap | CPU field Q and vorticity are the constants 0.12 and 0.20. The GPU field computes Q. If no iso-splat was chosen, two tip splats are planted. The ribbon builder body was not opened, so this row does not say how a ribbon is chosen. | `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2005` (`0.12f`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2654` (`qNorm`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1059` (`splats.Count`) | Options: share one harvest, or label the CPU field as a placeholder. This review does not choose. | `VortexRibbons.Count == 2` does not read Q. | ST | Verified |
| FR-new-LG-9 | gap | The rate formula is on the frame. `lastMlups` starts at 120 and the residual starts at 0.015, before a timed step. The grid comment and the proposal state a throughput figure. No separate spike capture was found. This review does not adopt those figures. | `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:126` (`lastMlups`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuContracts.cs:24` (`915`) `docs/proposals/gpu-realtime-flow-visualization.md:93` (`915.3 MLUPS`) | A committed log of one named step, or delete the initializer so a paused first frame cannot show 120. This review does not choose. | The MLUPS floor is a liveness bound. It does not store a number. | ST | Verified |
| FR-new-LG-16 | gap | The proposal's domain sentence and the voxelizer formula are not the same text. Code uses 0.60 chord upstream of the leading edge, 2.20 chord downstream of the trailing edge, and 1.32 times half-span. | `src/CfdWorkbench.Analysis/LiveGpu/WingVoxelizer3D.cs:283` (`0.60 * cRef`) `src/CfdWorkbench.Analysis/LiveGpu/WingVoxelizer3D.cs:284` (`2.20 * cRef`) `docs/proposals/gpu-realtime-flow-visualization.md:99` (`-0.55c`) | Record both. Do not treat the proposal sentence as the code. | No current check asserts the tunnel extents. | ST | Verified |
| FR-new-LG-8 | gap | Dispatch does not store an HRESULT. A search of the device file for `GetDeviceRemovedReason` printed nothing. The timer catch lists four exception types. A later lost device, and an exception outside those four, are Not recorded. | `src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs:436` (`ctxVt[41]`) `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:423` (`OperationCanceledException`) | Name a lost-device path, or document that none exists. This review does not choose. | No current check removes the device after creation. | ST | Verified |
| FR-new-LG-13 | gap | Studio stops the tier in-process, after the confirm is recorded and before the solve task. A search of the Live GPU sources for a lock file printed nothing. A solve in another process is Not recorded. The proposal lists a lock file as not recommended. | `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:5413` (`StopLiveGpuFlow`) `docs/proposals/solver-resilience-and-council.md:246` (`lock file`) | Options: keep the in-process stop, or a later protocol. This review does not choose. | No current check starts a second process. | Owner | Verified |
| FR-new-LG-14 | gap | The interface default folds pitch into alpha, clamps that to [-8, 18], and does not pass yaw. The registered simulator overrides this. The unregistered fallback uses the default. | `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuContracts.cs:84` (`Math.Clamp`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:273` (`clampedYaw`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuContracts.cs:161` (`HotSwapOperatingState`) | Options: make the default match the simulator, or stop shipping the fallback as an attitude path. This review does not choose. | No current check calls the fallback with a non-zero yaw. | ST | Verified |
| FR-new-LG-15 | gap | `YPlus` is always null. The residual is an RMS of probe density change, clamped, and it starts at 0.015. A reader can treat either as a solver residual or a wall-resolved value. | `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:853` (`YPlus: null`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:767` (`lastResidualRms`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:127` (`lastResidualRms`) | Label both, or stop emitting the residual as if it were a solve residual. This review does not choose. | `AssertFrameAllFinite` only requires the residual to be finite. | ST | Verified |
| FR-new-LG-12 | verification | The six analysis checks and five desktop checks were not executed here. They pin finiteness, step counts, a monotonic blended Cl, a pocket count, structural counts, and UI lifecycle. They do not pin the blend weights, the Cp mix, or equality with a solved value. | `tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs:114` (`cls[i]`) `tests/CfdWorkbench.Desktop.Tests/LiveGpuStudioDesktopTests.cs:386` (`FailingStartLiveSimulator`) | A later check can pin one weight or one unblended Cp sample. This review does not add it. | The current checks stay green if the lattice term is wrong and the numbers stay finite and monotonic. Inferred, not run. | ST | Inferred |

## Pending change

This base does not contain `docs/notes/note-20261229-live-gpu-tier-limits.md`. The note id is not linked above, because it does not resolve here.

Commit `f727c852` on `8w/st-r1-setup-quick-fixes` is not merged. Its subject is `fix(studio): FR-206 Live GPU writes the steady estimate and calls itself qualitative`. The diff adds the word qualitative to both tier labels, copies `aero.ClSteady` and `aero.CdSteady` onto the registered simulator's telemetry, and points the status line and the HUD at a steady-estimate string. The unregistered fallback sets those two fields from `bundle.Cl` and `bundle.Cd`. The `0.78` line in the solver is not in that diff. The files in the stat are `DESIGN.md`, the note and its HTML view, `LiveGpuContracts.cs`, `LiveGpuLbmSimulator.cs`, `StudioContracts.cs`, `StudioCopy.cs`, `StudioWorkspaceView.LiveGpu.cs`, and `StudioWorkspaceView.Performance.cs`.

FR-206 is not done on this base. The pending commit changes words and adds fields. It does not change the blend.

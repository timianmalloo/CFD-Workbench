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
| Lattice | D3Q19 velocities, opposites, and weights `1/3`, `1/18`, `1/36` | Verified |
| Lattice speed | `LatticeU0 = 0.085f`. Rebuild writes `UInfX/Y/Z` from this times angle, not from knots | Verified |
| BGK rate | `LatticeOmegaBgk = 1.93f`, uploaded as `OmegaBgk` | Verified |
| Smagorinsky constant | `LatticeCsSmag = 0.14f` | Verified |
| Equilibrium | `W * rho * (1 + 3*cu + 4.5*cu*cu - 1.5*uu)` on the CPU and in `Feq` | Verified |
| Grids | Auto on a hardware device is `128×96×64`. Compact, and Auto otherwise, is `64×48×32` | Verified |

Citations: `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:33` (`C19X`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:37` (`W19`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:18` (`LatticeU0`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:661` (`uInfX`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:19` (`LatticeOmegaBgk`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:20` (`LatticeCsSmag`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2045` (`3.0f * cu`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2230` (`3.0f * cu`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:144` (`Interactive`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:145` (`Compact`).

The class comment and `TurbulenceModelLabel` say "Regularized Smagorinsky LES". The step does not regularize. Both kernels form the second moment of `f - feq` and use it only inside `tauEff`. The stored population is BGK: `f - omega * (f - feq)`. `tauEff = 0.5 * (tau0 + sqrt(tau0*tau0 + 18*Cs*Cs*piNorm/rho))`, then `omega = 1 / clamp(tauEff, 0.510, 1.95)`.

| Path | Collision line | Confidence |
| --- | --- | --- |
| CPU | `col = fq[q] - omega * (fq[q] - eq[q])` | Verified |
| GPU | `collided = f[q3] - omega * (f[q3] - feqArr[q3])` | Verified |

Citations: `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuContracts.cs:14` (`TurbulenceModelLabel`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1903` (`tauEff`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1909` (`col`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2422` (`tauEff`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2430` (`collided`).

### Relaxation and the conversion to physical units

Knots never enter `LatticeU0` or `OmegaBgk`. Physical dynamic pressure is `q = 0.5 * rho_water * (knots * 0.5144444444444445)^2`. Lattice pressure coefficient is `(rho - 1) / (1.5 * U0 * U0)`.

That denominator matches `(cs^2 * (rho - 1)) / (0.5 * U0^2)` if `cs^2 = 1/3`, because `0.5 / cs^2 = 1.5`. The equilibrium's `3 * cu` is the same `1/cs^2`. This identity is Inferred from those two opened expressions. It is not a recorded check that the harvested coefficient matches a force.

The steady estimate is a different model. `BuildGeometryAeroBasis` solves a product vortex lattice and a panel method at −4°, 0°, and +6°, at 16 knots. Viscous coupling is off at −4°. `EvaluateAeroFromBasis` interpolates Cl in angle and rebuilds Cd. The interpolation fraction `t` is not clamped, and the live effective angle runs from −12° to +20°, so angles outside [−4°, +6°] are an extrapolation. Per-station operating Reynolds number is `speedMps * chord / water.Nu`. That value is not written back into `OmegaBgk`.

| Step | Line | Confidence |
| --- | --- | --- |
| Dynamic pressure | `q = 0.5 * currentWater.Rho * speedMps * speedMps` | Verified |
| Lattice Cp denominator | `cpDenom = 1.5f * LatticeU0 * LatticeU0` and the same in the harvest kernel | Verified |
| Anchors | −4° with `includeViscousCoupling: false`, 0° and +6° with it true, reference 16 knots | Verified |
| Extrapolation | `t = alphaDeg / 6.0` when `alphaDeg >= 0`, with no clamp | Verified |
| Operating Re | `speedMps * chord / water.Nu`, floored at 25,000 | Verified |
| Effective angle clamp | `Math.Clamp(currentAlphaDeg + currentPitchDeg, -12.0, 20.0)` | Verified |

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
| Solid cell | Rest equilibrium, velocity 0, density 1 | Verified |
| Newly uncovered cell (`mask & 3 == 2`) | One step filled from face-neighbor fluid, then the bit is cleared | Verified |
| `x = 0` and the four side faces | Freestream equilibrium at `UInf`. The GPU comment says "slip-free". The assignment is a Dirichlet state, not a slip wall | Verified |
| Last six `x` cells | Sponge `0.35 * (ix - (nx - 6)) / 6` toward freestream equilibrium | Verified |
| Fluid cell whose source is solid | Opposite population (link bounce-back) | Verified |
| Lattice speed cap | If `|u| > 0.23`, scale to 0.23 | Verified |
| Density cap | `rho` clamped to `[0.78, 1.30]` | Verified |

Citations: `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1821` (`CpuFeq`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2311` (`Feq`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1853` (`ix == 0`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2362` (`id.x == 0u`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1905` (`sponge`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2425` (`sponge`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1869` (`Opp19`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2384` (`OPP19`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1881` (`0.23f`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1878` (`0.78f`).

Operating-point clamps, separate from the lattice: speed to `[4, 45]` knots, with a non-finite or `<= 1` input replaced by 16 first; geometric angle `[−8, 18]`; pitch `[−12, 12]`; yaw `[−20, 20]`; effective angle `[−12, 20]`. Depth used for `sigma` is clamped to `[0.05, 5]` m, defaulting through 0.45 m. Citations: `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:270` (`clampedSpeed`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:726` (`depthM`).

The lattice force uses the unblended lattice Cp, not the coloured Cp. `fx` and `fz` sum `-q * cpLbm * n * area` on upper and lower samples, then rotate into lift and drag directions. `clLbmRaw` divides that lift by `max(1, q*S)` and clamps to `[−1.8, 1.8]`. Citations: `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:838` (`fxLbm`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:873` (`clLbmRaw`).

### Do the CPU and GPU paths do the same thing?

The collide-stream step is the same algorithm: same equilibrium, same BGK-plus-Smagorinsky formula, same outer faces, same bounce-back, same sponge, same 0.23 speed cap, same density cap. Three harvest and safety differences are in the opened lines.

| Difference | CPU | GPU | Confidence |
| --- | --- | --- | --- |
| Non-finite momentum | Only non-finite `rho` is replaced, by 1, before `u = mom/rho` | Non-finite `rho` or momentum is replaced by freestream | Verified |
| Heal | Averages stored macro velocity. No extra 0.23 cap on the neighbors | Rebuilds each neighbor from populations and caps each at 0.23 before the average | Verified |
| Surface probe if only the near sample is fluid | Falls through to freestream. No `4*h` sample | Uses the near sample. If both fail, samples at `4*h`, then freestream | Verified |
| Field Q and vorticity | Writes the constants `0.12` and `0.20` | Computes `Q` and vorticity from velocity differences | Verified |

Citations: `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1878` (`float.IsFinite(rho)`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2391` (`Finite1`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1843` (`rAvg`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2344` (`0.23f`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1977` (`mNear.W`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2569` (`mNear.w`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2005` (`0.12f`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2651` (`qCrit`).

When both near and far surface samples are fluid, both paths blend velocity `0.55/0.45` and density `0.65/0.35` at `1.65*h` and `2.80*h`. Citations: `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:1978` (`0.55f`), `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2561` (`0.55f`).

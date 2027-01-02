---
id: design-m3-one-mesh
title: "One accepted wing mesh for OpenFOAM and SU2"
type: design
status: proposed
owner: "M3"
phase: "Wave 9 · conditional review"
tags: [mesh, openfoam, su2, fr-377]
links:
  - { to: forensic-review-rev5-backlog, rel: implements }
  - { to: forensic-review-rev3-backlog, rel: relates-to }
  - { to: design-cfd-run-pipeline, rel: refines }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: relates-to }
  - { to: proposal-mesh-strategy-openfoam-su2, rel: depends-on }
  - { to: proof-su2-wing-mesh, rel: depends-on }
  - { to: proof-su2-wing-run, rel: depends-on }
review-by: "2027-02-01"
summary: "FR-377 needs an Owner ruling and three numerical checks before code. Only a product launch receipt ties SU2 results to the accepted mesh."
---

# One accepted wing mesh for both solvers

**FR-377 · Conditional go.** Both solvers share nodes. Cells and schemes differ. Neither has quantified grid uncertainty. Agreement cannot validate forces.

**Owner decision open.** Amend [ADR-0014 §5](../adr/0014-openfoam-wsl2-windows-nvidia.md#L55-L56) for SU2 wing runs? I recommend opt-in only. Keep OpenFOAM primary. The [pipeline](../../src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs#L321-L328) refuses SU2 until then. Under that ruling it would direct [LocalCfdRunSubstrate](../../src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs#L195-L198) to start SU2 for CLI and Studio.

**Before code**, require the ruling and three passes. Stop and report conversion faults. The [example wing](../proof/su2-wing-run/README.md) gave 38.318 and 38.316 m³ (6 and 8 ranks) against 38.186.

| check | expected | seen | verdict |
|---|---|---|---|
| `-nan` | Run one iteration on a plain box, the 75,716-node section and a small converted wing. Explain the first bad edge using its cosine, normal length, marker and split. | | Pending |
| +0.35% | Explain excess volume. Sum signed and absolute sub-volumes offline by element type and split or native parent. | | Pending |
| Ranks | Compare 1, 2, 6 and 8 ranks on the small wing to its offline absolute sum. Match one rank to printed precision. Name each difference’s cause. | | Pending |

Nonfinite values fail the record. Exempt only orthogonality `-nan` if proved harmless.

**M3 covers [FR-246 and FR-290](../backlog/forensic-review-rev3.md).** CLI and Studio default by wing class. Before staging, require `--experiment` for Gmsh (unsuitable for wings), cfMesh or snappy. Name the structured route. Test both paths. SU2 emit, run and harvest must honour `--mesher` in `cfdw-case.json` or refuse with a code before writing.

**FR-304 open.** Refuse SU2 sections. [Four red tests first](../proof/su2-wing-run/wing.cfg.in) for x–z inflow, halving planform area once, SA’s `FREESTREAM_NU_FACTOR` and no `YPLUS`. [Su2CaseEmitter](../../src/CfdWorkbench.Core/CfdRun/Su2CaseEmitter.cs#L28-L63) omits mesh file and numerical scheme. Specify `wing.su2` and the tested schemes. Change [harvest](../../src/CfdWorkbench.Analysis/CfdRun/CfdOutputHarvester.cs#L192-L193) from CMz to CMy for wing pitch.

**Before start**, CLI and Studio say “Solve time unknown”. [Tapered conversion](../proof/su2-wing-mesh/README.md#full-tapered-result) took 444 s and peaked at 0.91 GB. The [example](../proof/su2-wing-run/runs/2027-01-01/ranks-8/run.json) used a 78 GiB host. 16 GB was never tested. Eight ranks over 50 iterations peaked at 31.5 GiB sampled, counting shared pages repeatedly.

Estimate memory at 6.7 KiB/node (unvalidated). Check host and guest before start and again with exact nodes before conversion. If memory is short or unknown, pause and offer a larger machine or cancellation. Log stage times and peaks.

**MeshGate.** Keep 57 faithful wings node for node and 0.04 mm rounding local to a run. Freeze and gate the undecomposed polyMesh. Even without checkpoints, both append-only records keep foil and mesher revisions, route, gate version and verdict, recipe MeshHash and file PolyMeshHash. Solver pins and run keys differ.

**Before solving**, reopen the SU2 conversion. Verify exact nodes, matching faces, outward markers, orientation, positive signed volumes and relative volume and wetted area errors ≤ 1e−6. Publish only on success, atomically, with converter revision, split parent count including neighbours and SHA-256.

**Proof of use.** Only a product launch receipt ties results to the mesh the process read. Hash it before and after the run. Both hashes must match the approved one. Recheck on resume and harvest. Test source and SU2 swaps separately. Reject both. Keep old records readable. Remesh and recheck stale or missing identities.

`history.csv` names no mesh. Without a receipt, show **mesh not proven** beside every result, including cases emitted, run by hand and harvested.

**Stop rule.** Disable the emitter’s early Cauchy stop (`CONV_FIELD`). Replace [HarvestSu2’s product test](../../src/CfdWorkbench.Analysis/CfdRun/CfdOutputHarvester.cs#L238-L248) with the [SU2 stop rule](../proof/su2-wing-run/stop.py). First write a failing test. A history passing the product test but failing SU2’s rule must never read “converged”. Require contiguous history and four adjacent 200-row windows passing lift and drag bands and drift at both 3,999 and 4,000. A pass says only “forces settled”.

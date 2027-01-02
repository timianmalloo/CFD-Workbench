---
id: proof-su2-build
title: "SU2 8.5.0: clean Linux build experiment on both processors"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: experiment
tags: [su2, linux, x64, arm64, mpi, build]
links:
  - { to: design-m3-one-mesh-slices, rel: implements }
  - { to: proof-su2-stage0, rel: depends-on }
  - { to: proof-su2-wing-run, rel: relates-to }
review-by: "2027-02-01"
summary: "Pinned clean Ubuntu builds, a non-root eight-rank SU2 smoke, and a byte comparison: green on x64 and ARM64; no qualification is claimed."
---

# SU2 8.5.0 Linux build experiment

**What is proven (GitHub run 53244405770, commit a535b0c27, 2027-01-02 UTC).** The recipe builds on clean Ubuntu 24.04 for both processors, twice each, and the two archives of a processor are equal byte for byte. Eight ranks run as ONE solver, as an ordinary user.

| | x86_64 | aarch64 |
|---|---|---|
| Archive SHA-256 | 184982760564fa74c01c8f4adebc46b8a3daf35ce49aa2261bc6118805579acf | 200303211f1d16c3f68af2f223ce722ed60cadcdecc5ba941b64d4d7c60f7245 |
| SU2_CFD SHA-256 | 438af3016ce0d2ddd9a40478bade834b11396474c58c03b6dec6fdcde1c61171 | b98e1d86fe8600e6df7936c708222869ace4459b19305bda1ff1a8192b87812b |
| Build, 4-core machine | 599 s and 577 s | 385 s and 356 s |
| Archive | 26.5 MB | 24.4 MB |
| Lift at iteration 20, 8 ranks | 0.2997009949 | 0.2997009949 |

**What is not proven.** The lift lies 0.0080 (2.6 %) below SU2's own figure for two ranks, 0.307738, at an iteration where the case has not converged. The tolerance of 0.01 was our choice, so this shows that the program runs, not that its answer is right; whether the number of ranks explains the gap was not measured. These hashes are no product pins until they are reviewed. Nothing was handed out.

The earlier [ARM64 stage 0](../su2-stage0/README.md) built SU2 with AD and ran adjoints; the [wing run](../su2-wing-run/README.md) used that scratch build. Neither establishes this recipe, these hashes, repeatability or qualification. No product code changes.

## Method

On clean Ubuntu 24.04, run from the checkout (use a different absolute work directory for each build):

```bash
bash docs/proof/su2-build/build.sh /tmp/su2-build-1
bash docs/proof/su2-build/smoke.sh /tmp/su2-build-1
bash docs/proof/su2-build/build.sh /tmp/su2-build-2
cmp /tmp/su2-build-1/su2-8.5.0-$(uname -m).tar.gz /tmp/su2-build-2/su2-8.5.0-$(uname -m).tar.gz
```

`build.sh` installs explicitly pinned Ubuntu packages (including GCC 13 and Open MPI 4.1.6), fetches SU2 commit `12eb826f049ef7f67df974dfcb44cf36ee07c0f8`, checks recursive submodule status, and fetches only the NACA0012 case from `su2code/TestCases` commit `790c80ec5b543487b5f8ecf8bb0f0e4d2cc67f3f`. It configures MPI explicitly and uses the architecture baseline, then installs with `DESTDIR` under `/opt/cfdw/su2-8.5.0`. The archive contains that relative prefix; names are sorted, metadata time is fixed, owner/group are 0, and gzip has no original name/time. `build.json` records processor, compilers, MPI, packages, archive and `SU2_CFD` SHA-256, seconds and bytes. Separate work directories are deliberately used; compiler path mappings normalize them. The workflow compares archives independently per processor, not between processors.

`smoke.sh` refuses UID 0, verifies the archive and case hashes, rejects archive links/escaping paths, extracts only into an owned temporary directory, and uses a fresh 0700 HOME outside the case. It runs SU2's inviscid NACA0012 regression at eight ranks, with `--oversubscribe` if fewer than eight logical CPUs are visible (reported in the log). It requires exactly one performance summary, `Cores: 8`, exactly one `Exit Success (SU2_CFD)`, and finite, contiguous `Inner_Iter` 0–20 with a last-row `CL`. The upstream two-rank reference is `0.307738` at iteration 20; the provisional absolute comparison tolerance is `0.01` because an independent eight-rank reference is not yet available. `smoke.json` records the scalar and that distinction. The temporary extraction, HOME and case are removed on exit; pre-existing inputs, build outputs and the JSON are left alone. No global `/opt` installation, account creation or shared OpenFOAM changes are made.

The [workflow](../../../.github/workflows/su2-build.yml) runs only for pushes to `rehearsal/su2-build*`, as separate `ubuntu-24.04` and `ubuntu-24.04-arm` jobs, with a 90-minute limit each. It prints both JSON files and the second build's JSON, and exits nonzero if archives differ. No archive, binary or artifact is uploaded anywhere. The archive is not distributed: the LGPL 2.1-or-later notice and corresponding source/build-script distribution duties are still open. The product's catalogue, runtime qualification and protected `/opt` installation are not changed; compatibility with the product's own Linux and a reviewed independent eight-rank reference remain unproven.

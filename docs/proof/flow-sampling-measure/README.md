---
id: proof-flow-sampling-measure
title: "The velocity sampling step after a converged wing run, measured alone"
type: proof-pack
status: active
owner: "@t4b-flow-sampling"
phase: CLI + solver end-to-end wave, track T4b
tags: [openfoam, 3d-wing, flow-field, streamlines, retention, measurement]
links:
  - { to: proof-fr077-speed-range, rel: depends-on }
review-by: "2027-03-15"
summary: >-
  The product's sampling step on a copy of run 8c31ebd5, alone under the solver lease: 14.1 min on 16 ranks, 469 MB peak
  process memory, 40 MB of raw sample, a 0.64 MB flow bundle; the "about two hours a point" copy stands.
---

# The velocity sampling step, measured alone

**Result first.** On 2026-12-16 the product's own sampling step ran alone on a copy of the converged 30-knot wing run 8c31ebd5
(5 690 234 cells, reconstructed time 936, 16 ranks). It took **14.1 min**, used **469 MB** in its largest process, and grew the case
folder by **40 MB** (the raw sample). The flow bundle traced from it is **0.64 MB**, with 24 streamlines and 2 tip cores, in 1.8 s.
Nothing else ran on the machine: the solver lease was held for the run, and no solver process was alive when it started.

| Quantity | Measured | T4's earlier figure (shared machine) |
|---|---|---|
| Wall time of the sampling step | 14.1 min (16 ranks, `simpleFoam -postProcess -parallel`) | about 12 min (serial `postProcess`) |
| Largest process's peak memory (GNU time) | 468.5 MB | |
| Case folder before, at its peak | 4 533.9 MB, 4 573.5 MB | |
| Peak disk growth = raw sample (`postProcessing/flowField/936`) | 39.6 MB (`near_U.xy` 20.4 MB, `tip_U.xy` 21.1 MB) | "4.2 GB" |
| Reduced flow bundle (`flow/<id>.cfdflow.json`) | 0.64 MB of the 35 MB cap | 0.64 MB |
| Reduction (extract and write) | 1.8 s | |

**How the earlier figures compare.** The 4.2 GB does not recur as disk: the step adds only its 40 MB sample. The case folder itself is
4.5 GB, so that is the likely source of the figure (inferred; T4's note is not in the repo). The parallel step took 2 min longer
than T4's serial run. That run was on a shared machine, so the two times are not a like-for-like comparison of serial and
parallel. A serial run measured alone would settle which is faster; it was not measured.

**What else the run showed.**
- The solve's logs (`log.mpirun`, `log.decomposePar`, `log.reconstructPar` and the rest) are byte-identical after the step. Its
  own log is `log.flowFieldSample`.
- No other function object wrote a new time. With `-dict`, only the sampling ran. `postProcessing` gained `flowField/936` alone.
- The dictionary the product writes (`FlowFieldSampling`) is the same, line for line, as the one `cases/tools/flow-field-sample.py`
  wrote for this wall sample before that script was removed. The only difference is line endings: the script on Windows wrote CRLF.
- Retention lists `postProcessing/flowField` as a heavy directory. The `flow` folder holds the bundle only.

**The "about two hours a point" copy (COPY-1105, also COPY-1061, COPY-1076, `COPY-STU-SOLVE-STARTED`).** The solves on record take
1 h 36 min to 2 h 31 min (docs/proof/fr077-speed-range: 1 h 36 min to 2 h 6 min for the example wing; 2 h 31 min for the tapered
30-knot run on a shared machine). T5's a8k10 run took 2 h 51 min for 1138 iterations. With 14 min of sampling and 2 s of reduction
added, a point takes about 1 h 50 min to 2 h 45 min. That is still "about two hours", so the copy does not change.

## Reproduce

After a Release build, with the solver lease free:

```bash
bash docs/proof/flow-sampling-measure/measure.sh <run 8c31ebd5's case folder>
```

The script copies the case into `.tmp-cfd/m8c31/case` (the original is only read). It holds the solver lease while it runs and
starts the Analysis check `FlowSample_Live_Run8c31ebd5_TimeDiskAndReducedBundle`. That check prints the `MEASURE` line:

```
MEASURE FlowSample_Run8c31ebd5 time 936 ranks 16 wall 14.13 min (step 14.13 min) peak-rss 468.5 MB case 4533.9 MB peak 4573.5 MB growth 39.6 MB raw-sample 39.6 MB bundle 0.64 MB reduce 1.8 s streamlines 24 cores 2
```

Peak disk is the case folder's size, polled once a second during the step. The peak memory is GNU time's `ru_maxrss` for the
launched tree, which is the largest single process, not the sum over the 16 ranks.

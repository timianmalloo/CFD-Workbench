---
id: proof-gpu-wing-goal-seeking-seams
title: "Cross-Machine Seams - Multi-Section 3D Wing Strategy and CLI Goal-Seeking"
type: decision-note
status: proposed
owner: "@neon-foil-coord"
phase: specification — cross-machine seam contract (x64-gpu -> arm64)
tags: [seams, coordination, arm64, x64, studio, hydrofoil, wing-goal-seeking]
links:
  - { to: spec-ai-multi-section-wing-goal-seeking, rel: documents }
  - { to: proof-gpu-wing-goal-seeking-decisions, rel: depends-on }
  - { to: coordination-second-machine-gpu, rel: depends-on }
review-by: "2027-06-17"
summary: >-
  Records the explicit cross-machine seam requests between x64-gpu (gpu/foil-design-optimization-proposal)
  and arm64 (Wave 2 Studio / CfdRun / rulings.md), ensuring zero edits to arm64-owned files while
  defining the exact WingGoalSeekReport DTO and /wing slash-command binding contract for Part C Studio UI.
---

# Cross-Machine Seams — Multi-Section 3D Wing Strategy & CLI Goal-Seeking

- **Branch (`x64-gpu`):** `gpu/foil-design-optimization-proposal`
- **Governing Contract:** [`docs/coordination/second-machine-gpu.md`](../../coordination/second-machine-gpu.md) and Owner ruling [`D-W6`](decisions.md)
- **Active Protected Path Fence (Zero Edits from `x64-gpu`):**
  - `src/CfdWorkbench.Desktop/Studio/**` and `StudioWorkspaceView*` (`W2-S`)
  - `src/CfdWorkbench.Analysis/CfdRun/**` (`W2-R1`, `W2-S`)
  - `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs`, `TypedCaseModel.cs`, structured wing mesher (`FR-082`, `FR-086`)
  - `src/CfdWorkbench.Analysis/RunSetupRefusals.cs`, `RunsFolderSetting.cs` (`W2-R2`)
  - `docs/notes/rulings.md` (numbered exclusively by `arm64`)

## Seam 1 — Desktop Studio Part C Visual Integration (`x64-gpu -> arm64`)

| Field | Detail |
|---|---|
| **Seam ID** | `SEAM-WING-01` |
| **Requested Files (Owned by `arm64`)** | `src/CfdWorkbench.Desktop/Studio/**`, `StudioWorkspaceView*` |
| **Why Deferred from `x64-gpu`** | Active Wave-2 Studio work (`W2-S`) owns these files on `arm64`; touching them from `x64-gpu` would create merge contention forbidden by `second-machine-gpu.md`. |
| **Zero-Rework Binding Contract Delivered by `x64-gpu`** | Pure Core + Analysis DTOs and deterministic services in `CfdWorkbench.Core.WingDesign` and `CfdWorkbench.Analysis.WingDesign`: `WingDesignBrief`, `WingStrategyReport`, `WingGoalSeekReport`, `WingCandidateSummary` (including exact `FoilDslBytes` / `Blake3` hash, `StationScreenResult[]`, `Tier2ProxyMetrics`, `ExploitationCheckReport`, `RuleCitation[]`, and `Lab01CopyLint`-checked plain-English rationales), plus `cfd-workbench wing brief|strategize|goal-seek|explain --json`. |
| **Studio Slash-Command Alignment** | Studio wires `/wing brief`, `/wing strategize`, `/wing goal-seek`, and `/wing explain` 1-to-1 to the same Core/Analysis services and binds `WingGoalSeekReport` into the Part C Pareto table, spanwise plots (`c(η)`, `z(η)`, `Re(η)`, `-Cp_min(η)` vs `σ(η)`), and 1-step Undo candidate promotion into `AuthoringSession`. |
| **Status** | `Open — notified to arm64 via docs/coordination/xmsg.jsonl` |

## Seam 2 — Global Ruling Numbering & `main` Admission (`x64-gpu -> arm64`)

| Field | Detail |
|---|---|
| **Seam ID** | `SEAM-WING-02` |
| **Requested Files (Owned by `arm64`)** | `docs/notes/rulings.md`, `main` branch (`conductor-join.py`) |
| **Why Deferred from `x64-gpu`** | `arm64` alone assigns global ruling numbers and moves `main`. Local Owner rulings `D-W1`–`D-W6` live in [`decisions.md`](decisions.md) until `arm64` joins the branch and mints the global ruling number(s). |
| **ID Ranges Claimed by `x64-gpu`** | `FR-145..159`, `COPY-1450..1499`, defect classes `GPU-WING-*` (zero overlap with `arm64` `FR-122..139` / `COPY-1250..1329` or `gpu/solver-time` `FR-140..144` / `COPY-1400..1449`). |
| **Status** | `Open — notified to arm64 via docs/coordination/xmsg.jsonl` |

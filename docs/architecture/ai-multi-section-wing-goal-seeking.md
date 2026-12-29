---
id: architecture-ai-multi-section-wing-goal-seeking
title: "Architecture — Hybrid Knowledge-Grounded Multi-Section 3D Wing Strategy and CLI Goal-Seeking"
type: architecture
status: draft
owner: "@neon-foil-coord"
phase: architecture — /define-architecture (Option C Hybrid)
tags: [architecture, hydrofoil, multi-section, optimization, loa, ddd, foildsl, cli, studio]
links:
  - { to: spec-ai-multi-section-wing-goal-seeking, rel: implements }
  - { to: adr-0018-hybrid-multi-section-wing-strategy-and-goal-seeking, rel: depends-on }
  - { to: architecture-application, rel: refines }
  - { to: architecture-cfd-studio, rel: relates-to }
  - { to: adr-foildsl-authority, rel: depends-on }
  - { to: adr-0017-tier1-coupled-composite-beam-stiffness-sizing, rel: depends-on }
  - { to: proof-gpu-wing-goal-seeking-decisions, rel: depends-on }
  - { to: proof-gpu-wing-goal-seeking-seams, rel: documents }
review-by: "2027-06-17"
summary: >-
  Top-level architecture for Option C (Hybrid Knowledge-Grounded Multi-Section 3D Wing Strategy &
  CLI Goal-Seeking): pure-managed in-process .NET 10 modular slice (Core.WingDesign,
  Analysis.WingDesign, Cli WingGoalSeekVerb) under LOA Archetype C + E + D, with cancellable
  per-section derived CatalogSectionEnvelope caching, inner-loop stiffness/trim/exploitation-gated
  Tier-2 search, concrete AssistantService BYOK integration, hardened CLI I/O, and vertical
  delivery phasing starting with a real Phase-1 wing brief CLI walking skeleton.
review-suggested:
  - { by: adr-foildsl-authority, on: 2026-12-29, reason: "Amendment 1 and acceptance (Ruling 385): the envelope extension, the FoilDSL versions and the delivery text follow the code." }
---

# Architecture: Hybrid Knowledge-Grounded Multi-Section 3D Wing Strategy & CLI Goal-Seeking

- **Status:** Draft (Round-2 update clearing all 11 Carbon Architect Council findings)
- **Tier:** T2
- **Driving Spec:** [`../specs/ai-multi-section-wing-goal-seeking.md`](../specs/ai-multi-section-wing-goal-seeking.md) (`FR-145`–`FR-152`, `UX-W1`–`UX-W4`, Part C `SEAM-WING-01`)
- **Load-Bearing ADR:** [`ADR-0018`](../adr/0018-hybrid-multi-section-wing-strategy-and-goal-seeking.md)
- **Companion HTML view:** [ai-multi-section-wing-goal-seeking.html](ai-multi-section-wing-goal-seeking.html)
- **Date / Authors:** Local Coordinator (`Neon`) · Enterprise Architect · Data & Persistence Architect · Security & Identity Architect · SRE · Hydrofoil Hydrodynamicist · 2026-12-17

---

## 1. System Dynamics Sketch (Meadows) & Architectural Boundary

### Stocks, Flows, Feedback Loops & Delays
- **Stocks (what accumulates):**
  1. Embedded immutable dimensions: `CatalogData/catalog.tsv` + `.dat` resources (including 3 clean-room `cfdw-cst/1` entries) and `DesignPrincipleRulebook` (`20` versioned `K3D-*` rules).
  2. In-memory per-section derived cache: `ConcurrentDictionary<EnvelopeCacheKey, CatalogSectionEnvelope>` (`DM7`/`DM11`, cancellable-safe, defensive immutable arrays per `DATA-F`).
  3. Immutable schema-discriminated fact documents (`schemaVersion: 1`, `artifactKind`): `WingDesignBrief`, `WingStrategyReport`, and `WingGoalSeekReport` carrying reconstructible `<= 1,024 B` `FoilDslBase64Chunks` + `SourceBlake3` + `SurfaceHash` (`DATA-E`, zero second geometry store).
  4. Authoritative project geometry (external to this context): `AuthoringSession` (`FoilDSL 4.3` — sole geometric truth, `ADR-0002`).
- **Flows:**
  1. `Brief Flow` (`<= 250 ms`): CLI flags / discipline preset → `WingBriefCompiler` → ITTC 15 °C seawater operating points `(q, σ, CL_req, Re_root, Re_tip)` + `Re`-bracket advisories.
  2. `Strategy Flow` (`<= 2.0 s`): `WingDesignBrief` + `DesignPrincipleRulebook` + `CatalogEnvelopeEvaluator` → `OfflineWingStrategist` (T1 default) or explicit opt-in `ByokWingStrategist` (T2 directly through concrete `AssistantService`) → `MultiSectionRecipeSeeder` → 2–4 geometry-checked `FoilDSL 4.3` `WingArchetypeProposal`s (`Geometry.Assess` + `ManufacturingFloorCheck` + `Lab01CopyLint`).
  3. `Goal-Seek Flow` (`<= 30 s` for `8` evals/archetype × `2` archetypes on `>= 4` CPU cores, Release): Proposals → **Tier-1** `Tier1StationScreener` (sharing `Section2dEvaluator` with `CatalogEnvelopeEvaluator`, `DM7`) → **Tier-2** `MultiFidelityGoalSeeker` (partitioned global `--wall-budget-s` stopwatch + linked `CancellationTokenSource`, deterministic per-archetype seeds `(Seed, ArchetypeIndex)`, `<= Math.Max(1, ProcessorCount / 2)` worker cap, inner LHS + Hooke–Jeeves driving `FoilSource.PatchControlValues` + `ProductWingMethod` + `FindAlpha` + `Cavitation.ScreenWing` + `StiffnessSizingEngine` + `Tier2ProxyCalculator` + `ExploitationGuard` on every move) → Cross-archetype Pareto ranking over absolute `WeightedDragN` (+ optional `ΔD_trim`), `V_crit_kn`, and deterministic tie-break `(WeightedDragN, -V_crit_kn, SurfaceHash, Slug)` → `WingGoalSeekReport`.
- **Feedback Loops & Delays:**
  - *Inner Tier-2 loop (`~0.3–1.5 s/eval` CPU):* Every inner LHS/Hooke–Jeeves step checks `StiffnessSizingEngine` (when `--unfreeze-thickness` is active), `ΔD_trim`, separate `Ncrit={2,4}` drag range, and `ExploitationGuard` (`confidence < 0.50`, `Ncrit` spread `> 12%`, `Cl_tip(V_max) < 0`) so infeasible or exploiting steps never win the search.
  - *Global budget & cancellation circuit breaker:* One monotonic `Stopwatch` + linked `CancellationTokenSource` partitions `--wall-budget-s` cleanly across archetypes without `2–3×` overrun, and `CancellationToken` exits within `<= 2 s` (`exit 130`).
- **High-Leverage Structural Boundary:** Pure zero-I/O `Core.WingDesign` (`STORE-SUBSET`, zero `ArchitectureTests` forbidden method prefixes) separated from `Analysis.WingDesign` (solvers, `AssistantService`, telemetry) and `Cli` (`WingGoalSeekVerb` hardened I/O), touching **zero** `arm64` Wave-2 paths (`D-W6`).

---

## 2. Component Architecture & File Ownership Map

```mermaid
flowchart LR
    subgraph CLI["CfdWorkbench.Cli (Hardened File I/O)"]
        Verb["WingGoalSeekVerb\nwing brief | strategize | goal-seek | explain"]
        IO["UserFile.OpenRead (<=4 MiB + Reparse Check)\nAtomic Temp-Flush-Rename (IO-A) + LEX-D Slug"]
    end

    subgraph CORE["CfdWorkbench.Core (Zero-I/O STORE-SUBSET)"]
        Cat["Catalog + CatalogGenerators\n(+3 clean-room cfdw-cst/1 + .dat + catalog.tsv)"]
        Rules["DesignPrincipleRulebook\n(20 K3D-* rules + confidence)"]
        Brief["WingBriefCompiler\n(ITTC 15C q, sigma, CL, Re)"]
        Seeder["MultiSectionRecipeSeeder\n(3/4-station FoilDSL 4.3, dedup profiles, TE/spar check)"]
        AsstC["Core.Assistant (WingStrategy ProposalKind\nacross 4 contract files; V3 eval count intact)"]
        Stiff["StiffnessSizingEngine (Reused ADR-0017)"]
        Lint["Lab01CopyLint + FoilSource + Geometry.Assess"]
    end

    subgraph ANALYSIS["CfdWorkbench.Analysis (Solvers, Telemetry & BYOK)"]
        Sec2D["Section2dEvaluator (Shared DM7 Helper)\nNeuralFoil Ncrit={2,4} + PanelMethod alpha 0..6"]
        Env["CatalogEnvelopeEvaluator\n(ConcurrentDictionary<EnvelopeCacheKey, ...>)"]
        Strat["OfflineWingStrategist (T1)\n+ ByokWingStrategist (T2 via concrete AssistantService)"]
        T1["Tier1StationScreener (uses Section2dEvaluator)"]
        T2["MultiFidelityGoalSeeker\n(Inner LHS/HJ + ProductWingMethod + Stiffness +\nTier2ProxyCalculator + ExploitationGuard + Meter/Activity)"]
    end

    subgraph SEAM["SEAM-WING-01 (arm64 Wave-2 Fenced)"]
        Studio["Desktop Studio UI (Deferred)\nReconstructs & verifies FoilDslBase64Chunks"]
    end

    Verb --> IO
    Verb --> Brief
    Verb --> Strat
    Verb --> T2
    Strat --> Rules
    Strat --> Env
    Strat --> Seeder
    Strat --> AsstC
    Strat --> Lint
    Env --> Sec2D
    T1 --> Sec2D
    Env --> Cat
    Seeder --> Cat
    Seeder --> Lint
    T2 --> T1
    T2 --> Stiff
    T2 -. "WingGoalSeekReport DTO" .-> Studio
```

### Exact File Ownership Map (Zero Forbidden `arm64` Paths)

| Layer | Owned Files | Key Architectural & Test Invariants |
|---|---|---|
| **Core (`STORE-SUBSET` zero-I/O)** | `src/CfdWorkbench.Core/CatalogGenerators.cs`, `src/CfdWorkbench.Core/CatalogData/catalog.tsv`, `src/CfdWorkbench.Core/CatalogData/{cfdw-speed-082,cfdw-glide-root-115,cfdw-tip-ramp-084}.dat`, `src/CfdWorkbench.Core/WingDesign/{WingBriefModels.cs,WingBriefCompiler.cs,DesignPrincipleRulebook.cs,MultiSectionWingModels.cs,MultiSectionRecipeSeeder.cs,WingReportModels.cs}`, `src/CfdWorkbench.Core/Assistant/{AssistantContracts.cs,AssistantResponseContract.cs,AssistantValidators.cs,AssistantContractInventory.cs}` | All 3 new `Gen` entries ship embedded `.dat` resources matching `catalog.tsv` SHA-256 (`Catalog.cs:106–118`); zero C-runtime trig/log (Ruling 156); zero `Math.Pow` (Ruling 157); `MultiSectionRecipeSeeder` deduplicates `profiles {}` blocks (`FoilSource.cs:1976–1988`); **zero** `Begin*`/`Update*`/`Apply*`/`Cancel`/`Undo`/`Redo`/`ProfileAt` method names called by `Analysis` (`ArchitectureTests.cs:13–35`); `WingStrategy` registered in all 4 `Core.Assistant` files while preserving `AssistantEvalSuite` `V3` item count; `WingDesignTests.cs` carries zero `SENSITIVE` I/O/env tokens (`store_subset.py:33–67`). |
| **Analysis (Solvers, BYOK & Telemetry)** | `src/CfdWorkbench.Analysis/WingDesign/{Section2dEvaluator.cs,CatalogEnvelopeEvaluator.cs,OfflineWingStrategist.cs,ByokWingStrategist.cs,Tier1StationScreener.cs,Tier2ProxyCalculator.cs,ExploitationGuard.cs,MultiFidelityGoalSeeker.cs}` | Shared `Section2dEvaluator` (`DM7`); `ConcurrentDictionary<EnvelopeCacheKey, CatalogSectionEnvelope>` per-section cache (never `Lazy<>`); concrete `AssistantService` direct injection (`PromptRedactor` called only inside `AssistantService.cs`, `ValidationContext:` passed on every `AssistantPreviewRequest`); `MultiFidelityGoalSeeker` drives inner LHS/HJ with `dihedral`/`leading`/`twist`/`trailing` channels (`D-W2`), separate `Ncrit={2,4}` drag range, `StiffnessSizingEngine`, `ΔD_trim`, `ExploitationGuard`, partitioned global stopwatch, `<= Math.Max(1, ProcessorCount / 2)` concurrency cap, content-derived candidate IDs (no `Guid.NewGuid()`), and `Meter`/`ActivitySource` (`CfdWorkbench.Analysis.WingDesign`). |
| **CLI (Hardened I/O)** | `src/CfdWorkbench.Cli/WingGoalSeekVerb.cs`, `src/CfdWorkbench.Cli/Program.cs` (dispatch + usage) | Phase 1 adds `wing brief`; Phase 2 adds `strategize`, `goal-seek`, `explain`, and `--store <dir>` + `TelemetryEmitted` subscriber + `KnownUserNames`/`KnownHostNames` population on stateless `--byok` previews (`AssistantVerb.cs:63–90,289–295`). Uses `\A[a-z0-9](?:[a-z0-9-]{0,46}[a-z0-9])?\z` (`LEX-D`), `UserFile.OpenRead` + target/ancestor reparse-point checks + `4,194,304 + 1` byte read loop (`DOC-IO` exit `5`), strict JSON (`MaxDepth = 16`, no comments/trailing commas/duplicate keys → `WING-ARTIFACT-INVALID` exit `2`), atomic temp-flush-rename (`IO-A` `tempCreated` + reparse checks), and redacted error codes (never raw `IOException.Message` / `JsonException.Message`). |
| **Tests** | `tests/CfdWorkbench.Core.Tests/WingDesignTests.cs` (+ `CatalogTests.cs` Hydrofoil count `9 -> 12`), `tests/CfdWorkbench.Analysis.Tests/WingGoalSeekerTests.cs`, `tests/CfdWorkbench.Cli.Tests/WingGoalSeekVerbTests.cs` | Red-green-refactor TDD covering `FR-145`–`FR-152`, `DM11` rebuild-equality, `DATA-E` chunk round-trip & tamper rejection, `LEX-D`/`IO-A`/reparse refusal, `AssistantResponseContractTests`, `ArchitectureTests`, and `CancellationToken` exit `130`. |

---

## 3. LOA Archetype, Tier Allocation & Part VII Conformance (`C1`–`C11`)

- **Selected Composition (`layered-optimized-architecture.md` §170–208, matching `architecture-cfd-studio.md:68`):** **Archetype C (Tool-Mediated Constructor)** + **Archetype E (Generate-Verify-Select Loop)** + **Archetype D (Grounded Synthesizer)**.
- **Rejected Archetypes:** Archetype A (Direct LLM Chat — violates `COMMIT-04`/`AI-03`); Archetype G/I (Unbounded Autonomous Runtime Swarm — violates `AI-01` offline determinism).
- **Capability Tier Allocation:** `T0` deterministic physics/CAD/lint/guards · `T1` `OfflineWingStrategist` (default) · `T2` explicit opt-in `ByokWingStrategist` via concrete `AssistantService`.
- **Normative Part VII Conformance (`C1`–`C11`):**
  - **`C1` (Tier Annotation `MUST`):** Every component and pipeline stage explicitly declares its tier (`T0` / `T1` / `T2`) in code metadata and report JSON (`StrategistTier`).
  - **`C2` (Budget Context Propagation `MUST`):** A single `GoalSeekBudgetContext` (`MaxEvaluationsPerArchetype`, monotonic `WallBudgetStopwatch`, `CancellationToken`, optional BYOK token cap) propagates across every station screen, inner Tier-2 move, and BYOK request.
  - **`C3` (`Activity` & Receipt Emission `MUST`):** `CfdWorkbench.Analysis.WingDesign` emits `ActivitySource` spans and `System.Diagnostics.Metrics.Meter` counters/histograms (`wing.strategize.*`, `wing.goalseek.*`) plus immutable report receipts degrading unmeasured fields to `null` / `"not recorded"` (`IO1`–`IO12`).
  - **`C4` (Determinism at the Floor):** Pure managed IEEE-754 coordinate generation (Ruling 156), zero `Math.Pow` seeding (Ruling 157), deterministic per-archetype seeds `(Seed, ArchetypeIndex)`, content-derived candidate IDs (no `Guid.NewGuid()`), deterministic tie-break sort `(WeightedDragN, -V_crit_kn, SurfaceHash, Slug)`.
  - **`C5` (Cognition/Execution Separation):** BYOK emits only typed `WingStrategy` JSON validated by `Core.Assistant` (`AssistantValidators`, `ForbiddenGeometryOrPhysicsFields`, `AI-03`, `Lab01CopyLint`); never coordinates, knots, meshes, or numbers.
  - **`C6` (Verification Over Plausibility):** `Catalog.Load()` SHA-256, `Geometry.Assess`, `NeuralFoilPolarSource` bracket checks, `StiffnessSizingEngine`, and `ExploitationGuard` gate every candidate.
  - **`C7` (Fail-Closed / Honest Degradation):** Out-of-bracket `Re > 1.0×10⁶` fails closed (`OPT-SECTION-DRAG-MISSING`); disabled trim proxy emits `"not applied"`; BYOK refusal falls back explicitly to T1 with refusal code disclosed.
  - **`C8` (Idempotent & Atomic Side Effects):** Identical brief + seed yields byte-identical `FoilDSL` chunks and Pareto ranks; `--out` / `--out-dir` writes use atomic temp-flush-rename (`IO-A`).
  - **`C9` (Single Geometric Authority):** Reports carry reconstructible `FoilDslBase64Chunks` verified against `SourceBlake3` + `SurfaceHash` (`DATA-E`), committing only through `AuthoringSession` (`ADR-0002`).
  - **`C10` (Least-Privilege Identity & Consent):** BYOK uses concrete `AssistantService` (`OsCredentialStore` DPAPI, `--store <dir>`, `AI-04` redacted preview + `PayloadSha256` consent, `AI-06` eval gate).
  - **`C11` (Observability Without PII):** Zero OS paths, usernames, hostnames, or raw `IOException`/`JsonException` messages in JSON/receipts (`PROOF-PII`, Ruling 349).

---

## 4. Contract Verification (Stage-3 Spikes)

Zero new external NuGet packages or preview SDKs (`RestorePackagesWithLockFile=true` preserved). Every internal seam was read directly against `src/` (`9d6147be`):
- `Catalog.cs:106–118` (embedded `.dat` resource + SHA-256 requirement for `Gen` rows), `FoilSource.cs:1699–1988` (`at 55%` multi-station syntax + `DSL-REFERENCE` duplicate profile check), `ArchitectureTests.cs:13–35` (forbidden `Analysis -> Core` method prefixes), `store_subset.py:33–67` (zero I/O/env tokens in Core + Core tests), `OptimizationValidator.cs:87–94` & `OptimizationEngine.cs:90–946` (confirming why `MultiFidelityGoalSeeker` drives inner LHS/HJ directly for `dihedral`/`leading`, separate `Ncrit={2,4}`, stiffness, trim, and exploitation guards, plus `FoilDslBase64Chunks` pattern), `StiffnessSizingEngine.cs:22–68`, `AssistantService.cs` & `AssistantResponseContractTests.cs:190–276` (4-file `AssistantProposalKind` registration + `V3` eval suite stability + `KnownUserNames`/`KnownHostNames`), `ExportSession.cs:654–684` (`IO-A` atomic write), and `UserFile.cs:10–12`.

---

## 5. Vertical Delivery Phasing Plan (Define Completely, Phase Vertically)

| Phase / Vertical Slice | User-Visible Capability Proved | Real vs. Mocked | Automated E2E & Human Validation | Unblocks |
|---|---|---|---|---|
| **Phase 1 — Core + `wing brief` CLI Walking Skeleton (`Track 1`)** | 3 clean-room `cfdw-cst/1` sections (`.dat` + `catalog.tsv` SHA-256) admitted in `Catalog.Load()`, 20-rule `DesignPrincipleRulebook`, ITTC `WingBriefCompiler`, `MultiSectionRecipeSeeder` (3/4-station `FoilDSL 4.3`, profile dedup, TE/spar checks), `Core.Assistant` `WingStrategy` registration, and live user-invocable **`cfd-workbench wing brief`** CLI command (hardened I/O + `--out` + `--json`). | 100% real Core + `wing brief` CLI; zero mocked geometry. | `WingDesignTests.cs` (`store_subset.py` clean) + updated `CatalogTests.cs` (`9 -> 12`) + `AssistantResponseContractTests.cs` + `wing brief` CLI tests (including `19.5 kn` admitted and `22.0 kn` over-ceiling warning). | Phase 2 Analysis & full `wing` CLI (`Track 2`). |
| **Phase 2 — Multi-Fidelity Analysis & Full Composable CLI (`Track 2`)** | Full offline end-to-end **`cfd-workbench wing brief → strategize → goal-seek → explain`** over real `Section2dEvaluator` (`NeuralFoil` + `PanelMethod`), `CatalogEnvelopeEvaluator` (`ConcurrentDictionary`, `DM11` rebuild-equality), `OfflineWingStrategist`, concrete `AssistantService`-gated `ByokWingStrategist`, and `MultiFidelityGoalSeeker` (inner LHS/HJ with `dihedral`/`leading`/`twist`/`trailing`, `StiffnessSizingEngine`, `Tier2ProxyCalculator`, `ExploitationGuard`, partitioned wall-budget, `Meter`/`ActivitySource`, absolute `WeightedDragN` Pareto ranking, `FoilDslBase64Chunks` verification). | 100% real 2D/3D local physics & CLI; loopback/in-memory stores for BYOK unit tests (`AI-01` offline tested live). | `WingGoalSeekerTests.cs` + `WingGoalSeekVerbTests.cs` + `ArchitectureTests.cs` + live CLI proof receipt (`docs/proof/gpu-wing-goal-seeking/receipt.md`) + full `run-tests.sh --no-desktop`. | `arm64` join + Phase 3 Studio UI (`SEAM-WING-01`). |
| **Phase 3 — Desktop Studio Part C Visual Panels (`SEAM-WING-01`, `arm64`)** | `/wing brief\|strategize\|goal-seek\|explain` slash commands, Pareto table (`[Ncrit=2..4]` range, Table View), spanwise plots (`batlow`/`cividis`/`vik`), Stale/Cancelled/Overflow states, verified `FoilDslBase64Chunks` 1-step Undo promotion into `AuthoringSession`. | Real `WingGoalSeekReport` DTOs from Phase 2; awaits `arm64` Wave-2 Studio completion. | Desktop UIA & pixel tests on Surface Ultra (`arm64`) after `SEAM-WING-01` opens. | Unified Studio UI. |
| **Phase 4 — Tier-3 3D RANS Verification & CST Morphing (Future P3)** | Queue Pareto leaders behind the unselected 3D solver adapter (`OpenFOAM` / optional `solver-time select` SU2); unlock 18-param CST/FFD morphing. | Behind unselected 3D solver adapter (`AGENTS.md`). | 3D RANS benchmark discrepancy tests. | Closed-loop 3D RANS optimization. |

---

## 6. Adversarial Gate Record

- **Round 1 (2026-12-17, Carbon `@carbon-foil-owner` Adversary Mode):** `BLOCK` (11 findings: #1 embedded `.dat` + dedup + `ArchitectureTests` + `store_subset.py`; #2 LOA Archetype C+E+D & Part VII `C1`–`C11`; #3 inner `MultiFidelityGoalSeeker` evaluator for `dihedral`/`leading`, separate `Ncrit={2,4}`, stiffness, trim, exploitation; #4 `FoilDslBase64Chunks` + `DATA-E` verification; #5 `DM8`/`DM9`/`DM10`/`DM15` contract in ADR-0018; #6 wider `EnvelopeCacheKey` + `DATA-F`; #7 `ConcurrentDictionary` instead of `Lazy<>`; #8 partitioned wall-budget, `ProcessorCount/2` cap, deterministic IDs, `Meter`/`ActivitySource`; #9 4-file `Core.Assistant` `WingStrategy` registration + concrete `AssistantService` + `--store` + `KnownUserNames`/`KnownHostNames`; #10 `LEX-D` slug regex + `UserFile.OpenRead` reparse + `4 MiB + 1` `DOC-IO` exit `5` + `IO-A` atomic write + redacted exceptions; #11 delete speculative wrapper, unify `Section2dEvaluator`, include `wing brief` CLI in Phase 1).
- **Round 1 Resolution (2026-12-17):** All 11 findings applied cleanly to both `docs/architecture/ai-multi-section-wing-goal-seeking.md` and `docs/adr/0018-hybrid-multi-section-wing-strategy-and-goal-seeking.md`.
- **Round 2 Re-Check (2026-12-17, Carbon `@carbon-foil-owner` Architect Council Adversary Mode):** **`PASS`** — all 11 findings verified cleared (`#1`–`#11`).

---

## Status

| | |
|---|---|
| **Completed** | Top-level architecture (`docs/architecture/ai-multi-section-wing-goal-seeking.md`) and durable-data ADR (`docs/adr/0018-hybrid-multi-section-wing-strategy-and-goal-seeking.md`), revised to clear all 11 Carbon Round-1 findings. |
| **Remaining** | Carbon Round-2 clearance → `/prepare-for-coordination` → `/execute-with-coordination` (Phase 1 Track 1 + Phase 2 Track 2 + full Release tests + proofs + Draft PR + `arm64` `ready`). |
| **Best next action** | Run Carbon Round-2 re-check on `/define-architecture` + `ADR-0018`. |

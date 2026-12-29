---
id: adr-0018-hybrid-multi-section-wing-strategy-and-goal-seeking
title: "ADR-0018: Hybrid Multi-Section 3D Wing Strategy, Derived Section Capability Envelopes, and Immutable Goal-Seek Reports"
type: adr
status: accepted
owner: "@neon-foil-coord"
phase: architecture — /define-architecture (Option C Hybrid; local Owner Carbon)
tags: [adr, hydrofoil, multi-section, optimization, ddd, persistence, foildsl, loa, catalog, cli]
links:
  - { to: architecture-ai-multi-section-wing-goal-seeking, rel: documents }
  - { to: spec-ai-multi-section-wing-goal-seeking, rel: implements }
  - { to: proof-gpu-wing-goal-seeking-decisions, rel: depends-on }
  - { to: proof-gpu-wing-goal-seeking-seams, rel: relates-to }
  - { to: adr-foildsl-authority, rel: depends-on }
  - { to: adr-0008-section-library, rel: refines }
  - { to: adr-0015-studio-primary-shell-and-durable-envelope, rel: relates-to }
  - { to: adr-0017-tier1-coupled-composite-beam-stiffness-sizing, rel: depends-on }
review-by: "2027-06-17"
summary: >-
  Settles the durable data representation, DM8-DM15 grain/additivity/SCD contract, and modular
  boundaries for Option C multi-section 3D wing goal-seeking: Section Capability Envelopes are
  per-section ConcurrentDictionary-cached derived projections (DM7/DM11), DesignPrincipleRulebook is
  an immutable versioned Core dimension, WingStrategyReport and WingGoalSeekReport are immutable
  schema-discriminated fact documents carrying <=1,024 B FoilDslBase64Chunks verified against
  SourceBlake3 + FoilSource.Parse + Geometry.Assess (ADR-0002, DATA-E), and BYOK integrates
  directly through AssistantService.
review-suggested:
  - { by: adr-foildsl-authority, on: 2026-12-29, reason: "Amendment 1 and acceptance (Ruling 385): the envelope extension, the FoilDSL versions and the delivery text follow the code." }
---

# ADR-0018: Hybrid Multi-Section 3D Wing Strategy, Derived Section Capability Envelopes, and Immutable Goal-Seek Reports

- **Status:** Accepted (Ruling 357 on `main`; local `x64-gpu` decisions `D-W1`–`D-W6` adopted under `SEAM-WING-02`, subject to Ruling 355/357 four-lens admission audit of `origin/gpu/wing-goal-seeking-p1-p2`)
- **Date:** 2026-12-17
- **Deciders:** Local Owner (`Carbon`, `gemini-4-carbon-high`), Local Coordinator (`Neon`, `gemini-4-neon-high`), Data & Persistence Architect, Enterprise Architect, Security & Identity Architect, SRE, Hydrofoil Hydrodynamicist
- **Context spec/architecture:** [`../specs/ai-multi-section-wing-goal-seeking.md`](../specs/ai-multi-section-wing-goal-seeking.md) · [`../architecture/ai-multi-section-wing-goal-seeking.md`](../architecture/ai-multi-section-wing-goal-seeking.md)

## Context

CFD-Workbench needs to move from single-uniform-section seeding (`RecipeSeeder` defaulting to `naca-4412`, scalar anhedral/washout) to knowledge-grounded multi-section 3D wing synthesis and deterministic multi-fidelity goal-seeking (**Option C Hybrid**) without:
1. Creating a second mutable geometry/project store or mutating `AuthoringSession` during exploratory search (`ADR-0002`, `ArchitectureTests`),
2. Hand-curating static polar numbers that drift from `NeuralFoilPolarSource` and `PanelMethod` (`DM7`, `AI-03`, `NG1`),
3. Creating a one-way hash dead-end where a report carries only a `Blake3` digest and cannot reconstruct or verify promoted `FoilDSL 4.3` bytes (`DATA-E`),
4. Violating `COMMIT-02` (`LINK`/UIUC redistribution), `AI-01` (100% offline deterministic execution on `win-x64` and `win-arm64`), or `second-machine-gpu.md` Wave-2 boundaries (`D-W6`).

## Decision

### 1. Pure Managed In-Process Modular Slice (`Core` + `Analysis` + `Cli`)
- **`CfdWorkbench.Core` (zero I/O, `STORE-SUBSET` clean):**
  - **Clean-room Catalog Expansion:** Adds 3 clean-room `cfdw-cst/1` `Gen` entries (`cfdw-speed-082`, `cfdw-glide-root-115`, `cfdw-tip-ramp-084`) in `CatalogGenerators.cs`, their SHA-256 rows in `CatalogData/catalog.tsv`, **and** their embedded `.dat` resources `CatalogData/{cfdw-speed-082,cfdw-glide-root-115,cfdw-tip-ramp-084}.dat` (required by `Catalog.cs:106–118`). Pure managed IEEE-754 arithmetic only (Ruling 156); zero `CstFit` on `LINK`/UIUC `.dat` files (`COMMIT-02`).
  - **`Core.WingDesign`:** Owns immutable models, `DesignPrincipleRulebook` (`20` `K3D-*` rules), `WingBriefCompiler`, `MultiSectionRecipeSeeder` (deduplicating `profiles { ... }` blocks when stations share a profile ID per `FoilSource.cs:1976–1988`, zero `Math.Pow` per Ruling 157, TE `0.4–0.6 mm` + `33–35% c` root spar checks), slug sanitizer (`\A[a-z0-9](?:[a-z0-9-]{0,46}[a-z0-9])?\z`, `RegexOptions.CultureInvariant`, closing `LEX-D`), and canonical report DTOs. **Zero** methods on `Core.WingDesign` called by `Analysis` use `ArchitectureTests.cs` forbidden prefixes (`Begin*`/`Update*`/`Apply*`/`Cancel`/`Undo`/`Redo`/`ProfileAt`).
  - **`Core.Assistant` (`WingStrategy` proposal kind):** Registers `AssistantProposalKind.WingStrategy` cleanly across all 4 contract files (`AssistantContracts.cs`, `AssistantResponseContract.cs`, `AssistantValidators.cs`, `AssistantContractInventory.cs`) while keeping `AssistantEvalSuite` `V3` item count intact (`AI-06` receipt compatibility).
- **`CfdWorkbench.Analysis.WingDesign`:**
  - Owns shared 2D section evaluator helper (`Section2dEvaluator`, unifying `NeuralFoilPolarSource` `Ncrit={2,4}` + `PanelMethod` `α ∈ [0°, 6°]` `-Cp_min` for both `CatalogEnvelopeEvaluator` and `Tier1StationScreener`, `DM7`), `OfflineWingStrategist` (T1 default), `ByokWingStrategist` (T2 explicit opt-in directly invoking concrete `AssistantService`, never bypassing `PromptRedactor` / `AI-04` / `AI-06`), and `MultiFidelityGoalSeeker` (driving inner LHS + Hooke–Jeeves evaluations directly over `FoilSource.PatchControlValues` + `ProductWingMethod` + `FindAlpha` + `Cavitation.ScreenWing` + `StiffnessSizingEngine` + `Tier2ProxyCalculator` + `ExploitationGuard` with `dihedral`/`leading`/`twist`/`trailing` channels per `D-W2`, separate `Ncrit={2,4}` drag range, and cross-archetype Pareto ranking over absolute `WeightedDragN`).
- **`CfdWorkbench.Cli` (`WingGoalSeekVerb`):**
  - Exposes composable `cfd-workbench wing brief|strategize|goal-seek|explain` with `--store <dir>` for explicit `--byok` previews, `UserFile.OpenRead` + ancestor/target reparse-point check + `4,194,304 + 1` byte read loop (`DOC-IO` exit `5`) + strict JSON (`MaxDepth = 16`, no comments/trailing commas/duplicate keys → `WING-ARTIFACT-INVALID` exit `2`), exclusive temp-flush-rename writes (`IO-A` `tempCreated` tracking + reparse checks), and zero raw `IOException.Message` / `JsonException.Message` / OS paths / hostnames in outputs (`PROOF-PII`).

### 2. Durable Representation, Grain (`DM8`), Additivity (`DM9`), SCD (`DM10`), and Schema Envelope (`DM15`)

- **Shared Report Envelope (`DM4`/`DM15`):** Every emitted JSON artifact carries top-level `schemaVersion: 1` and `artifactKind` (`"wing-brief"` | `"wing-strategy"` | `"wing-goal-seek"`), allowing `wing explain` to deterministically discriminate and parse both `WingStrategyReport` and `WingGoalSeekReport` with strict `MaxDepth = 16`.
- **Reconstructible Geometry Transport (`DATA-E`, `ADR-0002`):** Each candidate inside `WingStrategyReport` and `WingGoalSeekReport` carries immutable `<= 1,024 B` `FoilDslBase64Chunks` (matching `OptimizationCandidate.FoilDslBase64Chunks` in `OptimizationEngine.cs:946`) paired with `SourceBlake3` and `SurfaceHash`. On read or Studio promotion (`SEAM-WING-01`), the consumer reconstructs the bytes, verifies `Identity.Blake3(bytes) == SourceBlake3`, runs `FoilSource.Parse` + `Geometry.Assess` (`GeometryStatus.Certified`), and verifies `SurfaceHash` before committing to `AuthoringSession`. Reports remain immutable value transport — `AuthoringSession` remains the sole mutable geometric authority.
- **Per-Section Memoized Derived Cache (`DM7`/`DM11`, Cancellable-Safe):** `CatalogSectionEnvelope` is cached per section in a `ConcurrentDictionary<EnvelopeCacheKey, CatalogSectionEnvelope>` (never `Lazy<IReadOnlyDictionary<...>>`, avoiding permanent `OperationCanceledException` poisoning), where:
  `EnvelopeCacheKey = (ProfileId, ProfileCoordinateSha256, NeuralFoilMethodId, NeuralFoilMethodVersion, PanelMethodVersion, PanelCount, EnvelopeGridAndRuleVersion)`.
  Only completed evaluations are inserted, `CancellationToken` is checked between sections, and every outward DTO copies immutable arrays defensively (`DATA-F`).

| Artifact / Row | Grain (`DM8`) | Additivity of Measures (`DM9`) | History Rule (`DM10`) |
|---|---|---|---|
| `DesignPrinciple` (Core dimension) | One row is exactly one hydrofoil design principle, identified by `(RuleId, RulebookVersion)`, embedded at compile time. | N/A (categorical attributes + confidence tag). | Type-2 by `RulebookVersion` (immutable per release; reports pin `RulebookVersion`). |
| `CatalogEntry` (Core dimension) | One row is exactly one catalog airfoil entry, identified by `(Id, CoordinateSha256)`, embedded in `catalog.tsv` + `.dat`. | N/A (geometric identity + SHA-256). | Type-2 by `CoordinateSha256` (existing golden NACA hashes immutable). |
| `CatalogSectionEnvelope` (Derived cache) | One entry is exactly one section's 2D capability profile, identified by `EnvelopeCacheKey`, computed on demand from pinned solvers. | **Non-additive:** `t/c`, `x(t_max)`, `camber`, `Cm0`, `Cl`, `Cd`, `-Cp_min`, `Ncrit` delta, `analysis_confidence`. | Rebuildable projection; never mutated in place (`DM11` rebuild-equality proven). |
| `WingDesignBrief` (Immutable fact) | One document is exactly one operating-envelope brief, identified by `BriefBlake3`, recorded when compiled by `wing brief`. | **Non-additive:** `LoadN`, `DepthM`, `SpeedKn`, `q`, `σ`, `CL_req`, `Re_root`, `Re_tip`. **Additive:** `WallMs`. | Append-only / immutable fact (new parameters produce a new `BriefBlake3`). |
| `WingStrategyReport` (Immutable fact) | One document is exactly one strategy synthesis run, identified by `(BriefBlake3, StrategistMode, Seed, RulebookVersion)`, recorded when `wing strategize` completes. | **Additive:** `CandidateCount`, `WallMs`. **Non-additive:** per-station `t/c`, `AR`, `SweepDeg`, `WashoutDeg`. | Append-only / immutable fact; carries `FoilDslBase64Chunks` + `SourceBlake3` per candidate. |
| `WingGoalSeekReport` + child `Tier2CandidateResult` (Immutable fact) | One report is exactly one seeded multi-archetype goal-seek run, identified by `(BriefBlake3, Seed, MaxEvalsPerArchetype, StrategyBlake3)`; one child row is exactly one evaluated archetype leader, identified by `(ArchetypeSlug, SourceBlake3)`. | **Additive:** `EvaluationsRun`, `FeasibleCount`, `WallMs`. **Non-additive:** `WeightedDragN` (`Ncrit=2`, `Ncrit=4`), `ΔD_trim`, `V_crit_kn`, `C_lp`, `C_lβ`, `h_tip(25°)/c`, `-Cp_min`, `w_tip %`, `MinAnalysisConfidence`, `NcritSpreadPct`. | Append-only / immutable fact; unmeasured optional fields degrade explicitly to `null` / `"not applied"` (`IO6`). |

## Alternatives Considered

1. **Hand-Maintained Static `catalog-envelopes.json`:** Rejected (`DM7` violation — drifts from `NeuralFoilPolarSource` and `PanelMethod`).
2. **Hash-Only Reports Without `FoilDslBase64Chunks`:** Rejected (`DATA-E` dead-end — Hooke–Jeeves patched wings cannot be reconstructed from a one-way `Blake3` hash when `--out-dir` is omitted or Studio promotes a candidate).
3. **`Lazy<IReadOnlyDictionary<...>>` Cold-Start Cache:** Rejected (caches `OperationCanceledException` permanently in .NET if `Ctrl+C` fires during cold start).
4. **Calling `OptimizationEngine.Run` Unmodified for Multi-Archetype Tier-2 Search:** Rejected because `OptimizationValidator` freezes `dihedral`/`leading`, `OptimizationEngine.Run` collapses `Ncrit={2,4}` to `Math.Max`, and Hooke–Jeeves ignores `StiffnessSizingEngine` deflection, `ΔD_trim`, and `ExploitationGuard`.
5. **Speculative `AssistantService` Wrapper Abstraction:** Rejected (Simplifier — inject concrete `AssistantService` directly with loopback/in-memory stores in tests).

## Consequences

- **Positive:** Zero drift between envelopes and live solvers; reconstructible & tamper-verified candidate geometry (`DATA-E`); full `DM8`–`DM15` durable clarity; cancellable-safe per-section caching; `AssistantResponseContractTests` and `ArchitectureTests` compliance verified up front; zero overlap with `arm64` Wave 2.
- **Negative / Accepted Trade-Offs:** Embedding `FoilDslBase64Chunks` increases `WingGoalSeekReport` JSON size by `~15–30 KiB` per Pareto candidate (well inside the `4 MiB` `wing explain` ceiling); adding `WingStrategy` to `Core.Assistant` touches 4 well-scoped Core contract files outside `arm64`'s Wave-2 fence.

## Evidence

- Verified `Catalog.cs:106–118`, `FoilSource.cs:1699–1988`, `ArchitectureTests.cs:13–35`, `store_subset.py:33–67`, `OptimizationValidator.cs:87–94`, `OptimizationEngine.cs:90–946`, `StiffnessSizingEngine.cs:22–68`, `AssistantResponseContractTests.cs:190–276`, `ExportSession.cs:654–684`, and `defect-classes.md` (`DATA-E`, `DATA-F`, `LEX-D`, `IO-A`).

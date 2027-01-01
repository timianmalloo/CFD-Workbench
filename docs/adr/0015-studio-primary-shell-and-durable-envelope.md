---
id: adr-0015-studio-primary-shell-and-durable-envelope
title: "ADR-0015: CFD Studio primary workspace shell, complementary Manual Workbench toggle, and Envelope.Studio durable model"
type: adr
status: accepted
owner: "@timianmalloo"
phase: "architecture — CFD Studio v2 (studio/v2-cli-centric)"
tags: [adr, studio, shell, avalonia, persistence, foildsl, ddd, envelope, workspace-toggle]
links:
  - { to: architecture-cfd-studio, rel: documents }
  - { to: spec-cli-centric-cfd-studio, rel: implements }
  - { to: adr-foildsl-authority, rel: depends-on }
  - { to: adr-application-stack, rel: depends-on }
  - { to: adr-0009-cad-first-shell, rel: refines }
  - { to: proof-cfd-studio-spikes, rel: depends-on }
review-by: "2027-06-12"
summary: >-
  Establishes CFD Studio (sparse CLI stream + 44 px precision toolbar + single-focus 3D/polar/flow
  side viewport) as the primary default workspace in CfdWorkbench.Desktop while retaining the 7-area
  CAD/Sweep/Export Dock shell as a 1-click complementary Manual Workbench toggle (Ctrl+\) over the
  same AuthoringSession, and persists Studio state as optional Type-2 append-only facts under
  Envelope.Studio without creating a second geometry authority.
review-suggested:
  - { by: adr-foildsl-authority, on: 2026-12-29, reason: "Amendment 1 and acceptance (Ruling 385): the envelope extension, the FoilDSL versions and the delivery text follow the code." }
---

# ADR-0015: CFD Studio Primary Workspace Shell, Complementary Manual Workbench Toggle, and `Envelope.Studio` Durable Model

- **Status:** Accepted (Ruling 328, 2026-12-13)
- **Date:** 2026-12-12
- **Deciders:** Owner (`Gemini 4 Carbon`), Coordinator (`Gemini 4 Neon`), Data & Persistence Architect, Enterprise Architect, UX & Accessibility
- **Context spec/architecture:** [`../specs/cli-centric-cfd-studio.md`](../specs/cli-centric-cfd-studio.md) · [`../architecture/cfd-studio.md`](../architecture/cfd-studio.md)

## Context

CFD-Workbench accumulated two separate AI surfaces (Area 2 Guided AI Sidebar and Wave 13B standalone AI-Guided Design Notebook) beside the 7-area `Dock.Avalonia` CAD shell (`ADR-0009`). Designers requested a streamlined, sparse CLI-centric primary experience (**CFD Studio**: continuous borderless command/conversation stream + precision toolbar + contextual tooltips + single-focus 3D/flow side pane) where natural-language/slash-command edits and direct manual CAD edits mutate the **exact same model**, while preserving the 7-area layout strictly as an on-demand **`Manual Workbench`** toggle (`Ctrl+\`) for low-level B-spline and sweep tweaks. Under `ADR-0002` and `DM1–DM18`, `FoilDSL 4.3` bytes inside `AuthoringSession` must remain the sole geometric authority, and `.cfdw.json` files created by prior milestones must open without migration failure (`NativeProject` `4,096 B`/line cap, `8 MB` envelope cap).

Relevant LOA principles: **P1** (cheapest sufficient tier — deterministic slash commands work 100% offline with zero LLM tokens), **P2** (determinism at the floor), **P3** (cognition separated from execution), **P7** (durable append-only facts at the persistence edge).

## Decision

1. **Primary Workspace & Instant Toggle (`Studio ⇄ Manual Workbench`):** We will mount `StudioWorkspaceView` as the default primary workspace inside `ShellHost` / `MainWindow` on launch (`≤ 200 ms`), accompanied by a 1-click `Studio | Manual Workbench` switch (`Ctrl+\`, `≤ 50 ms`, measured for a switch with no new edit; the first one back to Studio after a manual edit took 1.1 to 1.9 s on 2026-12-31, repair open) in the `44 px` top precision toolbar that reveals or hides the existing 7-area `DockControl` + `ActivityRail` layout in place without reloading or duplicating `WorkbenchController` or `AuthoringSession`.
2. **Single Geometric Authority (`ADR-0002` Invariant):** Both Studio (`/seed`, `/edit`, inline 3D handles, AI-compiled `TypedCadOperation`s) and `Manual Workbench` (direct `PlanCanvas`, `SectionCanvas`, `PropertiesPane` transactions) commit through the single `WorkbenchController` / `AuthoringSession`. Unaccepted Studio drafts never write dangling rows into `Envelope.Analysis`; any new accepted revision `r_{n+1}` appends a 1-line receipt to the Studio transcript and deterministically marks downstream `P3–P5` OpenFOAM proof states `OutOfDate`.
3. **Consolidation of Duplicate AI Surfaces:** Primary navigation retires separate entry points for the Area 2 AI Sidebar and standalone Notebook UI in favor of CFD Studio, while `NativeProject` retains read compatibility for existing `Envelope.Notebook` payloads so zero saved `.cfdw.json` projects break.
4. **Durable Representation (`Envelope.Studio` Expand-Migrate, `DM1–DM14`):** We will persist Studio history as an optional `studio` property (`StudioSessionRecord?`) on `NativeProject` `Envelope`:
   - **Dimensions / Type-2 Versioned Specs:** Immutable `FoilReq2VersionRecord` (`FoilReq 2.0` with `StiffnessBlock`) and `SimReqVersionRecord` (`SimReq 1.0`), chunked via `<= 1,024 B` UTF-8 line arrays (`<= 3,400 B` JSON-escaped, honoring `NativeProject`'s `4,096 B`/line cap) and keyed by `BLAKE3(JCS)`.
   - **Append-Only Facts:** `StudioTurnRecord` (user commands, 1-line tool receipts, answered clarification receipts, `AI-03`-verified 3-part assessment narratives) and `StudioProofGateFact` (`P1..P5` gate transitions referencing `AcceptedId`, `SurfaceHash`, and `RunId` by identity — never duplicating geometry coordinates or raw OpenFOAM arrays inside `.cfdw.json`).

## Alternatives Considered

- **Full Rust + GPUI / Iced / Tauri Rewrite:** Rejected (`note-20261212-studio-stack-and-flow-decisions` D1) because OpenFOAM v2512 already runs as native compiled C++ in WSL2, while rewriting `214,746` verified C#/Avalonia/test LOC (`FoilDSL 4.3` rational Bernstein certificates, STEP AP203/Rhino 3DM exporters, `WindowsProjectStore`, 7-area `Manual Workbench`) would spend months recreating existing deterministic floors for zero CFD solver speedup.
- **Third Separate Window / Sub-Process Shell with IPC Sync:** Rejected because cross-process state sync violates single-address-space transaction atomicity (`ADR-0003`) and risks split-brain Undo/Redo stacks between CLI and CAD.
- **Storing Raw 3D Surface / Flow Arrays Inside `.cfdw.json`:** Rejected because `35 MB` flow bundles would breach `NativeProject.MaxBytes` (`8 MB`) and duplicate immutable run artifacts already hash-addressed on disk (`ADR-0011`).

## Consequences

- **Positive:** One calm primary workspace (`-93%` box clutter vs. prototype, `-2` competing AI UIs); instantaneous `Ctrl+\` round-trip to full 7-area precision CAD; 100% backward-compatible `.cfdw.json` expand-migrate; shared `Ctrl+Z` / `Ctrl+Y` history.
- **Negative / Accepted Trade-Offs:** Current Studio gate state is reconstructed on open by folding append-only `StudioProofGateFact` rows against `AuthoringSession.InspectAccepted().SurfaceHash` (`O(turns)` bounded at `<= 250` turns, `< 2 ms`).
- **Follow-Ups / New Risks:** `ShellModelTests` and `CommandTable` tests that assert the default active view on startup must verify the `Studio` default and `Ctrl+\` `Manual Workbench` toggle explicitly.

## Evidence

- `docs/notes/note-20261212-studio-stack-and-flow-decisions.md` (`[Verified]` LOC & architecture trade-off analysis).
- `docs/proof/cfd-studio-spikes.md` (`[Verified]` `.NET 10.0.402` Release build & `NotebookRecords` `4,096 B`/line chunking contract).

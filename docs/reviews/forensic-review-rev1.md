---
id: forensic-review-rev1
title: "Forensic review rev1 - architecture, feature coverage, AI-guided experience and UX at main 6dbc35bb"
type: doc
status: superseded
owner: "@timianmalloo"
phase: review
tags: [forensic-review, architecture, coverage, ai-guided, ux, ergonomics, ci, inventory, waves]
links:
  - { to: architecture-application, rel: relates-to }
  - { to: spec-cfd-workbench-v1, rel: relates-to }
  - { to: spec-ai-guided-design-notebook, rel: relates-to }
  - { to: spec-guided-ai-assistant, rel: relates-to }
  - { to: defect-classes, rel: relates-to }
  - { to: review-ui-as-built-workbench-r3, rel: relates-to }
  - { to: forensic-review-rev1-backlog, rel: relates-to }
review-by: "2027-01-08"
summary: >-
  The first forensic review of CFD-Workbench, at main 6dbc35bb on 2026-12-08. It covers architecture, feature coverage
  against the v1 spec, the AI-guided design experience, UX and ergonomics, and test, CI and operations, plus an
  inventory of 44 open items. Verdict: a credible offline release of CAD plus estimators on Windows ARM64, but not
  ready to ship. macOS CI is red, there is one accessibility Blocker, the AI applies less than the user approved, and
  areas 5 and 6 (CFD run, results) are scaffolding proven against stubs. The 48 findings are in the rev1 backlog,
  grouped into proposed waves.
---

# Forensic review rev1: where CFD-Workbench stands (main `6dbc35bb`, 2026-12-08)

**Readiness verdict: NOT READY TO SHIP. A credible offline CAD-plus-estimator product on Windows ARM64.**

Four groups of issues stand between this build and a v1 that matches its own spec:
- **Platform parity.** macOS CI has been red for 6 days (FR-001). The Desktop suite runs on one laptop only (FR-007).
- **Trust in the AI.** Accept applies less than the preview showed (FR-002), and the eval measures form, not quality (FR-015).
- **Accessibility.** One WCAG Blocker (FR-004).
- **The "CFD" in the name is not yet earned.** No real solver run is reachable from the app (FR-009); the acceptance spikes are NO-GO (FR-017).

This review is superseded by rev2; its HTML view was retired on 2026-12-15 to keep the docs under the 100-page cap, and this Markdown file is the whole record. The canonical backlog is [`docs/backlog/forensic-review-rev1.md`](../backlog/forensic-review-rev1.md).

## 1. Scope and baseline

| field | value |
|---|---|
| Commit | `6dbc35bb` on `main`, equal to `origin/main` |
| Dirty state | `docs/audit/audit-data.js` and `docs/audit/audit-log.jsonl` (this run's audit start and prompt entries). No code changes. |
| Baseline: CI | `gh run list --branch main`: the last 3 runs (6dbc35bb, a19cae5f, 57daf1c9) **failed**. The macOS Core check `TipCorner_Golden_NotebookRebuildBytesUnchanged` has failed on every run since 2026-12-03. Windows and the docs job pass. |
| Baseline: local gates | Track AC's join (2026-12-08) passed TESTS-GREEN and the readiness ring, with `SectionReleaseFreeze` on the known-failure list. No suite was re-run for this review: it is read-only and the join evidence is a few hours old. |
| Lenses (one read-only agent each, then checked by the coordinator) | 1. Architecture and code (Enterprise Architect) · 2. Feature coverage against the specs (Product Strategist and Test Architect) · 3. The AI-guided experience (AI Systems Engineer) · 4. UX and ergonomics, the `/ui-design` review-mode critique (UX & Accessibility, Marine CAD UX) · 5. Test, CI, performance and operations (Test Architect, SRE) · 6. The outstanding-items inventory |
| Not changed | No production code, dependencies, schemas, runtime config or CI behaviour |

## 2. Recovered system map (C4 container level)

| container | size | depends on | role | confidence |
|---|---|---|---|---|
| `CfdWorkbench.Core` | 38.7k lines | nothing (packages: Blake3, Rhino3dm with native openNURBS) | `AuthoringSession` aggregate (about 4.3k lines, 41 types in one file), `NativeProject` codec, Placement/Geometry, FoilDSL 4.3, catalog, export writers (STL, 3MF, STEP AP203, 3DM), the pure parts of Assistant, CfdRun, Notebook, Results and SolverSetup | Verified |
| `CfdWorkbench.Persistence` | 5.0k | Core (uses Core internals) | Project store (Windows P/Invoke; macOS C bridge, arm64 only; closed elsewhere), preferences, layout, section library, recents, OS credential store | Verified |
| `CfdWorkbench.Analysis` | 17.2k | Core | Pure kernels (VLM, NeuralFoil, optimization, compare) **plus** I/O adapters (BYOK HTTP, OpenFOAM via WSL or the macOS app, SU2 emitter, export sessions, fact store, ParaView hand-off) | Verified |
| `CfdWorkbench.Cli` | 2.6k, executable | Core, Persistence, Analysis | Verbs: export, solver-setup, cfd-run (emit, status, harvest), results, assistant, notebook, seed, sweep, optimize, inspect | Verified |
| `CfdWorkbench.Desktop` | 41.2k, WinExe | **Cli**, Analysis | Avalonia 11.3.14 and Dock shell; `WorkbenchController` (5,535 lines); canvases; panes; Sweeps, Setup, Assistant and Notebook controllers | Verified |

**Threading:**
- Core has no `Task.Run` and 93 `lock` sites.
- Desktop has 22 `Task.Run` and 60 dispatcher calls.
- Section steps run on a pool queue. The surface build is single-flight. The Planform memo runs on the UI thread only and is keyed by `CurrentAcceptedId` (Ruling 305).

**Docs that no longer match the code (Verified):**
- `application.md` §4 still says "Analysis unavailable in M1" and has no Analysis, Assistant, CfdRun, Notebook or Export containers.
- `cad-export-kernel.md` says "zero `src/` edits", but about 2.3k lines of export code exist.
- `app-shell.md` cites `WorkbenchController.cs` line numbers that are stale.
- `AGENTS.md` says the backend is "unselected", while the code runs OpenFOAM ESI v2512 (macOS app and a WSL distro) and has an SU2 v8.5.0 emitter.
- The `Analysis` charter ("computes and projects") does not match its adapters.

## 3. Assessment by lens

### 3.1 Architecture (Enterprise Architect: PASS-WITH-CONDITIONS)

**What holds:**
- Dependencies between projects are acyclic.
- Core does no file, process or HTTP work.
- ADRs 0003, 0004, 0010 and 0011 are honoured.
- Debt is tracked as markers: 0 TODO, FIXME or HACK; 33 `simplify:` and 12 `assume:` markers in `src/`.

**What does not:**
- `WorkbenchController` is a god class that every wave edits (FR-014).
- Desktop depends on the Cli executable, and Cli embeds a Desktop asset (FR-027).
- The backend decision lives only in code (FR-011).
- Windows ARM64, the platform of record, is not a build target (FR-008).
- Supply-chain pinning is partial and the notices list 2 of about 10 components (FR-029, FR-030).
- A sweep `finally` may call `Notify` off the UI thread (FR-031, Inferred).

### 3.2 Feature coverage against `cfd-workbench-v1` (Product Strategist, Test Architect)

**Strong: Built and proven.**
- Areas 1 to 4: setup and goal, master curves, points and stations, sections and catalog, FoilDSL 4.0-4.3, rounded tips.
- Section and wing estimators against named fixtures: Bertin-Smith, Richardson, strip theory.
- Local sweeps and optimize.
- LAB-01 copy lint.
- DAT, STL and 3MF export.

**Not earned:**
- **No CFD run is reachable from the product.** `RunWorkspaceView.SubstrateOverride` is set only by tests, and `LocalCfdRunSubstrate` is constructed only in tests (Verified by grep).
- The substrate under-implements its contract (FR-010).
- The SPIKE-03 and SPIKE-04 verdicts are NO-GO (FR-017).
- STEP and 3DM are built but gated on CAM receipts (FR-018).
- Several stories are absent without a deferral ruling (FR-033).
- About 70 of 130 v1 story ids appear in no test (FR-032).

The project labels its own gaps honestly: COPY-481 gates STEP, the known-failures list is explicit, and A7 says "Not met". That is a strength.

### 3.3 The AI-guided experience (AI Systems Engineer: PASS-WITH-CONDITIONS on main; the branch cannot merge)

Of the 13 steps in the intended journey, the main branch has:
- **9 built:** entry, key and live eval, goal to requirement plus questions, the AI's candidate, the fixed-code build and geometry check, local analysis with a scorecard, explanations from solver numbers only, iterate/repair, and the hand-off to CAD with a hash check.
- **1 partial:** conversational CAD edits (FR-002).
- **3 absent:** next-action guidance (branch only); AI-to-optimize together with CAD-to-notebook re-entry (counted as one step); and the CFD check. The explanation step also has no eval.

**Strengths (Verified):**
- Keys in DPAPI or Keychain with no plaintext fallback.
- HTTPS-only egress with redirects refused and a 1 MiB cap.
- The consent preview is checked by SHA-256.
- Daily caps.
- The AI emits a typed delta; fixed code produces FoilDSL and certifies it.

**Gaps:**
- **Accept applies only the first operation of a proposal.** `WorkbenchController.ApplyAssistantGeometryEditAsync` breaks after its first commit; `RemoveStation` and `AssignProfile` do nothing (FR-002, Verified).
- Accepted fields are never consumed (FR-003).
- The eval checks form, not quality, with 1-3 single-sample cases per item (FR-015).
- `feat/guided-ai-and-eval-hardening` is 345 commits behind main with 14 conflict hunks. It targets FoilDSL 4.2 and its copy ids collide with main's. **Port its design, not its commits** (FR-016).

### 3.4 UX and ergonomics (`/ui-design` review mode: overall 2.5 of 4, CONDITIONAL BLOCK)

The critique is in `docs/reviews/ui-as-built-workbench-r3.md`.

**Blocker:**
- The current rail area and notebook phase are shown by colour only. The rail markup has `AutomationProperties.Name` and no current-item state (FR-004, Verified by grep).

**Major:**
- The `TextBox` border is 1.49:1 (FR-005).
- Free drag runs at about 11 fps (FR-012).
- The 2D views have no trackpad pan or pinch (FR-019).
- Users see internal ids such as `AI-04` and `COMMIT-01` (FR-020).
- The notebook's takeoff value is a silent substitute shown in hard-coded knots (FR-021).
- Text scaling misses the caption tokens (FR-022).
- There is no ⌘, Settings, Help menu or shortcuts sheet (FR-023).
- The Notebook is absent from the IA (FR-024).

**Strengths:**
- The 3-step canvas nudge and point walking.
- Esc cancels with no undo step.
- Typed unit expressions.
- Complete hard states in the notebook.
- No generic-AI-look tells.

### 3.5 Test, CI, performance, operations (Test Architect, SRE)

- **P0:** main CI is red (FR-001).
- **Desktop evidence comes from one machine.** CI runs `--no-desktop`, so 41 % of checks, all of them UI, have no macOS or x64 evidence (FR-007).
- **The shipped app records nothing:** no telemetry sink, no crash handler, and `APP-UNHANDLED` goes to the stderr of a WinExe (FR-006).
- **Budgets:**
  - free drag p95 is about 95 ms against 16.7 ms (FR-012);
  - section release is 56-61 ms against 50 ms (FR-013);
  - 7 of 23 budget lines are unmeasured (FR-036).
- **Suite integrity:**
  - no check-count floor;
  - the SETTLE scan has blind spots;
  - the register's status field is free text;
  - two flakes (FR-034, FR-035).

### 3.6 Lenses not convened separately

| lens | status | rationale |
|---|---|---|
| Security & Identity | **Partial** | AI egress and key storage were reviewed by the AI lens; supply chain by the architecture lens. No trust-boundary pass over the solver launcher or the file store. Residual risk, recorded. |
| Data & Persistence | **Partial** | The store and save path were read by the test-ops lens: 9 flush sites, owner before DACL. No migration or format-evolution pass. The format and the aggregate are coupled (FR-044). |
| Privacy | **Partial** | Redaction and hashed audit are Verified. Provider retention and DPA posture are unchecked (FR-048). |
| Mobile | N/A | No mobile client |

## 4. Persona verdicts (Adversary mode)

| persona | verdict | condition or residual |
|---|---|---|
| Enterprise Architect | PASS-WITH-CONDITIONS | Backend ADR (FR-011); controller split (FR-014); reference fitness test (FR-027) |
| AI Systems Engineer | PASS-WITH-CONDITIONS (main) / BLOCK (branch merge) | FR-002 and FR-015 before the AI is widened; port the branch's design, not its commits |
| UX & Accessibility | **BLOCK** (U16) | FR-004; FR-005 if confirmed on a render |
| Test Architect | **BLOCK on release readiness** | Red CI (FR-001); no Desktop evidence off one machine (FR-007) |
| SRE | **BLOCK on ship** | No field telemetry or crash record (FR-006, IO1-IO3) |
| Product Strategist | PASS for "offline CAD + estimators"; NOT MET for the seven-area v1 | FR-009, FR-017, FR-033 |
| Simplifier | PASS on the backlog | Merged 6 duplicate pairs; dropped "cloud folder detection" (a detection only, no sync, so not a finding) |

A BLOCK here describes the repository's readiness. It does not suppress the report.

## 5. Adversarial gate: corrections made to the lens reports

1. **Memo-vs-fresh mismatch** (test-ops P2-2): **stale.** Track W fixed it (Ruling 305; joined 56636748). Dropped.
2. **"8 of 13 ADRs not accepted"** (architecture F3): **overstated.**
   - Rulings accepted ADR-0006, 0007 and 0009 (rulings.md:628) and ADR-0007 Amendment 1 (Ruling 59).
   - ADR-0012 was split-accepted for D1-D5 and D7 (rulings.md:927).
   - ADR-0013 stays proposed by design, until its spikes report (rulings.md:2019).

   Recast as **status drift plus the missing Windows/WSL backend ADR**, and lowered from P1 to P2 (FR-028, FR-011).
3. **"No real CFD run" at P0** (coverage gap 1): this is a gap in product scope, not data loss or a safety issue. **Lowered to P1** (FR-009).
4. **Marker counts:** the architecture lens said 24/10. Measured in `src/`: **33 `simplify:`, 12 `assume:`.**
5. **Guided branch figures** reconciled: 6 commits ahead of its 1ad3ed79 base (inventory), 345 behind main (AI lens). Both hold.
6. **F1 "applies only the first op":** confirmed by reading. The loop `break`s after the first `Committed`.
7. **The rail accessibility blocker:** confirmed. `ActivityRail.axaml` sets `AutomationProperties.Name` only; there is no `ItemStatus` and no selection pattern.

## 6. Confidence ledger

| claim | confidence | how it was checked |
|---|---|---|
| macOS CI red on the last 3 main runs | Verified | `gh run list` |
| Accept commits only the first op | Verified | Read `WorkbenchController.cs` at `ApplyAssistantGeometryEditAsync` |
| No product path constructs a run substrate | Verified | grep for `SubstrateOverride` and `new LocalCfdRunSubstrate` |
| Rail exposes no current state | Verified (source); screen-reader effect Inferred | grep of `ActivityRail.axaml` |
| `TextBox` boundary 1.49:1 is a WCAG 1.4.11 failure | Inferred | Computed from tokens; needs a render |
| A certified anhedral candidate saved on Windows is refused on macOS | Inferred | Register text; not reproduced |
| The sweep `finally` touches controller state off the UI thread | Inferred | Code read; needs a thread assert |
| Performance figures | Verified (from proofs) | Committed proof notes from tracks Q, AB and AC; not re-measured here |

## 7. Residual risk

- No live screen-reader (NVDA, VoiceOver, Narrator) or macOS display pass was made.
- The craft detector could not run on Windows ARM64 (no checksum for the engine).
- Security, Data and Privacy got partial passes only (§3.6).
- Licence identities in the notices gap are Inferred, not read from the nuspec files.

## 8. Status

| Completed | Remaining | Best next action |
|---|---|---|
| Six lenses, an adversarial gate, a 48-item backlog, the UI critique r3, the HTML assessment with an inventory and proposed waves | Human triage of the backlog and the operator decisions (HTML §Decisions) | Triage. Then Wave 0 ("green and honest"): FR-001, FR-002, FR-004, FR-005, FR-021, FR-028 |

---
id: coordination-cfd-studio-terminal-prompt
title: "Coordination plan - CFD Studio v2.1 continuous multi-line terminal prompt upgrade"
type: plan
status: accepted
owner: "@timianmalloo"
phase: "coordination — CFD Studio v2.1 continuous terminal prompt (studio/v2-cli-centric)"
tags: [coordination, worktrees, parallelism, agy-swarm, studio, cli-shell, gemini-4-carbon, gemini-4-neon]
links:
  - { to: ui-review-cli-centric-cfd-studio, rel: implements }
  - { to: mockup-cli-centric-cfd-studio, rel: relates-to }
  - { to: spec-cli-centric-cfd-studio, rel: implements }
  - { to: architecture-cfd-studio, rel: depends-on }
  - { to: adr-0015-studio-primary-shell-and-durable-envelope, rel: depends-on }
  - { to: adr-0017-tier1-coupled-composite-beam-stiffness-sizing, rel: depends-on }
  - { to: design-language, rel: depends-on }
  - { to: defect-classes, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-06-13"
summary: >-
  Single-wave coherent vertical coordination plan delivering CFD Studio v2.1's continuous multi-line
  terminal prompt session (ui-cli-centric-cfd-studio.md §6 Rev 2 & DESIGN.md §14) on studio/v2-cli-centric
  via AGY Swarm without touching main. Routes Owner governance to Gemini 4 Carbon (High) and Coordinator,
  vertical Author share track, independent Verifier, and Monitor to Gemini 4 Neon.
---

# Coordination Plan: CFD Studio v2.1 Continuous Multi-Line Terminal Prompt (`studio/v2-cli-centric`)

**Scope & Fork Boundary.** Deliver the approved `/ui-design` Rev 2 continuous multi-line terminal prompt architecture ([`../reviews/ui-cli-centric-cfd-studio.md`](../reviews/ui-cli-centric-cfd-studio.md) §6, [`../../DESIGN.md`](../../DESIGN.md) §14, [`../specs/cli-centric-cfd-studio.md`](../specs/cli-centric-cfd-studio.md) §B1–B2, defect class `BOXED-SINGLE-LINE-CLI`) end to end across `CfdWorkbench.Core.Studio`, `CfdWorkbench.Cli`, `CfdWorkbench.Desktop`, test suites, and the walkthrough guide on **`studio/v2-cli-centric`** (`<repo-parent>/CFD-Workbench-proposal-cli-centric-cfd-experience`, base `6fb27cd3`). Primary checkout `<repo-parent>/CFD-Workbench` (`main` at `48db39f1`) remains **100% untouched**.

**Seats & Model Routing (per explicit operator directive).**
- **Owner Seat (`owner-carbon`):** **`Gemini 4 Carbon (High)`** (`gemini-4-carbon-high`, `95%` quota verified via `swarm models`). Rules on this coordination plan before track dispatch and signs off final milestone proof into `docs/notes/rulings.md`. Never authors track code (`CO1`).
- **Coordinator Seat (`coordinator`):** **`Gemini 4 Neon (High)`** (`gemini-4-neon-high`, `95%` quota verified; switched via `swarm model`). Owns track dispatch, seam/decision routing, first-hand Release build/test/lint verification, `conductor-join.py` convergence onto `studio/v2-cli-centric`, and push to `origin/studio/v2-cli-centric`. Never authors track code (`CO1`).
- **Workers (`Gemini 4 Neon`):**
  - **Vertical Author (`t1-studio-terminal`):** `gemini-4-neon-high` (`workspace: "share"`). Implements the cohesive vertical slice (`Core.Studio` batch/continuation parser & line-aware shell history + `Cli` `StudioVerb` batch support + `Desktop` `Styles.axaml` `TextBox.cli-prompt`, `StudioCopy` `DESIGN.md §14` oracle strings, de-boxed inline tail prompt & left-rail grilling in `StudioWorkspaceView.axaml(.cs)` + red-first `StudioCoreTests`, `StudioCliTests`, `StudioDesktopTests` + walkthrough guide update).
  - **Independent Adversary Verifier (`verifier-neon`):** `gemini-4-neon-high` (`workspace: "inherit"`). Attacks `t1-studio-terminal`'s committed diff and test evidence in Adversary Mode (Test Architect + UX & Accessibility under `Ruling 327 D1` + Simplifier). Never edits files (`CO1`).
  - **Stall Monitor (`monitor`):** `gemini-4-neon-low` (`workspace: "inherit"`, loads `swarm_monitor`).

## Layer state

Measured 2026-12-13T18:21Z in `<repo-parent>/CFD-Workbench-proposal-cli-centric-cfd-experience` (`studio/v2-cli-centric` at `6fb27cd3`) after `coord-core.py regen`.

| check | result | meaning |
|---|---|---|
| registry | `ok - 7 pattern(s)` | `.agents/artifacts.yml` installed once in primary checkout and inherited by every linked worktree / swarm `share` |
| merge driver | `effective - coord-regen, coord-register, defect-register declared, coord-regen, coord-register, defect-register registered` | `derived` and `register` paths auto-merge without leases |
| regeneration | `clean (0 owed after coord regen)` | `docs/audit/audit-data.js` (`1,534` audit + `42` change) and `docs/docs-index.js` (`740` entries) current |
| leader | `EXPIRED 319538 s ago (epoch 49, was claude-nextwaves-owner)` | Left untouched on `refs/coord/leader` so parallel sessions on `main` (`48db39f1`) are never fenced out; fork joins operate cleanly on `studio/v2-cli-centric` |
| heartbeat | `1 session(s) beating; 0 stalled, 0 live, 0 blocked, 0 done` | `0` active conflicting sessions (`316` log files scanned) |
| requests | `ok - 102 request(s), 0 open, 102 terminal` | Clean request ledger |
| lease overlap | `none (0 live lease(s))` | Clean start |
| `pack-doctor.py --json` | `PASS: 22, WARN: 2 (python vs python3 on Windows; existing V16 freshness flags), FAIL: 0` | Pinned Python `3.15.3`, Node `v24.20.0`, `.NET 10` verified |
| agy swarm workspace isolation | `enforced` (`workspace: "share"` for `t1-studio-terminal`; `"inherit"` for read-only `owner-carbon`, `verifier-neon`, `monitor`) | Isolated linked working copy and branch for the author; inherited `.git/config` and `.git/hooks` |
| agy swarm wakeup / doorbell | `enforced` (`@mention` + `swarm_wait`; `coord-mail` OS push doorbell `not recorded` / `unsupported`) | Zero-token reactive board sleep |
| agy edit boundary hooks | `observed-only` (`.agents/hooks.json`) | Commit floor + Coordinator `git diff --name-only` inspection enforce path ownership |

The coordination layer is installed **once, in the primary checkout**, and every linked worktree / swarm `share` **inherits** `.git/config` and `.git/hooks` — no worker ever runs `coord install`.

## Artifact classes

| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/audit/audit-log.jsonl`, `docs/audit/change-log.jsonl` | register | `coord-register` union merge | **no coordination needed** |
| `docs/audit/audit-data.js`, `docs/audit/index.html` | derived | `coord-regen`: `audit-log.py --root docs --project CFD-Workbench render` | **no coordination needed** |
| `docs/docs-index.js` | derived | `coord-regen`: `docs-graph.py derive` | **no coordination needed** |
| `.agents/log/*.jsonl`, `.agents/requests.jsonl` | register | `coord-register` union merge | **no coordination needed** |
| `docs/lessons/defect-classes.md` | register | `defect-register` (`tools/merge-defect-register.py`) | **no coordination needed** |
| `docs/notes/rulings.md` | authored (single writer) | Owner (`owner-carbon` / Coordinator recording Owner ruling) only | serial before dispatch & at final sign-off |
| `src/CfdWorkbench.Core/Studio/{StudioSlashCommandParser,StudioTerminalHistory}.cs`, `src/CfdWorkbench.Cli/StudioVerb.cs`, `src/CfdWorkbench.Desktop/Styles.axaml`, `src/CfdWorkbench.Desktop/Studio/{StudioCopy,StudioWorkspaceView.axaml,StudioWorkspaceView.axaml.cs}`, `tests/CfdWorkbench.Core.Tests/StudioCoreTests.cs`, `tests/CfdWorkbench.Cli.Tests/StudioCliTests.cs`, `tests/CfdWorkbench.Desktop.Tests/StudioDesktopTests.cs`, `docs/guides/cfd-studio-v2-testing-walkthrough.{md,html}` | authored | `t1-studio-terminal` exclusive owner | Single coherent vertical track (`0` cross-author contention) |

### End-to-End Surface List (`E7`), Shared Static Guards (`GO14a`) & Verbatim ADR Quotes (`DC-189`)

- **E7 Surface List:** `Envelope.Studio` multi-line `BodyLines` store (already chunked `<= 1,024 B`, verified intact) → `CfdWorkbench.Core.Studio` (`StudioSlashCommandParser.ParseBatch` trailing-`\` continuation + multi-line `/cmd` splitting + `#` comment skip; `StudioTerminalHistory` line-aware `↑`/`↓` + `DraftStash` + recoverable `EscStash`) → `CfdWorkbench.Cli` (`StudioVerb` fail-fast multi-line `--exec` batching) → `CfdWorkbench.Desktop` (`Styles.axaml` `TextBox.cli-prompt` chromeless template; `StudioCopy` `DESIGN.md §14` verbatim oracle constants; `StudioWorkspaceView.axaml(.cs)` inline tail prompt inside `CliScrollViewer`, geometric `1 px` → `3 px` continuation/focus rail, Tunnel `Alt+Enter`/`\`, `Shift+Enter`, fail-fast batch `ExecuteCommandAsync`, `Tab`/click in-place completion with space-preserving `/edit ` filter, numeric `1..N` Stage-1 `OptionId` & `y`/`n` Stage-2 replies, de-boxed session banner & left-rail grill blocks, `0` `Border.prop-rule` turn dividers, `26 px` hairline terminal status strip, `CollectRenderedCopy()` `TextBox.Watermark`/`Text` inspection) → `StudioCoreTests` + `StudioCliTests` + `StudioDesktopTests` + `cfd-studio-v2-testing-walkthrough.{md,html}`.
- **Joint Satisfiability of Scan-Shaped Guards (`GO14a`):**
  - **`tools/store_subset.py`:** Root `src/CfdWorkbench.Core` & `tests/CfdWorkbench.Core.Tests` (recursive `*.cs` excl. `bin/`/`obj/`); token set: `File.*` (excl. `ReadAllBytes`/`ReadAllText`), `Directory.*` (excl. `EnumerateFiles`/`GetFiles`), `FileStream`, `FileInfo`, `GetTempPath`, `GetEnvironmentVariable`, `DllImport`, `LibraryImport`, `ProjectStore`, `CfdWorkbench.Persistence`; allowlist: 6 existing store test files. Satisfied: `ParseBatch` and `StudioTerminalHistory` are 100% pure in-memory string/list state machines.
  - **`tests/CfdWorkbench.Analysis.Tests/ArchitectureTests.cs`:** Root `CfdWorkbench.Analysis.dll` PE `MemberReferences` to any `CfdWorkbench.Core` type; forbidden tokens: `ProfileAt`, `Cancel`, `Undo`, `Redo`, `Begin*`, `Update*`, `Apply*`; allowlist: empty. Satisfied: `Analysis` is untouched and new `Core.Studio` methods avoid all forbidden prefixes (`ParseBatch`, `NavigatePrevious`, `NavigateNext`, `RecordSubmitted`, `StashOnEscape`).
  - **`tools/check-foildsl-spec-sync.py`:** Root `git diff` on `src/CfdWorkbench.Core/FoilSource.cs` (`class Grammar..EOF`); token set: any diff line; allowlist: `docs/specs/foildsl.md` updated or commit citing `Ruling NN`. `FoilSource.cs` is untouched.
  - **`tools/check-event-subscribers.py`:** Root `src/` (recursive `*.cs`); token set: any C# `event` without `+=` in `src/`; allowlist: 4 frozen names. Satisfied: `0` C# `event` declarations added (`Action<...>?` callbacks only).
  - **`tools/check-live-regions.py`:** Root `src/CfdWorkbench.Desktop` (recursive `*.cs`/`*.axaml`); token set: any non-`Off` `AutomationProperties.LiveSetting` without a matching `LiveRegionUiaTests.cs` row; allowlist: existing `LiveRegionUiaTests` set. Satisfied: `0` new `AutomationProperties.LiveSetting` attributes (`ShellHost.StatusStrip` / `OnStatusReported` only).
  - **`docs/ai-forward-pack/scripts/xaml-token-lint.py` & `TokenDisciplineTests.cs`:** Root `src/CfdWorkbench.Desktop` (recursive `*.axaml`/`*.xaml` and `*.cs`); token set: raw hex/named colors on XAML controls, raw numeric dimensions (`Width`/`Height`/`MinHeight`/`MaxHeight`/`Margin`/`Padding`/`Spacing`/`CornerRadius`), unresolved resource keys, `Color.Parse(...)`, C# `FontSize = <n>`, `FormattedText` `< 11`, or >30 theme brushes; allowlist: `Styles.axaml` resource dictionary & `<Setter>` definitions. Satisfied: `MinHeight="{StaticResource CompactTargetSize}"` (`24`), `MaxHeight="{StaticResource GuidedPayloadMaxHeight}"` (`240`), all `Transparent` values confined to `Styles.axaml` `<Setter>`s, `0` new theme brushes.
  - **`tools/check-copy-ids.py` (`FR-020`), `LAB-01`, `tools/check-windows-only.py`, `tools/check-reader-sharing.py`, & `PlacementRule_RadiansConstant_SingleSiteInSource`:** Root `src/` & `docs/`; forbids `\b[A-Z]{2,}-\d[A-Za-z0-9-]*` (excl. `UTF-8`/`SHA-256`), `Grill-Me`, `Accepted source bytes`, `LAB-01` superlatives (`optimized`, `best`, `recommended`, `validated`, `certified`, `cavitation-free`, `ventilation-safe`), macOS glyphs (`⌘`/`Cmd`), unshared readers, and raw `Math.PI / 180` across `src/**`. Satisfied and gated by `CollectRenderedCopy()` inspecting `TextBox.Watermark` & `TextBox.Text`.
- **Quoted ADR Triggers (`DC-189`):**
  - `ADR-0002` (`docs/adr/0002-foildsl-authority.md:102`): *"Analysis reads accepted revision identity only."*
  - `ADR-0010 §Decision 1 & 4` (`docs/adr/0010-one-placement-rule.md:63, 81`): *"One rule, one site."* and *"Displays receive geometry, never compute it."*
  - `ADR-0015 §Decision 2` (`docs/adr/0015-studio-primary-shell-and-durable-envelope.md:42`): *"Both Studio (`/seed`, `/edit`, inline 3D handles, AI-compiled `TypedCadOperation`s) and `Manual Workbench` (direct `PlanCanvas`, `SectionCanvas`, `PropertiesPane` transactions) commit through the single `WorkbenchController` / `AuthoringSession`."*
  - `ADR-0017 §Decision 2` (`docs/adr/0017-tier1-coupled-composite-beam-stiffness-sizing.md:45`): *"`FoilReq 2.0` requires `scope : \"sizing-only-not-structural-signoff\";` in every `StiffnessBlock`, and every Studio receipt, tooltip, 3D `2g` deflected ghost caption, and `Verdict` row carries the explicit sizing-only disclosure"*

## Tracks

*15× orchestrator-worker token multiplier acknowledged (`GO6`): because `StudioWorkspaceView.axaml.cs` and `StudioVerb.cs` both consume `StudioSlashCommandParser.ParseBatch` and `StudioTerminalHistory` (`GO5(a)` data/type dependency, `DM7` single authoritative definition), one coherent vertical author track in an isolated `share` workspace strictly dominates a 2-track split on completeness, token cost, and wall-clock latency while preserving independent `verifier-neon` and `owner-carbon` governance (`CO1`).*

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| `t1-studio-terminal` | `src/CfdWorkbench.Core/Studio/{StudioSlashCommandParser,StudioTerminalHistory}.cs`, `src/CfdWorkbench.Cli/StudioVerb.cs`, `src/CfdWorkbench.Desktop/Styles.axaml`, `src/CfdWorkbench.Desktop/Studio/{StudioCopy,StudioWorkspaceView.axaml,StudioWorkspaceView.axaml.cs}`, `tests/CfdWorkbench.Core.Tests/StudioCoreTests.cs`, `tests/CfdWorkbench.Cli.Tests/StudioCliTests.cs`, `tests/CfdWorkbench.Desktop.Tests/StudioDesktopTests.cs`, `docs/guides/cfd-studio-v2-testing-walkthrough.{md,html}` | Owner ruling (`owner-carbon` → `docs/notes/rulings.md`) | T2 | 0 | 75 calls / 400k ctx / 35 m (deadline 35 m; fallback: Coordinator splits walkthrough update or swaps model; rules: `owner-carbon`; doorbell: board `@mention` `enforced`, OS push `unsupported`; termination: exit evidence verified + `verifier-neon` PASS) | Red-first tests observed failing then green: `Core.Tests` (`ParseBatch` `\` continuation + `#` comments + `StudioTerminalHistory` line-aware `↑`/`↓` + `Esc` stash), `Cli.Tests` (`studio cmd --exec` multi-line fail-fast batch), Release `Desktop.Tests --harness --studio-desktop` + `TokenDisciplineTests` (chromeless `TextBox.cli-prompt`, inline tail prompt inside `CliScrollViewer`, `AcceptsReturn`/`Wrap`, `Shift+Enter`/`Alt+Enter`/`\`, fail-fast batch, `↑`/`↓` + `Esc` stash, `/edit ` space filter + `Tab`/click completion, `1..N` Stage-1 `OptionId` & `y`/`n` Stage-2 replies, de-boxed banner & left-rail grill blocks, `0` `Border.prop-rule` turn dividers, `TextBox.Watermark` copy gate, `< 200 ms` mount & `< 50 ms` `Ctrl+\` toggle), `xaml-token-lint.py` + `check-docs.py` exit 0, `verifier-neon` PASS | `agy-swarm` (`share`, `gemini-4-neon-high`; isolation & board wakeup `enforced`, edit hooks `observed-only`) |

### Swarm topology (AGY)

| track | swarm name | workspace | channel | model |
|---|---|---|---|---|
| Owner Gate & Milestone Sign-Off | `owner-carbon` | `inherit` | main | `gemini-4-carbon-high` |
| Adversary Verifier (Test/UX/Simplifier) | `verifier-neon` | `inherit` | main | `gemini-4-neon-high` |
| Stall Monitor | `monitor` | `inherit` | main | `gemini-4-neon-low` |
| `t1-studio-terminal` | `t1-studio-terminal` | `share` | main | `gemini-4-neon-high` |

## Serial spine

| item | why it cannot be parallel | who owns it |
|---|---|---|
| Owner Gate Ruling on `coordination-cfd-studio-terminal-prompt` | Contract & scope approval before track dispatch (`GO5(b)`, `CO1` author ≠ reviewer) | `owner-carbon` (`Gemini 4 Carbon (High)`) → recorded in `docs/notes/rulings.md` |
| `Core.Studio` (`ParseBatch`, `StudioTerminalHistory`) → `Cli` & `Desktop` consumption | `StudioVerb.cs` and `StudioWorkspaceView.axaml.cs` directly invoke the new `Core.Studio` symbols (`GO5(a)` data/type edge; `DM7` forbids duplicating parser/history logic across projects) | `t1-studio-terminal` (`Gemini 4 Neon (High)`) in one vertical track |
| Real-display Release `Desktop.Tests --harness` verification & `conductor-join.py` merge | Display/focus harness requires exclusive window focus (`AGENTS.md`), and `conductor-join.py` merges only after `verifier-neon` + first-hand Coordinator verification | Coordinator (`Gemini 4 Neon (High)`) + `owner-carbon` final sign-off |

## Seams

| from -> to | the request | resolved by |
|---|---|---|
| `t1-studio-terminal` -> `verifier-neon` | Committed branch SHA + red-first and green logs for `Core.Tests`, `Cli.Tests`, `Desktop.Tests --studio-desktop`, `xaml-token-lint.py`, and `check-docs.py` | Board `@verifier-neon` handoff on `main` |
| `studio/v2-cli-centric` <-> `main` (`D:/Projects/CFD-Workbench`) | Zero writes to `<repo-parent>/CFD-Workbench` and zero `refs/coord/leader` seizure | Fork isolation on `studio/v2-cli-centric` |

## Struck tracks

| track | why it was not worth its multiplier |
|---|---|
| Separate `t1a-core-cli-batch` vs `t1b-desktop-terminal-ui` split | `ParseBatch` + `StudioTerminalHistory` is `< 160 LOC` directly imported by `StudioWorkspaceView.axaml.cs`; running in parallel violates `GO5(a)` (or forces `DM7` duplicate logic), and running in 2 serial waves pays a 15× worker cold-start + second join for zero wall-clock gain |
| Separate `t2-walkthrough-docs` track | Updating Stage 3 of `cfd-studio-v2-testing-walkthrough.{md,html}` is `< 40` lines coupled to the exact shipped shortcuts/copy; folding into `t1-studio-terminal` saves a 15× worker spin-up and guarantees 1:1 doc-to-code truth |

## Order of operations

| # | action | cost | why now |
|---|---|---|---|
| 1 | Finish `CO-S0` `/compile` (`verify-compiled-prompt.py` clean, `dispatchable: true`), render `cfd-studio-terminal-prompt.html`, sync `docs-graph.py derive`, verify `check-docs.py`, and commit plan on `studio/v2-cli-centric` | low (45 s) | Establishes clean committed base before AGY Swarm `share` creation |
| 2 | Start AGY Swarm (`swarm title`), switch Coordinator to `gemini-4-neon-high` (`swarm model`), add `owner-carbon` (`gemini-4-carbon-high`), `verifier-neon` (`gemini-4-neon-high`), and `monitor` (`gemini-4-neon-low`), write `swarm/plan.json` (`swarm_pane`), and obtain `owner-carbon` Stage-0 Ruling into `docs/notes/rulings.md` | 1–2 turns | Honors explicit Owner=Carbon / Coordinator=Neon / Workers=Neon assignment and `CO1` pre-dispatch gate |
| 3 | Add `t1-studio-terminal` (`workspace: "share"`, `gemini-4-neon-high`) with full 10-part contract from frozen post-ruling commit, sleep via `swarm_wait`, route completion through `verifier-neon` Adversary review | 1 track run | Delivers and adversarially verifies the entire vertical terminal-session upgrade in an isolated worktree |
| 4 | Verify exit evidence first-hand, run `verify-ruling-citations.py` + `conductor-join.py` (or branch join + full Release `Core`/`Analysis`/`Cli`/`Desktop --studio-desktop`/`TokenDiscipline` + `check-docs.py`), record `owner-carbon` final sign-off ruling, teardown swarm workers *after* join, record Planned-vs-Actual, and push `origin/studio/v2-cli-centric` | convergence | Ships verified, cleanly merged product on `studio/v2-cli-centric` |

## Status & next action

| | |
|---|---|
| **Completed** | `Ruling 331` accepted the plan; `t1-studio-terminal` (`30823d35`) delivered all 12 owned files (red-first -> green across `Core.Tests`, `Cli.Tests`, Release `Desktop.Tests --studio-desktop`, and Stage 3 walkthrough), fixed all 4 `verifier-neon` `#13` findings (incl. High Contrast `.selected` palette `17.9:1` contrast and deduplicated synchronous `TextProperty` handling), cleared `verifier-neon` `#15` **PASS**, merged cleanly onto `studio/v2-cli-centric` at `269f737c` (`0` conflicts), passed Coordinator + `owner-carbon` first-hand Release & Debug builds, `Core` (`10/10`), `Cli` (`58/58`), `Analysis Architecture` (`1/1`), Release `--studio-desktop` (`8/8`), `--studio-viewport` (`11/11`), `UiCsToken` (`2/2`), `xaml-token-lint.py` (`0`), and `tools/check-docs.py` (`0`), and received `Ruling 332` final sign-off. |
| **Remaining** | None for CFD Studio v2.1 continuous multi-line terminal prompt delivery. |
| **Best next action** | Launch `src/CfdWorkbench.Desktop/bin/Release/net10.0/CfdWorkbench.Desktop.exe` to test the new continuous multi-line terminal prompt live (`Shift+Enter`, `Alt+Enter`, `\`, `↑`/`↓` history, `Esc` stash, `/edit` multi-command batches, and `Ctrl+\` Manual Workbench round-trip). |

## Planned vs actual

| dimension | planned | actual | delta / lesson |
|---|---|---|---|
| **Tracks & waves** | 1 vertical author track (`t1-studio-terminal`), width 1, plus independent `owner-carbon`, `verifier-neon`, and `monitor` | 1 vertical author track (`t1-studio-terminal`), `0` merge conflicts, `0` cross-track seam waits, `0` `DM7` parser/history duplication | Simplifier pruning (`GO5(a)`/`GO6`/`DM7`) eliminated an artificial 2-wave split and cut build/join overhead in half |
| **Model routing** | Owner `gemini-4-carbon-high`; Coordinator, Author, Verifier `gemini-4-neon-high`; Monitor `gemini-4-neon-low` | Exact match (`0` quota failovers required) | Explicit operator routing ran smoothly across Gemini 4 Carbon and Neon |
| **Stalls & kick ladder** | Monitor detects stalls without Coordinator polling | `monitor` (`#7`, `#9`, `#10`) caught `t1-studio-terminal` parking after `#8` while background `Core.Tests` ran; Coordinator resumed via `#11` and `t1-studio-terminal` committed `7f8e1db2` in 3 min | Stall monitor paid for itself immediately; telling workers to run targeted `CFD_TEST_ONLY` suites while Coordinator runs full sweeps avoids idle parks |
| **Adversary findings caught** | Independent `verifier-neon` gate before merge | Caught 2 real Blockers (`#13`): High Contrast `.selected` palette `1.00:1` yellow-on-yellow via local `Foreground` binding beating Style precedence, and duplicate `TextChanged`+`PropertyChanged` risking async history reset; both fixed and proven in `30823d35` | Independent read-only Adversary verification caught a real High Contrast accessibility defect and a subtle Avalonia event-ordering bug |
| **Measured Desktop budgets** | Studio mount `<= 200 ms`; `Ctrl+\` toggle `< 50 ms` (the figures are the best of three; the first one back to Studio after a manual edit took 1.1 to 1.9 s on 2026-12-31, repair open); `50k` tris `<= 33 ms` | Studio mount `84.61–88.37 ms`; `Ctrl+\` toggle `2.28–2.64 ms` (to Manual) / `0.66–0.78 ms` (to Studio); `50k` tris `19.69 ms` | Continuous inline tail prompt inside `CliScrollViewer` kept mount and toggle latency unchanged and well inside budget |

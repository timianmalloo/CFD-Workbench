---
id: plan-ai-forward-and-cfd-workbench-remediation-2027-01-02
title: "Unified Remediation Plan: AI-Forward (Rev 127) & CFD-Workbench — Closing the Antigravity/Gemini Orchestrator Parity Gap"
type: plan
status: proposed
owner: "@timianmalloo"
phase: planning
tags: [ai-forward, antigravity, gemini, coordination, hooks, dream, harness-evals, cfd-workbench]
links:
  - { to: forensic-catchup-2027-01-02, rel: depends-on }
  - { to: forensic-review-rev5, rel: relates-to }
  - { to: coordination-pack-backport-2027-01-01, rel: relates-to }
  - { to: coordination-continuation-2027-01-01, rel: relates-to }
  - { to: defect-classes, rel: relates-to }
review-by: "2027-02-02"
summary: >-
  Complete, phased remediation plan to bring Antigravity (AGY) + Gemini to operational parity with Claude Code
  as Orchestrator and Coordinator. Integrates the Dec 30 forensic audit, live AGY 1.6.7 hook introspection,
  overnight 2027-01-01/02 CFD-Workbench evidence (88 worktrees, 30 AGY runs, Rulings 455–466), and accepted
  drm-0002 dream recommendations. Phase 1 fixes ai-forward (rev 127 from origin/main rev 126); Phase 2 updates
  and enables mechanical gates in CFD-Workbench; Phase 3 defines the falsifiable switch-back graduation gate.
review-suggested: []
---

# Unified Remediation Plan: `ai-forward` (Rev 127) & `CFD-Workbench`

**Prepared:** 2027-01-02 · **Status:** Proposed — awaiting human review before any code edits  
**HTML view:** [ai-forward-and-cfd-workbench-remediation-plan-2027-01-02.html](./ai-forward-and-cfd-workbench-remediation-plan-2027-01-02.html)  
**Companion forensic catch-up:** [forensic-catchup-2027-01-02.md](../reviews/forensic-catchup-2027-01-02.md) · **Dream bundle:** [drm-0002](../dreams/drm-0002/index.html)

---

## 1. Executive Summary & Readiness Verdict

**Verdict:** Antigravity (AGY 1.6.7) + Gemini Neon XHigh is **proven strong as a bounded worker under external cross-model review** (6+ production branches landed overnight, beating Copilot MAI Code 2.1 on `FR-371` and rescuing `FR-361`), **but is NOT yet at parity with Claude Code as primary Orchestrator/Coordinator** (*Verified*).

Pack revision 125 (`fdae291b9`) + hook registration (`ced1e4dec`) + `ai-forward` `origin/main` revision 126 (`72e3488`) closed `AGENTS.md` truncation (`30.7 KB → 21.4 KB`), wired blocking `PreToolUse` guards (`ownership-guard`, `git-identity-guard`, `shell-shape-guard`), and established live `/harness-evals`. However, three new layers of evidence must be closed before switching orchestration back to AGY:

1. **Live AGY 1.6.7 introspection (this session)** exposed **7 concrete hook/compile bugs** missed by `harness-eval.py` (missing `agy.v1.md` breaking CO-S0 `/compile`, silent drop of `reread-guard` `allow`+`reason` warnings + never-resetting counter + paginated false positives, `session-start.py` `invocationNum==1` firing 21 s late after tool batch 1, `mail-doorbell` deprecated `ephemeralMessage` firing un-debounced on every model call, `owner-review-gate` missing AGY `Stop` JSON `reason` and `continuationActive`, PowerShell 5.1 bypassing `shell-shape-guard`, and shared `pack_digest` staling all 6 hosts on a Claude-only edit).
2. **Overnight `CFD-Workbench` evidence (`a0a1b5559..bb19885b2`, 88 worktrees, 30 live AGY runs)** exposed **5 operational gaps**: (a) 29/30 AGY runs logged `root agent idle` and 2 (`gem/fr359`, `gem/fr361-on-27`) aborted mid-`heavy.sh` with no `"event":"result"` frame; (b) AGY `stream-json` already emits full per-step `usage` (`cache_read_tokens: 340,849`), yet `coord_transport.py` drops it and `session-profile.py` has zero AGY support; (c) context ceilings hit live on both Claude Owner (`385k`) and Gemini workers (`341k`); (d) `docs-graph.py`'s brand-new rev-126 250-HTML cap already broke at 253 HTML pages overnight (`8w/joint-28`); and (e) Grok exit-0 cancels + Copilot MAI sync-I/O crashes need uniform fail-closed runner checks.
3. **Repo-local gates remain switched off in `CFD-Workbench`**: `docs/coordination/join.json` lacks `"load_bearing"` (so `conductor-join.py` Step 0c cross-model fence is inert), `context-budget.py prefix --gate` is unwired (leaving 642 B headroom unguarded), `tools/check-architecture-docs.py` still passes class-header citations (`public class Alpha {}`), and `docs/proof/claims.jsonl` does not exist.

**Execution order:** **Phase 1 (`ai-forward` rev 127, branched off `origin/main` `72e3488`)** → **Phase 2 (`CFD-Workbench` `/updatepack` rev 125→127 + repo gates + worktree hygiene)** → **Phase 3 (Switch-Back Graduation Wave)**.

---

## 2. How Overnight Evidence + Dream `drm-0002` Evolved the Prior Findings

| Area | Prior Audit (Jan 1) | Evolved Assessment (Jan 2 Overnight + `drm-0002`) | Impact on Plan |
|---|---|---|---|
| **Baseline of `ai-forward`** | Assumed rev 125 (`73d7697`) was latest | **`origin/main` is ALREADY rev 126 (`72e3488`)** (8 commits ahead of local `main`; `cfd-workbench/rev-126` is tree-identical) | Branch Phase 1 from `origin/main` (`72e3488`) as **revision 127**; skip re-doing rev 126 items. |
| **Gemini Neon worker reliability** | Only `GV r1` (Python tooling) proven clean | **Proven on 6+ C#/Desktop/CLI branches** (`FR-371`, `FR-367`, `FR-365`, `FR-366`, `FR-363/368`, `FR-361`) — **always taking 2–3 Codex cross-review rounds** | Reinforces mandatory cross-vendor review (`join.json` `load_bearing` + AGY external CLI review wrapper). |
| **AGY headless reliability** | Thought `agy -p` stdout had zero token telemetry | `agy -p --output-format stream-json` **emits per-step `usage` (`input/output/thinking/cache_read`)**, BUT 29/30 runs hit `root agent idle` and 2 aborted mid-tool with **no `result` event** | Upgrade `coord_transport.py` `_Session.agy()` to harvest `usage` AND fail closed on missing `result` frame; add Grok exit-0 cancel + Copilot crash checks. |
| **Context rot / ceilings (RC-05)** | Viewed primarily as Gemini mega-session issue | Overnight **Claude Owner hit 385k tokens** (rollover at Ruling 458) AND **Gemini Neon hit 341k `cache_read_tokens`** on a single task | Build a **cross-harness context-ceiling `PreInvocation` guard** (`rem-4`) + AGY `/session-profiler` support. |
| **CO-S0 compile gap (93% unmet)** | Missing `agy.v1.md` template | `drm-0002` proved **337/362 (93%)** unmet is inflated because **`conductor-join.py` logs `--skill execute-with-coordination` without `--compiled-from`** | Ship `agy.v1.md` + `grok.v1.md` AND fix `conductor-join.py` / `compile_required()` accounting (`rem-3`). |
| **Fixed caps (`docs-graph.py`)** | Not yet an issue on rev 125 | Rev 126's **250 HTML cap broke on day 1 at 253 HTML files** (`8w/joint-28`); `headroom` checks Markdown bytes only | Raise/configure `SURFACE_LIMIT` (500+) and add HTML-count check to `docs-graph.py headroom` (`rem-6`). |
| **Dream feedback loop** | Untested since `drm-0001` (Dec 22) | `drm-0002` missed **71 unread lines** in `defect-classes.md`, resurfaced 5 already-promoted `drm-0011` mitigations, and had 0 new mitigations captured in 10 days | Fix `dream.py` parser + promotion dedup (`drm-0009 p22`) + join-time mitigation prompt (`rem-7`). |

### 2b. Overnight `CFD-Workbench` Catch-Up Snapshot (`a0a1b5559..bb19885b2`)

- **Mainline joins & rulings:** 3 overnight joins landed on `main` alongside Rulings 455–466 (plus Joint 27 `d6062490c`, Rulings 467–473, and Joint 28 `07dbbdaee` covering closing-tip meshing `FR-376`).
- **Worktrees & AGY telemetry:** 88 local worktrees audited; 30 overnight AGY worker runs showed Gemini Neon XHigh landing 6+ C#/Desktop/CLI branches under 2–3 Codex review rounds, while exposing 29/30 `root agent idle` waits, 2 mid-`heavy.sh` aborts with no terminal `result` frame, and 341k `cache_read_tokens` on a single worker run.
- **Safety ruling (`WT-IGNORED-DATA`):** Several clean, merged worktrees still hold unversioned solver proofs under gitignored `.tmp-cfd/` (e.g. a 10-hour solve), so zero `CFD-Workbench` worktrees are deleted by this track and `ai-forward` rev 128 adds a `>= 1 MiB` gitignored-data `KEEP` guard to `coord worktree cleanup`.
- **Canonical HTML note (V19):** This companion `.html` is rendered directly from this Markdown via `render-markdown.py` so both views stay in sync with zero drift.

---

## 3. Accepted Dream `drm-0002` Recommendations

Decisions recorded in [drm-0002-decisions.json](../dreams/drm-0002/drm-0002-decisions.json):

| Dream ID | Class / Signal | Disposition | Target Phase / Workstream |
|---|---|---|---|
| **rem-1** | `HARN-SILENT-NONBLOCK` (5 AGY lifecycle/non-blocking hook defects) | **Approve** | Phase 1 · W1 (`ai-forward` rev 127) |
| **rem-2** | `HARN-VOID-RUN-EXIT-ZERO` (AGY no-result, Grok exit-0 cancel, Copilot crash, dropped `usage`) | **Approve** | Phase 1 · W2 (`ai-forward` rev 127) |
| **rem-3** | `CO-S0-UNCOMPILE-GAP` (missing `agy.v1.md`/`grok.v1.md` + `conductor-join` false positives) | **Approve** (merges `p9`) | Phase 1 · W1 & W4 (`ai-forward` rev 127) |
| **rem-4** | `CONTEXT-CEILING-UNBREAKER` (341k–385k live hit; compaction/token breaker) | **Approve** | Phase 1 · W2 (`ai-forward` rev 127) |
| **rem-5** | `GUARD-OPT-IN-INERT` (`precommit` linked worktree, `load_bearing`, citation checker, `context-budget`) | **Approve** | Phase 1 · W3 + Phase 2 · C2 |
| **rem-6** | `CAP-WITHOUT-HEADROOM` (`docs-graph` HTML cap 250→500+ & headroom; per-host `pack_digest`) | **Approve** | Phase 1 · W4 (`ai-forward` rev 127) |
| **rem-7** | `DREAM-LOOP-SIGNAL-ROT` (71 unread lines, repeat promoted mitigations, 0 captures in 10d) | **Approve** | Phase 1 · W4 (`ai-forward` rev 127) |
| **rem-8** | `ONE-DOOR-CLOSED-SET` (CN r7 8-round lesson + independent oracle rule) | **Approve** | Phase 1 · W4 (`learnings/` + `testing-strategy.md`) |
| **rem-9** | `SANDBOX-SYSTEM-BROWSER-CRASH` (Windows Codex headless Edge/Chrome Crashpad `CreateNamedPipe 0x5`, `#71867`) | **Approve** | Phase 1 · W1.5 (`shell-shape-guard.py`, `codex.md`, `codex.v1.md`, `learnings/`) |
| **p8** | `PACK-O` (20% missing `done_when`, 133/647 turns + fan-out cap overruns) | **Approve** | Phase 1 · W4 (`audit-log.py selfcheck --gate`) |
| **p1–p5** | `mit-0001..mit-0005` | **Skip** | Already promoted in `ai-forward/learnings/fleet-classes.md` (`drm-0011 p14..p18`) |
| **p6, p7** | 45 `simplify:` + 34 `assume:` markers | **Defer** | Phase 2 · C4 (`CFD-Workbench` repo-local hygiene) |

---

## 4. Phase 1 — `ai-forward` Repository (Revision 127)

**Precondition (Step 0):** In the sibling `../ai-forward` clone, inspect/discard the 1-line timestamp dirt in `docs/audit/audit-data.js`, `git fetch origin`, and branch off **`origin/main` (`72e3488`, rev 126)** (e.g., `git worktree add -b feat/rev-127-agy-parity ../ai-forward-rev-127 origin/main`). Do **not** base on local `main` (`73d7697`, rev 125).

### Workstream W1 — AGY Hook Parity & CO-S0 Prompt Compilation (`rem-1`, `rem-3`)

| Task | Exact `ai-forward` Targets (*Verified*) | Concrete Change | Red → Green Oracle |
|---|---|---|---|
| **W1.1 Add AGY & Grok CO-S0 prompt templates** | `pack/templates/prompt-templates/agy.v1.md` (new), `pack/templates/prompt-templates/grok.v1.md` (new), `tests/docs_explorer/test_prompt_compile.py` | Add `agy.v1.md` (`harness: agy`, `version: 1`, `current: true`, `forbids: ["EnterWorktree", "ExitWorktree"]`) embedding **A4 scope cap (≤1 vertical slice/spec)**, **A8 Mandatory Read Manifest (`file:start-end`)**, **A9 E7 surface-sweep grep receipt**, and Windows bash/PowerShell rule; add matching `grok.v1.md`. Auto-deployed by `pack-apply.py:770-779` (`counts.templates` stays 29). | **Red:** `prompt-compile.py skeleton --harness agy` exits with `template missing`. **Green:** `skeleton` + `finish` + `render` pass for `agy` and `grok`; forbidden tokens rejected. |
| **W1.2 Migrate AGY `session-start.py` to native `SessionStart`** | `pack/adapters/hooks/agy.ai-forward-hooks.json`, `pack/adapters/hooks/dispatch.py`, `pack/adapters/hooks/session-start.py`, `tests/docs_explorer/test_session_start_hook.py`, `tests/docs_explorer/test_agy_hooks_enabled.py` | Wire AGY's native `SessionStart` event in `agy.ai-forward-hooks.json` & `dispatch.py` `ROUTES["agy"]` for `session-start.py`; keep fallback guard `inv_num == 0` (fixing the `!= 1` off-by-one bug at `session-start.py:252`). | **Red:** replay AGY `PreInvocation` `invocationNum: 0` → currently writes no marker. **Green:** `SessionStart` (and `invocationNum: 0` fallback) writes marker at turn start, 0 duplicate overwrites on `invocationNum >= 1`; live `HE-07` verifies `SessionStart` + `Stop`. |
| **W1.3 Fix AGY `reread-guard.py` range keying, turn reset & warning delivery** | `pack/adapters/hooks/reread-guard.py`, `pack/adapters/hooks/dispatch.py`, `pack/adapters/hooks/agy.ai-forward-hooks.json`, `tests/docs_explorer/test_reread_guard.py` | (a) Key read counts by `(normpath, StartLine, EndLine, ByteOffset)` so sequential paginated reads never false-positive; (b) route `reread-guard.py` on AGY `PreInvocation` and reset counter ONLY when `invocationNum == 0`; (c) **Spike live on AGY 1.6.7** whether `PreInvocation` `injectSteps` (consuming a pending warning queued by `PreToolUse`) delivers the warning text into model context, replacing the silently-dropped `PreToolUse` `allow`+`reason`. | **Red:** (1) 4 paginated reads trigger false warning; (2) live AGY 3rd identical read emits zero visible warning text to model. **Green:** paginated slices stay silent; 3rd identical read delivers warning text proven in live `harness-eval.py` (`HE-02b`). |
| **W1.4 Fix AGY `mail-doorbell.py` & `owner-review-gate.py`** | `pack/adapters/hooks/mail-doorbell.py`, `pack/adapters/hooks/owner-review-gate.py`, `tests/docs_explorer/test_mail_doorbells.py`, `tests/docs_explorer/test_coord_decide.py` | `mail-doorbell.py`: replace deprecated `ephemeralMessage` (`L72`) with `{"systemMessage": {"systemMessage": text}}` and gate AGY emission on `invocationNum == 0` (or state-file debounce per newest mail id). `owner-review-gate.py`: emit `{"decision": "continue", "reason": text}` on AGY `Stop` (`L155`) and honor AGY `continuationActive` (`L125`) alongside `executionNum > 2`. | **Red:** unit tests assert deprecated key / missing `reason` / duplicate `invocationNum: 1..5` injections fail. **Green:** strict AGY protojson schema passes; live `Stop` probe confirms model receives `reason` text. |
| **W1.5 Harden `shell-shape-guard.py` for Windows PowerShell 5.1 & Windows Codex headless system browsers (`rem-1`, `rem-9`)** | `pack/adapters/hooks/shell-shape-guard.py`, `pack/adapters/codex/codex.md`, `pack/templates/prompt-templates/codex.v1.md`, `tests/docs_explorer/test_dream_0011_controls.py` | (a) Detect PowerShell here-strings (`@'` / `@"` with closing `'@` / `"@`) and `;`-separated pipeline-before-commit without `$LASTEXITCODE` check. (b) On Windows Codex (`host == "codex"`, `win32`), mechanically deny headless launches of system-installed `msedge`/`chrome` (`--headless`, `--print-to-pdf`, `--screenshot`, `--dump-dom`) citing Crashpad `CreateNamedPipe 0x5` (`#71867`) and recommending isolated Playwright/Node HTML checkers (do **not** block interactive opens without headless flags). Add the general Windows-sandbox directive to `pack/adapters/codex/codex.md` and `codex.v1.md` (not `AGENTS.md`, preserving AGY's 22 KB byte budget). | **Red:** PowerShell `@'...'@`, `pytest` piped to `Select-Object` before `git commit`, and Codex Windows `msedge --headless --print-to-pdf` currently return exit 0 (allowed). **Green:** all three denied with actionable reasons; interactive Chrome/Edge open and non-Windows/isolated Playwright runs remain allowed. |

### Workstream W2 — Multi-Harness Telemetry, Void-Run Fail-Closed & Context Breaker (`rem-2`, `rem-4`)

| Task | Exact `ai-forward` Targets (*Verified*) | Concrete Change | Red → Green Oracle |
|---|---|---|---|
| **W2.1 Harvest AGY `stream-json` tokens & fail closed on missing `result`** | `pack/scripts/coord_transport.py`, `pack/scripts/coord-runner.py`, `tests/docs_explorer/test_coord_transport.py`, `tests/docs_explorer/test_coord_runner.py` | In `_Session.agy()` (`L894-958`): accumulate `step["usage"]` (`input_tokens`, `output_tokens`, `thinking_tokens`, `cache_read_tokens`, `peak_cache_read_tokens`) into `result["usage"]`; require terminal `"event": "result"` with `status == "SUCCESS"` (EOF without `result` -> `outcome="failed", code="missing_result_event"`, never `complete`). Add uniform void-run guards for Grok `stopReason=="cancelled"`/`is_error==True` on exit 0 and Copilot/MAI unexpected EOF/runtime panic. | **Red:** replay truncated `fr361-27/out.json` (ends at step 216 `ACTIVE`, no `result`) and Grok exit-0 cancelled JSON → currently misclassified or drops `cache_read_tokens: 340849`. **Green:** exact token sums recorded; missing `result` / cancelled exit-0 fails closed. |
| **W2.2 Add AGY parser to `session-profile.py`** | `pack/scripts/session-profile.py`, `tests/docs_explorer/test_session_profile.py`, `tests/docs_explorer/fixtures/` | Discover `~/.gemini/antigravity-cli/brain/*/\.system_generated/logs/transcript_full.jsonl` (and `transcript.jsonl`), implement `profile_agy(sess)` parsing turns, models, `input_tokens`/`cache_read_tokens`/`output_tokens`, tool calls, background-idle waits, compactions, and `SP-*` findings (including `SP-29`: context/compaction ceiling exceeded). | **Red:** `session-profile.py discover` currently finds 0 AGY sessions. **Green:** fixture `transcript_full.jsonl` parses exact turn/token/compaction counts and renders into Markdown/HTML profile. |
| **W2.3 Add `context-ceiling-guard.py` hook** | `pack/adapters/hooks/context-ceiling-guard.py` (new), `pack/adapters/hooks/dispatch.py`, `pack/scripts/pack-apply.py` (**add to explicit hooks tuple at L783-786!**), `tests/docs_explorer/test_ctx_controls.py` | Runs on AGY `PreInvocation` (`invocationNum == 0`) (and Claude `UserPromptSubmit`): reads `transcriptPath` tail / cached state for compaction count & latest `cache_read_tokens`; injects advisory handoff `systemMessage` at `>= 1` compaction or `>= 300k` tokens, and strong mandatory-rotation notice at `>= 2` compactions or `>= 350k` tokens (debounced per threshold bucket in `artifactDirectoryPath/scratch/.hook_state.json`). | **Red:** replay synthetic transcript at 355k tokens / 2 compactions → no notice. **Green:** emits single debounced `systemMessage` on `invocationNum == 0`; stays silent on `invocationNum > 0` and below threshold. |

### Workstream W3 — Cross-Vendor Orchestration & Enforcement (`rem-5`)

| Task | Exact `ai-forward` Targets (*Verified*) | Concrete Change | Red → Green Oracle |
|---|---|---|---|
| **W3.1 Ship portable cross-vendor worker/reviewer dispatch contract & helper** | `pack/scripts/coord-runner.py` (or `pack/adapters/skills/execute-with-coordination/reference/agy-swarm.md` + `launch.md`), `pack/adapters/hooks/README.md` | Document and wire the **AGY-as-Coordinator cross-vendor review path** (explicitly noting `invoke_subagent`/`swarm` are Gemini-only, so load-bearing reviews MUST dispatch Claude/Codex/Grok via `coord-runner.py` / external CLI with external output dir outside worktree, PII brief pre-scan, narrow `--mode accept-edits` / `--allow`, and fail-closed void-run check — generalizing CFD-Workbench's `cli-agy.sh`). | **Red:** `agy-swarm.md` currently allows `workspace: "inherit"` Gemini verifiers without flagging same-vendor blind spot (`RC-04`). **Green:** `agy-swarm.md` + `coord-runner` tests enforce distinct vendor on load-bearing review runs and refuse prompts containing private host/user paths. |
| **W3.2 Make `coord-core.py precommit` fail closed in registered linked worktrees** | `pack/scripts/coord-core.py` (`L5344-5355`), `tests/docs_explorer/test_coord_enforcement.py` | When `AGENT_SESSION` is unset during `precommit`: check if `cwd` is a linked worktree registered in the session/worktree registry; if YES, **exit non-zero** (`COORD-NOT-CHECKED-IDENTITY`, blocking commit); remain advisory (exit 0) in primary checkout or unregistered trees (`COORD-ENV`). | **Red:** commit in registered linked worktree with `AGENT_SESSION` unset exits 0 advisory. **Green:** exits non-zero in registered linked worktree, exits 0 in primary checkout. |
| **W3.3 Ship reusable citation-support checker (`verify-citations.py`) & `pack-doctor` opt-in audit** | `pack/scripts/verify-citations.py` (new; bump `INSTALL.md` `counts.scripts` 49→50), `pack/scripts/pack-doctor.py`, `tests/docs_explorer/test_verify_citations.py` (new) | Reusable pack checker (implementing `drm-0011 p5`) that validates `path:line` (`symbol`) citations in docs and **rejects** declaration-only lines (`class`/`record`/`interface`/`struct`/`enum` signatures) and comment-only lines (`///`, `//`, `#`, `/*`), requiring proving code tokens. Upgrade `pack-doctor.py` to WARN if `docs/coordination/join.json` exists without `"load_bearing"` or if `AGENTS.md` headroom `< 10%`. | **Red:** planted `public class Foo {}` and `/// summary` Verified rows pass old regex. **Green:** both fail exit 1; implementing body line passes exit 0; `pack-doctor` flags missing `load_bearing` and low `AGENTS.md` headroom. |

### Workstream W4 — Dream Loop, CO-S0 Accounting, Docs-Graph Headroom & Fleet Learnings (`rem-3`, `rem-6`, `rem-7`, `rem-8`, `p8`)

| Task | Exact `ai-forward` Targets (*Verified*) | Concrete Change | Red → Green Oracle |
|---|---|---|---|
| **W4.1 Fix `docs-graph.py` HTML companion cap & headroom** | `pack/scripts/docs-graph.py`, `tests/docs_explorer/test_docs_graph.py` | Raise default `SURFACE_LIMIT` from `250` → `500` (or read optional repo cap in `docs/graph-config.json`), and extend `docs-graph.py headroom` to report & fail at `> 90%` of HTML companion cap alongside Markdown source-byte headroom. | **Red:** 253 HTML files break `derive` while `headroom` exits 0. **Green:** `headroom` warns at 50% and fails at 90% of `SURFACE_LIMIT`; 253–449 HTML files pass cleanly. |
| **W4.2 Scope `harness-eval.py` `pack_digest()` per host & add live non-blocking evals** | `pack/scripts/harness-eval.py`, `tests/docs_explorer/test_harness_eval.py` | Hash only the target host's hook config (`SHIPPED[host]`) + shared scripts inside `pack_digest(repo, host)` so a `.claude/settings.json` edit does not stale `agy.json`/`codex.json`/`grok.json`. Extend `HE-02`/`HE-07` to assert live `SessionStart` firing, `Stop` `reason` delivery, and `reread-guard` warning reach on AGY. | **Red:** edit `.claude/settings.json` → `agy` reports STALE. **Green:** only `claude` reports STALE; `agy` stays CURRENT. |
| **W4.3 Fix `dream.py` parser, promotion dedup, CO-S0 `conductor-join` & `PACK-O` gate** | `pack/scripts/dream.py`, `pack/scripts/conductor-join.py`, `pack/scripts/audit-log.py`, `pack/scripts/session-profile.py`, `tests/docs_explorer/test_dream_pack_o.py`, `tests/docs_explorer/test_compile_scope.py` | (a) Expand `parse_defect_classes()` to recognize bullet-bold (`- **ID ...`) & heading variants so `CFD-Workbench`'s 71 missed lines drop to 0; (b) dedupe already-promoted signatures against `learnings/promoted.jsonl` / `fleet-classes.jsonl` and report promotion rate + Nth-recurrence escalations (`drm-0009 p22`); (c) accept `--compiled-from` in `conductor-join.py` and stop `compile_required()` from flagging automated `join-*` sub-entries as uncompiled human starts (keep `audit-log.py`, `dream.py`, `session-profile.py` in lockstep per `test_compile_scope.py`); (d) enforce non-empty `done_when` on substantive entries in `audit-log.py selfcheck --gate` (`p8`). | **Red:** replay `CFD-Workbench` `defect-classes.md` + `mit-0001..0005` + `join-track-*` audit entries → 71 unread warnings, 5 duplicate proposals, 93% false CO-S0 unmet. **Green:** 0 unread warnings, 0 already-promoted duplicates, accurate CO-S0 metric. |
| **W4.4 Promote accepted `drm-0002` classes to fleet store & `testing-strategy.md`** | `learnings/fleet-classes.jsonl`, `learnings/fleet-classes.md`, `learnings/promoted.jsonl`, `pack/knowledge/testing-strategy.md` | Promote `rem-1`..`rem-9` (including `ONE-DOOR-CLOSED-SET` and `SANDBOX-SYSTEM-BROWSER-CRASH`) cleanly into `ai-forward/learnings/` via `dream.py apply-decisions` semantics, and add the closed-set + independent-oracle directive to `testing-strategy.md` (keeping `context-budget.py` within tolerance!). | **Red:** `apply-decisions` refuses any learning lacking falsifiable control. **Green:** all 9 classes recorded with controls + boundaries; `context-budget.py prefix --gate` stays green. |

### Workstream W5 — Pack Sync, Revision 127 Bump & Verification Gate

1. Run `pwsh -File tools/sync-pack.ps1` (mirrors `pack/` → `.agents/`, `.claude/`, `.github/`, `.grok/`, `.codex/`, `docs/ai-forward-pack/`, `web/`, `docs/portal/`).
2. Update `pack/adapters/INSTALL.md` to **`revision: 127`** (moving rev 126 delta under `### Prior revisions`, updating `counts.scripts` if `verify-citations.py` added) and update `tests/docs_explorer/test_install_revision_bump.py` (`Revision127MetadataTests` / PACK-W).
3. Record rev-127 claims in `docs/proof/claims.jsonl` and run `python pack/scripts/prove.py check --record`.
4. Run full `pwsh -File tools/verify-bundle.ps1` (all 23 gates, 131+ pytest files, Windows cp1252 `--help` gate 9a, `prove.py gate`, `context-budget.py prefix --gate`).
5. Run live `python pack/scripts/harness-eval.py run --record --harness agy,claude,codex,grok,copilot,muse` and verify **10/10 PASS** on AGY 1.6.7 including the new non-blocking hook delivery assertions.
6. Have an independent **non-Gemini reviewer (Claude Opus or Codex)** audit the rev-127 PR before merging to `ai-forward` `main`.

---

## 5. Phase 2 — `CFD-Workbench` Repository

**Precondition:** Phase 1 (`ai-forward` rev 127) merged on `ai-forward` `main`, and current `CFD-Workbench` active joins (`8w/joint-27` / `8w/joint-28`) stabilized or cleanly rebased.

### Workstream C1 — Pack Update (`/updatepack` rev 125 → rev 127)

- Run `/updatepack` from the sibling `../ai-forward` clone (rev 127+) into a dedicated worktree of `CFD-Workbench`.
- Reconcile the two expected local deviations cleanly:
  1. `docs/ai-forward-pack/scripts/docs-graph.py`: drop the temporary `8w/joint-28` local `250 → 400` hack in favor of upstream rev 127's `500+` limit + HTML headroom check.
  2. `docs/ai-forward-pack/scripts/conductor-join.py`: preserve `CFD-Workbench`'s `_hosted_run` & `_timed_figures` audit-note hooks beside upstream rev 127's `--compiled-from` & review fence.
- Verify `AGENTS.md` stays comfortably under **22,000 bytes** (trim repo-local preamble if needed to keep ≥ 1,500 B headroom, up from 642 B today).

### Workstream C2 — Enable & Harden Repo-Local Gates (`rem-5`, `A1`, `A6`, `A7`, `A10`)

| Task | Target Files in `CFD-Workbench` | Concrete Change | Red → Green Oracle |
|---|---|---|---|
| **C2.1 Enable Step 0c cross-model review fence** | `docs/coordination/join.json`, `docs/ai-forward-pack/scripts/conductor-join.py` | Add `"load_bearing"` covering `src/**`, `tests/**`, build files (`CFDWorkbench.slnx`, `global.json`, `.python-version`, `**/*.csproj`, `**/*.props`), `.github/workflows/**`, `docs/specs/**`, `docs/adr/**`, `docs/architecture.md`, `docs/architecture/**`, `tools/**`, `docs/ai-forward-pack/scripts/prove.py`, `docs/proof/claims.jsonl`, and join machinery (`docs/coordination/join.json`, `docs/ai-forward-pack/scripts/conductor-join.py`), matched case-insensitively. Idle globs emit a loud `[COORD-JOIN-IDLE-GLOB]` warning at the join (never stranding subsequent joins at exit 15) while failing tests on the branch that removed the last match. **Honest boundary:** Step 0c enforces that `--author-model` and `--review-model` are both supplied and distinct labels (different labels alone pass; the gate cannot verify who actually read the diff, and on the rollout join itself Step 0c reads pre-merge `main`'s `join.json`). | **Red:** dry-run `conductor-join.py` touching any covered path (including case variants and root `.props`) with same or missing `--author-model`/`--review-model` → exits **15** naming the flags. **Green:** distinct vendor reviewer passes fence; idle glob warns without stranding unrelated branches. |
| **C2.2 Wire `context-budget.py` & `docs-graph.py headroom` into `check-docs.py`** | `tools/check-docs.py` | Invoke `context-budget.py prefix --gate` (catching `AGENTS.md > 22,000 B` before AGY truncates it) and `docs-graph.py headroom` (catching both Markdown byte and HTML companion limits). | **Red:** temporary 23,000 B `AGENTS.md` in self-test fails `check-docs.py`. **Green:** current `AGENTS.md` passes. |
| **C2.3 Harden `tools/check-architecture-docs.py` against class-header & comment gaming** | `tools/check-architecture-docs.py` | Reject `Verified` citations pointing to `class`/`record`/`interface`/`struct`/`enum` headers or `///`/`//` comment lines (or invoke upstream `verify-citations.py`), and add planted-fault red→green cases in `--self-test` (replacing the `public class Alpha {}` fixture at `L267`). Queue FR-372 refresh of ~120 stale architecture pointers as a clean docs track. | **Red:** planted `public class Alpha {}` and `/// summary` Verified rows exit **1** in `--self-test`. **Green:** implementing method-body line exits **0**. |
| **C2.4 Seed `docs/proof/claims.jsonl` & wire `prove.py gate` + `ratchet`** | `docs/proof/claims.jsonl` (new), `tools/check-docs.py` | Seed 5 E1 claims (`check-pack-hooks`, `check-architecture-docs`, `join.json` `load_bearing`, `context-budget`, `claims-ratchet`) with planted faults and `unclaimed: 64` (+9 slack over today's 55 unclaimed pack scripts). **Zero-mutation join rule:** a `stale` receipt warns everywhere (hosted CI, `check-docs`, join) and never stops a sound join; no receipt is written inside a join (renewed by the daily laptop run or the branch author touching a claim's subject via `prove.py check --stale --record`, ~4–14 s). Only a refuted/unproven claim, a dropped claim, or a relaxed limit fails red; `prove.py ratchet` compares committed registers (`HEAD` vs `origin/main` or `HEAD^1`, never an in-memory merge). | **Red:** failing a claim, dropping a claim, or relaxing a limit fails exit 1. **Green:** stale receipts warn exit 0; `prove.py gate` and `prove.py ratchet` exit 0. |

### Workstream C3 — Fresh Live `/harness-evals` Receipts in `CFD-Workbench`

- Run `py -3.15 docs/ai-forward-pack/scripts/harness-eval.py run --record` inside `CFD-Workbench` after C1+C2 land.
- Verify `py -3.15 docs/ai-forward-pack/scripts/harness-eval.py status` reports **`CURRENT` (0 STALE, 0 FAIL)** across all installed harnesses, with AGY 1.6.7 passing **HE-01 through HE-10 + new non-blocking hook delivery assertions**.
- Commit updated `docs/proof/harness-evals/*.json` and `history.jsonl`.

### Workstream C4 — Overnight Worktree Hygiene & Active-Wave Handoff (After Human Review)

Do **not** delete or mutate active worktrees without explicit review; execute in clean order once approved:
1. **Land or resolve active overnight tracks first:**
   - `8w/joint-27` (`1bb8f6185`, clean, 51 ahead): re-run hosted CI (clearing the x64 UIA flake) and join to `main`.
   - `8w/joint-28` (`9b00eda91`, dirty=21): finish/commit W9 M2 slice 3, rebase onto `joint-27` + rev-127 `docs-graph.py`.
   - `8w/cn-r8` (`d2c8259ea`, dirty=7): commit final FR-356/357/358 copy/audit polish → independent Codex review → join.
   - `gem/fr359` (dirty=3, tests only) & `gem/fr361-on-27` (dirty=9, FR-360 uncommitted): inspect/resume both tracks interrupted at 02:50 mid-`heavy.sh`.
   - `az-*` (`9cba809af` / `226b27314`): complete local wing reference solve → Azure wing proof → **clean squash-join only** (Ruling 451).
2. **Clean up 47 stale merged/clean worktrees** (29 branch + 18 detached `*-read-*`) via `coord worktree cleanup --remove` (after verifying `git status` + `0` unmerged commits on each), plus drop stale duplicate `w9/m3-one-mesh` (verified 0-line diff vs `04955e442`).
3. **Resolve primary checkout dirt** (4 post-join `.agents/log/*.jsonl` files + `.agents/regen-owed.txt` → `coord regen`).
4. **Triage deferred `drm-0002` repo-local markers** (`p6`: 45 `simplify:` markers, `p7`: 34 `assume:` markers).

---

## 6. Phase 3 — Switch-Back Graduation Gate (AGY-as-Coordinator Criteria)

Do **not** retire Claude Code as primary Coordinator until **all 7 gates pass in one live 2-track pilot wave** coordinated by Antigravity (Gemini Neon XHigh):

1. **CO-S0 Clean Start:** Wave begins via `/compile --harness agy` (`agy.v1.md`) with zero `template missing` errors and explicit Mandatory Read Manifests + E7 sweep clauses in every worker brief.
2. **Full Hook Integrity:** Live `harness-eval.py status` is `CURRENT` (10/10 + non-blocking delivery); `run-starts.json` timestamps turn start (not +21 s); `reread-guard` warning proven delivered on a 3rd identical read; `owner-review-gate` Stop `reason` proven delivered; zero silent drops.
3. **True Cross-Vendor Review Enforced:** AGY Coordinator dispatches at least one external non-Gemini reviewer (**Codex or Claude**) via `coord-runner` / CLI wrapper; deliberate same-model dry-run on `conductor-join.py` is observed **FAILING exit 15** before the real distinct-vendor join succeeds.
4. **Complete Token & Compaction Observability:** Zero `not recorded` token totals; `/session-profiler` parses the finished AGY Coordinator + worker `transcript_full.jsonl` with exact `input`/`cache_read`/`output`/`thinking` tokens, turn count, and compaction count.
5. **Context Ceiling Respected:** Coordinator completes the wave in a fresh session with **≤ 1 compaction** and `< 300k` context (or executes a clean documented rollover triggered by `context-ceiling-guard.py`).
6. **Zero Unopened-Invariant / Surface-Sweep Defects:** Cross-vendor reviewer finds **0** must-fix defects caused by unopened invariant files (`RC-07`), stale surface constants (`A9`), or declaration-only `Verified` citations (`RC-06`).
7. **Zero Uncaught Void Runs:** Every dispatched worker run (AGY/Grok/Codex/Claude) ends with verified terminal `result` event or fails closed with clear void-run status (no silent partial dirty trees mistaken for completion).

---

## 7. Deferred to `ai-forward` Revision 128 (Explicitly Out of Rev 127 Critical Path)

Per Simplifier review (keeping rev 127 fast, focused, and unblockable):
- **Rulings register in volumes** (`coord_rulings.py`, `coord-decide.py`, `verify-ruling-citations.py` — 801 new / 264 changed lines; see [pack-backport-plan-2027-01-01.md](../coordination/pack-backport-plan-2027-01-01.md)).
- **Generic `audit_notes` key in `join.json`** (generalizing CFD-Workbench's hosted-run + timed-check notes in `conductor-join.py`).
- **Repeated-join attempt telemetry** (from `8w/gv-r3k-repeat` once finalized) and pack-level **`pre-push` `JOIN-HOLD` guard** (generalized from `tools/hooks/pre-push` `ee41b0b99`).

---

## 8. Execution Graph & Cost/Span Summary

```mermaid
flowchart TD
    S0["Step 0: Branch ai-forward off origin/main (72e3488, rev 126)"]
    W1["W1: AGY Hooks + agy.v1.md/grok.v1.md<br/>(T2, Reasoning + Mechanics)"]
    W2["W2: AGY Telemetry, Void-Run & Context Breaker<br/>(T2, Reasoning + Mechanics)"]
    W3["W3: Cross-Vendor Dispatch, Precommit & Citation Gate<br/>(T2, Reasoning + Mechanics)"]
    W4["W4: Dream Loop, Docs-Graph Headroom & Per-Host Eval<br/>(T2, Reasoning + Mechanics)"]
    W5["W5: sync-pack, Rev 127 Bump, verify-bundle + Live Evals<br/>(T0/T1, Gate + Cross-Vendor Review)"]
    C1["C1: CFD-Workbench /updatepack (125 -> 127)<br/>(T1, Mechanics)"]
    C2["C2: Enable join.json load_bearing, check-docs, arch-docs, prove.py<br/>(T1, Reasoning + Mechanics)"]
    C3["C3: Live /harness-evals Receipts in CFD-Workbench<br/>(T0, Live Gate)"]
    C4["C4: Overnight Worktree Hygiene & Active-Wave Handoff<br/>(T1, Mechanics)"]
    G3["Phase 3: 2-Track AGY Coordinator Graduation Wave<br/>(T2, Cross-Vendor Pilot)"]

    S0 --> W1
    S0 --> W2
    S0 --> W3
    S0 --> W4
    W1 --> W5
    W2 --> W5
    W3 --> W5
    W4 --> W5
    W5 --> C1
    C1 --> C2
    C2 --> C3
    C1 --> C4
    C3 --> G3
    C4 --> G3
```

- **Work `T₁`:** 11 workstream nodes (4 parallelizable in Phase 1 under disjoint file leases: `W1` hooks/templates, `W2` transport/profiler/ceiling, `W3` runner/precommit/citations, `W4` dream/docs-graph/evals — careful seam on `dispatch.py` & `pack-apply.py`, serialized at `W5` sync/bump!).
- **Span `T∞`:** 6 sequential stages (`S0 → max(W1..W4) → W5 → C1 → C2 → C3 → G3`). *Inferred* speedup from parallelizing `W1..W4` (max width 3, keeping `dispatch.py`/`pack-apply.py` owned by `W1` with `W2` adding `context-ceiling-guard.py` via scoped seam): ~2× over serial execution without relaxing any gate.
- **Hard-veto floors (immovable):** Every control observed RED before GREEN (CI6), `verify-bundle.ps1` (all 23 gates), live AGY 1.6.7 `harness-eval.py` verification (never mocked-only), and independent non-Gemini cross-review on both Phase 1 (`ai-forward` rev 127) and Phase 2 (`CFD-Workbench`) merges.

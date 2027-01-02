# CFD-Workbench

CFD-Workbench is a client application for hydrofoil design and simulation, targeting
Windows x64 and Windows ARM64 only (macOS was removed as a target by Ruling 310 D1). The first offline milestone uses C#/.NET 10 and Avalonia,
as accepted in `docs/adr/0003-application-stack.md`. ADR-0014 selects OpenFOAM ESI v2512 in WSL2
as the primary 3D RANS backend. Platform and product acceptance gates remain open until verified.
Keep future implementation and developer tooling compatible with both target architectures.
Run repository checks with `python tools/check-docs.py` under the pinned Python (`.python-version`, 3.15.3; Ruling 327 D3). `bash tools/ensure-python.sh` prints the pinned interpreter and installs it when it is missing.

Pack examples mentioning other products or technology stacks are reference examples,
not architecture decisions for this project. Project-specific decisions belong outside
the managed block below.

- Tests: `bash tools/run-tests.sh` builds once and runs the four C# test projects with `dotnet test` (and any
  `tests/test_*.py`); run it when src/, tests/ or a build file changed. Each project is an xunit v3 assembly around a
  console harness: `tests/HarnessTests.cs` runs the harness once (`<assembly> --harness`, from the repo root) and reports
  every `PASS`/`FAIL`/`SKIP` line as one test, so `dotnet test CFDWorkbench.slnx` and an IDE test explorer work too. CI
  (`.github/workflows/tests.yml`) runs the Core, Analysis and Cli projects and the Desktop harness, each in parts, on `windows-latest` (x64) and
  `windows-11-arm` (ARM64) runners; its job `whole` proves that the parts were everything (`tools/ci_whole_run.py`). The timed
  checks and the real GPU stay on the laptop: `tests/laptop-checks.txt`, run by `tools/laptop-checks.sh`. A join may rest on a
  hosted run of the exact merge (`CFDW_HOSTED_RUN=<run id>`, judged by `tools/check-hosted-run.py`). Such a join also takes by name
  what `docs/coordination/join-hosted.json` lists (`tools/join_hosted.py`). After the last join of a day the Coordinator runs `tools/desktop-daily.sh`: the whole
  Desktop harness and that list, on the laptop; without its record the next joins run everything here. CI also runs
  `tools/check-docs.py` on Ubuntu for every push to main. `tools/readiness-ring.sh` is the local readiness ring run at
  every code join per `docs/coordination/join.json` (its `--self-test` runs on every join, here or in the hosted run); there is no
  test-count budget.
- A full Desktop harness run is Release, as `run-tests.sh` builds it (Ruling 287):
  `tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe --harness`. Debug runs a suite
  1.2–3× slower and trips the 120 s child limit and the 30 s async waits, so use Debug only for single checks or one
  suite flag (`CFD_TEST_ONLY=...` with e.g. `--rounded-tips`).
- `run-tests.sh` runs Desktop first beside Core on half the processors, then Analysis and Cli, and keeps the full Desktop
  log in `.tmp-tests/Desktop-harness.log` (`MARGIN`, `SUITE-TIME`, `STARTUP-SPLIT`): 12 slots beside co-load starved
  the 400 ms dispatcher check and the optimize check's 30 s wait (track B, 2026-12-03).
- A fresh clone runs `bash tools/setup-clone.sh` once: it switches on the tracked hooks (`tools/hooks`). Before each push
  `tools/check-push-range.py` judges every commit that the push publishes; `.github/workflows/range.yml` does it again for main and
  for pull requests with their text. A commit that adds a picture needs a line `Pictures-seen: <who>`: look for names and folders first. A false red gets a line with its reason in
  `tools/push-range-allow.txt`; never `--no-verify`: it leaves no trace.
- Messages between the two laptops (ARM64 and x64 GPU) go through `tools/xmsg.py` and `docs/coordination/xmsg.jsonl`; run `py -3.15 tools/xmsg.py unread --as <arm64|x64-gpu> --mark` after `git fetch` and merge, at the start of every task (`docs/coordination/second-machine-gpu.md`, Messages).
- A proof folder is a short note plus the script that reproduces it (`docs/proof/wsl-preflight` is the shape);
  large captures stay out of git. Windows-facing work is bash in WSL or Git bash, never PowerShell.

<!-- AI-FORWARD-PACK:BEGIN (managed block — keep this block intact when reconciling; replace it wholesale on pack updates) -->
## AI-Forward Pack + Agent Knowledge Pack

**Codex:** read `docs/ai-forward-pack/codex.md` at grounding. Skills are in
`.agents/skills/<name>/SKILL.md`; invoke `$collectknowledge`, `$specify`, or `$<name>`
(`/name` below denotes that skill, not a Codex slash command). Read the foundation and relevant
standards from `.claude/knowledge/`; Copilot's `applyTo` files are not loaded by Codex.

**Muse:** read `docs/ai-forward-pack/muse-surface.md` at grounding. Skills are in
`.agents/skills/<name>/SKILL.md`; load one with `read_skill <name>`. Read the foundation and relevant
standards from `.claude/knowledge/`. Muse has no native pack hooks; the surface doc names the manual
steps that replace them.

*Knowledge docs are cited by their Copilot path (`.github/instructions/<name>.instructions.md`). On every
other harness the same document is `.claude/knowledge/<name>.md`. Path maps: Claude Code — `CLAUDE.md`
(INSTALL 1.1). Grok Build — `.grok/rules/grok-surface.md` (INSTALL 1.7): skills `.grok/skills/`, personas
`.grok/agents/<name>.md` through `spawn_subagent`. Antigravity (agy) — `.agents/rules/agy-surface.md`
(INSTALL 1.8): skills `.agents/skills/`, personas inline, or through `invoke_subagent` (`self`) or
`define_subagent`.*

This repository uses the **Agent Knowledge Pack** and the **AI-Forward Pack**. Honor them on
every non-trivial task. *Each rule below is the short form; the cited standard is the full rule and
binds. This file stays under the size every host loads whole (`context-budget.json`).*

- **Foundation:** the Body of Knowledge, Rules of the Road, Persona Catalog, LOA, and Engineering
  Governance are in `.github/instructions/` (always applied) — the constitution all of this rests on.
- **Reasoning spine:** the Rigor Protocol — `.github/instructions/rigor-protocol.instructions.md`.
  Map, interrogate, ground in evidence, disconfirm, then converge; label every claim with its
  confidence.
- **No guessing (the standing rule):** when you do not know, there are exactly **three** moves —
  **check it** (the default: open the file, run it), **mark it** (an inline `assume:` with the belief,
  what would confirm it, and what breaks if it is false), or **ask** (only when consequential *and*
  unresolvable by you). **An assumption not written down before the work is a guess.** Tells: *should
  be · presumably · typically · I believe · it follows the pattern*, and any API, version, path, count
  or boundary asserted without opening it. **Verified means you observed it, never that it is
  likely**; a citation, a tool output, a sub-agent's report or an `INFERRED` edge does not promote a
  claim. Ask of each load-bearing statement: *"if this is wrong, how would I find out, and when?"* —
  if "in production", check now. `.github/instructions/no-guessing-protocol.instructions.md` (NG1–NG11).
- **Testing:** the Testing Strategy governs what to test and what counts as proof —
  `.github/instructions/testing-strategy.instructions.md`; the Test Architect enforces it.
- **Audit & change log:** every meaningful prompt/skill/script is a row in `docs/audit/audit-log.jsonl`
  (the Audit Mandate: every skill appends an entry as its last action) and every design decision in
  `docs/audit/change-log.jsonl` (prompt, result, git before/after). All writes go through
  `docs/ai-forward-pack/scripts/audit-log.py`; browse with the `auditlog` prompt or
  `docs/audit/index.html`. A new session reads it to learn what was done and why.
  `.github/knowledge/audit-and-change-log.md`.
- **The standing method (unconditional):** the absence of the words *"use the Rigor Protocol"*,
  *"convene the personas"* or *"run /design-slice first"* is **not permission to skip them** — an
  interactive prompt carries the same standard as a skill run; only the ceremony scales with the
  tier. Never decide in a silo: ground in the **whole intent, end to end**, name what the decision
  constrains, and write the **surface list** a change must reach before you start (store → model →
  service → projection/wire → client type → UI → compute reader). Prove the **rendered surface** and
  the **consistency across surfaces**, not just the units. A green gate shows the gate passed, not
  that its contents did; an exit code is not a result — read the state; never assert the shape of
  *our own* code from memory. `.github/instructions/end-to-end-integrity.instructions.md` (E1–E18).
- **The data model is the highest-priority decision.** Before any surface, endpoint or table, model
  the domain in **DDD** terms (bounded context, ubiquitous language, **aggregates bounded by an
  invariant**, referenced by identity). Then choose the **durable representation**: by default core
  entities as **dimensions** and change-over-time as **append-only facts**, so history *is* the data.
  **Declare the grain before the columns** ("one row is exactly one ______"), classify every measure's
  additivity, decide the **history rule per attribute**, **derive don't store**, and snowflake only
  when the domain demands it. Migrate expand-migrate-contract; a backfill never guesses.
  `.github/instructions/domain-and-data-modelling.instructions.md` (DM1–DM18); the **Data &
  Persistence Architect** holds the veto.
- **Isolate on concurrent-writer risk, not on session-newness.** Create an own git worktree, on its
  own branch, only when another live agent/session or the coordination runner might write the same
  checkout. With **no** such risk, work in place; that is the default (WT1b). Staying in a shared
  checkout under a real risk is the recorded exception (WT4). **A worktree used for a requested change
  is not done until it reaches the checkout the requester named**, or is handed back explicitly as not
  delivered (WT1c). **Cleanup is fail-safe:** a tree is removable only when it is not primary, not
  your cwd, **clean including untracked**, carries no commit that exists nowhere else, and is unheld —
  anything else is *reported, never removed*; deletion is opt-in (`--remove`).
  `coord worktree new|list|cleanup`;
  `.github/instructions/session-worktree-discipline.instructions.md` (WT1–WT12).
- **Agent coordination (Owner / Coordinator / Sub-Agent):** seats and the capability floor, the
  protocol objects (session card, delegation contract, seam request, decision request → ruling, leader
  designation, mail, board), the kick ladder, and the stages every skill cites — **CO-S0 compile
  first (large or multi-agent work: T2, or two or more agents), CO-S1 declare the seat, CO-S2 a stop is a message** — plus **CO-L** leadership by designation
  in a git ref. The tree comes before the first spawn (CO15).
  `.github/instructions/agent-coordination.instructions.md` (CO1–CO17, CO-S0–CO-S2, CO-L);
  `coord leader|mail|board|request`.
- **Continuous improvement (a primary directive):** every bug you create, mistaken assumption and
  correction you receive is captured — as a **class, not an instance** — in
  `docs/lessons/defect-classes.md`, and converted into a **control** that fails when the shape
  recurs. Run **class → sweep → derive → prevent** in writing on every defect fix. **A lesson recorded
  as prose is a memoir** until it is a test, a gate, a lint rule, or a file that is always loaded. Read
  the register at grounding. `.github/instructions/continuous-improvement.instructions.md` (CI1–CI12).
- **Smallest correct (build discipline):** climb the **Solution-Selection Ladder** before writing —
  YAGNI → reuse-in-codebase → stdlib → native → installed dep → one line → minimum — never cutting
  validation, security, accessibility, or the failure-mode/test floors; mark bounded shortcuts with an
  inline `simplify:` comment (ceiling + upgrade trigger); T0 is code-first, T1/T2 carry full artifacts.
  `.github/instructions/solution-selection-ladder.instructions.md`. **No dead code survives the
  turn:** delete commented-out or dead code, and sweep the class (CT18a; defect class **HYG-A**).
- **Start with the goal, then plan the turn (universal):** every non-trivial turn opens, **before the
  first substantive tool call**, with the **goal state** — **Goal · Done when · Not in scope · Tier ·
  Fan-out cap** — then plans the whole turn with **`/optimize-graph` once across all tasks**; a closed
  question **skips planning, answers, and stops**. **Autonomy is latitude in the *how*, never the
  *what*** — a question is not a licence to author a change, and a gap found en route is a *finding*,
  never a new goal. An explicit **stop** (*stop · wait · step back · that's not what I asked*) **ends
  the current track and voids any goal the agent authored**; asking how to proceed on it is re-entry.
  A harness **"you haven't finished" reminder is a cap firing, not a termination argument** (GO9):
  re-read the goal state — if met, conclude. Tells: *"so I can wire it in"* · a closed question already
  answered while the turn continues · a council, research agent or verification run with no declared
  tier · re-invoking an active skill · re-reading a file already in context. A **substantive** turn
  (it changed the repo or the plan) records its full prompt, `goal` and `done_when` in the audit log
  (AL5b). `.github/instructions/communication-and-task-discipline.instructions.md` (CT19–CT25); defect
  class PACK-O.
- **How you write, and how much you take on:** **compress the expression, never the obligation.**
  Simplified technical English: short sentences, common words, active voice, **result first**. No
  monologue, no rhetorical transitions, never announce a step and then take it; an interim update
  carries a verified result, a real blocker, a decision, or the next action. **Concision never drops a
  confidence label, a citation, an assumption, a residual risk, or a correction**, and a **committed
  artifact is written for a reader who was not in the session**. Every shell call carries a one-line
  intent (CT26). **A gate's exit status is never behind a pipe** (`pipefail`, or its own line; at a join
  only `run-verify-gates.py` / `conductor-join.py`), **a multi-line program is a file, then a run —
  never a heredoc**, and **a sub-agent never calls `EnterWorktree`** (CT27). Stay on the requested
  outcome: smallest change, smallest sufficient proof; name the failure any unrequested check prevents
  or drop it; reviewer findings are advice, not automatic scope; **capture new ideas as next steps**;
  stop when the result is proven. **Proportionality never reaches the floors** — a triggered hard veto,
  the Testing-Strategy union, the E7 surface list, red-first, and the audit entries are not
  discretionary. Same standard (CT1–CT18, CT27).
- **Plan the shape before you execute it:** work beyond two steps, or with a loop, a fan-out or a
  triggered gate, is an **execution graph** — real dependencies only, **shorten the critical path
  before widening** (`Tₚ ≥ T∞`), parallelise only what passes the **independence** *and* **coupling**
  tests under a bounded fan-out contract (width cap, transient-retry, per-branch exit, join rule,
  containment), and give **every loop a termination variant** — a cap firing is a *defect signal*.
  **The objective is lexicographic: (1) completeness and rigor · (2) token cost · (3) speed**; a slower
  plan is acceptable **only when completeness ↑ AND rigor ↑ AND tokens ↓**. **Rigor floors may be
  reordered, never removed.** Record planned vs actual.
  `.github/instructions/execution-graph-optimization.instructions.md` (GO1–GO19); the workflow is the
  `optimize-graph` prompt.
- **Instrumentation over inference (a standing bias, and a gate):** to know how something behaves,
  **measure it — do not reason about it**. **A feature is not done until its behaviour is measurable by
  default** — emitted on the normal path, no flag, no re-run. Name the questions an operator will ask
  (how long, how often, how much, which path, did it fail) **before** building, give each a named
  source, and instrument the **cost axes**, not just correctness. **Never infer a deployed system's
  behaviour from its source**; tells: *"it should be fast · probably rare · obviously the bottleneck"*.
  Where no measurement exists, label the model **Inferred**, **name the gap that forced it**, then
  close the gap. Every measurement path **degrades to "not recorded", never to a plausible wrong
  number**. A skill marks its start at grounding (`audit-log.py start --session <id>`) so its closing
  entry records **duration_seconds**; **one marker measures one run** (AL4a).
  `.github/instructions/instrumentation-over-inference.instructions.md` (IO1–IO12).
- **Instrumentation format:** structured, trace-correlated telemetry in the OpenTelemetry data model,
  stable error codes, RFC 9457 error responses —
  `.github/instructions/observability-and-instrumentation.instructions.md`; the SRE enforces it.
- **CI & test efficiency:** best coverage at minimum time and cost — profile before optimizing, rings
  of integration (fast every-push / slow at-readiness / post-merge), never run the full gate twice, and
  cheaper is **never** weaker (no muted steps, fail-closed required check) —
  `.github/instructions/ci-and-test-efficiency.instructions.md` (CE1–CE26); the SRE owns it, the Test
  Architect holds the veto.
- **Personas (dual-mode):** author in Peer Mode, review in Adversary Mode; the author never
  clears its own hard veto. Agents in `.github/agents/`; the operating standard in the
  `persona-audit` / `persona-cards` instructions.
- **Workflows (31):** the prompts in `.github/prompts/` — twenty-six reasoning workflows
  (`deliver`, `collectknowledge`, `adddomainexperts`, `create-proposal`, `specify`, `define-architecture`, `design-slice`, `ui-design`,
  `visualize`, `implement`, `investigate`, `document`, `adopt`, `forensicreview`, `code-hygiene`, `migrate`,
  `updatepack`, `addpacktorepo`, `extendaibundle`, `optimize-graph`, `dream`, `apply-learnings`, `session-profiler`, `harness-evals`,
  `prepare-for-coordination`, `execute-with-coordination`),
  the `auditlog` lens, the `also` turn-control utility, the `compile` prompt compiler (CO-S0), and two prompt-log utilities, `prompts` and
  `searchprompts`. Templates: `docs/ai-forward-pack/templates/`. `/deliver <outcome>` (Codex `$deliver`)
  is an optional entry point across them; individual skills remain first-class routes.
- **Specification:** `/specify` produces **one spec with three layers** — Functional, UX, UI — written
  bottom-up, UX before UI, each absent layer marked N/A — `.github/knowledge/specification-standards.md`;
  the UX Researcher/IA holds the UX-specification veto, UX & Accessibility the UI veto.
- **Unfamiliar APIs/SDKs/MCP servers:** run the Spike Protocol before depending on a contract.
- **Any user interface:** start at `docs/ui-guide.html`. The floor is
  `.github/instructions/ui-interaction-design.instructions.md` (U1–U20: tokens, complete component
  states, WCAG 2.2 AA; the UX & Accessibility lens holds the veto). Select the **archetype** before
  generating and verify it against the *shape of the task* (`.github/knowledge/ui-archetype-grammar.md`,
  G1–G16). Run the `ui-design` prompt to create, review or elevate a surface
  (`.github/knowledge/ui-design-craft.md`, DX1–DX25). Gate the built source with `ui-craft-gate.py`: a
  clean run is a **floor, never a verdict** (`.github/knowledge/ui-craft-detection.md`, CD1–CD20).
  Imagery and motion may be generated, **the interface itself may not**; never upload a real person's
  likeness or customer data (`.github/knowledge/ui-visual-assets.md`, VA1–VA22).
- **Docs Explorer:** every knowledge/content artifact carries its graph metadata in YAML frontmatter
  (id, type, owner, typed links, review-by). Skills write it and sync the derived index
  (`docs/docs-index.js`, browsable at `docs/index.html`) as their last action; material changes flag
  inbound neighbors review-suggested; sub-ADR decisions become linked notes in `docs/notes/`. All graph
  mechanics run through `docs/ai-forward-pack/scripts/docs-graph.py` — never ad-hoc scripts
  (V2/V10/V13–V18). Markdown written for people also gets its HTML view with `render-markdown.py`
  (V19); Markdown remains canonical.
- **Running the pack's scripts:** commands are written `python3 <script>`. **On Windows use `python`
  or `py -3`**: the `python3` there is a Store alias that is not Python (exit `9009`).
  `pack-doctor.py`'s `python interpreter` check names the working form for this machine.
- **Prompt reuse:** log a **substantive** request with `docs/ai-forward-pack/scripts/prompt-log.py add
  "<text>"` (no CLI hook captures prompts; stop when asked); `/prompts` and `/searchprompts` reuse them.
- **Optional lenses:** Obsidian reads `docs/` as a vault (`obsidian-setup.py`;
  `.github/knowledge/obsidian-lens.md`, OB1–OB14). Graphify builds an on-device graph of the *code*
  answered with `file:line` citations (`graphify-setup.py`;
  `.github/knowledge/code-knowledge-graph.md`, GK1–GK16); **a citation is not a promotion**.
<!-- AI-FORWARD-PACK:END -->

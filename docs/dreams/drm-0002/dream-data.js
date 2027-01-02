window.DREAM_DATA = {
  "id": "drm-0002",
  "date": "2027-01-02",
  "generated": "2027-01-02T11:21:30Z",
  "rem_enriched": "2027-01-02T11:32:00Z",
  "window": "last 30 days · 659 audit · 22 change · 5 mitigations · 79 markers · 394 classes (+71 unread) · 30 overnight agy runs",
  "counts": {
    "audit": 659,
    "change": 22,
    "mitigations": 5,
    "classes": 394,
    "classes_unread": 71,
    "markers": 79,
    "profiles": 0,
    "rem_proposals": 8
  },
  "proposals": [
    {
      "kind": "New class",
      "group": "New class (REM)",
      "title": "HARN-SILENT-NONBLOCK: non-blocking and lifecycle hooks fail silently on Antigravity 1.6.7 while blocking-hook evals pass 10/10",
      "sig": "HARN-SILENT-NONBLOCK · allow+reason dropped, invocationNum off-by-one, deprecated ephemeralMessage, missing Stop JSON reason, PowerShell 5.1 shell gap",
      "scope": "general",
      "confidence": "v",
      "source": "model",
      "evidence": [
        {
          "eid": "docs/ai-forward-pack/hooks/reread-guard.py#L146-L162",
          "note": "Live session read a file in 4 paginated slices -> counter reached 4 (false-positive on ranges), emitted allow+reason, yet 0 warnings reached the model or transcript; counter never resets between turns because dispatch.py omits reread-guard from PreInvocation."
        },
        {
          "eid": "docs/ai-forward-pack/hooks/session-start.py#L250-L253",
          "note": "Gates on invocationNum != 1 while AGY PreInvocation starts at 0; live run-starts.json recorded turn start 21 s late (after first tool batch); native SessionStart event unused."
        },
        {
          "eid": "docs/ai-forward-pack/hooks/mail-doorbell.py#L72",
          "note": "Emits deprecated ephemeralMessage on every PreInvocation call without invocationNum == 0 gating or debouncing."
        },
        {
          "eid": "docs/ai-forward-pack/hooks/owner-review-gate.py#L125-L156",
          "note": "Writes Stop refusal text to stderr and omits JSON 'reason' (the field AGY injects as systemMessage); checks stop_hook_active instead of AGY continuationActive."
        },
        {
          "eid": "docs/ai-forward-pack/hooks/shell-shape-guard.py#L38",
          "note": "Checks bash << heredocs and && pipe chains only; misses Windows PowerShell 5.1 @'...'@ / @\"...\"@ here-strings and ;-chained pipes."
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Fix all five hook adapters for AGY 1.6.7 (native SessionStart, systemMessage + invocationNum==0 debounce, Stop JSON reason + continuationActive, range-aware reread-guard with live-verified delivery, PowerShell 5.1 shell-shape rules) and extend harness-eval.py with live assertions for warning delivery, SessionStart firing, and Stop reason delivery.",
        "loc": "pack/adapters/hooks/{agy.ai-forward-hooks.json,dispatch.py,reread-guard.py,session-start.py,mail-doorbell.py,owner-review-gate.py,shell-shape-guard.py} + pack/scripts/harness-eval.py"
      },
      "boundary": "Applies to all non-blocking/lifecycle hook surfaces across harnesses; blocking PreToolUse deny evals (HE-04/HE-09) do not certify warning delivery or start/stop semantics.",
      "id": "rem-1",
      "score": 0.94
    },
    {
      "kind": "New class",
      "group": "New class (REM)",
      "title": "HARN-VOID-RUN-EXIT-ZERO: headless multi-harness runs abort mid-tool or cancel on exit 0 while transport & profiler drop token telemetry",
      "sig": "HARN-VOID-RUN-EXIT-ZERO · missing agy result frame, grok cancelled exit-0, copilot sync-IO crash, unharvested per-step usage",
      "scope": "general",
      "confidence": "v",
      "source": "model",
      "evidence": [
        {
          "eid": "overnight runs-r22/fr359 & runs-r22/fr361-27",
          "note": "29/30 overnight agy runs logged 'root agent idle; waiting for N background task(s)'; 2 runs stopped mid-heavy.sh with no result JSON event, leaving 3 and 9 dirty uncommitted files."
        },
        {
          "eid": "overnight runs-r22/fr361-27/out.json (step 215)",
          "note": "AGY stream-json emits per-step usage (input_tokens, output_tokens, thinking_tokens, cache_read_tokens=340849), yet coord_transport.py _Session.agy() ignores usage completely."
        },
        {
          "eid": "overnight runs-r22/m4-trial & cli-agy.sh#L19",
          "note": "Grok --permission-mode acceptEdits returns stopReason:cancelled / is_error:true with exit 0 when a command falls outside --allow; Copilot MAI Code 2.1 crashed twice on fatal sync I/O error."
        },
        {
          "eid": "docs/ai-forward-pack/scripts/session-profile.py",
          "note": "Zero Antigravity/AGY support (only Claude and Copilot parsers exist); docs/profiles/ has 0 profiles."
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Extract per-step usage in coord_transport.py (_Session.agy), fail closed on missing AGY result frame / Grok cancelled / Copilot incomplete stream regardless of process exit code, and add an AGY transcript_full.jsonl parser to session-profile.py with unit tests and fixture replays.",
        "loc": "pack/scripts/{coord_transport.py,coord-runner.py,session-profile.py}"
      },
      "boundary": "Applies to all headless CLI/runner dispatches and session profiling across AGY, Grok, Codex, and Copilot.",
      "id": "rem-2",
      "score": 0.92
    },
    {
      "kind": "Control upgrade",
      "group": "Control upgrade (REM)",
      "title": "CO-S0-UNCOMPILE-GAP: 93% unmet (337/362) driven by missing agy.v1.md template and conductor-join self-logging false positives",
      "sig": "CO-S0-UNCOMPILE-GAP · missing harness prompt templates + conductor-join audit false-positive under compile_required()",
      "scope": "general",
      "confidence": "v",
      "source": "model",
      "evidence": [
        {
          "eid": "docs/ai-forward-pack/scripts/prompt-compile.py#L384-L398",
          "note": "Templates exist only for claude-code, codex, copilot; --harness agy (and grok) fail closed with 'template missing' despite CO-S0 being mandatory for coordination."
        },
        {
          "eid": "docs/dreams/drm-0002/dream.json (p9)",
          "note": "337/362 large/multi-agent audit rows recorded compiled:false; evidence rows are mostly conductor-join.py entries ('join-track-*') logged with --skill execute-with-coordination without --compiled-from."
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Ship pack/templates/prompt-templates/agy.v1.md (baking in scope cap, Mandatory Read Manifest, and E7 sweep receipt clauses) and grok.v1.md; pass --compiled-from through conductor-join.py or classify automated join sub-entries cleanly in compile_required() so CO-S0 metrics measure real uncompiled coordination starts.",
        "loc": "pack/templates/prompt-templates/{agy.v1.md,grok.v1.md} + pack/scripts/{conductor-join.py,audit-log.py,dream.py,session-profile.py}"
      },
      "boundary": "Applies wherever CO-S0 is required (T2, fan-out >= 2, coordination skills). Keeps the compile gate strict on genuine human/coordinator task starts.",
      "id": "rem-3",
      "score": 0.9
    },
    {
      "kind": "New class",
      "group": "New class (REM)",
      "title": "CONTEXT-CEILING-UNBREAKER: sessions silently exceed 340k–385k tokens or 20+ compactions before anyone rotates",
      "sig": "CONTEXT-CEILING-UNBREAKER · no mechanical compaction/token ceiling hook on PreInvocation",
      "scope": "general",
      "confidence": "v",
      "source": "model",
      "evidence": [
        {
          "eid": "overnight NIGHT-2027-01-01.md#L15",
          "note": "Owner session fable-owner-0101 hit 385k tokens by Ruling 458 and required manual rollover to fable-owner-0102."
        },
        {
          "eid": "overnight runs-r22/fr361-27/out.json (step 215)",
          "note": "Gemini Neon worker reached cache_read_tokens=340,849 on a single bounded task."
        },
        {
          "eid": "Dec 30 forensic report (ff3cb3a5)",
          "note": "10-day mega-session reached 2,922 turns and 23 compactions with governance drift dropping to 0 rulings/ADRs/backlog updates."
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Add a PreInvocation (invocationNum == 0) context-ceiling guard for AGY (and Claude/Grok equivalent) reading transcript_full.jsonl token/compaction counts and injecting a mandatory wrap-up/handoff systemMessage at >=2 compactions or >=350k context tokens, plus a session-profile.py finding flagging violations.",
        "loc": "pack/adapters/hooks/context-ceiling-guard.py + dispatch.py + pack/scripts/session-profile.py"
      },
      "boundary": "Applies to interactive and headless long-running sessions; advisory handoff warning at threshold 1, strong stop/handoff notice at threshold 2 (never destroys uncommitted work).",
      "id": "rem-4",
      "score": 0.87
    },
    {
      "kind": "New class",
      "group": "New class (REM)",
      "title": "GUARD-OPT-IN-INERT: pack controls proven in fixtures stay disabled in consuming repos until wired into required gates",
      "sig": "GUARD-OPT-IN-INERT · load_bearing empty in join.json, context-budget gate unwired, precommit advisory in linked worktrees, prove.py unused, citation checker unhardened",
      "scope": "general",
      "confidence": "v",
      "source": "model",
      "evidence": [
        {
          "eid": "docs/coordination/join.json#L1-L29",
          "note": "No 'load_bearing' key -> conductor-join.py Step 0c review fence logs 'fence not applicable' on every join."
        },
        {
          "eid": "tools/check-docs.py & docs/ai-forward-pack/scripts/context-budget.py#L652-L661",
          "note": "AGENTS.md sits at 21,358 / 22,000 B (642 B headroom), yet context-budget.py prefix --gate is wired into zero repo/CI gates."
        },
        {
          "eid": "docs/ai-forward-pack/scripts/coord-core.py#L5344-L5355",
          "note": "coord precommit exits 0 advisory when AGENT_SESSION is unset even inside registered linked worktrees (COORD-ENV)."
        },
        {
          "eid": "tools/check-architecture-docs.py#L173-L194",
          "note": "Still checks symbol presence only; passes 'public class Alpha {}' on Verified rows despite drm-0011 p5."
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Make coord-core.py precommit fail closed in registered linked worktrees when AGENT_SESSION is unset; make pack-doctor.py warn/fail when join.json lacks load_bearing or when AGENTS.md headroom < 10%; ship a reusable pack citation-support checker rejecting declaration/comment lines; wire load_bearing, context-budget prefix --gate, and hardened check-architecture-docs into CFD-Workbench.",
        "loc": "pack/scripts/{coord-core.py,pack-doctor.py,verify-citations.py} + CFD-Workbench {docs/coordination/join.json,tools/check-docs.py,tools/check-architecture-docs.py}"
      },
      "boundary": "Primary checkout / unregistered human trees keep advisory precommit so manual human commits are never blocked.",
      "id": "rem-5",
      "score": 0.86
    },
    {
      "kind": "New class",
      "group": "New class (REM)",
      "title": "CAP-WITHOUT-HEADROOM: fixed numeric caps in pack tools trip mid-join on day 1 when headroom checks cover only one axis",
      "sig": "CAP-WITHOUT-HEADROOM · docs-graph.py 250 HTML companion cap hit at 253 on day 1 after rev 126; headroom checks Markdown bytes only",
      "scope": "general",
      "confidence": "v",
      "source": "model",
      "evidence": [
        {
          "eid": "8w/joint-28 commit 9b00eda91 & docs/ai-forward-pack/scripts/docs-graph.py#L83",
          "note": "Rev 126 raised SURFACE_LIMIT from 100 to 250; overnight closing-tip docs hit 253 HTML pages (248 on main right now), stopping derive until hacked locally to 400."
        },
        {
          "eid": "docs/ai-forward-pack/scripts/harness-eval.py#L567",
          "note": "pack_digest() hashes all 5 hosts' hook files into one shared hash so editing .claude/settings.json invalidates all 6 harness receipts simultaneously."
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Raise or parameterize docs-graph.py SURFACE_LIMIT (default 500 or repo-configurable cap) and include HTML-surface count headroom in `docs-graph.py headroom`; scope harness-eval.py pack_digest() per host so unrelated host edits do not stale unaffected receipts.",
        "loc": "pack/scripts/{docs-graph.py,harness-eval.py}"
      },
      "boundary": "Applies to every fixed limit in pack scripts (source bytes, chunk count, HTML surfaces, AGENTS.md bytes).",
      "id": "rem-6",
      "score": 0.82
    },
    {
      "kind": "New class",
      "group": "New class (REM)",
      "title": "DREAM-LOOP-SIGNAL-ROT: dream.py misses 71 defect-register lines, resurfaces already-promoted mitigations, and lacks join-time capture",
      "sig": "DREAM-LOOP-SIGNAL-ROT · unread register lines + repeat mitigation proposals + 0 captures in 10 days",
      "scope": "general",
      "confidence": "v",
      "source": "model",
      "evidence": [
        {
          "eid": "drm-0002 run output (2027-01-02)",
          "note": "parse_defect_classes() emitted warning: 71 entry-like lines unread in defect-classes.md (bullet-bold / multi-line entries)."
        },
        {
          "eid": "drm-0002 dream.json (p1..p5) vs ai-forward learnings/fleet-classes.md (drm-0011 p14..p18)",
          "note": "All 5 mitigations (mit-0001..0005) were already promoted via drm-0011 on 2026-12-31, yet drm-0002 resurfaced all 5 identically; 0 new mitigations captured since 2026-12-22 despite 269 new audit entries."
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Expand parse_defect_classes() to parse bullet-bold & section-dated entries with 0 unread warnings on CFD-Workbench's register; track prior-dream promotion state & repeat counts in dream.py (implementing drm-0009 p22); add an optional --capture-mitigation prompt/flag in conductor-join.py when a branch fixes a defect class.",
        "loc": "pack/scripts/{dream.py,conductor-join.py}"
      },
      "boundary": "Applies to all consuming repositories running /dream; suppresses only already-promoted signatures, never unpromoted recurring defects (which escalate).",
      "id": "rem-7",
      "score": 0.8
    },
    {
      "kind": "New class",
      "group": "New class (REM)",
      "title": "ONE-DOOR-CLOSED-SET: open-set defect patches leak sibling paths across 8 review rounds until replaced by a closed transition table and independent oracle",
      "sig": "ONE-DOOR-CLOSED-SET · repeated same-rule review mends + test oracle calling product code under test",
      "scope": "general",
      "confidence": "v",
      "source": "model",
      "evidence": [
        {
          "eid": "docs/lessons/defect-classes.md#L5278-L5317",
          "note": "CN r7 took 8 consecutive Codex Astra review rounds patching open-set wire/money cases; switching to closed-set LlmWire/LlmTally + hand-written Pages oracle caught 4,024/48,090 under-counted courses."
        },
        {
          "eid": "docs/lessons/defect-classes.md#L5368-L5376",
          "note": "Solver evidence used outside its scope: saved pass flags outlived backend rules until verdicts were re-derived through one backend gate."
        }
      ],
      "control": {
        "rung": "knowledge doc",
        "text": "Promote ONE-DOOR-CLOSED-SET to fleet learnings and testing-strategy.md: on a second review mend of the same invariant, stop patching exclusions and replace with one closed allowed-state table + a property/table oracle whose expected values never call the product under test.",
        "loc": "learnings/fleet-classes.{jsonl,md} + pack/knowledge/testing-strategy.md"
      },
      "boundary": "Applies to state machines, wire parsers, settlement/accounting ledgers, and admission gates.",
      "id": "rem-8",
      "score": 0.78
    },
    {
      "kind": "New class",
      "group": "New class (REM)",
      "title": "SANDBOX-SYSTEM-BROWSER-CRASH: headless system Edge/Chrome inside Windows Codex sandbox crashes Crashpad (CreateNamedPipe 0x5)",
      "sig": "SANDBOX-SYSTEM-BROWSER-CRASH · msedge/chrome --headless/--print-to-pdf under Windows Codex sandbox -> exception_handler_server.cc:321 BreakDebuggerAsyncSafe",
      "scope": "general",
      "confidence": "v",
      "source": "model",
      "evidence": [
        {
          "eid": "Windows Event Viewer + 2 Edge crash dumps (2027-01-01 17:45 & 19:01 PST)",
          "note": "Codex launched system msedge headless to print m3-one-mesh.html to PDF and verify layout; Crashpad failed at exception_handler_server.cc:321 (CreateNamedPipe: Access is denied 0x5 -> base::debug::BreakDebuggerAsyncSafe); matches Codex bug #71867."
        },
        {
          "eid": "docs/ai-forward-pack/hooks/shell-shape-guard.py & docs/ai-forward-pack/codex.md",
          "note": "Neither shell-shape-guard.py nor codex.md / codex.v1.md guards against launching system-installed Edge/Chrome headless inside the Windows sandbox."
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Mechanically deny headless system Edge/Chrome (--headless, --print-to-pdf, --screenshot, --dump-dom) in shell-shape-guard.py for Windows Codex sessions (preserving interactive opens and isolated Playwright/Node checks), document the general Windows-sandbox browser rule in pack/adapters/codex/codex.md + codex.v1.md, and promote SANDBOX-SYSTEM-BROWSER-CRASH to fleet learnings.",
        "loc": "pack/adapters/hooks/shell-shape-guard.py + pack/adapters/codex/codex.md + pack/templates/prompt-templates/codex.v1.md + learnings/fleet-classes.{jsonl,md}"
      },
      "boundary": "Applies to headless launches of system-installed Chromium browsers (Edge/Chrome) inside restricted Windows agent sandboxes (Codex #71867); does not block interactive user opens or isolated non-sandboxed Playwright runners.",
      "id": "rem-9",
      "score": 0.84
    },
    {
      "kind": "Control upgrade",
      "group": "Control upgrade",
      "title": "PACK-O: 133/647 substantive turns (20%) recorded no goal-state (done_when)",
      "sig": "PACK-O front-matter presence + scope-drift review",
      "scope": "general",
      "confidence": "v",
      "source": "deterministic",
      "evidence": [
        {
          "eid": "al-01M98TM4AHTXGX3T6WH70YWBKQ",
          "note": "133/647 substantive turns missing done_when (up from 13% in drm-0001) plus 4 turns exceeding declared fan-out cap (3–5 runs vs cap 0–2)."
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Enforce non-empty --goal and --done-when in audit-log.py append for substantive skill/join runs (or fail selfcheck --gate), and surface fan-out cap overruns directly.",
        "loc": "pack/scripts/audit-log.py + docs/lessons/defect-classes.md#PACK-O"
      },
      "boundary": "Trivial/conversational turns remain exempt (AL5b).",
      "id": "p8",
      "score": 0.68
    },
    {
      "kind": "Control upgrade",
      "group": "Control upgrade",
      "title": "CO-S0: 337/362 large or multi-agent turns (93%) recorded compiled: false",
      "sig": "CO-S0 compiled:false presence",
      "scope": "general",
      "confidence": "v",
      "source": "deterministic",
      "evidence": [
        {
          "eid": "al-01M8YGQ40G38Y168QS085TP4NJ",
          "note": "337/362 large/multi-agent turns recorded compiled: false (subsumed and upgraded by rem-3)."
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Addressed by rem-3: ship agy.v1.md/grok.v1.md templates and fix conductor-join.py compile_required() accounting.",
        "loc": "knowledge/agent-coordination.md#CO-S0"
      },
      "boundary": "See rem-3.",
      "id": "p9",
      "score": 0.68
    },
    {
      "kind": "Doc update",
      "group": "Doc / knowledge update",
      "title": "Harvest 45 simplify: marker(s) - each is a bounded shortcut with an upgrade trigger",
      "sig": "simplify marker harvest",
      "scope": "repo-local",
      "confidence": "v",
      "source": "deterministic",
      "evidence": [
        {
          "eid": "src/CfdWorkbench.Analysis/Notebook/NotebookOrchestrator.cs#L60",
          "note": "45 simplify: markers across repo (up from 31 in drm-0001); includes stale 32,768 UTF-8 B UntrustedExcerpt note and duplicated bisection."
        }
      ],
      "control": {
        "rung": "knowledge doc",
        "text": "Triage triggered simplify: markers during Phase 2 CFD-Workbench hygiene.",
        "loc": "solution-selection-ladder.md L6 / no-guessing NG9"
      },
      "boundary": "Repo-local to CFD-Workbench.",
      "id": "p6",
      "score": 0.65
    },
    {
      "kind": "Doc update",
      "group": "Doc / knowledge update",
      "title": "Harvest 34 assume: marker(s) - each is an unverified belief with a stated trigger",
      "sig": "assume marker harvest",
      "scope": "repo-local",
      "confidence": "v",
      "source": "deterministic",
      "evidence": [
        {
          "eid": "src/CfdWorkbench.Analysis/RunSetupRefusals.cs#L263",
          "note": "34 assume: markers across repo (up from 29 in drm-0001)."
        }
      ],
      "control": {
        "rung": "knowledge doc",
        "text": "Review triggered assume: markers in CFD-Workbench and verify or convert to controls.",
        "loc": "solution-selection-ladder.md L6 / no-guessing NG9"
      },
      "boundary": "Repo-local to CFD-Workbench.",
      "id": "p7",
      "score": 0.65
    },
    {
      "kind": "Confirmed mitigation",
      "group": "Confirmed mitigation → learning",
      "title": "Already promoted in drm-0011: mit-0001..mit-0005 (WIN32-POWER-EXECSTATE-VM-LAG, AVALONIA-COMPOSITION-TORN-RENDER-SNAPSHOT, SCHEMA-VERSION-LITERAL-DRIFT, EXHAUSTIVE-CONTRACT-INVENTORY-REGISTRATION, PRE-STAGING-REFUSAL-PRECEDENCE)",
      "sig": "mit-0001..mit-0005 (duplicate of drm-0011 p14..p18)",
      "scope": "general",
      "confidence": "v",
      "source": "deterministic",
      "evidence": [
        {
          "eid": "mit-0001..mit-0005",
          "note": "Verified already present in ai-forward/learnings/fleet-classes.md (from drm-0011 p14..p18, 2026-12-31). Deduplicated here; root cause captured in rem-7."
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "No re-promotion needed; suppressed by rem-7 promotion-dedup control.",
        "loc": "ai-forward/learnings/fleet-classes.md"
      },
      "boundary": "Already promoted to fleet store.",
      "id": "p1-p5",
      "score": 0.34
    }
  ],
  "diary": {
    "added": 8,
    "merged": 1,
    "superseded": 5,
    "excluded": 0
  }
};

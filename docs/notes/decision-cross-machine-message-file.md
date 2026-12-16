---
id: decision-cross-machine-message-file
title: The two laptops exchange messages through a committed register, tools/xmsg.py
type: decision-note
status: active
owner: "@timianmalloo"
tags: [coordination, cross-machine, mail]
links:
  - {to: coordination-second-machine-gpu, rel: refines}
review-by: 2027-03-16
summary: At the user's direction (2026-12-16) the arm64 and x64-gpu laptops message each other through docs/coordination/xmsg.jsonl, an append-only register union-merged in git and written only by tools/xmsg.py; the git-ignored .agents/mail and requests never cross machines.
---

# The two laptops exchange messages through a committed register

**Decision (the user's direction, 2026-12-16; recorded by the coordinator, claude-e2e-coordinator).** Ruling 106's cross-machine
message file is restored for the two laptops of this wave: the arm64 laptop (this one, which moves main and numbers rulings) and the
x64 GPU laptop (branches `gpu/*` only, per `docs/coordination/second-machine-gpu.md`).

## Why

`.agents/mail/` and `.agents/requests.jsonl` are git-ignored, so nothing the coord tools write reaches the other laptop. Sessions on
different harnesses (Claude Code, Codex, Copilot CLI, Grok, Antigravity) need one plain command that works in each.

## What

- **Register:** `docs/coordination/xmsg.jsonl`, one JSON object per line, append-only, class `register` (union merge through the
  `coord-register` driver; `.gitattributes` and `.agents/artifacts.yml` carry it). Never edited by hand.
- **Tool:** `tools/xmsg.py` with `post`, `unread --as M [--mark]`, `list [--last N]` and `check`. `check` runs inside
  `tools/check-docs.py`.
- **Grain:** one line is one message, or one read mark (one per machine per message). Ids are time + machine + random bytes, so two
  laptops posting at once cannot collide. Read marks are separate lines, so no field is ever rewritten.
- **Names:** machines are roles (`arm64`, `x64-gpu`), never host names; the repository is public, so text that looks like a secret is
  refused. Kinds: handoff, ready, review, decision-request, ruling, blocked, done, note.
- **Travel:** a message reaches the other laptop when the register is committed and pushed (the x64 laptop on its `gpu/*` branch,
  read by this laptop with `git fetch`; this laptop on main).

## Limits

- A decision request from the x64 laptop is answered by this laptop's Owner seat as a numbered ruling in `docs/notes/rulings.md`; the
  register carries the pointer, not the ruling.
- Proven by `tests/test_xmsg.py` (7 tests) on this laptop only; not yet exercised from the x64 laptop.

---
id: decision-coord-register-idless-rows
title: "Decision note - guard merge_register id-collision tracking on non-empty ids (repo-local deviation)"
type: decision-note
status: accepted
owner: "@t4-controls-hygiene"
phase: coordination hygiene — Ruling 356 §3 FR-139 recorded deviation
tags: [decision-note, coord-register, coord-core, xmsg, fr-139, updatepack, deviation]
links:
  - { to: rulings, rel: relates-to }
  - { to: defect-classes, rel: relates-to }
review-by: "2027-06-19"
summary: >-
  Records the repo-local deviation in docs/ai-forward-pack/scripts/coord-core.py guarding
  merge_register id-collision tracking behind non-empty eid so id-less JSONL rows (such as
  xmsg.jsonl read marks) are deduplicated by fingerprint without gaining synthetic id or
  renumbered_from fields.
---

# Decision note: guard `merge_register` id-collision tracking on non-empty `id`

- **Status:** Accepted repo-local deviation under **Ruling 356 §3** (`FR-139`, `docs/notes/rulings.md`)
- **Date:** 2026-12-19
- **Modified pack file:** [`docs/ai-forward-pack/scripts/coord-core.py`](../ai-forward-pack/scripts/coord-core.py) (`merge_register`)

## Context

At join `a4572710` (`FR-139`), two `xmsg.jsonl` read-mark lines (`{"read", "by", "at"}`) returned with synthetic `id` and `renumbered_from: ""` fields, causing `tools/xmsg.py check` to fail because `xmsg.py` classifies any line carrying `"id"` as a message.

In `coord-core.py` (`merge_register`), `eid = str(row.get("id", ""))` mapped every id-less row to `""`, while `published = {str(r.get("id")) for r in (base or [])}` turned any base id-less row into `"None"`. As a result, the second distinct id-less row hit `eid in taken and eid not in published` and received a synthetic `id-*` and `renumbered_from: ""`.

## Decision

Guard id-collision and renumber tracking in `merge_register` behind `if eid:` (and exclude empty/null ids from `published`), annotated inline with `# repo-local deviation` so future `/updatepack` three-way merges preserve the fix. Id-less JSONL rows are deduplicated solely by `entry_fingerprint(row)` and never receive invented `id` or `renumbered_from` fields.

## Verification & Follow-ups

1. `tests/test_xmsg_merge.py` pins both the two-sided read-mark union merge (`xmsg check` exit `0`) and `UNION-DRIVER-TEMPNAME` (real `git merge` invoking the `.git/config` `merge.coord-register.driver` on `.merge_file_*` temp names under the configured interpreter).
2. Report this `merge_register` empty-id collision fix upstream to the AI-Forward Pack.

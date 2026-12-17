---
id: decision-surface-limit-250
title: "Decision note - raise Docs Explorer SURFACE_LIMIT from 100 to 250 (repo-local deviation)"
type: decision-note
status: accepted
owner: "@neon-foil-coord"
phase: documentation governance — Ruling 354 recorded deviation
tags: [decision-note, docs-explorer, docs-graph, surface-limit, updatepack, deviation]
links:
  - { to: rulings, rel: relates-to }
  - { to: proposal-ai-multi-section-wing-goal-seeking, rel: relates-to }
review-by: "2027-06-17"
summary: >-
  Records the repo-local deviation in docs/ai-forward-pack/scripts/docs-graph.py raising
  SURFACE_LIMIT from 100 to 250 per Ruling 354 so required proposal, spec, architecture, and
  ruling HTML companion views can live under docs/ and survive /updatepack three-way merges.
---

# Decision note: raise Docs Explorer `SURFACE_LIMIT` from `100` to `250`

- **Status:** Provisional repo-local deviation admitted by **Ruling 354** (`docs/notes/rulings.md`)
- **Date:** 2026-12-17
- **Modified pack file:** [`docs/ai-forward-pack/scripts/docs-graph.py`](../ai-forward-pack/scripts/docs-graph.py) line 82 (`SURFACE_LIMIT = 250`)

## Context

`origin/main` had already reached `100 / 100` admitted HTML surfaces under `docs/` (`baedd6b8` previously dropped the rulings HTML view to stay beneath the `100` cap). Adding companion HTML views under `docs/proposals/`, `docs/specs/`, `docs/architecture/`, or `docs/coordination/` caused `docs-graph.py derive` and `tools/check-docs.py` to fail with `SURFACE_LIMIT_EXCEEDED`.

## Decision

Raise `SURFACE_LIMIT` in `docs/ai-forward-pack/scripts/docs-graph.py` from `100` to `250`, annotated inline with `# repo-local deviation` so future `/updatepack` three-way merges preserve this local override while keeping `INDEX_BYTE_LIMIT`, `INDEX_ARTIFACT_LIMIT`, and `RELATIONSHIP_LIMIT` unchanged.

## Follow-ups (per Ruling 354)

1. Restore the previously dropped rulings HTML view under `docs/notes/`.
2. Report the `SURFACE_LIMIT = 100` cap back upstream to the AI-Forward Pack.

---
id: decision-coord-core-reparse-cleanup
title: "Unlink inward junctions before removing approved worktrees"
type: decision-note
status: accepted
owner: "@t21-harness-junction-and-ambient-pointer"
phase: Wave 3c harness hygiene
tags: [decision-note, coord-core, worktree, fr-052, updatepack, deviation]
links:
  - { to: rulings, rel: relates-to }
  - { to: forensic-review-rev2-backlog, rel: relates-to }
  - { to: defect-classes, rel: relates-to }
review-by: "2027-06-20"
summary: >-
  Records the FR-052 repo-local change to unlink inward NTFS directory junctions
  before Git removes a worktree that has passed the existing cleanup checks.
---

# Unlink inward junctions before removing approved worktrees

FR-052 records orphaned harness scratch directories with inward junctions. Ruling 367 §2 authorizes the cleanup change in [coord-core.py](../ai-forward-pack/scripts/coord-core.py).

On Windows, explicit worktree removal runs a prepass after the existing cleanliness, merge and ownership checks pass. The prepass walks plain directories using no-follow metadata, then unlinks each inward NTFS directory junction with a nonrecursive directory removal. It reports the number of links removed. Outward junctions and other reparse points are left to the existing Git removal path. A filesystem error in the prepass stops removal and leaves Git's worktree registration in place for diagnosis.

[The FR-052 test](../../tests/test_fr052_reparse_cleanup.py) exercises real NTFS junctions, including a dangling inward junction and a junction to a sibling directory. It also exercises dry-run, dirty-worktree refusal and explicit removal in a temporary Git repository.

Preserve the annotated `# repo-local deviation (FR-052, Ruling 367)` during `/updatepack` until the installed pack provides equivalent behavior and passes the same test.

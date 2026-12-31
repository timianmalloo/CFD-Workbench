---
id: proof-rulings-rotation
title: "Rotation of the rulings register: the script for conditions 2 and 3 of Ruling 409 D7"
type: proof-pack
summary: "One script that says, in a scratch clone, whether the rotated main of the rulings register can run between two joins: check 8 green, and every open track branch merges with it with the citation check and check-docs green."
status: active
owner: "@timianmalloo"
phase: design
tags: [rulings, register, rotation, fr-291]
links:
  - { to: design-rulings-register-rotation, rel: implements }
  - { to: rulings, rel: depends-on }
review-by: 2027-06-27
---

# Rotation of the rulings register: conditions 2 and 3

`py -3.15 docs/proof/rulings-rotation/open_branches.py <rotated ref>` answers conditions 2 and 3 of Ruling 409 D7.
The rotated ref is `main` of that day with the rotation (design section 12, commit 5) committed on a local branch.
The script builds its own scratch clone, stops at the first red result and removes the clone. It also records two
made-up rulings on the rotated register there and runs `rejoin` on it. It checks no other
condition: 1 (commits 1 to 4 joined), 4 (the Owner seat's helpers) and 5 (the hold) stay with the Runner.

The open track branches are the unmerged local branches that match `8w/*`. It prints the unmerged branches outside
the pattern, so that nothing is left out without a line. `--pattern` changes the choice.

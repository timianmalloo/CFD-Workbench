---
id: design-rulings-register-rotation
title: "Design: the rulings register is split into volumes, and every ruling and every citation is still found (FR-291)"
type: design
status: proposed
owner: "@timianmalloo"
phase: design - documents only (track GV); the rotation is not executed by this slice
tags: [coordination, rulings, register, rotation, volumes, docs-graph, fr-291]
links:
  - { to: forensic-review-rev3-backlog, rel: implements }
  - { to: rulings, rel: depends-on }
  - { to: design-process-honesty-ci-cadence, rel: relates-to }
  - { to: design-durable-session-coordination, rel: relates-to }
review-by: 2027-06-27
summary: >-
  The rulings register is one append-only file that grows toward a limit of 4 MiB. This design closes the present file as volume 1
  and writes new rulings into the next volume, so no line citation moves. One function gives the volumes in order to every reader, a
  small page lists and seals them and takes over the id `rulings`, and a missing volume turns every reader red.
---

# Design: the rulings register is split into volumes

- **Status:** Proposed. The Data and Persistence lens holds a veto on sections 1, 2, 4, 6 and 10 and on checks 1 to 5. It read the design at `f4c4bb35`: the veto is not triggered, and the design is fit for a build contract with three texts, which are now in sections 3, 4 and 11.
- **Authority:** FR-291 (`docs/backlog/forensic-review-rev3.md:158`); Rulings 389 (D1), 393 (D4) and 397 (D3).
- **Tier:** T2. A reader that sees only part of the register can stay green on a decision that was taken back.
- **Read at:** code at `2fdf5c24`. The register was read at `d0fa37f7`, where it has 408 rulings. *Measured* means that a script ran on a scratch copy. *Inferred* marks what was not observed.

**Not in scope:** the rotation itself; the text of any ruling; any limit; other registers. This rule would not fit `docs/lessons/defect-classes.md` as it is, because its entries get dated notes later, so an old part of it cannot be sealed.

## 0. The answers, in short

| # | Question | Answer |
|---|---|---|
| 1 | The split | Rule A. `docs/notes/rulings.md` stays where it is and closes as volume 1. New rulings go into `docs/notes/rulings-2.md` |
| 2 | When a volume closes | `decide rule` closes it, before it writes a ruling, when the open volume is 1 MiB or more |
| 3 | The one definition | `volumes(root)` in the new file `docs/ai-forward-pack/scripts/coord_rulings.py`. It reads a small register page |
| 4 | Fail closed | The function raises on a volume that is missing, empty, out of order, repeated, unlisted or changed. No reader catches it to go on |
| 5 | Order | The order of the page, then the order of the file. The status gate prints the file of the volume and its own line |
| 6 | Line citations | 85, in 31 files. None moves under rule A. The page seals the line of the first ruling, so none can move later |
| 7 | The graph | The id `rulings` goes to the page. The largest traversal at 2 hops falls from 1,399 chunks to 993 |
| 8 | The views | One view for each volume, and a small one for the page |
| 9 | The dates | At the rate of 2026-12-29, 2 MiB on 2026-12-31 and red on 2027-01-02. At the rate of two weeks, 2027-01-19 and 2027-03-02 |
| 10 | Undo | One revert before the first new ruling. After it, one command, `rejoin`, and one commit |

## 1. The rule of the split

**What exists (measured).** 1,246,840 bytes, 3,523 lines, 408 rulings. The numbers rise by one from 1 to 408 with no gap. The largest ruling has 30,545 bytes.

| | A: the past stays | B: the present stays |
|---|---|---|
| Rule | `rulings.md` closes as volume 1; new rulings go into a new file | Old rulings move into an archive; `rulings.md` keeps the newest |
| Bytes moved at the first split | 0 | About 1.06 MB if the newest 20 stay |
| Line citations broken | 0 of 85 | Every one whose target moves or shifts: all 85, unless a script repairs them |
| Links to the path `rulings.md` broken | 0 | 0, but a link to an old ruling now opens a file without it |
| Tools changed | The seven readers of section 3 | The same seven: a reader of the newest part alone is wrong in both |
| At the next split | Nothing moves again | Rulings move again, and so do their citations |
| A reader that knows only the old path sees | The old rulings, and misses the new | The new rulings, and misses the old |

**Decision: A.** A ruling is not edited in place, so a closed volume never has to change, and no citation has to be repaired.

**When A is wrong.**

- Volume 1 passes 2 MiB before it closes. It then keeps the notice of the headroom check for good. The answer is a cut at a ruling inside volume 1 (section 9), which moves only the tail.
- The main risk is people and agents who open `rulings.md` out of habit for the newest ruling: the path stands on 453 lines of tracked text (measured, without views, audit files and the register). Under A they find a complete but old file. So the title and the summary in the frontmatter of volume 1 say that it is closed and name the page. These lines are replaced one for one, so that no line below them moves.

## 2. When a volume closes

**The rule.** `decide rule` looks at the open volume before it writes. If that file has **1,048,576 bytes (1 MiB) or more**, it closes the volume and writes the ruling into the next one.

- **A machine can check it.** The size decides, and nothing else. A number would not do: the last 20 rulings average 9.5 kB and the largest has 30.5 kB.
- **The margin.** A closed volume has at most 1 MiB and one ruling. That is about a quarter of the limit, and the notice starts at half (`tools/check-docs.py:165`). Only volume 1 is larger, because it is already over 1 MiB (since Ruling 388).
- **Who acts.** The command, in the same step as the ruling. Nobody has to remember a date, and no later split needs a track.
- **What follows a new volume.** It is a new document, so the index and its view are due: `derive` and the renderer run before the next `check-docs`. `decide rule` prints every path that has to be committed.
- **A plan may end in the middle of a volume.** A plan cites rulings by number, and a number does not name its volume.

## 3. One definition of "the register"

### The register page

`docs/notes/rulings-register.md` is new. Its grain: **one row is exactly one volume.**

| volume | file | first ruling | last ruling | state | line of the first ruling | seal |
|---|---|---|---|---|---|---|
| 1 | `docs/notes/rulings.md` | 1 | *n* | closed | 24 | SHA-256 |
| 2 | `docs/notes/rulings-2.md` | *n* + 1 | | open | | |

- The seal is the SHA-256 of the volume from its first ruling heading to its end. The frontmatter is outside the seal, because `docs-graph.py flag` and `clear-flag` may edit it.
- The numbers and the seal in a closed row are only compared, never used as a source. The headings stay the only definition of a ruling.
- An open row has no last number and no seal.
- The seal alone catches a one-sided edit only: who changes a closed volume and its row together passes it. So a gate compares each closed row with the branch's base; a changed closed row is red, except in a `rejoin` or cut commit. The gate knows a `rejoin` or cut commit by content, never by its message: over all volumes, the ruling blocks of the base, in order, are a byte-equal prefix of those of the head. A changed closed row also has to be removed or to have another last ruling number (Ruling 420, AE-02), so a change of its line alone is red.
- **Only one designated clone may issue rulings. Separate clones do not share the lock.**
- **A recorded ruling does not change (Ruling 421).** Every ruling of a base, open or closed, heading included, is compared byte for byte, and new text is only appended. The bases are HEAD, its parents, the merge base with main and the last pushed head of main as the clone has it; a change two commits back on main that is already pushed is not seen. A difference is red unless a line of `docs/notes/rulings-exceptions.md` allows it: `| number | old SHA-256 | new SHA-256 | Ruling n, or human, date: direction |`. The refusal prints both hashes. The file only grows. A conflict marker in a volume is refused. A ruling never moves to another line of its volume, open or closed, except behind rulings that a cut or a `rejoin` brought in; no line of exception exists for a frontmatter edit that shifts lines, so such an edit is not made. A review flag of the graph is written on the one line of `review-suggested` and moves no line; a register without that key (`rulings.md` before the rotation) gains lines from a `flag`, and they are taken out by hand: `clear-flag`, then delete the `review-suggested: []` line that it leaves. An append adds nothing to the ruling before it. `decide rule` writes only in the primary checkout on `main`, under one exclusive lock, shared by the worktrees of a clone and never released by age.

### The function

`docs/ai-forward-pack/scripts/coord_rulings.py` is new and uses the standard library only.

| Call | Gives | Used by |
|---|---|---|
| `volumes(root)` | The volumes in order: number, path, text. Raises `RegisterError(code, detail)` | every Python reader |
| `rulings(root)` | Each ruling in order: number, title, block, path, line | the same |
| `coord_rulings.py --root <root> has <n>` | Exit 0 if *n* is a heading, 1 if not, 4 if the register cannot be read | shell scripts |
| `coord_rulings.py show <n>` | The ruling, with its file and line | people and agents |
| `coord_rulings.py rejoin` | The undo of section 10 | the Runner |

**With no page there is one volume,** `rulings.md`, as today. So the code can join long before the rotation and changes nothing. The absence of the page is safe because of the id: if `rulings.md` has the id `rulings-1`, or a file `rulings-<n>.md` exists, a missing page is an error.

**Where it lives, and why.** Beside `coord-decide.py`, which already loads its siblings by path (`coord-decide.py:113-120`). A tool under `tools/` loads it by path too, as `tools/check-docs.py:143-145` loads `docs-graph.py`. A shell script runs it with the interpreter that `bash tools/ensure-python.sh --check` prints.

**The pack is a managed copy.** Three edits there are repo-local deviations, each marked `# repo-local deviation: <reason>, Ruling <n>` as `docs-graph.py:76` is:

1. the new file `coord_rulings.py`, marked in its first lines;
2. `coord-decide.py`;
3. `verify-ruling-citations.py`.

A pack update carries an edited file over by a three-way merge and reports a conflict (`pack-apply.py:587-622`). It leaves alone a file that the pack does not have, because it walks the files of the pack only (`pack-apply.py:753-766`, read and not run). If an update did restore the old verifier, it would read volume 1 alone and fail on the first citation of a newer ruling.

### Every reader of the path

The contract of this slice names six tools, the graph and the Explorer. A search found one more tool, `resume_drill.py`.

| Reader | Where | Change |
|---|---|---|
| `decide rule`, `decide list` | `coord-decide.py:59, 129-170, 286-359, 383-404` | Reads all volumes; writes to the open one. `--register` that names a volume of the page is refused |
| the citation verifier | `verify-ruling-citations.py:60, 82-95, 129-138` | Definitions from all volumes. It names file and line for a number defined twice |
| the status gate | `tools/check-adr-status.py:58-73, 86, 115-119` | Section 5 |
| process honesty | `tools/check-process-honesty-cadence.py:32, 108-110, 151-157, 177` | Asks the function for the number |
| reader sharing | `tools/check-reader-sharing.py:105-110` | The set of numbers from the function |
| the readiness ring | `tools/readiness-ring.sh:39-61, 146, 216` | `has <n>` in place of `grep`; the argument is the root and not the file |
| **the resume drill** (not in the contract) | `tools/coord-owner/resume_drill.py:51, 236-250` | The newest ruling over all volumes |
| the graph and the headroom check | `docs-graph.py:74-78`; `tools/check-docs.py:137-165` | None. Each volume is an ordinary source |
| the Explorer | `docs/index.html:626` and its template | None |

Fixtures that write a register: `tests/test_fr051_coord_resume.py:53`; `tests/test_wave3_repo_gates.py:180`; `tools/check-adr-status.py:164, 207`; `tools/check-process-honesty-cadence.py:206`; `tools/readiness-ring.sh:182, 210, 223`. None has a page, so the text that they write stays. In the ring, the cases that pass the file (182, 210) pass a root instead, because the argument of the check changes. Three old scripts under `docs/proof` and `docs/reviews` name the path. They are records of runs that are over, and stay.

**Text that names the one path** and needs a sentence: `execute-with-coordination` (`SKILL.md:76, 84` and `reference/agy-swarm.md:70`) and `prepare-for-coordination` (`SKILL.md:58`), each in its `.claude`, `.agents` and `.grok` copy; `.github/instructions/agent-coordination.instructions.md:35` and its `.claude/knowledge` copy.

**One reader outside the tree.** The Owner's scratch helper `record_ruling.sh` greps `^### Ruling N ` in `docs/notes/rulings.md`, before the write for the ruling before it and after the write for the new one. It then gives the same path to `compare_register.py`. After the split both read volume 1 only. The first ruling in volume 2 is written, and the helper then stops with exit 6, "heading not found after the write"; for the next one it stops with exit 4, because the ruling before it seems to be missing (read, not run). So the build tells the Runner, before commit 5, that the helper has to ask `coord_rulings.py has <n>` and has to compare in the file that `decide rule` prints as `register`.

### Found on the way: the thousandth ruling

`coord-decide.py:69` and `verify-ruling-citations.py:64-66` read a number of at most three digits. A register with headings 999 and 1000 gives 1000 as the next number (measured with `parse_register` and `next_number`). So the number 1000 would be given again and again, and the verifier would see neither the headings nor the citations. The one function reads four digits, and the verifier takes its pattern from there. No tracked prose under `docs`, `.agents/log`, `.github` or `.claude` has the word Ruling before a four-digit number today (searched), so the wider pattern adds no false citation.

## 4. Fail closed

**Why it matters (measured).** The status gate on the newest rulings alone, from 388 on, finds 0 accepted ADRs, 0 withheld and so no mismatch: exit 0. On volume 1 alone it gives today's counts for ever, also after a newer ruling takes an acceptance back.

| What is wrong | Code | How it is seen |
|---|---|---|
| A listed file is missing | `RULINGS-VOLUME-MISSING` | The page names it |
| A volume has no ruling | `RULINGS-VOLUME-EMPTY` | An open volume is created with its first ruling, so none is ever empty |
| The numbers do not run on by one, inside a volume or from one to the next | `RULINGS-ORDER` | Read from the headings |
| A number is defined twice, in one volume or in two | `RULINGS-DUPLICATE` | The same; both places are named |
| A file `rulings-<n>.md` is not on the page | `RULINGS-UNLISTED` | The folder is listed |
| The page is missing after a split | `RULINGS-PAGE-MISSING` | The id of `rulings.md`, or a second volume, shows the split |
| The page is malformed: two open rows, an open row that is not the last, a gap in the volumes | `RULINGS-PAGE` | Read from the page |
| A closed volume has other bytes, or its first ruling is on another line | `RULINGS-SEAL` | The seal and the line in the page |

**What each reader does with an error:**

| Reader | On `RegisterError` |
|---|---|
| `decide rule` | Refuses with `COORD-RULING-NOT-CHECKED`, exit 4. It writes nothing and gives no number |
| `decide list` | Prints `NOT CHECKED` and the code, as it does today for a missing file |
| citation verifier, status gate, process honesty, reader sharing | Prints the code and the file; exit 1 |
| readiness ring | `has` gives 4; the ring prints `READINESS-FAIL` with the code. It never reads 4 as "not a heading" |
| resume drill | The state of `latest_ruling` is `invalid` with the code, and the drill does not report the older number |

**What is not seen.** If the newest volume and its row on the page are both removed, the page is consistent. Then the verifier is red as soon as one text cites a ruling of that volume. But `decide rule` would give the numbers of that volume again, and the citations would then resolve to other rulings. So `decide rule` refuses when the next number is not above the highest number that any text cites. It takes the citations from the search of the verifier. Check 5 plants this fault. Two limits stay: a removed ruling that no text cites is not seen, and a text that cites a number before it is ruled stops `decide rule` until that text is corrected.

**The write.** To open a volume, `decide rule` writes the new file first and then replaces the page in one step. If it stops in between, the new file is unlisted and every reader is red. The remedy that it prints: delete the unlisted file, whose one ruling has not been given to anybody yet, and rule again. A forgotten file cannot pass a join either, because the join refuses untracked files (`conductor-join.py:322-336`).

## 5. Order across volumes

The last sentence on an ADR decides, in the order of the whole register (`check-adr-status.py:58-73`). So the gate reads the volumes in the order of the page and carries the place with each decision: the file of the volume and the line in that file. A mismatch prints, for example, `withheld by docs/notes/rulings-2.md:41`. `--text` stays as it is: it reads its text after the last volume.

**Today's data cannot show a wrong order.** All 15 decided ADRs (14 accepted, 1 withheld) are decided before Ruling 388. With the two halves swapped, the counts are the same (measured). So check 4 needs a planted register, and a green run on the real one is no proof of the order.

## 6. Citations by line

**The count.** `git grep -E "rulings\.md:[0-9]+"` without views, audit files and the index: 85 matches in 31 files, 49 different places, 9 of them ranges. No place is blank. Of the 85, 74 stand on a line that also names a ruling, and in 71 of these the place is inside a ruling named there. The other three were opened in part and not judged; they are as right or wrong after the split as before.

**Not in the count:** four lines of the register itself say "register line …" or "the register, lines …" with no file name. Some mean this register and some the register of defect classes: line 4927 does not exist here. All were written before the split, so those that mean this register mean volume 1. After the split, a citation by line names the file.

**What moves.** Nothing, under rule A. In the rehearsal of section 10 the id was changed in place: 3,523 lines before and after, and line 2 the only one that differs.

**What keeps it so.** The seal covers the text, and the page holds the line of the first ruling. Together with the comparison with the base (section 3) they fix every line of a closed volume. This is needed: in 342 commits the register was changed other than at its end 7 times (measured), and a review flag of the graph is written into the frontmatter (`docs-graph.py:1242-1264`).

**A review flag on a closed volume.** `docs-graph.py flag` writes a flag as extra lines (`docs-graph.py:1250-1257`). The first ruling moves down, the seal check is red, and `decide rule` stops.

- **Who clears it:** the session that ran `flag`, in the same commit. If the flag is already on `main`, the Runner, before the next ruling.
- **How:** `py -3.15 docs/ai-forward-pack/scripts/docs-graph.py clear-flag --id rulings-1 --by <id of the changed document>`, with the id of the volume that is flagged. The command also derives the index. A closed volume needs no review, because its text does not change.
- **What makes that enough:** the frontmatter of every volume has the line `review-suggested: []` from the start. Without it, clearing leaves that line behind and the first ruling stays one line too low (measured with the edit function of the script on a copy of the register: line 24, flagged 26, cleared 25). With it, clearing gives the same bytes back (measured). `docs-graph.py` writes and clears the flag on that one line. In `rulings.md` the key takes the line that the one-line form of `links` frees, so that no line moves.

**When a script must move them.** Only for the cut of section 9 and the undo of section 10. Both move one whole block of rulings, so all lines in it shift by one constant. The script:

1. finds every citation of the file, its ranges and the lists of lines that follow a range (3 today);
2. takes those that point into the moved block, and leaves the others;
3. writes the new file name and the line plus the constant;
4. reads the old text at the old place from git and the new text at the new place, and stops with nothing written if one pair differs;
5. prints the count found, moved and left. The three must add up.

Audit files are records and are not changed. Views are rendered again.

## 7. The graph

**What the ids name.**

| File | id | Links |
|---|---|---|
| `docs/notes/rulings-register.md` | `rulings` | `relates-to` each volume |
| `docs/notes/rulings.md` | `rulings-1` | as today |
| `docs/notes/rulings-<n>.md` | `rulings-<n>` | `relates-to` `rulings` |

The documents that link to `rulings` mean the register as a whole, so the id goes to the page and no link is edited. The grounding policy does not follow `relates-to` (`docs-graph.py:51-58`), so a traversal reads the page and stops there.

**The cost (measured on a scratch copy of all documents, limit lifted, with the 408 rulings of `d0fa37f7`).** 206 documents link to `rulings`: 172 by `depends-on`, 21 by `implements`, 13 by `relates-to`. The chunks of a traversal, for those documents:

| Case | Chunks of `rulings` | Largest, 1 hop | Largest, 2 hops | Over 1,024 at 2 hops | Over 2,048 |
|---|---|---|---|---|---|
| Today | 409 | 871 | 1,399 | 30 of 206 | 0 |
| A, the id stays on volume 1 | 409 | 871 | 1,399 | 30 | 0 |
| **A, the id goes to the page** | 3 | 465 | **993** | **0** | 0 |
| B, the newest 20 stay | 21 | 483 | 1,011 | 0 | 0 |
| B, the newest 100 stay | 101 | 563 | 1,091 | 2 | 0 |
| B, the newest 200 stay | 201 | 663 | 1,191 | 8 | 0 |

No case passes 1,024 at 1 hop. Over all 864 documents, 39 pass 1,024 at 2 hops today and none after the split with the page. The largest is always `spec-amendments-1-7`.

**What follows.**

- **A split alone does not help.** With the id on volume 1, all 30 still exit 4. The page is what meets the check of the row.
- **The room under 1,024 is 31 chunks.** A chunk is about one heading. So the page has at most five headings, and the growth of other documents will soon pass 1,024 without any ruling. The branch that raises the limit to 2,048 (Ruling 397, D3) is still needed.
- **Under 2,048 every document passes today, with no split.** There the split is for the size of the file, not for the chunks.

**What is lost.** A grounding packet for one of these documents no longer holds the text of rulings. Today 194 documents reach the register at 1 hop and 376 at 2. How often a ruling fits into the packet of 64 KiB was not measured. In its place, `coord_rulings.py show <n>` gives one ruling, and a document that needs a volume can link to its id and pay for it.

## 8. The views

Today `rulings.html` has 1,310,884 bytes. Afterwards each volume has its own view, and the view of a closed volume is rendered for the last time when it closes. Later views have about 1.1 MB (Inferred, from the ratio today).

**How a reader finds Ruling 397.** The Explorer opens `rulings`, which is now the page. The table shows which volume holds 397. The reader opens that view and searches for "Ruling 397 —". Or runs `show 397`.

The page does not list the titles. They would be a second copy, 58 kB today, and `decide list` prints them from the headings. The renderer writes headings with no anchor (seen in `rulings.html`), so a link into the middle of a view is not possible. That is a next step for the renderer, not a part of this design.

## 9. If the due point comes first

**The two points.** The notice starts at 2,097,152 bytes. `check-docs` fails at 3,774,874 bytes, nine tenths of 4 MiB. From 1,246,840 bytes at 18:32 on 2026-12-29 (-08:00), 850,312 and 2,528,034 bytes are left. The sizes come from git. **The dates are Inferred:** they assume that the rate goes on day and night.

| Rate, measured over | kB for each hour | Notice at 2 MiB | Red |
|---|---|---|---|
| 2026-12-29, 04:23 to 18:32 | 26.3 | 2026-12-31 | 2027-01-02 |
| 2026-12-29, 12:42 to 18:32 | 14.9 | 2027-01-01 | 2027-01-05 |
| 2026-12-15 to 2026-12-29 | 1.7 | 2027-01-19 | 2027-03-02 |

**The fallback, which this design assumes:** no rotation while a code track is open. At 2 MiB only a notice prints, with the size, on each run of `check-docs`. The hard end is the red point: from there no join passes.

**The smallest step between two joins.** It has two parts:

1. **The readers** (commits 1 to 4 of section 12). One join of tools and tests, with no page. All readers give what they give today. This is ordinary code work, not a rotation.
2. **The rotation** (commit 5). Documents only: the page is added, and the id, title and summary of `rulings.md` change in place, with `links` written on one line and `review-suggested: []` on the line that this frees. The next ruling then opens volume 2 by itself.

Why part 2 should be safe with code tracks open: only the Owner's command writes the register, so a track has no edit there that could conflict; no line moves; and a track that merges `main` gets readers and page together. Two conditions: part 1 is on `main` before, and no ruling is written while part 2 joins. This is Inferred, not run. **Whether part 2 may run is for the Owner** (D-1).

**If volume 1 passes 2 MiB before it closes,** the rotation cuts it at the last ruling that ends under 2 MiB. The rulings after the cut go into volume 2, and the citations into them move by script (section 6). So 2 MiB is not a point of no return.

## 10. Undo

**What the rehearsal was.** A throwaway script, not committed, ran `git` commands in a scratch repository on a copy of the real register with three made-up rulings, 409 to 411. The page was a stand-in of one or two rows. `rejoin` does not exist yet: the script joined the bytes itself, and it moved no citation. Its output, shortened:

```text
U1 revert before any new ruling: exit 0 register equals the start: True page gone: True
U2 revert after three rulings: exit 1 | CONFLICT (modify/delete): docs/notes/rulings-register.md
   rulings 409 to 411 in volume 1 after it: False
U3 rejoin: byte-equal to a register that was never split: True
   line N of volume 2 is line N + 3517 : True
   the rejoin is itself undone by one revert: exit 0 volume 2 back: True
```

So the method is shown, and the command is a description until check 8 is green.

| When | How | Result (measured) |
|---|---|---|
| Before the first new ruling | `git revert` of commit 5 | Exit 0; the register has the same bytes as before |
| After new rulings | the same `git revert` | **Exit 1, a conflict.** The new rulings are not in volume 1 |
| After new rulings | the bytes joined by the script, as `rejoin` will do, then one commit | The register has the same bytes as one that was never split |

One plain revert **cannot** be the undo after new rulings: they stand only in volume 2, and a revert does not move them. So `rejoin` is the undo. It puts the rulings of the later volumes behind volume 1, gives `rulings.md` its id back, moves the citations into the later volumes by one constant for each volume, and removes those files and the page. Checks 1 to 3 run on the result before it is committed. That commit can itself be taken back with one revert (measured in the rehearsal).

`rejoin` refuses, before it writes, when a reference that resolves today would not resolve afterwards (a line citation that cannot move, a link to a file that goes; also in the rulings of the later volumes, which survive it), over every tracked text file except the named list `LEFT_OUT` of `coord_rulings.py`, and when a view beside a file that goes was not written by the renderer. It refuses when the result would pass nine tenths of the limit. From there on the split cannot be undone without a higher limit. With no page the readers work on one file, so their commits stay.

## 11. The checks of the build

Each is red first, with its planted fault.

| # | Name | What it shows | Planted fault | Script | Gate |
|---|---|---|---|---|---|
| 1 | `RULINGS-NUMBERS` | The numbers over all volumes equal the numbers before, each once, in order | One ruling dropped; one in two volumes | `docs/proof/rulings-rotation/prove.py` | **One-time**, at commit 5 and at a `rejoin` |
| 1b | `RULINGS-VOLUMES` | The codes of section 4, except the seal | One tree for each row | `coord_rulings.py --self-test` | `check-docs`, on each join and in CI |
| 2 | `RULINGS-BLOCKS` | The bytes of each ruling are equal before and after | One character changed | `prove.py` | **One-time** |
| 2b | `RULINGS-SEAL` | A closed volume keeps its bytes and its first line | One character changed; one line added to the frontmatter; a closed volume and its row changed together, against the base | `coord_rulings.py --self-test`; on the real files, and against the base, in `verify-ruling-citations.py` | `check-docs`; `run-verify-gates` |
| 3 | `RULINGS-CITATIONS` | Each number resolves; each cited line shows the same text | One citation moved by one line; a citation of a number with no heading | By number: `verify-ruling-citations.py`. By line: `prove.py` | `run-verify-gates`; by line **one-time**, afterwards held by 2b |
| 4 | `ADR-STATUS-VOLUMES` | Accepted in volume 1 and withheld in volume 2 reads withheld, and prints the file of volume 2. On the real register the counts of ADRs, accepted and withheld are equal before and after | The volumes read in the wrong order; volume 2 not read | `check-adr-status.py --self-test`; the counts in `prove.py` | `check-docs`; the counts **one-time** |
| 5 | `RULINGS-NEXT` | `decide rule` gives the next number over all volumes and writes to the open one; at 1 MiB it opens the next; after 999 and 1000 it gives 1001; it refuses when the next number is not above the highest number that any text cites | Only the newest volume read, with an empty and with a filled one; the pattern of three digits; the newest volume and its row of the page removed, while a text cites one of its rulings | `tests/test_rulings_register.py` | the Python tests of `tools/run-tests.sh` |
| 6 | `RULINGS-READERS-CLOSED` | Each of the seven readers of section 3 fails on a missing volume and names it | Volume 1 removed; then volume 2 | `tests/test_rulings_register.py`; for the ring, `readiness-ring.sh --self-test` | `run-tests.sh`; the join and CI |
| 7 | `RULINGS-HEADROOM` | No notice for a volume; a traversal at 2 hops exits 0 from each document that links to `rulings` | The tree before the rotation, at 1,024: 30 exit 4 | The notice: `GRAPH-SOURCE-HEADROOM`. The traversals: `prove.py` | `check-docs`; the traversals **one-time** |
| 8 | `RULINGS-REJOIN` | Red first, before commit 5: split, three rulings, one line citation into volume 2, `rejoin`; the bytes equal the unsplit register and the citation shows the same text | The constant off by one | `tests/test_rulings_register.py`, on `coord_rulings.py rejoin` | the Python tests of `tools/run-tests.sh` |

Check 6 also guards the list of readers: it searches `tools`, `docs/ai-forward-pack/scripts` and `tests` for the path of the register, and fails on a file that is neither one of the seven nor on a short list with a reason. Without this, a new tool could read volume 1 alone.

`tests/test_rulings_register.py` is new, and `run-tests.sh:117` finds it by its name. A join of documents only does not run it. So the parts that a documents-only change can break, 1b, 2b, 3 and 4, stand in `check-docs` or `run-verify-gates`.

## 12. The build, in order

| Commit | Files | Checks |
|---|---|---|
| 1. The function | `coord_rulings.py`; its self-test in `tools/check-docs.py` | 1b, 2b |
| 2. The gates | `verify-ruling-citations.py`, `check-adr-status.py`, `check-process-honesty-cadence.py`, `check-reader-sharing.py` | 3, 4 |
| 3. The writer | `coord-decide.py`; `tests/test_rulings_register.py` | 5 |
| 4. The other readers and the undo | `readiness-ring.sh`, `resume_drill.py`; the skill texts of section 3; `rejoin` in `coord_rulings.py` | 6, 8 |
| 5. The rotation, a later join | `rulings-register.md` and its view; lines of the frontmatter of `rulings.md`; `prove.py` with a short note; the index | 1, 2, 3, 4, 7 |

Commits 1 to 4 change no result on `main`, because there is no page. Each is taken back with one revert, the last first.

## 13. Open points

The Owner rules on each. The last column is the position of the Data and Persistence lens, not a decision.

| # | Question | Recommendation | Fallback in this design | Position of the lens |
|---|---|---|---|---|
| D-1 | May commit 5 run between two joins while code tracks are open? | Yes, under the two conditions of section 9 | No. Only a notice prints at 2 MiB | Yes, after check 8 is green |
| D-2 | The contract asks for an undo by one revert after new rulings. That is not possible (section 10). Is `rejoin` and one commit accepted? | Yes | `rejoin` | Yes, with check 8 |
| D-3 | The defect of the thousandth ruling: in this build or before it? | In this build. 591 numbers are left | In this build | In this build (verified at `coord-decide.py:68-69`) |
| D-4 | Grounding packets lose the text of rulings (section 7). Is that accepted for every document that links to `rulings`? | Yes, with `show <n>` | The page takes the id | Yes |

**Not verified:** no reader was changed or run on two volumes; the Explorer was not opened in a browser; a pack update was not run; `rejoin` is not written, and its rehearsal used a stand-in for the page and moved no citation; the rule by which the gate knows a `rejoin` or cut commit is fixed in section 3 (by content, never by its message), and only its mechanism is left to the build contract: how the gate finds the base and reads its volumes.

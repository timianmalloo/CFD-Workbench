---
id: proof-join-hosted
title: "A join takes ten checks by name from the hosted run of its exact tree: each is red there on a fault of its own"
type: proof-pack
summary: "Ruling 480: the ten commands of join-hosted.json are green in one Linux run; a fault planted in what each of them checks is red there; a fault that only Windows shows is caught on the laptop."
status: active
owner: "@join-short"
phase: coordination
tags: [join, ci, readiness, proof]
links:
  - { to: rulings, rel: depends-on }
---

# What a join takes from its hosted run

**Question (Ruling 480 D1).** Is each of the ten things that a join takes by name really checked by the hosted run, and can a join
pass that was stopped before? In joint 28 the ten took 14.7 of the 21 minutes that its checks held the laptop.

```
python3 docs/proof/join-hosted/plants.py          # on HEAD, in a worktree of its own: a fault in what each row checks; exit 0 when each is red
python3 docs/proof/join-hosted/plants.py named    # each row, while every program that it does not name fails
```

## Seen on GitHub, Ubuntu, 2027-01-02

The job `docs`, the same text as in `tests.yml`: all ten steps green in one job, in under two minutes (runs 53339761361 and 53347176333). Each
fault alone, same runs; the lines are in `output.txt`:

| Row | The fault | What the row said |
|---|---|---|
| check-docs.py | a backlog row with a status as its kind | `BACKLOG-KIND-STATUS FAIL ... FR-9999` |
| run-verify-gates.py | a conflict marker in a document | `FAIL verify-no-conflict-markers.py` |
| readiness-ring.sh --self-test | a new red of the ring passes | `SELFTEST FAIL a new FAIL fails` |
| conductor-join.py --self-test | a red step does not stop the join | `a nonzero command was allowed through the join runner` |
| join-ring.sh --self-test | a refused hosted run goes on | `SELFTEST FAIL a refused hosted run is a red` |
| laptop-checks.sh --self-test | a check that did not run is no red | `SELFTEST FAIL a check that does not run is a red` |
| desktop-daily.sh --self-test | the daily run starts on a loaded laptop | `SELFTEST FAIL a loaded laptop` |
| join_repeat.py --self-test | a repeat with another contract | `repeat with another contract: wanted 'NO ...'` |
| xaml-token-lint.py | a raw colour in a pane | `ActivityRail.axaml:136: major xaml-raw-color` |
| check-event-subscribers.py | an event that nobody listens to | `TEST-UNWIRED-EVENT NobodyListens` |

Before that the row of the join tool could not pass on Linux (run 53333355116): the `.sh` files of two of this repository's own rows in
its self-test had neither a first line nor the right to run.

## What only Windows shows

A join tool that ignores a red `.sh` on Windows alone is **green** on Linux (the last fault of `plants.py`, same run) and **red** on the
laptop. So a hosted green is not enough when such code changes. Three things bring a row back to the laptop:

1. **One of its programs changed** since it last ran here (`programs` in `join-hosted.json`; three files count for all). The command
   `named` above shows that a list is complete: it found two lists that were not (`xmsg.py` for the gates; `check-push-range.py` and `gate_files.py` for the readiness ring; runs 53339761361 and 53340390632), and later a third, when the self-test of the join ring began to start `join_hosted.py` (run 53352883008).
2. **The part that Windows has for itself** runs here in every join. Of the ten, two have one: a `.sh` that fails stops the join
   (`conductor-join.py`), and a hung harness is ended with the programs that it started (`readiness-ring.sh --kill-part`, which is red
   without its `taskkill`). The process list and the load counter of Windows (`join-ring.sh`) are stubs in the self-test on both systems;
   each join reads the real ones in its live ring. The gates run here again at the end of each join.
3. **No record**, or a red one, of its last run here.

What a command reads as text (documents, C#, XAML) does not bring it back: `.gitattributes` gives the same bytes on both systems.

**The same bytes, and another choice of files.** `rglob("*.cs")` finds `Signal.CS` on Windows and misses it on Linux, so an event in it
that nobody listens to was green on Linux alone (found by a reader, `tools/check-event-subscribers.py`, now mended). The ten rows were
walked for this kind:

| Kind | Found | Now |
|---|---|---|
| capitals in a name | About twenty programs that check-docs, the gates and the event check start look for files by a pattern. The XAML lint compares in small letters and has no such fault; the five self-tests in bash and the two of the join tool read only files that they write | `tools/check-file-names.py`, a part of check-docs: such a name is refused on both systems |
| path separators | The XAML lint prints them as the system has them; no result rests on it | as it was |
| line ends | `.gitattributes` gives LF; raw captures under `docs/proof` keep their bytes on both | as it was |
| order of files | Windows sorts without regard to capitals. Only the order of messages rests on it | as it was |

## A real run that the join refuses

Run 53340442624 of `tests.yml`, on a merge of main and this branch with the fault of the first row in it. The judge that a join asks before
main moves ended with exit 1: `HOSTED-REFUSED run 53340442624 has conclusion failure, not success`. Each of the ten, asked by name, was
refused with the same words. Asked about its step alone, the first row was refused as
`the step "Documentation graph and repository checks" of the job "docs" ended [("completed", "failure")], not once with success`, and the
nine after it as `skipped`. Two harness shares were red by the same fault (one of their Python tests runs `check-docs.py`), and one share was
cut at its limit of 45 minutes, which has nothing to do with it.

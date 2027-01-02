---
id: proof-su2-before-publishing
title: "SU2 release: the eight checks for the minute before publishing"
type: proof-pack
status: draft
owner: "@timianmalloo"
phase: implementation
tags: [su2, release, licence, supply-chain]
links:
  - { to: proof-su2-build-omp, rel: relates-to }
review-by: "2027-02-01"
summary: "The eight things the Security lens wants seen before the SU2 draft release is published, each with its command. None has been run on a draft yet."
---

# Before publishing the SU2 draft release

The workflow `.github/workflows/su2-release.yml` writes a **draft** and publishes nothing. Publishing is a
hand step, after all eight below. `TAG` is the draft's tag (`su2-8.5.0-omp-<run id>`), `RUN` the run id,
`LIST` the file of private words outside the repository (one word of 3 characters or more on each line; it stays on
this computer and is never put on GitHub), `RECEIPT` a file outside the repository and outside `.tmp-draft`.
Run in the repository, in Git bash.
**No draft exists yet; none of these commands has been run on one.** The publishing command is under step 8.

## Before the draft can exist

- The workflow file is on main: GitHub starts a `workflow_dispatch` workflow only from there.
- The pins in `tools/su2-release/pins-omp.json` are those of the trial run that `proven_run` names. While it is `null`, the recipe
  waits for its trial and `make` refuses. Then the draft: the command under "Exactly the scanned commit" below. A build that differs from a pin is refused before its upload. A change of `build.sh`
  or of the pinned packages needs a new trial first.

## Before the workflow is started: the scan of the source, before any upload

The workflow keeps the source and the binaries as artifacts for a day, and any signed-in person can fetch them.
So the source and the texts are scanned on the laptop first. Python 3.15 and git are enough (no Linux, no WSL).
`SRC` and `OUT` are new folders outside the repository.

```
git init -q SRC && git -C SRC fetch -q --depth 1 https://github.com/su2code/SU2.git 12eb826f049ef7f67df974dfcb44cf36ee07c0f8
git -C SRC -c core.longpaths=true checkout -q --detach FETCH_HEAD
git -C SRC -c core.longpaths=true submodule update --init externals/eigen externals/mel externals/meson externals/ninja
py -3.15 -I tools/su2-release/release.py preview --variant omp --source SRC --out OUT --words LIST --receipt PRE-RECEIPT
```

### Exactly the scanned commit

`PRE-RECEIPT` names the commit of this repository that was scanned; `preview` refuses a checkout with changes. **Exactly
this commit is dispatched,** with the receipt itself as the input. The workflow makes the texts and the source archive again and
compares each with its hash in the receipt, and its own commit with the one there, before its first upload and again before
the draft. A missing, other or extra line refuses. Main must stand on that commit. If main has
moved, scan again at the new commit.

```
COMMIT=$(sed -n 's/^# commit: //p' PRE-RECEIPT)
gh workflow run su2-release.yml --ref main -f receipt="$(cat PRE-RECEIPT)"
gh run view RUN --json headSha --jq .headSha   # must print COMMIT
```

**What this proves, and what not.** It proves that what is uploaded is what the receipt names. It does not prove that the scan
ran: anybody can write hashes into a file. That the scan ran with `LIST` is the act of the Coordinator, who runs the command
above and sends its receipt. The input of a run is public. The receipt holds the fixed words, a date, the commit, hashes and
file names from a fixed list; `preview` cannot write another line. So send the file that `preview` wrote and no other text.

**Do not start the workflow while `PRE-RECEIPT` is missing.** The command refuses another source than the pinned one
(the hash of the tar inside the archive), and tells only file names and counts. The binaries are not in this scan:
the workflow scans them with general patterns, and step 4 scans the draft.

## After the run: the logs and the binaries, on the laptop

`LIST` is `D:/Projects/CFD-Workbench-handoff/private/su2-words.txt`; no command prints it or a word of it. A hit is
told as a count for each file, ends the release and goes to the Owner. The artifacts expire after one day.

```
mkdir .tmp-logs && gh api repos/{owner}/{repo}/actions/runs/RUN/logs > .tmp-logs/logs.zip
py -3.15 -I tools/su2-release/release.py scan --out .tmp-logs --words LIST --words-only --receipt LOG-RECEIPT
gh run download RUN -D .tmp-built -p "su2-built-*" -p su2-source
py -3.15 -I tools/su2-release/release.py scan --out .tmp-built --words LIST --receipt BUILT-RECEIPT
```

The draft is step 4. The logs of a run of a public repository can be read by others before this scan: it finds, it
does not prevent. Not covered (Ruling 482): a private word that the compile step alone could bring in is public in
the artifacts for a day.

## The eight

1. **Amendment 3 is on main with the Security verdict.**
   `git fetch origin && git show origin/main:docs/adr/0014-openfoam-wsl2-windows-nvidia.md | grep -n "Amendment 3"`
2. **The archives and programs equal the pinned hashes.**
   `gh release download TAG -D .tmp-draft && (cd .tmp-draft && sha256sum *omp*.tar.gz) && grep -A6 -E '"(archives|su2_cfd_sha256)"' tools/su2-release/pins-omp.json`
3. **The offline source build is green on both processors, and what the source archive leaves out is named (SU2's Python tools too).**
   `gh run view RUN --log | grep "OFFLINE:"` (two lines), then `cat .tmp-draft/SOURCE-LEFT-OUT.txt`
4. **The scan with the private words is green on every file of the downloaded draft.** The workflow scanned with
   general patterns only.
   `py -3.15 -I tools/su2-release/release.py scan --out .tmp-draft --words LIST --receipt RECEIPT`
   **Do not publish while `RECEIPT` is missing.** It holds the hash list of the draft, the date and `findings: 0`,
   and counts for these files only:
   `diff <(grep -v '^#' RECEIPT) <(cd .tmp-draft && sha256sum * | sed 's/ \*/  /') && grep 'findings: 0' RECEIPT`
5. **The downloaded draft matches `SHA256SUMS`, with no extra file.**
   `(cd .tmp-draft && sha256sum -c SHA256SUMS && diff <(ls | grep -v '^SHA256SUMS$') <(awk '{print $2}' SHA256SUMS | sort) && echo NO-EXTRA-FILE)`
6. **HDF5 is recorded and is not in the programs** ([licence review](../../../tools/su2-release/LICENCE-REVIEW.md), "CGNS and HDF5").
   `gh run view RUN --log | grep "ABSENT: no MPI, METIS, ParMETIS, TecIO, CGNS or HDF5"` (two lines)
7. **Immutable releases are on, and exactly one draft has the tag.**
   `gh api repos/{owner}/{repo}/immutable-releases` (must say enabled);
   `gh release list --json tagName,isDraft --jq '[.[] | select(.tagName=="TAG")]'` (exactly one entry, `isDraft` true);
   `git ls-remote --tags origin TAG` (must print nothing).
8. **Security has cleared this tag and this `SHA256SUMS`.**
   `gh release view TAG --json isDraft,tagName,assets` and `cat .tmp-draft/SHA256SUMS`; the written verdict names both.

Then publish **at once**: `gh release edit TAG --draft=false`. A draft that waits can still be changed.

## What the scan does not do

It finds the words of `LIST`, mail addresses, home paths, and the user and host name of the computer that scans. It reads bytes and UTF-8 text. It does not read UTF-16 text, pictures, or text packed in a format other than
tar, zip, gzip, xz and bzip2. A mail address, home path, user or host name that the SU2 source itself holds is not a finding;
a word of `LIST` always is, unless an `allow:` line covers it.

**Residual risk** (Security): whoever holds the maintainer's account can change pin and release together.

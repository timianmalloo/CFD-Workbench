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
**No draft exists yet; none of these commands has been run on one.**

## Before the draft can exist

- The workflow file is on main: GitHub starts a `workflow_dispatch` workflow only from there.
- **First run (trial):** `gh workflow run su2-release.yml --ref main`. The pins are empty, so it builds, proves
  the offline build and writes no set. Put `archive_sha256` and `su2_cfd_sha256` of both `build.json` prints
  into `tools/su2-release/pins-omp.json`, set `proven_run`, and join that change.
- **Second run:** the same command writes the draft.

## The eight

1. **Amendment 3 is on main with the Security verdict.**
   `git fetch origin && git show origin/main:docs/adr/0014-openfoam-wsl2-windows-nvidia.md | grep -n "Amendment 3"`
2. **The archives and programs equal the pinned hashes.**
   `gh release download TAG -D .tmp-draft && (cd .tmp-draft && sha256sum *omp*.tar.gz) && grep -A6 -E '"(archives|su2_cfd_sha256)"' tools/su2-release/pins-omp.json`
3. **The offline source build is green on both processors, and what the source archive leaves out is named.**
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
7. **Immutable releases are on and the tag is new.**
   `gh api repos/{owner}/{repo}/immutable-releases` (must say enabled), then `git ls-remote --tags origin TAG` (must print nothing)
8. **Security has cleared this draft**, by its tag and its `SHA256SUMS`.
   `gh release view TAG --json isDraft,tagName,assets` and `cat .tmp-draft/SHA256SUMS`; the written verdict names both.

## What the scan does not do

It finds the words of `LIST`, mail addresses, home paths, and the user and host name of the computer that scans. It reads bytes and UTF-8 text. It does not read UTF-16 text, pictures, or text packed in a format other than
tar, zip, gzip, xz and bzip2. A mail address, home path, user or host name that the SU2 source itself holds is not a finding;
a word of `LIST` always is, unless an `allow:` line covers it.

**Residual risk** (Security): whoever holds the maintainer's account can change pin and release together.

---
id: proof-fr359-old-build
title: "FR-359 old-build receipt: a Studio project written by the build before council runs were stored, and that build against the new files"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: implementation
tags: [studio, council, native-format, rollback, old-build]
links:
  - { to: adr-0011-analysis-run-storage, rel: implements }
  - { to: proof-swp-old-build, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-04-02"
summary: >-
  A project with a wing and a Studio conversation, written by the Core of ce333b9fd, comes back byte for byte from the build that
  stores council runs. The old build refuses the two new forms and leaves the files as they are.
---

# FR-359 old-build receipt

`studio-with-wing.cfdw.json` was written by the Core of commit `ce333b9fd`, the parent of the first FR-359 commit. No build of this
branch touched it. `Fr359_Core_FilesOfOldBuilds_AreWrittenAgainByteForByte` opens it and three older fixtures, and compares the saved
image with the bytes of the file.

## The rule for a new member, and how it is followed

ADR-0011 and its later members (`discrepancies`, `experiments`): a new member is optional, is written only when there is something in it,
and makes an older build refuse the file before it can write.

| New file | Form | The build of `ce333b9fd` answers | Its words |
|---|---|---|---|
| A project with a wing and a council run | `cfdw-project-2`, with `studio.councilRuns` | `DOC-UNSUPPORTED-FIELD` | COPY-130: parts that this version does not understand |
| A project without a wing | `cfdw-project-3`, with `studio` alone | `DOC-VERSION` | COPY-103: saved by a newer version |

Under the name `cfdw-project-2` the old build answers `DOC-REFERENCE` to a project without a wing, and says that the file is damaged or no
project. That is why this one form has a name of its own. When the first wing is there, the file is a `cfdw-project-2` again.

## How to repeat it

Take `src/CfdWorkbench.Core` and `src/CfdWorkbench.Analysis/IttcWater.csv` of `ce333b9fd` with `git archive`, link `old-build-tool.cs.txt`
(beside this note) with that Core as a console program, and run `write <file>` or `read <file>...`.

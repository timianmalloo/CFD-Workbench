---
id: proof-certificate-recount
title: "Certificate recount proof: the old and new bound, the next limit, and the older build on the new files"
type: proof-pack
status: draft
owner: "@track-ge-r1-build"
phase: implementation
tags: [certificate, blend, operation-bound, budget, compatibility]
links:
  - { to: design-certificate-operation-recount, rel: implements }
review-by: "2027-01-31"
summary: >-
  The bound that a certificate states before and after the recount, measured on lofts of 6 to 24 different sections and on the stored
  files; the cost of the proof, which is the next limit; and what the build before the recount does with the files that only the new
  build can write.
---

# Certificate recount: proof

A blend certificate states an upper bound on the rational operations of one query. The bound was a sum over every section, so a foil
with seven different sections went past the limit of 1,000,000 and was refused. One query reads the sections of two neighbouring
stations only. The bound now counts that. The limit, the bit bound, FoilDSL, the shapes and the hashes did not change.

## Reproduce

`bash docs/proof/certificate-recount/reproduce.sh <folder for the output>` builds `223d8797` (the build before the recount) in a
throwaway worktree, runs `measure.cs` on both builds in the order before, after, before, after, and lets both builds read the same new
files. It took 8 min 30 s. The numbers below are from one run on 2026-12-30 UTC on the ARM64 laptop, Release. Other processes were
alive on the laptop, and a join began near the end. **The times are not evidence; the counts are.** Bounds, proof work and results do
not depend on load.

## The loft of different sections

Every section differs from every other. "Before" is the first run of `223d8797`.

| Points a side | Sections | Before | Bound before | After | Bound after | Proof work after | Share of the work limit |
|---|---|---|---|---|---|---|---|
| 10 | 6 | Certified | 996,434 | Certified | 488,210 | 35,724,527 | 3.6 % |
| 10 | 8 | `GEOMETRY-QUERY-OPERATIONS` | none | Certified | 488,210 | 46,889,309 | 4.7 % |
| 10 | 12 | `GEOMETRY-QUERY-OPERATIONS` | none | Certified | 488,210 | 69,368,631 | 6.9 % |
| 10 | 24 | `GEOMETRY-QUERY-OPERATIONS` | none | Certified | 488,210 | 136,486,145 | 13.6 % |
| 32 | 6 | `GEOMETRY-QUERY-OPERATIONS` | none | Certified | 670,578 | 114,709,855 | 11.5 % |
| 32 | 8 | `GEOMETRY-QUERY-OPERATIONS` | none | Certified | 670,578 | 152,520,983 | 15.3 % |
| 32 | 12 | `GEOMETRY-QUERY-OPERATIONS` | none | Certified | 670,578 | 227,563,307 | 22.8 % |
| 32 | 24 | `GEOMETRY-QUERY-OPERATIONS` | none | Certified | 670,578 | 452,991,906 | 45.3 % |

Two foils of `BlendTests.cs` state their proof work as a `MEASURE` line:

| Foil | Result | Proof work | Share of the work limit |
|---|---|---|---|
| 62 shared spans, `Blend_RealOperations_TwelveSections_WithinBound` | Certified, bound 982,420 | 283,589,340 | 28.4 % |
| 67 shared spans, `Blend_SixtySevenSharedSpans_RefusedByOperations` | `GEOMETRY-QUERY-OPERATIONS` | 318,106,405 | 31.8 % |

Times in milliseconds, median (smallest to largest), first run of each build. They are no evidence, because other processes were alive;
they only show the order of size:

| Points a side | Sections | Assessment before | Assessment after | One `PointAt` before | One `PointAt` after |
|---|---|---|---|---|---|
| 10 | 6 | 97.9 (70.1 to 102.3) | 72.2 (70.7 to 104.4) | 90.1 (80.9 to 113.6) | 80.4 (78.7 to 91.3) |
| 10 | 24 | 267.2 (260.7 to 272.4) | 268.4 (262.8 to 275.2) | no certificate | 80.8 (80.4 to 82.3) |
| 32 | 6 | 199.1 (186.8 to 202.6) | 199.3 (190.4 to 204.9) | no certificate | 57.9 (56.9 to 59.0) |
| 32 | 24 | 763.0 (749.6 to 767.8) | 788.6 (784.0 to 804.4) | no certificate | 58.0 (57.1 to 58.9) |

In the second runs one `PointAt` at 6 sections and 10 points took 80.7 (79.5 to 81.7) before and 81.2 (80.5 to 82.5) after. No cost
of the three counters showed above the spread of the repeats; a run on a quiet machine would have to confirm it.

## The next limit

The limit that a loft meets now is the work of the proof (1,000,000,000 units, `GEOMETRY-BUDGET`), found by halving:

| Points a side | The most sections that certify | Proof work there | One more |
|---|---|---|---|
| 10 | 178 | 998,008,136 | `GEOMETRY-BUDGET` |
| 32 | 53 | 998,150,344 | `GEOMETRY-BUDGET` |

## The stored files

`stored-files.json` holds what the build before the recount read from 181 stored sources: 153 `.foil` files, 23 projects (one `.cfdw`,
22 `.json`) and the 5 sources inside `docs/proof/m12b2-golden/certificate-bits.json`. The test tree of commit `7d9090dc` recorded it,
on the product code of `223d8797`, with the environment variable `CFD_RECORD_STORED_FILES`; that mode is not in the tree now. The
check `Certificate_StoredFiles_SameBytesAndSurfaceHash` finds the same bytes and surface hashes.
`Certificate_RecordedFixtures_OnlyOperationsMove` finds that, of the 116 rows with a certificate, 25 have a new
`RationalOperationsUpper` and no other old member moves; it prints each move as a `RECOUNT` line. All 25 go down:

| Files | Old | New |
|---|---|---|
| `S2-Example-8-points-three-sections`, 0, 1, 2 anchors | 615,070; 615,148; 615,226 | 488,046; 488,108; 488,170 |
| `S2-New-foil-10-points-three-sections`, 0, 1, 2 anchors | 615,250; 620,256; 627,726 | 488,194; 493,184; 500,638 |
| `S2-chain`, s5 to s10 | 615,226; 620,232; 627,702; 635,172; 642,642; 650,112 | 488,170; 493,160; 500,614; 508,068; 515,522; 522,976 |
| `S2-chain`, s11 to s16 | 661,828; 669,684; 677,540; 685,396; 693,252; 701,108 | 534,676; 542,516; 550,356; 558,196; 566,036; 573,876 |
| `S2-four`, s1, s3, s5, s6 | 741,906; 742,094; 742,282; 747,304 | 487,922; 488,046; 488,170; 493,160 |
| `C-4st-s27-c120` | 925,354 | 670,538 |
| `tests/fixtures/stations`, `f-four`, `f-peak3` | 742,306; 615,250 | 488,194; 488,194 |

A search of the 181 sources finds the member in no `.foil` and no project. Only the golden file above holds it, as the expected values
of a test, and those did not move.

## The build before the recount on the new files

`measure.cs make` writes four files with seven different sections; `223d8797` then reads them. Every file kept its SHA-256.

| File | Session of `223d8797` | `inspect` of `223d8797` |
|---|---|---|
| `current-seven.cfdw`: the current revision has seven | refuses to open, `DSL-NOT-ASSESSED` | exit 4, `DSL-NOT-ASSESSED` |
| `history-seven.cfdw`: a later revision has seven, undone | opens and saves the same bytes; redo is refused, `DSL-NOT-ASSESSED`, and the revision stays | exit 0, certified |
| `recovery-seven.cfdw`: the recovery draft has seven | opens, **keeps the draft**, saves the same bytes; the draft resumes | exit 0, certified |
| `seven.foil` | not assessed, `GEOMETRY-QUERY-OPERATIONS` | exit 4, `GEOMETRY-QUERY-OPERATIONS` |

The new build opens all four, and redo moves the revision of `history-seven.cfdw`.

## Not verified

x64, the Desktop harness, and how the window of the older build shows these refusals.

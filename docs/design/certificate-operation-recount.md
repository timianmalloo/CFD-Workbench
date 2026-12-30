---
id: design-certificate-operation-recount
title: "Design: the certificate counts what one query reads - the shared curves, the worst pair of sections, and the stations"
type: design
status: proposed
owner: "@timianmalloo"
phase: design - documents only (GE r1, step 1); the build is GE r1, step 2
tags: [geometry, certificate, foildsl, blend, operations, bound, sections, stations, proof-budget]
links:
  - { to: rulings, rel: depends-on }
  - { to: adr-foildsl-authority, rel: depends-on }
  - { to: adr-0010-one-placement-rule, rel: depends-on }
  - { to: proof-foildsl-expressiveness, rel: depends-on }
  - { to: design-compatible-fit, rel: relates-to }
  - { to: design-cross-profile-abscissa, rel: relates-to }
review-by: 2027-06-27
summary: >-
  The product refuses a foil with seven or more different sections, because its bound adds up every section while one query reads two.
  This design counts the shared curves, the worst pair and the work that grows with the stations. It names one check for each of the six
  conditions of Ruling 406, the limit that binds next, and what an older build does with a new file.
---

# Design: the certificate counts what one query reads

- **Status:** Proposed. The computational geometry lens and the Data and Persistence lens read it before any build. Each holds a veto. The author clears neither.
- **Authority:** Ruling 406, part D1, with Rulings 398 and 400.
- **Tier:** T2. A bound that is too low certifies a foil that the proof does not cover.
- **Code read at:** `223d8797`. A statement with a file and line was read there. Nothing was built or run. *Calculated* means arithmetic from the formula in the code. *Inferred* marks the rest.
- **Short name:** `G` is `src/CfdWorkbench.Core/Geometry.cs`.

**Why it exists.** One query reads the five shared curves and at most two sections (`G:186-206`, `Placement.cs:70-81`). The bound adds up all sections (`G:737-782`). So at 10 points a side the seventh section passes 1,000,000 and the foil is refused with `GEOMETRY-QUERY-OPERATIONS`, whatever its shape.

**Not in scope:** the limit of 1,000,000; a cap on the count of sections; FoilDSL, any source, shape or hash; the closing tip, more than 16 channel points, a twist axis and rational weights.

## 0. The answers, in short

| # | Question | Answer | Section |
|---|---|---|---|
| 1 | The bound | Fixed part + stations above 512 + five shared curves + the dearest read, with its blend | 1 |
| 2 | The stations | The fixed 10,000 covers 512 stations. Each station above that adds 5 | 2 |
| 3 | The bit bound | Unchanged: the widest coefficient over all sections | 3 |
| 4 | The witness | One new member, `Sections`, with one or two names. No project file stores the record | 4 |
| 5 | The real count | Three counters of the thread, in the operators, in `Bernstein.EncloseAt` and in `Bernstein.Maximum` | 5 |
| 6 | The three texts | No edit reaches them any more, but for one corner of 5 units. The refusal itself still has a source that reaches it (Inferred) | 6 |
| 7 | The next limit | `GEOMETRY-BUDGET`, at about 53 sections of 32 points a side (Inferred). The build measures it | 7 |
| 8 | An older build | It refuses the project with `DSL-NOT-ASSESSED` and changes nothing (Inferred) | 8 |
| 9 | The old tests | Four change. The recorded golden values do not | 9 |

## 1. The bound

```text
operations = 10,000
           + 5 x max(0, stations - 512)
           + the sum over leading, trailing, dihedral, twist, thickness of  curve(s, p)
           + the largest, over every read R, of  read(R)

curve(s, p) = 8 s + 128 x (8 p (p + 1) + 32 (p + 1) + 64)                 as today, G:781
read(one section)  = curve(upper) + curve(lower) + 64 x max(0, s - 64)
read(two sections) = the four sides + 64 N + 2 x MaximumComparisons(N, s, 5)  as today, G:784
                   + 64 x max(0, s - 64)
N = max(256, 48 x the largest span count of a blending pair)               as today, G:425
```

`s` is the count of spans of a curve and `p` its degree. In `read(R)` it is the count of spans of one side of a section of R.

**Which reads exist.** One for each two neighbouring stations, in the order of the stations:

- The two sections differ (`SameGeometry` is false): a read of **two** sections.
- They are the same shape: a read of **one**, the left one. `Select` returns only that one (`Placement.cs:78`).

This list is complete. A foil has at least two stations, the first at 0 and the last at 1 (`FoilSource.cs:1759`, `1991`), so every query lies between two neighbours. A query at a station reads one section, which is part of a pair in the list. A definition that no station uses cannot occur: the parser already refuses it with `DSL-REFERENCE` (`FoilSource.cs:1991`).

**The dearest read** is the largest. On a tie the first from the root wins, so that the witness is the same on every machine.

**`N` stays one number for the certificate.** A query between any two sections may use the node budget of the certificate (`G:245-246`), so each pair is charged with it.

### 1.1 All blending pairs of one foil cost the same

The parser allows sections with different point counts. But when any station section has a spacing of its own, the assessment works on derived copies that all share one spacing (`G:374`, `Compatible.cs:254-305`). When none has, they share it already (`Compatible.cs:28-36`). So in a foil from a source every blending pair has the same count of spans, and the only two prices are *one section* and *two sections with the blend*. The checks follow from this (section 10, check 1).

The code still takes the largest over the reads. It does not rest on the equality, so a later change of the copies cannot make the bound too low.

### 1.2 What the numbers become

Calculated, with 8 points in each channel, as in the study. The formula gives the recorded value exactly in the five golden fixtures, in the pinned 925,354 and in the four rows of the study that were compared.

| Points a side | Sections | Before | After |
|---|---|---|---|
| 10 | 6 | 996,434 | 488,210 |
| 10 | 8 | 1,250,546, refused | 488,210 |
| 10 | 12 | 1,758,770, refused | 488,210 |
| 10 | 24 | 3,283,442, refused | 488,210 |
| 32 | 6 | 1,180,210, refused | 670,578 |
| 32 | 8 | 1,435,026, refused | 670,578 |
| 32 | 12 | 1,944,658, refused | 670,578 |
| 32 | 24 | 3,473,554, refused | 670,578 |

The dearest foil whose sections share 27 spans (32 points a side):

| Channels | Tip corners | Stations | Bound |
|---|---|---|---|
| 16 points | sharp | up to 512 | 670,898 |
| 16 points | rounded | up to 512 | 724,162 |
| 16 points | rounded | 4,096 | 742,082 |

A rounded corner makes its edge a curve of degree 5 with one more span (`TipCornerMath.cs:300-317`). That is why it costs more than its one span.

## 2. Work that grows with the stations

One query does this for the stations (`G:188-201`, `Placement.cs:83-89`), counted in the unit of section 5:

| Work | Units for one station |
|---|---|
| `Eta.Nearest()`, once for each station | 1 |
| `Bracket`: one conversion and one comparison for each step, at most | 2 |
| `Bracket` a second time, when the query blends (`G:200`) | 2 |
| **Sum** | **5** |

The flat 10,000 covers, by hand count from the code:

| Part | Units |
|---|---|
| Placement, angle, 16 Taylor steps, blend weight, scales and conversions | 479 |
| For each shared span: `SameGeometry` 28 and the two scaled sums 36 | 64 |
| 512 stations | 2,560 |

**In a foil with a blend**, the largest count of shared spans that the limit lets through is 64 (section 6.2). Then the sum is 479 + 4,096 + 2,560 = 7,135, under 10,000. **Without a blend** the limit does not hold the spans at 64. `Select` still compares two definitions of the same shape, at 28 for each span, and the flat part covers 248 spans: (10,000 - 479 - 2,560) / 28. So `read(R)` adds 64 for each span above 64, in both cases. The added term is zero for every foil that certifies today (at most 52 spans, Inferred: 27 and five anchors from each of five other sections). No number of this document changes by it.

At 4,096 stations the station work is 20,480, so the flat part does **not** cover it. That is why a term of its own is needed.

**Why a threshold and not `5 x stations` for all.** Today's fixed part already pays for a normal foil. With the threshold, each recorded bound of a foil with one or two sections stays the same number. So a recorded value that moves has one cause only, which is condition 3.

The margin of 512 is a design choice: the flat part would cover about 1,080 stations at 64 spans.

## 3. The bit bound

**Unchanged.** `Prove` takes the widest coefficient over all sections (`G:787-794`, `806-808`, `817`). A pair is never wider than the whole, so the bound is safe. It is larger than needed. The ruling asks only for the operations.

It does not add up over sections, so more sections do not raise it unless one of them is wider.

`BlendPlacementWidth` (`G:629-679`) and the depth test (`G:426-442`) also take the worst over all sections. They stay.

## 4. The witness

`QueryFeasibilityWitness` (`G:14-15`) gains one last member:

```csharp
IReadOnlyList<string> Sections   // the dearest read: two names, or one when no stretch blends
```

The names are the profile names of the source, in the order from root to tip. The parser holds them unique (`FoilSource.cs:1980`).

`Algorithm` stays `common-denominator-dyadic-128/taylor-grid-64/v1`, and `AlgorithmVersion` (`G:38`) stays too. Condition 3 lets no other member move.

**Who reads the record** (search of `src`, `tests`, `tools`, `docs/proof`):

| Reader | What it does |
|---|---|
| `GeometryTests.cs:26-30`, `183` | Prints it, and tests the limit |
| `PlacementTests.cs:532`, `623-631` | Compares named members with `certificate-bits.json`. A new member does not break it |
| `BlendTests.cs:125`, `130` | Pins the operations |
| `docs/proof/foildsl-expressiveness/fixtures.cs:79`, `129` | Compares with its own formula, and prints |
| `docs/proof/m12c-certificate-spike/probe/Program.cs` | An old probe, not part of the solution's build (Inferred) |

**No project file stores it.** `Envelope` and its rows (`AuthoringSession.cs:16-31`) hold sources, designs, revisions, cursors and records of analysis. The names `QueryFeasibility` and `RationalOperationsUpper` occur in `src` only in `Geometry.cs`. No command line output holds them (`Program.cs:186`, `208`).

### 4.1 The change in the code

```csharp
internal readonly record struct SectionRead(CertifiedProfile Left, string LeftName, CertifiedProfile? Right, string? RightName);
```

- `AssessWithin` fills the list in the loop that it already runs over the stations. It calls `SameGeometry` no more often than today.
- `Prove` takes the list and the count of stations. The loop over the spans stays for the bits. It adds to the operations only for a key without the prefix `profile:`. After the loop it takes the dearest read.
- The limit, its text and its code (`G:785`) do not change.
- The new arithmetic uses `long` only. It makes no `Rational`, so `ProofWork` of a foil that certifies today does not move. Check 3 tests that.

## 5. The count of the real operations

**The unit is that of the bound, and it must be stated, because one reading would break it.** One unit is one `+`, `-`, `x` or `/` of two rationals, one comparison, or one conversion from or to binary64, the grid step included. A small whole number that becomes a rational (`/ 2`, `> 0`) is **not** counted.

The blend term shows why. It allows 32 operations for each node (`G:783-784`). A node splits six coefficients: 15 sums and 15 halvings, and two operations for the tolerance (`G:1240-1243`). That is 32 exactly. A counter in the constructor of `Rational` would also count each `2`, reach 47 or more, and report a false excess.

**Where it sits:**

| Counter | Place | Precedent |
|---|---|---|
| `Rational.Operations` | In the four operators, `CompareTo`, `From`, `Nearest`, `DyadicDown`, `DyadicUp` | `Rational.Work` (`G:909-916`) |
| `Bernstein.Enclosures` | One step at the start of `EncloseAt` | `LastMaximumComparisons` (`G:1250`) |
| `Bernstein.Maxima` | One step at the start of `Maximum` | The same |

All three are `[ThreadStatic] internal static long`. A test reads them before and after a query and subtracts, as `ProofBudget` does. So they count the thread of the query only, and nothing resets them.

**Cost on the product path.** One addition to a field of the thread, beside a product of two large integers. The constructor already makes two such writes. That it cannot be measured is *Inferred*. The table of condition 5 measures it: the time of one query before and after, at 6 sections. If the median rises by more than the spread of the repeats, the build stops and reports.

**The total alone is a weak check.** A real query stops at a depth of about 45 of the allowed 128. By hand it needs about 40,000 units (Inferred), and even a bound for **one** section is 321,000. So the planted fault of the contract, *a bound for one section only*, would stay green on the total. Check 2 therefore has three parts, and the second one catches it.

## 6. What people read after the change

### 6.1 No edit reaches the three texts

| Text | Place | Why no edit reaches it |
|---|---|---|
| COPY-194b | `SectionEdits.cs:91-103`, `133-135` | The span ceiling of 27 is tested first (`SectionEdits.cs:75-90`). At 27 shared spans the dearest bound is 742,082 |
| COPY-560 | `AuthoringSession.cs:5370-5376` | The new station takes the spacing of its neighbour or the shared one (`5330-5344`), so it adds no span. The base is certified, so the bound can rise by the 5 of one station only |
| *Match refused* | `AuthoringSession.cs:5466-5472` | The matched section takes the spacing of its neighbours or the shared one (`5420-5445`), and no station is added |

This was read and calculated, not run. One corner is left: with more than 512 stations and a base within 5 units of the limit, Promote can still show COPY-560.

**The fallback in force:** the refusal stays as a guard, fail closed, and no text is edited. This question is with the Owner (section 12, D-1).

### 6.2 A source can still reach the refusal

The contract supposes that perhaps no source passes the limit. **One does, by reading.** The shared spacing of a foil with mixed spacings is not held at 32 points. Each anchor of each other section adds a span to it (`Compatible.cs:203-241`), and nothing in `AssessWithin` limits the sum.

| Channels | Stations | The most shared spans that certify | Its bound |
|---|---|---|---|
| 16 points, sharp | 2 to 512 | 64 | 999,964 |
| 16 points, rounded corners | 2 to 512 | 57 | 992,944 |
| 16 points, rounded corners | 4,096 | 55 | 993,640 |

**The fixture.** Nine or more sections, all with the abscissa equal to the curve parameter (each control abscissa is the mean of its five knots). One has 32 points and 27 spans. Eight others have 31 points and five anchors each, all at different places: 27 + 40 = 67 spans. The exact refinement (`Compatible.cs:388-439`) takes them without a fit. That the parser and the refinement accept it is *Inferred*; the build shows it. If it does not certify the shared spacing, the build reports the code that it gets, and the guard is tested by a direct call of `Prove`.

Such a file has more than six sections, so today's product refuses it too, with the same code. Nothing that opens today stops opening.

**What a person sees for that file.** The command line gives the code and *All-query operation bound exceeds one million.*, exit 4 (`Program.cs:126-130`). The window keeps the original read-only (`WorkbenchController.cs:4785-4795`).

## 7. The limit that binds next

| Candidate | Judgement |
|---|---|
| **`GEOMETRY-BUDGET`** | **Expected first.** The study measured 205.4 M units for 11 sections at 32 points and 134.1 M for 24 at 10 points. In proportion, 1,000 M is reached at about 53 and about 179 sections (Inferred) |
| The display samples | **No longer a candidate.** `AuthoringSession.Sample` charges no budget today (`AuthoringSession.cs:1387-1393`). The comment at `G:859-862` and half of the readiness check measure a path that spends nothing |
| `GEOMETRY-QUERY-RESOURCE` | Does not grow with the count of sections (section 3) |
| `GEOMETRY-QUERY-OPERATIONS` | Only by shared spans (section 6.2) or by stations |
| `DSL-LIMIT` | 1 MiB of source, 4,096 sections (`FoilSource.cs:185`, `1946`) |

**The measurement.** The build adds sections to the loft of the study, at 10 and at 32 points a side, and finds by halving the largest count that certifies and the code of the next one. It reports both. No cap by count is set.

**The quarter rule meets the table.** `Readiness_ProofWork_WorstFixtureWithinQuarterOfLimit` is red above 250 M (`ProofBudgetTests.cs:72-98`). At 32 points a side about 13 sections reach that, and 24 need about 448 M (Inferred). The check reads the fixtures of the Core tests only. The cases of the table therefore stay in the proof folder, and the receipt gives the share of the limit for the largest one. This is with the Owner (D-2).

## 8. An older build

*The older build* is `223d8797`, the base of this round. The new build writes no new member and no new value. It accepts a revision that the base would not.

| File from the new build | What the base does | Label |
|---|---|---|
| Project whose current revision has seven different sections | `NativeProject.Read` accepts it: it parses each source and checks the hashes, and it assesses none (`AuthoringSession.cs:5151-5168`). Then `RequireAdmission` refuses: only `GEOMETRY-BUDGET` is tolerated (`767-778`, `3126`). Code **`DSL-NOT-ASSESSED`**, command line exit 4 | Read; the exit is as in `docs/proof/m12c-old-build`, case e1 |
| Project with six sections now and seven in its history | It opens. Undo or redo to the seven is refused with `DSL-NOT-ASSESSED` before anything changes (`3032` stands before `3036`) | Read |
| Project with a recovery draft of seven | Not read. The probe opens it, **saves it with the base**, and looks for the draft in the saved file. If the base drops the draft, the build **stops** and reports | Not known |
| A `.foil` with seven | Command line: `GEOMETRY-QUERY-OPERATIONS`, exit 4. Window: refused, original read-only | Read |

No file is changed, and nothing reads as something else. The text does not say that a newer build wrote the file. The format token does not move, so this is no third case of the row of Ruling 405, part D2, which is about stored values. The Data and Persistence lens confirms that reading. **The effect is the same, and its name is widened admission:** the new build admits a revision that the base refuses, with no new stored value. The design slice of that row should name it.

**The build runs all four** against a throwaway worktree at `223d8797`, in the shape of `docs/proof/xpa-old-build/reproduce.sh`, with the SHA-256 of each file before and after.

**Way back.** Revert the commit. A project with seven sections then behaves as in the table. No data is lost, and there is no migration.

## 9. The old tests

| Test | Pins today | After |
|---|---|---|
| `BlendTests.cs:121-134`, `Blend_FourDifferingStations_Certify_SevenRefusedByOperations` | 925,354; seven refused | 670,538 (calculated). Seven certifies. The refusal moves to the fixture of section 6.2 |
| `StationTests.cs:303-319`, `Station_SeventhDifferingSection_RefusedBudget` | The seventh gives `STATION-BUDGET`; the document is unchanged | The seventh is added and certifies. *Refused, document unchanged* is proven with a session whose work limit lets the base through and not the candidate (`WithProofWorkLimit`, `AuthoringSession.cs:724`): `STATION-NOT-ASSESSED`. `STATION-BUDGET` keeps its proof with a replaced assessment, for Promote as `590-597` does for Match |
| `CompatibleTests.cs:442-480`, `SectionStep_PastBlendCapacity_RefusedEarly` | A step to a seventh section is refused; the draft is unchanged | The step lands. *Refused early, draft unchanged* is proven by the span ceiling: a step that adds an anchor beside a section of 27 spans, refused with COPY-C4. No test holds that text today |
| `SectionReplaceTests.cs:374-412`, `Replace_FourDifferingSections_Certified_SevenRefusedCopy194b` | `CAT-SPACING` and the full text of COPY-194b | The replacement lands and certifies. The text has no route left (D-1) |
| `PlacementTests.cs:532` with `certificate-bits.json` | Five recorded bounds | **No value moves** (calculated: 321,504 twice, 487,922 twice, 321,488). The file is not edited |

**Others, found by search:** `StationTests.cs:724` uses the foil of seven to compare two display paths, and pins no count. `GeometryTests.cs:29` and `183` test only the limit. `PlacementTests.cs:120` tests which constants the class names, so the build keeps them.

A test whose name says *SevenRefused* or *Seventh…RefusedBudget* gets a true name in the same commit.

## 10. The checks of the build

All are in `tests/CfdWorkbench.Core.Tests`, inside existing suites. `LoftSections(n, points)` is a new helper that makes the smooth loft of the study.

| # | Condition | Check, file | It asserts | Planted fault that turns it red |
|---|---|---|---|---|
| **6, first** | The need | `Blend_SevenDifferentSections_Certify`, `BlendTests.cs` | Seven different sections at 10 points: *Certified* | None needed: on `main` it is refused with `GEOMETRY-QUERY-OPERATIONS`. The receipt quotes that |
| **1** | The bound holds, and the witness names the pair | `Blend_WorstRead_BoundAndSectionNames`, `BlendTests.cs` | Foils with one blending stretch among stretches of one section. The blend is at the root, in the middle, at the tip, each with the two names in both orders. The bound is that of two sections, and `Sections` holds the two names. One foil with no blend gives one name. One direct call with reads of different span counts, which no source gives, takes the dearest | The first read; the last read; the sections sorted by name |
| **2** | The real operations | `Blend_RealOperations_TwelveSections_WithinBound`, `BlendTests.cs` | Section 10.1 | Section 10.1 |
| **3** | One cause only | `Certificate_RecordedFixtures_OnlyOperationsMove`, `PlacementTests.cs` | Against values recorded by the base for each foil of check 4 that certifies there: every member of the certificate and the witness, and `ProofWork`, are equal. `Sections` is exempt: it is new, so the base has no value for it, and check 1 tests it. Only `RationalOperationsUpper` may differ, and only when the foil has more than two section definitions, two of the same shape, or more than 512 stations. The table of old and new values goes into the receipt | One more bit in `Track`; the loop over the bits limited to the pair |
| **4** | Stored files open unchanged | `Certificate_StoredFiles_SameBytesAndSurfaceHash`, `PlacementTests.cs` | Section 10.2 | One byte of a copy changed; one row removed from the list |
| **5** | The cost is known | `docs/proof/certificate-recount/measure.cs` and `README.md` | 6, 8, 12 and 24 sections, at 10 and 32 points a side, before and after: bound, assessment time, proof work, time of one query. **The timed query is `Geometry.PointAt`**, the one that the bound and the counters are about. The study timed another one, the binary64 `Placement.PlacedSections`; it is timed too, in a column with that name, so that the study's times can be compared. Then section 7: the count, and the code of the limit that binds next | A cell that is empty without *Not recorded*: the script ends with an error |

If check 3 finds another member that differs, the build **stops**. It returns to the Owner.

### 10.1 Check 2 in three parts

Foils: 12 different sections at 10 points; 12 at 32 points with rounded corners and 16 channel points; the many-span foil of section 6.2, reduced until it certifies. Queries by `PointAt`: at each station, between each two, one binary64 step beside each station; x = 0, x = 1, and three places between; both surfaces, both sides.

| Part | It asserts | Red when |
|---|---|---|
| a. Total | `Operations` of each query is at or under the bound. The largest ratio is printed | The bound is divided by 100 |
| b. Reads | `Enclosures` of each query is at most 5 + 2 x the count of `Sections`, and one query reaches it. `Maxima` is exactly 2 for each query that blends, and 0 for each other | The bound and the witness take **one** section; a query reads a third one; a third call of `Maximum` |
| c. Terms | Each term holds at its own worst: `EncloseAt` with an accuracy of 0 runs the full 128 steps and stays under `curve(s, p)`, for degrees 3 and 5; a `Maximum` that uses its whole budget stays under 32 N plus its comparisons; near the tip, a foil of 4,096 stations costs at most 5 more for each station than the same foil with 2; **a foil without a blend above 64 spans**, two definitions of the same shape at 65 and at 300 spans, costs at most 64 more for each added span beyond what `curve(s, p)` allows, and the flat part with the added term covers 479 + 28 s + 2,560 at both. If no source gives that foil, a certificate built by hand does | A depth of 16 in the bound; 31 for each node; 4 for each station; a third walk over the stations; the added span term set to 0 |

Part c is the proof that the bound holds for **every** query, together with the reads of section 1. Parts a and b sample.

### 10.2 Check 4: the list

The list comes from `git ls-files` at `223d8797`, by ending and by content. It is counted:

| Kind | Count |
|---|---|
| `.foil` files, the invalid ones included | 153 |
| Projects, `.cfdw` and `.cfdw.json` | 23 |
| Sources inside `certificate-bits.json` | 5 |

The base build writes one row for each into `docs/proof/certificate-recount/stored-files.json`: path, SHA-256, parse code, surface hash, status and code, and for a project the result of `Reopen` and the SHA-256 of `SaveImage`. The surface hash comes from the parse and not from the assessment (`FoilSource.cs:35`). So the cell holds that hash also when the base did not assess the file or refused it. When the source does not parse, the cell holds *not parsed* and the parse code says why. The cell is never empty. The test repeats each with the new build. All must be equal, with one exception: `NotAssessed` with `GEOMETRY-QUERY-OPERATIONS` may become `Certified`, and the receipt names each such file. The test fails when the list holds fewer rows than the three counts, or when a listed file is missing.

Sources that a script or a test makes in memory are not stored files. They are covered by the suites.

## 11. Risks, and what the build leaves

| Risk | What holds it |
|---|---|
| The bound is too low for some query | Section 1 (the list of reads is complete), check 2c |
| A later change reads a third section | Check 2b |
| A foil with many sections is slow to edit: each edit assesses again. 11 sections at 32 points took 382 ms in the study, on a busy machine | Measured in the table. No promise is made |
| The hand count of 479 is wrong | Check 2a prints the real total, and 2c tests the term of the stations. There is room for 2,865 more |

**Order of the build:** check 6 red; the base values for checks 3 and 4 written by the base build; the counters, with 2c red by its planted faults; the bound and the witness; the four old tests in the same commit; the table; the older build.

**Telemetry.** `geometry.validate` already records the code and the time of each assessment (`AuthoringSession.cs:436`). A refusal by operations stays visible there. Nothing is added.

**Texts that become untrue with the build, outside its files.** They are findings, and no part of the build: `DESIGN.md:877` (COPY-560); `docs/design/add-station.md:251`, `301`, `500`; `docs/design/m12d-catalog.md:624`; `docs/design/cross-profile-abscissa.md:365`; `docs/proof/blend-certificate-heap/verdict.md:207`, a dated proof that stays as it is. The study's tool will print *NOT the product's number* for three or more sections; its result belongs to its own base.

## 12. For the Owner

| # | Question | Recommendation | Fallback in force |
|---|---|---|---|
| **D-1** | No edit reaches the three texts, but for the corner in 6.1. COPY-194b also loses its only test: `SectionEdits` calls the assessment directly, and that file is not in the files of the build | Remove the branch and the text of COPY-194b in a later round of the owner of `SectionEdits.cs`, after ST r2b and ST r2d. Keep `STATION-BUDGET`, which a replaced assessment can test | The guard stays, no text is edited, and the receipt says that COPY-194b has no test |
| **D-2** | At 32 points a side about 13 sections pass a quarter of the work limit (7) | Leave the limit and the readiness check. The quarter is a margin for committed fixtures, not a promise for each foil | The cases of the table stay out of the fixtures of the Core tests. The receipt gives the share |

**DECISION NEEDED**, open points of the computational geometry lens. The author decides neither.

- **D-3. DECISION NEEDED:** `Algorithm` stays v1 while the meaning of one member, `RationalOperationsUpper`, changes from all sections to the dearest read. Does the name stay, or does it step to v2, which moves a second member and the golden file? Fallback in force: it stays v1, as condition 3 asks (section 4).
- **D-4. DECISION NEEDED:** under the fallback of D-2 the readiness check no longer sees the largest foils that the product accepts. Is that accepted, or does the check get a large case and a limit of its own? Fallback in force: that of D-2, with the share in the receipt.

## Status and next action

| | |
|---|---|
| **Completed** | The nine items of the contract, the bound, the witness, the counters, a named check for each of the six conditions |
| **Remaining** | The two reads: computational geometry (sections 1 to 3, 5, 7), Data and Persistence (condition 4, sections 4 and 8) |
| **Best next action** | The two reads; then the contract of the build from sections 4.1, 9 and 10 |

**Not verified:** nothing was built or run. The fixture of section 6.2, the older build, the times, the proof work beyond the study and the cost of the counters are Inferred until the build shows them.

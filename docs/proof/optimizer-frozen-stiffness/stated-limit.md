---
id: design-op-r2b-stated-stiffness-limit
title: "OP r2b design: a stated stiffness limit, the stored rule, and the count of refused designs"
type: design
summary: "A person may state a tip deflection limit in percent of the semispan. It replaces the comparison with the starting wing. One optional member of the optimization definition names the rule. A build of the base refuses a project with that member (DOC-SCHEMA) and leaves the file unchanged. The optimizer and the goal seeker give the same value, bit for bit, for one wing, one load and one laminate."
status: proposed
owner: "@pc-laptop-leader"
phase: design
tags: [optimizer, stiffness, fr-204, storage]
links:
  - { to: proof-optimizer-frozen-stiffness, rel: depends-on }
  - { to: rulings, rel: depends-on }
---

# OP r2b: a stated stiffness limit

This is commit 1 of the round (Rulings 410 D5 and 411 D3): the design, before any product code. The structures,
design-optimization and data lenses read it. Lines are of `925c6363`. The measured parts come from
`py -3.15 docs/proof/optimizer-frozen-stiffness/stated_limit.py`, run on 2026-12-30 on Windows ARM64.

## 1. The quantity

**The limit is the tip deflection at 1 g in percent of the semispan**:
`StiffnessSizingEngine.Evaluate(source, spec).OneG.TipDeflectionPercentSemispan`. The optimizer's screen
(`OptimizationEngine.cs:277-283`) and the goal seeker (`MultiFidelityGoalSeeker.cs:412-414`) both call that function
already, so no second one is written. What can differ is what they pass to it.

| Input | Optimizer | Goal seeker |
|---|---|---|
| Construction, fibre bias | solid section, 0 degrees | the same |
| Laminate | always `ud-sm-carbon-135` | the person's choice; `ud-sm-carbon-135` by default |
| Load | the largest load of the operating points | the load of the brief |
| Compared as | at most the start's, with a slack of 1e-9 for rounding | at most the limit, no slack |

**Measured, two wings made by the goal seeker** (percent of semispan):

| Wing | Goal seeker, 1050 N | Optimizer, 1050 N | Optimizer, its default 882.9 N |
|---|---|---|---|
| elliptical-gull-glide, `ud-sm-carbon-135` | 1.4811290080069264 | 1.4811290080069264 | 1.245417905875537 |
| reflex-surf-hybrid-glide, `ud-sm-carbon-135` | 1.4012928815052075 | 1.4012928815052075 | 1.1782871286485215 |
| elliptical-gull-glide, goal seeker set to `e-glass-40` | 4.9988104020265185 | 1.4811290080069264 | 1.245417905875537 |

With one load and one laminate the two values are equal bit for bit. **The load and the laminate change the value**, so
a limit of 2 % agreed in the goal seeker for E-glass is another limit in the optimizer.

**The limit means:** the largest load of the run's own operating points, a solid section of standard carbon
(`ud-sm-carbon-135`), no fibre bias. The words say so. The relative floor did not need this, because load and modulus
cancel in a comparison of two wings; the comment at `OptimizationEngine.cs:33-34` is corrected in the build. A choice of
laminate is not in this round.

A stated limit is compared with no slack, as the goal seeker does.

**Twist and dihedral do not move the value.** On `example.foil` each channel was moved to its upper bound: twist and
dihedral leave 0.4744374699712189 % bit-equal; leading gives 0.549 %, trailing 0.417 %, thickness 0.431 %.

## 2. The rules

| The person states | The rule | Stored as |
|---|---|---|
| nothing, and a screened channel is free | the relative floor, as OP r2a built it | `relative-floor` |
| nothing, and only twist or dihedral is free | none: no design can bend otherwise than the start | no member |
| a limit | it stands in place of the relative floor, for every design and whatever is free | `stated-limit` with its value |
| a limit that the starting wing passes over | the run ends before the search, with words; nothing is evaluated or stored | nothing |
| zero, a negative value or not a number | refused, `OPT-STIFFNESS-LIMIT-RANGE` | nothing |

No default, no hint and no filled-in value exists. An empty field stays empty.

**Where the starting wing is checked.** `BuildPreview` sizes the starting wing when a rule applies. It refuses with
`OPT-STIFFNESS-LIMIT-START` when the start is over the stated limit, and with the sizing code when it cannot be sized.
So nothing is queued. The engine keeps its own check for a definition that did not come through the preview: over the
limit, it returns no evaluation and the reason `starting-wing-over-stiffness-limit`; a start that cannot be sized is
refused as today. The preview is rebuilt on each edit of the setup, so the build measures the cost of that sizing.

A stated limit does **not** count as the structural row that free thickness requires (`OPT-THICKNESS-FROZEN`). That rule
stays as it is.

### DECISION NEEDED: a limit stiffer than the starting wing

The contract says that a limit may be stiffer than the start, that a start over the limit ends the run, and (check 3)
that a stiffer limit refuses a wing that the relative floor admits. In a run these cannot all hold. Write `s` for the
start's deflection and `L` for the limit. The run goes ahead only when `s <= L`. The relative floor admits a design only
when it bends at most `s`, and so at most `L`. **So in every run that goes ahead, a stated limit admits all that the
relative floor admits. It can only relax the screen.** A stiffer limit always ends the run.

| Option | Effect |
|---|---|
| **A (recommended; the fallback)** | Keep the early end. Check 3 becomes two parts: a stiffer limit ends the run (this is check 4); and `EvaluateVector`, called directly with such a limit, refuses a design between `L` and `s`, so the limit is proved to be read and not the floor. The words say that a person who wants a stiffer wing must start from one. |
| B | Search from a start that fails only the stated limit, with its drag as the reference. This serves a person who wants a stiffer wing. It overturns the third rule and check 4, and the rule of FR-088 that a failing start is compared with nothing. |

A is reversible: B can be added later with no change of the stored form.

## 3. The stored member

One optional member at the end of `OptimizationDefinition`, written by `BuildPreview`:

```
"stiffnessRule": { "rule": "relative-floor" }
"stiffnessRule": { "rule": "stated-limit", "maxTipDeflectionPercentSemispan": 2.0,
                   "construction": "monolithic_spar", "laminateId": "ud-sm-carbon-135" }
```

- **Grain:** one per optimization definition, immutable once queued. A change of limit is a new version.
- **The engine obeys the member.** It does not decide the rule a second time. So the member names the rule that applied,
  and not only what was asked for.
- **The definition hash covers it**, as it covers the other inputs.
- **An absent member is not written** (`WhenWritingNull`), so the hash of every older record stays as it is. The build
  proves this with a project that the base wrote.
- **The value is stored with its laminate and construction**, because without them a later change of the constant would
  change what the stored number means. The load is not stored again: it is the largest load of the stored points.
- **The store check** (`CheckDefinition`): `rule` is one of the two names. `stated-limit` has a finite value above 0, a
  laminate and a construction; `relative-floor` has none of them. `relative-floor` needs a free screened channel.
- **An absent member reads "not recorded"** when a screened channel is free. It is never read as the relative floor and
  never filled in.
- **An older record that is queued and not yet run** has no member. This build runs it under the relative floor, so the
  screen fails closed, and the record still reads "not recorded". Its definition is immutable and is not rewritten.

### What a build of the base does with it (run, not inferred)

The base's command line ran `optimize run example`, and the form was put in the saved project by hand.

| Form | `inspect --optimizations` | `optimize preview` of the same project | File |
|---|---|---|---|
| as the base wrote it | exit 0, Intact | exit 0 | unchanged |
| **member of the definition (chosen)** | exit 2, `DOC-SCHEMA` | exit 2, `DOC-SCHEMA` | unchanged |
| member of the experiment | exit 2, `DOC-SCHEMA` | exit 2, `DOC-SCHEMA` | unchanged |
| constraint row of a new kind | exit 2, `DOC-SCHEMA` | exit 2, `DOC-SCHEMA` | unchanged |
| text in the queued event's `reason` | exit 0, Intact | exit 0 | unchanged |

**The whole project does not open in an older build**, its designs included, and not only the optimization. The base
Desktop maps `DOC-SCHEMA` to COPY-130, "It contains parts this version doesn't understand. The file hasn't been changed"
(read at `OpenOutcome.cs:143` and `StartView.axaml.cs:120`; the window was not opened). The default run frees the
trailing edge, so **every project in which this build queues a default optimization closes to older builds**. The format
name does not change, so no `.v1.bak` is written.

The forms not chosen:

- **Reason text** opens in the base. But it is free text outside the definition hash, no check guards it, and the base
  would go on showing its own inferred words for a run with a stated limit. That would be a false claim.
- **A member of the experiment** costs the same, is outside the hash, and would let the rule differ from the input.
- **A constraint row** costs the same. It holds a stated limit well, but it cannot name the relative floor, so a second
  member would still be needed.

## 4. One predicate for the words

One function reads a stored record and returns one of four states. `BuildPareto`, the Desktop run line, the command line
and the running text all use it.

| Member | Record | State | Statement on the result |
|---|---|---|---|
| `relative-floor` | any | relative floor | COPY-2161 |
| `stated-limit` | any | stated limit | COPY-2165 |
| absent | only twist or dihedral free | no screen | none |
| absent | evaluated, with a stiffness code | relative floor, shown by the code | COPY-2161 |
| absent | evaluated, no stiffness code | not recorded | COPY-2164 |
| absent | not evaluated | what this build would apply: relative floor | COPY-2161 |

The fourth row keeps the inference of OP r2a, because COPY-2164 would be false there: the code shows that a comparison
ran. The stored-rule field of `inspect` still reads "not recorded" for it.

**The added finding (structures read 2, finding A).** `OptimizeWorkspaceView.axaml.cs:455` shows COPY-1165 from the
definition alone. With the function, an Estimator record with free thickness and the bending limit on reads:

| State | Run line |
|---|---|
| relative floor | COPY-1164, then COPY-1165 |
| stated limit | COPY-1164, then COPY-2166 |
| not recorded | COPY-1164, then COPY-2164 |

COPY-1165 is also written at `OptimizationService.cs:134` and `OptimizationEngine.cs:990`. For a run under the relative
floor they are right and stay. Under a stated limit they would be false, so they take the rule too. Text already stored
in a candidate is not rewritten.

## 5. The count of refused designs

One function derives two numbers from the stored codes: `OPT-STIFFNESS-DEFLECTION` (over the rule) and `STIFFNESS-*`
(could not be sized). It replaces the one sum at `OptimizationService.cs:25-29`.

| Surface | Shows |
|---|---|
| Desktop result, under the basis note | COPY-2171 or COPY-2172 |
| Command line, `optimize run` | `stiffnessRule`, `stiffnessRefusals: { overRule, notSized }` |
| Command line, `inspect --optimizations` | the same two fields for each record |

When the state is "not recorded", no count is shown, and the command line gives `null`: a zero would say that a screen
ran and refused nothing. `stiffnessRefusals` changes from a number to an object; the only reader found is our own test.

## 6. The words, for the structures lens

No text says that a wing is strong, stiff enough or safe. COPY-2160 stays the last sentence. `{L}` is the stated limit,
`{N}` the load, `{code}` the sizing code.

| COPY | Text |
|---|---|
| 2165 | Stiffness limit: a design that bends more than {L} % of the semispan at the tip is not returned (beam estimate at 1 g with {N} N, solid section, standard carbon). This limit was stated for the run. It replaces the comparison with the starting wing, so a design may bend more than the starting wing. |
| 2166 | Thickness is free. A design that bends more at the tip than the stated limit of {L} % of the semispan is not returned (beam estimate, solid section, standard carbon). It may bend more than the starting wing. Thickness at one station may still fall to its floor. Root bending and strength are not judged here. |
| 2167 | The starting wing bends more at the tip than the limit you set, {L} % of the semispan (beam estimate at 1 g with {N} N, solid section, standard carbon). The run did not start. Change or clear the limit, or start from a wing that meets it. |
| 2168 | The starting wing cannot be sized for stiffness ({code}), so no design can be compared with it. Free only twist and dihedral, or start from a wing that can be sized. |
| 2169 | The starting wing cannot be sized for stiffness ({code}), so your limit cannot be checked. Clear the limit and free only twist and dihedral, or start from a wing that can be sized. |
| 2170 | The stiffness limit is a tip deflection in percent of the semispan. Enter a number above 0, or leave it empty. |
| 2171 | Refused for stiffness: {a} bent more at the tip than the starting wing; {b} could not be sized. |
| 2172 | Refused for stiffness: {a} bent more at the tip than the stated limit; {b} could not be sized. |
| 2173 | Tip deflection limit, % of semispan (leave empty to compare with the starting wing) |

**Questions for the lenses**

1. *Structures.* COPY-2167 does not give the starting wing's own deflection. It would be a measured value and not a
   proposal, but a person could read it as a hint. I left it out. Should it be shown?
2. *Structures.* A very high limit admits every design, so it switches the screen off. Are the words of COPY-2165
   enough, or is an upper bound needed? The goal seeker has none.
3. *Data.* Is the closed project of section 3 accepted with no change of the format name?
4. *Design optimization.* Option A or B of section 2.

## 7. What the change reaches

| Layer | File | Change |
|---|---|---|
| Record, store check | `OptimizationRecord.cs` | the member and its check |
| Preview, engine, service, projection, words | `Analysis/Optimization/**` | sections 2, 4 and 5 |
| Command line | `OptimizeVerb.cs` | `maxTipDeflectionPercent` in `--spec`; the fields of section 5 |
| Desktop view | `OptimizeWorkspaceView.axaml(.cs)` | the field, the run line, the count |
| **Desktop controller, not lent to this round** | `SweepController.cs` | **seam request:** hold the typed limit and its input error, and pass it in the draft at `:584-598` |

Without that seam a person can state a limit on the command line only.

A second seam in the same file: `OptimizationLastBanner` is set by a run and cleared only at `:146`. The run line prefers
it (`OptimizeWorkspaceView.axaml.cs:454`), so the words of one run can stand beside another selected record. Clearing it
where the selection changes (`:537`) repairs that. This was found by reading, not seen in the window.

## 8. Checks that change from the contract

| # | As built |
|---|---|
| 1 | Also: a project written by the base keeps its hash and reads "not recorded" |
| 3 | As option A of section 2 |
| 4 | Through the preview (nothing queued) and through the engine (no evaluation) |
| 6 | The goal seeker's stored value for a wing equals the optimizer's, with the same load and laminate |
| 9 (added) | An Estimator record with free thickness, evaluations and no stiffness code: the run line shows COPY-1164 then COPY-2164, and not COPY-1165. Fault: the definition alone |

**Not verified.** No product code is written. The Desktop's words for a refused file were read, not seen. The cost of
sizing in the preview is not measured.

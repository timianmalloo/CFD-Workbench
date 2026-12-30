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

This is the design of the round (Rulings 410 D5 and 411 D3), before any product code. The structures and the
design-optimization lens read it at `6609a662` and cleared it with changes; this text has those changes. **Open for the
data lens:** the stored member of section 3, and the two points marked there. Lines are of `925c6363`. The measured parts come from
`py -3.15 docs/proof/optimizer-frozen-stiffness/stated_limit.py`, run on 2026-12-30 on Windows ARM64.

## 1. The quantity

**The limit is the tip deflection in percent of the semispan:** a beam estimate of a solid section of standard
unidirectional carbon under the largest target load of the run's points, with no load factor. It equals the goal
seeker's 1 g value for one wing, one load and one laminate. The function is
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

**The limit means:** the largest load of the run's own operating points, spread as an ellipse over the span; a solid
section of standard unidirectional carbon (`ud-sm-carbon-135`, 135 GPa); no fibre bias. The words say so. They do not
say "1 g", because the engine takes the largest point load and cannot know that it is 1 g. They do not say "standard
carbon" alone, because the presets hold two, of 135 and 70 GPa. The relative floor did not need this, because load and modulus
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

No default, no hint and no filled-in value exists. An empty field stays empty. The starting wing's own value in the same
estimate is a measurement. It is shown only after a person has stated a limit, and never in the field.

**No upper bound.** Any bound would be a number that the engine proposes, and no standard gives one. A high limit may
exclude no design, so the words show the starting wing's value beside the limit, and say what free thickness may do.

**Where the starting wing is checked.** `BuildPreview` sizes the starting wing when a rule applies. It refuses with
`OPT-STIFFNESS-LIMIT-START` when the start is over the stated limit, and with the sizing code when it cannot be sized.
So nothing is queued. The engine keeps its own check for a definition that did not come through the preview: over the
limit, it returns no evaluation and the reason `starting-wing-over-stiffness-limit`; a start that cannot be sized is
refused as today. The preview is rebuilt on each edit of the setup, so the build measures the cost of that sizing.

A stated limit does **not** count as the structural row that free thickness requires (`OPT-THICKNESS-FROZEN`). That rule
stays as it is.

### A limit stiffer than the starting wing (decided: option A)

The contract says that a limit may be stiffer than the start, that a start over the limit ends the run, and (check 3)
that a stiffer limit refuses a wing that the relative floor admits. In a run these cannot all hold. A strictly stiffer
limit always ends the run. Apart from the relative floor's rounding allowance, a stated limit can only relax the screen
in a run that proceeds.

**Option A stands.** The early end is kept. Check 3 is proved with `EvaluateVector` and `L < d < s`, where `L` is the
limit, `d` the design and `s` the starting wing: the design is refused. The check that no evaluation is spent stands
beside it. A person who wants a stiffer wing changes the starting wing by hand.

**Option B** would search from a start that fails only the stated limit. It goes to the Owner as a possible later round.
It needs no change of the stored form, and nothing in the code prepares it.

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
- **A record that names another laminate or construction** than the fixed inputs of the engine is refused at run, by name
  (`OPT-STIFFNESS-BASIS`). It is never run with the engine's own.
- **The value is stored with its laminate and construction**, because without them a later change of the constant would
  change what the stored number means. The load is not stored again: it is the largest load of the stored points.
- **The store check** (`CheckDefinition`): `rule` is one of the two names. `stated-limit` has a finite value above 0, a
  laminate and a construction; `relative-floor` has none of them. `relative-floor` needs a free screened channel.
- **An absent member reads "not recorded"** when a screened channel is free. It is never read as the relative floor and
  never filled in.
- **An older record that is queued and not yet run** has no member. This build runs it under the relative floor, so the
  screen fails closed, and the record still reads "not recorded". Its definition is immutable and is not rewritten.

**Open for the data lens:**

1. *Load shape and fibre bias.* They also fix what the number means, and the member above does not hold them.
2. *The starting wing's value `{S}` in a reopened record.* It can be derived from the pinned source, or stored as a fact
   of the run. If neither is accepted, COPY-2165 reads "The starting wing's value in this estimate is not recorded." in
   that place.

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

One function reads a stored record, or a draft that is not stored yet, and returns one of four states. `BuildPareto`, the
Desktop run line, the command line (`run` and `inspect`), the setup preview and the running text all use it.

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

COPY-1165 has three more sites: `OptimizationService.cs:134`, `OptimizationEngine.cs:990` and the setup preview at
`OptimizationValidator.cs:242`. For a run under the relative floor they are right and stay. Under a stated limit they
would be false, so they take the rule too; the preview takes it from the draft. Text already stored
in a candidate is not rewritten.

**The banner.** `OptimizationLastBanner` carries the words of the last run, and the run line prefers it. It is cleared
when another record is selected, so that the words of one run do not stand beside another.

## 5. The count of refused designs

One function derives two numbers from the stored codes: `OPT-STIFFNESS-DEFLECTION` (over the rule) and `STIFFNESS-*`
(could not be sized). It replaces the one sum at `OptimizationService.cs:25-29`.

| Surface | Shows |
|---|---|
| Desktop result, under the basis note | COPY-2171 or COPY-2172 |
| Command line, `optimize run` | `stiffnessRule`, `stiffnessRefusals: { overRule, notSized }` |
| Command line, `inspect --optimizations` | the same two fields for each record, and the statement of section 4, which ends with COPY-2160 |

When the state is "not recorded", no count is shown, and the command line gives `null`: a zero would say that a screen
ran and refused nothing. `stiffnessRefusals` changes from a number to an object; the only reader found is our own test.

## 6. The words

By the structures lens. No text says that a wing is strong, stiff enough or safe, or that a stated limit is enough.
COPY-2160 stays the last sentence. `{L}` is the limit as typed and `{N}` the load. `{S}` is the starting wing's value,
**rounded up at the second decimal**: with the nearest value, 1.4811 would show as 1.48, and 1.48 typed back would be
refused. `{code}` is the sizing code.

| COPY | Text |
|---|---|
| 2165 | Stiffness limit: a design that bends more than {L} % of the semispan at the tip is not returned (beam estimate: solid section, standard unidirectional carbon, a fixed load of {N} N spread as an ellipse). The starting wing bends {S} % in the same estimate. A person gave this limit for the run; the tool did not choose it and does not judge it. It replaces the comparison with the starting wing, so a design may bend more than the starting wing. |
| 2166 | Thickness is free. A design that bends more at the tip than the stated limit of {L} % of the semispan is not returned (beam estimate, solid section, standard unidirectional carbon). It may bend more than the starting wing. Thickness at one station may still fall to its floor. Root bending and strength are not judged here. |
| 2167 | The starting wing bends {S} % of the semispan at the tip, more than the limit you set, {L} % (beam estimate: solid section, standard unidirectional carbon, a fixed load of {N} N spread as an ellipse). The run did not start. Change or clear the limit, or start from a wing that bends less. |
| 2168 | The starting wing cannot be sized for stiffness ({code}), so no design can be compared with it. Free only twist and dihedral, or start from a wing that can be sized. |
| 2169 | The starting wing cannot be sized for stiffness ({code}), so your limit cannot be checked. Clear the limit and free only twist and dihedral, or start from a wing that can be sized. |
| 2170 | The stiffness limit is a tip deflection in percent of the semispan. Enter a number above 0, or leave it empty. |
| 2171 | Refused for stiffness: {a} bent more at the tip than the starting wing; {b} could not be sized. |
| 2172 | Refused for stiffness: {a} bent more at the tip than the stated limit; {b} could not be sized. |
| 2173 | Tip deflection limit, % of semispan (leave empty to compare with the starting wing) |
| 2174 | This is a beam estimate for comparing designs, not the deflection of a built wing. It takes the wing as a solid section of standard unidirectional carbon (135 GPa along the span), held at the root, under the largest target load of the run's points, spread as an ellipse over the span. It covers bending at the tip only: twist under load and strength are not in it. The tool does not suggest a limit and does not judge the one you give. |
| 2175 | The starting wing bends {S} % in this estimate; your limit is {L} %. A design may bend up to the limit. |
| 2176 | Thickness is free. Under this limit it may fall to its floor. |
| 2177 | Individual sections may become thinner even when tip deflection stays unchanged. |

COPY-2174 is fixed help under the field. COPY-2175 stands in the preview, only after a valid limit that the starting wing
passes; COPY-2176 and then COPY-2177 follow it when thickness is free.

**For the structures lens to confirm in the built read:** COPY-2177. It comes from the design-optimization lens, and the
structures lens has not seen it.

## 7. What the change reaches

| Layer | File | Change |
|---|---|---|
| Record, store check | `OptimizationRecord.cs` | the member and its check |
| Preview, engine, service, projection, words | `Analysis/Optimization/**` | sections 2, 4 and 5 |
| Command line | `OptimizeVerb.cs` | `maxTipDeflectionPercentSemispan` in `--spec`; the fields of section 5 |
| Desktop view | `OptimizeWorkspaceView.axaml(.cs)` | the field, the run line, the count |
| Desktop controller (granted for these three only) | `SweepController.cs` | the typed limit with its input error; its way into the draft; clearing `OptimizationLastBanner` when the selection changes |

## 8. Checks that change from the contract

| # | As built |
|---|---|
| 1 | Also: a project written by the base keeps its hash and reads "not recorded" |
| 3 | `EvaluateVector` with `L < d < s` refuses the design, beside check 4 |
| 4 | Through the preview (nothing queued) and through the engine (no evaluation) |
| 6 | The goal seeker's stored value for a wing equals the optimizer's, with the same load and laminate |
| 9 (added) | An Estimator record with free thickness, evaluations and no stiffness code: the run line shows COPY-1164 then COPY-2164, and not COPY-1165. Fault: the definition alone. **Second arm:** a banner from run X, then record Y selected, shows the words of Y |
| 10 (added) | A record whose member names another laminate or construction is refused at run, by name |
| 11 (added) | `{S}` is rounded up: 1.4811 shows as 1.49, and 1.49 typed back is admitted |

**Not verified.** No product code is written. The Desktop's words for a refused file were read, not seen. The cost of
sizing in the preview is not measured.

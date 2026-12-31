---
id: design-op-r2b-stated-stiffness-limit
title: "OP r2b design: a stated stiffness limit, the stored rule, and the count of refused designs"
type: design
summary: "A person may state a tip deflection limit in percent of the semispan. It replaces the comparison with the starting wing. One optional member of the optimization definition names the rule. A build of the base refuses a project with that member (DOC-SCHEMA, shown as not recognised) and leaves the file unchanged. The optimizer and the goal seeker give the same value, bit for bit, for one wing, one load and one laminate."
status: active
owner: "@pc-laptop-leader"
phase: design
tags: [optimizer, stiffness, fr-204, storage]
links:
  - { to: proof-optimizer-frozen-stiffness, rel: depends-on }
  - { to: rulings, rel: depends-on }
---

# OP r2b: a stated stiffness limit

This is the design of the round (Rulings 410 D5, 411 D3 and 414). The structures, the design-optimization and the data
lens read it before the code and cleared it with changes; this text has those changes. Lines are of `925c6363`. The measured parts come from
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

No default, no hint and no filled-in value exists. An empty field stays empty. A typed limit is an absolute number for one wing, so
the field is emptied when a project is opened, closed or seeded, also while it holds the focus. In the same project no
refresh changes a field that holds the focus. The starting wing's own value in the same
estimate is a measurement. It is shown only after a person has stated a limit, and never in the field.

**No upper bound.** Any bound would be a number that the engine proposes, and no standard gives one. A high limit may
exclude no design, so the words show the starting wing's value beside the limit, and say what free thickness may do.

**Where the starting wing is checked.** `BuildPreview` sizes the starting wing when a rule applies. It refuses with
`OPT-STIFFNESS-LIMIT-START` when the start is over the stated limit, and with the sizing code when it cannot be sized.
So nothing is queued. The engine checks again, for a definition that did not come through the preview: over the limit it
refuses the run with the same code and words, before any evaluation; a start that cannot be sized is refused as
evaluation 0, as today. One sizing takes about 3 ms (`example.foil`, median of 40 in a
Release build; the first takes 21 ms), so neither the preview nor a reopened record keeps the value.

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
"stiffnessRule": { "rule": "relative-floor", "basis": "one-g-max-point-load/1" }
"stiffnessRule": { "rule": "stated-limit", "basis": "one-g-max-point-load/1",
                   "maxTipDeflectionPercentSemispan": 2.0,
                   "construction": "monolithic_spar", "laminateId": "ud-sm-carbon-135" }
```

- **Grain:** one per optimization definition, immutable once queued. A change of limit is a new version.
- **The engine obeys the member.** It does not decide the rule a second time. So the member names the rule that applied,
  and not only what was asked for.
- **The definition hash covers it**, as it covers the other inputs.
- **An absent member is not written.** `JsonIgnore(WhenWritingNull)` stands on the member itself, because the hash writer
  has no ignore rule of its own, and the member has a default value, because the reader requires every parameter without
  one. So the hash and the bytes of every older record stay as they are. Check 1a proves it with a project that the base
  wrote.
- **`basis` names every input of the sizing that is not stored beside it.** `one-g-max-point-load/1` is: load factor 1;
  total load, the largest `requiredLoadN` of the operating points of the definition; elliptic load shape; fibre bias 0
  degrees; aerodynamic centre and elastic axis at 0.25 of the chord; and, under `relative-floor`, a solid section of
  `ud-sm-carbon-135`. The store admits this one value. A change of any of these in the engine is a new value of `basis`,
  and a record with the old value keeps its meaning and its words. One check pins it: the `StiffnessSpecInput` that the
  engine builds for `/1` equals these literals. The load is not stored as a number: it is derived from the stored points
  by the named rule.
- **The token is not a text for a person.** "one-g" names the rule of the load: load factor 1 on the largest point load.
  Such a load is not always 1 g of flight (a turn is a point too), so no text that a person reads says "1 g".
- **A record that names another laminate or construction** than the fixed inputs of the engine is refused at run, by name
  (`OPT-STIFFNESS-BASIS`). It is never run with the engine's own.
- **The value is stored with its laminate and construction**, because without them a later change of the constant would
  change what the stored number means. The values of a laminate preset never change under one id; a changed laminate is a
  new id.
- **The store check** (`CheckDefinition`): `rule` and `basis` have known values. `stated-limit` has a finite value above 0,
  a laminate and a construction; `relative-floor` has `basis` and none of the other three. The check is written against
  the member with a literal that lives in Core: `relative-floor` needs a free variable whose channel is not `twist` or
  `dihedral`. That predicate is one function in `OptimizationRecords`; `OptimizationValidator.IsStiffnessScreened` calls
  it and holds no copy. If the engine later screens other channels, that is a new value of `basis`, and this check keeps
  reading the old records.
- **An absent member is never filled in.** Its stored rule reads "not-recorded" when a screened channel is free. The words
  follow section 4: with a stiffness code they state the relative floor, inferred from that code (row 5); without one they
  say "not recorded" (row 6).
- **An older record that is queued and not yet run** has no member. This build does not run it when a screened channel is
  free: it refuses with `OPT-STIFFNESS-RULE-MISSING` and asks for a new version. So no run of this build is without its
  rule, and no record changes its words by being run. Its definition is immutable and is not rewritten.
- **The starting wing's value `{S}` is derived, never stored.** The definition pins the accepted design, and `basis` pins
  the inputs of the sizing, so `{S}` is a function of stored facts. Where it cannot be derived, COPY-2165 reads "The
  starting wing's value in this estimate is not recorded." in that place.

### What a build of the base does with it (run, not inferred)

The base's command line ran `optimize run example`, and the form was put in the saved project by hand.

| Form | `inspect --optimizations` | `optimize preview` of the same project | File |
|---|---|---|---|
| as the base wrote it | exit 0, Intact | exit 0 | unchanged |
| **member of the definition (chosen)** | exit 2, `DOC-SCHEMA` | exit 2, `DOC-SCHEMA` | unchanged |
| member of the experiment | exit 2, `DOC-SCHEMA` | exit 2, `DOC-SCHEMA` | unchanged |
| constraint row of a new kind | exit 2, `DOC-SCHEMA` | exit 2, `DOC-SCHEMA` | unchanged |
| text in the queued event's `reason` | exit 0, Intact | exit 0 | unchanged |

**The same with files that this build wrote** (`optimize run example --out`, once with no limit and once with a limit of 0.75
%): the base gives exit 2, `DOC-SCHEMA`, for `inspect --optimizations` and for `optimize preview`, and leaves both files
unchanged. This build opens both, `Intact`.

**The whole project does not open in an older build**, its designs included, and not only the optimization. The base
Desktop classes `DOC-SCHEMA` as not recognised (`OpenOutcome.cs:143`) and says: "It isn't a foil or project file that CFD
Workbench can read, or it is damaged. The file hasn't been changed." (`Panes/StartView.axaml.cs:113`; read, the window was
not opened). That sentence is false for this file: it is sound and newer. COPY-130 is given only for
`DOC-UNSUPPORTED-FIELD` (`OpenOutcome.cs:141`), which a member inside a record does not raise. The default run frees the
trailing edge, so **every project in which this build queues a default optimization closes to older builds, with those
words**. The format name does not change, so no backup is written. This is the third stored change of FR-307, after Ruling
402 D2 and Ruling 405 D2, and the first that is a new member and not a new value. It joins under those rulings: the older
builds are those of the two development machines (Inferred), and the format name steps before a build leaves them.

The forms not chosen:

- **Reason text** opens in the base. But it is free text outside the definition hash, no check guards it, and the base
  would go on showing its own inferred words for a run with a stated limit. That would be a false claim.
- **A member of the experiment** costs the same, is outside the hash, and would let the rule differ from the input.
- **A constraint row** costs the same. It holds a stated limit well, but it cannot name the relative floor, so a second
  member would still be needed.

## 4. One predicate for the words

One function reads a stored record and returns two things apart: the rule that is stored, and the state that the words
follow. `BuildPareto`, the Desktop run line and the command line (`run` and `inspect`) use it. The setup preview and the
running text use the rule of the definition being made. The rows are tried in this order:

| # | Record | State | Statement on the result |
|---|---|---|---|
| 1 | its definition hash fails | not recorded: no rule is stated for it | COPY-2164 |
| 2 | member `relative-floor` | relative floor | COPY-2161 |
| 3 | member `stated-limit` | stated limit | COPY-2165 |
| 4 | no member, only twist or dihedral free, whatever its codes | no screen | none |
| 5 | no member, with a stiffness code | relative floor, inferred from the code | COPY-2161 |
| 6 | no member | not recorded | COPY-2164 |

In row 3, a limit stated for another construction or laminate than the engine sizes has no meaning in this build. None of its
words stand; COPY-2180 takes their place.

Row 5 keeps the inference of OP r2a, because COPY-2164 would be false there: every build that wrote such a code with no
member applied the relative floor. The stored rule that `inspect` shows is "not-recorded" for rows 1, 5 and 6.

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
in a candidate is not rewritten. The text stored in the `ProvenanceSummary` of a candidate names the rule and never holds
the value of the limit (COPY-2178). A surface that shows `{L}` reads it from the member.

**The banner and the progress.** The run line prefers the words of the last action, and during a run those of the run. Both
carry the id of their record and are shown only while that record is the selected one. A person can look at another record
during a run and then sees that record's own words.

## 5. The count of refused designs

One function derives two numbers from the stored codes: `OPT-STIFFNESS-DEFLECTION` (over the rule) and `STIFFNESS-*`
(could not be sized). A deflection that is not a finite number is `STIFFNESS-NONFINITE`: not sized, and not softer. It replaces the one sum at `OptimizationService.cs:25-29`.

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
refused. When that would show a passing start above a limit such as 1.485, the value is rounded up at the first later
decimal that does not. `{code}` is the sizing code.

| COPY | Text |
|---|---|
| 2165 | Stiffness limit: a design that bends more than {L} % of the semispan at the tip is not returned (beam estimate: solid section, standard unidirectional carbon, a fixed load of {N} N spread as an ellipse). The starting wing bends {S} % in the same estimate. A person gave this limit for the run; the tool did not choose it and does not judge it. It replaces the comparison with the starting wing, so a design may bend more than the starting wing. A high limit may exclude no design. Individual sections may become thinner even when tip deflection stays unchanged. |
| 2178 | COPY-2166 without "of {L} % of the semispan"; only in the stored text of a candidate |
| 2179 | This optimization was queued by an older version and does not record its stiffness rule. Queue it again as a new optimization to run it. |
| 2180 | This optimization states its stiffness limit for {construction} in {laminate}. This version sizes only monolithic_spar in ud-sm-carbon-135, so it does not run it. |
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

**For the structures lens to confirm in the built read:** COPY-2177, which comes from the design-optimization lens;
COPY-2178, which the data lens needs; COPY-2179 and COPY-2180, the two refusals of a stored rule; and the later decimal
of `{S}`.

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
| 1a | `OptimizationStore_BaseWrittenProject_KeepsHashAndBytes_RuleNotRecorded`: a committed project written by the command line of `925c6363` with the trailing edge free opens `Intact`, saves byte-equal, holds no `stiffnessRule`, and reads "not recorded"; `vlm-checked-rung.cfdw` opens `Intact`, saves byte-equal, and reads "no screen". Faults: no `JsonIgnore(WhenWritingNull)` on the member; no `= null` default |
| 1b | The store check: an unknown rule, an unknown `basis`, `stated-limit` with a value of 0 or with no laminate, `relative-floor` with a value, and `relative-floor` with only twist free are each refused with `DOC-SCHEMA`. A member edited in the file reads `PayloadFailedCheck`, and the function states no rule for it |
| 1c | The function of section 4 is total: its rows are tried in the order of the table, and it returns the stored state and the inferred state apart. A hand-made record with no member, only twist free and a stiffness code has one stated answer |
| 3 | `EvaluateVector` with `L < d < s` refuses the design, beside check 4 |
| 4 | Through the preview (nothing queued) and through the engine (no evaluation) |
| 6 | The goal seeker's stored value for a wing equals the optimizer's, with the same load and laminate |
| 9 (added) | An Estimator record with free thickness, evaluations and no stiffness code: the run line shows COPY-1164 then COPY-2164, and not COPY-1165. Fault: the definition alone. **Second arm:** a banner from run X, then record Y selected, shows the words of Y |
| 10 (added) | A record whose member names another laminate or construction is refused at run, by name |
| 11 (added) | `{S}` is rounded up: 1.4811 shows as 1.49, and 1.49 typed back is admitted |

**Found on the way.** To choose another optimization or another candidate in the picker of the Optimize view threw
`ArgumentOutOfRangeException`: the choice refreshed the view, and the refresh emptied the list that was raising the choice.
So check 9 could not be reached by a person. The two pickers of that view now keep rows that did not change. The experiment
picker of the Sweeps view has the same shape (`SweepsWorkspaceView.axaml.cs:98`, by reading) and is not changed here.

**Residual risk.** No deflection is stored with an evaluation, so a record whose feasible design breaks its own rule cannot
be seen as such. The Desktop's words for a refused file were read, not seen.

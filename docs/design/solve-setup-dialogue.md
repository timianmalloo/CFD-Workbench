---
id: design-solve-setup-dialogue
title: "Design: the /solve setup dialogue - staged sweep line, review layout, setup draft, one start gate"
type: design
status: proposed
owner: "@timianmalloo"
phase: design - documents only (ST r3a); the build is ST r3, in two rounds
tags: [studio, solve, setup, dialogue, simreq, draft, sweep, review, staging, persistence, privacy]
links:
  - { to: spec-cli-centric-cfd-studio, rel: implements }
  - { to: adr-0015-studio-primary-shell-and-durable-envelope, rel: depends-on }
  - { to: design-language, rel: depends-on }
  - { to: rulings, rel: depends-on }
  - { to: ui-review-studio-solve-and-shell, rel: relates-to }
  - { to: forensic-review-rev3-backlog, rel: relates-to }
review-by: 2027-06-27
summary: >-
  The build-ready design of the /solve setup (US-9, FR-207). It settles which line is staged for a sweep in plain words, how Start
  simulation stays in view, where the sentence on the model provider stands, how Run on reads with no known row, the one draft record in
  the project file and what an older build does with it, one shared staging function, and a build in two rounds with a red-first test list.
---

# Design: the `/solve` setup dialogue

- **Status:** Proposed. Four lenses and the reader of record read it before any build.
- **Authority:** the [Studio specification](../specs/cli-centric-cfd-studio.md): US-5, US-9 (AC-9.1 to AC-9.60), B5 and the *Setup dialogue rules*; Rulings 385, 387, 388, 397, 402 (D6, D7), 403 (D2), 405 (D2). No line of the specification changes here. Where it is silent, section 13 says so.
- **Tier:** T2. An error here costs a person hours of solving on the wrong case, or puts a rider's weight where it does not belong.
- **Code read at:** `6ed518d9`. A statement about today's code carries its file and line and was read, not run. *Inferred* marks the rest. ST r1b and CN r2 change these files before the build, so the build finds the code by name.
- **Short names:** `SWV` is `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView`. So `SWV.axaml.cs:3131` and `SWV.Sweep.cs:68` are lines of its parts. `Orch` is `src/CfdWorkbench.Analysis/Studio/StudioOrchestrator.cs`. `Parser` is `src/CfdWorkbench.Core/Studio/StudioSlashCommandParser.cs`.

**Why it exists.** The person who owns the product: *"I feel like there was a regression because "/solve" did not give me a grilling experience in the last session in the tool - which is how i want to setup the openfoam run"*, and *"the openfoam runs should be "snap of the finger" in terms of ease of use and ability to execute"*. The two wishes meet in one rule: **ask only what is missing, show what it costs, and make the last step one act.**

**Responsible for:** the five questions, the draft that holds the answers, the review, and the one gate through which a run starts from the Studio window. **Not responsible for:** the solver, the mesh, the sweep queue, the console (`/solve` there does not change), *Solver setup*, or the assistant's own dialogue.

## 0. The answers, in short

| # | Item | Answer | Section |
|---|---|---|---|
| 1 | The sweep in plain words | One line: `/solve sweep --speeds 15..25 --hold weight`. *sweep* stays. The step is asked inside *Which speeds?* | 1 |
| 2 | The review | A pinned panel in its own row: fixed header, scrolling rows, fixed footer with the time, the reason and *Start simulation* | 2 |
| 3 | The sentence on the provider | In full under the answer box at the first question of each opening, and beside *Ask the assistant*. One link holds it at other times | 3 |
| 4 | *Run on* | The kind only. No known row reads open and holds back the start. This computer does not keep the pick | 4 |
| 5 | The draft | One optional member, `setupDraft`, of the Studio record. A build of `main` refuses the whole file with `DOC-UNSUPPORTED-FIELD` and changes nothing | 5 |
| 6 | Nine staging places | One shared function, `StageCommand`. The rule lives there and is tested there | 6 |
| 7 | The build | Two rounds. After round 1 no start path goes around the review | 11 |

## 1. The sweep case of the staged line

**The message:** *"A sweep from 15 to 25 knots at my weight."*

**What is staged.** If the reply stages the two ends and a held load, in any form, the command line holds exactly:

```text
/solve sweep --speeds 15..25 --hold weight
```

The line under it says what was left out, for example: *Left out: a step and a load. Your message gives no number for them.* Nothing is stored before Enter.

**The word *sweep* stays, because the message holds it.** It says how the runs are queued: up to 12 speeds, with pause and resume (`SWV.Sweep.cs:12-17`). Without it, four speeds are refused.

**One rule covers the whole case: a part of an answer that the person gave is kept, and the question asks only for the missing part.**

| Part of the message | In the line | After Enter |
|---|---|---|
| *sweep* | `sweep` | The run is a sweep. The purpose is not asked |
| *from 15 to 25 knots* | `--speeds 15..25` | Q2 *Which speeds?* asks for the step only |
| *at my weight* | `--hold weight` | Q3 does not ask *weight or angle* again. It shows the load of the brief for one act: *You said your weight. Your brief says 95 kg.* |
| nothing on water or depth | nothing | Q4 and Q5 as always |

Why Q3 still needs an act: the 95 kg is not in the message and was not in view, and rule 5 lets a value of the brief become an answer only by an act on it. Enter accepts it. If the brief states no load, Q3 reads *You said your weight. Your brief has no rider weight.*, and the load is typed.

### 1.1 How the step is asked

Q2 keeps its title. There is no sixth question. With the brief of US-9 (salt water at 22 °C) and a clock at 13:10:

```text
Which speeds?   Your sweep: 15 to 25 kn
 > 15, 20, 25 kn        every 5 kn     about 6 h (5 h 06 min to 7 h 09 min)       done about 20:30               Suggested
   5 speeds             every 2.5 kn   about 10 h (8 h 30 min to 11 h 55 min)     done about 01:30, 30 December
   11 speeds            every 1 kn     about 22 h (18 h 42 min to 26 h 13 min)    done about 15:30, 30 December
   Type a step, or the speeds
 Why: three speeds are the shortest sweep that shows both ends and the middle.
```

- **Steps on offer:** from the fixed list 5, 2.5, 2 and 1 kn, each step that lands on the upper end and gives 3 to 12 speeds. In the example 2 kn does not land on 25, so it is not on offer. The largest is suggested.
- **If no step lands on the end,** the option is the two ends and their middle, rounded to 0.1 kn. If the ends are under 1 kn apart, only the two ends are on offer.
- **A typed step that misses the end** is taken as typed, and the answer names the loss: *15, 19, 23 kn. 25 kn is not one of them.* Today the parser drops the end without a word (`Parser:616-624`).
- **A speed above 25 kn** keeps the rule of B5: on offer with the experiment reason, never suggested. The staged `/solve --experiment` must keep the sweep. Today any `/solve` that is not a sweep drops it (`SWV.Sweep.cs:66-72`).
- **A sweep holds one load or one angle for every speed** (`StudioSweepQueue.cs:52-54` reads the first point only). A load for each speed is refused with that reason.

### 1.2 What decides the line

`SetupLine.Stage(offer, message)` is a pure function. The *offer* is what the reply staged, as answers or as a line. The *message* is what the person typed.

1. Read both with the same fixed reader into the same record of parts.
2. Keep a part of the offer only if the message holds an equal part for the same question.
3. A range is one part. It is kept if the offer holds both ends, as a range or as a list whose lowest and highest are those ends. If the offer holds one end only, the range is not kept and neither is the single speed: `/solve 25 kn` would turn a sweep into one point.
4. The choice *hold my weight* and its number are two parts. The choice can stand without the number.
5. If no speed, range or list is left, no line is staged. What is left is on offer in the panel (rule 7, AC-9.21).
6. Write the line in one fixed order. So an offer of answers and an offer of a line give the same bytes.

| Message | Line |
|---|---|
| *a sweep from 15 to 25 knots at my weight* | `/solve sweep --speeds 15..25 --hold weight` |
| *sweep 15 to 25 knots every 5, 95 kg, fresh water* | `/solve sweep --speeds 15..25/5 --hold 95kg --water fresh` |
| *check 15 to 25 knots* | `/solve 15 to 25 kn` |
| *check 25 kn* | `/solve 25 kn` |
| *will it cavitate at top speed?* | none; the purpose is on offer at Q1 |

**A range without the word *sweep*** does not become one in silence. Q2 offers the two ends, and the two ends with their middle, because a plain setup solves at most 3 speeds. One line below them says *For more speeds, use a sweep*, and choosing it puts `/solve sweep --speeds 15..25` in the command line.

**If the reply stages nothing,** the product stages nothing, also when the message is clear (AC-9.36, walk c). The person can type the line.

### 1.3 New syntax

| Form | Today | After |
|---|---|---|
| `--speeds 15..25` | refused; the range needs a step (`Parser:616`, COPY-1270) | read as a range with an open step |
| `--hold weight` | refused (COPY-1271) | read as the choice, number open |
| `/solve sweep` with speeds or trim missing | refused (`Parser:595-596`, COPY-1275) | opens the dialogue at the first open question |
| `/solve 15 kn`, `/solve 15 to 25 kn` | *Unknown /solve action* (`Parser:517-522`) | read by the fixed reader |

These forms reach the window only. The console shares the parser, so it must refuse an open form with a code, as it refuses today. The parser returns the open parts, and `StudioSolveConsole` refuses them with the text of COPY-1270, 1271 or 1275. A console check pins that.

**A defect in today's reader blocks this case.** The speed pattern joins numbers by a comma, *and* or *&*, not by *to* (`Orch:189-191`). So *15 to 25 knots* gives 25 kn, and the 15 is lost without a word. The range pattern comes first in the build of the reader, with its own red check (T-02).

## 2. The review layout

### 2.1 Where the panel stands

Today the card is the child of the stream inside the scrolling viewer (`SWV.axaml:235-245`, `332-391`), so it scrolls away with the button. The new `SolveSetupPanel` takes a row of its own in `PromptPaneGrid`, between the stream (row 0) and the docked composer. That is the shape of the specification's *Pinned `/solve` Setup Panel*. A component of its own has a precedent in the same folder, `CouncilConsentCard`.

```text
PromptPaneGrid
  row 0   stream            takes the rest, at least 120 (StudioTranscriptMinHeight, Styles.axaml)
  row 1   SolveSetupPanel   new; its own height, up to what the other rows leave
            header   fixed     title, preflight line, Close
            body     scrolls   one question, or the rows of the review
            footer   fixed     time and finish, the four limits, one reason, the buttons
  row 2.. composer          as today, moved down one row
```

**Only the body scrolls.** The footer is outside the scrolling viewer, so *Start simulation* cannot leave the view. When space is short, the parts give way in this order:

1. The panel body shrinks, down to one row that scrolls.
2. The footer goes to its short form: the range of the hours moves to the first row of the body, and the total and finish stay.
3. The header drops the preflight line to a second row of the body.

The stream keeps its 120, which is ruled (Ruling 359), and the composer keeps its height, because `/solve confirm` is typed there.

**Order of the body.** The five answers first. Then what the run takes. Then what happens on failure. Then the four lines on what the run does not tell. The footer names them in one line, *Half wing · no water surface · fully turbulent · one mesh*, which opens them. An open row is brought into view when the review opens.

### 2.2 The hard states

Widths are those of the narrow prompt pane. Words are proposals; each string gets its `DESIGN.md` row in the build.

**One point, complete**

```text
| Simulation setup - review                                   Close |
| Solver ready, checked 28 December, 14:05 · wing r37               |
|-------------------------------------------------------------------|
| Purpose   Does it carry me at cruise?      you chose it    Change |
| Speed     17.5 kn          you chose it, from your brief   Change |
| Load      95 kg, angle 2.8°  you chose it, from your brief Change |
| Water     Salt, 22 °C      you chose it, from your brief   Change |
| Depth     45 cm            you chose it, from your brief   Change |
| Runs on   This computer, 16 processor cores                       | ^
| Mesh      One level                                               | # scrolls
| Disk      needs about 3.8 GB; 212.4 GB free                       | v
|-------------------------------------------------------------------|
| About 2 h (1 h 42 min to 2 h 23 min), done about 16:00.           |
| Keep the app open until then.                                     |
| Half wing · no water surface · fully turbulent · one mesh         |
| [ Start simulation ]                          Discard this setup  |
```

**A sweep of eight** (10 to 24 kn every 2 kn, clock at 13:10). The speeds are one row that folds. Closed, it names the count, the ends, the step and the range of the angles. Open, it has one line for each speed with its load and found angle. So eight speeds do not push the water and the depth out of view.

```text
| Purpose   not asked: you gave the speeds                          |
| Speeds    8: 10 to 24 kn, every 2 kn         you typed it  Change |
|           angles 6.1° to 1.3°                      Show each speed |
| Load      95 kg at every speed               you typed it  Change |
| ...                                                               |
| If a speed fails   its reason is kept and the next speed starts   |
|-------------------------------------------------------------------|
| About 16 h (13 h 36 min to 19 h 04 min), done about 08:30,        |
| 30 December. Keep the app open until then.                        |
| Half wing · no water surface · fully turbulent · one mesh         |
| [ Start simulation ]                          Discard this setup  |
```

The figures of the angles are examples. With `--on-fail stop` the failure row reads *the sweep stops there*, because the review must show what the run does.

**A refusal** (400 kg at 10 kn). The review does not hold a refused value. It opens on the rows that need an answer, and the footer says why.

```text
| Speed     not answered yet. Before: 10 kn                  Answer |
| Load      not answered yet                                 Answer |
| Water     Salt, 22 °C      you chose it, from your brief   Change |
|-------------------------------------------------------------------|
| Not ready: 400 kg at 10 kn needs an angle of 12°. The run takes   |
| -4° to 10°. Give a higher speed or a lower load.                  |
| Half wing · no water surface · fully turbulent · one mesh         |
| [ Start simulation ]  unavailable             Discard this setup  |
```

**Void.** The rows stay, the changed row is marked, and the footer names the cause. One act draws the new review. That act does not start anything.

```text
| Wing      r38. This review was made for r37                       |
|-------------------------------------------------------------------|
| The wing changed from r37 to r38. Look at the review again.       |
| Half wing · no water surface · fully turbulent · one mesh         |
| [ Show the new review ]                       Discard this setup  |
```

*Show the new review* takes the place of *Start simulation*. The two are never on the screen together, and the start button comes back only after the new review is drawn. A press that began on the old button does not count on the new one.

**A small window at a large text size.** The smallest window is 1024 × 700 (`Styles.axaml:275-276`) and the largest text size is 200 % (`PreferenceStore.cs:53`). The short footer applies, and the buttons take a row each if they do not fit side by side.

```text
| Setup - review      Close |
|---------------------------|
| Purpose                 ^ |
| Does it carry me at     # |
| cruise?         Change  v |
|---------------------------|
| About 2 h, done about     |
| 16:00. Keep the app open. |
| Half wing · no water      |
| surface · fully turbulent |
| · one mesh                |
| [ Start simulation ]      |
| Discard this setup        |
```

Whether header, one row, footer, composer and the 120 of the stream fit in 700 at 200 % is **not measured**. T-11 measures it. If they do not fit, the build stops and returns the choice, because the next thing to give way is a ruled minimum.

### 2.3 The states of the panel

| State | Shown | *Start simulation* | Leaves by |
|---|---|---|---|
| Question | One question, its options with hours and finish, the reason, *Back*, *Review* | Not shown | an answer, *Back*, *Review*, *Close* |
| Review, open rows | All rows; *Accept all suggested* if an open row has a recommendation | Unavailable, names the first open question | *Change*, *Accept all suggested* |
| Review, finding the angle | *Finding the angle that holds 95 kg* | Unavailable, with that reason | the plan arrives, or a refusal |
| Review, current | As drawn above | Available | the act, *Change*, a change behind it |
| Review, void | The cause | Replaced by *Show the new review* | that act |
| Review, solver not ready or a run in progress | The reason; *Set up solver*, or the end of that run | Unavailable | the fact changes |

The angle of a held load is found while the review is open, away from the window's thread. Today it is found after the confirm, about one second for each point (`SWV.axaml.cs:5382-5385`). Each search carries the stamp of section 7.2, and a result with an old stamp is dropped.

## 3. Where the sentence stands

The text is the specification's (rule 8): *What you type to the assistant goes to your model provider. The answers in this card do not. If you ask about a run that has started, you see its settings before they are sent.*

- **In full, under the answer box, at the first question of each opening.** That is before the first typed word.
- **In full, beside *Ask the assistant*,** each time that button is on the screen. That is the moment words can leave.
- **At every other question and on the review:** one link, *Where do my words go?*, that shows the same text in place.
- **The input line names its destination at all times** (*To: simulation setup*, *To: command*, *To: assistant*), so a person who never reads the sentence still sees where Enter sends the text.

It does not stand on every question, because three sentences five times are not read the second time. It is not only behind the link, because then a person could type an answer without having seen it.

## 4. *Run on*

**Stored:** a kind, in the draft: `this-computer`, `helper`, `burst` or `host-vm`. Never a name, a Computer ID or an address.

**Read:**

| Stored kind | Rows that this computer knows | Reads as |
|---|---|---|
| absent | only this computer | *This computer*, shown on the review, not asked (B5) |
| `this-computer` | any | answered. It means the computer on which the project is open |
| `helper`, `burst`, `host-vm` | none of that kind | **open**: *This setup was to run on a helper. This computer knows no helper.* The start is unavailable |
| `helper`, `burst`, `host-vm` | one or more of that kind | **open**, with those rows on offer and none suggested |
| a word this build does not know | any | **open**: *This setup was to run on something this version does not know* |

An open *Run on* never falls back to this computer. The person chooses it, by one act. That is the one case in which *Run on* is shown while this computer is the only row.

**The pick is not kept on this computer.** Within a session it lives in the memory of the panel. After a restart, or when the project is opened elsewhere, the kind is there and the row is asked again.

- What it costs: one act after a restart, for a person who uses a helper.
- What it avoids: a list on disk that ties projects to computer names and addresses, with a store, an age limit and a way to forget.
- When to look again: when helpers exist and people report the extra act. The store would then be per Windows user, outside the project.

## 5. The draft

### 5.1 The model

**Grain: one record is exactly one project's unsent `/solve` setup.** There is at most one. It is an entity inside the Studio record (`StudioSessionRecord`, `StudioContracts.cs:509-519`), and it changes in place. It keeps no history on purpose: rule 5 allows one place for an answer, and a log of earlier answers would be a second.

```csharp
// Core, StudioContracts.cs - a new last member of StudioSessionRecord
[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SolveSetupDraft? SetupDraft = null

public sealed record SolveSetupDraft(
    DateOnly ChangedOn,                 // the day of the last change
    string WingRevision,                // "r37": for the words on the screen
    string WingSurfaceHash,             // for the comparison
    SetupAnswer<string>? Purpose,       // cruise | top | low | envelope | live-gpu | own-speeds
    SetupAnswer<SetupSpeeds>? Speeds,
    SetupAnswer<SetupTrim>? Trim,
    SetupAnswer<SetupWater>? Water,
    SetupAnswer<SetupDepth>? Depth,
    bool PurposeNotAsked = false,       // the speeds were given in the line
    bool Experiment = false,
    SetupSweep? Sweep = null,           // present: the run is a sweep
    string? RunOn = null);              // a kind, section 4

public sealed record SetupAnswer<T>(T Value, string Given, string Source, string? SourceVersionId = null);
public sealed record SetupSpeeds(IReadOnlyList<FoilReqQty> Values, SpeedRange? Range = null);   // Values empty: the step is open
public sealed record SpeedRange(FoilReqQty From, FoilReqQty To);
public sealed record SetupTrim(string Kind, IReadOnlyList<FoilReqQty> Values);                   // Values empty: the number is open
public sealed record SetupWater(string Kind, FoilReqQty Temp);
public sealed record SetupDepth(FoilReqQty? Value);                                              // null value: Unknown, by choice
public sealed record SetupSweep(bool StopOnFail);
```

- `Given`: `typed`, `chosen` or `accepted`. `Source`: `person`, `brief`, `live-gpu`, `earlier-run`, `assistant` or `app-default`. The two give each source phrase of the review.
- `SourceVersionId` is the `ReqVersionId` of the brief version, present only for `brief`. *Your brief now says 18 °C* is derived by comparing the answer with the newest brief. It is not stored.
- `FoilReqQty` is the quantity type that exists (`FoilReqAst.cs:9`).
- An answer that is absent, or that has an empty part, is **open**. No separate state is stored that could disagree with it.
- **Not stored, because it is derived:** options, recommendations, hours, finish, disk, found angles, whether the review is current, the open question, the row picked at *Run on*.

### 5.2 Rules of reading and writing

| Case | Rule |
|---|---|
| Member absent | No setup is kept. No line in the stream. `/solve` starts at Q1 |
| Member present | One stream line says that a setup is kept, without a value. `/solve` opens at the first open question |
| A project saved before this build | Opens unchanged, with the same content hash: the member is left out when null, as `Decisions` and `AuditEntries` are, and the hash covers the written record (`StudioProofAndNarrative.cs:718-728`) |
| A bound is broken (13 speeds, an unknown unit, an unknown `Given` or `Source`) | The file is refused with `DOC-SCHEMA`, like every other record of the section |
| `RunOn` | Checked by shape only (`^[a-z-]{1,32}$`), so a kind of a later build does not lock the project. A computer name with a capital or a space, or an address, does not pass |
| First answer in a project with no Studio record | A record is made, as `AppendStudioDecision` does (`AuthoringSession.cs:4221-4229`). `CheckStore` counts the draft in its sum, or a record that holds only a draft is refused (`StudioProofAndNarrative.cs:748`). `NativeProject.Read` counts the draft and allows `setupDraft` (`:5029`); T-07 reopens a draft-only project |
| An answer | One write of the whole record through a new `AuthoringSession.RecordSetupDraft`, after the bound check. A failed write leaves the earlier draft and says so |
| *Back*, *Close*, opening the review | No write |
| Start | The confirmed `SimReqVersionRecord` is added and the draft removed in **one** write (section 7.3) |
| *Discard this setup* | The member is removed. The saved file loses the values at the next save |
| `/session new` | The draft stays. It belongs to the project, and only a start or *Discard* ends it |

**The unsaved mark needs no new code (Inferred).** `ImageDirty` compares a hash of the whole envelope with the saved one (`AuthoringSession.cs:3043`), so a draft counts as a change. AC-9.15 decides it. The question on closing has a fixed text today (`MainWindow.axaml.cs:471-475`) and must name the setup.

**Five places build the record again from its parts,** and a new optional member would vanish there in silence: `SWV.axaml.cs:3404`, `3455`, `3502`, `SWV.Session.cs:156` and `src/CfdWorkbench.Cli/StudioVerb.cs:290`. Each becomes `existing with { ... }`. T-06 plants a draft and walks all five.

### 5.3 What a build of `main` does with a file that holds a draft

**It refuses the whole file and changes nothing.** The reader allows only named members in the `studio` part (`AuthoringSession.cs:5029`), and an unknown one gives the code **`DOC-UNSUPPORTED-FIELD`**. The Start page says: *It contains parts this version doesn't understand. The file hasn't been changed. A newer version of CFD Workbench may open it.* (`StartView.axaml.cs:120`). This is read from the code; the build runs it with the build of that day's `main` and writes the observed line in its receipt (Ruling 405 D2).

- A file without a draft opens in both builds. So after a start, or *Discard* and a save, the older build opens it again.
- No migration and no backfill. Nothing is written to a file until the person answers a question and saves.
- **Way back:** if the build is withdrawn, a file with a kept draft needs the newer build once, to discard the draft. The person loses no wing and no run.

### 5.4 Old `sim-grill` turns

Files saved by today's builds hold answers as `sim-grill` turns (`SWV.axaml.cs:3098-3099`). They are history and are not rewritten. Two readers change: the command history skips them when a project is opened (`SWV.Session.cs:61-64`), and nothing that builds a request reads them. They are not turned into a draft: an old turn does not say how a value was given.

## 6. The nine places that stage a command

**One shared function.** All nine call `StageCommand(string)` already (`SWV.axaml.cs:3131-3142`), so the rule goes there. It gets a second argument with no default value, so each place must say whose words it carries:

```csharp
public StageResult StageCommand(string command, StagedFrom from);
public enum StagedFrom { Product, OwnWords, Assistant }
```

| Call | Carries | `from` |
|---|---|---|
| `SWV.axaml.cs:3127` | `/solve --experiment` after a refused speed | `Product` |
| `SWV.axaml.cs:3791` | the command of a flow pin | `Product` |
| `SWV.axaml.cs:6606` | a proposed action of the narrative | `Product` |
| `SWV.Wing.cs:183` | the earlier request, for review | `OwnWords` |
| `SWV.Wing.cs:210`, `223` | a seed line; a relaxed brief | `Product` |
| `SWV.Wing.cs:451` | `/wing brief` with a discipline | `Product` |
| `SWV.Workflow.cs:19` | `/explain` with a title | `Product` |
| `SWV.Workflow.cs:79` | **any earlier turn again** | `OwnWords` |

**The rule, in this order:**

1. **An approval is refused, whoever staged it.** Every line of the text is parsed, not only the first. `/solve confirm` with or without flags, and `/solve resume`, are refused, and so is a bare `yes`, `y` or `confirm`. The command line does not change, and one stream line says why. The list of approvals is one property of the parsed command (`StartsARun`), so a later command that starts a run is added in one place.
2. **`Assistant` with a `/solve` line:** `SetupLine.Stage` of section 1.2 against the person's message.
3. **`Assistant` with any other line is refused;** `StageFromAssistant` takes the typed offer only.
4. **Anything else** goes into the command line as today.

**Values keep their source.** The function remembers the parts of an `Assistant` line until the line is submitted or cleared. On submit, a part that is still equal has the source *offered by the assistant*. A part that the person changed or added has *you typed it*.

**No place carries a reply of a model today.** The verdict's rewrite replaces prose only (`SWV.axaml.cs:2523`), and the actions come from fixed rules (`StudioProofAndNarrative.cs:435`). So round 2 adds one entry, `StageFromAssistant(offer, message)`, which calls the same function. The reply carries the offer as a typed optional object of the *contextual question* contract (`AssistantResponseContract.cs:524`): purpose, speeds or range, trim, water, depth. It has no field for a start. A reply without the object behaves as today, and cases in `AssistantEvalSuite` come with it.

**Text that enters the command line by another way.** Nine assignments set the box. `SWV.axaml.cs:2674` and `2695` put the person's own prompt back after an edit proposal, `4609` recalls history, and `4744` restores a failed command. None carries a model's words. A source check lists every assignment, and is red when a new one has no entry in the list.

**One of them can start a run by accident.** A command whose outcome is *not succeeded* is put back into the command line (`SWV.axaml.cs:4738-4748`). If `/solve confirm` on a void review answered *not succeeded*, the text would stand there again, the review would now be current, and the next Enter would start the run. So a `/solve confirm` that opens the review answers **succeeded, nothing started**, and an approval is never put back (T-09).

## 7. Contracts

### 7.1 Parts and where they live

| Part | Where | What it does |
|---|---|---|
| `SolveSetupDraft` and its values | Core, `StudioContracts.cs`; bounds in `StudioRecords.CheckStore` | Section 5 |
| `SolveSetupTables` | new, `src/CfdWorkbench.Analysis/Studio/` | The option tables of B5 as rows: required answers, default, rule, source, refusal |
| `SolveSetupDialogue` | same folder | Pure functions: `Open`, `ReadLine`, `Answer`, `AcceptAllSuggested`, `Reopen`, `View`. Draft and facts in, new draft and view out. No clock, no disk, no model |
| `SetupLine` | same folder | The fixed reader of a line, `Stage`, and the writer of a line |
| `SolveReview` | same folder | The rows, the plan and the stamp (7.2) |
| `SolveTimeEstimate` | Core, exists | Gains `ShortestMinutes` 102, `LongestMinutes` 143 and `FinishBy(now, endOfRunInProgress, points)`: the slow end, rounded up to the half hour. Today the range is a comment (lines 7-9). `Finish` (line 18) goes |
| `SolveSetupPanel` | new, `src/CfdWorkbench.Desktop/Studio/` | Draws the view. Holds no rule |
| `SWV.Setup.cs` | new part of the view | Joins panel, session and start gate |

**What is reused.** The number and unit patterns of the reader (`Orch:189-202`) move to `SetupLine`, and `AnswerSimReq` calls them there. `StudioSimReqDraft` and `Step` stay: the dialogue hands a complete draft to them, and they make the `SimReq` document as today. So the console, which uses `StartSimReqGrill` and `AnswerSimReq` (`StudioSolveConsole.cs:96-114`), keeps its behaviour, and one compiler makes the document. For a sweep the document holds the first speed as the template, as today, because `SimReq` takes 1 to 3 points (`SimReqParser.cs:618`).

**Facts the dialogue is given:** the brief with its tags, the wing, the Live GPU state, the stored solver check with its time, the last completed run on this computer, the end of a run in progress, free disk, and the offers of the assistant. Each is a value or *not recorded*. The dialogue cannot fetch one, so opening it starts no process (AC-9.44).

### 7.2 The stamp: is the review current?

`ReviewStamp` is a hash over: the answers of the draft, the wing's accepted id and surface hash, the newest brief version id, the verdict and time of the stored solver check, the row at *Run on*, and the found angles. The clock is not in it, so a finish time that moves does not void the review. *A run is in progress* and the disk are checked at the act as conditions.

The review holds the stamp it was drawn from. A change behind it gives another stamp, and the panel shows *void* with the first difference as the cause.

### 7.3 One start gate

Today three callers reach `ConfirmSimReqSetupAsync`: the typed confirm, the word `y`, and the button (`SWV.axaml.cs:962`, `3067`, `3614`). Afterwards the method is private behind one function:

```csharp
Task<StudioCommandOutcome> StartReviewedAsync(ReviewStamp shown, StartAct act);   // act: Button | TypedConfirm
```

1. Refuse if the panel is not on a current review, if `act` is `TypedConfirm` and the row bills, or if the typed line had a flag or stood among other lines.
2. Calculate the stamp again. If it differs from `shown`, start nothing and name the difference.
3. Refuse if a run is in progress, or the disk is short.
4. Make the substrate. It can refuse too.
5. In one write: add the confirmed `SimReq` version, remove the draft.
6. Start **the plan that the review holds**. It is not built again, so the angles that run are the angles that were shown (AC-9.34).

Today the confirmed version is stored before the substrate is made (`SWV.axaml.cs:5387-5388`), so a refusal there leaves a confirmed setup that never ran. Steps 4 and 5 change that order.

A started sweep has no `SimReq` version, because the document takes 3 points at most. Its confirmed record is the study beside the run folders, as today (`SWV.Sweep.cs:76-104`). See section 13, F-2.

`/solve resume` stays its own path (`SWV.Sweep.cs:46-60`), with two conditions in front: it is the only line, and the row does not bill.

### 7.4 What enters the stream, the turns and the request

- A typed `/solve` line is recorded as `/solve` and nothing more, in the stream, the turn, the decision and the audit entry. Today the text goes to all of them (`SWV.axaml.cs:967` on; `RecordDecision`, `SWV.Session.cs:262-284`). A refused `/solve` line follows the same rule.
- The recall within a session stays in memory (`SWV.axaml.cs:4724`). It is made new whenever another project is opened, also when neither project has a Studio record. Today it is made new only if the session id or the last turn differs (`SWV.Session.cs:92-118`), so between two projects with no Studio record it stays.
- `PriorContext` (`SWV.Session.cs:120-129`) feeds earlier commands to the council. It leaves out every turn that starts with `/solve`, and `ExtractCouncilPriorContext` does not read `SetupDraft`.

## 8. Patterns

| Pattern | Where | Why this one |
|---|---|---|
| **Decision table** | `SolveSetupTables` | Rule 3 defines the columns. AC-9.6 can then compare the questions asked with the rows. Two users: `/solve` now, the Azure dialogues later. The build makes only what `/solve` needs, with no plug-in interface |
| **Functional core, imperative shell** | `SolveSetupDialogue`, and the view around it | Every rule is tested without a window |
| **Optimistic concurrency** (a version compared at the act) | `ReviewStamp` | A wing edit, a solver check or a run can happen behind the review. A lock would stop the person from editing |
| **Single gateway** | `StartReviewedAsync`, `StageCommand` | One place for the rule that protects hours of solving, and one for the rule on words of others |
| **Aggregate root write** | `RecordSetupDraft` | One write, checked and hashed whole |

**Not used:** a wizard framework, an event log of answers, a second draft for the sweep (`PendingSweep`, `SWV.Sweep.cs:19-21`, goes: the draft holds it), a settings store for *Run on*.

## 9. What can go wrong

| Failure | Disposition | How | Signal | Test |
|---|---|---|---|---|
| The review changes between the look and the act | prevent | The stamp is compared at the act | `studio.setup.start` refused, `STU-SETUP-VOID` | AC-9.35 |
| Enter pressed twice at the last question | prevent | The focus does not go to the start button; an approval is not put back into the box | none | AC-9.33, T-09 |
| *Start simulation* pressed twice | prevent | The panel leaves the review at the first act; the busy check of today stays | `STU-SOLVE-BUSY` | T-10 |
| The substrate refuses after the act | recover | The draft stays, no confirmed version is stored | refused, with its code | T-08 |
| The write of step 5 fails after the substrate is made | detect | Nothing starts; the draft stays; the reason is shown. An empty run folder can remain, and the retention rule takes it later | refused, with its code | T-08 |
| The angle search ends after an answer changed | prevent | A result with an old stamp is dropped | none | T-10 |
| The angle search is slow with 12 speeds | degrade | *Finding the angle* on the review; the window stays usable. About 12 s is *Inferred* from one second for each point | duration of `studio.setup.review` | T-10 |
| The draft vanishes when another part writes the record | prevent | `with` at the five places | none: it would be silent | T-06 |
| An older build opens the file | accept | It refuses and changes nothing. Residual: that computer cannot open the project until it is updated or the draft is gone | `DOC-UNSUPPORTED-FIELD` | T-07 |
| A range is read as its last number | prevent | The range pattern comes before the list pattern | none | T-02 |
| A model's value reads as the person's | prevent | `StagedFrom` has no default; parts are compared with the message | `studio.stage` trimmed | T-03, AC-9.36 |
| A model stages an approval | prevent | Step 1 of section 6 | `STU-STAGE-APPROVAL` | AC-9.20 |
| An answer reaches a turn, a log or a request | prevent | `/solve` is recorded as one word; request builders skip it | none: it would be silent | AC-9.23, AC-9.37 |
| Free disk cannot be read | degrade | *Disk: needs about 12.4 GB; free space not recorded.* The start is unavailable, as the sweep queue refuses today (`StudioStudy.cs:612`) | `STU-STUDY-DISK` | T-05 |
| Midnight or a clock change during the setup | accept | The finish is calculated when shown. A clock change can move it by one hour | none | AC-9.52 |

**Trust boundaries.** The reply of a model enters at `StageFromAssistant` as typed values, is compared with the person's words, and has no way to an act. The project file is input from others: `CheckStore` bounds every member, and no stored text is run or joined into a command. A draft in a file that somebody sent is only answers: the review shows each with its source, and the start stays an act of the person at the screen.

**Personal data.** The rider's weight is in the project file, as it is today through the brief and the `sim-grill` turns. New: one place, removed by a start or *Discard*. It goes to no provider and into no telemetry. *Given to:* anyone who gets the file; rule 5 of the specification says so. *Residual:* old files keep their `sim-grill` turns.

## 10. Telemetry

Through `AuthoringSession.RecordStudio` with the record that exists (`StudioContracts.cs:553`). **No event holds an answer.**

| Question | Event | Fields |
|---|---|---|
| How often is a setup opened, and which way? | `studio.setup.open` | outcome `new` or `kept`; kind `R1`, `R2`, `R3` |
| Which question takes long, or is refused? | `studio.setup.answer` | kind `Q1`..`Q5`; outcome `typed`, `chosen`, `accepted`, `refused`; time since the question was shown; code |
| Do reviews go void, and why? | `studio.setup.review` | outcome `current` or `void`; time to find the angles; number of speeds; code of the cause |
| How long from `/solve` to a run? Did it fail? | `studio.setup.start` | outcome `started` or `refused`; time since `studio.setup.open`; number of speeds; code |
| Are setups left? | `studio.setup.leave` | outcome `closed` or `discarded` |
| Is the staging rule at work? | `studio.stage` | outcome `kept`, `trimmed` or `refused`; code |

**The limit:** the session keeps its newest 256 events in memory (`AuthoringSession.cs:4302`). So these questions are answered for one session. A rate over weeks is **not recorded**, and no figure for it is given.

New codes, proposed: `STU-SETUP-OPEN`, `STU-SETUP-VOID`, `STU-SETUP-WORD`, `STU-SETUP-UNIT`, `STU-STAGE-APPROVAL`.

## 11. The build, in two rounds

**Round 1 (ST r3): it asks, keeps, shows, and starts only from the review.** The draft, the tables, the dialogue, the panel, the review, the stamp, the start gate, the approval rule in `StageCommand`, and the recording of `/solve` as one word. The full sweep form (`--speeds` with its step, `--hold` with its load) goes through the same review. The quick answer, `y` and the unseen confirm go. After it, no path starts a run around the review.

**Round 2 (ST r3b): words from elsewhere.** The free words after `/solve`, the range and `--hold weight`, the assistant's offers and *Ask the assistant*, the settings of a started run in a request, *Set up this speed again*, and the last run on this computer.

Round 1 is useful alone: the person gets the questions they asked for. Until round 2, `/solve 15 kn` is refused as today.

**Open between the rounds:** what a request says about a run that has *started* stays as it is today until round 2. Round 1 runs AC-9.39 and AC-9.41. If either is red, round 1 does not show the third sentence. No answer of an open draft leaves in either round (AC-9.23, round 1).

### 11.1 Which criterion runs where

| Round | Criteria | Count |
|---|---|---|
| **1** | AC-9.1 to 9.6, 9.8 to 9.18, 9.20, 9.22 to 9.35, 9.37, 9.39, 9.41, 9.43 to 9.45, 9.47 to 9.54, 9.56 | 47 |
| **2** | AC-9.7, 9.19, 9.21, 9.36, 9.38, 9.40, 9.42, 9.46, 9.55, 9.59, 9.60 | 11 |
| **Not run** | AC-9.57 and AC-9.58: no helper exists. The receipt lists them as **not run**, never as passed | 2 |

Four criteria have a part in round 2: AC-9.6 (the walk of `/solve 15 kn`), AC-9.10 (the assistant's offer, T-04), AC-9.45 (the row *Text that the setup cannot read*, which names *Ask the assistant*), and AC-9.20 (the place that carries a reply). The receipt of round 1 names these four parts as not run. AC-9.56 runs on a fake row that bills.

### 11.2 Old tests that change

Each changes in the same commit as the behaviour it pins. All are in round 1.

| Test lines | What they pin | Change |
|---|---|---|
| `StudioSolveTests.Setup.cs:27-29`, `57-99`, `134-136` | The four slots in the order speed, trim, depth, water; the quick answer fills all | The five questions, purpose first; no quick answer |
| `StudioSolveTests.cs:67-133`, `250`, `322`, `1032`, `1053`, `1126` | `y` starts; `n` closes; a typed confirm with no review starts; confirm with flags starts | Each starts nothing and shows the review; the start goes through the button |
| `StudioSolveTests.SbStudio.cs:416`, `458` | *Revise*, then confirm; `no` drops a sweep | *Change*; *Discard this setup* |
| `StudioDesktopTests.cs:1582`, `1592`, `2666` | The card, its chips and its button | The panel |
| `LiveGpuStudioDesktopTests.cs:205-213` | The values of Live GPU as the quick answer | The purpose *Check exactly what I see in Live GPU*, then values on offer |
| `RunsFolderChoiceTests.cs:274` | The runs folder on the card | The runs folder on the review |
| **Callers of the confirm method:** `StudioDesktopTests.cs:1287`, `1300`; `StudioSolveTests.cs:372`, `379`, `536`, `539`, `597`, `605`, `651`, `1160`; `StudioSolveTests.Setup.cs:167` | They call `ConfirmSimReqSetupAsync` directly | They go through a test helper that opens the review and presses the button. The method is private, so a missed one does not compile |

The last row is not in the list of the contract. It was found by search.

## 12. Test plan

Red first, each on the fakes that US-9 names. Pure rules in `CfdWorkbench.Analysis.Tests`, the record in `CfdWorkbench.Core.Tests`, the window in `CfdWorkbench.Desktop.Tests`. The 60 criteria are the main list and are not repeated here. These add to them or settle them.

**The first red check: `setup-bare-solve-asks-purpose-first`** (AC-9.1), in `StudioSolveTests.Setup.cs`. A checked wing, no draft, `/solve` alone. The one open question is *What do you want to learn?*. On `6ed518d9` it should be red, because the first question is the speed (`Orch:617`). *Inferred* from the code, not run. If it is green on the `main` of that day, the receipt says so.

**It shows that the purpose is missing. It does not show what the person met.** Two more red checks cover the two ways found today to a run with no question (section 13.2):

- `setup-second-confirm-starts-nothing`: a run started and ended; then `/solve confirm`. Expected: the panel opens, starts stay at 1.
- `setup-no-button-fills-every-answer`: from a bare `/solve`, no button answers every question: after *Accept all suggested* the purpose and the speeds are open.

| # | Check | Red when |
|---|---|---|
| **T-01** | The message of section 1, with the reply as answers, as a line with a step and 95 kg, and as a list of five speeds. All three give the same command line, byte for byte, and an empty draft. After Enter: Q2 with the range, then Q3 with 95 kg on offer, then Q4, Q5. The purpose is not asked | a step or 95 kg is in the line; *sweep* is lost; a sixth question appears |
| **T-02** | The reader on *15 to 25 knots*, *15-25 kn*, *15..25 kn*, *from 15 up to 25 knots*, *15 and 25 knots* | the first four do not give one range, or the last gives one. Red today: 25 only |
| **T-03** | A message with a range and a reply with 25 kn only | `/solve 25 kn` is staged |
| **T-04** | AC-9.10, the added case: the brief states no depth of its own, the assistant offers a depth that the message holds, and the row has no recommendation. *Accept all suggested* | the row is answered. It must stay open, with the offer in view |
| **T-05** | AC-9.12 has its disk figure: *needs about 12.4 GB* for 10, 17.5 and 25 kn in salt water at 22 °C, from `StudioStudyDisk` | another figure, or none. 3.8 GB for 10 and for 17.5 kn, and 4.8 GB for 25 kn, which takes the thinner first cell in that water (`StudioStudy.cs:596-599`; `StructuredWingMesh.cs:110-116`, `169`). Calculated by hand; the build confirms it |
| **T-06** | A planted draft, then each of the five places that build the record again | the draft is gone after one of them |
| **T-07** | A file with a draft is opened by the build of that day's `main` | the code is not `DOC-UNSUPPORTED-FIELD`, or one byte of the file changes. Also: a file of `main` opens in the new build with an equal content hash, and a draft-only project reopens there with an equal draft |
| **T-08** | The substrate refuses, then the write fails. **For a sweep,** three walks, each with one failed write: (a) the definition of the study, (b) its confirmed entry, (c) the removal of the draft | the draft is gone, a confirmed version is stored, or starts > 0. For a sweep: in any walk the draft is gone or starts > 0; after (a) or (b) the store reads a study; after (c) it reads none, or `/solve resume` does not go on with it or leaves the draft, or a second start with the same draft writes a second study or leaves the draft; with no failed write, the draft is still there or the store reads no study |
| **T-09** | `/solve confirm` on a void review, on a closed panel, and with a flag; then Enter | the command line holds the text again, or starts > 0 |
| **T-10** | *Start simulation* twice in one frame; an answer changed while the angle is searched | starts = 2; the old angle is shown |
| **T-11** | The five states of section 2.2, at 1024 × 700 and the default window, at 100 % and 200 % text. The start button, or the act in its place, is inside the pane before and after the body is scrolled to its end | its bounds leave the pane, the stream is below 120, or the body has no visible row |
| **T-12** | A stored `helper`, `host-vm` and a kind from a later build, with this computer as the only row | *Run on* reads *This computer*, or the start is available |
| **T-13** | The sentence of section 3 at the first question of an opening, and with *Ask the assistant*; the destination at the input line in each state | either is missing. In round 1 the third sentence may be absent, if AC-9.39 or AC-9.41 is red |
| **T-14** | The source check: every assignment to the command box and every call of `StageCommand` is in the list | a new one has no entry |
| **T-15** | AC-9.60, project B, twice: B with a Studio record, and A and B both without a saved one | a recalled line holds 13.7 or 91.3. **The app stays open: a restart does not count** |
| **T-16** | The console refuses each open form of section 1.3 with a code | it starts, or asks |

**Rounds:** T-01 to T-04 and T-16 run in round 2. T-05 to T-15 run in round 1; there T-15 types `13.7 kn` at Q2, because the free words after `/solve` come later, and T-14 grows with the entry of round 2.

**AC-9.45 settled against its rows.** Its header says *the other answers are unchanged*, and its rows at lines 269 and 271 open other questions. The check reads it so: **the refused value is not stored; an answer that the row names as opened is open, with its earlier value on offer; every other answer is equal, field by field.** So 400 kg opens Q2 and Q3, and water and depth stay. Water that refuses a speed opens Q2, and the water stays. Line 267 holds two inputs, `5 kn` and `31 kn`. They are two cases: one limit wrong and the other right must be red.

**The queued rows** of Rulings 385, 387, 388 and 397, and the Desktop check that converges the real council engine with cavitation rows (Ruling 402 D5), are in the Coordinator's notes for ST r3. They are not part of this slice, and the Coordinator places them.

## 13. Findings and residual risk

### 13.1 On the specification (returned, nothing decided)

| # | Finding | Fallback in this design |
|---|---|---|
| **F-1** | Table B5 has no row for a sweep whose step or load is open. R3 (line 545) needs both, and AC-9.6 (line 251) pins R3 to Q4 and Q5 | A fourth row, *R3 with an open part*: Q2 for the step, Q3 for the load, then Q4 and Q5. R3 itself is unchanged, so AC-9.6 stays true as written |
| **F-2** | Rule 5 (line 674) says that the draft becomes the confirmed `SimReq` version. For a sweep it cannot: the document takes 1 to 3 points | The study record is the confirmed setup of a sweep, as today |
| **F-3** | Rule 7 (line 689) does not say what a range is, or whether a choice without its number (*my weight*) may stand in the line | Section 1.2, points 3 and 4 |
| **F-4** | The review of B5 does not name the runs folder, which stands on today's card (`SWV.axaml`, `Stage2RunsFolderPanel`) | It stays, as a row beside the disk need. It is a setting of this computer, not an answer, and it is not in the draft |
| **F-5** | B5 does not say what `--arm` and a bare `--points 3` do in the dialogue | `--points 3` opens Q2 and offers three speeds. `--arm gpu` is refused with the reason that only the processor is connected; `--arm cpu` changes nothing |
| **F-6** | AC-9.45: the header against lines 269 and 271, and two inputs in line 267 | Section 12 |

### 13.2 The run with no questions

**The path of the reported session is not recorded** (Ruling 402 D6). These paths exist or existed. None is named as the cause.

| Path | State |
|---|---|
| With Live GPU on, `/solve` took its speed and angle as answers. Commit `17b098c9` brought it, and `0cd35ca3` removed it on 2026-12-29 (FR-196). The backlog row records a 6.0 kn run that was set up without being asked for the speed. Depth and water were still asked | Gone |
| The quick answer fills every open answer in one click (`SWV.axaml.cs:3605-3609`, `6126-6151`) | On `6ed518d9` |
| The answers of a started run stay in memory: `activeSimReqStep` is set to null only by the word *no* (`SWV.axaml.cs:3071`). So a later `/solve confirm` starts that setup again, with no question and no review (`959-965`, `5364-5371`) | On `6ed518d9`. Read, not run |

### 13.3 Residual

- **The heights at 200 % text** are not measured (T-11).
- **The words** are proposals until they stand in `DESIGN.md`.
- **The offer in the reply** depends on the contract after CN r2. If the contract cannot take an optional object, round 2 ships the entry with scripted replies only, and says so.
- **One estimate for every computer.** The 1 h 42 min to 2 h 23 min come from the project's own runs. Round 2 shows the last run of this computer beside them.
- **Round 1 is large:** 47 criteria. If it does not fit one round, the place to cut is AC-9.16's way back from *Solver setup* and AC-9.48 to 9.49. The start gate and the draft are not to be cut.

## Status and next action

| | |
|---|---|
| **Completed** | The seven items, contracts, failure modes, telemetry, the slicing and the test plan |
| **Remaining** | The reads: UX Researcher (sections 1 to 3), Data and Persistence (5), Privacy (3, 4), AI Systems (1, 6), Test Architect (11, 12) |
| **Best next action** | Answer F-1 and F-3 at the reads, then write the contract of ST r3 from sections 11 and 12 |

The author did not clear any of these lenses.

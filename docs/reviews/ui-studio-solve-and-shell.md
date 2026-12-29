---
id: ui-review-studio-solve-and-shell
title: "UI review - Studio, the /solve setup and the shell: usability, discovery and approachability"
type: doc
status: in-review
owner: "@timianmalloo"
phase: review
tags: [ui-review, ux, accessibility, studio, solve-setup, council, punchlist]
links:
  - { to: spec-cli-centric-cfd-studio, rel: documents }
  - { to: mockup-cli-centric-cfd-studio, rel: relates-to }
  - { to: design-language, rel: depends-on }
  - { to: forensic-review-rev3, rel: relates-to }
  - { to: forensic-review-rev3-backlog, rel: relates-to }
review-by: "2027-03-29"
summary: >-
  A source-based review of CFD Studio, the /solve setup and the shell at main 0eb9f4ef, grounded in one recorded
  session of the owner. Verdict BLOCK: the path from a brief to a 3D result has three dead ends, eight jobs have
  two or more homes, and two accessibility findings wait for a Narrator pass. The highest-leverage fix is that a
  Live GPU hand-off into the /solve setup answers no question. It ends in a 32-row punchlist.
---

# UI review: Studio, the `/solve` setup and the shell

*Produced by `/ui-design` in **review** mode, after forensic review rev3. Every finding carries location,
dimension, severity, evidence, fix and confidence. Severity: 4 Blocker, 3 Major, 2 Minor, 1 Nit.*

**Surfaces reviewed:** the activity rail, the Start view, Studio (stream, welcome card, setup card, Live GPU
strip, run strip, council cards), and the Run area as far as it serves a solve.
**Reviewed against:** `docs/specs/cli-centric-cfd-studio.md` Parts B and C, `DESIGN.md` (sections 4 and 14), the
archetype catalog section G.
**Reviewers:** UX Researcher / IA (UX veto), UX and Accessibility (accessibility hard veto), the Simplifier.
**Date:** 2026-12-29. **Mode:** review. **No production code changed.**

**What this review is not.** No screen was rendered. Nothing here is native proof. Every "Verified" means a line
of source or a recorded session turn was read. The native proof rows in section 9 are all open.

## 1. Verdict

> **BLOCK.** The owner could not get from a brief to an OpenFOAM run in the one session on record, and the
> reasons are in the structure, not the styling.
>
> **Highest-leverage change:** in the `/solve` setup, a Live GPU hand-off answers nothing: every question is still
> asked, and the slider values stay as a one-click quick answer checked against the brief (UI-01). It is a small change and it removes the
> regression the owner reported.

| | count |
|---|---|
| Blockers (severity 4, or accessibility at 3 or more) | 4 |
| Majors | 12 |
| Minors | 12 |
| Nits | 4 |

**UX-specification veto:** BLOCK. Clears when a drawn `/solve` flow covers the hand-off, a missing solver, a
failed point, a long run, a closed window and a stale foil; the council's no-pick path names its binding limit and never promotes from a "review" action; and
each duplicated job has one named primary home.

**Accessibility veto:** BLOCK, on two findings that are **Inferred** from source (UI-05, UI-06). Clears when a
Narrator trace shows the banner, busy-phase, receipt and run-end announcements, and a keyboard-only pass takes the
setup card from its first question to Confirm without focus leaving the card. The author of this review does not
clear it.

## 2. Direction, in words

The design language exists (`DESIGN.md`) and this review does not reopen it. The direction below is what the
findings are judged against.

| | |
|---|---|
| **Who** | One expert: a foil designer and rider. Not a CFD specialist. Arrives with a shape in mind and a question about it |
| **Job** | "Tell me whether this wing does what I want, before I build it" |
| **Emotional state** | Curious and impatient at the start; anxious once a two-hour run is in progress |
| **Archetype** | Section G: a G1 shape editor that feeds a guarded G5 flow (assumptions, run, reveal). Studio is built as G6, a command terminal with a G2 render pane |
| **Three adjectives and their opposites** | *Plain* (not jargon-led). *Guarded* (not permissive: a two-hour action is confirmed against the brief). *Continuous* (not scattered: one place holds the state of a run) |
| **Named references** | Rhino's command line: options appear in the prompt as clickable words, so a typed interface is still discoverable. Ansys Discovery: an explicit switch from a live "explore" view to a "refine" solve, with the difference in fidelity stated at the switch. Both are from general knowledge, not established from source in this review (Inferred) |
| **Anti-goals** | A chat that hides state in a scrolling transcript. A setup that looks like an interrogation and is a form. Numbers without a tier beside them |
| **Constraints** | Avalonia on Windows x64 and ARM64; the owner's panel runs at 200 % scale; WCAG 2.2 AA is adopted |

**Triggered standards.** UI-T1 fires: an expert working with quantities. UI-T3 fires: Studio and the council front
models. UI-T4 fires: a native Avalonia client; medium `native-desktop`, platform `windows`, framework `avalonia`,
accessibility API UI Automation; the distribution channel was not established (Flagged). UI-T2 does not fire:
`Desktop/Assets` holds an icon and an example foil, no generated imagery.

**Archetype check.** Reading is parallel; entering is serial. A solve setup is serial entry with a costly commit,
and its state must stay visible. Today the setup card lives inside the scrolling stream (`CliBufferStack`), so it
scrolls away with the transcript. That is the archetype defect (UI-07), and it is why the fix is a pinned panel,
not better chat copy.

## 3. Measurements

| metric | value | note |
|---|---|---|
| Rail destinations | 11 | Studio, AI Notebook (hidden), Setup, CAD, Analysis, Experiment, Run, Results, Export, Solver, Settings |
| Studio: declared buttons / sliders / text boxes / named controls | 80 / 5 / 6 / 235 | one view, 1,327 lines of XAML; 11,646 lines of code over 9 partial files |
| Studio: cards, banners, strips | 19 | counted by name |
| Slash commands in the palette | at least 44 | `StudioWorkspaceView.axaml.cs:60-125` |
| Slash verbs that have a button | 3 | `/seed wingfoil-race`, `/seed surf`, `/grill` |
| Jobs with two or more homes | 8 | the brief has 4; see section 6 |
| Questions in the `/solve` setup | 4 at most | speed, trim, depth, water; 2 when Live GPU hands off |
| Settings defaulted without a question | 4 groups | mesh, y+ target, convergence limits, cores and time |
| User actions from brief to a 3D result | about 12 to 14 | two long waits: council 218 to 610 s (measured), about 2 h for each point |
| Dead ends on that path | 3 | solver not ready at confirm (a refusal with no action); a mesh failure; a closed window, which stops the run |
| Declared type sizes / colour tokens | not counted reliably | the lint is clean; a token count needs the theme dictionaries read, not grep |
| Raw colours or font sizes in XAML | 0 | `xaml-token-lint.py` clean |
| `design-lint.py --strict` | pass | |
| `ui-craft-gate.py` | **scanned nothing** | it reads web file types only; this is not a pass |
| Weakest contrast pair, from tokens | about 2.98:1 | control line `#788d87` on `#e8edeb`; the floor is 3:1; computed, not rendered |
| Window minimum | 1024 × 700 | a 1920 × 1200 panel at 200 % offers 960 × 600 (panel size Flagged) |
| Interactive tags / accessible names | 555 / 513 | an upper bound of 92 %: the 513 includes some non-interactive elements |

## 4. Findings

Structure first, then states, then accessibility, then craft. "FR" links are rows in the rev3 backlog.

| id | location | dimension | sev | evidence | fix | confidence |
|---|---|---|---|---|---|---|
| UI-01 | `StudioWorkspaceView.LiveGpu.cs:1158-1163`; `StudioOrchestrator.cs:485-486, 617-627` | flow, AI interaction | 4 | The verify button sends `/solve --points {speed}kn@{angle}deg`. The setup tags the slider values `@stated` and asks depth first. Recorded: 6.0 kn at 2.8° for a 10 to 25 kn brief | A hand-off answers nothing. Every question appears; the Live GPU values stay as the one-click quick answer, with any conflict with the brief named. FR-196 | Verified |
| UI-02 | `StudioOrchestrator.cs:613-681`; `StudioWorkspaceView.axaml.cs:6275-6316`; `StudioWorkspaceView.axaml:339` | flow | 4 | The setup fills four slots and never asks what the run is for. "3-point wingfoil polar · 12, 16, 20 kn" carries no "about 6 h". The spec's second question, the compute budget, is never asked. The card says "INTERACTIVE GRILLING" | The question tree in section 7. Cost and finish time on every option. FR-207 | Verified |
| UI-03 | `StudioWorkspaceView.Wing.cs:1373`; `WingBriefCompiler.cs:108`; `.axaml.cs:6374-6377` | flow, AI interaction | 3 | "Brief water temperature 22 C. Screening uses the fixed seawater model above." The app tells the owner it ignored the brief. The physical effect is under 1 % of the cavitation number (Inferred). The plain `/solve` water options have no "from your brief" row | Screen at the brief's water, or name the water on each veto. Lead the water question with the brief's value. FR-199 | Verified |
| UI-04 | `StudioWorkspaceView.Wing.cs:203-236`; `CouncilConvergenceCard.cs:637-646`; `StudioCopy.cs:598-599` | flow, AI states | 3 | On no pick, the primary action "Load closest candidate into 3D view — Load geometry for review only" promotes a revision. The relaxation offered is 12 % more area whatever limit binds. Three runs, 1,353 s, ended the same way, and the owner took the promoting action | A preview that does not promote (FR-205). Name the binding limit in plain words and offer the relaxation that matches it | Verified |
| UI-05 | `Studio/`, `Run/`, `Results/` | accessibility | 3, Blocker | No `LiveSetting`, `LiveRegionAnnouncer` or `Announce(` in these folders; 64 uses elsewhere. Receipts, banners and run end are status messages (SC 4.1.3). A relay through the status strip is not ruled out | Mark banners, the busy phase and receipts as polite regions, errors as assertive. Prove with Narrator | Inferred |
| UI-06 | `StudioWorkspaceView.axaml.cs:6208, 6251` | accessibility | 3, Blocker | Both setup panels call `Children.Clear()` and rebuild every button on each answer, so the focused button is destroyed (SC 2.4.3) | After a rebuild, focus the first choice of the new question, or Confirm when ready. Add number keys | Inferred |
| UI-07 | `StudioWorkspaceView.axaml:222-250, 333` | archetype | 3 | Studio is "38% CLI stream, 62% single-focus visual canvas". The setup card sits inside the stream and scrolls away | Keep chat for the brief and for edits. Give setup, run and decision a pinned panel outside the stream | Verified structure; fit Inferred |
| UI-08 | `StudioWorkspaceView.axaml:841-843, 934-938` | findability | 3 | `/solve`, `/wing council`, `/analyze`, `/verdict` and `/compare` have no button. The only solve button sits in the Live GPU strip, hidden until Live Flow is on. "Run Polar Sweep →" opens the local sweep, not OpenFOAM | A persistent "Solve in 3D (OpenFOAM)" action in the viewer toolbar. A "Design council" action on the brief card. Rename the sweep button "Local polar sweep" | Verified |
| UI-09 | `StudioCopy.cs:113-117, 163`; `StudioWorkspaceView.axaml.cs:5392-5401` | flow | 3 | Solver readiness is checked after the setup is confirmed. The refusal says "Open Solver setup to check it, then press Run again", which is Run-area wording, with no button | Check the solver when `/solve` opens. Put an action button on every refusal. FR-213 | Verified |
| UI-10 | `MainWindow.axaml.cs:450-454`; `StudioCopy.cs:131` | flow, feedback | 3 | Closing the window stops the run. Up to three points means about six hours with the window open, and the start receipt does not say so | Say "keep the app open until about HH:MM" at confirm. Detach and resume is FR-197 | Verified |
| UI-11 | `ActivityRail.axaml:13-131` | IA | 3 | One rail mixes Studio with eight manual stages that Studio repeats. The Studio badge shows a shortcut where the others show a state. The prerequisites sit at the bottom as "Not set up" and "No key" | Group the rail: Studio, Manual (collapsed), Prerequisites. Show readiness in Studio's header | Verified |
| UI-12 | `StudioWorkspaceView.axaml:185-219`; `.axaml.cs:584-597` | feedback | 3 | The run strip has iteration, elapsed, residual drop, Cl, Cd, y+ and Stop. It has no maximum iteration, no remaining time, no phase and no state for non-finite forces | One run-status component: phase, iteration of maximum, elapsed, remaining as a range or "Not recorded", "keep this foil open", Stop. FR-215 | Verified |
| UI-13 | `CouncilConvergenceCard.cs:202`; `CouncilComputeBarrier.cs:144, 150-162` | numerics | 3 | "cavitation margin -1.0028 1 below the limit of 0 1": the unit `"1"` is printed, four decimals on a screening proxy, an ASCII minus, "limit" for a required minimum | No unit for a dimensionless value and three significant figures (FR-220); then a true minus and "needs at least" | Verified |
| UI-14 | `StudioCopy.cs:139` | numerics | 3 | "lift coefficient 0.0000, drag coefficient 0.00000" with no band, while Run holds the iteration half-bands | Print the band beside each coefficient and the grid note where one applies | Verified |
| UI-15 | `StudioCopy.cs:131`; `StudioOrchestrator.cs:672`; `StudioSolvePlan.cs:36` | copy | 3 | Five strings say "about two hours"; the constant is 90 minutes | One source for every time string. FR-215 | Verified |
| UI-16 | `StudioWorkspaceView.LiveGpu.cs:854`; `LiveGpuContracts.cs:11` | numerics, honesty | 3 | The Live GPU status line prints Cl and Cd to three and four decimals. The label is "transient voxel preview"; it never says qualitative | Label the view qualitative. Show the steady estimate as the number and the lattice field as the picture. FR-206 | Verified |
| UI-17 | `Run/RunWorkspaceView.axaml` | states | 2 | `DESIGN.md:246` specifies residual and force histories, gate bars and resource meters. The view has text cells and one caption line of progress | Reuse the Studio live curves in Run, or correct the design row | Verified |
| UI-18 | `StudioWorkspaceView.axaml.cs:2018-2020`; `.Wing.cs:1870-1871` | feedback | 2 | Under reduced motion the bar is fixed at 50, which reads as half done. The council bar starts at 25 | Hide the bar when progress is unknown; show phase and elapsed. Council: completed stages over four | Verified |
| UI-19 | `WorkbenchController.cs:371` | feedback | 2 | The close guard covers unsaved work and a solve, not a council run that is billed and ten minutes long | Add council and evaluation in flight to the guard | Inferred |
| UI-20 | `CfdCasePipelineService.cs:249, 459` | copy | 2 | "Meshing exited with code N." and "Solver exited with code N." | Say what did not happen and where to look. Copy row 7 | Verified |
| UI-21 | `StudioCopy.cs:371, 461-462`; `StudioWorkspaceView.axaml:47` | approachability | 2 | "Earlier setup · P3–P5 out of date", "0 of 5 proof gates settled", "Tier-2 Pareto screening", "Slice η", "y+ 95th percentile" | Rider words first; the term in a tooltip with the existing explain button | Verified |
| UI-22 | `Panes/StartView.axaml:46-89`; `StudioWorkspaceView.axaml:252-273` | discovery | 2 | Start offers four ways to make a foil. None mentions simulation, the key or the solver. The Studio welcome is three raw commands | A three-line first-run strip: Describe, Design, Solve, each with its readiness | Verified |
| UI-23 | `StudioWorkspaceView.axaml:373-376`; `.axaml.cs:6130-6155` | AI interaction | 2 | A quick-answer button fills every remaining slot in one click with no reasons shown | Replace it with "Accept all recommended", enabled only on the review step | Verified |
| UI-24 | `StudioWorkspaceView.axaml:377-382`; `Styles.axaml:240, 466` | accessibility, craft | 2 | "Confirm & start solve" starts hours of work at a 24 px minimum height; `DESIGN.md:268` says primary actions are at least 44. The focus ring has no gap and is the primary colour | Primary at control height or more. A 1 px gap on the focus adorner | Verified |
| UI-25 | `StudioWorkspaceView.axaml.cs:595-597`; `StudioWorkspaceView.axaml:210, 376` | numerics | 2 | "y+ p95 pending" becomes "y+ max {v}": the quantity changes name. "22 C" has no degree sign | One label; "°C" | Verified |
| UI-26 | `Styles.axaml:275-276, 486`; `ActivityRail.axaml:19` | native | 2 | The window minimum may exceed the owner's panel at 200 %. Badges are 11 px with ellipsis | Check the minimum on the real panel. Let badges wrap | Verified; panel Flagged |
| UI-27 | `StudioWorkspaceView.axaml` slider 4 to 45 kn; setup 6 to 25 kn; water 0 to 24.5 °C; Experiment "ITTC 0–50 °C" | approachability | 2 | Four different envelopes for the same quantities | One envelope, stated once, read by every control | Verified |
| UI-28 | `Run/RunWorkspaceView.axaml:16-46, 90-194` | craft | 1 | A nine-button header with one primary; four identical bordered cards; six equal "Not recorded" cells | Group the header by job. Collapse cells that have nothing to show | Verified |
| UI-29 | `Styles.axaml:113-115`; `StudioWorkspaceView.axaml.cs:6223` | accessibility | 1 | In high contrast, danger and primary share one colour. The current setup slot is marked by " ◀", and that glyph is copied into the accessible name | An icon or word for errors in high contrast. Name the chip "current question" | Verified |
| UI-30 | `DESIGN.md:233`; `StudioFlowViewportControl.cs:62` | craft | 1 | The design row says "cividis legend"; the build uses batlow and vik | Correct the row. The colormap itself passes: no jet or turbo | Verified |
| UI-31 | `RunWorkspaceView.axaml:39, 205-210` | copy | 1 | "Open Area 6 Results for…"; "deterministic offline diagnostics and typed case-diff validation" | "Open Results for…"; "Why did this run fail?" | Verified |
| UI-32 | the whole surface | measurement | 2 | No screen capture and no craft measurement of the built XAML exists, so this review could not look at a pixel | A headless capture per area and state from the Desktop harness | Verified |

## 5. State matrix

| surface | empty | loading and long run | error | partial or stale | success | overflow |
|---|---|---|---|---|---|---|
| Studio | present: welcome card, empty viewport title | present with defects (UI-12, UI-18): busy card with phase, elapsed, Cancel, Skip seat; run strip | present, generic: error banner and Retry | present: stale banner, setup-stale band, offline banner | present, no uncertainty (UI-14) | present: scroll and wrap |
| Run | present: empty queue, "Not recorded" cells | text only; no bar, no remaining time | present: refusal banner, gate failures list | present: screen-only banner | present: converged banner | long names unproven |
| Results | per-layer "Unavailable"; no whole-view empty found | not found by name | replay failure banner | stale band not found (Flagged) | provenance cells | not read |
| Solver setup | present | text only | not found by name (Flagged) | resumed banner | header badge | not read |

**AI states.** Designed: consent, refusal, degraded quorum, single-model and offline fallback, stale packet,
uncited finding, "Generated content can be wrong". The usage meter gives request and token caps with no currency.
**No pick has actions, but its primary one misleads** (UI-04).

## 6. Jobs with two or more homes

| job | homes | count | primary should be |
|---|---|---|---|
| Brief | Studio prompt and its question card; `/wing brief`, a second brief model; Notebook; Setup | 4 | Studio, with one brief model |
| Seed a wing | Start cards; `/seed`; "Seed wing from brief"; Setup "Seed design"; `/wing promote` | 5 | Studio |
| Edit geometry | `/edit` and `/tweak`; CAD | 2 | the split is sound; say so in the product |
| Local analysis | `/analyze` and Verdict; Analysis; Setup "Evaluate in Analysis" | 3 | Studio |
| Sweep | `/solve sweep` (OpenFOAM); Experiment (local) | 2 solvers, one word | rename one |
| OpenFOAM run | Studio `/solve`; the Run area; mutually exclusive | 2 | Studio; Run becomes history and diagnostics |
| Run monitoring | Studio run strip; Run "Residuals & force coefficients" | 2 | Studio |
| Results | Studio flow, table, verdict; Results; ParaView | 3 | Studio for the decision, Results for depth |

## 7. The `/solve` setup the owner asked for

Five questions and one review. Each recommended answer comes from the brief and shows its reason. This is a
wireframe in words for `/specify`; it is not a built or mocked surface.

- **Preflight, not a question.** One line: "Solver ready · wing r37 · brief: {rider load}, 10–25 kn, salt 22 °C". If the
  solver is not ready, one "Set up solver" button; the draft is kept.
- **Q1. What do you want to learn?** This sets the defaults for Q2 and Q3.
  - "Does it carry me at cruise?" Recommended for a first run. One point, about 2 h.
  - "Will it cavitate at top speed?" 25 kn.
  - "Is there margin at low speed?" 10 kn.
  - "The whole envelope." 10, 17.5 and 25 kn, about 6 h.
  - "Check exactly what I see in Live GPU." Offered only on a hand-off.
- **Q2. Which points?** Pre-selected from Q1. Every option shows hours and a finish time. A value outside the
  brief is named: "6 kn is below your 10 kn minimum."
- **Q3. Hold your weight, or a fixed angle?** Recommended: hold the brief's rider load. Reason: "at a fixed angle the lift will not
  equal your weight, so the drag and cavitation numbers are not the ones you ride at." Offer a fixed angle only
  for a like-for-like comparison. Keep the existing caveat that the simulation's own lift will differ.
- **Q4. Water?** Recommended: "Salt, 22 °C, from your brief." Reason: it is the water you ride in; warmer water
  cavitates slightly sooner. Until FR-199 is fixed, say that the council screened at 15 °C.
- **Q5. Depth?** Recommended: the brief's depth, else 45 cm. Reason: depth sets the pressure that cavitation is
  judged against. "Unknown" skips the depth-referenced check.
- **Review.** Mesh, cores, total time, "keep the app open until HH:MM", what happens when a point fails. Then
  Start, with what follows. Mesh density becomes a question only when the engine has more than one level; today
  it has one (`StudioOrchestrator.cs:665`).

**The hand-off rule.** A slot counts as answered only by a user act inside the card. Values from Live GPU arrive
as the quick answer on offer, labelled with their source. The tag is not `@stated`.

## 8. Copy fixes

| # | location | before | after |
|---|---|---|---|
| 1 | `CouncilConvergenceCard.cs:202` | "critical speed 13.8069 kn below the limit of 17.5 kn" | "Critical speed 13.8 kn. It needs at least 17.5 kn (3.7 kn short)." |
| 2 | same | "cavitation margin -1.0028 1 below the limit of 0 1" | "Cavitation margin −1.00 (no unit). It must be above 0." |
| 3 | `StudioCopy.cs:599` | "Every candidate has a blocking issue, so there is no council pick. The offline baseline is shown for comparison." | "No design passed every check. Closest: {name}, {shortfall}. Next: lower the top-speed target in the brief, or run /wing strategize." |
| 4 | `StudioCopy.cs:131` | "Each point takes about two hours on 16 processor cores. Type /solve stop to cancel." | "Each point takes about {derived} on 16 processor cores. Keep this foil open; closing it stops the run. Type /solve stop to cancel." |
| 5 | `StudioWorkspaceView.axaml:339` | "STAGE 2 · SIMULATION SETUP (INTERACTIVE GRILLING)" | "STEP 2 · SIMULATION SETUP · 5 QUESTIONS" |
| 6 | `StudioWorkspaceView.Wing.cs:1373` | "Brief water temperature 22 C. Screening uses the fixed seawater model above." | "Your brief says 22 °C. This screening always uses salt water at 15 °C, so it does not show warm-water effects. /solve uses your water." |
| 7 | `CfdCasePipelineService.cs:249` | "Meshing exited with code N." | "The mesh could not be built (mesher code N), so nothing was solved. Open the Run area and choose Explain this failure." |
| 8 | `StudioWorkspaceView.axaml:143` | "An error occurred while updating Studio diagnostics. Select Retry to recover." | "The flow view could not be updated. Your wing is unchanged. Select Retry." |
| 9 | `RunCopy.cs:43` | "Advisory comparison: use the solver-time CLI report for calibrated timings on the matching machine and workload." | "Times are estimates. This computer's measured time appears below after its first run." |
| 10 | `RunWorkspaceView.axaml:205, 210` | "Failure diagnostics & case diff (offline)" | "Why did this run fail?" |
| 11 | `RunWorkspaceView.axaml:181` | "Half-bands U_I: Not recorded" | "Iteration band (± on CL and CD): Not recorded" |
| 12 | `StudioCopy.cs:548` | "No candidate passed all Tier-2 screening guards within this budget; adjust brief targets or increase --budget." | "No candidate passed every screening check. Lower a target in the brief, or search longer: /wing goal-seek --budget {n}." |
| 13 | `StudioCopy.cs:371` | "Earlier setup · P3–P5 out of date" | "These results are from an earlier setup" |
| 14 | `StudioCopy.cs:140` | "{label}: {state}. There is no result to use." | "{label}: {state}. There is no result. The Run area shows why." |
| 15 | `StudioCopy.cs:37` | "ACTION REQUIRED — CONFIRM SEND TO CALL MODEL" | "CONFIRM BEFORE SENDING TO {model}" |
| 16 | `RunWorkspaceView.axaml:39` | "Open Area 6 Results for…" | "Open Results for…" |

These are proposals. None is in `DESIGN.md`'s copy record yet; an implementing change adds its row there first
and quotes it.

## 9. Native proof rows

| row | state | what would verify it |
|---|---|---|
| Platform conventions (menus, mnemonics) | open | trace the menu bar; it is not in `MainWindow.axaml` |
| Keyboard traversal, focus ring | open | a keyboard-only pass over Studio, Run and Results |
| Accessibility tree and Narrator output | open | Accessibility Insights and a Narrator trace |
| Light, dark, high contrast | source only: three dictionaries exist | a rendered check in each |
| DPI and windowing at 200 % | open | the owner's panel, at the minimum size |
| Large-list responsiveness | open | the stream with several hundred turns |
| OS integration, distribution trust | open | the distribution channel is not established |
| Reduced motion for the Live GPU canvas | open | not read |

## 10. The punchlist

Ranked. "FR" is the backlog row that carries the acceptance criterion.

**Must fix: the path to a run**

| # | fix | finding | FR | size |
|---|---|---|---|---|
| 1 | **A Live GPU hand-off answers nothing: every setup question still appears, and its values stay as a quick answer** | UI-01 | FR-196 | small |
| 2 | "Load closest candidate" previews and does not promote | UI-04 | FR-205 | small |
| 3 | No "1" unit and three significant figures in receipts; then a true minus and "needs at least" wording | UI-13 | FR-220 | small |
| 4 | Check the solver when `/solve` opens; an action button on every refusal | UI-09 | FR-213 | small |
| 5 | A persistent "Solve in 3D (OpenFOAM)" action in the viewer toolbar | UI-08 | none yet | small |
| 6 | The start receipt says the finish time and "keep the app open" | UI-10, UI-15 | FR-215 | small |
| 7 | Lead the water question with the brief's value; name the water on each cavitation veto | UI-03 | FR-199 | small |
| 8 | A Narrator and keyboard pass on Studio, Run and Results; fix what it confirms | UI-05, UI-06 | FR-230 | medium |
| 9 | On no pick, name the binding limit and offer the relaxation that matches it | UI-04 | none yet | medium |
| 10 | The purpose-first setup of section 7, specified then built | UI-02 | FR-207 | large |

**Should fix next: confidence during a run**

| # | fix | finding | FR | size |
|---|---|---|---|---|
| 11 | One run-status component shared by Studio, Run and the status strip | UI-12, UI-17, UI-18 | FR-215 | medium |
| 12 | Label Live GPU qualitative; number from the steady estimate | UI-16 | FR-206 | small |
| 13 | The iteration band beside Cl and Cd in every receipt | UI-14 | none yet | small |
| 14 | A pinned setup, run and decision panel outside the stream | UI-07 | FR-207 | large |
| 15 | Mesh and solver failures say what did not happen and where to look | UI-20 | FR-216 | small |
| 16 | The council run joins the close guard | UI-19 | none yet | small |
| 17 | "Confirm & start solve" at full control height; a gap on the focus ring | UI-24 | none yet | small |
| 18 | Rename the local sweep button; one word for one solver | UI-08 | none yet | small |
| 19 | A "Design council" action on the brief card | UI-08 | none yet | small |
| 20 | Replace the quick-answer button with "Accept all recommended" on the review step | UI-23 | FR-207 | small |

**Worth doing: approachability**

| # | fix | finding | FR | size |
|---|---|---|---|---|
| 21 | Group the rail: Studio, Manual, Prerequisites; readiness in Studio's header | UI-11 | none yet | medium |
| 22 | A first-run strip: Describe, Design, Solve, each with its readiness | UI-22 | none yet | medium |
| 23 | Rider words first; terms in a tooltip with the explain button | UI-21 | none yet | medium |
| 24 | One envelope for speed and water, read by every control | UI-27 | none yet | medium |
| 25 | One brief model and one home for the brief | section 6 | none yet | large |
| 26 | Run becomes history and diagnostics; Studio owns the solve | section 6 | none yet | large |
| 27 | One label for y+; the degree sign | UI-25 | none yet | small |
| 28 | Group the Run header; collapse empty cells | UI-28 | none yet | small |
| 29 | Check the window minimum at 200 %; let rail badges wrap | UI-26 | none yet | small |
| 30 | High contrast: an icon or word for errors; name the current chip | UI-29 | none yet | small |
| 31 | Correct the `DESIGN.md` colormap row and the Run view row | UI-30, UI-17 | none yet | small |
| 32 | A headless capture of each area and state | UI-32 | none yet | medium |

## 11. Definition of done

| item | state |
|---|---|
| Direction brief before any visual artifact | met, section 2; no visual artifact was made |
| Archetype verified against the task | met; the defect is UI-07 |
| "UX layer settled first: Part B exists and its flows cover alternate/error/recovery paths" | **unmet.** Part B's `/solve` flow has the happy path and one "edit or cancel" branch. This is the UX veto |
| Personality in type, colour, space | not reopened; `DESIGN.md` stands |
| System before screens | met for the existing system: `design-lint.py` clean |
| "Mockup is self-contained … renders empty / loading / error / partial / overflow" | **not applicable in review mode.** No surface was designed. A mockup of section 7 belongs to the elevate step after triage |
| Review harness | not applicable, as above |
| Craft, motion inventory | not judged: nothing was rendered |
| Real copy drafted | met as proposals, section 8 |
| Generic-tells self-check | partly: four tells found in Run (UI-28) |
| "Deterministic control run … confirmed to have scanned a non-empty corpus" | **unmet.** The detector scanned nothing. `xaml-token-lint.py` ran and is clean |
| Detector clean not reported as "the design is good" | met |
| Generated assets | not applicable: UI-T2 does not fire |
| Measured before diagnosed | met, section 3, with two counts declined as unreliable |
| Rubric critique, structure before surface | met, section 4 |
| "WCAG 2.2 AA met and evidenced; the hard veto is cleared by someone other than the author" | **unmet.** BLOCK on two Inferred findings |
| Ranked plan with the highest-leverage change named | met, sections 1 and 10 |
| Triggered standards mapped at Stage 1 | met, section 2 |
| UI-T1 | applied: numerics, uncertainty, provenance, colormap (passes) |
| UI-T3 | applied: wrong-answer and no-pick states; the misleading primary action is UI-04 |
| "For native app surfaces, the platform HIG was established from the source" | **unmet.** No HIG source was opened and no native proof row is verified (section 9) |

## 12. Residual risk

Every finding is from source and one recorded session. The two accessibility blockers may clear in an hour with
Narrator. The archetype change (UI-07) is a direction, not a costed design. The Notebook, Results, Sweeps and
assistant settings surfaces were not reviewed.

---
id: handoff-w4-live-region-sweep
title: "W4 handoff after track E8: the runs done; the real-reader gap keeps W4 open"
type: proof-pack
summary: "Track E8 ran E7's list: the --uia-probe parts moved to the serial tail (they timed out in the ring and lost focus at once), the five rows shown red, Export and perf green, the CFD check status line made live. Narrator on and off: no client reached the announcer (announcerNode=False). W4 stays open on that gap (decision request to the owner)."
status: active
owner: "@track-e8-live-region-verify"
phase: implementation
tags: [w4, accessibility, desktop, handoff]
links:
  - { to: proof-w4-live-region-sweep, rel: depends-on }
---

# Handoff after track E8: what is proven, and what keeps W4 open

Track E8 ran the list E7 left. The evidence is in the README's "Track E8" section. Commits on `feat/w4-live-region-sweep`:
b766e1b3 (main d9cb6b3c merged, no conflict), a2842fbb (the `--uia-probe` parts run in the serial tail), de7bf29b (the
guided CFD check's status line is a live region), then the proof commit.

**Done.**
1. The eight parts: each alone 27-33 s. Eight at once lost focus rows in every run; in the 10-slot ring all eight timed
   out at 120 s. They now run in the serial tail, one at a time (red first: `Spawn_UiaProbePartsRunAloneAfterEveryParallelSuite`).
2. VerdictBannerText, OpOutcomeSummaryText, ClosureText, WritingText and ReadOnlyNotice are `silent` without the announcer
   and pass with it.
3. Export (`--section-editor`): all Export rows pass. `--perf-ceilings` x3: held p95 8.89 / 7.76 / 6.04 ms, free p95
   111.36 / 115.74 / 106.36 ms.
4. R2's step: its silent case (focus left the step) was not carried; `CfdCheckStatusText` is now polite and its row is green.
5. Narrator: with Narrator off and on, the cold rows read `announcerNode=False`, barrier unheard.

**Open, in order.**
1. **The real-reader gap (blocks W4).** No UIA client, Narrator included, made a node for the announcer, so its echoes
   raised nothing for a reader that did not walk the overlay layer. Decision request `req-01M9ECPS78BR0AT7AQ7TQKPN4Y`
   (owner): (a) a product change so that the announcer raises without a client node, proven by the cold rows; (b) a person
   listens; (c) rule it. E8 took the fallback: no product change, W4 stays open.
2. **The serial tail's cost.** About 8 x 30 s is added to the Desktop wall. The owner may prefer a lease that lets a part
   run beside non-UIA suites. Measure the ring's `SUITE-TIME` for the tail parts first.
3. **Minors not measured.** (i) When focus stays on the CFD step, `CfdCheckStatusText` raises its own event and also takes
   focus, so it may be read twice. (ii) `PlanCanvas.TracingChanged` sets the strip's Text before its LiveSetting, so the
   first key walk after a pointer hover is set while the strip is quiet. In one alone run the strip read `At pointer: ...`
   (the real cursor). (iii) `Section_EachLanding_RefreshesModelAreaOnce` failed once in a whole `--section-editor` run.
4. Still open from the E6 review: the announcer keeps its last message; a moved-away answer is read without its
   citations; joined messages have no sentence break; the lint credits `PlanCanvas`, `FrontElevation` and `SavedRegion` for
   rows that read StatusText.

**The E8 ux-accessibility review (Adversary, one agent, no edits): BLOCK.** E8's four changes are sound as a step. The veto
is held. To clear it, the cold rows (no walk, and Narrator confirmed running) must hear every LiveSetting element, the
native rows included. Or a person must record a Narrator listening pass over all 14 rows and CfdCheckStatusText. A ruling
under option (c) only records the exception.
- Blocker (Verified): the announcer path does not reach a real reader. The eight "announcer" rows fail SC 4.1.3 under a
  reader that did not walk to the overlay layer.
- Major (Inferred): the gap is wider than "rows passed by announcer". The five "announces" rows also need a node that a
  client made, and every passing row walked the window first. Add cold rows for the native rows, or state the gap as every
  row that relies on a node.
- Minor: a possible double read when focus stays on the CFD step, not measured. Fix: the focus row should fail when the line
  both raised its own event and ended with focus.
- Minor: the "Narrator on" run prints no proof that Narrator was attached. Fix: print the Narrator process and a UIA client
  check in the cold row.
- Minor: the quoted logs are in the session scratchpad, not in git. They reproduce with the README's commands.
- Nit: GuidedAssistantSidebar.axaml's comment says the announcer reads the line. E8 measured it as heard by its own event.

**`--uia-probe` alone, five times (caa9ada6, Release, one process, all rows):** 64 PASS, 0 FAIL, 1 SKIP each; 220, 218,
219, 219 and 218 s.

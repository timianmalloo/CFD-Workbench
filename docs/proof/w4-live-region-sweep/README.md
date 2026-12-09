---
id: proof-w4-live-region-sweep
title: "W4 track E5: every LiveSetting text reaches a screen reader, read out of process"
type: proof-pack
summary: "Ruling 318: Avalonia 11.3 raises LiveRegionChanged only for a shown live TextBlock whose node a client reached. A shell-wide announcer echoes the texts it cannot raise; 18 out-of-process rows, red first; the LIVE-SETTING-UNHEARD lint. Track E6 (Ruling 319): the join race fixed (node, not peer; focus events), E5 Majors closed, 17 of 31 pending rows added; 14 remain."
status: active
owner: "@track-e5-live-region"
phase: implementation
tags: [w4, accessibility, desktop, red-first, uia]
links:
  - { to: proof-w4-guided-finish, rel: depends-on }
---

# W4 track E5: the live-region sweep (Ruling 318)

Proof note for `feat/w4-live-region-sweep`. Reproduce with `bash docs/proof/w4-live-region-sweep/run-live-region-checks.sh`
(Release build, then `--uia-probe` with `CFD_TEST_ONLY=UiaOutOfProcess_LiveRegion_`).

## Why the texts were silent (Verified, by decompiling Avalonia 11.3.14)

- `TextBlockAutomationPeer` raises a Name change when `Text` changes. `Avalonia.Win32.Automation.AutomationNode.OnPeerPropertyChanged`
  turns a Name change into `UiaRaiseAutomationEvent(20024)` when the peer's LiveSetting is not Off. That is the only place it
  raises LiveRegionChanged. There is no Notification event in the Win32 backend.
- An `AutomationNode` exists only after a UIA client navigated to the element, or after focus moved to it (`GetOrCreate` is
  called from `Navigate`, `GetFocus` and `RaiseFocusChanged`). `ControlAutomationPeer.GetChildrenCore` lists visible children only.
- So a live text that is set while hidden and then shown by `IsVisible` raises nothing: no client reached it. A live container
  (a `Border` or `StackPanel` with LiveSetting) raises nothing either, because its own Name never changes.

A custom peer cannot raise a Notification, and it cannot create the node. So remedy (a) is not available as a per-element peer.

## The remedy: one announcer per window (remedy c), plus focus where E4 chose it (remedy b)

`src/CfdWorkbench.Desktop/Shell/LiveRegionAnnouncer.cs`, registered once in `App.Initialize`. Each top level that holds a live
element gets a transparent 1 x 1 live `TextBlock` (`LiveRegionAnnouncer`) in its overlay layer. A reader reaches it like any
other element, and its `Text` change raises LiveRegionChanged. The class handlers echo exactly what Avalonia cannot raise:

- a live element shown by its own `IsVisible`;
- a live text whose words changed while it was hidden (for example inside a hidden card), when anything is shown later;
- a shown live text with no automation peer yet (no client reached it);
- a live container whose child text changed, unless the container holds its own live text (that text speaks; no double reading).

One announcement per window per dispatcher pass (the reader reads the region's text when it handles the event, so two quick
changes would read the second twice). A text that holds keyboard focus is not echoed (focus reads it). The announcer is
Assertive when any echoed element is Assertive.

The Ask answer and the withheld notice keep E4's focus move. The answer now takes focus only if the user is still in the
sidebar: if they moved focus away during the wait, focus stays and the announcer reads the answer (E4 Minor, fixed). The
answer's help text now carries its citations and disclosures (E4 Minor, fixed).

## Inventory (18 rows, out of process, Release, Windows 11)

`events` counts what the other process received during the flow. "announces" means a LiveRegionChanged from the element itself.
Red is the tree without `LiveRegionAnnouncer.Register()`; green is with it.

| element | area | real flow | red | green | remedy |
|---|---|---|---|---|---|
| FeedbackText | Assistant (guided Edit) | apply a guided edit | silent (0 events from it) | announcer | c |
| GuidedRefusalText | Assistant | preview a refused edit (95 mm corner) | silent | announcer | c |
| BaseDriftText | Assistant | manual edit under a preview | silent | announcer | c |
| GuideStatusText | Assistant (Guide) | Spotlight on a step in another area | silent | announcer | c |
| GoalSummaryText | Assistant (Guide) | Set goal | silent | announcer | c |
| CandidateSummaryText | Assistant (Guide) | Propose candidate | silent | announcer | c |
| GuidedStateText | Assistant (Ask) | rate-limited Ask | silent | announcer | c |
| AskAnswerText | Assistant (Ask) | grounded Ask | focus | focus | b (E4) |
| AskWithheldText | Assistant (Ask) | ungrounded Ask | focus | focus | b (E4) |
| AskAnswerText, focus moved away | Assistant (Ask) | grounded Ask, user focuses the rail during the wait | silent | announcer, rail keeps focus | c |
| StatusText | Shell status strip | `ShellHost.Report` | announces (LiveRegionChanged 1) | announces | native |
| AlertBand | CAD model area | `ShowAlertBand` | silent | announcer | c |
| AlertPanel | Start view | `ShowAlert` (unreadable file) | silent | announcer | c |
| Message_w_tip | Properties | tip chord 3 mm, Enter | silent | announcer | c |
| ValidationBannerText | Sweeps setup | duplicate speed | silent | announcer | c |
| EndpointErrorText | Assistant settings dialog | lookalike endpoint | silent | announcer | c |
| KeyFeedbackText | Assistant settings dialog | Remove key | silent | announcer | c |
| FindSentence | Find operating alpha dialog | Find | announces (2) | announces | native |

Positive control: the same runs record native LiveRegionChanged from `StatusText`, `FindSentence` and the Properties
`Message_tip_*` texts, so a silent row is a silent element, not a deaf listener.

31 elements have no row yet; the announcer covers them by class, unmeasured. They are listed with their triggers in
`HANDOFF.md` and in the lint's `PENDING` set, which can only shrink.

## Red-first ledger

| item | check | red | red line | green |
|---|---|---|---|---|
| 7 guided texts | `UiaOutOfProcess_LiveRegion_<name>` | `92658438` | `FAIL ... GuidedRefusalText raised no LiveRegionChanged, no announcer carried '...', and it does not hold keyboard focus` (and 6 more) | the remedy commit |
| AlertBand, AlertPanel, Message_w_tip, ValidationBannerText, EndpointErrorText, KeyFeedbackText, focus moved away | same | the remedy commit with the `Register()` line disabled (not committed) | `FAIL ... AlertBand raised no LiveRegionChanged, ...`; `FAIL ... AskAnswerText reached the reader by silent, not by announcer` | the remedy commit |
| lint | `tools/check-live-regions.py` | planted `AutomationProperties.LiveSetting="Polite"` on `SetupItemText` (not committed) | `LIVE-SETTING-UNHEARD src/CfdWorkbench.Desktop/Shell/StatusStrip.axaml:18: SetupItemText sets LiveSetting but has no UiaOutOfProcess_LiveRegion_SetupItemText check`, exit 1 | `live regions: 0 LiveSetting use(s) without an out-of-process check` |

## The class control

`tools/check-live-regions.py` (in `check-docs.py`, with its self-test): a non-Off LiveSetting in `src/CfdWorkbench.Desktop`
must name an element with a row in `LiveRegionUiaTests.cs`. XAML takes the x:Name. C# takes a `// live-region: <name>`
comment. E4 left no LiveSetting allowlist (searched `tools/`, `docs/lessons/`, `.github/`), so none was removed.

## Track E6 (Ruling 319): the join's race, E5's two Majors, and 17 of the 31 pending rows

Session `track-e6-live-region-finish`. All runs are `--uia-probe` in Release on the ARM64 laptop, out of process.

### The race the E5 join measured (red 4ab6d29a, green 17e7c232)

The join's ring failed `AskAnswerText_FocusMovedAway` ("silent, not by announcer"; only `'Waiting for the model.'` heard).
Two causes, each now a deterministic row:

- **The check (Verified).** The loopback answer can arrive inside the Send click's idle wait, before the check moves focus.
  The answer takes focus (measured `focused=AskAnswerText`), so focus reads it. The listener heard no focus events and
  read focus only at the end, so it said "silent". The listener now subscribes to focus changes
  (`AddFocusChangedEventHandler`, slot 39). `AskAnswerText_AnswerThenMove` is that order and must read "focus".
  `AskAnswerText_FocusMovedAway` holds the reply 2.5 s (`qa-grounded-slow.json`) and requires that the answer has not
  arrived when the user moves.
- **The product (Verified, the owner's reading).** The announcer skipped a shown live text that had an automation peer.
  Avalonia raises only from a UIA node, and a peer can exist without one. `GuidedStateText_PeerWithoutNode` makes the peer
  first: the second text was never read. The decision now reads the node: the peer's `PropertyChanged` holds
  `AutomationNode.OnPeerPropertyChanged` once a client has reached it (measured by reflection on 11.3.14). The flush then
  checks that the peer's name is the text: the status strip sets an explicit name after its text, and Avalonia raises on
  that name change. If the field cannot be read, every text is echoed: read twice, never dropped.
- **Read twice is now a failure.** `RequireReaches` fails a row that raised its own LiveRegionChanged and was echoed too.
  So if a later Avalonia hides the node from the probe, `StatusText`, `FindSentence`, `MatchCount`, `PlanCanvas` and
  `PlanTracingStrip` turn red.
- **10 runs alone:** the four race rows (`FocusMovedAway`, `AnswerThenMove`, `GuidedStateText_PeerWithoutNode`,
  `StatusText`), 10 runs, **40 of 40 PASS**. FocusMovedAway was 10 of 10 by "announcer".

### E5's two Majors

| Major | row | red | green |
|---|---|---|---|
| a text that hid before the announcer's pass is dropped | `GuidedStateText_HiddenBeforePass` | 71d37390: `FAIL ... no announcer carried 'Live region check: the state the card hid.'` | edbe56c9: `Flush` puts it back into `Unheard` |
| no check for a reader that walked nothing | `AlertBand_ColdReader`, `StatusText_ColdReader` (`walkFirst: false`) | with `Register()` disabled (not committed): `FAIL ... AlertBand_ColdReader ... no announcer carried 'Live region check: the open failed.'` | 71d37390: both PASS. The cold reader hears the announcer and StatusText's own event |

Why a cold reader hears is **Inferred**: something makes the nodes without our walk (the reader's own focus subscription,
or another UIA client on the machine). The rows prove that the cold reader hears. They do not prove why.

### 17 pending elements measured (PENDING 31 -> 14)

Red is the tree with `LiveRegionAnnouncer.Register()` disabled (not committed). Green is the commit.

| element (row) | area | real flow | red | green | remedy | commit |
|---|---|---|---|---|---|---|
| PanelErrorText | Analysis panel | a failed evaluation after a completed one | silent | announcer | c | dafc76c4 |
| PanelBanner | Analysis panel | same | silent | announcer | c | dafc76c4 |
| AlertBanner | Properties | same (Historical banner) | silent | announcer | c | dafc76c4 |
| InputError | Conditions band | speed -5 | silent | announcer | c | dafc76c4 |
| Note_ (Note_wing_0) | Properties | MAC NaN | silent | announcer | c | dafc76c4 |
| RecoveryPanel | Properties | open `m12a-rail-recovery.cfdw` | silent | announcer | c | dafc76c4 |
| PointError_ (PointError_upper_cv-5) | Points pane | "abc" + Enter in section mode | silent | announcer | c | dafc76c4 |
| ModeReason | Section editor | a dirty station switch | silent | announcer | c | dafc76c4 |
| MatchCount | Catalog dialog | search "E817" | announces | announces | native | 98d1b3f2 |
| SaveError | Save section dialog | a library failure on Save | silent | announcer | c | 98d1b3f2 |
| FailureText | Export dialog | export into a folder that is gone | silent | announcer | c | 98d1b3f2 |
| RunStatusBanner | Sweeps local run | queue 2 x 2, run locally | silent | announcer | c | 98d1b3f2 |
| OptRefusalText | Sweeps optimize | single-point refusal | silent | announcer | c | 98d1b3f2 |
| PlanCanvas | Plan view | a locked nudge; the row reads the status line's words | announces | announces | native (status line) | 65fb1ba7 |
| PlanTracingStrip | Plan view | focus a point, `]` | announces | announces | native | 65fb1ba7 |
| ErrorText | Rebuild popover | count 99 | silent | announcer | c | 65fb1ba7 |
| AddPointError | CAD Add point | typed "abc" | silent | announcer | c | the E6 close commit |

The 14 left are in `HANDOFF.md` and in `PENDING`. W4 is not complete (Ruling 319 condition 3).

## ux-accessibility review (Adversary, one agent, no edits) and the owner's ruling

Verdict **BLOCK**: one Blocker, two Majors. The owner's ruling on request req-01M9E03XXDHBB454Z40WKGWAHR (on main at fc2671c2)
chose option A: E5 joins as partial with the 31 names in `PENDING`, W4 is not complete, and track E6 adds those rows. All findings below go to E6.

| finding | severity | status |
|---|---|---|
| 31 elements have no out-of-process row (Ruling 318 b) | Blocker (Verified) | E6: 17 measured, 14 left in PENDING; open |
| `Flush` drops a control scheduled while an ancestor is hidden (it is not put back into `Unheard`), so that text is never read | Major (Verified, code reading) | fixed by E6 (red 71d37390, green edbe56c9) |
| the remedy needs a reader that has reached the announcer; every row walks the window first; no Narrator or NVDA run | Major (Inferred) | E6: cold-reader rows pass (71d37390). No Narrator or NVDA pass yet: open |
| no check for double or repeated announcements; any IsVisible change re-schedules unheard texts app-wide | Minor | E6: a read-twice guard in every row; the re-schedule part is open |
| the announcer keeps its last message (scan mode can read it out of context) | Minor | open |
| with focus moved away, the announcer reads the answer without its citations and disclosures (they are in help text only) | Minor | open |
| `FocusResultLater` treats focus in a sidebar popup as "elsewhere"; the moved-away row failed once in a full run | Minor | E6: the failure was the check (answer before the move), fixed; the popup part is open |
| joined messages have no sentence break; one Assertive source makes the joined message Assertive; the check takes its expected words from `MessageOf` | Nit | open |


## Track E6 ux-accessibility review (Adversary, one agent, no edits)

Verdict **BLOCK**. The Blocker is E5's, and it is still open: 14 elements have no row. The reviewer rates E6's own change as
pass-with-conditions on Majors 2 to 5. It found no regression to E4 or E5. None of these findings is fixed in E6; the tool-call
budget ended. They go to the next track with the 14 rows (`HANDOFF.md`).

| # | finding | severity | status |
|---|---|---|---|
| 1 | 14 elements in `PENDING` have no out-of-process row | Blocker (Verified) | open |
| 2 | the "announces" verdict counts the element's own LiveRegionChanged by AutomationId only; it does not check the words the reader would speak (`carried` does) | Major (Verified) | open; fix: apply `Fold(e.Name).Contains(Fold(message))` to `own` |
| 3 | a FocusChanged on the element counts as "focus" even if focus moves on at once; a reader stops speaking on the next focus change | Major (Inferred) | open; fix: credit focus only if no other focus change follows it, or if focus is still there at the end |
| 4 | Avalonia 11.3.14's `AutomationNode` never unsubscribes from its peer, so a text that was detached and attached again keeps a stale handler; `NodeListens` says true and the echo is skipped | Major (Inferred effect) | open; fix: force the echo after DetachedFromVisualTree, plus a detach-reattach row |
| 5 | unheard texts are re-read only when some IsVisible turns true; a host attached again with no IsVisible change stays unheard | Major (Inferred) | open; fix: run the Unheard loop from the Loaded handler too |
| 6 | `TextBlockAutomationPeer.GetNameCore` is `Inlines?.Text ?? Text` and ignores an explicit Name, so `AvaloniaRaised` is nearly always true; the README's status-strip reasoning and the MatchCount comment give the wrong reason (the outcomes are right) | Minor (Verified) | open; correct both texts |
| 7 | SavedRegion can never speak itself (its dialog closes in the same turn); its words go to the owner's StatusText (`ShellHost.cs:2406`), unmeasured | Minor (Verified) | open; listed in `HANDOFF.md` |
| 8 | the read-twice guard does not cover focus + announcer; the lint credits `PlanCanvas` for a row that measures StatusText | Minor (Verified) | open |
| 9 | the cold-reader rows prove that a cold listener hears, not why; no Narrator or NVDA pass | Major, carried (Inferred) | open; fix: one manual Narrator pass on AlertBand and AskAnswerText |

## Track E7 (Ruling 319): the join ring's three failures, the last 14 rows, the four Majors

Session `track-e7-live-region-close`. Release, `--uia-probe`, ARM64 laptop, out of process.

### Item 0: the E6 join ring (main 3d00fc28 + d0830c60)

| failure | cause (how measured) | fix | commit |
|---|---|---|---|
| (a) `SETTLE-BEFORE-OFF-THREAD-COMMIT: LiveRegionUiaTests.cs:140` | the ModeReason station click reached the next row's assertion through a settle | the click waits with `WaitIdle`; `--controller-shell` 162 PASS; the pinned note count is 168 (main's track R) and unchanged | e5ee4fbb |
| (b) `FeedbackText`, `GuidedRefusalText` silent under co-load | **the listener, not the product.** Beside 24 CPU burners, with a `UIASTOP` marker and a time on each event: every event of the row arrived after STOP (`late=39`, `late=10`), and the announcer held the words at STOP (`held='... Applied 2 edits as one undo step ...'`). The reader's handler reads each sender's Name by calling back into the app's UI thread, which serves the call only after the trigger's callback returns; the reader then stopped after a fixed 250 ms | a barrier: after the flow the row sets a fresh token on a live barrier text, and the reader stops only when it has received the token's event (UIA delivers one client's events in order, Inferred). Not heard in 20 s fails the row. Beside 40 burners: `late=0`, PASS | e5ee4fbb |
| (c) `FAIL TIMEOUT --uia-probe after 120 s` | one child ran 47 rows; each row started three reader processes (a walk, the listener, a read after the flow) | eight parts (`--uia-probe --part=k/8` in `SuiteModes`); one reader process per row: the listener walks the window itself and reports where focus is when it stops | 97c6deff |

A finding on the way (Verified, code reading and a run): the listener walked the window before it listened in every row
(`UiaCurrentStateTests.ReaderMain` calls `Visit` before `Listen`). So E6's `AlertBand_ColdReader` and `StatusText_ColdReader`
were not cold, which is why a cold reader seemed to hear. They are removed. The cold reader is now a measurement (item 4).

### Item 1: the 14 rows (PENDING is empty)

Red with the announcer: c3f21f81. Red without it: `Register()` disabled (E6's method, not committed). Green: 97c6deff.

| element (row) | rig | real flow | red | green | remedy |
|---|---|---|---|---|---|
| LiveText | main window | comb plate, Larger past the limit | announces | announces | native |
| FrontElevation | main window, four views | the fixed dihedral root, Up; the words go to StatusText | announces | announces | native (status line) |
| SavedRegion | main window | Save to My sections; the dialog closes as it speaks, so the row reads StatusText | announces | announces | native (status line), decision request below |
| HeadlineText | analysis | Compare with the estimator as the second run | announces | announces | native |
| OptRunStatusText | analysis | an optimize run of 4 evaluations | announces | announces | native |
| BusyStatusText | consent preview, loopback holds its reply 4 s | Send | silent (c3f21f81) | announcer | c, now also for a text shown by an ancestor |
| VerdictBannerText | same | Send, Cancel | silent (E8, announcer off, a2842fbb) | announcer | c |
| OpOutcomeSummaryText | same, one op refused | Send | silent (E8, announcer off, a2842fbb) | announcer | c |
| EvalBusyStatusText | settings dialog, loopback holds its reply | Run evaluation | silent (c3f21f81) | announcer | c, ancestor shown |
| ClosureText | export dialog | STL whose mesh does not close | silent (E8, announcer off, a2842fbb) | announcer | c |
| WritingText | export dialog, heard on the desktop | write a 513,596-triangle mesh; the dialog closes when written | silent (E8, announcer off, a2842fbb) | announcer | c |
| BlockedText | export dialog, heard on the desktop | open the dialog on a foil that is not accepted | silent (c3f21f81) | focus | b: the dialog focuses its reason on open |
| ReadOnlyNotice | main window over OneDrive | open the OneDrive project | silent (E8, announcer off, a2842fbb) | announcer | c |
| SaveBlockedMessage | save-blocked dialog | Clear, Clear: the project is in use | silent (c3f21f81) | announcer | c: the text gets its live setting before its words, and a text whose words came while detached is read on attach |

SavedRegion: decision request `req-01M9E8CKJ6TBXFWEQ70P7CYB2A` to the owner; E7 proceeded on the fallback, option (a).

### Item 3: the E6 review's four Majors

| Major | check | red | green |
|---|---|---|---|
| 2: the "announces" verdict does not compare the words | `LiveRegionVerdict_OwnWordsAndLastFocus` (the verdict is a pure function) | c3f21f81: `FAIL ... an own LiveRegionChanged with other words counts as heard (announces)` | 97c6deff |
| 3: focus that leaves at once counts as heard | same check: focus counts only where it ends or at the last focus move the reader saw. `AskAnswerText_AnswerThenMove` now moves focus after the reader read the answer | c3f21f81 (same check) | 97c6deff |
| 4: a reattached text keeps a stale node, so the echo is skipped | `GuidedStateText_ReattachedNode` | **measured harmless** on Avalonia 11.3.14: after a detach and reattach the text still raised its own LiveRegionChanged, and the reader got it (`20024 GuidedStateText`, words checked) | 97c6deff (passes with the words rule) |
| 5: a text put back with no visibility change is not re-read | `GuidedStateText_Reattached` | c3f21f81: `FAIL ... no announcer carried 'Live region check: words set while detached.'` | 97c6deff: the Loaded handler reads it |

### Item 4: Narrator

Not run. The owner held the machine for the R2 join and the tool-call budget ended first. NVDA is not installed; Narrator is (`C:\Windows\System32\Narrator.exe`). Narrator writes no speech log, so what it speaks cannot be recorded without a person listening: that part is a named gap. What can be measured without a person is in HANDOFF.md: the opt-in `CFD_LIVE_REGION_COLD=1` rows, once without and once beside Narrator, show whether a real reader reaches the announcer (`announcerNode=` in each row).

### Item 5: ready

Not done: the full ring, `track-ready.sh`, the five `--uia-probe` runs and the ux-accessibility review are open (HANDOFF.md). 97c6deff (eight parts, one reader process per row) has not run yet: its last change came after the owner's hold. The run before it (four parts, three reader processes per row) passed 64 of 64, but each part took 145-160 s when the four ran at once, so eight parts and the lighter row were made.

## Residual risk (Inferred)

The checks walk the window before listening, as E4's did: a reader that never navigated to the announcer would not get its
event. Narrator and NVDA were not run. The announcer sits in the window's overlay layer, near the root of the tree.

## Track E8: the runs E7 left (Release, ARM64 laptop, 2026-12-09)

Logs: the session scratchpad `e8/` (not committed). Branch head before E8: b766e1b3 (cdfefd94 + main d9cb6b3c, a clean merge).

### Item 1: the eight `--uia-probe` parts, and where they run now (a2842fbb)

| run | part 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 |
|---|---|---|---|---|---|---|---|---|
| eight at once, no other suite (run 1), s | 82.7 | 77.3 | 66.5 | 77.8 | 81.2 | 81.7 | 63.3 | 65.3 |
| pass / fail / skip | 8/0/1 | 8/0/1 | 8/0/1 | 7/1/1 | 8/0/1 | 8/0/1 | 6/2/1 | 7/0/1 |
| each part alone, s | 30.0 | 29.8 | 28.8 | 28.4 | 29.8 | 33.1 | 31.4 | 26.6 |
| pass / fail / skip | 8/0/1 | 7/1/1 | 8/0/1 | 8/0/1 | 8/0/1 | 8/0/1 | 8/0/1 | 7/0/1 |

- Eight at once, three runs: 47-87 s, under the 120 s limit, but focus rows failed in every run: GuidedOpenManually
  (`keyboard focus is on [], not TipCornerShapeControl`) and GuidedCfdCheck (`... not CfdCheckCancelButton`) 3 of 3,
  AskAnswerText_AnswerThenMove 2 of 3, and once each AskAnswerText, BlockedText (its desktop listener heard the other
  parts' windows: `late=84`) and GuidedWithheldNotice. The parts take each other's foreground.
- In the ring (10 slots beside the other suites) all eight hit the limit: `FAIL TIMEOUT --uia-probe --part=k/8 after 120 s`,
  k = 1..8 (Desktop.Tests: 1152 passed, 4 skipped, 5 failed).
- Alone, part 2 failed once: PlanTracingStrip read `At pointer: ...`. A pointer event, probably the real cursor over the
  window, replaced the walk text and set the strip quiet. Not reproduced; see the HANDOFF's open items.
- Fix (red first): the eight parts move to the serial tail (`TailModes`, Ruling 291), after `--perf-ceilings`, one at a time
  with no other Desktop child. `Spawn_UiaProbePartsRunAloneAfterEveryParallelSuite` was red at b766e1b3
  (`--uia-probe --part=1/8 started with 8 other children running and 0 of 33 parallel suites exited`) and is green. The
  limit stays 120 s. Cost: the tail adds about 8 x 30 s to the Desktop wall.

### Item 2: the five rows E7 did not run red

`LiveRegionAnnouncer.Register();` commented out (not committed), Release, `--uia-probe`:

| row | announcer off | announcer on |
|---|---|---|
| VerdictBannerText | `silent 'Request cancelled. You can retry or edit your prompt.' announcerNode=False` | `announcer=4 ... announcer`, PASS |
| OpOutcomeSummaryText | `silent 'Edit 2 of 3 will be refused, so Accept would change nothing. ...'` | `announcer=4`, PASS |
| ClosureText | `silent 'The mesh did not close, so nothing was written.'` | `announcer=2`, PASS |
| WritingText | `silent 'Writing 513,596 triangles (25.68 MB).'` | `announcer=2`, PASS |
| ReadOnlyNotice | `silent 'This project was opened from OneDrive, so it can't be saved there. ...'` | `announcer=2`, PASS |

### Item 3: E7's two named risks

- (a) The Export dialog focuses its reason when it opens blocked. `--section-editor` (ExportTests, ExportStlTests,
  SaveBlockedDialogTests, ControllerShellOneDriveTests) alone: 222 PASS, 1 FAIL. The failure,
  `Section_EachLanding_RefreshesModelAreaOnce` (a ModeFinishButton enabled-state broadcast order), passed alone twice and
  passed in the ring; it is not an export check. All 50 Export rows pass.
- (b) The announcer looks at the live descendants of every control that becomes visible. `--perf-ceilings` alone, 3 runs:
  held p95 8.89 / 7.76 / 6.04 ms, free p95 111.36 / 115.74 / 106.36 ms. All PASS.

### Item 4: R2's guided CFD step (de7bf29b)

After the merge the announcer did not carry the step's silent case. `CfdCheckStatusText` had no LiveSetting, and the
announcer echoes only live elements. Red row `UiaOutOfProcess_LiveRegion_CfdCheckStatusText` (focus moved to the plan view
while the check ran): `silent 'CFD check 74fc6847a933 finished: Failed (Meshing exited with code 1.)'`. Green: the line is
polite. It is now heard by its own event (`LiveRegionChanged=1 ... announces`). The focus row still passes.

### Item 5: Narrator, measured without a person (Ruling 322's gap)

The cold rows (`CFD_LIVE_REGION_COLD=1`) listen on the desktop and walk nothing. A cold row that misses its barrier now
prints `INFO live-region-cold` with the announcer's node state before it fails (measurement only).

| run | Cold_AlertBand | Cold_AskAnswerText_FocusMovedAway |
|---|---|---|
| Narrator off | `barrier=unheard announcerNode=False held='Barrier...'` | `barrier=unheard announcerNode=False held='Barrier...'` |
| Narrator on (started with `narrator.exe`, 8 s before) | `barrier=unheard announcerNode=False held='Barrier...'` | `barrier=unheard announcerNode=False held='Barrier...'` |

What it shows: the announcer did echo (it held the barrier's words). With Narrator running beside the app, no UIA client
had made a node for the announcer, so Avalonia raised no LiveRegionChanged for it. Narrator was not told through the
announcer during these rows. It cannot have spoken those echoes from that event.

What it does not show: what Narrator spoke. Narrator writes no speech log. It may still read a text by focus, or after a
user navigates to it.

The exact gap: every row passed "by announcer" is proven against the project's listener, which walks the window first.
Under a reader that has not walked to the overlay layer, the announcer raises nothing. Closing it needs a product change
that gives the announcer a node without a walk, or a raise that does not need one, measured with these rows. Otherwise a
person must listen with Narrator, or the owner must rule (decision request in HANDOFF.md).

Narrator has UIAccess, so `taskkill` of the PID this track started was denied. It was stopped with its own shortcut
(Ctrl+Win+Enter by SendInput), and no Narrator was running before or after.

### Item 6: ready

- Ring at 82d5d721: the eight tail parts took 27.3-34.9 s each, and the parallel wave ended at about 165 s. One failure,
  E7's: `a check name printed more than once: UiaOutOfProcess_LiveRegion_Cold_` (every part printed the cold SKIP). Fixed
  red first in caa9ada6: the SKIP prints only in part 1 or a whole run.
- Ring at caa9ada6 (`bash tools/run-tests.sh`, exit 0; Analysis and Cli start at 431 s):
  - `== CfdWorkbench.Core.Tests: 1149 passed, 3 skipped, 0 failed, exit 0`
  - `== CfdWorkbench.Desktop.Tests: 1192 passed, 4 skipped, 0 failed, exit 0`
  - `== CfdWorkbench.Analysis.Tests: 411 passed, 3 skipped, 0 failed, exit 0`
  - `== CfdWorkbench.Cli.Tests: 55 passed, 2 skipped, 0 failed, exit 0`
- `bash tools/track-ready.sh`: `TRACK-READY ok caa9ada6`.
- `--uia-probe` (all rows, one process) alone five times: see HANDOFF.md.
- The ux-accessibility review: BLOCK (HANDOFF.md).

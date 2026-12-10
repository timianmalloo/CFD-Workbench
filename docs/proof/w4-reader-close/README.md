---
id: proof-w4-reader-close
title: "W4 track E10: every live text heard by a cold reader; per-region activityIds; the tracing strip fixed"
type: proof-pack
summary: "Ruling 324; ux-accessibility PASS-WITH-CONDITIONS, clears the veto apart from the listen. PlanTracingStrip sets its live setting before its text and a ] walk clears the pointer reading (red 1ed133ca, green bf06bdd2); one activityId per region, and the verdict drops a superseded notification (red 4a483ae1, green 544b6c85); every live-region row cold by default, 61 of 61 cold rows heard, 4 walk-first double-read twins (2372e7b4); a failed raise logged once as A11Y-NOTIFY-FAILED, sentence breaks, the Popup case measured (red 943ae61a, green 6929cdbb)."
status: active
owner: "@track-e10-reader-close"
phase: implementation
tags: [w4, accessibility, desktop, red-first, uia]
links:
  - { to: proof-w4-reader-notification, rel: depends-on }
  - { to: handoff-w4-reader-notification, rel: depends-on }
---

# W4 track E10: closing the reader review (Ruling 324)

Proof note for `feat/w4-reader-close`. Reproduce with `bash docs/proof/w4-reader-close/run-reader-close.sh` (Release build, the
strip checks, the notification checks, then every out-of-process live-region row). Logs stay in the session scratchpad `e10/`.
The review it answers is in `docs/proof/w4-reader-notification/HANDOFF.md`.

## 1. Blocker: PlanTracingStrip

Two product causes, both fixed in the two files Ruling 324 opened:

- `ModelArea.axaml.cs`: the strip's LiveSetting is set before its Text, and only when the words change. LiveRegionAnnouncer reads
  a text that is live at the change, so the first walk after a hover was silent and a nudge after a walk could be spoken. A
  quiet republish of the same words (a resize re-reads the strip) keeps the setting the words were published with; without that
  rule `PlanProbe_Strip_QuietOnPointerMoveAndNudge` failed, because the walk's longer text resized the plan and the quiet re-read
  set the strip Off.
- `PlanCanvas.FocusNext` (the `]` and `[` walk) clears ProbeText, so the walk's reading replaces the pointer's for sighted keyboard
  users too. The next pointer move reads the pointer again.

| Check | Red (1ed133ca) | Green (bf06bdd2) |
|---|---|---|
| `UiaOutOfProcess_LiveRegion_Cold_PlanTracingStrip_PointerOver` (cold, must be `notification`; the pointer reading is on the strip before `]`) | `FAIL ... PlanTracingStrip reached the cold reader by silent, not by notification` | `PASS`, `notification`, `'Point 5: LE R straight · κ 0 at point 5's station on the curve'` |
| `PlanProbe_KeyWalkOverPointer_ShowsPoint` (the visible strip; the walk's text set while Polite, a nudge's while Off) | `FAIL ... With the mouse over the plan view, ] left the strip on: At pointer: ...` | `PASS` |

`--plan-canvas` 113 PASS and `--rounded-tips` 36 PASS at the green.

## 2. Major: one activityId per region

`LiveRegionAnnouncer.ActivityOf` gives each region `CfdWorkbench.LiveRegion.<AutomationId, else Name, else type>`; the announcer
raises one notification per region per pass, Assertive first. The verdict (`LiveRegionUiaTests.Verdict`) no longer counts a
notification that a later one of the same activityId superseded (the later one's processing ImportantMostRecent, MostRecent or
CurrentThenMostRecent); `LiveRegionVerdict_OwnWordsAndLastFocus` holds the rule on pure events.

- Red 4a483ae1 (one notification per region, still one shared id): `FAIL UiaOutOfProcess_LiveRegion_Cold_AlertBand_StatusSamePass
  InvalidOperationException: AlertBand reached the cold reader by silent, not by notification`; the reader received the alert
  (processing 1) and then the status line (processing 3), both `activity=CfdWorkbench.LiveRegion`.
- Green 544b6c85: `PASS`; the alert's activity is `CfdWorkbench.LiveRegion.AlertBand`, the line's `CfdWorkbench.LiveRegion.StatusText`.

## 3. Major: cold by default

`RequireReaches` listens cold unless a row passes `walkFirst:` with its reason; a walk-first row prints `why='...'`.
`CFD_LIVE_REGION_ALL_WALK_FIRST=1` runs every row walk-first (the default before Ruling 324). Four walk-first twins prove the node
probe still sees, beside their cold rows: `StatusText_WalkFirst`, `FindSentence_WalkFirst` (Avalonia raises their own event),
`GuidedStateText_PeerWithoutNode_WalkFirst`, `GuidedStateText_ReattachedNode_WalkFirst`.

At 2372e7b4, `CFD_TEST_ONLY=UiaOutOfProcess_LiveRegion_,UiaOutOfProcess_Notification_ --uia-probe`: 67 PASS, 0 FAIL. Of 65
live-region rows, **61 of 61 cold rows heard** (59 window-cold, 2 desktop-cold; 57 `notification`, 4 `focus`) and 4 walk-first
(3 `walk-first:announces`, 1 `walk-first:notification`). The 61 are E9's 59 rows plus `Cold_AlertBand_StatusSamePass` and
`Cold_PlanTracingStrip_PointerOver`.

## 4. Minors

| Minor | Red (943ae61a) | Green (6929cdbb) |
|---|---|---|
| A failed raise (null: not Windows or the root node lookup failed; or a failing HRESULT) is logged once per process in the app's event log, `ShellEvents`: `a11y.notification`, `error`, code `A11Y-NOTIFY-FAILED` | `FAIL LiveRegionNotification_FailedRaiseLoggedOnce: A11Y-NOTIFY-FAILED logged 0 time(s)` | `PASS` |
| Joined texts of a live container are separate sentences | `FAIL LiveRegionNotification_JoinedMessagesHaveSentenceBreaks: joined message 'Speed 10 knots Angle 2 degrees Done. Next'` | `PASS` (`Speed 10 knots. Angle 2 degrees. Done. Next`) |

**The Popup case, measured** (`UiaOutOfProcess_Notification_PopupMeasure`, ARM64): a live text in a Popup has a `PopupRoot` top
level with its own HWND (19924514). Its notification's sender is the **main window's HWND** (12518918, `senderIsPopup=False`),
and a cold listener that holds only the main window **received** it (`activity=CfdWorkbench.LiveRegion.PopupLiveText`). No
product live text sits in a Popup today (the sidebar's `TooltipCardPopup` holds none).

**ActionCompleted for "CFD check ... finished"**: the docs support it (NotificationKind ActionCompleted: "the current element has a
notification that an action was completed"), but the announcer cannot tell the finished line from the other CfdCheckStatusText
lines without the sidebar, which is outside E10's paths. Decision request `req-01M9ENGNF95T0EQ8CHEPZJ7A2F`; fallback: keep `Other`.

## 5. Ready

Ring at c025e5f2, after the review's findings 2 and 3 (`bash tools/run-tests.sh`, exit 0):

- `== CfdWorkbench.Core.Tests: 1149 passed, 3 skipped, 0 failed, exit 0`
- `== CfdWorkbench.Desktop.Tests: 1210 passed, 3 skipped, 0 failed, exit 0` (E9's 1198 plus this track's 12 checks)
- `== CfdWorkbench.Analysis.Tests: 411 passed, 3 skipped, 0 failed, exit 0`
- `== CfdWorkbench.Cli.Tests: 55 passed, 2 skipped, 0 failed, exit 0`

`--perf-ceilings` alone at c025e5f2, 3 runs, all PASS (`T_TC_Perf_PlanHeldDragFrameMeasured`): held p95 6.70 / 7.54 / 8.33 ms,
free p95 104.93 / 106.92 / 116.42 ms. (At 6929cdbb, before the review: ring green with Desktop 1208; held 8.11 / 8.91 / 5.93,
free 107.11 / 109.20 / 113.94.) No Python changed, so no Python 3.12 run is due.

## The ux-accessibility review (Adversary, T2)

Verdict, quoted: `VERDICT: PASS-WITH-CONDITIONS`; `CLEARS RULING 323 VETO (apart from the person's listen): yes`. No Blocker, no
Major. Its conditions: the person's listen (Major 4); findings 2 and 3 fixed red-first or deferred; a decision on finding 4.

| Finding | Severity | State |
|---|---|---|
| 2. The flush spoke a text made quiet after it was scheduled (a walk then a nudge in one turn) | Minor (Inferred) | fixed: red dbcc3a2b `FAIL UiaOutOfProcess_Notification_QuietAfterLiveSameTurn: the quiet words were spoken`, green c025e5f2 (the flush reads only regions still live) |
| 3. `]` past the last point (a radius handle or a station) after a hover kept "At pointer: ..." | Minor (Verified) | fixed: red dbcc3a2b `FAIL PlanProbe_KeyWalkPastPointsOverPointer_LeavesPointer`, green c025e5f2 (a quiet re-read of the selection) |
| 4. A pointer exit after a hover now announces the selected reading (silent before E10 only by the ordering bug) | Minor (Inferred) | decision request `req-01M9EPWQDDK6ZP1TYYPKVAVV5W`; fallback: keep, open |
| 1. The focus verdict does not check the words | Minor (Verified) | open: the 4 focus rows land on the element itself, whose UIA name is its text (Inferred) |
| 5. The double-read guard ignores superseded notifications | Nit | open |
| 6. ActivityOf's type-name fallback is not unique; no uniqueness check | Minor (Verified) | open: no live region uses the fallback today |
| 7. A message that folds to empty matches every event | Nit | open |
| 8. "Waiting for the model." is Assertive (GuidedStateText) | Nit | open, sidebar owner (outside E10's paths) |
| 9. The Popup case is measured on ARM64 only | Nit (Flagged) | open: rerun `UiaOutOfProcess_Notification_PopupMeasure` on x64 |

At c025e5f2: `--plan-canvas` 114 PASS; the live-region, notification and verdict checks 72 PASS; 61 of 61 cold rows heard.

## Open

- **Speech is not recorded** (E9 review Major 4, Flagged): only a person can settle the focus-versus-notification overlap. The
  five-minute Narrator script is in `docs/proof/w4-reader-notification/HANDOFF.md`, steps A-C; step C now has an expected answer:
  "Point N: ..." in both cases.
- E9's residuals stand: NVDA ignores UIA notifications from background apps by default (nvaccess/nvda#10956, Flagged); JAWS is
  unmeasured; the raise depends on two private Avalonia members, now with a runtime signal (`A11Y-NOTIFY-FAILED`).

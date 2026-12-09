---
id: handoff-w4-reader-notification
title: "W4 handoff after track E9: the notification works cold; a person's Narrator listen is what is left"
type: proof-pack
summary: "Track E9 (Ruling 323 option a): UiaRaiseNotificationEvent from the window root is received by a listener that holds only the window (3 of 3, ARM64); the announcer raises it (red 0baaf44b, green 648b5b77); four cold rows pass with Narrator off and on; 58 of 59 rows heard with every row cold. ux-accessibility BLOCKs: PlanTracingStrip (product), one activityId for all regions, cold gated on 4 rows, speech unrecorded. Decision request to the owner."
status: active
owner: "@track-e9-reader-notification"
phase: implementation
tags: [w4, accessibility, desktop, handoff, uia]
links:
  - { to: proof-w4-reader-notification, rel: depends-on }
  - { to: handoff-w4-live-region-sweep, rel: depends-on }
---

# W4 handoff after track E9

Branch `feat/w4-reader-notification`. The measurements are in README.md beside this file.

## Done

1. Spike, measured (d99e075a): a notification raised from the window's root provider reaches a cold window listener and a
   desktop listener, 3 of 3 each, ARM64, with the exact words, kind 4 (Other), processing 3 (MostRecent), S_OK.
2. Product change, red first: red 0baaf44b (four cold rows silent), green 648b5b77. The overlay TextBlock is gone; the
   announcer raises a Notification from the window root. Assertive maps to ImportantMostRecent, Polite to MostRecent.
3. Every `--uia-probe` part passes alone. Walk-first rows print `walk-first:<how>`.
4. Narrator running (this track's PID, foreground app): the cold rows and the spike pass, and every notification's sender is
   the window's root (`root=True`, `senderIsWindowRoot=True`). Narrator was stopped with its shortcut.

5. Ready. Ring at 9aecfc0d (`bash tools/run-tests.sh`, exit 0):
   - `== CfdWorkbench.Core.Tests: 1149 passed, 3 skipped, 0 failed, exit 0`
   - `== CfdWorkbench.Desktop.Tests: 1198 passed, 3 skipped, 0 failed, exit 0`
   - `== CfdWorkbench.Analysis.Tests: 411 passed, 3 skipped, 0 failed, exit 0`
   - `== CfdWorkbench.Cli.Tests: 55 passed, 2 skipped, 0 failed, exit 0`
   - `bash tools/track-ready.sh`: `TRACK-READY ok 743e41ea`.
   - `--perf-ceilings` alone, 3 runs, all PASS: held p95 8.61 / 7.74 / 5.58 ms, free p95 114.73 / 104.69 / 104.60 ms.

## Open

1. **What Narrator speaks is not recorded.** UIA delivery to a cold client is proven; speech is not. Ruling 323 says W4 is
   complete when (a) is measured working cold, which this track did, and the ux-accessibility lens clears its veto. The
   script below lets a person record speech in about five minutes, if the lens or the owner asks for it.
2. **PlanTracingStrip, every row cold**: silent 3 of 3. The strip showed the real pointer's quiet tracing text
   (`At pointer: ...`), not the key's text. The review traced it to the product (below); the earlier "Inferred: the rig"
   is withdrawn. Not shown: what a user hears for `]` with the mouse resting over the plan view. Next step:
   run the row with the cursor moved off the window first; if it passes, the cause is the rig, else the strip's pointer rule
   drops the key's words (a product finding for the plan view).
3. Focus and notification at once: in Cold_GuidedStateText the notification (ImportantMostRecent) and the focus move to the
   Retry button arrive 1-2 ms apart. A reader may cut one with the other. Only a listen can tell (step C below).

## The ux-accessibility review (Adversary, T2): BLOCK; Ruling 323's veto not cleared

Verdict, quoted: `VERDICT: BLOCK`; `CLEARS RULING 323 VETO: no`. The lens holds that sending the notification from the
window root is the right channel for WCAG 4.1.3 on Windows and that the processing mapping fits the documented meanings.
It still needs:

1. **Blocker (Verified in code by the reviewer): PlanTracingStrip.** Two product causes, not the rig, so open item 2's
   "Inferred: the rig" is withdrawn. (a) `ModelArea.axaml.cs:160-162` sets the strip's Text before its LiveSetting, and the
   announcer acts only on a text that is live at the change, so the first walk after a hover or a nudge is silent and a quiet
   nudge can be spoken. (b) `TracingText => ProbeText ?? SelectedReading` (`PlanCanvas.cs`): while the mouse rests over the plan
   view a `]` walk never publishes "Point N: ...", for sighted keyboard users too. Fix: LiveSetting before Text; a key walk
   clears the pointer reading; a gated cold row with the cursor over the plan view. Both files are outside E9's paths:
   decision request `req-01M9EJE2MX1Y11XB9GDM3WC7BH` to the owner.
2. **Major: one activityId for every region.** With MostRecent / ImportantMostRecent, an Assertive alert can be dropped by a
   Polite status line in the next pass, or by a dialog's message. Fix: one activityId per region (its AutomationId or Name),
   one notification per region; and the verdict must not count a notification a later one with the same activityId superseded.
3. **Major: cold is gated on 4 of 59 rows.** Make the cold listener the default for every row (walk-first only for the
   double-read rows), so 59 of 59 are heard cold in the ring.
4. **Major (Flagged): focus plus notification at once.** Only a listen tells which is cut: the five-minute script below,
   steps A, B and C (after fix 1), recorded verbatim.
5. Minors: a failed raise (reflection lookup null, or a failing HRESULT) is silent, so log it once with a stable code; a live
   text in a Popup raises from the PopupRoot's HWND, not a provider a reader is known to hold; the "Narrator on" run shows a
   Narrator process and a foreground window, not that Narrator was a client; joined messages need a sentence break. Nit:
   ActionCompleted fits "CFD check ... finished" better than Other.

Residual (the reviewer's): NVDA ignores UIA notifications from background apps by default (nvaccess/nvda#10956, Flagged);
JAWS is unmeasured; production depends on two private Avalonia members with no runtime signal if they change.

## Five-minute Narrator listen (a person, Windows, speakers on)

Setup (1 min): build Release (`bash tools/run-tests.sh` or `dotnet build src/CfdWorkbench.Desktop -c Release`), start
`src/CfdWorkbench.Desktop/bin/Release/net10.0/CfdWorkbench.Desktop.exe`, then start Narrator with Ctrl+Win+Enter. Put a text
file named `broken.foil` that holds the word `hello` on the desktop. Record what Narrator says after each step.

A. Shell alert (1 min). Press Ctrl+O, choose `broken.foil`, press Enter. Expect to hear, without moving focus yourself:
   "“broken.foil” didn't open. It isn't a foil or project file that CFD Workbench can read, or it is damaged. The file hasn't
   been changed." (Assertive.) Focus also moves to the band's button, so you may hear the button too. Inferred: an unreadable
   text file maps to the "isn't a foil or project file" message; if it reads "couldn't be read from the disk", note that.

B. Ask answer, focus moved away (2 min; needs a provider key saved in Assistant settings and network). Open the guided
   assistant sidebar, choose the Ask tab, type "What is my wing area?" and press Send (the rows use this button; Inferred that
   the Ask button is the same path). At once click the CAD item on the activity rail, so focus leaves the sidebar before the answer comes. Expect to hear the answer
   text (it begins with the planform area) a few seconds later, with focus still on the rail. Hearing "Waiting for the model."
   first is expected.

C. Optional (1 min): with focus on the plan view, press `]` once with the mouse resting over the plan view, then once with the
   mouse outside the window. Record both; this answers open item 2.

Stop Narrator with Ctrl+Win+Enter. Write what was heard for A, B and C, verbatim if you can, into this file under a new
heading "Listen, <date>", and say who listened.

## Budget

About 135 of 180 tool calls; tokens not measured by the session (estimate under the 380k ceiling, Inferred).

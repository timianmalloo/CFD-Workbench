---
id: handoff-w4-reader-notification
title: "W4 handoff after track E9: the notification works cold; a person's Narrator listen is what is left"
type: proof-pack
summary: "Track E9 (Ruling 323 option a): UiaRaiseNotificationEvent from the window root is received by a listener that holds only the window (3 of 3, ARM64), the announcer now raises it (red 0baaf44b, green 648b5b77), four cold rows pass with Narrator off and on, 58 of 59 rows pass with every row cold. Open: what Narrator speaks (no speech log) and PlanTracingStrip under a resting mouse."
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

## Open

1. **What Narrator speaks is not recorded.** UIA delivery to a cold client is proven; speech is not. Ruling 323 says W4 is
   complete when (a) is measured working cold, which this track did, and the ux-accessibility lens clears its veto. The
   script below lets a person record speech in about five minutes, if the lens or the owner asks for it.
2. **PlanTracingStrip, every row cold**: silent 3 of 3. The strip showed the real pointer's quiet tracing text
   (`At pointer: ...`), not the key's text. Inferred: the window's first pointer move under a resting cursor replaces the key's
   text when no walk delays the key. Not shown: what a user hears for `]` with the mouse resting over the plan view. Next step:
   run the row with the cursor moved off the window first; if it passes, the cause is the rig, else the strip's pointer rule
   drops the key's words (a product finding for the plan view).
3. Focus and notification at once: in Cold_GuidedStateText the notification (ImportantMostRecent) and the focus move to the
   Retry button arrive 1-2 ms apart. A reader may cut one with the other. Only a listen can tell (step C below).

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

See the track's return message for tool calls and tokens.

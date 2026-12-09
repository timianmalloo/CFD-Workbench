---
id: proof-w4-reader-notification
title: "W4 track E9: a UIA Notification from the window's root reaches a reader that has reached nothing"
type: proof-pack
summary: "Ruling 323 option (a). Spike: UiaRaiseNotificationEvent from Avalonia's window root provider is received by a listener that holds only the window element (no walk), and by one at desktop scope, 3 of 3 on ARM64. Then the announcer raises its words as that notification, red first, and the cold rows prove it."
status: active
owner: "@track-e9-reader-notification"
phase: implementation
tags: [w4, accessibility, desktop, red-first, uia, spike]
links:
  - { to: proof-w4-live-region-sweep, rel: depends-on }
---

# W4 track E9: the reader notification (Ruling 323)

Proof note for `feat/w4-reader-notification`. Reproduce with `bash docs/proof/w4-reader-notification/run-reader-notification.sh`
(Release build, the spike rows, then every out-of-process live-region row). Logs stay in the session scratchpad `e9/`.

## The gap it closes

Track E8 measured `announcerNode=False` with Narrator off and on: the shell announcer (a live TextBlock in the overlay layer)
raised nothing a reader could hear, because Avalonia 11.3 raises LiveRegionChanged only from a UIA node, and a node exists
only for an element a client has reached. A reader does not walk into the overlay layer.

## The contract (Verified, read before use)

- `HRESULT UiaRaiseNotificationEvent(IRawElementProviderSimple* provider, NotificationKind, NotificationProcessing,
  BSTR displayString, BSTR activityId)`: `UIAutomationCoreApi.h` line 784 in Windows SDK 10.0.26100, and the Learn page
  `nf-uiautomationcoreapi-uiaraisenotificationevent` (UIAutomationCore.dll, Windows 10 1709+).
- `NotificationKind`: ItemAdded 0, ItemRemoved 1, ActionCompleted 2, ActionAborted 3, Other 4. `NotificationProcessing`:
  ImportantAll 0, ImportantMostRecent 1, All 2, MostRecent 3, CurrentThenMostRecent 4 (5 is build 26100 only and unused).
  `UIAutomationCore.h` lines 806-823 and the Learn enum pages.
- The client side: `IUIAutomation5::AddNotificationEventHandler` is vtable slot 68 (3 IUnknown + 55 IUIAutomation + 6 + 2 + 2),
  counted in the C vtable of `UIAutomationClient.h`; CLSID_CUIAutomation8 `e22ad333-...`, IID_IUIAutomation5 `25F700C8-...`,
  IID_IUIAutomationNotificationEventHandler `C7CB2637-...`, all from that header.
- Avalonia.Win32.Automation 11.3.14, by reflection over the shipped assembly: `AutomationNode` and `RootAutomationNode` are
  `[GeneratedComClass]`; `AutomationNode.GetOrCreate(AutomationPeer)` and the `s_nodes` table hold the window's root node. Avalonia
  has no Notification call of its own. The node is exposed with a `StrategyBasedComWrappers` and queried for
  IID_IRawElementProviderSimple (`d6dd68d1-...`, `UIAutomationCore.h` line 972). Interop: `src/CfdWorkbench.Desktop/Shell/UiaNotification.cs`.

## Spike: measured (Release, ARM64 laptop, 2026-12-09)

Rows `UiaOutOfProcess_Notification_ColdWindowListener` and `_DesktopListener` (`tests/CfdWorkbench.Desktop.Tests/ReaderNotificationTests.cs`).
A MainWindow is shown. The listener process creates CUIAutomation8 and takes one element: the window from its HWND
(`ElementFromHandle`), or the desktop root (`GetRootElement`) without touching the window. It walks nothing. It subscribes to
Notification (20035) with TreeScope_Subtree, and to LiveRegionChanged, Name and focus. The app then raises one notification from the
window's root provider, Kind Other, Processing MostRecent.

| run | listener | received | displayString | kind | processing | activityId | HRESULT | root node existed before |
|---|---|---|---|---|---|---|---|---|
| 1-3 | window element, no walk | **yes** (3 of 3) | `Reader notification spike Spike<guid>` (exact) | 4 Other | 3 MostRecent | `CfdWorkbench.LiveRegion` | 0x00000000 | True |
| 1-3 | desktop root, window untouched | **yes** (3 of 3) | the same | 4 | 3 | the same | 0x00000000 | True |

Process and OS architecture Arm64 (printed by the row). The sender's AutomationId is empty: it is the window itself, which has
no AutomationId. "Root node existed before" is True even for the desktop listener: some client (the listener's own
subscription, or the shell) had sent WM_GETOBJECT for the window before the raise; the row does not say which (Inferred).

What it shows: a client that holds only the window, or only the desktop, receives the words, the kind and the processing.
What it does not show: that a screen reader speaks them. Narrator writes no speech log (see HANDOFF.md for the listen script).

Since 9aecfc0d the notification line also carries the sender's own HWND (`get_CurrentNativeWindowHandle`, slot 36), and the
spike rows require it to be the window's: `senderIsWindowRoot=True` in every run since.

## The product change, red first

- Red at **0baaf44b**: four cold rows (listener = the window element, no walk) must hear the element's words by a notification.
  `FAIL UiaOutOfProcess_LiveRegion_Cold_AlertBand InvalidOperationException: AlertBand reached the cold reader by silent, not by
  notification`, and the same for `Cold_AskAnswerText_FocusMovedAway`, `Cold_GuidedStateText`, `Cold_CfdCheckStatusText`. The
  overlay announcer raised nothing cold (E8's finding, now a failing row rather than a measurement).
- Green at **648b5b77**: `LiveRegionAnnouncer` raises its echo with `UiaNotification.Raise` from the window's root provider and
  no longer has an overlay TextBlock. A reader that had walked to that TextBlock would have heard every echo twice, so keeping
  it was not free. Mapping: Assertive to `ImportantMostRecent` ("presented to the user as soon as possible"), Polite to
  `MostRecent` ("when possible"); both keep the newest message of the source, and one pass already joins a window's texts into
  one message. Kind `Other` (4): the words are a state, not an item added or removed or an action completed. activityId
  `CfdWorkbench.LiveRegion`. The cold barrier is a notification with its own activityId and `All`, so it never supersedes.
- A walk-first row's verdict now prints `walk-first:<how>` (`walk-first:notification`, `walk-first:announces`,
  `walk-first:focus`). Only a cold row prints a bare verdict. Ruling 323: a walk-first row is never proof of a real reader.

### The cold rows (Release, ARM64)

| row | Narrator off (green run) | Narrator on (PID 5564, this track's) | words received | processing |
|---|---|---|---|---|
| Cold_AlertBand | notification | notification | `Live region check: the open failed.` | 1 ImportantMostRecent (Assertive) |
| Cold_AskAnswerText_FocusMovedAway | notification | notification | `The planform area S is 1079.1 cm2 and the aspect ratio is 7.51.` | 3 MostRecent |
| Cold_GuidedStateText | notification | notification | `The provider is limiting requests. Nothing changed. Retry in 12 s.` | 1 ImportantMostRecent |
| Cold_CfdCheckStatusText | notification | notification | `CFD check 74fc6847a933 finished: Failed (Meshing exited with code 1.)` | 3 MostRecent |

Every notification carried `kind=4`, `activity=CfdWorkbench.LiveRegion` and `root=True` (its sender is the window's HWND).

### Every `--uia-probe` part, alone (648b5b77 build)

| part | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 |
|---|---|---|---|---|---|---|---|---|
| s | 34 | 27 | 32 | 31 | 33 | 37 | 34 | 29 |
| pass / fail | 9/0 | 9/0 | 9/0 | 9/0 | 9/0 | 9/0 | 8/0 | 8/0 |

Verdicts of the 59 `INFO live-region` rows: 4 cold `notification`; walk-first 39 `notification`, 12 `announces`, 4 `focus`.

### Measurement: every row cold (`CFD_LIVE_REGION_ALL_COLD=1`, not a gate)

All eight parts, each row with a cold listener (the window element; the desktop root for the two rows heard there, which a
cold listener does not walk either): 53 `notification`, 3 `focus`, 1 desktop `notification`, 1 desktop `focus`, and
**1 silent: PlanTracingStrip**, 3 of 3 runs (58 of 59 rows heard cold). Its words at the end were `At pointer: ...`: the strip showed the real mouse
pointer's tracing text, which is quiet by design, so no notification was due. Walk-first it passes (`walk-first:announces`,
the key's `Point 5: ...` text). Inferred cause: without the walk's delay, the window's first pointer move under the stationary
cursor lands after the key and replaces the key's text (E8 saw the same text once, walk-first). Not shown: what a reader hears
for that key when the mouse rests over the plan view. Open item in HANDOFF.md.

### Narrator (best effort; no speech log exists)

Started with `narrator.exe` (PID 5564, 8 s before), the app's window in the foreground (`foreground=True`), the spike rows and
the four cold rows all pass, each notification's sender is the window's root (`senderIsWindowRoot=True`, `root=True`).
Narrator holds that same provider: there is one root provider per HWND (WM_GETOBJECT returns Avalonia's node for the window
peer, `rootNodeBefore=True`), and a reader always has the foreground window (Inferred from how UIA clients track focus, not
read from Narrator). Narrator was stopped with Ctrl+Win+Enter (`taskkill` is refused: it has UIAccess); none ran before or after.
What Narrator spoke is not recorded: HANDOFF.md has the five-minute listen script.

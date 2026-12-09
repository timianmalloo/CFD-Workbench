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

---
id: proof-w4-live-region-sweep
title: "W4 track E5: every LiveSetting text reaches a screen reader, read out of process"
type: proof-pack
summary: "Ruling 318: Avalonia 11.3 raises LiveRegionChanged only for a shown live TextBlock whose node a client reached. A shell-wide announcer echoes the texts it cannot raise; 18 out-of-process rows, red first; the LIVE-SETTING-UNHEARD lint."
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

## ux-accessibility review (Adversary, one agent, no edits) and the owner's ruling

Verdict **BLOCK**: one Blocker, two Majors. The owner's ruling on request req-01M9E03XXDHBB454Z40WKGWAHR (on main at fc2671c2)
chose option A: E5 joins as partial with the 31 names in `PENDING`, W4 is not complete, and track E6 adds those rows. All findings below go to E6.

| finding | severity | status |
|---|---|---|
| 31 elements have no out-of-process row (Ruling 318 b) | Blocker (Verified) | open; owner ruling, option A, track E6 |
| `Flush` drops a control scheduled while an ancestor is hidden (it is not put back into `Unheard`), so that text is never read | Major (Verified, code reading) | open, E6: `foreach (var c in due.Except(shown)) Unheard.AddOrUpdate(c, true);`, red first |
| the remedy needs a reader that has reached the announcer; every row walks the window first; no Narrator or NVDA run | Major (Inferred) | open, E6: a cold-listener row (subscribe with no walk) and one real reader pass. "A reader reaches it like any other element" above is Inferred |
| no check for double or repeated announcements; any IsVisible change re-schedules unheard texts app-wide | Minor | open |
| the announcer keeps its last message (scan mode can read it out of context) | Minor | open |
| with focus moved away, the announcer reads the answer without its citations and disclosures (they are in help text only) | Minor | open |
| `FocusResultLater` treats focus in a sidebar popup as "elsewhere"; the moved-away row failed once in a full run | Minor | open |
| joined messages have no sentence break; one Assertive source makes the joined message Assertive; the check takes its expected words from `MessageOf` | Nit | open |

## Residual risk (Inferred)

The checks walk the window before listening, as E4's did: a reader that never navigated to the announcer would not get its
event. Narrator and NVDA were not run. The announcer sits in the window's overlay layer, near the root of the tree.

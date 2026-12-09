---
id: proof-w4-guided-finish
title: "W4 track E4: the last guided items (section overlay, screen-reader reach, copy rows, trend red proof)"
type: proof-pack
summary: "Red-first ledger for track E4: the guided section overlay from the candidate bytes, the out-of-process UIA measurement that Avalonia raises no LiveRegionChanged for the Ask answer, focus as the fallback, COPY-994..1022, the trend check's mutant, and the FR-038 Desktop column."
status: active
owner: "@track-e4-guided-finish"
phase: implementation
tags: [w4, guided-assistant, desktop, red-first, accessibility]
links:
  - { to: proof-w4-guided-desktop, rel: depends-on }
---

# W4 track E4: the last guided items (Ruling 310 D3, Ruling 311)

Proof note for `feat/w4-guided-finish`. Reproduce with `bash docs/proof/w4-guided-finish/run-guided-finish-checks.sh`
(Release build, then E4's checks in `--wave11-ai` and `--uia-probe`).

## Red-first ledger (H10)

| item | check | red commit | red line | green commit | line |
|---|---|---|---|---|---|
| 1 section overlay (H7) | `GuidedDesktop_GAI06a_SectionOverlay_ProposedTokenPixel_GoneAfterDiscard` | `080d9adc` | `FAIL ... missing GuidedSectionCanvas` | `d3bf64b4` | PASS |
| 1 overlay a11y (review Major) | same check, peer part | `8c5d4c30` | `FAIL ... the overlay lists 16 vertices to a screen reader` | `204234b2` | PASS |
| 2 Ask answer | `UiaOutOfProcess_GuidedAskAnswer_ReachesScreenReader` | `080d9adc` | `FAIL ... AskAnswerText raised no LiveRegionChanged and does not hold keyboard focus (focus on [])` | `d3bf64b4` | PASS |
| 2 withheld notice | `UiaOutOfProcess_GuidedWithheldNotice_ReachesScreenReader` | `080d9adc` | `FAIL ... AskWithheldText raised no LiveRegionChanged and does not hold keyboard focus (focus on [])` | `d3bf64b4` | PASS |
| 4 trend | `GuidedDesktop_Fr038_Trend_TwoAppliedEdits_TwoRowsInOrder` | `f3dfbb96` (mutant: `RecordTrend` discards the row) | `FAIL ... the trend reads []` | `0e714748` (revert) | PASS |
| 3 COPY rows | `tools/check-copy-ids.py` | planted second `COPY-1000` row (not committed) | `COPY-DUPLICATE DESIGN.md: COPY-1000 has more than one row`, exit 1 | `4f199fe8` | `copy ids: 0 ... hit(s), 0 duplicate COPY id(s)` |

GAI-07a (`GuidedDesktop_GAI07a_SweepPreview_Overlay`) also requires that an outline-only edit shows no section overlay.

## Item 1: the section overlay (H7)

No Core change. `Desktop/Assistant/GuidedSectionPreview.cs` opens the accepted source and the candidate bytes each in a throwaway
`AuthoringSession` (`Open`, then `ProfileAt` per assignment, the same reader the section views use) and returns the first station
whose section differs. The preview card hosts a read-only `SectionCanvas` (`GuidedSectionCanvas`): the proposed section solid
3 px in `GuidedPreviewBrush`, the accepted section dashed, no control net, no vertex children in its automation peer, and the
name COPY-1022. It is hidden for an outline-only edit and on Discard and Apply. The check samples the pixel at the proposed point
farthest from the accepted section (`SectionCanvas.GuidedPreviewProbe`): equal to the token within 24 per channel with the
preview, not equal after Discard.

The first green attempt showed no canvas: `Open` refuses an operation id that is not a GUID (`DOC-ID`), and the helper's
`catch (ContractError)` turned that into "no overlay". The red check caught it; the operation id is now a GUID like the
controller's. Finding for the register (not filed by this track): a view helper that degrades a typed error to "show nothing"
hides a wiring bug until a pixel check reads it.

## Item 2: the Ask answer and the withheld notice reach a screen reader

**Measurement (out of process).** The `--uia-read-probe` reader gained a listen mode (`--listen`; the read columns are unchanged).
After the tree walk it registers `IUIAutomationEventHandler` for LiveRegionChanged (20024) and Notification (20035), and
`IUIAutomationPropertyChangedEventHandler` for Name (30005) and ToggleState (30086) on the window subtree, prints `UIAREADY`, and
prints one `UIAEVENT` line per event until the app writes `STOP`. The app then runs the real Ask flow (consent, Send, loopback
reply). Avalonia 11.3.14, Windows 11 (the developer machine; the shell reports `PROCESSOR_ARCHITECTURE=AMD64`, so the architecture of
the harness process was not separately confirmed), Release:

| element | subscriptions | LiveRegionChanged | Notification | Name changed | positive control |
|---|---|---|---|---|---|
| `AskAnswerText` | all S_OK | 0 | 0 | 0 | ToggleState x2 from `NavCadAssistantButton` |
| `AskWithheldText` | all S_OK | 0 | 0 | 0 | ToggleState x2; Name x2 from `PlanTracingStrip` |

So Avalonia raises no UIA live-region or notification event for these `LiveSetting="Polite"` texts on Windows (Verified for
these two elements). Registering FocusChanged through the generic handler returned `0x80070057`; that event needs its own API.

**Fallback.** Both texts are `Focusable` and take focus when shown (`FocusLater`, as E3 did for previews). The checks read
`HasKeyboardFocus` and a non-empty Name from the other process.

## Item 5: FR-038 table

`docs/specs/guided-ai-assistant.md`: the FR-038 table gained a Desktop column holding E3's check names. No other cell changed.

## Item 3: COPY rows

COPY-993 was already E's "Preparing preview…" row, so E3's guided strings are COPY-994..1021, and the overlay name is COPY-1022.
All are approved per Ruling 311 Q1. COPY-988..993 stay proposed: they are E's earlier rows, outside this item.

## Item 6: ux-accessibility Minors

Fixed: "Ready · model" now lives in a copy class (`GuidedCopy.Ready`, COPY-1021).
Left open (from E3's ledger): per-step fallback copy for a failure without a message; hold-policy radios not labelled by their
heading; "Use <max> mm" does not name the dimension; heading semantics; the Do with AI disabled reason is help text only;
24 px targets against the spec's 32 px.

## ux-accessibility re-review (Adversary, one agent, no edits)

Verdict **PASS-WITH-CONDITIONS**, no Blocker. Two Majors:

| finding | severity | status |
|---|---|---|
| the overlay's peer listed the accepted vertices as editable and was unnamed | Major | fixed red-first, `8c5d4c30` to `204234b2` |
| other LiveSetting-only texts stay silent (the Ask refusal through `ShowState(..., canRetry: false)`, `GuidedRefusalText`, `BaseDriftText`, goal and candidate summaries, `GuideStatusText`) | Major (Inferred) | **open**, see below |
| no pixel proof of a focus indicator on the focused TextBlocks | Minor | open |
| `FocusLater` takes focus even if the user moved it during the wait | Minor | open |
| the focused answer's name omits citations and disclosures | Minor | open |
| the overlay shows only the first changed station and does not say which | Minor | open (the name now states the thickness scale) |
| contrast: 7.95:1 on the viewport in Light/Dark, 10.8:1 in High Contrast; dashed vs solid is the non-colour cue | Nit | passes |
| a read-only tab stop per answer; LiveSetting kept (double announcement if Avalonia starts raising) | Nit | open |

Open Major, written rationale: E4's item named the Ask answer and the withheld notice, and the measurement covers those two.
The finding is a class (every LiveSetting-only text, here and in the assistant dialogs). It needs the listener run per element
and a sweep, not a two-element patch. Next step: run `ListenOutOfProcess` over each LiveSetting text in `Desktop/`, then route the
silent ones through focus or a peer-raised Notification. The soft veto stands until then; the owner decides.

## Gates

Release, one suite flag at a time (logs outside the repo), on `4f199fe8`; the suites the later overlay fix touched were rerun
on `204234b2`:

- 36 runs (35 ring flags and parts plus `--theme-evidence`): exit 0 each, FAIL 0. SKIP 1: `Measure_DocumentAtCap_OpenSavePeak`
  (measurement-only), the same as main's ring log (1).
- PASS-name diff against main's ring log (`.tmp-tests/Desktop-harness.log`, copied): main 1119, branch 1125, 0 missing. New: the
  section overlay check, the two UIA checks, and three `ThemeMatrix_*` names from `--theme-evidence`, which the ring log does not run.
- Rerun on `204234b2`: `--wave11-ai` 50 PASS, `--uia-probe` 7 PASS, `--section-editor` 75/74/74 PASS, `--theme-evidence` 19 PASS; FAIL 0, SKIP 0.

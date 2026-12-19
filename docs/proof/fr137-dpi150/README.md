---
id: proof-fr137-dpi150
title: "FR-137 at 150 % DPI: six Desktop checks repaired (two product layout defects, four test oracles)"
type: proof-pack
summary: "At RenderScaling 1.5 with UseLayoutRounding, six Desktop and readiness checks failed. The Save dialog name box changed by a device pixel and a fact's digits ended 1.0 DIP left of an input's: both are product defects, repaired in the product. The other four were whole-DIP arithmetic in the tests (camera pan equality, frame and gutter probes, baseline tolerance, the 1500x870 reference). Red-first and green numbers for each."
status: active
owner: "@t4b-fr137-dpi150"
phase: implementation
tags: [windows, dpi, layout-rounding, fr-137, desktop-tests]
links:
  - { to: rulings, rel: depends-on }
  - { to: proof-wri-investigation, rel: relates-to }
---

# FR-137 at 150 % DPI

**Question (Ruling 360).** Do the six 150 % failures of the Desktop and readiness rings go green without lowering a design or
accessibility floor? **Answer.** Yes, at 150 %. The run was at `RenderScaling = 1.5`, `UseLayoutRounding = true`
(`SCALE_CONTEXT ... RenderScaling=1.5 PrimaryScaling=1.5 UseLayoutRounding=True` on every run). 200 % is argued from whole device
pixels, not run on this machine.

One device pixel is 1 / 1.5 = 0.667 DIP. A 1 DIP border is `Round(1 * 1.5) = 2` device pixels (1.333 DIP); 3 DIP padding is 4 px;
a 2 DIP border is 3 px. Border, padding and margin each round on their own.

**Method.** Red-first: the Release build of `main` plus the change under test, run as
`CfdWorkbench.Desktop.Tests.exe --harness --<suite>` with `CFD_TEST_ONLY=<check prefix>`. Green: the whole suites below. The
reproducing script is [`reproduce.sh`](reproduce.sh) (Git bash).

| # | Check | Red (before) | Green (after) | Change |
|---|-------|--------------|---------------|--------|
| 1 | `SaveDialog_Error_RenderedThenClearedOnRetry` (`--section-editor`) | `NameBox` 33.333 DIP (50 px) empty, 32.667 DIP (49 px) once typed or in error | 33.333 DIP (50 px) empty, typed, in error and cleared | **Product.** `SaveSectionDialog.axaml`: `NameBox LineHeight="19"`. The presenter line was 19.33 DIP empty and 18.67 with a glyph run, so the box was a pixel taller until the first character; the error never moved it. The test now also asserts the cleared state. |
| 2 | `View3d_PointerBindings_TrackpadPansPinchAndWheelZoomMiddleAndShiftDragPan` (`--views`) | middle-drag target X `0.16229773452279583` against `0.1622977345227961` (2.7e-16) | pass | **Test.** Middle-drag and Shift-drag use `Close(...)` as the three lines above them do; the plain-drag `Equal(start, fixture.Camera)` stays bitwise. |
| 3 | `PropertiesPane_Density_DecimalsAlignAcrossFactsAndInputs` (`--properties-cells`) | input digits end 218.33 DIP (327.5 px), fact 217.33 (326 px): 1.0 DIP apart | input 218.33 (327.5 px), fact 218 (327 px): 0.33 DIP, tolerance 0.687 (one device pixel + 0.02) | **Product + test.** `PropertiesPane.axaml.cs`: the fact text sits in a `Border` with a 2 DIP right border and 3 DIP right padding, as an input does (3 + 4 = 7 px); the style's single 5 DIP padding (7.5 px) is cleared on the text. Retires `assume: DPI-A item 6`. The remainder is the glyph advance, bound to one device pixel. |
| 4 | `PropertiesPane_Density_UnitOnValueBaseline` (`--properties-cells`) | input 143.87, unit 144.54, label 144.54; fact 120.54 / 120.54, tolerance 0.5 | same numbers, tolerance `DevicePixelTolerance` = 0.687 | **Test.** The `TextBox` and `TextBlock` templates each snap to whole device pixels (a 21 px line centred in a 36 px row is 7.5 px), so a pixel of difference is the layout, not a row padding. Bound: one device pixel; 0.5 DIP at a whole scale (not loosened at 100 % or 200 %). |
| 5 | `ModelArea_Views_SeparatedByGutterAndFramed` (`--readiness`) | `Light Plan + 3D: the view 1051.33,50.67,346,922.67 has no 1 px line-colour frame on its left edge` | all six theme and layout cases: 2 device px frame on every edge, first pixel inside is not the line colour, 6 device px (4 DIP) canvas gutter ending at the next frame; one view fills the area with the 2 px frame | **Test.** The probes are device pixels from the rounded slot edges: `framePx = Round(1 * scale)`, `gutterPx = Round(4 * scale)`; the old probe stepped 1 DIP and landed inside the slot. |
| 6 | `Analysis_FourViews_At1280x800_AndGeometryUnchangedAt1500x870` (`--readiness`) | a view 570.667 x 278 against 572 x 280 (the `- 2` frame and the whole-DIP reference) | a view 570.000 x 277.333 against 570 x 279; width exact | **Test.** The floor (320 x 240), `HeightFor` and Find alpha clearances are unchanged. The view is the frame minus `2 * Round(1 * scale) / scale`; the 100 % reference (613 x 275) takes its rail and host width, and `3 * (border - 1)` for the two dock borders and the frame. Height keeps its 1 DIP and adds one device pixel for the conditions band (41.33 DIP). |

The measured geometry at 1500x870: host 1500 x 870, rail 84, model view 1149.333 x 605.333, band 41.333, plan content
1149.333 x 564, frame 572.667 x 280 (the run prints it as `MEASURE area-geometry`).

## Other gates

| Gate | Result (150 %, Release) |
|------|--------|
| `--properties-cells` | 26 PASS, 0 FAIL |
| `--views` | 113 PASS, 0 FAIL |
| `--readiness` | 104 PASS, 0 FAIL |
| `--section-editor` | 222 PASS, 1 FAIL: `Section_EachLanding_RefreshesModelAreaOnce` (`ModeFinishButton` disabled then enabled). **Not one of the six and not caused here:** the same suite on `main` at `a872022b` fails it too, and it passes alone (`CFD_TEST_ONLY=Section_EachLanding_`). The six pass in the suite, and `SaveDialog_Error_RenderedThenClearedOnRetry` fails on `main` in the same run. |
| `CFD_TEST_ONLY=SettleWait_SourceScan --controller-shell` | 1 PASS (the `GroupDragTests.cs` `// settle-only:` delta is 0: the file is untouched) |
| `xaml-token-lint.py --root . src/CfdWorkbench.Desktop` | clean, no token findings |
| `check-event-subscribers.py` | 65 events, 0 findings |
| `check-docs.py` | one finding: `index_drift: file not in index: proof-fr137-dpi150`. `docs/docs-index.js` is a `coord-regen` derived file, so the join regenerates it; nothing else fails |

## Residual risk

- 200 % and 100 % were not run here; the new probes use `Round(1 * scale)` and whole-pixel steps, which are exact at whole scales.
- The 1500x870 height reference carries one DIP of its own slop from before the dock (it is 1 DIP at 100 %); the 150 % bound is
  1.687 DIP. A tighter reference needs a fresh 100 % measurement.
- The three x64 `--uia-probe` items of FR-137 are not touched.

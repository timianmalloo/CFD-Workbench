---
id: ui-review-design-punchlist-2026-12-20
title: "CFD Workbench · Studio, Wing and solver setup UI review · 20 December 2026"
type: doc
status: in-review
owner: Product and UX
phase: ui-design
tags: [ui-design, studio, wing, solver-setup, accessibility, wave-3]
links:
  - { to: design-language, rel: depends-on }
  - { to: spec-cli-centric-cfd-studio, rel: documents }
  - { to: spec-ai-multi-section-wing-goal-seeking, rel: documents }
  - { to: forensic-review-rev2-backlog, rel: relates-to }
  - { to: defect-classes, rel: relates-to }
  - { to: rulings, rel: relates-to }
review-by: "2027-03-20"
summary: >-
  A source review of the 15–20 December Windows experiences. The first fix prevents
  a screened-out wing from becoming the working design. Includes measured detector
  coverage, a native proof plan and 29 proposed engineering checks in four tracks.
---

# A designer needs to know which result still applies

## 1. Executive summary and archetype fit

**Verdict · Hold acceptance for independent review.** A designer can type the slug of a wing that failed screening. The promotion path checks the bytes and geometry, then can open or apply the wing without testing its screening verdict. Fix this first with **FR-173**. Then protect the same decision in Studio. Mark results that predate a revised answer, show the whole sweep before consent, and keep fresh water and salt water separate in Compare.

**Keep** the single command editor, full selectable receipts, explicit run consent and one chart at a time. The licence gate already explains why acceptance is disabled. Its open question is whether a person using the keyboard or a screen reader can find the remaining terms. The suggested P1 changes protect decisions that can change geometry, start work, misrepresent a result or incur charges. §3 traces the evidence and §5 assigns the red tests.

**Scope and confidence.** T1, `ui-design` review, seat `t15-ui-design-audit`, 2026-12-20. Verified source snapshot `7d3063c9393cfcab3e1bd485cfb6c982b2542c2c`. The 15–20 December change window includes study reopening `177122c2`, sweep and compare `c8007b8f` / `99c96435`, unattended setup `e2973dad`, Studio `c68d465c` / `058e88b7` / `9a8d81d4`, Wing `01c62be0`, grill `6c0a937d`, runs storage `302970ce` and licence repair `b60d4115`. The allocation follows [Ruling 365](../notes/rulings.md) lines 3091–3117. FR-073 reserves the host for the solver. No application, build, test assembly, network model evaluation or simulation was launched for this review. **Verified** means observed source, calculation or detector result. **Inferred** marks predicted effects. **Flagged** means proof is outstanding.

### Direction before layout

A hydrofoil designer, wary of losing a working foil after a long solve, wants to change one condition, compare like with like and decide whether to adopt a result. Aim for **precise ↔ vague**, **calm ↔ noisy**, **reversible ↔ final**. Borrow Jupyter's input/output lineage, ParaView's linked spatial inspection and Onshape's revision context. Use the MIT WinUI Gallery for controls and MIT PowerToys for palette conventions as pattern references only. Avoid a second chat shell, decorative KPI tiles and color-only proof.

* **Type** · Keep prose readable in the stream. Use lining tabular figures, right-aligned by unit, to reveal small differences.
* **Color** · Reserve teal for action and the guided accent for assistance. Keep the scientific field scale independent of chrome and pair warnings with words.
* **Space** · Place command, consequence and repair together. Leave a larger interval between turns. Give the viewer the larger share for parallel inspection.

The evidence path is **brief / setup → confirmed inputs → study, run or candidate identity → validity and lineage → viewport, table, stream and console → accept, revise or recover**. One comparison row represents one physical operating point, one stated trim and two named revisions. Values and ratios are non-additive across points. A changed answer invalidates dependent decisions while the old facts remain inspectable. Never derive a requested load from achieved lift.

### Archetype check · grammar G1–G16 and catalog §G

[Studio Part B and C](../specs/cli-centric-cfd-studio.md) lines 262–268, 302–351 and 359–416 and [Wing Part B and C](../specs/ai-multi-section-wing-goal-seeking.md) lines 263–313 and 344–375 share `IndustrialCliStudio`. The [design language](../../DESIGN.md) lines 1985–1990 and Ruling 359 take precedence over the older 40:60 split and collapsed receipt treatment. Preserve 38:62, wrapping, selection and Ctrl+C. Ruling 357 (lines 2861–2878) scopes the shipped Wing verbs to an offline slice. Mark richer Part C interactions as delivery gaps.

| Working context | Reading and entry test | Fit and governing focal point |
|---|---|---|
| Studio and grill | Enter one answer at a time, G3 notebook with B1 keyboard entry and D1 conversation. Inspect G1 geometry and G2 flow together. | Fits while answers remain attached to the result. The current question or blocking action owns focus. Compare must make the paired point readable across columns. |
| Wing | Serial brief and strategy feed a parallel G1/G2 decision in the same G3 shell. | Incomplete. Scanning stacked receipts and retyping a slug breaks comparison. Select one candidate to drive both evidence and preview. |
| Setup and Run | Serial guided steps with a consent gate and diagnostic detail, then parallel G2 queue and selected-run evidence. | Keep the A3 branching diagnostic wizard inside the H1 Windows utility shell, with detail subordinate to the next safe action. Preserve an interrupted step on return. |

Compact signatures below express the existing intent in the pack vocabulary. G1–G4 pair each route with concrete controls above. G5–G9 separate input, temporal state, persistence and feedback. For G10–G13, reading a row back must recover its action and destination. G14–G16 keep local specializations in `x-` facets. Catalog G4 computational spreadsheet, G5 uncertainty explorer and G6 multi-panel data terminal do not describe the primary job here. A slash prefix alone does not determine the layout.

```text
Studio { Type:Hybrid; Arch:Streaming; Layout:NotebookCells; Density:Compact; Nav:CommandPalette; Viewport:DesktopBound; Input:KeyboardFirst+PrecisionPointer; Sync:LocalFirst; Persistence:LocalDevice; Feedback:Confirmed; Motion:Micro; Pacing:UserDriven; Transition:HardCut; A11y:WCAG_2.2_AA+ReducedMotion; x-view:"G1+G2"; }
Wing { Type:DSS; Arch:SpatialBounded; Layout:ViewportWorkbench; Density:Compact; Nav:CommandPalette; Viewport:DesktopBound; Input:KeyboardFirst+PrecisionPointer; Sync:AsyncPipeline; Persistence:Session; Feedback:Confirmed; Pacing:UserDriven; A11y:WCAG_2.2_AA+ReducedMotion; x-parent:"Studio"; }
Setup { Type:GuidedJourney; Arch:StateMachine; Layout:FormWizard; Density:Comfortable; Nav:Stepper; Viewport:DesktopBound; Input:KeyboardFirst+PrecisionPointer; Sync:AsyncPipeline; Persistence:LocalDevice; Feedback:StrictValidation; Pacing:LockedUntilValid; A11y:WCAG_2.2_AA+ReducedMotion; x-detail:"diagnostics"; }
```

| Stage 1 trigger | Decision | Union applied |
|---|---|---|
| UI-T1 | Fires · experts compare quantities | TQ1–TQ12, §G. Trace physical units, uncertainty, perceptual scales, provenance, stale state and cost of long streams through §3. |
| UI-T2 | Does not fire | 0 generated imagery, persona or video assets in this review. No generated interface or asset manifest. |
| UI-T3 | Fires · keyed assistance, live evaluations, offline strategy | U13–U15a. Distinguish capability, egress, meter, wrong answer, uncertainty, refusal, cancellation and recovery. |
| UI-T4 | Fires · native client | `native-desktop`, `windows` x64 and ARM64, `avalonia` 11.3.14 Fluent, .NET 10, Windows UI Automation (UIA). Direct unsigned Windows EXE folder for local distribution. `CfdWorkbench.Desktop.csproj:3-15`, `tools/package-application.py:29-35`. No Store or signing clearance inferred. |

Use Microsoft's [Windows keyboard interactions](https://learn.microsoft.com/en-us/windows/apps/develop/input/keyboard-interactions) for logical Tab order, visible focus and arrow navigation within controls, and [Windows contrast themes](https://learn.microsoft.com/en-us/windows/apps/design/accessibility/high-contrast-themes) for system contrast changes. Apply [WCAG 2.2 target size](https://www.w3.org/WAI/WCAG22/Understanding/target-size-minimum.html) with its exceptions. §4 carries the native proof pack from `docs/ai-forward-pack/templates/native-ui-proof-pack.template.md`. The optional `docs/knowledge/native-client-ui-design/` directory was absent here.

## 2. Stage 3 · deterministic measurements

### Detector receipts

Pinned Python 3.15.3. Checked both command interfaces with `--help` before choosing flags. Run from the repository root. The first three scripts live in `docs/ai-forward-pack/scripts/`. Counts come from the scripts' file selectors and matching inputs, separately from stdout. No finding was suppressed.

| Invocation after `python` | Observed corpus | Exit | Exact output or measurement |
|---|---|---|---|
| `design-lint.py DESIGN.md --strict` | 1 design file | 0 | `clean - all token references resolve (0 warning(s)).` |
| `ui-craft-gate.py src/CfdWorkbench.Desktop --a11y-obligation --gate --markdown` | **0** supported files | 2 | Refusal below. No native craft verdict. |
| `ui-craft-gate.py` with both mockups, full command below | 2 HTML files | 0 | **Major 3 · Minor 3**. Token discipline 3, Hierarchy, rhythm & space 2, Generic-AI-look tells 1. |
| `xaml-token-lint.py src/CfdWorkbench.Desktop` | 38 AXAML | 0 | `clean - no XAML token findings` |
| `tools/check-copy-ids.py` | 8 Copy.cs files, 38 AXAML and 1 DESIGN.md, 1,215 matching registry rows | 0 | `copy ids: 0 internal id or jargon hit(s) in user copy, 0 duplicate COPY id(s)` |
| `tools/check-live-regions.py` | 111 C# + 38 AXAML = 149 production files, 51 uses, plus `LiveRegionUiaTests.cs` registry | 0 | `live regions: 0 LiveSetting use(s) without an out-of-process check` |

```text
ui-craft-gate: nothing scanned: src/CfdWorkbench.Desktop: nothing in it is a type the detector reads
  The detector reads .astro .css .htm .html .js .jsx .less .sass .scss .svelte .ts .tsx .vue. A detector that scanned nothing is not a passing gate (CD9).
```

The default ARM64 engine stopped at checksum availability. The explicit x64 engine succeeded under emulation with installation scripts disabled. The detector reads HTML and excludes AXAML. Its six results apply only to the two design references.

```text
python docs/ai-forward-pack/scripts/ui-craft-gate.py docs/mockups/cli-centric-cfd-studio.html docs/mockups/solver-setup.html --a11y-obligation --gate --markdown --impeccable "npx.cmd --yes --ignore-scripts --force --package=@impeccable/cli-windows-x64@0.1.51 -- impeccable-windows-x64"
```

| Exact rule | Count | Severity | Repository-relative locations and disposition |
|---|---:|---|---|
| `design-system-color` | 3 | Major | `docs/mockups/solver-setup.html:96` twice, `:98` once. See FR-188. |
| `cramped-padding` | 2 | Minor | `docs/mockups/cli-centric-cfd-studio.html:808,884`. See FR-189. |
| `side-tab` | 1 | Minor | `docs/mockups/cli-centric-cfd-studio.html:850`. See FR-189. |

CD9–CD14 limit the inference. A registered live-region use says nothing about a missing announcement. Token lint checks references. A usable focus path, truthful chart and timely feedback each need a separate test.

### DX23 inventory

Counts describe source declarations at this snapshot. Each Button, ToggleButton, TextBox, GridSplitter, Slider, Expander, ComboBox or ListBox opening tag counts once, including hidden alternatives and the read-only payload box. Reused children count once in their own row. Dynamic rows, generated descendants, menus and internal template parts are outside this census. Foci are action candidates (`Classes="primary"`) and the intended simultaneous focus for the named state. Actual gaze and mount timing are unmeasured.

| Surface and state | Controls | Panes or sections · focal points | Direct size values in DIP · distinct named brushes | Load sites at mount or first bind |
|---|---|---|---|---|
| Studio candidate · `StudioWorkspaceView.axaml:204-672` | 54 = 35 buttons + 14 toggles + 2 text boxes + 2 splitters + 1 slider | 2 main panes + 1 collapsible side pane. 4 primary declarations, 1 editor target when idle. | 0 direct sizes, 13 brushes | 1 preference load if configured, 1 lazy template parse on demand, 2 evaluation-gate refresh sites, 1 session read and 1 guarded flow restore on session entry. |
| Wing in Studio · `StudioWorkspaceView.Wing.cs:45-52,670-755` | 0 additional fixed controls, 4 workflow verbs plus help | 1 receipt region, 0 dedicated candidate plots. 0 new primary controls, 1 next-command hint on success. | 0 additional direct sizes or brushes | 0 Wing searches on mount. Strategy and goal-seek start on demand. |
| Revise, sweep and Compare · `StudioWorkspaceView.Table.cs:36-60,141-166` | Included in Studio. 3 chart sources in the plotted-values table. | 2 grill stages + distinct edit questions. 1 active side chart of 3. 1 decision per question. | Inherited from Studio | 1 possible extra session read per proof projection, 1 ledger and 1 studies read on comparison. |
| Guided setup · `SolverSetupView.axaml:75-252` | 27 = 21 buttons + 1 toggle + 4 expanders + 1 text box | 1 serial route, 4 disclosure sections. 6 primary alternatives, 1 next-step target in consent. | 2 (12, 13), 9 brushes | 1 initial empty projection, 1 service projection on bind. Survey starts on action. |
| Run · `RunWorkspaceView.axaml:18-192` | 11 = 9 buttons + list + combo | 2 work areas, queue and details. 1 primary Run action. | 2 (12, 13), 9 brushes | 1 conditional substrate qualification when unready, 1 ledger read with an open foil. |
| Folder · `RunsFolderPanel.axaml:8-20` | 2 buttons | 1 shared section. 0 primary declarations, 1 change action with conditional reset. | 1 (12), 4 brushes | 2 reads per instance through construction and attachment, then another on visible ancestor transitions. |

**Load evidence** · `ShellHost.cs:96-111,129-163,629`, `StudioWorkspaceView.axaml.cs:145-154,213-232,281-291,326-365`, `SolverSetupView.axaml.cs:31-105,158-188`, `RunWorkspaceView.axaml.cs:206-227`, `RunsFolderPanel.axaml.cs:27-29,51-53,75-85`. Zero direct model requests in these mount paths. Conditional calls and repeated refreshes are separate from observed I/O counts.

**Redundancy** · 94 declarations across four files. Two prompt placements share one editor. One selected chart can coexist with three table sources. Two hosts reuse one folder control. Setup has separate single-step and remaining-steps actions. Consolidate stale actions and competing status labels before removing legitimate modes. The four files use resources for 48/48, 112/112, 75/75 and 8/8 explicit Foreground, Background, BorderBrush, FontSize, Stroke, Fill or CaretBrush attributes respectively (243/243). Style-mediated text includes 11, 12, 13, 14 and 18 DIP (`Styles.axaml:179-194,387,465-470,510,556,736-747`). Counts exclude literal brush property names and do not cover C# drawing.

**Token contrast** · Computed from opaque sRGB tokens in `Styles.axaml:25-168` with linearized relative luminance and (lighter + 0.05) / (darker + 0.05). Values in Light / Dark / High Contrast order. Minima are across Canvas, Surface and SurfaceSoft. Check 4.5:1 for small text and 3:1 for essential boundaries and state cues.

| Pair | Light | Dark | HC | Decision |
|---|---:|---:|---:|---|
| Ink minimum | 12.71 | 10.11 | 21.00 | Keep |
| Muted minimum | 5.34 | 6.27 | 21.00 | Keep |
| Primary minimum | 5.31 | 6.89 | 17.62 | Keep on these surfaces |
| Warning / Danger minima | 5.08 / 5.66 | 7.02 / 6.51 | 17.62 / 17.62 | Pair with explicit labels in HC |
| OnPrimary on Primary | 6.29 | 9.72 | 17.62 | Keep |
| OnSelection on Selection | 12.42 | 8.42 | 17.62 | Keep the paired foreground |
| ViewportInk on Viewport | 13.81 | 13.81 | 21.00 | Keep |
| Splitter Line on Canvas | 1.36 | 2.38 | 21.00 | Too faint as the only identifying mark |
| FocusRing on Canvas / Viewport | 5.59 / 2.45 | 9.72 / 9.31 | 17.62 / 17.62 | Test both edges. Provide a contrasting inner edge on graphite. |

These are token pairs. Actual adjacency, hover templates, alpha, disabled controls and high-contrast system overrides require pixels. No AA sign-off follows from this table.

## 3. Stage 4 · structure before surface

Each ID below maps to one row in §5. **P1 / 4** blocks safe use of the affected path. **P2 / 3** is major, including the accessibility and token floors. **P3 / 2** is a smaller usability or reference repair. The evidence column is verified against source. Confidence **H** means direct evidence of the gap, **M** means the predicted user impact needs a native trace or specific fixture. Relative basenames resolve under `src/CfdWorkbench.Desktop/` in Studio, Shell, Run, SolverSetup, Notebook, Assistant or Sweeps. §5 supplies exact ownership. Other project sources use Core, Analysis or Cli under `src/CfdWorkbench.`. Spec line numbers refer to §1.

### 3.1 Archetype and information architecture

| ID · dimension | Location | Severity | Evidence (Verified) | Concrete fix | Confidence |
|---|---|---|---|---|---|
| FR-174 · Parallel comparison | `StudioWorkspaceView.Wing.cs:670-716,717-755`, `WingReportModels.cs:46-119`, Wing C:355–375 | P2 | Stacked output already gives seed, feasibility count, Pareto, dominated and infeasible labels, drag in N at Ncrit 2 and 4, critical speed and proxies. A failed row gives only a generic guard message. The next hint names the first feasible slug. | Bind a keyboard-selectable Pareto table to candidate identity. Show guard reason, warnings, trim basis, confidence and rule citations before the score. Link selection to preview. Keep an explicit no-feasible state. | H |
| FR-170 · Return to a study | `StudioWorkspaceView.axaml.cs:4724-4753,4786-4814`, `StudioWorkspaceView.Sweep.cs:116-127,155-174` | P2 | Live points have chips. Reopen loads the newest matching bundle and counts other turns via SimReqId. The sweep listener passes null for that ID. The L/D curve already breaks at gaps. | Reconstruct the selected study by study, case and run IDs. Give each point a labeled chip with status. Preserve missing and failed positions, current selection and curve breaks. | H |
| FR-181 · Discovering the plotted point | `StudioWorkspaceView.SidePane.cs:27-60`, `StudioWorkspaceView.axaml:654-672`, `StudioWorkspaceView.Table.cs:55-60,71-115`, `StudioWorkspaceView.Sweep.cs:170-174` | P2 | First arrivals can select a chart until the designer chooses one. Next run resets that preference. The hidden chip names the pane. Plotted rows collect populated models, including inactive ones. The curve carries no selectable table rows. | Lead the table with the active chart and point. Name other sources as available. Expose active chart and new data on the collapsed toggle. Keep the all-series parity check. | H |
| FR-185 · Restart recovery | `SolverSetupView.axaml.cs:81-88,265-267`, `ShellHost.cs:361-380,1329-1346`, `docs/design/guided-solver-setup.md:146-159` | P2 | Restart later reports status. Reopening setup binds the service and can resume. The reviewed launch path offers no pending-attempt entry. | Read pending state once at shell readiness. Offer “Continue solver setup” and “Later”, naming the next step and elevation. Recheck the environment on entry. Never auto-run. | H |

### 3.2 Task flows and complete states

| ID · dimension | Location | Severity | Evidence (Verified) | Concrete fix | Confidence |
|---|---|---|---|---|---|
| FR-173 · Eligibility before mutation | `StudioWorkspaceView.Wing.cs:283-331,339-419,465-548`, `MultiFidelityGoalSeeker.cs:649-671` | P1 | Lookup accepts any matching slug. A failed candidate can carry the strategy's valid bytes. Chunk, digest, parse and certified surface checks do not inspect `Feasible`. The open-new and replace-current paths both follow. | Require a feasible candidate from the current report before either route. Show its refusal and repair. Keep every integrity check. Allow feasible dominated choices with their real label. | H |
| FR-177 · Preview, lineage and reversal | `StudioWorkspaceView.Wing.cs:23-25,260-262,368-419,445-450`, `StudioWorkspaceView.axaml.cs:357-391,4371-4375`, `StudioCopy.cs:438-443` | P1 | The report is held on the view. Replacement takes the base at promotion, supplies empty DiffRows and calls Apply. Identical geometry has a no-op path. Successful edits can already expose Undo. | Bind the report to session, brief, revision and seed. Disable stale promotion and offer rerun. Make Preview one action from a row. Show the geometric delta before a separate Promote action. Name the revision Undo restores. | H |
| FR-161 · Revised evidence | `GrillTreeEngine.cs:218-237`, `StudioWorkspaceView.axaml.cs:431-450,2997-2998,4442-4469,5103-5155`, `StudioWorkspaceView.Table.cs:141-168,177-238`, `StudioGateRules.cs:30-44,78-93`, `StudioProofAndNarrative.cs:105-113` | P1 | `stiffness_tension` belongs to Stage 1. `EditGrillCard` handles separate edit choices. A flagged P1 answer can meet the gate. Both Revise paths exist. Previously met P3–P5 gates can become out of date. The headline changes and detail sits in a tooltip. Flow availability tests viewport staleness and running state. | Put “Earlier setup · P3–P5 out of date” beside affected results and the next solve, with the changed answer and next required step. Distinguish geometry freshness from proof validity. Preserve unaffected gates. | M |
| FR-162 · Sweep consent | `StudioWorkspaceView.Sweep.cs:67-85`, `StudioWorkspaceView.axaml.cs:1180-1181,2733-2745,4502,5181-5200`, `StudioWorkspaceView.Table.cs:206-238` | P1 | Setup reduces the sweep to its first point. Confirmation consumes a separate pending array of all speeds. The “no” branch clears the step. Revise can reopen a draft. | Show the whole ordered speed list, count, stop policy and common inputs at confirmation. Bind pending intent to that draft and discard it on rejection, replacement and session change. | M |
| FR-171 · Completion and sampling | `CfdCasePipelineService.cs:529-561`, `CfdRunProgress.cs:12-21`, `StudioWorkspaceView.axaml.cs:4630-4639,4653-4666`, `StudioSolveConsole.cs:343-379` | P2 | The terminal solver state precedes SampleFlow. A live monitor can mask ordinary notes. Desktop checks FlowError, while the sampler has its own failure. Console also lacks that phase. The 14 minutes are historical (backlog line 133). | Report “Solve complete · sampling velocity” with elapsed time. End with separate solve and sample outcomes, including a repair for missing flow. Preserve a valid force result. | H |
| FR-172 · Same solve in two clients | `StudioSlashCommandParser.cs:521-524`, `StudioSolveConsole.cs:55-78,136-151`, `StudioSolvePlan.cs:53-69` | P2 | Desktop explicitly refuses the three water/depth flags accepted by console. The plan checks the operating envelope after trim. | Share parsing and validation for `--water`, `--water-temp` and `--depth`. Echo units, source and scope in confirmation. Preserve post-trim refusals and the FR-160 boundary. | H |
| FR-186 · Retention and feedback | `RunsFolderPanel.axaml:8-20`, `RunsFolderPanel.axaml.cs:51-53,75-120`, `RunCopy.cs:133-145`, `RunWorkspaceView.axaml.cs:563-564` | P2 | Cancel leaves the choice alone. Refusal rereads state. Success says old runs stay and describes the newest three whole per wing and pruning above 20 GB. Current-root reads leave old-root reopen and trimming unclear. | Name both consequences for change and reset. Keep validation visible until resolved. Replace an obsolete success message on refresh, then announce only the effective state. | H |

### 3.3 Technical decisions · TQ1–TQ12

| ID · dimension | Location | Severity | Evidence (Verified) | Concrete fix | Confidence |
|---|---|---|---|---|---|
| FR-179 · Comparable water | `StudioRevisionCompare.cs:117-125,169-185`, `RunRecord.cs:65-76`, `RunCopy.cs:43-44` | P1 | The key rounds speed and temperature to tenths and uses stated trim. It omits recorded salinity. Insertion can replace a converged value with a later one at the same key. Half-wing copy explicitly excludes depth from this solve. | Include salinity and a compatible water basis in identity. Separate presentation rounding from approved physical tolerances. Show a labeled gap across unlike water. Show depth and datum as provenance with applicability. | H |
| FR-178 · Held load | `StudioSolvePlan.cs:188-205`, `StudioRevisionCompare.cs:18-39,117-126,160-165`, `StudioWorkspaceView.Table.cs:36-42`, `StudioWorkspaceView.axaml.cs:4698-4700` | P2 | A load is converted to an angle, and the operating point stores null load. Study cases supply stated trims. Other runs fall back to their own angle. A single solve can lose the comparison intent. | Join a confirmed single setup to that run, supplementing study statements. Keep multiple statements per case, original angles and the provisional >0.5% lift-miss flag. Mark legacy ambiguity. | H |
| FR-175 · Span evidence | `StudioWorkspaceView.Wing.cs:717-755`, `MultiFidelityGoalSeeker.cs:175-181,649-683`, `Tier1StationScreener.cs:36-55,71-92`, Wing C:363–372 | P2 | No linked span plots. Tier 1 screens the strategy before search. Candidate bytes can be patched later. The screen evaluates cruise Re and a peak suction check against sigma at maximum speed. | Derive c(η), z(η), Re(η) and −Cp_min(η) vs σ(η) from the selected verified geometry and declared conditions. Label any scalar threshold explicitly. Leave unavailable station values blank with reason. | H |
| FR-180 · Field semantics | `StudioFlowViewportControl.cs:930-936,1251-1253,1761-1815,2368-2392`, `DESIGN.md:192-202`, Studio C:399–416 | P1 | Cp uses zero-centered vik. Signed Cf,x normalizes min to max on sequential batlow. y+ samples discrete stops while the shared bar interpolates. A reader can miss where shear reverses. | Drive field, legend and table from one definition. Pin signed fields to vik zero. Render five labeled y+ swatches. Use batlow or cividis for sequential magnitude and a distinct missing sample. | H |
| FR-182 · Stated constraint | `OptimizeWorkspaceView.axaml:80`, `OptimizeWorkspaceView.axaml.cs:158`, `SweepController.cs:496`, `OptimizationValidator.cs:124-132,205-215,284-285`, `OptimizeVerb.cs:64` | P2 | The window passes a boolean for the default bending proxy. The validator distinguishes an explicit root ratio even at 1.0. Estimator refuses an explicit limit because it has no strips. | Offer a labeled, precise dimensionless limit with an explicit default choice. Echo the actual judged row and the refusal or “unjudged” state. | H |
| FR-183 · Bind cost | `NotebookWorkspaceView.axaml.cs:203-232,1334,1747`, backlog:124 | P3 | The solve has a background path. Binding still has work on the window thread. The reported 0.8 s is prior evidence only. | Measure queue wait, projection, bind, measure and first usable frame separately. Batch or defer the measured expensive phase. Keep foil identity and selection through cancellation. | M |
| FR-187 · Timing evidence | `RunWorkspaceView.axaml:18-34`, `RunWorkspaceView.axaml.cs:218-225,311,510-513`, `RunCopy.cs:42-44`, `SolverSelector.cs:68-104`, `SolverTimeVerb.cs:58-74`, rulings:2779–2781 | P3 | Run offers case choice, estimates and backend timing. The actual selector is a separate advisory CLI/Core path. It distinguishes unavailable, uncalibrated, inconclusive, fastest and recommended. No Desktop `SolverTimeSelector` control was found. | Label the current execution route, estimates and measured wall versus CPU time. Point to the advisory comparison with calibration scope. Preserve Ruling 354 and the CPU default. | H |

**Technical acceptance contract.** TQ1/4 put the selected point and limiting guard above secondary curves. TQ2/7 require lining tabular values, decimal alignment, signed numbers and fixed precision per column. Use N, kn, °C, m or mm, degrees and Pa where applicable. Label ratios, Cp, Re and y+ as dimensionless. A missing value never becomes zero. TQ3 requires perceptually uniform maps, physical zero for signed fields, range, units, map version and a non-color equivalent. TQ5 keeps both Ncrit scenarios adjacent, with no invented confidence interval. Mark Tier 2 as an inferred proxy and hatch confidence below 0.85 with text. Flag Re outside 50,000–1,000,000. TQ6 pairs a draggable slice with exact η input and arrows. TQ8/9 bind the selection to revision, seed, case, water, model and run. A changed input immediately marks dependents stale. TQ10/11 require responsive large data and keyboard/UIA parity. TQ12 makes those criteria part of the tests in §5. Recheck P5 against the displayed numbers after sorting or changing selection.

### 3.4 AI trust · HAX and Shape of AI

| ID · dimension | Location | Severity | Evidence (Verified) | Concrete fix | Confidence |
|---|---|---|---|---|---|
| FR-164 · Billable action | `StudioWorkspaceView.axaml.cs:1846-1867,3523-3549`, `AssistantCopy.cs:353-355`, `AssistantSettingsDialog.axaml.cs:52-58,107`, `AssistantService.cs:274-284,433-442,831-838,988-1039`, `DESIGN.md:1140-1141,1201` | P1 | Settings exposes live request count and billing. Inline evaluation starts live from the button or command. The ordinary send card exposes model, payload bytes, hash, redaction and inspection. The ordinary cap is rechecked before transmit. Evaluation counts cases and requests separately. | Before the first live call show model, expected requests, possible retries, billing and explicit consent. Show used / cap, remaining and UTC reset on covered sends. State actual suite coverage. Offer Settings and offline. | H |
| FR-165 · Wrong but valid edit | `StudioWorkspaceView.axaml.cs:2276-2336,2369-2372,2391,2404-2409,4331-4351` | P1 | A validated assistant CAD preview goes directly to Apply after response. Refusal and fallback exist. The ordinary explanation uses the same receipt marker as deterministic output. Payload permission precedes knowing the proposed change. | Label generated content and uncertain assumptions. Present the actual diff, baseline and effect before mutation. Add Apply, Correct and Reject, then a scoped Undo. Keep the draft on refusal or loss of connection. | H |
| FR-176 · Local search state | `StudioWorkspaceView.Wing.cs:45-52,86-93,120-145,205-275`, `StudioCopy.cs:414-418`, `StudioWorkspaceView.axaml.cs:1930,3258-3270`, Wing B:263–313 and C:360–368 | P2 | The offline strategist and proxy disclaimer exist. Search uses a busy token and cancellation refusal. The report is assigned after success. The call supplies no evaluation progress sink or completed subset on cancellation. | Teach the five starters and local capability up front. Show tier, completed / budget, elapsed and Stop. Retain actual partial results read-only. Distinguish any previous report. Offer rerun and explain missing evidence locally. | H |

**State and oversight map.** Use HAX G1–2 and **Wayfinders / Identifiers** for “Local screening · no key required” and “Live evaluation · billed to your key”. A saved key must never imply the offline strategy used a model. HAX G3–6 and **Inputs / Tuners** expose units, selected model, recoverable text and editable limits without inferring a designer's expertise. HAX G7–11 and **Governors / Trust builders** provide invoke, dismiss, correction, explanation, grounded evidence and scope limits. For a plausible but wrong 10× span, quote the proposed before/after values and ask for correction. For insufficient evidence, say “No station results for this revision. Re-run screening.” For a failed request, name the failed phase, what survived and the safe retry. HAX G12–18 retain relevant context, bound adaptation to explicit choices, explain consequences, expose global controls and announce capability changes. No evidence of online personalization was required for the offline path.

**Meter boundary.** COPY-884/885 and COPY-945 are reusable. Show normal, near-cap, exhausted, unknown and reset states. Offer to adjust the local limit in Settings or wait for the UTC reset. Keep slash commands available. Use measured request counts where available. An unknown price stays unknown. Do not infer the suite is charged against the ordinary daily quota from its case counter, or invent a subscription upgrade. If it is outside the cap, disclose that before consent. A retry that can spend more needs a clear limit.

### 3.5 Accessibility and keyboard · WCAG 2.2 AA

| ID · dimension | Location | Severity | Evidence (Verified) | Concrete fix | Confidence |
|---|---|---|---|---|---|
| FR-163 · Evaluation focus and outcome | `StudioWorkspaceView.axaml:439-486`, `StudioWorkspaceView.axaml.cs:413-466,3438,3460-3500,3511-3572,3640-3646,4124-4153`, `StudioCopy.cs:314-325`, `AssistantCopy.cs:755-779`, `AssistantService.cs:573-607,988-1039` | P1 | First reveal focuses Run. Cancel takes focus during work. The bar has a name. Detail starts at case 0 of 0, with no live property there. Only pass explicitly returns focus in the common handler. The hub can join an existing task and completion reads current readiness. | Use a run/model-bound outcome. Expose preparing, k/N, stopping and result with one live summary. Focus Retry on failure, the next safe action on cancel and editor on success. Separate a failed case from transport timeout. | H |
| FR-166 · Resize, discovery and reach | `StudioWorkspaceView.axaml:204-219,512-519,570-576,654-668`, `Styles.axaml:252-257,713-718`, `StudioWorkspaceView.axaml.cs:3587-3636,3720-3738,3750-3773`, `StudioWorkspaceView.SidePane.cs:65-96` | P2 | Both splitters are named, focusable and 6 DIP thick. Column handles Left/Right completion. Row persists drag and double-tap reset. Height clamps at setter time. Viewer uses one 640 threshold. Explicit hide persists. Show at 639 clears auto-hide, so 638 can hide again. | Separate grip from hit area. Offer arrows and keyboard reset on both axes. Recompute effective height on resize. Retain manual intent, add a reopen band, expose the chart name when hidden and offer an overlay when too narrow. | M |
| FR-167 · Prompt continuity | `StudioWorkspaceView.axaml.cs:3671-3716,3794-3817,4303-4313`, `ShellHost.cs:129-163`, `StudioDesktopTests.cs:168-222,232-309` | P2 | Inline and Docked reparent one editor. Caret, selection and prior editor focus are restored. The append path follows within 24 DIP of the tail. Layout switching has no explicit reading anchor. Caret placement counts newlines, missing soft wraps. | Restore first visible receipt ID and intra-receipt offset across reflow. Keep tail followers at tail. Use measured caret bounds and preserve keyboard focus ownership for toolbar and typed toggles. | M |
| FR-168 · Palette navigation | `StudioWorkspaceView.axaml.cs:3258-3270,3690-3716,3924-3937,3962-3981,4024,4192-4249` | P2 | Inline suggestions sit below input. Docked suggestions align above it. Up/Down wrap, Tab replaces only the active line, Escape can cancel busy work first. Highlight sets a class. The active row has no explicit bring-into-view or selected-state event there. | Reveal and announce the active option and index without moving focus out of the editor. Dismiss the innermost popup before canceling work. Preserve Shift+Tab, pointer dismissal and clean focus return. | M |
| FR-184 · Consent discovery | `SolverSetupView.axaml:127-152`, `SolverSetupView.axaml.cs:520-527,602-696,792-805,832-845`, `RunAllConsent.cs:26-42`, `SolverSetupCopy.cs:100-110`, `SolverSetupViewTests.cs:739-778` | P2 | FR-124 already gates acceptance on shown terms. The collapsed expander has a visible cue, “Open and read each licence above before accepting.” Missing text has a separate refusal. Additional controls can be rebuilt. A disabled button is a poor place to discover what remains. | Attach reason and remaining count to each reachable expander and the action via UIA. Preserve focus by licence identity after refresh. Announce ready only after the final required text was shown. | M |

**Evaluation state walk.** With a wing and no key, the Empty branch can enter Offline. With a key and no passing receipt, EvalRequired overlays the underlying state. Hub notifications refresh that gate and reapply the same state. Continue offline suppresses that model's card while the gate remains. Verify key-added, key-removed, model-changed and re-evaluation of a previously passing model. An old Offline banner, hidden progress when `required` is false or a success for the wrong model are **inferred risks**. Expected traversal is Run or Cancel → Settings → Continue offline → editor, reversed by Shift+Tab. Verify the actual order with UIA. Keep Candidate and the current foil intact on failure. On a repeated timeout after the bounded retry, offer retry and Settings. For a failed case name the case and preserve offline work.

**Size arithmetic.** The 38*, Auto, 62* grid needs at least 300 + 6 + 380 = 686 DIP before surrounding chrome. A 300 DIP side pane inside a 380 DIP viewer would leave 80 DIP before other insets. The row reserves 120 + 6 + 48 DIP plus status. An explicit row height can survive a shrink even when the child maximum changes. The 1 DIP dock rule is separate from the 6 DIP hit strip. At 150% / 200% the strip spans 9 / 12 physical pixels. Treat 24 DIP as the native design proxy for 24 CSS px. Check spacing, equivalent controls and the other SC 2.5.8 exceptions with measured bounds before declaring a failure. Supply a non-drag action under SC 2.5.7. Inspect 1.4.11, 2.1.1, 2.4.3, 2.4.7, 2.4.11, 4.1.2 and 4.1.3 across the same paths.

### 3.6 Visual hierarchy and token craft · DX1–DX25

| ID · dimension | Location | Severity | Evidence (Verified) | Concrete fix | Confidence |
|---|---|---|---|---|---|
| FR-169 · Long-session reading | `StudioWorkspaceView.axaml:256`, `StudioWorkspaceView.axaml.cs:339-352,930-950,4285-4313,4316-4378`, `Styles.axaml:719-721` | P2 | Append retains existing controls and selection but checks the full prefix. 100 individual appends from empty with an unchanged prefix entail 4,950 identity checks, 100 blocks and at least 200 selectable texts. Restore can copy global CanUndo onto every turn. Each Undo calls the same command. | Label command, proposal and solve result in text. Keep complete wrapped receipts and exact copy. Make Undo unique to the active change. Avoid rescanning known appends. Bound realized controls while preserving reading anchor, focus and selection. | H |
| FR-188 · Token discipline | `docs/mockups/solver-setup.html:96,98` | P2 | The simulated OS shot contains `#1b1b1b`, `#8a8a8a` and `#0067c0` outside the system. Three Major findings. | Use documented roles for the illustration and label it as an example. Keep native OS surfaces outside product theming. | H |
| FR-189 · Rhythm and hierarchy | `docs/mockups/cli-centric-cfd-studio.html:808,850,884` | P3 | The workspace and viewport segments have no vertical inset. The palette uses a 3 px left accent on a rounded panel. Two cramped-padding findings and one side-tab finding. | Inset both groups with shared spacing. Use a flat list and selected-row fill, visible focus and a text mark. Preserve compact density. | H |

## 4. Scorecard, definition of done and ranked plan

**Highest leverage · FR-173.** Reuse the existing feasibility verdict at the last common point before either promotion path. A designer can otherwise turn a valid file that failed the design checks into the working foil. A single adversarial fixture with valid geometry and failed screening distinguishes the two decisions. Pair this guard with FR-177 before exposing a more convenient Promote button.

### Scorecard

This is a risk ranking of source findings. “Hold” means a P1 in the affected path. “Repair” means P2. “Verify” marks an outstanding measurement or lower-priority improvement. No average can cancel an accessibility veto.

| # | Dimension | Verdict | Decisive finding |
|---|---|---|---|
| 1 | Visibility of status | Hold | FR-161 · freshness after Revise |
| 2 | Match to real world | Hold | FR-179 · water identity |
| 3 | User control and freedom | Hold | FR-177 · before/after and rollback |
| 4 | Consistency and standards | Repair | FR-172 · console parity |
| 5 | Error prevention | Hold | FR-173 · infeasible wing |
| 6 | Recognition over recall | Repair | FR-174 · selectable rows |
| 7 | Flexibility and efficiency | Repair | FR-168 · keyboard completion |
| 8 | Aesthetic and minimalist design | Repair | FR-169 · repeated global actions |
| 9 | Error recovery | Hold | FR-163 · cancel and failed cases |
| 10 | Help and documentation | Repair | FR-186 · old folder consequences |
| 11 | Archetype fit | Repair | FR-174 · serial text for parallel decisions |
| 12 | State completeness | Hold | FR-162 · pending sweep |
| 13 | Token discipline | Repair | FR-188 · reference colors |
| 14 | Accessibility | Hold | FR-163 · live state and focus |
| 15 | Performance and stability | Repair | FR-169 · unbounded controls, FR-183 timing to verify |
| 16 | Content and copy | Hold | FR-164 · billed action |
| 17 | Craft | Hold | FR-180 · signed scale and legend |
| 18 | AI honesty | Hold | FR-165 · plausible wrong edit |

### 22-item exit checklist

The quoted labels follow `.agents/skills/ui-design/reference/definition-of-done.md` in order. ☑ records review evidence. ☐ leaves the product criterion open. “N/A” quotes the excluded obligation for this review-only contract. The review can finish with product issues outstanding.

| # | Criterion | Status and evidence |
|---|---|---|
| 1 | Direction brief written before any visual artifact | ☑ §1 names the person, job, three contrasts, references, constraints and anti-goals. |
| 2 | Archetype verified against the shape of the task | ☑ §1 tests serial input against parallel inspection on each surface. |
| 3 | UX layer settled first | ☑ Existing Part B alternate, refusal and recovery paths set the comparison baseline before Part C. §3 records delivery gaps. |
| 4 | Personality decided in type / color / space | ☑ §1 ties each decision to expert work. |
| 5 | “System before screens” | ☐ Existing tokens, modes, contrast, rules and budget reviewed in §§1–3. “DESIGN.md produced/updated” and “preview rendered” are excluded in review mode. Native state proof remains open. |
| 6 | “Mockup is self-contained and dependency-free” | N/A · review mode excludes new mockup production and hard-state rendering. Two existing references were scanned. |
| 7 | “Review harness present and exercised” | N/A · review mode excludes exercising the mockup harness. No claim for persona, viewport, state, theme, density, capability or reduced-motion results. |
| 8 | “Craft holds” | ☐ FR-169, FR-174 and FR-181 need hierarchy, alignment and focus repairs. |
| 9 | “Motion inventory” and “reduced-motion path proven in the harness” | ☐ Inventory below. No motion or layout-shift trace. |
| 10 | Real in-voice copy drafted here | ☑ §§3–5 provide consequence, repair, cost, local-mode, empty-state and unit examples. Registry changes await triage. |
| 11 | “Generic-tells self-check passed” | ☐ The explicit DX3 sweep below retains FR-189 and partial-state gaps. |
| 12 | Deterministic control run | ☑ §2 includes nonempty HTML evidence, native refusal, all six issues and native token coverage. AXAML craft remains a manual review. |
| 13 | Detector result kept separate from judgment | ☑ §§1 and 3 evaluate IA, copy truth, states and hierarchy separately. |
| 14 | “Generated assets (if any)” | N/A · UI-T2 excluded, zero assets. |
| 15 | Measured before diagnosed | ☑ §2 includes inventory, load paths, focus proxies, redundancy, type, color and contrast. |
| 16 | Rubric critique run structure-before-surface | ☑ §3, 29 IDs with location, dimension, severity, evidence, fix and confidence. |
| 17 | “WCAG 2.2 AA met and evidenced” and “UX & Accessibility hard veto” | ☐ **BLOCK** pending non-author review and native evidence. |
| 18 | Ranked plan delivered | ☑ FR-173 first. §5 defines testable dispatch boundaries. |
| 19 | Triggered standards mapped at Stage 1 and applied as a union | ☑ §1 covers all four, including the negative case. |
| 20 | “For expert/quantitative surfaces” | ☐ TQ1–TQ12 applied in §3.3. FR-175 and FR-178–182 leave product gaps. |
| 21 | “Wrong answer and uncertainty are designed as first-class states” | ☐ §3.4 maps HAX and Shape of AI. FR-164–165 and FR-176 need implementation and proof. |
| 22 | “Platform HIG was established from the source” and “platform developer lens attacked idiom, lifecycle, permissions and the store/signing gates” | ☐ §1 links Windows guidance. Native proof and distribution review below remain open. |

**DX3 and motion sweep.** The graphite work area and teal action roles counter the generic violet gradient or blue-on-white default. The asymmetric split, stream, rules and utility panels avoid rows of equal cards, three identical statistics and universal centering. Five style sizes and differentiated spacing exist. FR-189 still crowds controls. Real terms, foil commands and units replace placeholder prose. Text commands carry the action without decorative emoji. Empty and refusal branches exist. Overflow, partial search, wrong output and stale transitions need fixtures. Motion has a job in streamline animation, busy feedback, following the tail and caret reveal. `StudioFlowViewportControl.cs:1250-1253` checks reduced motion for streamlines. Keep status text and static direction cues when animation stops. Compare transitions to `DESIGN.md:304-319`. Test no unsolicited scroll, focus jump or layout displacement during progress and no animated interpolation on reduced motion.

### Native proof pack · Windows and Avalonia

**Gate verdict · BLOCK.** Every row below is **Flagged** with red observation **planned** on both x64 and ARM64. Capture a red trace on the original revision, repeat after the change and retain a minimized regression. A source branch or successful helper call cannot establish what a user saw. Use real Windows input, an external UIA client and a recorded scale, window size and theme. Park the pointer away from the target except for pointer tests.

| Claim and failing condition | Required oracle and evidence | Residual risk |
|---|---|---|
| HIG · menu, command, modal or escape conflicts | Record accelerator and Tab order from shell to prompt, palette, Settings, picker, consent and back. Default cannot spend or accept unexpectedly. Esc dismisses one layer. | Competing shortcut handlers |
| Keyboard · operation removes focused control | Traverse forward and back with Tab, arrows, Enter, Space and Esc through pass, refusal, cancellation and retry. Record focus before/after, visible and unobscured, including splitter resets. | Actual key routing and reparenting |
| UIA · owner-drawn field, chip or changed status | Capture stable AutomationId, accessible name, role, state, value/selection/expand patterns where applicable, UIA focus and event sequence. Check with Narrator for one announcement per meaningful transition and table access to plotted data. | Names alone miss silent updates |
| Theme · runtime switch during busy or selected state | Capture Light, Dark and a real Windows contrast theme without restart. Sample text, hover, focus, selected, disabled and warning pairs. Inspect patterns and labels without color. | Templates and platform overrides |
| DPI and windowing · shrunk, snapped or restored | Exercise 100%, 150%, 200% and mixed-monitor moves, minimize/restore, 1024 × 700, saved extremes and below-minimum space. Measure bounds of palette, caret, grip and dialog actions, with large text and long names. No clipped controls or window-wide overflow. | Rounding and retained pixel rows |
| Performance · more than ten viewports | Replay 100, 500 and 1,000 receipts plus large plots. Record realized counts, allocations, retained memory after collection, input-to-paint p50/p95/max and frame timings. DESIGN lines 1597–1607 target acknowledgment ≤100 ms, preview progress after 250 ms and 30 fps camera on the agreed workload. | Machine and dataset dependence |
| OS integration · interruption, denied elevation or inaccessible folder | Use stubbed elevation and interrupted setup records, then native picker cancel and permission denial. Verify no startup mutation or implicit acceptance, reversible settings and correct reopen root. | Restart and permissions |
| Distribution · unsigned local bundle | Record architecture, runtime and signing result. Escalate SmartScreen and release signing to Release Engineering before external distribution. Store submission is outside the observed channel. | Local packaging establishes no release trust |

The Avalonia-specific checks map to AutomationProperties and stable IDs, keyboard navigation, live theme resource updates and distribution trust above. `StudioDesktopTests.cs:95-160,168-222,232-309,329-373,405-486` and `SolverSetupViewTests.cs:739-778` provide useful starting fixtures. Preserve the setter, persistence, receipt and licence checks. Add real routed keys, mixed DPI, screen-reader events and adverse input to avoid a helper-only pass.

### Simplifier · L9 delete and consolidate

| Tag | Remove or combine | Net effect and safety condition |
|---|---|---|
| delete · FR-169 | Historical global Undo buttons | For a restored 100-turn fixture with global CanUndo true, 100 → 1, net −99. Keep each receipt, hash and safe current Undo. |
| consolidate · FR-186 | Repeated post-save reads | `RunsFolderPanel.axaml.cs:108-110` reads via Refresh and twice more. Use the same validated snapshot for text and event, 3 → 1, net −2 reads. |
| shrink · FR-181 | Competing chart detail at first glance | Up to 3 available series groups → 1 expanded by default, net −2 expanded groups. Keep the other two discoverable and parity-tested. |
| native · FR-166 | Parallel resize gestures | Keep two Avalonia splitters and one shared keyboard/reset contract. Zero new drag widgets. |
| YAGNI · FR-187 | A new production GPU selector | Zero new routing controls. Reuse measured advice and explicit scope. |

**Class → sweep → derive → prevent.** [Defect register](../lessons/defect-classes.md) lines 2799–2828, 3041–3045 and 4132 inform the checks. UX-A and UI-P require real alternate journeys. UI-C and UI-E demand continuity and freshness across restore, rollback and Revise. UI-G, UI-K, UI-CS-TOKEN and UI-HOVER-INVERT require reference and native chrome checks. UI-N, UI-ENV-ONLY-A11Y, DPI-A and GUI-AMBIENT-INPUT require observable outputs, real system settings and controlled pointer placement. Across these paths a valid artifact can still be ineligible, a readable old value can still be stale and a named control can still be silent. Prevent recurrence with FR-173's valid-but-infeasible fixture, FR-161/179's changed-condition fixtures and FR-163/184's external event checks. Register updates remain with the coordinated join.

### DX25 order of work

1. **Must fix · 9 P1.** FR-173 → 177 protect the wing. FR-165 → 164 → 163 protect the edit, billing and outcome. FR-161 → 162 protect revised intent. FR-179 → 180 protect numerical decisions. These are priority chains inside independent tracks.
2. **Should fix next · 17 P2.** FR-184, 171, 178, 170, 174, 175, 176, 181, 166, 167, 168, 169, 172, 182, 185, 186, 188. Prefer consent and evidence recovery before extra interaction polish.
3. **Worth doing · 3 P3.** FR-183, 187, 189. Measure the bind before changing it.

## 5. Coordinated backlog punchlist · proposed Wave 3b / Wave 4

**29 proposed IDs, four writers.** At the reviewed snapshot `docs/backlog/forensic-review-rev2.md:167` ends at FR-160. No row uses FR-161–189. The x64 GPU assignment is FR-140–159 (`docs/coordination/second-machine-gpu.md:37`). This numbering is for the forensic backlog only. Ruling 365 authorizes the review range. It does not schedule the fixes. Keep FR-160 independent.

**Merge guidance.** Where a row says “refine”, attach its test and implementation detail to the existing work item during triage. Avoid dispatching the same remedy twice. The relevant existing rows are at backlog lines 122, 124, 133–135, 147, 151, 154 and 161. FR-124’s source fix supersedes its older risk wording. FR-184 tests the remaining navigation and announcement question. Priorities here are review recommendations. [Cross-harness matrix](../coordination/wave3-cross-harness-2026-12-20.md) lines 29–32 supplies the proposed model names.

**CO10 contract.** Run A–D in parallel only after independent clearance and owner allocation. Rows inside one letter share a single writer. Each exact path below is a prefix plus its suffix. The four sets contain 19, 6, 12 and 14 unique files respectively. The only proposed new files are `S/WingCandidatePane.cs` and `TD/StudioWingReviewTests.cs`. All other names resolve to tracked files.

| Prefix | Repository root | Prefix | Repository root |
|---|---|---|---|
| `S/` | `src/CfdWorkbench.Desktop/Studio/` | `D/` | `src/CfdWorkbench.Desktop/` |
| `N/` | `src/CfdWorkbench.Analysis/` | `K/` | `src/CfdWorkbench.Core/` |
| `L/` | `src/CfdWorkbench.Cli/` | `M/` | `docs/mockups/` |
| `TD/` | `tests/CfdWorkbench.Desktop.Tests/` | `TN/` | `tests/CfdWorkbench.Analysis.Tests/` |
| `TL/` | `tests/CfdWorkbench.Cli.Tests/` | | |

**Join seams.** A owns shared Studio chrome, `StudioCopy.cs`, `StudioDesktopTests.cs` and `LiveRegionUiaTests.cs`. A integrates B's test entry and any new live-event registrations from B–D once, or B uses an independently discoverable test class. Keep existing Wing integrity checks at `StudioDesktopTests.cs:3545-3610,3670-3713`. Extend the proof tests at `StudioSolveTests.SbStudio.cs:334-397` with rendered checks. B attaches its child from the Wing partial. C reads the existing active-chart property (`StudioWorkspaceView.SidePane.cs:18-19`). A owns its collapsed label. D owns shell lifecycle and shared Run copy. Route shared copy IDs, test registration, derived documentation and any newly required contract file through one coordinator seam before join. A branch cannot claim a green live-region gate until its listener is registered.

**Trim seam.** Try the confirmed link first (`StudioWorkspaceView.axaml.cs:4509-4537,4590-4606,4698`). Require an unambiguous match for run, surface and point. If that cannot be proved, request the FR-134 additive Core record seam (`src/CfdWorkbench.Core/CfdRun/CfdRunRecords.cs:125-144`) with round-trip and legacy tests before expanding C's file set. Keep solver case identity unchanged. No guessed historical load.

**Test convention.** Each proposed test is red-first and unexecuted. Record a failure before changing code. If the test already passes, retain its evidence and retire or narrow the proposed item. Use controlled fixtures for refused, costly and interrupted paths. Run native checks only on a free machine. Include the real control tree, visible content and resulting command or mutation. Do not rely on a duplicated formatter as the oracle. Clean the reference files with the same nonempty detector invocation in §2 and retain the native token, copy and live-region gates.

### A · Studio interaction and solve intent

| Proposed FR ID | Refines / cross-ref | Priority | Surface / track slice | Exact owned files | Concrete remediation | Falsifiable red-first UI acceptance test | Recommended harness / model |
|---|---|---|---|---|---|---|---|
| FR-161 | FR-131/132 · follow-up | P1 | A · Revise | `S/StudioWorkspaceView.axaml`, `S/StudioWorkspaceView.axaml.cs`, `S/StudioCopy.cs`, `TD/StudioSolveTests.cs` | Bind persistent stale labels to derived P3–P5 status in viewport, table header and preflight. Show flagged stiffness separately. | With solved geometry unchanged, reopen stiffness_tension and then a saved speed separately. Verify P1 reopens only as appropriate, affected outputs say out of date without hover, and a fresh matching run alone restores current evidence. | Desktop + UIA · Claude Code · `claude-opus-5-5` high |
| FR-162 | FR-095 · adjacent | P1 | A · Sweep confirmation | `S/StudioWorkspaceView.axaml.cs`, `S/StudioWorkspaceView.Sweep.cs`, `S/StudioCopy.cs`, `TD/StudioSolveTests.cs` | Present every point and stop policy. Clear pending intent on No and bind confirmation to the draft. | Ask for 12, 15 and 20 kn. Before Yes require all three, count and policy. Choose No, revise a single setup and confirm. The fake runner must see one point only. Confirming the original sweep must send three in order. | Desktop + fake queue · Claude Code · `claude-opus-5-5` high |
| FR-163 | STU-EVAL | P1 | A · Evaluation state | `S/StudioWorkspaceView.axaml`, `S/StudioWorkspaceView.axaml.cs`, `S/StudioCopy.cs`, `D/Assistant/AssistantCopy.cs`, `TD/StudioDesktopTests.cs`, `TD/LiveRegionUiaTests.cs` | Key progress and result to model and run, announce meaningful steps, restore focus on every exit. | Drive both button and /eval with no key, then key A. Cancel at case 2, fail one case, time out twice and change to B mid-run. Assert one audible outcome, visible retry and offline paths, no A pass for B. Passing B focuses the editor with Candidate and no stale banner. | Desktop + external UIA · Claude Code · `claude-opus-5-5` high |
| FR-164 | U15a · COPY-945 | P1 | A · BYOK meter | `S/StudioWorkspaceView.axaml`, `S/StudioWorkspaceView.axaml.cs`, `S/StudioCopy.cs`, `N/Assistant/AssistantService.cs`, `TN/AssistantServiceTests.cs`, `TD/StudioDesktopTests.cs` | Reuse Settings disclosure before live evaluation. Surface UTC use, limit, scope, retries and recovery on the relevant action. | Use a counting transport at cap−1, cap, UTC rollover and unknown usage. Opening /eval spends zero before explicit approval. Exhausted ordinary send stays at zero. Confirmed suite states its actual cap policy and count. Decline works offline. | Desktop + Analysis · Claude Code · `claude-opus-5-5` high |
| FR-165 | Studio B · U15 | P1 | A · Wrong answer | `S/StudioWorkspaceView.axaml`, `S/StudioWorkspaceView.axaml.cs`, `S/StudioCopy.cs`, `TD/StudioDesktopTests.cs` | Show a labeled proposed delta. Separate transmission from authorization to apply. Keep edit text and explain rejection. | Stub a syntactically valid 10× span change. Inspect, Reject and Correct leave the hash unchanged. Apply produces one revision. Undo restores the previous hash. A stale base refuses and names the repair. | Desktop + stub assistant · Claude Code · `claude-opus-5-5` high |
| FR-166 | STU-SPLIT | P2 | A · Pane and row | `S/StudioWorkspaceView.axaml`, `S/StudioWorkspaceView.axaml.cs`, `S/StudioWorkspaceView.SidePane.cs`, `D/Styles.axaml`, `S/StudioCopy.cs`, `TD/StudioDesktopTests.cs` | Separate grip from target. Add arrow commit and reset. Re-clamp on shrink. Latch manual choice, use an automatic reopen band and identify hidden chart updates. | At 150% and 200% drag, arrow, reset and shrink both axes. Measure 24 DIP or documented spacing/equivalent. Traverse viewer widths 641→639→641→639, show at 639 then 638, hide then widen. Require no oscillation or lost choice. Retain 120/48 DIP where possible and an accessible narrow fallback. | Desktop + pixels/UIA · Claude Code · `claude-opus-5-5` high |
| FR-167 | STU-STREAM | P2 | A · Editor continuity | `S/StudioWorkspaceView.axaml.cs`, `TD/StudioDesktopTests.cs` | Save anchor ID, offset and tail intent before reparenting. Restore after layout and reveal the measured caret. | Select part of a soft-wrapped 400-character line. Toggle both ways by command and toolbar while reading receipt 37 of 120, then at tail. Assert same editor, expected focus, selection, caret visibility and ≤1 DIP anchor drift. Reopen saved mode. | Desktop + keyboard · Claude Code · `claude-opus-5-5` high |
| FR-168 | STU-STREAM | P2 | A · Slash palette | `S/StudioWorkspaceView.axaml`, `S/StudioWorkspaceView.axaml.cs`, `TD/StudioDesktopTests.cs`, `TD/LiveRegionUiaTests.cs` | Announce and scroll selected row. Resolve Escape at the popup first. Reposition after layout. | At 1024 × 700 in both modes navigate past the last visible match with Up/Down. UIA and visible selection agree. Tab replaces line 2 only. Esc and outside click dismiss. First Esc does not cancel a background job. Shift+Tab exits. | Desktop + external UIA · Claude Code · `claude-opus-5-5` high |
| FR-169 | Ruling 359 | P2 | A · Receipts | `S/StudioWorkspaceView.axaml`, `S/StudioWorkspaceView.axaml.cs`, `S/StudioCopy.cs`, `TD/StudioDesktopTests.cs` | Keep durable text separate from realized rows. Preserve copy and pin only the current undo target. | Append 100, 500, 1,000 mixed turns and restore with Undo enabled. Require one correct Undo, exact wrapped copy, stable scrollback, ≤100 ms input acknowledgment and realized rows bounded by visible rows plus agreed overscan. Check a second foil for leaked turns. | Desktop + timing · Claude Code · `claude-opus-5-5` high |
| FR-170 | FR-095 · refine | P2 | A · Study restore | `S/StudioWorkspaceView.axaml.cs`, `S/StudioWorkspaceView.Sweep.cs`, `S/StudioCopy.cs`, `TD/StudioSolveTests.cs` | Index the selected study by case/run, restore point chips on demand and keep honest gaps. | Reopen a three-success study after another study on the same foil. Select each chip by key and compare point, run ID, water, plot and table. Remove the middle bundle and repeat. Show a named gap without borrowing another run. | Desktop + fixture store · Claude Code · `claude-opus-5-5` high |
| FR-171 | FR-106 · refine | P2 | A · Sampling phase | `N/CfdRun/CfdCasePipelineService.cs`, `N/CfdRun/CfdRunProgress.cs`, `S/StudioWorkspaceView.axaml.cs`, `S/StudioCopy.cs`, `L/StudioSolveConsole.cs`, `TN/CfdRunPipelineTests.cs`, `TD/StudioSolveTests.cs`, `TL/StudioSolveCliTests.cs` | Emit sampling start and final status to both clients even with a live monitor. Keep force and field outcomes distinct. | Hold a fake sampler after convergence. Observe an in-progress line in both clients before release. Return only FlowSample.Failure. Assert one explanation, no premature all-done, usable forces and no stale field. Repeat success and cancel. | Analysis + Desktop + Cli · Claude Code · `claude-opus-5-5` high |
| FR-172 | FR-107 · refine | P2 | A · Water flags | `K/Studio/StudioSlashCommandParser.cs`, `N/Studio/StudioOrchestrator.cs`, `L/StudioSolveConsole.cs`, `S/StudioWorkspaceView.axaml.cs`, `TD/StudioSolveTests.cs`, `TL/StudioSolveCliTests.cs` | Normalize both entry paths once, propagate explicit water and depth into the confirmed setup and reject invalid input consistently. | Append --water fresh --water-temp 18 --depth 45cm to the same valid /solve. Compare confirmed fresh/18 °C/0.45 m inputs and resulting eligibility. Repeat salt, missing value, NaN and an out-of-envelope point. No invalid launch. | Desktop + Cli · Claude Code · `claude-opus-5-5` high |

### B · Wing decision and evidence

| Proposed FR ID | Refines / cross-ref | Priority | Surface / track slice | Exact owned files | Concrete remediation | Falsifiable red-first UI acceptance test | Recommended harness / model |
|---|---|---|---|---|---|---|---|
| FR-173 | Wing B · promotion | P1 | B · Eligibility | `S/StudioWorkspaceView.Wing.cs`, `TD/StudioWingReviewTests.cs` | Gate both routes on the selected candidate's feasibility before verifying and committing. Display the guard reason. | Use ReplaceWingGoalSeekForTesting with valid bytes and matching hashes, Feasible=false and a refusal. Attempt by slug and row with and without a foil. Assert zero opens, edits or Undo growth. A feasible control reaches preview. Retain damaged-byte refusal tests. | Desktop + valid fixture · Codex CLI · `gpt-6.3-astra` xhigh |
| FR-174 | Wing C · populated | P2 | B · Pareto decision | `S/StudioWorkspaceView.Wing.cs`, `S/WingCandidatePane.cs`, `TD/StudioWingReviewTests.cs` | Attach one reusable candidate pane from the Wing partial. Bind row selection, units, guard explanation and Ncrit range by candidate ID. | Mix two fronts, a dominated candidate and an infeasible one. Sort by drag, select by key and verify preview ID, fixed decimals, both Ncrit values, units, warning and reason. Test long names, zero feasible, 1024 × 700 and table-only access. | Desktop + UIA · Codex CLI · `gpt-6.3-astra` xhigh |
| FR-175 | Wing C · TQ3/5 | P2 | B · Span plots | `S/StudioWorkspaceView.Wing.cs`, `S/WingCandidatePane.cs`, `N/WingDesign/Tier1StationScreener.cs`, `TN/WingGoalSeekerTests.cs`, `TD/StudioWingReviewTests.cs` | Compute selected-geometry station evidence. Link four plots and table to η. Name scalar versus station thresholds. | Use differing baseline and optimized chord. Drag and type η to match the optimized bytes and rows. Check Re=49,999 and 1,000,001, confidence 0.849 vs 0.850, missing σ and scalar-only σ. No invented curve or interpolated missing evidence. | Analysis + Desktop pixels · Codex CLI · `gpt-6.3-astra` xhigh |
| FR-176 | Wing C · partial | P2 | B · Search progress | `S/StudioWorkspaceView.Wing.cs`, `S/WingCandidatePane.cs`, `N/WingDesign/MultiFidelityGoalSeeker.cs`, `TN/WingGoalSeekerTests.cs`, `TD/StudioWingReviewTests.cs` | Stream genuine evaluation counts, tier and elapsed time. Show five starters, offline mode, Stop and partial results. | Run a seeded blocking search with and without a saved key. Both make zero provider calls. Stop after k completed evaluations. Within 2 s show exactly k completed, mark partial, preserve geometry and keep any prior report separate. Test zero completions too. | Analysis + Desktop clock · Codex CLI · `gpt-6.3-astra` xhigh |
| FR-177 | Wing C · stale | P1 | B · Preview / Promote | `S/StudioWorkspaceView.Wing.cs`, `S/WingCandidatePane.cs`, `TD/StudioWingReviewTests.cs` | Bind preview to source revision and brief. Provide one-action preview, explicit promote, stale rerun and revision-specific Undo. | Preview B over A, edit A elsewhere and try to promote. Require disabled action plus rerun and no mutation via typed command. Rerun, inspect delta, promote once, Undo once to exact prior hash. Identical bytes create no revision. | Desktop + authoring session · Codex CLI · `gpt-6.3-astra` xhigh |

### C · Scientific comparison and numerical controls

| Proposed FR ID | Refines / cross-ref | Priority | Surface / track slice | Exact owned files | Concrete remediation | Falsifiable red-first UI acceptance test | Recommended harness / model |
|---|---|---|---|---|---|---|---|
| FR-178 | FR-134 · refine | P2 | C · Held-load pair | `S/StudioWorkspaceView.Table.cs`, `N/Studio/StudioRevisionCompare.cs`, `TN/StudioCompareGateTests.cs`, `TD/StudioSolveTests.SbStudio.cs` | Join confirmed SimReq turns to runs by identity and exact point. Union study trims. Keep ambiguous history explicit. | Two single solves at 1,000 N reach different angles. Require one paired row with both angles. At 1,005 N lift do not flag. At 1,005.1 N flag. Different fixed angles remain a gap. Missing setup never inherits a load. | Analysis + Desktop · Grok Build · `grok-4.7` high |
| FR-179 | FR-134 · related | P1 | C · Water identity | `N/Studio/StudioRevisionCompare.cs`, `S/StudioWorkspaceView.Table.cs`, `TN/StudioCompareGateTests.cs`, `TD/StudioSolveTests.SbStudio.cs` | Match canonical conditions including salinity. Preserve distinct near values and label context-only depth. | Keep speed, temperature and trim equal. Change only fresh to salt. Require a labeled gap and zero computed delta. In one revision both water records survive. Repeat two values rounding to one label. Show half-wing depth as unused. | Analysis + Desktop · Grok Build · `grok-4.7` high |
| FR-180 | Studio C5 | P1 | C · Field legend | `S/StudioFlowViewportControl.cs`, `TD/StudioViewportTests.cs` | Share a signed zero-centered vik mapping and discrete y+ definition between fill, legend and labels. | Render Cf,x at −0.01, 0, +0.02. Sample the neutral zero stop and both sides against legend. Probe just below, at and above 1, 5, 30 and 300. Verify five flat bands, missing-value treatment and Cp control in all themes. | Desktop + pixel oracle · Grok Build · `grok-4.7` high |
| FR-181 | FR-095/134 · related | P2 | C · Plot and table | `S/StudioWorkspaceView.Table.cs`, `TD/StudioSolveTests.SbStudio.cs` | Use ShownSidePaneChart to identify the primary grid. Right-align numeric cells, retain TSV copy, explicit units and all-source parity. | Load pressure, speed and revision models. Pick pressure, then deliver speed. Check active label, same point, aligned decimal bounds and focus. Switch charts. Deliberately change one displayed value and require P5 to fail even for a secondary series. | Desktop + parity mutant · Grok Build · `grok-4.7` high |
| FR-182 | FR-108 · refine | P2 | C · Area 4 limit | `D/Sweeps/OptimizeWorkspaceView.axaml`, `D/Sweeps/OptimizeWorkspaceView.axaml.cs`, `D/Sweeps/SweepController.cs`, `TD/OptimizationDesktopTests.cs` | Distinguish default and stated dimensionless root bending limits. Echo actual judgment and route limitations. | Enter 0.90 and explicitly 1.00. A strip-capable run must judge the stated row. Estimator must refuse both. An unchanged default can run with an explicit unjudged note. Reject invalid and nonfinite input before launch. | Desktop + optimizer fixture · Grok Build · `grok-4.7` high |
| FR-183 | FR-097 · refine | P3 | C · Notebook bind | `D/Notebook/NotebookWorkspaceView.axaml.cs`, `TD/NotebookDesktopTests.cs` | Time view projection, binding and layout separately. Move pure work off-thread or batch the offending UI stage. | Open the same solved wing cold and warm. Record worst dispatcher slice against one measured refresh interval. Require each slice below that interval with correct first frame, selection and no late bind after switching wings. | Desktop + dispatcher trace · Grok Build · `grok-4.7` high |

### D · Windows lifecycle, storage and mockup references

| Proposed FR ID | Refines / cross-ref | Priority | Surface / track slice | Exact owned files | Concrete remediation | Falsifiable red-first UI acceptance test | Recommended harness / model |
|---|---|---|---|---|---|---|---|
| FR-184 | FR-124 · verify fix | P2 | D · Licence consent | `D/SolverSetup/SolverSetupView.axaml`, `D/SolverSetup/SolverSetupView.axaml.cs`, `D/SolverSetup/SolverSetupCopy.cs`, `TD/SolverSetupViewTests.cs` | Preserve shown-before-accept. Associate remaining count with the focused terms, preserve identity and announce readiness. | Tab through two collapsed licences. Hear reason and 2→1→0 remaining. Expanding one cannot enable either acceptance route early. Focus survives rebuilding. New or unavailable text blocks acceptance. Empty text never grants consent. | Desktop + external UIA · AGY · `gemini-4-carbon-high` |
| FR-185 | FR-120 · refine | P2 | D · Resume offer | `D/Shell/ShellHost.cs`, `D/SolverSetup/SolverSetupView.axaml.cs`, `D/SolverSetup/SolverSetupCopy.cs`, `TD/SolverSetupViewTests.cs` | Offer an interrupted attempt once per launch with next step, privilege boundary and Later. Recheck before action. | Start a fresh shell on an interrupted attempt. Verify a reachable offer before visiting setup, zero launch/elevation calls until user action, Later persists the attempt, Continue resumes safely and a complete attempt stays silent. | Desktop + fake setup · AGY · `gemini-4-carbon-high` |
| FR-186 | FR-127 · refine | P2 | D · Folder change | `D/Run/RunsFolderPanel.axaml`, `D/Run/RunsFolderPanel.axaml.cs`, `D/Run/RunCopy.cs`, `TD/RunsFolderChoiceTests.cs` | Read one validated result. State that earlier runs remain outside reopen and automatic pruning until that root is selected again. | Switch A→B in both hosts. Check old-root notice, effective root and retention limits. Cancel and deny a choice, reset to default, then remove the saved folder. Require consistent event/text, no stale success and no deletion under A. | Desktop + picker stub · AGY · `gemini-4-carbon-high` |
| FR-187 | Ruling 354 | P3 | D · CPU / GPU advice | `D/Run/RunWorkspaceView.axaml`, `D/Run/RunWorkspaceView.axaml.cs`, `D/Run/RunCopy.cs`, `TD/RunFromProductTests.cs` | Separate active solver, forecast, wall seconds, CPU seconds and advisory solver-time comparison. Reuse the decision or link to its scoped report. | Check uncalibrated, overlapping ranges and a GPU fastest by 1.10×. No GPU recommendation appears as the actual backend. A qualifying ≥1.20× advisory still leaves Run unchanged. Missing CPU time reads unavailable. | Desktop + recorded CLI cases · AGY · `gemini-4-carbon-high` |
| FR-188 | CD12 · mockup | P2 | D · Setup illustration | `M/solver-setup.html` | Use existing semantic roles and mark the OS example. Preserve text readability in each reference theme. | Reproduce three Major color findings, retheme, then require zero design-system-color hits on this file with nonzero coverage and legible example labels in Light, Dark and HC. | HTML + craft gate · AGY · `gemini-4-carbon-high` |
| FR-189 | DX3 · mockup | P3 | D · Studio segments | `M/cli-centric-cfd-studio.html` | Inset both segment groups and replace the lone side stripe with a full selected-row state. | Reproduce two cramped-padding and one side-tab finding. After repair require zero of these on this file with nonzero coverage. Tab through both groups and the palette at narrow width. Preserve visible focus and selection. | HTML + craft gate · AGY · `gemini-4-carbon-high` |

**Exit and handoff.** The planned sequence was source and graph grounding → measurements → critique → four disjoint file sets → two-file delivery. The native detector refused its corpus, so the measured fallback used two HTML references and a separate AXAML scan. No UI behavior was changed. Under Ruling 365 lines 3113–3115, the Coordinator verifies the two-file fence and routes the review to `t3-pr42-lenses` for UX & Accessibility, UX Researcher / IA, AI Systems Engineer, Test Architect and Simplifier. The author cannot clear the veto. After five passes the Coordinator can join the documents and the Owner can triage the proposed rows.

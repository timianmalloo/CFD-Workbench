---
id: design-tip-corner-fillet
title: "Design: Tip corner points + G2 corner radii (FoilDSL 4.3)"
type: design
status: proposed
owner: "@timianmalloo"
phase: design-slice
tags: [foildsl, geometry, wingtip, planform, blend, g2, cad, notebook, design]
links:
  - { to: spec-rounded-wing-tips, rel: implements }
  - { to: design-rounded-wing-tips, rel: refines }
  - { to: investigation-rounded-tip-not-applied, rel: relates-to }
review-by: "2027-05-30"
summary: >-
  Build design for spec revision 2. Adds a FoilDSL 4.3 `corners` clause. A pure Core kernel (TipCornerMath) builds
  each edge's effective curve: the authored cubic, degree-elevated to 5 and trimmed at a tangent point, then a quintic
  G2 blend to the tip line, sized so its tightest radius is the stored radius. A single accessor gives every compute
  reader the effective edge, while authoring keeps the authored curves. Names every touched site, the red-first test
  plan and the build stages.
---

# Design: tip corner points + G2 corner radii

## 0. Grounding

- **Spec:** `docs/specs/rounded-wing-tips.md` revision 2. Operator decisions 2026-11-30: corner + radius, G2, Option A.
- **Investigation:** `docs/investigations/rounded-tip-not-applied.md`. Root causes, plus classes ACCEPTED-FIELD-NEVER-CONSUMED and PREREQ-MODE-HIDES-EDIT.
- **Rail-reader map:** a sub-agent survey of `src/` on 2026-11-30. Its main points, spot-checked by hand:
  - `Definition.Curves` is the only rail store.
  - `FoilSource.Print` writes it back, so an effective curve must never be put there.
  - The parser rejects degree ≠ 3, more than 16 points, and more than two control points at η = 1.
  - `ChannelEvaluator` (`Placement.cs:156-175`) inverts η(u) by bisection, so it tolerates dη/du = 0 at u = 1.
  - `Bernstein.Spans` (`Geometry.cs:995-1053`) and `SplineBasis` (`ConstrainedFit.cs:658-754`) are degree-generic.
  - The hard-coded degree-3 sites are `PointModel.cs:171`, `PlanformCurvature.cs:116, 218-222, 261, 286, 294, 307, 355`, and `AuthoringSession.cs:2109, 2123-2131` (the last are authoring).
- **Spikes (session scratchpad `spike/`):**
  - **S1:** quintic vs cubic G2 blend footprint.
  - **S2:** fixed shape fractions across corner angles.
  - **S3:** the mockup's Node smoke run (G2 at the junction to 1e-12, zero end curvature, refusal, round tip).

## 1. Data model

| Concept | Representation | Grain | History |
|---|---|---|---|
| Corner radii / round | `TipCorners(double Leading, double Trailing, bool Round)` on `Definition` (metres; `None` = all zero) | one per source revision | Type-2 with the source; enters `SurfaceHash` only when non-sharp |
| Effective edges | `EffectivePlanform(Curve Leading, Curve Trailing, CornerBlend? Le, CornerBlend? Te)`, derived and cached per `Definition` instance | one per definition | never stored |
| Corner blend | `CornerBlend(double[][] Q /*6 pts (η, x-units)*/, double UT, double RadiusMeters, double FootprintMeters, double[] TangentPoint, double[] EndPoint)` | one per non-sharp corner | never stored |

**Derive, don't store.** No blend points, tangent parameters, flat lengths or round-tip radii are written to the file.

## 2. Contracts

### 2.1 FoilDSL 4.3 (`FoilSource.cs`)

- **Version.** Accept `"4.3"` everywhere `"4.2"` is accepted (4.3 ⊇ 4.2). `EnsureHeader43` upgrades in an edit transaction that introduces corners. The 4.1 and 4.2 header helpers never downgrade 4.3.
- **Parse.** After `trailing`, an optional `corners` clause:
  - `corners round`
  - `corners { [leading <num>] [trailing <num>] }`
  - Numbers use `CheckNumericRange` with document units (`UnitScale`). Below 0 gives `DSL-UNIT`; NaN or overflow gives `DSL-LEX`. Under < 4.3 it is `DSL-SYNTAX`.
- **Validation.** If an edge carries a 4.2 `vertical` tip tangent and a non-zero corner radius or round, the result is `DSL-LOCK`.
- **Semantic JSON.** Add the `"corners"` key only when non-sharp, so sharp 4.3 = 4.2 = 4.1 semantic bytes for the same geometry.
- **Print.** Emit the clause inside `planform { }` after `trailing`, only when non-sharp.
- **Patch.** `PatchCorners(source, TipCorners)` is a text patch, the same pattern as `PatchTipCap`.

### 2.2 Kernel: `Core/TipCornerMath.cs` (new, pure, zero I/O)

Public surface (internal to Core unless noted):

```csharp
internal static class TipCornerMath
{
    internal const string RuleId = "cfdw-corner/1";               // in the semantic JSON + SurfaceHash
    internal const double ShapeA = 1.0 / 6.0;                    // b from TableC/TableB over c = t̂·ŝ (spike S5)
    internal static EffectivePlanform Effective(Definition d);    // identity (authored curves) when sharp
    internal static CornerBlend Blend(Curve authored, string path, double halfSpanM, int unitScale, double radiusM);
    internal static double MaxRadiusMeters(Definition d, string path);   // bisection, truncated to 0.01 mm
    internal static double RoundRadiusMeters(Definition d);              // flat == TipChord.MinimumMeters
    internal static Curve ElevateTrimJoin(Curve authored, double uT, double[][] q);  // exact degree-5 effective curve
}
```

**Algorithm** (spec A5.3), in the plan plane, metres:

1. Evaluate the authored cubic `C(u)` with η scaled to metres (`y = η · halfSpan`) and x in metres. All arithmetic is plain double; no `Math.Pow`.
2. Find `u_T` at arc length `L` back from `u = 1`. Use a fixed 64-point Gauss–Legendre arc-length table per Bézier piece, then 60-step bisection.
3. Build the blend:
   - `T = C(u_T)`, `t̂ = C'(u_T)/|C'(u_T)|`, `κ_T` = signed curvature.
   - `C'` = where the tangent line meets `y = halfSpan`. It needs `t̂.y > 0`; otherwise refuse with `DSL-TIP-CORNER-BOUNDS`.
   - `L_r = |C' − T|`.
   - `Q0..Q5` per the spec, with `d = 1.25·κ_T·(A·L_r)²`.
4. **Sizing loop:** find `L` such that `max κ(Q) = 1/r`. `max κ` comes from a fixed 256-sample scan plus 40-step golden-section refinement around the best sample. The outer solve is 60-step bisection on `L ∈ (0, L_max]`, where `L_max` is the arc length to the last interior control point's η. Both iteration counts are fixed, so the result is deterministic.
5. **Effective curve:**
   - Insert knots so `C` becomes Bézier pieces up to `u_T`.
   - Degree-elevate each cubic piece to quintic (closed form, exact).
   - Append the blend piece on `[u_T, 1]`.
   - The knots are clamped degree 5, with every interior breakpoint at multiplicity 5.
   - Convert back to (η, x-in-document-units).
   - The synthetic ids are `"~eff-<i>"`; `Ordinates`/tokens are empty; the curve is marked effective.
6. **Feasibility refusals** (`DSL-TIP-CORNER-BOUNDS`, `LimitMeters` = largest radius that fits):
   - the blend would start inboard of the last interior control point's η (`RTIP2-COPY-05`);
   - the flat tip edge would be below `TipChord.MinimumMeters` (`RTIP2-COPY-04`).

### 2.3 One accessor for compute

`internal static Curve Edge(this Definition d, string path)`:
- `leading`/`trailing` give `TipCornerMath.Effective(d).<rail>`;
- any other path gives `d.Curves[path]`.

The effective planform is cached in a `ConditionalWeakTable<Definition, EffectivePlanform>`.

Every compute site in §3 switches from `Curves["leading"|"trailing"]` to `Edge(...)`. Authoring sites keep `Curves[...]`.

**Guard (control for an effective curve reaching the store):** `FoilSource.Print` and `PatchControlValues` throw `InvalidOperationException` if handed a curve marked effective. A test asserts both throw.

### 2.4 Session and controller API

| Layer | API | Result |
|---|---|---|
| `AuthoringSession` | `SetTipCornerRadius(op, path, radiusMeters)` | commit or `TipEditOutcome` refused with `DSL-TIP-CORNER-BOUNDS` + `LimitMeters`, or `DSL-LOCK` for a legacy vertical tangent |
| | `SetTipCornerShape(op, "sharp" \| "radius" \| "round")` | `radius` from `sharp` uses the last non-zero radii or 0; `round` is refused with `DSL-TIP-CHORD-MIN` if the corner chord is below the minimum |
| | Corner drags (existing TipEnd gestures) | the limit check uses the flat tip edge (effective chord at η = 1) through `TipChord`, so `HoldAtChordLimit` must account for the blends (§3) |
| `WorkbenchController` | `ApplyTipCornerRadiusAsync(path, m)`, `ApplyTipCornerShapeAsync(shape)` | `CommitOutcome` with copy `RTIP2-COPY-04/05/08` |
| Receipts | `EditReference` arms `tip-corner` (`Curve` = path, `Rule` = null) and `tip-corner-shape` (`VertexId` = shape) | validated on reopen like the existing tip arms |

### 2.5 Notebook

- `RecipeSeeder.EmitFoilDsl(..., double? cornerLeMeters, double? cornerTeMeters)` emits `foildsl "4.3"` with a `corners` clause when either value is > 0. With the 3D cap, the version is 4.3, which is a superset of 4.2.
- `NotebookRecords.MaterializeCandidateDsl` passes `TipLeRadiusMm / 1000`, `TipTeRadiusMm / 1000`. It then runs `Geometry.Assess`. A `DSL-TIP-CORNER-BOUNDS` refusal becomes a `ContractError` whose message names the largest radius that fits. The orchestrator already surfaces candidate refusals.
- The response contract text for `tipLeRadiusMm` becomes "tightest radius of the leading-edge tip corner's smooth blend, mm; 0 = sharp".

## 3. Change-surface list (E7)

The rail map covers every site; this list says which side each lands on. **C** = switch to `Edge()`; **A** = stays on authored; **N** = new.

1. **Store / DSL:** `FoilSource.cs` (N: parse, validate, semantic, print, patch, version; A: everything else).
2. **Kernel:** `TipCornerMath.cs` (N).
3. **Geometry proof:**
   - C: `Geometry.cs:149-150, 368-375, 571-665, 711-822` (spans built from `Edge()`).
   - A: `CheckTangentRows`.
   - `Assess` catches `DSL-TIP-CORNER-BOUNDS` from `Effective` and returns Invalid with that code.
4. **Estimates:** `WingEstimates.cs:29-146` (C). The terminal substitution generalises to `η = 1 − (1−η_last)·s³` when a corner is rounded (cube-root contact, spec A5.5).
5. **Placement / loft:**
   - C: `Placement.cs:325, 506-511`.
   - The tip clustering trigger (`TipCapMath.HasVerticalTip`) becomes `HasTipTurn(d)` = vertical tangent OR any corner radius > 0.
   - C: `CadExportExtractor.cs:576-597, 603-711, 816-860, 909-913`; `FoilSource.RootAndTipChords` (C for the tip).
6. **Curvature / views:**
   - `PlanformCurvature.cs` comb functions generalise to `curve.Degree` (C).
   - `PointModel.Project`: `Points` from the authored curve, `Samples` from `Edge()`. `CurveView` gains `Corner` (radius-handle point, tangent point and radius, or null).
   - `PointModel.cs:171` generalises.
7. **Tip chord:**
   - `AuthoringSession.RequireTipChord` (`:725-737`) and every `TipChord.Meets/Admits` read the effective chord at η = 1 (C).
   - `HoldAtChordLimit` (`:1022-1048`) stops a corner drag where the flat reaches the minimum (C via a bisection on the dragged ordinate, like the existing limit).
   - `ChordDimension` `tip-chord` edits the corner chord (A), then `Assess` (C).
8. **Analysis:** every analysis reader goes through `Placement`/`WingEstimates`/`Assess`, so it needs no direct change. The disclosure row is added in `AnalysisProjection` when corners are non-sharp.
9. **Desktop:**
   - `PropertiesView.TipGroup`: new rows. Tangent rows only for legacy vertical files.
   - `PropertiesPane.axaml.cs`: `tip:corner-shape` choice, `tip:le-corner` / `tip:te-corner` inputs with the `UseLink` allowlist, and commit handlers.
   - `PlanCanvas.cs`: dotted authored outline when any radius > 0; radius handles (hit test, drag and keyboard nudge through the controller); comb on `Samples`.
   - `WorkbenchController.EdgeHullCrossing` uses `Edge()` spans.
   - `ExportSession` and the export copy summary row.
10. **Notebook:** `RecipeSeeder`, `NotebookRecords`, `AssistantResponseContract` (copy).
11. **Docs:** `docs/specs/foildsl.md`, which `check-foildsl-spec-sync.py` requires in the same commit as `FoilSource.cs`, plus `DESIGN.md` copy rows on approval.

## 4. Failure modes

| Mode | Disposition | Control |
|---|---|---|
| Radius too large for the flat minimum or the edge length | Prevent | `DSL-TIP-CORNER-BOUNDS` + `LimitMeters`; "Use max" |
| A blend crosses the other edge (heavily swept, short tip) | Prevent | `Assess` on effective edges, giving `DSL-EDGES-CROSS` |
| An effective curve reaches `Print` | Prevent | guard + test (§2.3) |
| A compute site still reads authored edges | Detect | test: a rounded wing's area, Placement tip section chord, STL bounds, VLM reference area and comb samples all differ from the sharp wing and agree with each other |
| A corner drag with large radii leaves too little flat | Prevent | drag limit on the flat |
| Non-determinism across OS | Prevent | fixed iteration counts; no `Math.Pow` |
| Legacy 4.2 vertical tangent + corners | Prevent | `DSL-LOCK` |
| Quadrature fails at the cube-root end | Prevent | `s³` substitution; `Converged` asserted in tests |

## 5. Test plan (red-first)

The Core tests go in `RoundedTipTests.cs` (new region) and a new `TipCornerTests.cs`; Desktop tests in `RoundedTipDesktopTests.cs`; Notebook tests in `NotebookTests.cs`.

| ID | Test | Red on today's code because |
|---|---|---|
| T-TC-01 | 4.3 grammar: parse, print round-trip, semantic hash rules, and the A8 boundary set | no `corners` clause |
| T-TC-02 | Kernel: G2 at the junction (curvature match < 1e-9 relative, position < 1e-12 m), end curvature 0, tightest radius = r ± 1e-6 r on straight and curved edges at corner angles 60/90/120°, degree-5 effective curve equals the authored curve on `[0, u_T]` (≤ 1e-12 m) | no kernel |
| T-TC-03 | Max radius and round tip: flat = minimum ± 1e-5 m; max-radius commit is admitted; max + 0.01 mm is refused | — |
| T-TC-04 | Session: set radius, set shape, undo to 4.1 bytes, corner drag keeps radii, refusals keep bytes | no API |
| T-TC-05 | Downstream consistency: rounded vs sharp area, MAC, Placement tip chord, STL size, STEP verify, 3DM valid, VLM reference area; plan samples vs Placement within 0.05 mm | compute sites read authored edges |
| T-TC-06 | `Print` guard rejects an effective curve | no guard |
| T-TC-07 | Notebook: radii change the DSL bytes; handoff shows the radii; infeasible radii refused with max | radii dropped (fails today, which is the investigation's red) |
| T-TC-08 | Field-consumption perturbation test over `CandidateIntentDelta` (investigation P2) | fails today on the radii |
| T-TC-09 | Desktop through the pane: type the LE corner radius on a fresh wing (no other row) and the outline changes; refusal shows Use-max; Round tip sets read-only rows; legacy vertical file shows tangent rows (PREREQ-MODE-HIDES-EDIT control) | rows do not exist |
| T-TC-10 | Desktop plan view: radius handles exist only when a radius > 0; the dotted sharp outline is drawn; a keyboard nudge commits once | — |

**Mutants** (must be killed):
- `ShapeB` 0.55 → 0.45;
- the curvature-matching `d` = 0;
- `Edge()` returns authored;
- the flat check uses the corner chord.

## 6. Build stages (one track, branch `feat/tip-corner-fillet`)

1. **Core grammar + kernel** (T-TC-01..03, 06).
2. **Accessor and compute-site migration** (T-TC-05 Core parts; WingEstimates `s³`).
3. **Session + controller API** (T-TC-04).
4. **Notebook + field-consumption control** (T-TC-07, 08).
5. **Desktop** (T-TC-09, 10; T-TC-05 render parts).
6. **Docs:** `foildsl.md`, `DESIGN.md` copy rows marked proposed, proof note.

Then the full ring and the join.

## 7. Open questions for review

1. **Geometry.**
   - Is the quintic construction with fixed fractions right, or should the fractions depend on the corner angle (spike S2)?
   - Is a tightest-radius definition by sampling plus golden-section acceptable for determinism and accuracy?
   - Is exact degree elevation with full-multiplicity knots the right representation for the proof and STEP export?
2. **CAD UX.**
   - Are the corner shape picker, the always-editable radius rows, the radius handles on the tip line and the dotted sharp outline consistent with Rhino/Shape3d expectations?
   - Is "radius = tightest radius of the blend" the label a CAD user expects?
3. **Hydrodynamics.**
   - Is VLM/strip resolution adequate when the chord falls with cube-root behaviour to a 5 mm flat?
   - Does Ruling 91's tip-strip floor (r ≥ 0.02) still cover the rounded outline, and what disclosure is honest?

## 8. Review record (2026-11-30)

| Reviewer | Verdict | Cleared by |
|---|---|---|
| Computational geometry | **BLOCK** (P0-1: the corner rule had no identity in the payload) | Rule id `cfdw-corner/1` in the semantic JSON and `SurfaceHash`; rule 1 frozen in spec A5.3; G2 measured on the stored effective curve on both rails (T-TC-02). **Cleared in stage 1.** |
| Marine-CAD UX | PASS-WITH-CONDITIONS (soft veto) | House three-step nudge; radius rows editable under Sharp (mockup fixed); drag-stop copy names the flat (RTIP2-COPY-11); Escape cancels with no undo step; T-TC-09/10 through the pane and canvas keyboard paths. |
| Hydrodynamicist | PASS-WITH-CONDITIONS (narrow veto on C1–C3) | Blend strips "Not judged — tip blend" and never govern (C1, a *proposed* ruling for the operator); S2-R sweep as a follow-up (C2); RTIP2-COPY-10 replaced and US-RT8 amended (C3). |

**Amendments adopted** (each is now in the spec or in §9 below):
1. **Rule 1 replaces the fixed fractions** (geometry P1, spike S2 confirmed it independently):
   - `a = 1/6`; `b` comes from a 36-node table over `c = t̂·ŝ` (spike S5);
   - both legs have length `s`;
   - the turn has no trig call.
2. **Contact order per rail** (geometry P1): `EffectivePlanform.ContactOrder` returns 1 plain, 2 vertical, 3 blend. `TipCapMath.IsVerticalTip` returns false for an effective curve, so `Points[^2].η = 1` on a blend can never pass for a vertical tip.
3. **Refusals inside the kernel:**
   - monotone η coefficients and `Q2.η < 1` (geometry P2-4);
   - edge curvature `· r < 1` (P2-5);
   - post-check `|r_found − r| ≤ 1e-6 r` (P2-5).
4. **Every local curvature maximum is refined**, not only the best sample (P2-5).
5. **WingEstimates terminal substitution:** the exponent is the lcm of the two rails' contact orders (s², s³ or s⁶) (P2-6).
6. **CAD export tip stations:** stations at even steps of the blend parameter plus the image of `u_T` (P2-7). T-TC-05 runs a STEP verify at 60° and 120° with the largest radius that fits.
7. **Analysis:** blend strips are "Not judged — tip blend" and never govern the run verdict or the Ruling 86 cavitation station. The `AnalysisProjection.RunVerdict` and SectionTier governing-station sites join the E7 list (hydro P1).
8. **Coarse lattice:** fewer than 6 strips inside any blend carries the `OutsideLattice` label (hydro P1).
9. **UX:**
   - blend-on-tip-edge readouts and a blend-start tick;
   - a radius handle on a selected sharp corner;
   - hit priority between overlapping handles;
   - 0.01 mm precision;
   - picking Rounded seeds visible radii (UX P2).

**Not adopted, with reasons:**
- **Piegl–Tiller whole-curve elevation** (geometry P3), which would keep authored knots at multiplicity 3. Effective curves are read only by compute paths, and no reader treats a degree-5, multiplicity-5 knot as an authoring anchor. Bézier-span elevation is simpler, and its identity on `[0, u_T]` is measured at ≤ 1e-12 m. Revisit if a reader starts reporting continuity from knot multiplicity.
- **An unknown-rule refusal path:** the file cannot name a rule. Rule 1 is implied by grammar 4.3, so a new rule needs a new grammar version.

## 9. Build progress

| Stage | State |
|---|---|
| 1. Grammar + kernel | Done (13cf52e9). T-TC-01, 02, 03 and 06 pass. Mutants `d = 0` and `b − 0.1` are killed. |
| Kernel speed | Done (c9dcd66e). Track B measured 6–12 s per corner-state call and 192 ms per drag frame. Sizing now bisects on `u`; the rule is unchanged. Release measurements: 1.9 ms for two blends, 33 ms for the largest-radius search, 63 ms for Round tip. `TipCorner_Perf_*` prints them and fails on a regression. |
| 3–4. Session + Notebook (track B) | Merged (b36c1adb). T-TC-04, 07 and 08 were each observed red first. |
| 2. Compute readers + analysis (track A) | Merged (be1a7f5d). T-TC-05 (7 Core checks) and 3 Analysis checks were each observed red first. Mutant `Edge()` → authored is killed. |
| 5. Desktop (track C) | In progress |

**Doc deltas from the tracks:**
- **§3.5 Placement and loft.** When corners exist, a nested station family replaces the sine clustering: even steps in η up to the blend start, then `1 − (1 − η_s)·w³` outboard. Each coarse station is also in the `n → 2n − 1` refinement, which is what lets the STL deviation check converge. CAD export adds 16 initial stations per blend.
- **§3.8 Analysis needs direct changes,** correcting the design's earlier "no direct change":
  - blend strips get stored reason `ANA-TIP-BLEND` (approved, Ruling 279; listed in ADR 0011 Amendment 1);
  - `Labels` rows and `SectionTier` blend counts;
  - strips are marked from the innermost blend start only (`simplify:`).
- **Public Core API added:**
  - Track A: `Planform.TipBlends`, `TipBlendSpan`, `TipCornerView`, `CurveView.Corner` / `.Degree`.
  - Track B: `AuthoringSession.SetTipCornerRadius` / `SetTipCornerShape`, `TipCornerState.Of`, `GestureLimit.FlatTipEdge`, `TipChord.HoldFlatTemplate`.
- **Notebook:** the radius range is 0–200 mm, and 0 means sharp.

**Open items:**
- `Planform.Probe` still reads the authored rails, so the CAD `tip_chord` readout shows the corner chord.
- Candidates certified on the sharp outline in projects saved before this change fail handoff with `DOC-INTEGRITY` (untested).
- A drag of an interior point that eats the flat is refused at release, not held during the gesture.

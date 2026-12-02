---
id: mockup-tip-corner-fillet
title: Tip corner + radius — interactive plan-view mockup
type: design
status: in-review
owner: "@timianmalloo"
phase: ui-design
tags: [mockup, cad, wingtip, planform, blend, g2, radius, round-tip]
links:
  - {to: spec-rounded-wing-tips, rel: implements}
  - {to: design-tip-corner-fillet, rel: documents}
  - {to: design-language, rel: depends-on}
review-by: 2027-01-31
summary: >-
  Interactive mockup of spec revision 2. You can drag the LE and TE corner points along the tip line, drag a radius
  handle or type a corner radius (a smooth G2 blend whose tightest radius is the typed value), and switch between
  Sharp, Rounded corners and Round tip. It shows the curvature comb, the blend control points and the dotted sharp
  outline, plus the refusal and "Use max" repair. For the operator to check the feel before code.
---

# Tip corner + radius — mockup

Open `tip-corner-fillet.html` in a browser. It is self-contained, with no network access.

**What to try**
- Type an LE corner radius of 60 and press Return to see the refusal, then click "Use … mm".
- Drag a square corner handle, and the radius stays the same.
- Drag a round radius handle along the tip edge.
- Pick "Round tip", then drag a corner.
- Turn on "Blend control points" to see the six quintic control points.

**What was checked (2026-11-30)**

A Node run of the page's script against a minimal DOM stub (session scratchpad `spike/mockup_smoke.mjs`) passed 14 checks:
- The tightest radius equals the typed radius (18.0000 / 10.0000 mm).
- Each blend starts on the edge with the edge's curvature, matching to 1e-12.
- The curvature is 0 where each blend meets the tip edge.
- A 500 mm radius is refused with "largest that fits 48.10 mm", and "Use max" commits it.
- Round tip leaves a 5.01 mm flat.
- Sharp restores the corner chord.

Visual rendering was not checked by a browser run, because Playwright is not installed on this laptop.

**Mockup limits**
- The edges are single cubic Béziers. The product uses the authored B-spline edges.
- The wing is fixed: half span 457.5 mm, root chord 112.4 mm.
- There is no undo.

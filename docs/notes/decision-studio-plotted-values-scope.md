---
id: decision-studio-plotted-values-scope
title: Studio's plotted-values table covers the flow's plots, the speed curve and the revision compare, not the live run curves
type: decision-note
status: in-review
owner: "@timianmalloo"
tags: [studio, table, accessibility, proof-gates]
links:
  - {to: spec-cli-centric-cfd-studio, rel: refines}
review-by: 2027-03-16
summary: US-8 asks for a table with exact parity for any active plot; Studio's Table view tables the pressure plot at the slice, the speed curve and the revision compare, and says in the table that the live run curves (residuals, lift and drag by iteration) are not included. A recorded deviation (Ruling 350 A c).
---

# The plotted-values table does not include the live run curves

**Decision (Ruling 350 A c).** Studio's Table view shows a **Plotted values** section (item 16, W2-S S-b). It holds the
values of these plots exactly as drawn: same numbers, same rounding, same order.

- the pressure at the slice (the section Cp plot);
- the speed curve of a sweep;
- the revision compare (`r_a` vs `r_b`, item 28).

It does **not** hold the **live run curves**: the residuals, lift and drag by iteration that the side pane draws while a run
solves. The table says so in one line under its heading (COPY-1357).

## The deviation

US-8 in `docs/specs/cli-centric-cfd-studio.md` reads: *"Given any plot or 3D flow view is active, when I toggle Table, then a
linked accessible table displays exact numeric parity with the plotted quantities"*. "Any plot" includes the live run curves.
This decision narrows it for now. The live curves have no table twin.

## Why

- **Size and churn.** A run's curves grow by one row per iteration while it solves: thousands of rows, rewritten on every
  update. The table rebuilds only when its text changes (`ShowPlottedValues`), and a table that changes every iteration is
  not one a screen reader can follow.
- **What P5 reads.** P5's check (item 16) compares the table with the plots the verdict rests on: the flow's plots, the speed
  curve and the compare. The verdict does not cite an iteration-by-iteration value. A run's convergence is recorded as window
  means in its run record (`ResidualSummary`), which the run stream and the compare already show.
- **Honest scope.** The table names what it leaves out. It never implies that its rows cover every plot.

## What would change it

A request to table a run's history, or an accessibility review that finds the live curves need a text equivalent. The
upgrade then is a table of the run's sampled history (one row per logged iteration window, not per iteration), tied to the
curve the same way the other twins are. The `simplify:` marker on `ShowPlottedValues`
(`src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.Table.cs`) carries the same trigger.

## Not affected

- P5's parity check and its held state (COPY-1342) work as before.
- The run curves stay in the side pane. Ruling 350 B puts them behind the pane's chart selector (Run curves).

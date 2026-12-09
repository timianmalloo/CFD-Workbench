---
id: proof-w4-guided-desktop
title: "W4 track E: the guided assistant on the Desktop product path"
type: proof-pack
summary: "Red-first ledger for track E: the AssistantComponent out of the controller, the guided sidebar as the single CAD entry point, the consent preview's refusal marks, the FR-020 copy scan, and the story checks."
status: active
owner: "@track-e-guided-desktop"
phase: implementation
tags: [w4, guided-assistant, desktop, red-first]
links:
  - { to: rulings, rel: depends-on }
  - { to: proof-w4-guided-core, rel: depends-on }
---

# W4 track E: the guided assistant on the Desktop product path (Ruling 310 D3, Ruling 311)

Proof note for `feat/w4-guided-desktop`. The reproducing script is `bash docs/proof/w4-guided-desktop/run-guided-desktop-checks.sh`.
It builds the Desktop tests in Release once and runs the `--wave11-ai` suite filtered to this track's checks.

## Red-first ledger (H10)

Each row is a check, the commit where it was red, the red line, and the commit where it turned green.

| check | red commit | red line | green commit |
|---|---|---|---|
| `GuidedE_AssistantComponent_OwnsHubApplyPathAndDisposal_NoPartialController` | (this commit) | `FAIL ... the controller still owns assistant members: get_LastAssistantGeometryEdit, ..., OnAssistantStateChanged, PreviewAssistantGeometryEdit, ApplyAssistantGeometryEditAsync` | pending |
| `GuidedE_SingleCadEntryPoint_SidebarNotPromptBar_NoKeyCard` | (this commit) | `FAIL ... the model area still hosts a CAD prompt bar: CadAssistantBar` | pending |

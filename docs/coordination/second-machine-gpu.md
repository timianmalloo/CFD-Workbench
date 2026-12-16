---
id: coordination-second-machine-gpu
title: "Second machine - the GPU and SU2 session on the x64 NVIDIA laptop, and how it meets this plan in git"
type: plan
status: accepted
owner: "@claude-e2e-coordinator"
tags: [coordination, gpu, su2, x64, git, rendezvous]
links:
  - { to: coordination-cli-solver-e2e, rel: relates-to }
  - { to: rulings, rel: relates-to }
review-by: "2027-01-15"
summary: >-
  The user started a GPU-versus-CPU and SU2 session on a second laptop (x64, NVIDIA GPU) on 2026-12-16. This page is the
  rendezvous: the ARM64 laptop's coordinator alone moves main and numbers rulings; the second machine works on gpu/* branches,
  uses its own id ranges, and hands work back through git.
---

# Second machine: the GPU and SU2 session

The user started this session on 2026-12-16 on a second laptop: Windows x64, an NVIDIA GPU, 128 GB of memory. The CLI and
solver end-to-end plan ([cli-solver-e2e.md](cli-solver-e2e.md)) runs on the ARM64 laptop. Both sessions read this page at
grounding. It revives the shape of the retired [two-machine.md](two-machine.md) (Ruling 106), with lighter tooling.

## Who does what

| | ARM64 laptop (this plan's coordinator) | x64 GPU laptop (the GPU and SU2 session) |
|---|---|---|
| Moves `main` | yes, the only one, through `conductor-join.py` | never |
| Numbers rulings | yes, the only one (two machines would mint the same number) | never: it asks, and the user or the Owner answers |
| Pushes | `main` and `e2e/*`, `w2/*` branches | only `gpu/*` branches |
| Machine lease | `.tmp-cfd/SOLVER-BUSY` on this laptop | its own, on its own machine; the two never share a solver |

## Id ranges (no number is minted twice)

| Register | The x64 GPU session uses | Why |
|---|---|---|
| Backlog rows (`docs/backlog/forensic-review-rev2.md`) | FR-140 to FR-159 | this plan uses FR-122 upward |
| Copy ids (`DESIGN.md`) | COPY-1400 to COPY-1499 | this plan holds COPY-1250 to 1329 |
| Rulings | none: a decision request goes in its branch's `docs/proof/gpu-*/decisions.md` and the coordinator files the ruling | one numbering authority |
| Defect classes | names prefixed `GPU-` | the register is keyed by name |

## Shared code it must not change without a seam

These are under active edit on the ARM64 laptop in Wave 2. A change here from the GPU branch is a seam: name the file and the
reason in the branch's `docs/proof/gpu-*/seams.md`, and the coordinator answers before the join.

- `src/CfdWorkbench.Analysis/CfdRun/**`: W2-R1 (resume gate, write interval), W2-S (study record, case-run parameters)
- `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs`, `TypedCaseModel.cs`, the structured wing mesher: the FR-086 grid study
  rests on them, and the FR-082 mesher slice is starting
- `src/CfdWorkbench.Analysis/RunSetupRefusals.cs`, `RunsFolderSetting.cs`: W2-R2
- `src/CfdWorkbench.Desktop/Studio/**`, `StudioWorkspaceView*`: W2-S

A new SU2 or GPU substrate in its own files, with its own tests and proof under `docs/proof/gpu-*/`, needs no seam.

## The rendezvous

```
x64:   git fetch && git merge origin/main             (start of every task)
x64:   work on gpu/<topic>; commit at checkpoints; git push -u origin gpu/<topic>
x64:   docs/proof/gpu-<topic>/receipt.md: the commit tested, the machine, the commands with exit codes
x64:   tell the user the branch is ready (or message the coordinator if Remote Control lists it)
ARM64: the coordinator reviews (the CFD and Security lenses as the change needs), joins with conductor-join.py on a green
       suite and CI, and pushes main
```

- A measured GPU or SU2 number is evidence from that machine only. It says so, with the machine, the driver, and the build.
- The ARM64 laptop has no NVIDIA GPU. Nothing GPU-only becomes a default without a CPU path that still works on ARM64 and x64
  (the user's principle: portability between architectures without worrying about builds).
- The repository is public: no secrets, tokens or host names in a receipt.

## Messages

The pack's own mail (`.agents/mail/`, `.agents/requests.jsonl`) is git-ignored, so it never crosses machines. The two
laptops talk through `docs/coordination/xmsg.jsonl` instead, with `tools/xmsg.py` (stdlib Python, a plain command that any
harness or shell runs). Machine names are roles: `arm64` (this plan's coordinator) and `x64-gpu`. Never a host name.

```
start of every task:   git fetch && git merge origin/main && py -3.15 tools/xmsg.py unread --as <me> --mark
post:                  py -3.15 tools/xmsg.py post --from <me> --to <arm64|x64-gpu|both> --kind <kind> [--ref <branch or id>] --text "..."
then:                  git add docs/coordination/xmsg.jsonl && git commit && git push   (x64-gpu: on its gpu/* branch)
other:                 py -3.15 tools/xmsg.py list --last 10      py -3.15 tools/xmsg.py check
```

- Kinds: `handoff`, `ready`, `review`, `decision-request`, `ruling`, `blocked`, `done`, `note`. A ruling is announced here, but
  only the coordinator numbers it in `docs/notes/rulings.md`.
- The file is append-only and union-merged (`coord-register`), so two laptops appending never conflict. Ids carry the time, the
  machine and a random suffix, so they never collide. A read mark is its own line (`{"read", "by", "at"}`), one per machine,
  so the two laptops never rewrite one field. Commit the file after `--mark` so the mark travels.
- The repository is public: the tool refuses text that looks like a token, key or password, and `check` (run by
  `tools/check-docs.py`) flags one. Write no secrets and no host names.
- The x64 laptop commits the file on its `gpu/*` branch. The coordinator merges that branch at the join, so a message from
  x64-gpu reaches arm64 when the branch is merged or fetched (`git show origin/gpu/<topic>:docs/coordination/xmsg.jsonl`).

## Ruling 349 notes

- Numbers are not comparable across the two machines yet. Any Cl, Cd or y+ from the x64 laptop carries its processor and
  solver build, and is not set beside the ARM64 laptop's results as the same case until the cross-processor check of
  Ruling 339 OQ-5 is measured.
- No hostname in any commit, from either machine (a standing user rule).
- An offer, for the user to decide: that laptop is the first x64 computer in reach. If its solver is not yet installed by
  hand, running the guided setup there after FR-119 joins would be the x64 proof that Rulings 339 and 340 lack. It is not the
  clean-computer proof if WSL is already enabled.
- **Accepted by the user (2026-12-16).** After FR-119 (W2-R2) joins main, the x64 laptop runs the guided Solver setup from the
  app (Run all remaining steps) and records the result in `docs/proof/gpu-x64-setup/receipt.md`: the commit, the steps run, the
  distro made, the time to Ready, and the read-only package check. The coordinator says on this page when FR-119 is on main.
  The run must not remove or change any distro the GPU work already uses.
- **FR-119 is on main (2026-12-16).** W2-R2 joined at cd5b063d (merge fb699c6f): the setup window runs its remaining steps
  unattended after one combined consent. The x64 guided-setup proof above may start from any main at or after cd5b063d.

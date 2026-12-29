---
id: spec-p2p-solver-offload
title: "Spec: run solves on my other computers (local-network solver offload)"
type: spec
status: draft
owner: "@timianmalloo"
phase: "specification: open questions decided by Ruling 339; adversarial gate run"
tags: [spec, cfd, openfoam, offload, lan, pairing, helper, security, arm64, x64, run-substrate, portability]
links:
  - { to: proposal-p2p-solver-offload, rel: refines }
  - { to: adr-application-stack, rel: depends-on }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: adr-0011-analysis-run-storage, rel: relates-to }
  - { to: adr-0015-studio-primary-shell-and-durable-envelope, rel: relates-to }
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
  - { to: coordination-cli-solver-e2e, rel: relates-to }
  - { to: proposal-solve-sweeps-and-optimization, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-06-13"
summary: >-
  What it means for a designer to send CFD solves from the laptop they design on to their other Windows laptops on the
  same home or office network, x64 or ARM64, and get the results back as if they ran locally. Specifies the domain
  (design computer, helper, pairing, job, result bundle, trust), the stories and falsifiable criteria, the UX flows and
  the UI intent. Governed by the user's principle: ease of use, and portability between architectures without anyone
  building or matching builds by hand. Its sixteen open questions are decided by Ruling 339.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
---

# Spec: run solves on my other computers

- **Status:** In review: open questions decided; adversarial gate passed with conditions. OQ-1 to OQ-16 are decided by **Ruling 339** (Owner seat, DR-339, relayed by
  the coordinator on 2026-12-15); each decision cites it (DI7).
- **Tier:** T1. Pairing, trust and remote execution cross a trust boundary.
- **Author / date:** track S1 (spec-p2p-offload), 2026-12-15, from `docs/proposals/p2p-solver-offload.md`.
- **Related:** the proposal (refined here); ADR-0003 (stack, no egress); ADR-0014 (solver in WSL2); ADR-0011 (run storage);
  ADR-0015 and `spec-cli-centric-cfd-studio` (Studio is the primary shell); Rulings 333 D6, 335, 336 and 338.

**Governing principle (the user's words, 2026-12-15):** *"ease of use, portability between architectures without worrying
about builds."* In this spec it means two testable things:

- **P-EASE.** The designer at the design computer does as little as possible to set up and use a helper: pair once, then
  choose where a run goes. They never handle certificates, ports, addresses or files.
- **P-PORT.** The same CFD-Workbench version runs on x64 and ARM64. Nothing the designer builds, compiles, picks or
  matches by hand depends on the processor, on either computer.

**Confidence labels.** **[Verified]** observed in this tree (branch `spec/p2p-solver-offload`, base `fea0af73`) at the cited
place, or read in the cited source this session. **[Inferred]** follows from verified facts, not yet run. **[Flagged]**
unknown or at risk. `assume:` lines carry the belief, its check and what breaks if it is false.

## Stage 0: grounding and reconciliation

The proposal was written on `44ad522d`. On this base, four of its facts have changed or need adding:

| Fact on this base | Source | Effect on this spec |
|---|---|---|
| The seam has four steps: `Mesh`, `CheckMesh`, `Solve`, `SampleFlow`. `SampleFlow` samples a converged wing run's velocity into `postProcessing/flowField/`. | `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs:14`, `:348`; `FlowFieldSampling.cs:28-37` [Verified] | A helper must run all four steps. The velocity sample must come back with the result bundle. Its size is unmeasured [Flagged]. |
| `SubstrateProcessResult` gained `WingPatchAreaSquareMeters`. | `ICfdRunSubstrate.cs:39-53` [Verified] | Results measured on a helper carry every field the local result carries. |
| `StudioPlanRunner` exists. It solves a plan's points **one after another** and writes the flow bundle from the case folder after a converged run. | `src/CfdWorkbench.Analysis/Studio/StudioPlanRunner.cs:30-50`, `:94-101` [Verified] | Spreading one plan over helpers (US-10) changes the plan runner's order. The flow bundle reads only `postProcessing/` (`FlowArtifactExtractor.cs:81-90`) [Verified]. |
| Guided Solver setup imports a distro named **`cfdw-openfoam2512`** and pins **amd64-only** Ubuntu and OpenFOAM artifacts, while it lists both architectures as supported. The run path and the setup step selector look for **`cfdw-openfoam2512-arm64`**. | `src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs:16`, `:188`, `:199-205`, `:240`; `StepSelector.cs:416`; `ICfdRunSubstrate.cs:116` [Verified] | Today no computer reaches a working solver through the app alone: on ARM64 the pins are for the wrong processor, and on x64 the imported name is not the one runs look for. **P-PORT fails at the solver-setup layer before any network work.** The defect is being fixed in W2 by track T6 (Ruling 339); that fix is the OQ-3 prerequisite and is not specified here. US-1 states what it must make true. |

Unchanged and still true: there is no product version in any `.csproj`, `.props` or `.targets` [Verified, search of the tree].
`tools/package-application.py` copies an existing build and builds nothing; there is no installer or release package
[Verified, `tools/package-application.py:2`]. CI builds and tests on `windows-latest` (x64) and `windows-11-arm`
(`.github/workflows/tests.yml:14`) but publishes no app [Verified]. The run key is architecture-blind and host-blind
(`src/CfdWorkbench.Core/CfdRun/CfdRunRecords.cs:253`) [Verified]. Ruling 333 D6 requires every surface that starts a
run to state what retention trimmed. Ruling 338 item 7 requires that one command string never works in the console
and fails in the window.

No earlier spec, ruling or backlog row covers offload [Verified, search of `docs/specs`, `docs/notes/rulings.md`,
`docs/backlog`]. No conflict with an existing spec was found.

---

## Part A — Functional specification

### Problem

A wing solve takes about two hours and holds 16 processor cores of the computer that runs it
(`docs/coordination/cli-solver-e2e.md:167`; `StructuredCase.cs:22`) [Verified, cited in the proposal]. While it runs,
the designer's laptop is busy, and a 12-point sweep takes about a day of one machine. Many designers own a second or
third Windows laptop, of either processor family, that sits idle. The product can use only the computer you sit at.

The underlying need, without a solution: **turn idle computers the designer already owns into solve capacity, without
making the designer a system administrator, and without making results less trustworthy than a local run.**

### Target users and jobs-to-be-done

- **Primary: the foil designer** (the product's existing persona). Works alone or in a small team. Has two to four
  Windows 11 laptops on one trusted home or workshop network. Designs and looks at flow on one of them.
  *Job:* "When a solve or a sweep would tie up my design laptop for hours, I want my other computers to run it, so I keep
  designing and get the answer sooner."
- **Secondary: the helper's owner.** Often the same person. Sometimes a household member whose laptop is lent.
  *Job:* "Let my laptop help when it is idle, and keep it safe and mine."

Not a user: a cluster administrator. Nobody sets up certificates, VPNs, a server or a scheduler.

### Core scenario

Dana designs on an ARM64 laptop. Her older x64 laptop sits in the workshop. She installs the same CFD-Workbench release on
it; the installer gives it the x64 build without asking. In the app on that laptop she runs the guided Solver setup and
turns on **Let my other computers run solves here**, then chooses **Pair**. A code appears. On her design laptop she opens
**Computers**, sees *Workshop laptop*, chooses **Pair**, types the code, and both screens say they are paired.

In Studio she types `/solve confirm --on workshop`. The review opens with that laptop's name and Computer ID, and she presses
**Start simulation**. The case goes to the workshop laptop in seconds. Studio's live curves
move as they do for a local run, and the status line says where the run is happening. She closes her laptop's lid for
lunch; the solve continues. When she opens it, the run view catches up. When the solve converges, the results come back,
the flow pane fills, and the run record says it was solved on an x64 computer, with the solver build and app version.
Nothing about x64 or ARM64 was hers to decide.

If this works end to end, the feature is worth building.

### In scope / out of scope

- **In:**
  - Pairing a helper once; trusting only paired computers afterwards.
  - Sending a whole run (stage, mesh, checkMesh, solve, flow sample) to one helper; watching it; cancelling it; getting
    the results back; recording it on the design computer.
  - Any mix of x64 and ARM64 design computers and helpers, with the same release on each.
  - Getting a helper's solver ready through the app's own guided setup on either processor (P-PORT prerequisite).
  - Surviving a design computer's sleep, network loss and restart, and a helper's restart.
  - Spreading the points of one plan or sweep over several helpers.
  - The same verbs in Studio, the Run area and the console.
- **Out (non-goals):**
  - Internet, cloud or cross-site offload; any relay, port mapping or rendezvous server (ADR-0003: no egress).
    > **Proposed amendment, NOT IN EFFECT until the Security lens clears it (Ruling 401; round XS r5).** Add: "except one
    > helper that runs on the person's own Azure VM (a *Host VM*), reached through one Azure Relay hybrid connection in the
    > person's own subscription, as the [Azure spec](azure-cloud-burst.md), A10, says." Until then the line above holds as it
    > stands, and a Host VM is not offered as a helper.
  - Sharing projects or results between people. A helper never holds the project.
  - One solve split across computers (MPI across machines), or mesh on one computer and solve on another.
  - macOS or Linux computers (Ruling 310 D1).
  - Choosing a distribution or update channel, and code signing. This spec states what P-PORT and P-EASE require of
    them (US-1, OQ-2) and leaves both choices to `/define-architecture` (Ruling 339).
  - The fix to the distro-name and per-processor setup defect (track T6, W2, Ruling 339). This spec depends on it.
  - A GPU solver arm on helpers (Ruling 333 D3; the GPU proposal is separate).
  - Any change to what a result means. A run on a helper is judged by the same gate, oracle and labels as a local run.

### Conceptual domain model (DM1/DM4)

**Bounded context: Solve Placement.** It sits beside the existing **CFD Run** context. CFD Run owns what a run *is*: its case,
its key, its record, its gate and its labels. Solve Placement owns *where* a run executes and how the computers trust
each other. CFD Run never learns the network. It sees one more execution substrate behind `ICfdRunSubstrate`, and
one more value on the record: where the run executed.

**Ubiquitous language.** These terms are used in the spec, the code, the copy and the glossary.

| Term | Meaning |
|---|---|
| **Design computer** | The computer where the designer works and where the project lives. It decides where runs go and keeps every run record. (Proposal: *controller*.) |
| **Helper** | Another computer of the same designer, paired with the design computer, that executes runs for it. One computer may be a helper and a design computer at once. (Proposal: *worker*.) |
| **Device identity** | The key that identifies one installed app on one computer. Shown as a short fingerprint. Never a person's name or the Windows computer name. |
| **Pairing** | A trust between one design computer and one helper, made once by a code shown on the helper. It lasts until either side forgets it. |
| **Pair code** | The short-lived code the helper shows. It binds the helper's identity and a one-time secret. |
| **Trust list** | The pairings one computer holds, each with the peer's identity and role. |
| **Capability** | What a helper offers right now: processor family, cores, free disk, solver build, app version, state (idle, busy, paused). |
| **Compatibility** | Whether a helper can take a given run. Always **derived** from capability and the run, never stored. |
| **Run target** | Where the designer asked a run to go: *this computer*, a named helper, or *any free computer*. |
| **Job** | One run's execution on a helper, sent by one design computer. A run has at most one active job. |
| **Result bundle** | The files a helper returns for a job (forces, solver info, y+, wall shear, wing surface, flow sample, logs, manifest), each with its size and hash. |
| **Heavy files** | Mesh and field directories. They stay on the helper unless the designer asks for them. |
| **Execution record** | Where and with what a run executed: processor family, OS, app version, solver build, distro, ranks, cores, local or helper, helper fingerprint, and whether its processor combination was already compared when it ran. Part of the run record (OQ-6, Ruling 339). |
| **Cross-processor check** | The comparison that shows a helper's processor family, solver build and app version give results that agree with an already trusted computer's. Until it passes, results carry a note, and the note is stored in each such run's execution record. |
| **App version** | `major.minor.patch+<source commit>`. A build from a tree with uncommitted changes is marked as such and is compatible with nothing (OQ-1, Ruling 339). |
| **Accepted solver builds** | The reviewed table in the repository of solver build ids accepted per processor for one pinned package version. Never learned at run time (OQ-4, Ruling 339). |
| **Dispatch journal** | The design computer's append-only list of jobs sent and jobs ended, used to reattach after a restart. Never a second record of a run. |

**Entities and value objects.**

- Entities: **Pairing** (identity: the peer's device identity, per side), **Job** (identity: job id, on the helper),
  **Run** (existing; identity: run id, on the design computer), **Cross-processor check** (identity: processor family +
  solver build + app version).
- Value objects: device identity, pair code, capability, compatibility verdict, run target, execution record, result
  file entry (path, size, hash, class), app version.

**Aggregates and the invariant each protects.**

| Aggregate (root) | Lives on | The one invariant |
|---|---|---|
| **Pairing** | each computer's trust list | A connection is accepted only from a device identity with an active pairing in the expected role. A pairing is created only by a code whose ≥ 128-bit fingerprint part matches the peer's key and whose one-time secret is right, within an open window, and a forgotten pairing never authorizes again. |
| **Helper workload** (the helper's job slot) | helper | At most one job is active on a helper. |
| **Job** (identity: the design computer's key plus its job id) | helper | A job belongs to exactly one design computer, and only that computer can see, cancel, fetch or release it. Its case identity equals the run key it was sent with. Each step runs at most once. |
| **Result bundle** | design computer | No reader uses a returned file until its path, size and hash match the helper's manifest. |
| **Run** (existing) | design computer | The run record is written once, at a terminal state, on the design computer only, with its execution record sealed in it. |
| **Cross-processor check** | design computer | A helper's result is shown without the "not yet compared" note only when a check for the same processor family, solver build and app version agreed by the rule in US-8. |

Grain, keys, storage and history rules belong to `/define-architecture` and `/design-slice`. Where the execution record
is stored is OQ-7.

### User stories and acceptance criteria

Every threshold marked *provisional* is set by the slice-0 measurement before it binds. Copy in *italics* is intent; copy
ids come at design.

**US-1 — As the helper's owner, I want to make my computer able to solve with the app's own guided setup, whatever its
processor, so that I never build, pick or match anything by hand.** (P-PORT)
- **Given** a Windows 11 x64 computer and a Windows 11 ARM64 computer, each with the same CFD-Workbench release installed
  **When** the guided Solver setup runs to its end on each **Then** each reaches a qualified solver (`Qualify()` returns
  no refusal) with no step **shown to the person** that names or asks for a processor family. (Setup itself picks images
  and packages by processor, OQ-3.)
- **Given** the release was installed on either processor **When** the person compares About on both **Then** both show the
  same version string, and the person made no processor choice while installing.
- **Given** the release packages for both processors **When** CI builds them **Then** each passes `signtool verify /pa /v`
  against a trusted root (code signing; the scheme is `/define-architecture`'s, Ruling 339 on OQ-2).
- **Given** a signed package **When** it is installed by hand on a clean x64 and a clean ARM64 computer **Then** a proof folder
  records, per processor, whether Windows showed an unknown-publisher or SmartScreen warning. A warning is a P-EASE
  defect raised to the Owner; SmartScreen reputation is outside the package, so this is evidence, not a pass/fail gate.
- **Given** a computer whose existing distro is `cfdw-openfoam2512-arm64` **When** this release starts **Then** that solver
  still qualifies and no reinstall is asked for (OQ-3).
- **Given** a computer with both `cfdw-openfoam2512` and `cfdw-openfoam2512-arm64` **When** a run qualifies a distro **Then** the
  neutral name is tried first and the first that qualifies is used; the names are defined in one place in the code
  (OQ-3, Ruling 339; the fix is track T6's, being fixed in W2).
- **Given** a helper whose solver banner build is not in the reviewed table of accepted builds for its processor **When** its
  capability is read **Then** it is incompatible by `P2P-SOLVER-PIN`; no build id is accepted that the table does not list
  (OQ-4, Ruling 339).
- **Given** a computer where setup cannot finish (no WSL, too few cores for a wing case) **When** the person turns on helping
  **Then** the switch states the blocking reason in plain words and the computer does not offer itself as a helper.

**US-2 — As the designer, I want to pair a helper once with a short code, so that only my computers can use each other.**
- **Given** helping is on and the person chose **Pair** on the helper **When** the design computer receives the correct code
  within 2 minutes **Then** both computers show the other as paired, and each stores the other's full identity.
- **Given** a wrong code **When** it is typed **Then** pairing is refused, no pairing is stored on either side, and after the
  3rd wrong try the pairing window closes.
- **Given** a computer on the network that advertises itself with the helper's name but has another key **When** the
  designer types the real helper's code **Then** pairing fails and nothing is stored.
- **Given** a pairing window that has closed (2 minutes passed, or one success) **When** a code is sent **Then** it is
  refused as closed.
- Steps on the design computer: open Computers, choose Pair, type the code. Steps on the helper: choose Pair. No address,
  port, file or certificate is shown or asked for.
- **The binding (set by Security under OQ-8, Ruling 339).** The helper's fingerprint is public and long-lived, so a forger
  has unlimited time, not the window's 2 minutes. The pair code commits to **≥ 128 bits** of SHA-256 over the helper's
  public key (SPKI), 26 base32 characters, plus a fresh 6-digit secret. The design computer checks every committed bit
  during the TLS handshake and aborts before it sends the secret. The helper pins the design computer's key from the same
  TLS session that carried the correct secret. UX does not shorten the code. Test: a key that matches the first 20
  committed bits and differs after them is refused.
- **Before trust.** Outside an open pairing window, a computer that is not paired is closed during the TLS handshake.
  Inside a window it may send one pairing message of ≤ 4 KB within 10 s; anything else closes the connection. Failed tries
  are counted per window across all connections. The window closes on the 3rd failure, the first success, at 2 minutes,
  when helping turns off, or when the app exits. The secret comes from a cryptographic random generator, new per window;
  a second correct try after a success is refused. Handshakes from unpaired computers are capped per address and in
  total. TLS 1.3 only, with 0-RTT and session resumption off.
- **Who paired.** On success both screens name the computer that paired and its Computer ID, so a pairing the person did
  not make is visible at once.
- **The helper's name.** After pairing, the design computer shows the helper as *Helper <Computer ID>* and offers to name it
  (for example *Workshop laptop*). The name is stored only on the design computer, and it is the word used in
  `--on <helper>`. Matching ignores case and accepts a unique prefix; Tab completes paired names.

**US-3 — As the designer, I want to choose where a run goes with the same words in Studio, the Run area and the console,
so that a run on a helper starts the way a local one does.**
- *(The bullets from here to US-3.P3 were amended by round XS r5, by Ruling 402, parts D7 and D8.)*
- **Given** a paired, compatible, idle helper **When** the designer confirms a run with that helper as the run target
  **Then** the helper accepts the job and the run view says *Running on <helper> (<processor>)*. The designer confirms by the
  act in Studio's review; by **Run on** and the start button in the Run area; or in the console by
  `cfd-workbench studio cmd <foil> --exec "/solve confirm --on <helper>"` (with `cfd-run run --on <helper>` as an alias).
- **In the window a flag never starts a run.** **Given** any `/solve confirm` with a flag, `--on <helper>` included, typed in
  Studio's window **When** it is entered **Then** it sets the answer where it differs, shows the review and waits for the act,
  and no job is sent. `/solve confirm` with no flag, on a current review whose row does not bill, is the act.
- **In the Studio console,** which has no review, the same string is the typed act for this computer and for a helper.
  **Given** a target that bills (a Burst setup or a Host VM of the
  [Azure spec](azure-cloud-burst.md), or a row whose kind or state is unknown) **When** the string runs there **Then** it is
  refused with `P2P-TARGET-BILLS`, nothing is sent, and the text says to open the app to see the cost.
- **The name binds the computer.** **Given** `--on <name>` **When** the name is resolved **Then** it is bound to the device
  identity of one paired helper, and the review shows the name and the Computer ID. **Given** an identity that differs at the
  act, for example because the name was given to another helper after the review **Then** nothing starts and the review is
  shown again.
- **Parity (Ruling 338 item 7), three assertions over one list of strings.** The list holds at least: `/solve confirm`; one
  `/solve confirm` for each flag that the parser takes, `--on this`, `--on any` and `--on <helper>` among them; and one string
  for each cause of refusal: a name that no helper has, a helper that is not compatible, a row that bills, no complete setup.
  The flags come from the parser. *A shorter or an empty list is red.*
  - **US-3.P1** Where both places refuse a string for the same cause, both give the same code. *Red when the codes differ.*
  - **US-3.P2** A string that the console takes is never refused in the window. *Red when the window refuses one.*
  - **US-3.P3** Where the console starts a run on a string **with a flag**, the window shows the review of that run and has
    sent no job. `/solve confirm` with no flag, on a current review whose row does not bill, starts in both places. *Red when
    the window starts on a flag or shows no review, or when the bare string starts in one place only.*
- **Given** the run target is a helper that is not compatible (OQ-1 version rule, solver build, cores, disk) **When** the
  designer confirms **Then** the run is refused before anything is sent, with the reason and the one action that fixes it.
- **Given** a run on a helper starts **When** retention trimmed files on the helper or the design computer **Then** the run's
  stream states the size freed and where (Ruling 333 D6).

**US-4 — As the designer, I want to watch a run on a helper as if it were local, so that I can judge it while it solves.**
- **Given** a run solving on a helper **When** the helper's solver writes a new force line **Then** the design computer's run
  view and Studio's live curves show it within 4 s of the write (2 s helper interval + 2 s local poll, provisional),
  measured as stated under *Proof levels and clocks*.
- **Given** the in-situ monitor and the flow pane **When** they read the run's folder on the design computer **Then** they show
  the same iterations, Cl, Cd and residuals the helper wrote, with no change to those readers.
- **Given** no update arrives for 90 s **When** the design computer checks the connection **Then** the run view says the
  connection was lost and that the run continues on the helper, with the time since the last update.

**US-5 — As the designer, I want my design computer to sleep, lose the network or restart without stopping a run on a
helper, so that I can close the lid.**
- **Given** a run solving on a helper **When** the design computer sleeps for 30 minutes and wakes **Then** the run has kept
  solving, the run view reconnects, catches up, and says how far the run went while it slept.
- **Given** the design computer's app quits or crashes during a run on a helper **When** it starts again **Then** it reattaches
  to the run from its dispatch journal, and the run finishes and is recorded once.
- **Given** no design computer reconnects to a job for 24 hours (OQ-12) **When** the hold ends **Then** the helper cancels the
  job, keeps its result bundle files, and the next reconnect learns the job expired.
- **Given** a run on a helper **When** the design computer sleeps **Then** the helper holds off sleep while the job runs, and
  the design computer is not held awake by it (OQ-14, Ruling 339).
- **Given** a helper on battery power **When** a job is sent **Then** it refuses it with a plain reason (*on battery*), and a
  helper that is solving and loses mains power says so to the design computer (OQ-14, Ruling 339: mains power only by
  default). `assume:` the helper continues the running solve on battery rather than stopping it; confirm at
  `/design-slice`; if false, the run is interrupted and US-12 applies.

**US-6 — As the designer, I want to cancel a run on a helper, so that the helper is free and clean.**
- **Given** a run on a helper **When** the designer cancels it **Then** within 30 s the helper reports the cancel, its
  orphan scan finds no surviving solver process for that run, and the run is recorded *Cancelled* on the design computer.
- **Given** the helper is unreachable **When** the designer cancels **Then** the run view says the cancel will be sent when the
  helper is reachable again, and it is sent at the next connection.

**US-7 — As the designer, I want the results of a run on a helper to come back and be recorded like a local run, so that
every later view, compare and sweep works unchanged.**
- **Given** a run converged on a helper **When** its result bundle has come back **Then** the run record on the design
  computer holds the same fields a local run holds, plus its execution record, and the flow pane builds the same bundle
  from it as from a local run.
- **Given** a returned file whose hash does not match the manifest **When** it is checked **Then** it is fetched once more; if it
  still does not match, the run fails closed with `P2P-BUNDLE-HASH` and nothing is harvested from it.
- **Given** a converged run on a helper **When** results come back **Then** mesh and field directories stay on the helper, and
  the bytes fetched are at most the result-bundle cap (1 GB provisional; set by slice 0).
- **Given** a local run **When** it is recorded **Then** it carries an execution record too, saying it ran on this computer.
- **Given** two records of the same case **When** their run keys are compared **Then** they are equal whatever computer or
  processor ran them.

**US-8 — As the designer, I want results from a computer with a different processor to be trustworthy and honestly
labelled, so that I never mix numbers I should not.**
- **Given** a helper whose processor family, solver build and app version have no passed cross-processor check **When** one
  of its runs is recorded **Then** its execution record stores *not yet compared*, and every view of it, including a later
  compare or sweep, shows *Not yet compared with results from <processor> computers* (OQ-6, Ruling 339).
- **Given** the agreement rule **When** it is set **Then** it is set by the CFD Numerical Verification lens from slice 0's
  measurements of the 2D section case **and** one 3D wing point on both processors, before any result is labelled
  compared. The proposal's rule (both Completed with criterion met, both pass the mesh gate, equal cell, point and face
  counts, |ΔCl| ≤ the Cl band cap, |ΔCd| ≤ the Cd band cap, |Δ y+ p95| ≤ 5 %) is the starting candidate only; it may be
  too tight, because a Converged run can still drift past its band (FR-077's runs estimate 1.7e-4 to 7.4e-4 in Cl still
  to come) (OQ-5, Ruling 339).
- **Given** a new processor + solver build + app version combination is paired **When** the automatic check runs **Then** it
  runs the 2D section case on both computers and applies the rule above; it passes or fails with no person step.
- **Given** the automatic check is due **When** either computer is solving or the designer has a run setup open **Then** it
  waits; while it runs, Computers shows *Checking results against this computer* on that helper's row, and it can be
  stopped there.
- **Given** the check fails **When** the designer looks at the helper **Then** it says its results differ from this computer's
  and are not used for *any free computer* (OQ-6).
- **Given** two runs of the same case on different processors that disagree **When** both are shown **Then** both are kept and
  shown with a discrepancy note, and no view averages or merges them.

**US-9 — As the designer, I want a helper on another version to tell me exactly what to do, so that I never guess.**
- **Given** a helper whose app version differs from the design computer's (OQ-1) **When** the designer opens Computers **Then**
  the helper is listed with *Version <x>; this computer has <y>. Update <the older one> to use it.*, and it cannot be
  chosen as a run target.
- **Given** two computers on the same version but different processors **When** compatibility is checked **Then** processor
  family never makes them incompatible.
- **Given** either computer runs a build made from a tree with uncommitted changes **When** compatibility is checked **Then** it
  is incompatible with every other computer, including one with the same marked version, and Computers says the build is
  a local build (OQ-1, Ruling 339).

**US-10 — As the designer, I want a plan or sweep with several points to spread over my free computers, so that it ends
sooner.**
- Delivered as its own last slice, after the Wave 2 sweep queue (OQ-16, Ruling 339).
- **Given** a plan of N points, *any free computer* as the run target, and K compatible idle computers (this one included)
  whose processor combination passed the cross-processor check **When** the plan starts **Then** up to K points solve at once,
  one per computer, each point has its own run record, and each record states where it ran.
- **Given** a helper that has not passed the cross-processor check **When** a spread plan dispatches **Then** it takes no point.
- **Given** a helper becomes unreachable before it accepted a point **When** dispatch tries it **Then** the point goes to the
  next free compatible computer.
- **Given** a plan spread over computers **When** the designer stops the plan **Then** every running point is cancelled as in US-6.

**US-11 — As either owner, I want to stop helping or forget a computer at any time, so that trust stays mine.**
- **Given** helping is on **When** the helper's owner turns it off **Then** the helper stops listening and stops advertising
  within 5 s; a running job keeps running only if the person chose *Finish the current run first* (otherwise it is cancelled).
- **Given** helping is turned on the first time **When** the rule is missing **Then** one elevated step, with fixed arguments,
  creates one inbound rule: TCP, one port, Private profile, local subnet, and the installed program. This is the only
  elevated action offload ever takes (OQ-11, Ruling 339; the standard Windows allow prompt cannot make a rule this narrow).
- **Given** helping was turned on once **When** it is turned off and on again **Then** the rule stays, the listener closes and
  reopens, and there is no second prompt (OQ-11, Ruling 339).
- **Given** helping turns on **When** the app reads the firewall rules for its program **Then** it refuses to listen, and says
  why, if a broader allow rule (another profile, any address, any port) exists for it.
- **Given** the person chooses *Remove helper permission* (or an uninstaller exists and runs) **When** it completes **Then** the
  rule is removed in one elevated step.
- **Given** start at sign-in **When** the person signs in **Then** the helper starts only if the switch is on (OQ-14, Ruling 339).
- **Given** a pairing **When** either side forgets it **Then** every open session with that peer closes within 5 s, every later
  message is checked against the current trust list, and the next connection is refused as an unknown computer.
- **Given** a helper forgets a design computer **When** the forget completes **Then** that design computer's jobs on the helper
  are cancelled and their folders and logs are deleted.
- **Given** one side forgets and the other side is reachable **When** the forget runs **Then** it first sends an authenticated
  unpair, and the other side removes its pairing too. **Given** the other side is not reachable **Then** the screen says the
  other computer still trusts this one until it is forgotten there.
- **Given** a lost laptop or a suspected stolen key **When** the person chooses *Reset this computer's identity* **Then** a new key
  is made and every pairing on this computer is removed; the other computers are told to forget it on their side.
- **Given** **Pause** on a helper **When** a new job is sent **Then** it is refused as paused, and the running job finishes.

**US-12 — As the designer, I want a helper that restarted mid-solve to offer the best next step, so that hours are not lost.**
- **Given** a helper restarted during a solve **When** it starts again **Then** it marks the job interrupted, finds no orphan
  process, and reports whether a valid checkpoint exists.
- **Given** a valid checkpoint **When** the designer opens the run **Then** they can choose **Resume on <helper>** (from the
  checkpoint) or **Run again here**.

**US-13 — As the helper's owner, I want my computer to refuse anything that is not a typed solve from a paired computer
on my local network, so that helping cannot harm it.**
- **Given** a connection from a computer that is not paired, outside an open pairing window **When** it opens **Then** it is
  closed during the TLS handshake, before any request is read (`P2P-AUTH-UNKNOWN-PEER`). Inside a window only the
  pairing rules of US-2 apply.
- **Given** the helper's network adapters **When** it decides where to listen **Then** it listens only on physical adapters
  whose Windows profile is Private, and accepts a connection only if it arrives on such an adapter from that adapter's own
  subnet; VPN, Hyper-V and WSL virtual adapters never qualify. Anything else is refused (`P2P-NOT-LAN`).
- **Given** an adapter's profile changes **When** the change is seen **Then** the listener on it and every session through it
  close within 5 s.
- **Given** the design computer connects to a helper, by discovery or by a typed address **When** the address is not on the
  subnet of one of its own Private physical adapters **Then** it does not connect.
  > **Proposed amendment of the listening, profile and connecting bullets above, NOT IN EFFECT until the Security lens
  > clears it (Ruling 401; round XS r5).** Add one exception for a helper that was paired as a Host VM:
  > (1) it listens on no network adapter and no port; it dials out to one hybrid connection and takes its sessions from
  > there; (2) the design computer reaches it only through the hybrid connection that is stored with that pairing, never by an
  > address; (3) the TLS handshake, the pinned keys and `P2P-AUTH-UNKNOWN-PEER` are the same inside that stream, and a right
  > in Azure is not a pairing; (4) the pair code is read on the screen of the VM and typed here. For every other computer
  > `P2P-NOT-LAN` holds as it stands. If the lens does not clear this, the bullets above stay as they are.
- **Given** no physical adapter is on the Private profile **When** helping is on **Then** the helper neither listens nor advertises,
  the switch says why, and it offers one action that opens the Windows network profile setting. The app never changes the
  profile itself (OQ-10, Ruling 339). `assume:` a home network can be on the Public profile; confirm on the helper laptops;
  if they are all Private, the action is rarely seen but still required.
- **Given** a job whose typed case rebuilds to a different run key, or whose re-emitted case fails the case lint **When** the
  helper checks it **Then** it is refused (`P2P-CASE-KEY-MISMATCH`, `P2P-LINT-REFUSED`) and nothing is staged.
- **Given** the closed list of message types **When** a test compares it with an allowlist **Then** they are equal, and no type
  runs a command, reads a file by path or writes a file by path; an unknown type is refused.
- **Given** a sent file outside the allowed geometry names, over its size cap, or with a ratio above 200:1 **When** it arrives
  **Then** it is refused and nothing is written.
- **Given** a typed case **When** the helper reads it **Then** it refuses type-driven polymorphic deserialization, caps nesting
  depth and message size, and clamps every sender-set limit (solve timeout, hold time, cell count) to its own limits.
- **Given** two design computers paired with one helper **When** either asks about, cancels, fetches or releases a job of the
  other, or submits a job id or a geometry hash the other used **Then** it gets exactly the answer for something that does
  not exist (`P2P-JOB-UNKNOWN`, upload required): a job is identified by the design computer's key plus its job id, and
  stored geometry is kept apart per design computer.
- **Given** a helper's key **When** it tries to act as a design computer towards a computer it helps **Then** it is refused
  unless that computer paired it in that role.
- **Given** returned files **When** they arrive **Then** they are written to a staging folder and moved into the run's folder only
  after every path, count, size and hash rule holds: paths under `postProcessing/`, `log.*` or the manifest only; relative,
  `[A-Za-z0-9._/-]`, no `..`, no device names, depth ≤ 6, length ≤ 200; ≤ 2 000 files; ≤ 256 MB per file; the
  result-bundle cap in total; no links or reparse points. Heavy files fetched on demand are hashed on the helper before
  they are sent and checked the same way.
- **Given** the device's private key **When** it is created **Then** it is made on this computer, cannot be exported (Windows
  key storage; the TPM when present), and never appears in a file, log, telemetry record or crash dump. Pair codes never
  appear in logs, telemetry, crash dumps or Studio's command history.
- **Given** discovery is on **When** a helper advertises **Then** it advertises only a random ID that changes per network and the
  protocol version: no lasting device ID, no app version, no busy state and no name. Capability is sent only after mutual
  TLS. (This narrows proposal §1.1; the Privacy lens reviews it at design.)
- **Given** pairing, forgetting and refusals **When** they happen on a helper **Then** each is appended to the helper's own
  log, which is never edited in place.

**US-14 — As the helper's owner, I want my disk to stay bounded, so that helping does not fill my computer.**
- **Given** jobs on a helper **When** a retention pass ends **Then** the helper's local and helper runs together are under the same cap
  as local runs (20 GB, Ruling 333 D6, provisional), records, logs and result bundles are never removed, and an
  unreleased job's folder is kept whole.
- **Given** the design computer has released a job's results **When** the release arrives **Then** the helper removes that job's
  heavy files by Ruling 333 D6's rule and its stream states the size freed. There is no separate 7-day timer (OQ-12,
  Ruling 339). `assume:` a job that expired (US-5, 24 h) counts as released for this rule; confirm at `/design-slice`;
  if not, an expired job's heavy files are kept until the 20 GB trim.
- **Given** a job is sent **When** the helper's free disk on its runs root is below the floor for that case (10 GB for a wing,
  provisional) **Then** the helper refuses it with `P2P-DISK-SHORT` before anything is staged (OQ-12, Ruling 339).

### Non-functional requirements (ISO/IEC 25010)

| Attribute | Requirement (measurable) |
|---|---|
| Performance efficiency | Case sent to an idle helper ≤ 30 s on a 100 Mbit/s link for a ≤ 10 MB case (provisional). Live view lag ≤ 4 s (US-4). Result bundle back ≤ 5 min on the same link (provisional; slice 0 measures the size, `assume:` tens of MB). Design computer CPU while a helper solves: ≤ 5 % of one core averaged over a minute (provisional). |
| Reliability | A run on a helper survives design-computer sleep, quit, crash and network loss for up to 24 h (US-5). A run is recorded exactly once. No orphan solver process after cancel (US-6). |
| Security | Mutual authentication with pinned keys on every connection; pairing by one-time code; typed cases only; LAN and Private network only; no elevation at run time; no data leaves the local network (US-2, US-13; STRIDE in the proposal §2.8, reviewed at the gate). |
| Usability | First pairing: Pair on the helper; open Computers, Pair, type or paste the code on the design computer (US-2, UX-1). Choosing a run target: one more choice than a local run. Every refusal names its cause and a next action, or says the app cannot fix it (UX-2). No screen shows an IP address, port, certificate or processor choice on the normal path. |
| Compatibility | Every pairing of x64 and ARM64 design computer and helper works. Compatibility depends on version, solver build, cores and disk, never on processor family (US-9). |
| Maintainability | The pipeline, gate, oracle, harvester and flow extractor are unchanged readers; the helper sits behind `ICfdRunSubstrate`. Offload adds no second copy of the pipeline. |
| Portability | One release, both processors, one version string (US-1). The guided solver setup succeeds on both processors with no processor-specific step for the person (US-1). |
| Functional suitability | A helper's run is judged by the same mesh gate, banner check, completion oracle and labels as a local run (US-7). |

### Boundary set

- Zero helpers; one helper; four helpers; a helper that is also a design computer for another computer.
- Pair code: wrong once, wrong three times, right after the window closed, right from a second design computer at once.
- Two design computers sending to one helper at once (the second is refused as busy).
- A helper with 12 cores (wing refused, 2D allowed); with < 10 GB free; on a Public network; on another subnet; on Windows 10.
- Versions: equal; patch differs; commit differs; same version, other processor.
- Network: multicast blocked (discovery empty, pairing by address still works); client isolation (nothing works,
  said plainly); address change after DHCP (the pairing survives).
- Timing: design computer asleep for minutes, hours, more than 24 h; helper restarted before mesh, during solve, after
  solve and before fetch; app update on a helper during a job.
- Result bundle: empty, at cap, over cap, a hash mismatch, a path with `..`, a device name, a reparse point.
- A typed case with an unsafe token, or a run key that does not match its case.
- Design computer crash points: after the journal entry and before the send; after the fetch and before the record is
  written; after the record is written and before the journal's end entry. Each must end with the run recorded once.
- The design computer's app updates while a job runs: the design computer still reattaches, fetches and records that job
  (reattach to an existing job is allowed across versions; only new jobs need equal versions).
- The helper's disk fills during a solve; the network drops during a fetch (the fetch resumes from its offset); a replayed
  pair secret; the elevation for the firewall rule is denied; in a spread plan, a helper becomes unreachable after it
  accepted a point (the point waits for it as in US-5, never runs twice); the two computers' clocks disagree by hours.

### Proof levels and clocks

Every criterion above is proven at one of three levels. A slice closes only when its criteria are proven at their level.

| Level | What it is | Where it runs |
|---|---|---|
| **U** | Unit: one component, fakes around it. | CI, both processors. |
| **L** | Two nodes in one process over loopback, a fake clock and a fake substrate. | CI, both processors. |
| **R** | Two real laptops, one x64 and one ARM64, on one Private LAN; a proof folder (note plus script) per run. | Developer machines. |

- The fake helper transport used at level L is checked by a contract test that replays the same message sequence against
  a real helper (level R), so a fake cannot drift from the real one.
- The R set is at least: US-1 (setup on both processors, version equality, the existing `-arm64` distro), US-5 (sleep and
  the helper's sleep hold), US-11 (the firewall rule and its single elevation), US-13 (per-adapter profile checks), the
  Performance row of the NFR table, and all four pairings of x64 and ARM64 as design computer and helper.
- **Clocks.** Every hold, window and timeout (2 min, 10 s, 90 s, 30 s, 5 s, 24 h) is read from an injected clock that
  level-L tests drive. Lag across computers is measured on the design computer: receipt time minus the helper's stamped
  write time, less the clock offset, which is re-measured on every heartbeat (30 s) so drift over a long solve is bounded. Each R timing is reported as p50 and p95 over at least 20
  samples. No rule compares wall clocks across computers.
- **"Never" and "every" claims** are tested against named lists: the message-type allowlist (US-13), the views that show
  runs (US-7, US-8, UX-7: run list, run details, compare, sweep, Studio verdict, flow pane), and a byte-equality oracle
  between a local and a helper run's flow bundle built from the same result files (US-7).

**Proof level per criterion** (a bullet not listed here is at level L):

| Criteria | Level |
|---|---|
| US-1 setup on both processors, version equality, existing `-arm64` distro, both distros present | R |
| US-1 signing (`signtool`) · accepted-build table · setup failure reason | U |
| US-2 binding, before-trust rules, window and tries, who paired, names | U + L |
| US-3 run on a helper, refusals, retention statement · console/window parity | L · U (parity test) |
| US-4 lag · in-situ readers unchanged · 90 s silence | R (lag) · L |
| US-5 sleep, helper sleep hold, mains power | R |
| US-5 reattach after quit or crash, 24 h hold | L |
| US-6 cancel and orphan scan | L (fake substrate) + R (one real cancel) |
| US-7 record fields, byte-equal flow bundle, hash fail, run key equality | L |
| US-8 notes stored and shown, check scheduling · agreement rule | L · R (slice 0 numbers) |
| US-9, US-10, US-12, US-14 | L |
| US-11 firewall rule, single elevation, broader-rule refusal | R |
| US-11 forget, unpair, reset identity, sign-in start | L |
| US-13 per-adapter profile checks | R |
| US-13 message allowlist, typed-case limits, job scoping, result staging, key and code never logged | U + L |
| NFR Performance row | R |
| UX-1 to UX-8 | L (flows driven end to end with fakes) + R (UX-1, UX-8) |
| UI-1 to UI-5 | native proof pack (R) |

### Provisional values and what binds them

A slice that depends on a value still unset cannot close. The timings (4 s lag, 30 s send, 5 min fetch, 5 % CPU) and
the 1 GB bundle cap are **upper bounds**: a measured p95 above a bound is a defect, or the Owner rules a new bound in
writing. A measurement never resets a bound. Slice 0 and slice 1 measurements may only confirm or tighten them.

| Value | Where used | Set by | Recorded in |
|---|---|---|---|
| Agreement rule (ΔCl, ΔCd, Δy+, mesh counts) | US-8 | CFD lens, from slice 0's 2D and 3D runs on both processors (OQ-5) | a `docs/proof/` note, then this spec |
| Result-bundle cap (1 GB candidate) and flow-sample size | US-7, US-13 | slice 0 measurement of a finished wing run | `docs/proof/` note |
| Live lag 4 s; send 30 s; fetch 5 min; design-computer CPU 5 % (upper bounds) | US-4, NFR | this spec; slice 1 R runs check them at p95 and may only tighten them | `docs/proof/` note |
| Disk floor 10 GB for a wing | US-14 | slice 0 run-folder size × 2 | `docs/proof/` note |
| 20 GB retention cap | US-14 | Ruling 333 D6 (Wave 2 revisits) | Rulings |
| 24 h hold | US-5 | Ruling 339 (OQ-12) | Rulings |

### Comparables and user evidence

| Claim | Source | Confidence |
|---|---|---|
| Syncthing identifies a device by the SHA-256 of its self-signed certificate, checks the peer's ID against its configuration after the TLS handshake, and drops unknown devices. Trust rests on the key, not a certificate authority. This is the model of US-2 and US-13. | docs.syncthing.net/dev/device-ids.html (read this session) | Verified |
| DNS-SD over mDNS is the standard LAN service discovery, with TXT size and key-length limits. | RFC 6762, RFC 6763 §6.2, §6.4 (read in the proposal's session) | Verified (via proposal) |
| SPAKE2 is Informational and was not the CFRG PAKE choice. | RFC 9382 (read in the proposal's session) | Verified (via proposal) |
| Blender's Flamenco runs a manager and workers on a LAN for render jobs, with mixed operating systems. | flamenco.blender.org refused automated fetches this session | Flagged |
| Ansys Remote Solve Manager sends solves from a workstation to other machines. | recalled, not read | Flagged |
| The user owns an ARM64 and at least one x64 laptop and wants one for design and others for solving. | the proposal's framing; the user's principle, 2026-12-15 | Inferred |
| A helper may be a household member's laptop whose owner does not use the app (the secondary persona). | no evidence gathered; raised by the UX gate | Flagged |
| One wing solve: 1 h 36 min to 1 h 55 min on 16 cores, one at a time per machine. | `docs/proposals/solve-sweeps-and-optimization.md:60-61` (cited by the proposal) | Verified (via proposal) |

### Applicable governance lenses

- [x] Quality attributes / NFRs — above.
- [x] Threat model (STRIDE) — required: a trust boundary, remote execution and an irreversible action (cancel, forget).
  The proposal's §2.8 table is the starting model; the Security & Identity Architect reviews it at the gate.
- [x] Privacy and data governance — discovery advertises no names, computer names, projects, foils or run keys; the
  execution record holds only a pseudonymous 8-hex fingerprint; the helper never holds the project.
- [x] Accessibility — the Computers surface and the run states are new UI (Part C).
- [x] Performance budget — the NFR rows above, set by slice 0.
- [x] Release / rollback / migration — the version rule (OQ-1), the release-per-processor prerequisite (OQ-2), the distro
  name migration (OQ-3), the execution-record field on old records (additive, old hashes unchanged), and app updates
  during a job (OQ-13).
- [x] Observability — the proposal §7.2 events (`p2p.submit`, `p2p.queue`, `p2p.stream`, `p2p.fetch`, `p2p.failure`,
  `p2p.discover`, `p2p.pair`) are emitted on the normal path with zero PII; a missing measure is "not recorded", never 0.

### AI-integrated allocation

N/A — no model is involved. The Assistant may stage `--on` in a command, but a staged `/solve confirm` is refused, with or without
flags (Ruling 402, part D7); words never set a run target without the designer's confirmation (the existing Studio rule that words stage, never run).

---

## Part B — UX specification

### Personas and jobs-to-be-done (deepened)

- **Dana, the designer** (primary). Expert in foils, not in networks. Uses Studio's command line and the window. Success:
  "My sweep finished on my other laptops while I kept designing, and I trust the numbers." Constraint: does not want to
  walk to the other laptop more than once per laptop.
- **Sam, the helper's owner** (secondary; often Dana). Success: "My laptop helps when idle, I can see what it is doing,
  I can stop it, and it is safe." Constraint: may not use CFD-Workbench otherwise; needs one switch, not a workspace.

### Information architecture

**Grouping.** Offload has three homes and no new workspace:

1. **Computers** (design computer side): this computer and every computer seen or paired, with state and actions. In
   Studio, `/computers` prints the list into the command stream (the console form prints the same) and opens a temporary
   Computers view in Studio's side pane, which closes back to the lens that was showing. It is also reached from the Run
   area's **Run on** choice (*Manage computers…*) and from the app's settings. One surface, three entries.
2. **Helping** (helper side): one switch and what hangs under it. Lives in the app's settings and in `/helping`. A person
   who does not use Studio reaches it from the first-run choice *Use this computer as a helper* and from the notification
   area.
3. **Notification area** (helper side, while helping is on): an icon whose menu shows the state (*Ready*, *Solving for
   <design computer>*, *Paused*, *Off: <reason>*) and offers **Pause helping**, **Stop now** (cancels the running job,
   with the consequence stated), **Open Helping**. This is the helper owner's surface after the window closes (OQ-14).
4. **Run target** is a property of a run setup, not a place: Studio's `/solve confirm --on`, the Run area's **Run on**,
   and the console set it. In Studio, *Running on <helper>* shows in the Sim lens status pill.

**Hierarchy in Computers.** This computer first; then paired helpers (usable first, then busy, then unusable with
reason); then computers offering help that are not paired. Each row: name, processor (after pairing), state, one primary
action that fixes or uses it.

**Labels (seed the glossary, S10; OQ-15, Ruling 339).** *Computers* · *This computer* · *Helper* · *Helping* · *Pair* ·
*Pair code* · *Computer ID* · *Forget* · *Let my other computers run solves here* (the switch) · *Pause helping* · *Stop
now* · *Finish the current run first* · *Run on* · *Any free computer* · *Running on <helper>* · *Checking results against
this computer* · *Not yet compared with results from <processor> computers* · *Resume on <helper>* · *Run again here*.
A computer is a *helper* only once paired; before that it is *a computer offering help*. Processor names are shown as
*x64* and *ARM64* as information only, never as a choice.

**Command words: one string, two places (Ruling 338 item 7).** The window string is the command; the console runs the
same string with `cfd-workbench studio cmd <foil> --exec "<string>"` (`src/CfdWorkbench.Cli/StudioVerb.cs:18`).
Strings: `/computers` · `/computers pair <code>` · `/computers name <helper> <name>` · `/computers forget <helper>` ·
`/helping on|off|pause` · `/solve confirm --on <helper|any|this>`. `cfd-run run --on <helper|this>` is an alias that maps to
the same target rule. `/computers` and `/helping` belong to no project: in the console they run as
`cfd-workbench studio cmd new --exec "<string>"`, the project argument being ignored, so a helper's owner needs no foil
file. One parity test lists every string and runs it in both places; for `/solve confirm` it holds the three assertions of US-3.

**Helper names.** A helper is named on the design computer after pairing (default *Helper <Computer ID>*); the name is the
`--on` word; matching ignores case and accepts a unique prefix (US-2).

### User flows

**F1. Prepare a helper and pair it (US-1, US-2, US-11, US-13).**

```mermaid
flowchart TD
  s([Helper: app installed from the release]) --> os{Windows 11?}
  os -->|no| w10([Switch says helping needs Windows 11; not offered])
  os -->|yes| setup{Solver set up?}
  setup -->|no| guided[Guided Solver setup runs, no processor choice shown]
  guided -->|finished| setup
  guided -->|cannot finish| nosetup([Switch states the reason, for example no WSL or too few cores; not offered])
  setup -->|yes| sw[Turn on: Let my other computers run solves here]
  sw --> net{A Private physical adapter?}
  net -->|Public or Domain only| pub[Switch says why; one action opens the Windows network profile setting] --> net
  net -->|yes| fw{Firewall rule present and narrow?}
  fw -->|broader rule found| broad[Switch says a broader rule exists and helping will not listen; Remove it] --> fw
  fw -->|missing| ask[One elevated step creates the narrow rule, OQ-11]
  ask -->|denied| fwno[Switch says helping needs that permission; Try again asks again] --> fw
  ask -->|allowed| ready
  fw -->|yes| ready[Helper is ready and offering help]
  ready --> pair[Helper: Pair shows the code and a 2-minute countdown]
  pair --> d1[Design computer: Computers lists computers offering help, or the person adds one by address]
  d1 -->|not listed| blocked[Computers says discovery may be blocked; Add by address] --> d2
  d1 -->|listed| d2[Design computer: Pair, type the code]
  d2 --> ok{Every committed bit matches and the secret is right?}
  ok -->|yes| named[Both name the computer that paired and its Computer ID]
  named --> name[Design computer offers to name the helper; default Helper Computer ID] --> done([Paired; the name is the --on word])
  ok -->|wrong secret, tries left| d2
  ok -->|key does not match the code| fake([Refused before the secret is sent; says the computer is not the one showing the code])
  ok -->|3 wrong or expired| again[Both say pairing ended; start Pair on the helper again] --> pair
  d2 -->|cannot connect| iso([Computers says these computers cannot reach each other on this network; the app cannot change that])
```

**F2. Run on a helper (US-3, US-4, US-5, US-7, US-8, US-9, US-14).**

```mermaid
flowchart TD
  s([Designer confirms a run with a run target]) --> t{Target}
  t -->|this| local([Local run as today])
  t -->|helper or any| c{A compatible computer is free?}
  c -->|version differs or local build| v[Refused: names both versions and which computer to update] --> s
  c -->|helper on battery or disk short| bd[Refused: says which, on which helper] --> s
  c -->|named helper busy or paused| b[Refused: helper is busy or paused; offers Any free computer] --> s
  c -->|any, this computer is the only free one| here[Runs here, said in one line] --> local
  c -->|any, none free| q[Waits in the queue; says which computers are busy] --> c
  c -->|yes| send[Sending the case to helper]
  send -->|refused by helper| r[Shows the helper's reason and its one action] --> s
  send --> run[Running on helper: live curves as local]
  run -->|connection lost| lost[Says connection lost, run continues there; reconnecting] --> run
  run -->|cancel| cancel[F4]
  run -->|helper restarted, or owner pressed Stop now| f3[F3]
  run -->|owner paused helping| p[Says the helper finishes this run and takes no new ones] --> run
  run -->|owner turned helping off or forgot this computer| off[Says the helper stopped this run; Run again here or elsewhere] --> s
  run -->|helper lost mains power| pw[Says the helper is on battery] --> run
  run -->|mesh gate refuses, or solve diverges or does not converge| gate([Recorded as a local run would be, with the same gate and labels, plus where it ran])
  run --> back[Bringing results back]
  back -->|network drops| resume[Fetch resumes from its offset] --> back
  back -->|hash mismatch twice| fail([Run failed closed; nothing harvested; says why])
  back --> rec[Recorded on this computer with where it ran]
  rec --> cmp{Processor combination compared?}
  cmp -->|passed| done([Result shown as any run])
  cmp -->|not yet| note([Result shown with the Not yet compared note, stored in its record])
  cmp -->|failed| diff([Result shown with Differs from this computer's results; not used for Any])
```

**F3. Interrupted and recovery (US-5, US-12, US-13).**

```mermaid
flowchart TD
  s([Run on a helper]) --> e{What happened}
  e -->|design computer slept or quit| w[On wake or start: reattach from the dispatch journal, also across an app update]
  w --> catch[Run view catches up and says how far it went] --> cont([Continues as F2])
  e -->|design computer away more than 24 h| exp[Helper cancelled the job; result files kept] --> said([On return: says the run expired; Run again])
  e -->|helper restarted after the solve finished| fin[Results are still on the helper] --> fetch([Bringing results back, as F2])
  e -->|helper restarted or stopped during the solve| hr{Valid checkpoint?}
  hr -->|yes| choose{Designer chooses}
  choose -->|Resume on helper| cont
  choose -->|Run again here| loc([New local run])
  hr -->|no| again[Says no checkpoint] --> loc
  again -->|or| other([New run on another computer, as F2])
  e -->|helper app update pending| up[Update waits for the run, OQ-13] --> cont
```

**F4. Cancel, stop helping, forget (US-6, US-11).**

```mermaid
flowchart TD
  s([Designer cancels a run on a helper]) --> reach{Helper reachable?}
  reach -->|yes| c[Cancel sent; orphan scan clean] --> rec([Recorded Cancelled])
  reach -->|no| pend[Says the cancel is sent when the helper is back; offers Stop waiting]
  pend -->|helper comes back| c
  pend -->|Stop waiting| sw([Recorded Cancelled here; the helper cancels when it is next reached; Run again here])
  h([Helper owner turns helping off]) --> job{A job running?}
  job -->|no| off([Stops listening and advertising])
  job -->|yes| ch{Finish the current run first?}
  ch -->|yes| fin[Finishes, then off] --> off
  ch -->|no| can[Cancels the job; design computer is told] --> off
  f([Either side: Forget, confirmed with its consequence]) --> sess[Open sessions close; jobs of that design computer cancelled and deleted]
  sess --> tell{Other side reachable?}
  tell -->|yes| un([Other side removes its pairing too])
  tell -->|no| warn([Says the other computer still trusts this one until forgotten there])
```

**F5. A plan spread over computers (US-10).**

```mermaid
flowchart TD
  s([Plan or sweep of N points, target Any free computer]) --> has{Any compared helper paired?}
  has -->|no| solo([Points run here one after another; one line says no helper is compared yet])
  has -->|yes| d[Dispatch one point to each free compatible computer whose processor combination is compared]
  d --> each[Each point runs as F2 with its own record]
  each -->|a computer frees| d
  each -->|computer unreachable before accept| next[Point goes to the next free computer] --> d
  each -->|computer unreachable after accept| wait[Point waits for it as F3; never runs twice] --> each
  each -->|designer stops the plan| stop[Every running point cancelled as F4] --> end1([Plan stopped; finished points kept])
  each -->|all points ended| end2([Plan view shows each point and where it ran])
```

**F6. The helper's owner (US-11, OQ-14).**

```mermaid
flowchart TD
  s([First run of the app on a computer]) --> q{Use this computer as a helper?}
  q -->|later| app([Normal app; Helping stays in settings])
  q -->|yes| f1[F1 from the start]
  f1 --> tray[Notification-area icon shows Ready]
  tray -->|a job arrives| solving[Icon shows Solving for the design computer]
  solving -->|owner needs the laptop now| stop[Stop now: says the run on it will stop; confirm] --> tray
  solving -->|Pause helping| paused[Finishes this run, then takes none] --> tray
  tray -->|Open Helping| panel[Helping: switch, paired computers, Forget, Pair, Pause]
  tray -->|sign out or switch off| gone([Not helping; starts at sign-in only while the switch is on])
```

### Wireframe-level structure (Skeleton)

**Computers (design computer).**
```
[Computers]                                           [Add by address]
 This computer        ARM64  16 cores  Idle
 Workshop laptop      x64    16 cores  Solving "wing 18 kn" · iteration 840/2000   [View] [Cancel]
 Office laptop        x64    12 cores  Can run section cases only: 12 cores, wing needs 16   [Details]
 Garage PC            x64    --        Version 0.9.2; this computer has 0.9.3. Update Garage PC.   [How to update]
 Computer offering help · 31AC         Not paired                                  [Pair]
 (empty)   No other computers yet. On another computer, choose "Use this computer as a helper", then Pair.
 (loading) Looking for computers...
 (blocked) No computers found automatically. Your network may block discovery. [Add by address]
```
Selecting a row opens its detail: processor, solver build, app version, last seen, Computer ID, cross-processor check
state (*Checking…*, *Compared*, *Not yet compared*, *Differs*), rename, and Forget. Forget and Cancel confirm with the
consequence. A plan view lists each point with where it ran.

**Helping (helper).**
```
[x] Let my other computers run solves here        (reason line when off or blocked, with its one action)
    Paired computers:  Design laptop  [Forget]
    [Pair]  -> code shown in groups, 128-bit fingerprint part + 6-digit secret, 1:54 left
    [Pause helping]  [Stop now]
    Now: solving a run for Design laptop · iteration 840/2000 · started 14:02
    [ ] Take runs on battery power (off by default)
```

**Run setup (Studio and Run area).** One added line: **Run on:** This computer · <helpers that are compatible> · Any free
computer · *Manage computers…*. Unusable helpers are listed with their reason, not hidden.

**Run view.** The existing status line gains *where*: *Running on Workshop laptop (x64)*, plus the connection state when it
is not live. In Studio this is the Sim lens status pill.

### UX acceptance criteria

- UX-1: Preparing a helper takes, on the helper: install, guided setup (its own steps), turn on the switch, one
  elevation, Pair; on the design computer: open Computers, Pair, type the code, name it (optional). No address, port or
  file on the normal path (F1). The code is typed once per helper; it is long by security's rule (US-2), so the field
  accepts paste and shows it in groups.
- UX-2: Every refusal in F1-F6 names its cause and offers at least one next action, or says plainly that the app cannot
  fix it and why; no flow ends in an unexplained state.
- UX-3: Every flow has a specified recovery path from each of its error states (F1-F6 diagrams).
- UX-4: Computers is reachable from Studio, the Run area and settings; every command string is taken in Studio's
  window and through `studio cmd` in the console, checked by one parity test (Ruling 338 item 7). `/solve confirm` with a flag
  opens the review in the window and starts nothing there (US-3).
- UX-5: A computer that cannot be used is shown with its reason and an action, never hidden.
- UX-6: The person never sees a processor choice; processor family appears only as information.
- UX-7: A run on a helper appears in every view on the named list (run list, run details, compare, sweep, Studio verdict,
  flow pane) exactly as a local run does, plus where it ran.
- UX-8: The helper's owner can see what the helper is doing, pause it and stop it from the notification area without
  opening Studio (F6).

---

## Part C — UI specification

### UI Archetype Signature

- **Archetype:** F2 · Settings / Preferences Surface, composed with H3 · Cross-Platform XAML Workbench as the native overlay.
- **Signature:** `SettingsSurface { Type:OLTP; Arch:SPA; Layout:MasterDetail; Density:Compact; Nav:EmbeddedPane+CommandBar; Viewport:DesktopBound; Input:KeyboardFirst+PrecisionPointer; Color:DarkAdaptive; Type:Utilitarian; Depth:Flat; Sync:LocalFirst+PeerConfirmed; Persistence:LocalDevice; Feedback:Confirmed+StrictValidation; Motion:Micro; Pacing:UserDriven; Transition:HardCut; A11y:WCAG_2.2_AA+ReducedMotion; x-platform:"windows"; x-framework:"avalonia"; }`
- **Deviations (G9):** `Nav` is an embedded pane and command words, not a sidebar, because Studio is the primary shell
  (ADR-0015). `Sync:LocalFirst+PeerConfirmed`: there is no server; a mutation confirms against the peer. `Persistence:
  LocalDevice`. `Density:Compact` and `Color:DarkAdaptive` follow the Studio signature in `spec-cli-centric-cfd-studio` C1.
- **Selection: auto-selected from the JTBD.** The designer's job here is to configure a small set of trusted devices once,
  with consequential actions (pair, forget, stop), then pick among them at run time. That is a settings-with-consequences
  job (F2), not a guided funnel: pairing is a 2-step sub-flow inside the surface, not a tunnel. H3 applies because the
  surface ships in the Avalonia client on win-x64 and win-arm64 and needs native UIA, DPI and focus proof.
  Accepted by Ruling 339, subject to the UX lens's veto at the gate; the gate accepted it with the scope below.
- **Scope.** F2 governs only the **Computers** and **Helping** surfaces. **Run on**, the run status line and Studio's Sim
  lens status pill keep Studio's own signature (`IndustrialCliStudio`, `spec-cli-centric-cfd-studio` C1).
- **Why H3, with H1 deltas.** H3 is kept for the framework (Avalonia), although its cross-platform core does not apply:
  the product is Windows-only (Ruling 310 D1). The Windows-specific parts follow H1 (Windows Fluent Utility Shell): the
  notification-area icon and menu, the elevation prompt for the firewall rule, and the signing and SmartScreen proof
  that US-1 asks for.

### Medium and platform guidelines

Native Windows desktop (Avalonia), Windows 11 Fluent conventions, inside Studio's single-focus side pane and the Run area.
Command words follow Studio's command line. UI-T4 (`native-client-ui-design`) fires; UI-T1 (`technical-ui-design.md`)
fires for the live run readouts and the cross-processor comparison.

### Visual intent and tokens

Uses `DESIGN.md` tokens only; no new colour, size or radius values. Any new token (for example a state chip for *Solving
on helper*) is named in DESIGN.md at `/design-slice`. Experience qualities: **calm, not technical; certain, not
hedging; quiet, not alarming.** Pairing is a brief, specific moment, not a security ceremony.

### Key screens and component states

| Component | States that must exist |
|---|---|
| Computers list | loading, empty, discovery blocked, network isolation, populated, overflow (> 8 rows scrolls with sticky header) |
| Computer row | idle, solving (with progress), paused, busy for another computer, checking results, incompatible (version, local build, solver, cores, disk, battery) with reason and action, offering help (not paired), not seen since <time>, focus, hover, selected |
| Row detail | processor, solver build, app version, Computer ID, last seen, check state (checking, compared, not yet compared, differs), rename, Forget |
| Forget confirmation | consequence text (jobs cancelled and deleted; whether the other side is told), confirm, cancel |
| Pair dialog (design side) | empty, typing or pasted, checking, wrong secret (tries left), key does not match the code, window closed, cannot connect, paired (names the computer and its Computer ID), naming |
| Pair code (helper side) | showing with countdown, expired, success (names the computer that paired), closed after 3 wrong tries |
| Helping switch | off, on, blocked (no solver, Windows 10, Public or Domain network with its one action, firewall permission denied, broader rule found), pausing, paused |
| Notification-area icon and menu | ready, solving for <design computer>, paused, off with reason; Pause helping, Stop now (with confirmation), Open Helping |
| Run on choice | default (this computer), helper chosen, any free, helper unusable with reason, no helpers |
| Run status line | sending (bytes), running on helper, connection lost (since), reconnected (caught up), helper paused, helper stopped, helper on battery, bringing results back (bytes of total), fetch resuming, interrupted (with checkpoint or without), expired, cancelled, cancel pending (with Stop waiting), failed closed |
| Resume choice | Resume on <helper>, Run again here, Run on another computer |
| Plan view | each point with where it ran and its state; *no compared helper yet* line |
| Result note | not yet compared, differs from this computer's |

### Motion, copy, accessibility and performance

- Motion: the countdown and progress update text only; no animation beyond the theme's micro transitions; reduced motion
  removes them.
- Copy intent (in-voice, plain words, no jargon): *"Paired with Workshop laptop."* · *"Running on Workshop laptop (x64).
  Connection lost 3 min ago; the run continues there."* · *"Version 0.9.2; this computer has 0.9.3. Update Garage PC to
  use it."* · *"Helping is off on this network because Windows treats it as public. [Open network settings]"* · *"First result from an x64
  computer: not yet compared with this computer's results."* Copy ids are assigned at design.
- No screen shows an IP address, port, key or certificate on the normal path. The fingerprint appears only in a row's
  detail, labelled *Computer ID*.
- WCAG 2.2 AA: every row, chip and action has a UIA name and role; state is never colour alone; the countdown is
  announced at start and at 30 s, not every second; the code field accepts paste and is spaced for reading aloud.
- Estimates (time left) are labelled as estimates (TQ rules); progress shows iterations of the maximum, not a percent
  that implies certainty.
- Performance: Computers shows its cached rows ≤ 100 ms after the open command is received, and fills discovered rows
  within 5 s of the same moment; no network call on the window thread.

### AI-UX

N/A — no model-backed surface. See Part A.

### UI acceptance criteria

- UI-1: Every component in the state table renders each listed state in the native proof pack.
- UI-2: No interactive element lacks a UIA name; keyboard alone can pair, choose a run target, cancel and forget.
- UI-3: State chips meet contrast AA in light, dark and high-contrast themes, and each carries text, not colour alone.
- UI-4: No screen on the normal path shows an address, port, certificate or processor choice.
- UI-5: All values come from `DESIGN.md` tokens (the craft gate finds no off-token value).

---

## Decisions (DI6/DI7): Ruling 339

Each row was a consequential open question. Each is decided by **Ruling 339** (Owner seat, DR-339, relayed by the
coordinator on 2026-12-15), cited as its source (DI7). The recommendation applied the user's principle: **P-EASE**
(least effort for the designer) and **P-PORT** (no build or processor matching by hand).

| # | Question | Needed for | Decision | Why | Source |
|---|---|---|---|---|---|
| OQ-1 | What is the product version, and what equality makes two computers compatible? | US-3, US-9; slice 0 | `major.minor.patch+<source commit>`, shown in About and `--version`. Compatible means the **same source commit**; the x64 and ARM64 builds of one commit are the same version; processor never counts. **Changed:** a build from a tree with uncommitted changes is marked as such and is compatible with nothing. | P-PORT: compare the source, not the binary. P-EASE: one rule, one message. A local build cannot claim the code of a commit. | Ruling 339 |
| OQ-2 | How does a helper get the same version without anyone building? | US-1; release prerequisite | A hard prerequisite: one release produces win-x64 and win-arm64 packages from one commit, and one install entry point picks the right one by itself. Until then offload is developer-only. The channel is chosen in `/define-architecture`. **Changed:** architecture also decides code signing; an unsigned download that Windows warns about fails P-EASE. | P-PORT is the user's words; a Windows warning on install is not ease of use. | Ruling 339 |
| OQ-3 | One distro name for every processor, and what happens to `cfdw-openfoam2512-arm64`? | US-1 | One neutral name, `cfdw-openfoam2512`, on every computer; the guided setup picks images and packages by processor; an existing `-arm64` distro keeps qualifying. **Changed:** when both exist, the neutral name is tried first and the first that qualifies is used; the names live in one place in the code. The defect is being fixed in W2 (track T6), the prerequisite of this spec. | P-PORT and P-EASE: no person step, no reinstall. | Ruling 339 |
| OQ-4 | If the packages print different banner builds per processor, does the run key change? | US-7, US-8 | No; the run key stays processor-blind; the pin accepts one build id per processor for one package version; the execution record states the build that ran. **Changed:** the accepted build ids per processor are a reviewed table in the repo, never learned at run time. | P-PORT: the same case is the same case on any processor. A learned build would be trust without review. | Ruling 339 |
| OQ-5 | What makes two processors' results agree, and which case is the reference? | US-8 | **Changed:** the proposal's band rule is a starting candidate and may be too tight (a Converged run can still drift past its band; FR-077's runs estimate 1.7e-4 to 7.4e-4 in Cl still to come). Slice 0 measures the 2D section case and one 3D wing point on both processors, and the CFD Numerical Verification lens sets the rule from those numbers. The automatic pairing check stays the 2D case. | P-EASE: one rule the app applies itself, set from evidence, not before it. | Ruling 339 |
| OQ-6 | Does the cross-processor check run by itself, and may *any free computer* use an uncompared helper? | US-8, US-10 | Runs by itself the first time a new processor + solver build + app version is paired; until it passes, *any free computer* skips that helper; naming it still works, with the note. **Changed:** the note is stored in the run's execution record, so a later compare or sweep sees it. | P-EASE: no person-run step. Unverified numbers never enter a sweep silently. | Ruling 339 |
| OQ-7 | Where does the execution record live? | US-7; `/define-architecture` | A sealed optional field on the run record (the `Section` pattern), written for local runs too. The Data & Persistence Architect decides at architecture. | One record answers "where did this run". | Ruling 339 (as recommended) |
| OQ-8 | Pairing method? | US-2 | Fingerprint plus one-time secret in one typed code, inside TLS 1.3; no custom cryptography; Security holds the hard veto. **Changed:** Security sets the length of the fingerprint part; a short fingerprint can be matched by a forged key, so UX does not shorten it. | P-EASE: one code, typed once, without weakening the binding. | Ruling 339 |
| OQ-9 | Is Windows 10 in scope? | US-13 | No. Offload is offered on Windows 11 only; on Windows 10 the switch says why. | One transport rule (TLS 1.3), no downgrade path. | Ruling 339 (as recommended) |
| OQ-10 | Domain-profile networks? | US-13 | Private only. **Changed:** the blocked state offers one action that opens the Windows network profile setting, because a home network can be on the Public profile (`assume:` confirm on the helper laptops). The app never changes the profile itself. | P-EASE: the fix is one click away; the trust choice stays the person's. | Ruling 339 |
| OQ-11 | Who creates the firewall rule? | US-1, US-11, US-13 | Windows asks once when helping is first turned on (the gate made this one elevated step with fixed arguments, because the standard allow prompt cannot make a rule this narrow; US-11). **Changed:** the rule covers the app, one port, the Private profile and the local subnet. It stays when helping is turned off; the listener closes; no second prompt. | P-EASE: one prompt, ever. Security: a closed listener behind a narrow rule. | Ruling 339 |
| OQ-12 | Hold before an abandoned job is cancelled; when its files go? | US-5, US-14 | 24 h hold stands. **Changed:** a helper removes a job's heavy files when the results are released (Ruling 333 D6's rule), not after 7 days, and checks free disk before it accepts a job. | Disk stays bounded by one rule, and no job starts that cannot finish for lack of disk. | Ruling 339 |
| OQ-13 | Does an app update on a helper wait for a running job? | US-11; F3 | Yes; it offers *Update after this run*. | Hours of solving are never lost to an update prompt. | Ruling 339 (as recommended) |
| OQ-14 | Is the helper the Desktop app with one switch, and does it keep helping when its window is closed? | US-1, US-5, US-11; F1 | Yes: one switch; serves from the notification area after the window closes; console `helping on` too; slice 1 may be console-only. **Changed:** a helper solves on mains power only and holds off sleep while a job runs; start at sign-in applies only while the switch is on. | P-EASE: no console or open window needed, and a lent laptop is not drained or kept awake for nothing. | Ruling 339 |
| OQ-15 | UI words for the roles? | Part B labels; glossary | *Helper* and *this computer* (*design computer* in docs); *worker* and *controller* stay out of the UI. | Plain words for a non-administrator. | Ruling 339 (as recommended) |
| OQ-16 | Is spreading one plan over several computers in scope? | US-10; F5 | **Changed:** in scope, as its own last slice, after the Wave 2 sweep queue. Only helpers that passed OQ-6 take points of a spread plan, and each point records where it ran. | It is the value of offload, delivered once the queue and the check exist. | Ruling 339 |
| Archetype | F2 plus H3 for Part C? | Part C | Accepted, subject to the UX lens's veto at the gate. | | Ruling 339 |

Questions the proposal listed that this spec closes by requirement: the port and service name (proposal Q13): the
person never sees a port, so these are design details; cross-subnet (Q14): same subnet only (US-13).

**Deferred with impact:** the agreement rule (OQ-5) does not exist until slice 0's 2D and 3D numbers are in and the CFD
lens sets it; until then no helper result is labelled compared, so *any free computer* and spread plans use only this
computer. The result-bundle cap (US-7) and the flow-sample size wait for slice 0.

## Flagged risks and residual unknowns

| Risk or unknown | Cheapest next probe |
|---|---|
| The x64 OpenFOAM package may print another banner build. | Install it on one x64 laptop and read the banner (slice 0). |
| x64 and ARM64 may differ by more than the convergence band. | Run the 2D section case and one wing on both (slice 0). |
| The result bundle, including the new `flowField` velocity sample, may be far larger than tens of MB. | Measure a finished wing run's `postProcessing/` and logs (slice 0). |
| `TypedCaseModel` may not round-trip through JSON, so a helper cannot rebuild the same run key. | A round-trip check over the wing and section models. |
| No release package, install entry point or code signing exists (OQ-2), so P-PORT has no mechanism yet. | `/define-architecture` chooses the channel and signing; CI already builds both processors. |
| The guided setup cannot produce a qualified solver on either processor today (Stage 0). | Being fixed in W2 by track T6 (Ruling 339); then run the guided setup on both processors. |
| The agreement rule may not exist in a usable form if 2D and 3D differences exceed every band (OQ-5). | Slice 0's 2D and 3D measurements on both processors; the CFD lens sets or refuses the rule. |
| The firewall rule names the program, but a per-user install puts it in a folder the user can write to, so the rule's program scope protects little. | A named transfer, binding before offload ships to anyone but developers: `/define-architecture` chooses an install channel (OQ-2) that puts the program in a protected folder, or the Owner accepts the risk in writing. |
| **For the Owner's written acceptance:** a paired helper can still return forged results (the hashes prove only that files arrived as the helper sent them). | Accept in writing, or require the cross-processor check per helper to catch gross forgery. |
| **For the Owner's written acceptance:** malware running as the same Windows user can add pins (DPAPI keeps out other users only). | Accept in writing; the helper's append-only log of pairings makes an added pin visible. |
| *Any free computer* may place a point on the design computer itself, which competes with "keep designing". | A slice 1 measurement of design-tool responsiveness during a local solve; the Owner may then exclude this computer from *any*. |
| The 26-character fingerprint part makes the code long to type (UX-1). | A vetted PAKE in .NET would allow a short code (proposal §2.2); a spike at `/define-architecture`. |
| Windows mDNS register and browse may be blocked by the firewall on Private networks. | A two-laptop spike with `DnsServiceRegister` and `DnsServiceBrowse`. |
| A 16-thread, 8-core x64 laptop may pass the 16-rank check and solve slowly. | `nproc` and one timed solve on such a laptop. |
| Pairing is security-critical code. | The gate's security review; then tests with a wrong code, a wrong key and a replayed secret. |

## Gate record

Adversarial gate run on 2026-12-15, after Ruling 339, by three reviewers in Adversary Mode, each over this file. Each
reviewer re-checked its own vetoes after the revision; the author cleared none.

| Reviewer | First verdict | Hard vetoes | Resolution | Final verdict |
|---|---|---|---|---|
| Security & Identity Architect | BLOCK | H1 pairing binding (a public, long-lived fingerprint gives a forger unlimited time); H2 pre-trust rules contradicted; H3 "active network" is per adapter; H4 the standard allow prompt cannot make a narrow rule; H5 forget left sessions, the other side and jobs; H6 no key-storage rule | US-2 ≥ 128-bit binding, full check before the secret, pre-trust rules, who paired; US-13 per-adapter listening and connecting; US-11 one elevated fixed-argument step, broader-rule refusal, removal; US-11 forget, unpair, reset identity; US-13 non-exportable key, no codes in logs or dumps | PASS WITH CONDITIONS. Conditions met: lines on unpaired connections and on Private adapters reworded; crash dumps added. Binding condition: the program-folder scope is a named transfer to `/define-architecture` that must bind before offload ships beyond developers, or the Owner accepts it in writing. |
| Test Architect | BLOCK | 1 nothing said how two-computer criteria are proven; 2 no stated clock for timings; 3 the no-warning install check is unreliable | *Proof levels and clocks* (U/L/R, contract test for the fake, R set, injected clock, lag measurement with an offset re-measured every heartbeat, p50/p95 over ≥ 20 samples); per-criterion level table; US-1 `signtool verify` in CI with SmartScreen as recorded evidence | PASS WITH CONDITIONS. Conditions met: per-criterion levels added; timings and the bundle cap are upper bounds that a measurement never resets. No Proof Pack yet (expected at spec stage). |
| UX Researcher / IA | BLOCK | helper names had no source; command strings differed between console and window; dead ends in F1 and F4; F2 only the converged path; no surface for the helper's owner | US-2 and IA helper names; one string run through `studio cmd` (`StudioVerb.cs:18`), `this` replaces `here`; F1 exits for Windows 10 and failed setup; F4 *Stop waiting*; F2 failure, owner and fetch paths; F3 restart after a finished solve; F6, notification area, UX-8 | PASS WITH CONDITIONS. Conditions met: project-free commands take `new`; US-3 names the `studio cmd` route; F6 starts F1 from the start. Archetype F2 (scoped to Computers and Helping) with H3 and H1 deltas: ACCEPTED. |

Owed outside this gate:
- The CFD Numerical Verification Expert's narrow veto on the agreement rule (OQ-5) at `/design-slice`, on slice 0's numbers.
- The Owner's written acceptance of two residual risks (forged results from a paired helper; same-user malware adding pins).
- The Privacy lens on discovery records at `/design-slice`.
- Evidence for the household-member persona (Flagged).

`GATE specify · 2026-12-15 · security-identity-architect, test-architect, ux-researcher-ia (Adversary) · criteria met: three layers, domain model, Gherkin happy and error paths, ISO 25010, flows with recovery, archetype recorded, proof levels · verdict: pass with conditions · vetoes→resolution: 6 security, 3 test, 5 UX hard vetoes raised; all cleared by their reviewers on re-check; one binding transfer (install folder) and the items above owed`

---
**Handoff:** → `/define-architecture` (new trust boundary, new process role, release channel, persistence of the
execution record), then `/design-slice` per slice. Slice 0 (version, execution record, distro name, cross-processor
measurement) can start before architecture, because it builds nothing on the network.

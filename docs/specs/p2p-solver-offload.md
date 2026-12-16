---
id: spec-p2p-solver-offload
title: "Spec: run solves on my other computers (local-network solver offload)"
type: spec
status: draft
owner: "@timianmalloo"
phase: "specification, phase 1 draft: open questions await the Owner's ruling"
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
  building or matching builds by hand. Phase 1 draft: sixteen open questions carry a recommendation pending the Owner.
---

# Spec: run solves on my other computers

- **Status:** Draft (phase 1). Every recommendation marked **pending owner ruling** is not a decision (DI7).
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
| Guided Solver setup imports a distro named **`cfdw-openfoam2512`** and pins **amd64-only** Ubuntu and OpenFOAM artifacts, while it lists both architectures as supported. The run path and the setup step selector look for **`cfdw-openfoam2512-arm64`**. | `src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs:16`, `:188`, `:199-205`, `:240`; `StepSelector.cs:416`; `ICfdRunSubstrate.cs:116` [Verified] | Today no computer reaches a working solver through the app alone: on ARM64 the pins are for the wrong processor, and on x64 the imported name is not the one runs look for. **P-PORT fails at the solver-setup layer before any network work.** US-1 makes this a requirement. |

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

In Studio she types `/solve confirm --on workshop`. The case goes to the workshop laptop in seconds. Studio's live curves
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
  - Sharing projects or results between people. A helper never holds the project.
  - One solve split across computers (MPI across machines), or mesh on one computer and solve on another.
  - macOS or Linux computers (Ruling 310 D1).
  - Choosing a distribution or update channel. This spec states what P-PORT requires of one (US-1, OQ-2) and leaves the
    choice to `/define-architecture`.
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
| **Execution record** | Where and with what a run executed: processor family, OS, app version, solver build, distro, ranks, cores, local or helper, helper fingerprint. Part of the run record. |
| **Cross-processor check** | The comparison that shows a helper's processor family, solver build and app version give results that agree with an already trusted computer's. Until it passes, results carry a note. |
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
| **Pairing** | each computer's trust list | A connection is accepted only from a device identity with an active pairing in the expected role. A pairing is created only by the correct one-time code within an open window, and a forgotten pairing never authorizes again. |
| **Helper workload** (the helper's job slot) | helper | At most one job is active on a helper. |
| **Job** | helper | A job belongs to exactly one design computer, and only that computer can see, cancel, fetch or release it. Its case identity equals the run key it was sent with. Each step runs at most once. |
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
  no refusal) with no step that names, asks for or depends on a processor family.
- **Given** the release was installed on either processor **When** the person compares About on both **Then** both show the
  same version string, and the person made no processor choice while installing.
- **Given** a computer whose existing distro is `cfdw-openfoam2512-arm64` **When** this release starts **Then** that solver
  still qualifies and no reinstall is asked for (OQ-3).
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

**US-3 — As the designer, I want to choose where a run goes with the same words in Studio, the Run area and the console,
so that a run on a helper starts the way a local one does.**
- **Given** a paired, compatible, idle helper **When** the designer confirms a run with that helper as the run target, by
  `/solve confirm --on <helper>` in Studio, by **Run on** in the Run area, or by `cfd-run run --on <helper>` in the console
  **Then** the helper accepts the job and the run view says *Running on <helper> (<processor>)*.
- **Given** the same command string **When** it is entered in the console and in Studio's window **Then** both accept it or
  both refuse it with the same reason (Ruling 338 item 7).
- **Given** the run target is a helper that is not compatible (OQ-1 version rule, solver build, cores, disk) **When** the
  designer confirms **Then** the run is refused before anything is sent, with the reason and the one action that fixes it.
- **Given** a run on a helper starts **When** retention trimmed files on the helper or the design computer **Then** the run's
  stream states the size freed and where (Ruling 333 D6).

**US-4 — As the designer, I want to watch a run on a helper as if it were local, so that I can judge it while it solves.**
- **Given** a run solving on a helper **When** the helper's solver writes a new force line **Then** the design computer's run
  view and Studio's live curves show it within 4 s of the write (2 s helper interval + 2 s local poll, provisional).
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
- **Given** a run on a helper **When** the design computer sleeps **Then** the helper stays awake for the run, and the design
  computer is not held awake by it.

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
  of its results is shown **Then** it carries *Not yet compared with results from <processor> computers*.
- **Given** a cross-processor check of one reference case on both computers **When** both runs are Completed with their
  criterion met, both pass the mesh gate, the mesh cell, point and face counts are equal, |ΔCl| ≤ the Cl band cap
  (1e-3 default), |ΔCd| ≤ the Cd band cap (2e-4 default) and |Δ y+ p95| ≤ 5 % (provisional) **Then** the check passes and
  the note is removed for that combination (OQ-5).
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

**US-10 — As the designer, I want a plan or sweep with several points to spread over my free computers, so that it ends
sooner.**
- **Given** a plan of N points, *any free computer* as the run target, and K compatible idle computers (this one included)
  **When** the plan starts **Then** up to K points solve at once, one per computer, and each point has its own run record.
- **Given** a helper becomes unreachable before it accepted a point **When** dispatch tries it **Then** the point goes to the
  next free compatible computer.
- **Given** a plan spread over computers **When** the designer stops the plan **Then** every running point is cancelled as in US-6.

**US-11 — As either owner, I want to stop helping or forget a computer at any time, so that trust stays mine.**
- **Given** helping is on **When** the helper's owner turns it off **Then** the helper stops listening and stops advertising
  within 5 s; a running job keeps running only if the person chose *Finish the current run first* (otherwise it is cancelled).
- **Given** a pairing **When** either side forgets it **Then** the next connection between them is refused as an unknown
  computer, and a job the forgotten design computer had on that helper is cancelled.
- **Given** **Pause** on a helper **When** a new job is sent **Then** it is refused as paused, and the running job finishes.

**US-12 — As the designer, I want a helper that restarted mid-solve to offer the best next step, so that hours are not lost.**
- **Given** a helper restarted during a solve **When** it starts again **Then** it marks the job interrupted, finds no orphan
  process, and reports whether a valid checkpoint exists.
- **Given** a valid checkpoint **When** the designer opens the run **Then** they can choose **Resume on <helper>** (from the
  checkpoint) or **Run again here**.

**US-13 — As the helper's owner, I want my computer to refuse anything that is not a typed solve from a paired computer
on my local network, so that helping cannot harm it.**
- **Given** a connection from a computer that is not paired **When** it opens **Then** it is closed before any request is read
  (`P2P-AUTH-UNKNOWN-PEER`).
- **Given** a connection from an address outside the local subnets **When** it opens **Then** it is refused (`P2P-NOT-LAN`).
- **Given** the active network is Public **When** helping is on **Then** the helper neither listens nor advertises, and the
  switch says why.
- **Given** a job whose typed case rebuilds to a different run key, or whose re-emitted case fails the case lint **When** the
  helper checks it **Then** it is refused (`P2P-CASE-KEY-MISMATCH`, `P2P-LINT-REFUSED`) and nothing is staged.
- **Given** any request **When** the helper reads it **Then** there is no request that runs a command, reads a file by path or
  writes a file by path.
- **Given** a sent file outside the allowed geometry names, over its size cap, or with a ratio above 200:1 **When** it arrives
  **Then** it is refused and nothing is written.

**US-14 — As the helper's owner, I want my disk to stay bounded, so that helping does not fill my computer.**
- **Given** jobs on a helper **When** retention runs **Then** the helper's local and helper runs together stay under the same cap
  as local runs (20 GB, Ruling 333 D6, provisional), records, logs and result bundles are never removed, and an
  unreleased job's folder is kept whole.
- **Given** a design computer that never released a job **When** 7 days pass (OQ-12) **Then** the helper releases it itself and
  its log says so.

### Non-functional requirements (ISO/IEC 25010)

| Attribute | Requirement (measurable) |
|---|---|
| Performance efficiency | Case sent to an idle helper ≤ 30 s on a 100 Mbit/s link for a ≤ 10 MB case (provisional). Live view lag ≤ 4 s (US-4). Result bundle back ≤ 5 min on the same link (provisional; slice 0 measures the size, `assume:` tens of MB). Design computer CPU while a helper solves: ≤ 5 % of one core averaged over a minute (provisional). |
| Reliability | A run on a helper survives design-computer sleep, quit, crash and network loss for up to 24 h (US-5). A run is recorded exactly once. No orphan solver process after cancel (US-6). |
| Security | Mutual authentication with pinned keys on every connection; pairing by one-time code; typed cases only; LAN and Private network only; no elevation at run time; no data leaves the local network (US-2, US-13; STRIDE in the proposal §2.8, reviewed at the gate). |
| Usability | First pairing: 1 action on the helper, 3 on the design computer (US-2). Choosing a run target: one more choice than a local run. Every refusal names its cause and one fixing action. No screen shows an IP address, port, certificate or processor choice on the normal path. |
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
- Network: multicast blocked (discovery empty, pairing by name or address still works); client isolation (nothing works,
  said plainly); address change after DHCP (the pairing survives).
- Timing: design computer asleep for minutes, hours, more than 24 h; helper restarted before mesh, during solve, after
  solve and before fetch; app update on a helper during a job.
- Result bundle: empty, at cap, over cap, a hash mismatch, a path with `..`, a device name, a reparse point.
- A typed case with an unsafe token, or a run key that does not match its case.

### Comparables and user evidence

| Claim | Source | Confidence |
|---|---|---|
| Syncthing identifies a device by the SHA-256 of its self-signed certificate, checks the peer's ID against its configuration after the TLS handshake, and drops unknown devices. Trust rests on the key, not a certificate authority. This is the model of US-2 and US-13. | docs.syncthing.net/dev/device-ids.html (read this session) | Verified |
| DNS-SD over mDNS is the standard LAN service discovery, with TXT size and key-length limits. | RFC 6762, RFC 6763 §6.2, §6.4 (read in the proposal's session) | Verified (via proposal) |
| SPAKE2 is Informational and was not the CFRG PAKE choice. | RFC 9382 (read in the proposal's session) | Verified (via proposal) |
| Blender's Flamenco runs a manager and workers on a LAN for render jobs, with mixed operating systems. | flamenco.blender.org refused automated fetches this session | Flagged |
| Ansys Remote Solve Manager sends solves from a workstation to other machines. | recalled, not read | Flagged |
| The user owns an ARM64 and at least one x64 laptop and wants one for design and others for solving. | the proposal's framing; the user's principle, 2026-12-15 | Inferred |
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

N/A — no model is involved. The Assistant may stage `--on` in a command like any other flag; words never set a run
target without the designer's confirmation (the existing Studio rule that words stage, never run).

---

## Part B — UX specification

### Personas and jobs-to-be-done (deepened)

- **Dana, the designer** (primary). Expert in foils, not in networks. Uses Studio's command line and the window. Success:
  "My sweep finished on my other laptops while I kept designing, and I trust the numbers." Constraint: does not want to
  walk to the other laptop more than once per laptop.
- **Sam, the helper's owner** (secondary; often Dana). Success: "My laptop helps when idle, I can see what it is doing,
  I can stop it, and it is safe." Constraint: may not use CFD-Workbench otherwise; needs one switch, not a workspace.

### Information architecture

**Grouping.** Offload has two homes and no new workspace:

1. **Computers** (design computer side): the list of this computer and every helper seen or paired, with state and
   actions. Reached from Studio (`/computers`), from the Run area's **Run on** choice (*Manage computers…*), and from the
   app's settings. One surface, three entries.
2. **Helping** (helper side): one switch and what hangs under it. Lives in the app's settings and in `/helping` in Studio.
3. **Run target** is a property of a run setup, not a place: Studio's `/solve confirm --on`, the Run area's **Run on**,
   and the console's `--on` set it.

**Hierarchy in Computers.** This computer first; then paired helpers (usable first, then busy, then unusable with
reason); then computers seen but not paired. Each row: name, processor, state, one primary action.

**Labels (seed the glossary, S10).** *Computers* · *This computer* · *Helper* · *Pair* · *Pair code* · *Forget* · *Let my
other computers run solves here* (the switch) · *Pause helping* · *Run on* · *Any free computer* · *Running on <helper>* ·
*Not yet compared with results from <processor> computers* · *Resume on <helper>* · *Run again here*. Processor names are
shown as *x64* and *ARM64* as information only, never as a choice. Open labelling question: OQ-15.

**Command words (Studio and console, same strings).**
`/computers` (list) · `/computers pair <code> [<name or address>]` · `/computers forget <helper>` · `/helping on|off|pause`
· `/solve confirm --on <helper|any|here>` · console: `cfd-workbench computers …`, `cfd-workbench helping …`,
`cfd-run run --on …`.

### User flows

**F1. Prepare a helper and pair it (US-1, US-2, US-11).**

```mermaid
flowchart TD
  s([Helper: app installed from the release]) --> setup{Solver set up?}
  setup -->|no| guided[Guided Solver setup runs, no processor choice] --> setup
  setup -->|yes| sw[Turn on: Let my other computers run solves here]
  sw --> net{Network is Private and same subnet?}
  net -->|Public| pub[Switch says: helping is off on public networks. Change the network to Private in Windows.] --> net
  net -->|yes| fw{Firewall rule present?}
  fw -->|no| ask[Windows asks once to allow the helper rule, OQ-11] -->|denied| fwno[Switch says helping needs that permission; Try again] --> fw
  ask -->|allowed| ready
  fw -->|yes| ready[Helper is ready and visible]
  ready --> pair[Helper: Pair shows the code and a 2-minute countdown]
  pair --> d1[Design computer: Computers lists the helper, or the person adds it by name]
  d1 -->|not listed| blocked[Computers says discovery may be blocked; Add by name or address] --> d2
  d1 -->|listed| d2[Design computer: Pair, type the code]
  d2 --> ok{Code right and window open?}
  ok -->|yes| done([Both say Paired with the other])
  ok -->|wrong, tries left| d2
  ok -->|3 wrong or expired| again[Both say pairing ended; start Pair on the helper again] --> pair
  d2 -->|cannot connect| iso[Computers says these computers cannot reach each other on this network] --> stop([Use another network])
```

**F2. Run on a helper (US-3, US-4, US-7, US-8, US-9).**

```mermaid
flowchart TD
  s([Designer confirms a run with a run target]) --> t{Target}
  t -->|this computer| local([Local run as today])
  t -->|helper or any| c{A compatible helper is free?}
  c -->|version differs| v[Refused: names both versions and which computer to update] --> s
  c -->|busy or paused, named helper| b[Refused: helper is busy or paused; Run on another or Any] --> s
  c -->|any, none free| q[Waits in the queue; says which computers are busy] --> c
  c -->|yes| send[Sending the case to helper]
  send -->|refused by helper| r[Shows the helper's reason and one action] --> s
  send --> run[Running on helper: live curves as local]
  run -->|connection lost| lost[Says connection lost, run continues there; reconnecting] --> run
  run -->|cancel| cancel[F4]
  run -->|helper restarted| f3[F3]
  run --> back[Bringing results back]
  back -->|hash mismatch twice| fail([Run failed closed; nothing harvested; says why])
  back --> rec[Recorded on this computer with where it ran]
  rec --> cmp{Processor combination compared?}
  cmp -->|yes| done([Result shown as any run])
  cmp -->|no| note([Result shown with Not yet compared note])
```

**F3. Interrupted and recovery (US-5, US-12).**

```mermaid
flowchart TD
  s([Run on a helper]) --> e{What happened}
  e -->|design computer slept or quit| w[On wake or start: reattach from the dispatch journal]
  w --> catch[Run view catches up and says how far it went] --> cont([Continues as F2])
  e -->|design computer away more than 24 h| exp[Helper cancelled the job; result files kept] --> said([On return: says the run expired; Run again])
  e -->|helper restarted| hr{Valid checkpoint?}
  hr -->|yes| choose[Resume on helper, or Run again here]
  hr -->|no| again[Says no checkpoint; Run again here or on another computer]
  choose --> cont
  again --> s2([New run])
  e -->|helper app update pending| up[Update waits for the run, OQ-13] --> cont
```

**F4. Cancel, stop helping, forget (US-6, US-11).**

```mermaid
flowchart TD
  s([Designer cancels a run on a helper]) --> reach{Helper reachable?}
  reach -->|yes| c[Cancel sent; orphan scan clean] --> rec([Recorded Cancelled])
  reach -->|no| pend[Says the cancel is sent when the helper is back] --> reach
  h([Helper owner turns helping off]) --> job{A job running?}
  job -->|no| off([Stops listening and advertising])
  job -->|yes| ch{Finish the current run first?}
  ch -->|yes| fin[Finishes, then off] --> off
  ch -->|no| can[Cancels the job; design computer is told] --> off
  f([Either side: Forget]) --> gone[Pairing removed; any job of that design computer cancelled] --> unk([Next connection refused as unknown])
```

**F5. A plan spread over computers (US-10).**

```mermaid
flowchart TD
  s([Plan or sweep of N points, target Any free computer]) --> d[Dispatch one point to each free compatible computer]
  d --> each[Each point runs as F2 with its own record]
  each -->|a computer frees| d
  each -->|computer unreachable before accept| next[Point goes to the next free computer] --> d
  each -->|designer stops the plan| stop[Every running point cancelled as F4] --> end1([Plan stopped; finished points kept])
  each -->|all points ended| end2([Plan view shows each point and where it ran])
```

### Wireframe-level structure (Skeleton)

**Computers (design computer).**
```
[Computers]                                           [Add by name or address]
 This computer        ARM64  16 cores  Idle
 Workshop laptop      x64    16 cores  Solving "wing 18 kn" · iteration 840/2000   [View] [Cancel]
 Office laptop        x64    12 cores  Can't run wing cases: 12 cores, needs 16    [Forget]
 Garage PC            x64    --        Version 0.9.2; this computer has 0.9.3. Update Garage PC.
 CFD helper 31AC      x64    20 cores  Not paired                                  [Pair]
 (empty)   No other computers yet. On another computer, turn on "Let my other computers run solves here", then Pair.
 (loading) Looking for computers...
 (blocked) No computers found automatically. Your network may block discovery. [Add by name or address]
```
Selecting a row shows its detail: processor, solver build, app version, last seen, cross-processor check state, and the
one action. Destructive actions (Forget, Cancel) confirm with the consequence.

**Helping (helper).**
```
[x] Let my other computers run solves here        (reason line when off or blocked)
    Paired computers:  Design laptop  [Forget]
    [Pair]  -> code K7QM-2XRA-PW4F · 381 902   1:54 left
    [Pause helping]
    Now: solving a run for Design laptop · iteration 840/2000 · started 14:02
```

**Run setup (Studio and Run area).** One added line: **Run on:** This computer · <helpers that are compatible> · Any free
computer · *Manage computers…*. Unusable helpers are listed with their reason, not hidden.

**Run view.** The existing status line gains *where*: *Running on Workshop laptop (x64)*, plus the connection state when it
is not live.

### UX acceptance criteria

- UX-1: The designer reaches a paired helper in ≤ 3 actions on the design computer and 1 on the helper, with no address,
  port or file on the normal path (F1).
- UX-2: Every refusal in F1-F5 names its cause and offers exactly one next action; no flow ends in an unexplained state.
- UX-3: Every flow has a specified recovery path from each of its error states (F1-F5 diagrams).
- UX-4: Computers is reachable from Studio, the Run area and settings, and the command words work identically in Studio and
  the console (Ruling 338 item 7).
- UX-5: A helper that cannot be used is shown with its reason, never hidden.
- UX-6: The person never sees a processor choice; processor family appears only as information.
- UX-7: A run on a helper appears in every list, compare and sweep view exactly as a local run does, plus where it ran.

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
| Computer row | idle, solving (with progress), paused, busy for another computer, incompatible (version, solver, cores, disk) with reason, not paired, not seen since <time>, focus, hover, selected |
| Pair dialog (design side) | empty, typing, checking, wrong code (tries left), window closed, cannot connect, paired |
| Pair code (helper side) | showing with countdown, expired, success, closed after 3 wrong tries |
| Helping switch | off, on, blocked (no solver, Public network, permission denied, Windows 10), pausing, paused |
| Run on choice | default (this computer), helper chosen, any free, helper unusable with reason, no helpers |
| Run status line | sending (bytes), running on helper, connection lost (since), reconnected (caught up), bringing results back (bytes of total), interrupted (with checkpoint or without), expired, cancelled, failed closed |
| Result note | not yet compared, differs from this computer's |

### Motion, copy, accessibility and performance

- Motion: the countdown and progress update text only; no animation beyond the theme's micro transitions; reduced motion
  removes them.
- Copy intent (in-voice, plain words, no jargon): *"Paired with Workshop laptop."* · *"Running on Workshop laptop (x64).
  Connection lost 3 min ago; the run continues there."* · *"Version 0.9.2; this computer has 0.9.3. Update Garage PC to
  use it."* · *"Helping is off on public networks. In Windows, set this network to Private."* · *"First result from an x64
  computer: not yet compared with this computer's results."* Copy ids are assigned at design.
- No screen shows an IP address, port, key or certificate on the normal path. The fingerprint appears only in a row's
  detail, labelled *Computer ID*.
- WCAG 2.2 AA: every row, chip and action has a UIA name and role; state is never colour alone; the countdown is
  announced at start and at 30 s, not every second; the code field accepts paste and is spaced for reading aloud.
- Estimates (time left) are labelled as estimates (TQ rules); progress shows iterations of the maximum, not a percent
  that implies certainty.
- Performance: Computers opens with cached rows in ≤ 100 ms and fills discovered rows within 5 s; no network call on the
  window thread.

### AI-UX

N/A — no model-backed surface. See Part A.

### UI acceptance criteria

- UI-1: Every component in the state table renders each listed state in the native proof pack.
- UI-2: No interactive element lacks a UIA name; keyboard alone can pair, choose a run target, cancel and forget.
- UI-3: State chips meet contrast AA in light, dark and high-contrast themes, and each carries text, not colour alone.
- UI-4: No screen on the normal path shows an address, port, certificate or processor choice.
- UI-5: All values come from `DESIGN.md` tokens (the craft gate finds no off-token value).

---

## Decision interrogation (DI6): open questions

Each row is consequential and needs the Owner's ruling (DI7: this track is a sub-agent; nothing below is decided). Each
recommendation applies the user's principle: **P-EASE** (least effort for the designer) and **P-PORT** (no build or
processor matching by hand). Every recommendation is **pending owner ruling**.

| # | Question | Needed for | Recommendation | Why |
|---|---|---|---|---|
| OQ-1 | What is the product version, and what equality makes two computers compatible? | US-3, US-9; slice 0 | `major.minor.patch+<source commit>`, shown in About and `--version`. Compatible means the **same source commit**; the x64 and ARM64 builds of one commit are the same version. Processor never counts. | P-PORT: compare the source, not the binary, so a mixed pair is "the same version" by construction. P-EASE: one rule, one message naming which computer to update. |
| OQ-2 | How does a helper get the same version without anyone building? | US-1; release prerequisite | A hard prerequisite: one release produces both win-x64 and win-arm64 packages from one commit, and one install entry point picks the right one by itself. Until that exists, offload is developer-only. The channel is chosen in `/define-architecture`. | P-PORT is the user's words: "without worrying about builds". Today every laptop builds from source, so offload would ask the designer to build twice. |
| OQ-3 | One distro name for every processor, and what happens to the existing `cfdw-openfoam2512-arm64`? | US-1 | One neutral name, `cfdw-openfoam2512` (the guided setup already imports it), on every computer. The guided setup picks the arm64 or amd64 Ubuntu image and OpenFOAM package from the processor by itself. An existing `-arm64` distro keeps qualifying with no reinstall. | P-PORT: the name and packages follow the processor with no person step. P-EASE: no reinstall for the current laptop. Also fixes the mismatch found in Stage 0. |
| OQ-4 | If the x64 and ARM64 OpenFOAM packages print different banner builds, does the run key change by processor? | US-7, US-8 | No. The run key stays processor-blind (the case is the same). The pin accepts one build id per processor for the same package version (`2512.0-2`), and the banner check uses the helper's processor. The execution record states the build that ran. Slice 0 measures whether this case arises. | P-PORT: the same case must be the same case on any processor, or a sweep spread over mixed computers splits into two cases. |
| OQ-5 | Is "difference within each run's own convergence band" the agreement rule, with y+ p95 within 5 %, and which case is the reference? | US-8 | Adopt the proposal's rule as provisional. The reference case is the 2D section case. Slice 0's measured ΔCl, ΔCd and Δy+ confirm or change it. The CFD Numerical Verification Expert reviews it at `/design-slice` (narrow veto). | P-EASE: one rule the app applies itself. Each run already claims its band, so a larger difference means one claim is wrong. |
| OQ-6 | Does the cross-processor check run by itself, and may *any free computer* use a helper that has not passed it? | US-8, US-10 | It runs by itself in the background the first time a new processor + solver build + app version combination is paired, with one line saying so. Until it passes, *any free computer* skips that helper; naming the helper explicitly still works, with the note on the result. | P-EASE: no person-run qualification step. P-PORT: processor never blocks, but unverified numbers never enter a sweep silently. |
| OQ-7 | Where does the execution record live: a sealed optional field on the run record, or a separate append-only fact keyed by run id? | US-7; `/define-architecture` | A sealed optional field on the run record (the `Section` pattern, `CfdRunRecords.cs:142`), written for local runs too, so old records keep their hash. The Data & Persistence Architect decides at architecture. | P-EASE: one record answers "where did this run". It never changes after the terminal state, so it belongs on that record. |
| OQ-8 | Pairing method: fingerprint plus one-time secret typed on the design computer, a PAKE, or numeric comparison on both screens? | US-2 | Fingerprint plus one-time secret in one typed code, inside TLS 1.3, as the proposal says. No custom cryptography. The Security & Identity Architect holds the hard veto at the gate. | P-EASE: read one code once, type it once; numeric comparison needs both screens side by side. |
| OQ-9 | Is Windows 10 in scope for offload? | US-13; NFR security | No. Offload is offered on Windows 11 only; on Windows 10 the switch says why. The product's own floor is unchanged (`RouteCatalogue.cs` MinOsBuild 19041). | One transport rule (TLS 1.3) and no downgrade path. The ARM64 design laptop runs Windows 11 Pro [Verified, this session's environment]; the other laptops are [Inferred]. |
| OQ-10 | Should helping work on Domain-profile (office, domain-joined) networks? | US-13 | Not in the first release: Private only, and the switch says why on Domain and Public. Revisit on a real request. | Fewest firewall cases. The target user is a home or small workshop network. |
| OQ-11 | With no installer, who creates the one inbound firewall rule? | US-1, US-13 | The first time helping is turned on, Windows asks once for permission to add one rule (Private profile, local subnet, the app only). The app otherwise never runs elevated. If an installer exists later, it adds the rule instead. | P-EASE: one prompt, at the moment the person chose to help. No manual `netsh`. |
| OQ-12 | Is 24 h the right hold before a helper cancels a job nobody came back for, and 7 days before an unreleased job's files go? | US-5, US-14 | Yes, both provisional: 24 h equals the solve limit, and 7 days keeps a week's work for a laptop left closed. | P-EASE: a closed lid over a weekend loses nothing that matters, and no disk fills without limit. |
| OQ-13 | Should an app update on a helper wait for a running job? | US-11; F3 | Yes. An update never stops a running solve without the person's confirmation; it offers *Update after this run*. | P-EASE: hours of solving are never lost by an update prompt. Required in any update channel chosen under OQ-2. |
| OQ-14 | Is the helper the Desktop app with one switch from the first user release, and does it keep helping when its window is closed? | US-1, US-11; F1 | Yes. The helper is the same Desktop app with one switch. While the switch is on, it keeps serving from the notification area after the window closes, and starts at sign-in (per user, no service, no elevation). The console `helping on` exists too, for proof and for people who prefer it. Slice 1 may be console-only. | P-EASE: a helper must not need a console or an open window. One app on both computers keeps P-PORT trivial. |
| OQ-15 | Which words name the roles in the UI: *helper* and *this computer*, or *worker* and *controller*? | Part B labels; glossary | *Helper* and *this computer* (and *design computer* in docs). *Worker* and *controller* stay out of the UI. | P-EASE: plain words for a non-administrator. |
| OQ-16 | Is spreading one plan's points over several computers at once in this spec's scope? | US-10; F5 | Yes, in scope, delivered last (after one helper works end to end). Today `StudioPlanRunner` solves points one after another; this changes that order for *any free computer* only. | It is the value: a 12-point sweep in about half a day with two helpers. Without it, offload only moves one run. |

Questions the proposal listed that this spec closes by requirement, not by choice: the port and service name (proposal
Q13) — the person never sees a port, so the default and IANA registration are design details; cross-subnet (Q14) —
same subnet only, already a non-goal by US-13.

**Deferred after the ruling:** the agreement thresholds (OQ-5) bind only after slice 0's numbers; the result-bundle cap
(US-7) and the flow-sample size wait for slice 0's measurement.

## Flagged risks and residual unknowns

| Risk or unknown | Cheapest next probe |
|---|---|
| The x64 OpenFOAM package may print another banner build. | Install it on one x64 laptop and read the banner (slice 0). |
| x64 and ARM64 may differ by more than the convergence band. | Run the 2D section case and one wing on both (slice 0). |
| The result bundle, including the new `flowField` velocity sample, may be far larger than tens of MB. | Measure a finished wing run's `postProcessing/` and logs (slice 0). |
| `TypedCaseModel` may not round-trip through JSON, so a helper cannot rebuild the same run key. | A round-trip check over the wing and section models. |
| No release package or install entry point exists (OQ-2), so P-PORT has no mechanism yet. | `/define-architecture` chooses the channel; CI already builds both processors. |
| The guided setup cannot produce a qualified solver on either processor today (Stage 0). | Fix the name and per-processor pins; then run the guided setup on both processors. |
| Windows mDNS register and browse may be blocked by the firewall on Private networks. | A two-laptop spike with `DnsServiceRegister` and `DnsServiceBrowse`. |
| A 16-thread, 8-core x64 laptop may pass the 16-rank check and solve slowly. | `nproc` and one timed solve on such a laptop. |
| Pairing is security-critical code. | The gate's security review; then tests with a wrong code, a wrong key and a replayed secret. |

## Gate record

Phase 1 draft. The adversarial gate (Security & Identity Architect, Test Architect, UX Researcher / IA, in Adversary Mode)
runs in phase 2 after the Owner rules on OQ-1 to OQ-16. The CFD Numerical Verification Expert's narrow veto on OQ-5 is
recorded as owed at `/design-slice`.

`GATE specify · pending · verdict: not yet run`

---
**Handoff:** → `/define-architecture` (new trust boundary, new process role, release channel, persistence of the
execution record), then `/design-slice` per slice. Slice 0 (version, execution record, distro name, cross-processor
measurement) can start before architecture, because it builds nothing on the network.

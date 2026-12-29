---
id: proposal-p2p-solver-offload
title: "Proposal: run solver jobs on other computers on the local network (P2P offload)"
type: doc
status: proposed
owner: "@timianmalloo"
phase: proposal — /create-proposal (exploratory, not an accepted specification)
tags: [proposal, cfd, openfoam, offload, lan, p2p, discovery, mdns, security, mtls, arm64, x64, run-substrate]
links:
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: adr-0011-analysis-run-storage, rel: relates-to }
  - { to: adr-application-stack, rel: relates-to }
  - { to: coordination-cli-solver-e2e, rel: relates-to }
  - { to: proposal-solve-sweeps-and-optimization, rel: relates-to }
review-by: "2027-06-15"
summary: >-
  How one CFD-Workbench laptop could stay the place where you design and view results while other laptops on the same
  network, with the same CFD-Workbench version installed, run the 2-3 hour OpenFOAM solves. The workers may be x64 or ARM64.
  Recommends a controller-led star: workers are paired once with a typed code and then talk mutual TLS with pinned keys. The
  controller sends a typed case, never a command. The worker meshes and solves behind the existing ICfdRunSubstrate seam and
  streams progress. The controller fetches only the harvest set and keeps the run record. Covers discovery (DNS-SD), security
  (pairing, mTLS, STRIDE), the message contracts, cross-architecture equivalence, integration, UX, instrumentation and phasing.
  Nothing here is built.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
---

# Proposal: run solver jobs on other computers on the local network

> **Exploratory, not an accepted specification.** This proposal compares ways to offload solves and recommends one. Nothing here is built. Nothing here is binding until it goes through `/specify`, and the Security & Identity Architect and the CFD Numerical Verification Expert review it there.

**Confidence labels.**
- **Verified:** observed in this repository at the cited `file:line` (branch `proposal/p2p-offload`, based on `44ad522d`), or read in the cited standard during this session.
- **Inferred:** follows from verified facts by stated reasoning, but nobody has run it.
- **`assume:`** a belief, with what would confirm it and what breaks if it is false.

## In short

You keep **one laptop for interaction and viewing** (the *controller*). Other laptops on your home or office network act as **workers**. Each worker has the same CFD-Workbench version installed and runs the heavy meshing and solving. Workers can be x64 or ARM64.

The recommendation, in ten lines:

1. **Topology:** a controller-led star. The controller is the only client. Workers only answer and never talk to each other.
2. **Discovery:** DNS-SD over mDNS, service type `_cfdw-solver._tcp`, with a small TXT record and no personal data. Manual `host:port` is the fallback.
3. **Pairing:** once per worker. The worker shows a code. You type it on the controller. The code pins the worker's key and carries a one-time secret that pins the controller's key on the worker. No custom cryptography is needed.
4. **Transport:** TLS 1.3 with mutual authentication. Each device has a self-signed key in the Windows certificate store. Each side accepts only keys it has pinned.
5. **Least privilege:** the worker accepts a **typed case model** plus geometry bytes. It re-emits and re-lints the case itself. It never runs a command, a script or a path it was sent.
6. **Seam:** a `RemoteCfdRunSubstrate` implements the existing `ICfdRunSubstrate`. The pipeline, the mesh gate, the banner check, the harvester and the ledger stay on the controller and do not change.
7. **Data back:** the worker returns step results and streams progress. The controller fetches only the **harvest set** (`postProcessing/`, logs, manifest), which is megabytes, never the 3.8 GB run folder.
8. **Record:** the controller's project ledger stays the record of truth. The worker keeps a job store and a retention-managed run folder.
9. **Architectures:** the run key names the *case* and stays architecture-blind. Each run records *where* it ran. Two architectures agree when their window-mean Cl and Cd differ by less than the convergence band each run claims.
10. **First slice:** CLI only, one manually entered worker, one whole run, cancel, fetch, record. Discovery, the Desktop panel and multi-worker queues come later.

## The problem

A 3D wing solve uses 16 MPI ranks and runs for about 2 hours on one laptop. While it runs, that laptop is fully busy. Today the product can only solve on the computer you sit at. A sweep of 12 points is about a day of one machine (Verified, see the table below). You may own other laptops, possibly of another processor family, that sit idle.

**Who this is for.** A foil designer working alone or in a small team, with two to four Windows laptops on one trusted home or office network. They design and look at flow on one laptop and want the others to solve. They are not a cluster administrator. They will not set up certificates, VPNs or a server.

**Value (Inferred).** Each worker adds one concurrent wing solve. With two workers, a 12-point sweep takes about half a day instead of a day. The design laptop stays responsive while that happens.

**Not in scope.** Internet or cloud offload. Sharing projects between people. Running one solve across several computers (MPI across machines). macOS or Linux hosts, because Windows x64 and ARM64 are the only targets (`AGENTS.md`, Ruling 310 D1).

## What we know (Verified)

### The run and its cost

| Fact | Source |
|---|---|
| A wing case asks for exactly 16 ranks. A distro with fewer cores is refused (`CFD-CORES-SHORT`), not given fewer ranks. | `src/CfdWorkbench.Core/CfdRun/StructuredCase.cs:22`, `:31-34` |
| The solve has a 24 h time limit. | `StructuredCase.cs:42` |
| One 3D point took 1 h 36 min to 1 h 55 min on 16 cores. One run at a time per machine. | `docs/proposals/solve-sweeps-and-optimization.md:60-61` |
| The solver computer is an exclusive resource: one 3D solve at a time, about 2 h each. | `docs/coordination/cli-solver-e2e.md:167` |
| One wing run folder holds 3.8 GB, up to 4.8 GB at higher speeds. | `docs/proof/w6f-wing-from-product/README.md:59`, `docs/proof/fr077-speed-range/README.md:40` |
| The solver is OpenFOAM ESI v2512, build `_bd2b6720-20260127`, from the signed arm64/x64 `.deb`, in a dedicated WSL2 distro. | `docs/adr/0014-openfoam-wsl2-windows-nvidia.md:17`, `:40-43` |
| The distro's default name contains `arm64`: `cfdw-openfoam2512-arm64`. | `src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs:16` |
| Local metadata telemetry has no egress. | `docs/adr/0003-application-stack.md:87-88` |

### The seam a remote worker would sit behind

| Fact | Source |
|---|---|
| `ICfdRunSubstrate` has six operations: stage a case (text and binary files), read the core count, execute a step (`Mesh`, `CheckMesh`, `Solve`), cancel a run, and scan for orphans. | `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs:71-105`, `:13` |
| A step request carries the run key, case directory, home directory, backend, step, typed arguments, `StartFromLatestTime` and a timeout. | `ICfdRunSubstrate.cs:24-32` |
| A step result carries exit code, stdout, stderr, cancelled, timed out, duration, ranks, CPU seconds, peak RSS, the observed mesh metrics, the checkMesh summary and the wing layers. | `ICfdRunSubstrate.cs:38-52` |
| The mesh metrics are measured **inside the substrate**, next to the mesh (`Measure` after checkMesh). | `ICfdRunSubstrate.cs:341-375` |
| Staging refuses `..` and rooted paths (`CFD-STAGE-PATH`) and writes with `CreateNew`. | `ICfdRunSubstrate.cs:565-570`, `:612-619` |
| Cancel is a SIGTERM to every distro process whose command line holds the run key, a bounded wait, then SIGKILL and a scan. | `ICfdRunSubstrate.cs:472-500` |
| A factory decides whether this host qualifies (Windows, surveyed, WSL 2 distro present) and builds one substrate per run. It also trims earlier runs by the retention rule. | `src/CfdWorkbench.Analysis/CfdRun/CfdRunSubstrateFactory.cs:35-42`, `:49-60`, `:105-117` |
| The Desktop gets its factory from `WorkbenchController.CfdSubstrateFactory`. The Run area, the Assistant and Studio call `Create()`. | `src/CfdWorkbench.Desktop/WorkbenchController.cs:490-495`; `Run/RunWorkspaceView.axaml.cs:512`; `Studio/StudioWorkspaceView.axaml.cs:3911` |
| Every app run goes through `CfdCaseRun.ExecuteAsync` → `CfdCasePipelineService.ExecuteAsync`. | `src/CfdWorkbench.Analysis/CfdRun/CfdCaseRun.cs:9-13`, `:39-53`; `WorkbenchController.cs:407` |
| The console `cfd-run run` builds a `LocalCfdRunSubstrate` directly, not through the factory. | `src/CfdWorkbench.Cli/CfdRunVerb.cs:347-348` |
| `StudioPlanRunner.cs` is **not present** on this branch, nor on main at `9d769dfb`. The Studio `/solve` path therefore cannot be cited here; the e2e plan assigns the plan runner to track T1. | `git ls-tree 9d769dfb`; `docs/coordination/cli-solver-e2e.md:147` |

### What the pipeline reads from the case directory after a solve

| Fact | Source |
|---|---|
| The pipeline holds a stay-awake request for the whole run. | `src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs:101` |
| While solving, it reads the force file from the case directory every 2 s and reports iteration, Cl and Cd. | `CfdCasePipelineService.cs:385-389`, `:501-509`; `CfdRunProgress.cs:12-21` |
| It checks the solver banner against the pinned build from the solve's stdout. | `CfdCasePipelineService.cs:402-411` |
| It harvests from the case directory: `postProcessing/forceCoeffs`, `solverInfo`, `yPlus`, `wallShearStress`, `wingSurface`, plus the solver log. | `CfdCasePipelineService.cs:431-433`; `CfdOutputHarvester.cs:61-86`, `:112-119` |
| It validates the checkpoint by reading the **latest time directory** (`U`, `p`) and the manifest hash. The time directory is heavy. | `CfdCasePipelineService.cs:462`; `CfdOutputHarvester.cs:246-275` |
| The record is written to the project ledger only at a terminal state. | `CfdCasePipelineService.cs:542-549` |
| The flow extractor and the 1 Hz in-situ monitor read only `postProcessing/` trees. The flow bundle is capped at 35 MB. | `src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs:62-65`, `:71`; `StudioInSituStreamer.cs:38-42` |

### Identity and hashing

| Fact | Source |
|---|---|
| The run key is BLAKE3 over canonical JSON of the surface, profiles, water, operating point, **backend pin** (backend, version, substrate, buildId, pinDigest, verifiedInstall) and the case model hash. It contains **no architecture and no host**. | `src/CfdWorkbench.Core/CfdRun/CfdRunRecords.cs:253-295` |
| The pin is a constant: `openfoam-esi`, `v2512`, `wsl2`, `_bd2b6720-20260127`. | `src/CfdWorkbench.Analysis/CfdRun/CfdCaseModels.cs:13` |
| A run record already gains optional fields additively (`Section` is omitted when null), so older records keep their content hash. | `CfdRunRecords.cs:142`, `:297-298` |
| The convergence band caps default to Cl 1e-3 and Cd 2e-4, with 2000 iterations. | `src/CfdWorkbench.Core/CfdRun/TypedCaseModel.cs:91-94` |
| The case lint refuses `#` directives, `coded` keywords, `*Libs`, absolute, home and `$` paths. | `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:233-275` |
| The repo defines **no product version** (no `<Version>` or `InformationalVersion` in any `.csproj`/`.props`). | search of `*.csproj`, `*.props`, `*.targets` |

### Retention

| Fact | Source |
|---|---|
| Keep the newest 3 runs per wing, any active run and any run of an unfinished study. Above a 20 GB cap, trim mesh and field directories oldest first. Records, logs and `postProcessing` stay. | `src/CfdWorkbench.Analysis/CfdRun/CfdRunRetention.cs:9-25`, `:36-41` |
| "Active" means a write in the last 3 h. A `cfdw-study.json` marker with `finished:false` protects a run. | `CfdRunRetention.cs:14-24`, `:50-55` |

## What we assume

- `assume:` the x64 and arm64 `.deb` packages of `openfoam2512=2512.0-2` print the same banner build `_bd2b6720-20260127`. **Confirm by:** installing the x64 package on an x64 laptop and reading the banner. **If false:** the pinned banner check (`CfdCasePipelineService.cs:402-411`) fails every x64 solve. The pin would then need a per-architecture build id, and the run key would differ per architecture. Slice 0 settles this.
- `assume:` `TypedCaseModel` round-trips through JSON without loss, so a worker can rebuild the same model and get the same `ComputeCaseKey()`. **Confirm by:** a round-trip check over the wing and section models. **If false:** the job must send emitted files instead (alternative C2b below), and the worker loses the "re-emit, never trust files" property.
- `assume:` the harvest set (`postProcessing/`, logs, manifest) of one wing run is tens of megabytes, not gigabytes. **Confirm by:** measuring a finished run folder in slice 0. **If false:** the fetch needs a smarter subset, and Wi-Fi transfer time joins the cost model.
- `assume:` a target laptop's WSL `nproc` reports logical processors, so an 8-core, 16-thread x64 laptop passes the 16-rank check. **Confirm by:** `nproc` on such a machine. **If false:** that laptop is refused (`CFD-CORES-SHORT`). If it passes, it runs 16 ranks on hyperthreads, which may be slow; the measured solve time then shows the cost.
- `assume:` Windows' built-in mDNS responder and firewall rule allow DNS-SD browse and register on a Private network. **Confirm by:** a spike with `DnsServiceRegister` and `DnsServiceBrowse` on two laptops. **If false:** discovery needs an app-level mDNS socket and its own UDP 5353 firewall rule, or manual entry only.

## Alternatives

There are three independent choices. Each has at least two real options.

### Choice 1: topology

| | **1A. Controller-led star (recommended)** | **1B. True peer-to-peer mesh** |
|---|---|---|
| Shape | One controller is the client. Workers are servers. Workers never talk to each other. | Every node is client and server. Nodes gossip state, and any node may take over a run. |
| Run ownership | Always the controller that submitted it. | Must be agreed (leases, consensus). |
| Firewall | Only workers listen. The controller needs no inbound rule. | Every node listens. |
| Fits the user | Yes: "one laptop for interaction, others for heavy lifting". | Over-built for 2-4 laptops and one person. |
| Risk | The controller is a single point of failure for *new* dispatch. Running jobs continue without it (see "Detached runs"). | Split-brain and ownership bugs; much more to secure. |

A laptop can still be both: a worker for itself and a controller for others. That is one app with two roles, not a mesh.

### Choice 2: how work moves

| | **2A. Push RPC with a controller-side queue (recommended)** | **2B. Pull work queue** |
|---|---|---|
| Shape | The controller keeps the queue (the sweep queue of the sweeps proposal) and pushes each job to an idle, compatible worker with `SubmitJob`. | The controller exposes a queue. Workers poll it and lease jobs. |
| Who listens | Workers. | The controller, which is the laptop that sleeps and moves most. |
| Load balance | The controller picks from advertised `state=idle` and refreshes on `Accept`/`Refuse`. | Natural: an idle worker pulls. |
| Sleep | A sleeping controller stops *new* dispatch only. | A sleeping controller stops all dispatch, and its listener goes away. |

2A keeps the pull model's best property, a single queue that knows what is done, inside the controller. It avoids making the roaming laptop a server.

### Choice 3: what is offloaded

| | **3A. Whole run behind the substrate seam (recommended)** | **3B. Split: mesh on one node, solve on another** | **3C. Whole pipeline on the worker** |
|---|---|---|---|
| Shape | Stage, mesh, checkMesh and solve run on one worker. The controller runs the pipeline's decisions (gate, banner, harvest, record). | Mesh where it is cheap, then move the mesh to the solver node. | The worker runs `CfdCasePipelineService` itself and returns a sealed record. |
| Transfer | Case in (MB), harvest set out (MB). | Plus `constant/polyMesh` (hundreds of MB to GB; the FR-074 faces file alone was 1.23 GB, `ICfdRunSubstrate.cs:360`). | Case in, record and harvest set out. |
| Fit | Matches the seam exactly. The pipeline does not change. | Meshing is minutes and solving is hours, so the split saves little and moves the biggest file. | The worker would need the project (`AuthoringSession`) to write the record. That breaks "the controller's ledger is the record of truth". |
| Verdict | Recommended. | Rejected for now; revisit only if meshing becomes the bottleneck. | Rejected. |

Within 3A there is a sub-choice about what the job carries:
- **3A-a (recommended): a typed case model.** The job carries the `TypedCaseModel` JSON plus geometry bytes (wing STL, `.foil`, `.dat`). The worker re-emits the case with its own copy of the same app version and checks that its `ComputeCaseKey()` equals the declared run key. It re-runs the lint before staging. This depends on the JSON round-trip assumption above.
- **3A-b: emitted files.** The job carries the dictionaries the controller emitted. The worker lints and stages them. This is simpler, but the worker then trusts file text from the network, with the lint as the only guard.

## Recommendation

1A + 2A + 3A-a: a controller-led star, push dispatch from a controller-side queue, and the whole run behind the substrate seam with a typed case as the job.

**Trade-offs accepted.**
- New dispatch stops while the controller sleeps. Running jobs continue on the workers.
- The pipeline's checkpoint check and the stay-awake request assume a local case directory. Each needs a small seam change (see Integration). This is honest scope, not zero change.
- Exact app-version equality is strict: you must update every laptop before mixed use. It is the simplest rule that keeps product code that shapes results identical.
- No PAKE in the first slices. Pairing relies on TLS 1.3 and SHA-256 from the platform, plus a typed code. A PAKE stays an option.

## 1. Discovery protocol

### 1.1 LAN discovery: DNS-SD over mDNS

- **Standard.** DNS-Based Service Discovery (RFC 6763) over Multicast DNS (RFC 6762). On Windows 10 and later, `DnsServiceRegister` and `DnsServiceBrowse` in `dnsapi.dll` register and browse services, with no extra dependency (Verified: Microsoft Learn). Using them is Inferred to be enough; the spike in "What we assume" confirms it.
- **Who advertises.** Only a worker that has **"Accept runs from my other computers"** switched on and is on a Private network. A controller browses and never advertises.
- **Service type.** `_cfdw-solver._tcp.local.` The name `cfdw-solver` has 11 characters: letters, digits and one hyphen, within the 15-character limit (RFC 6763 §7, RFC 6335). It is not IANA-registered. Registering it is an open question.
- **Instance name.** A label the user chooses, for example `Workshop laptop`. The default is `CFD worker K7QM`, where the four characters come from the device key fingerprint. **The default is never the Windows computer name**, which often contains a person's name.
- **SRV** carries the port. **A/AAAA** come from the host's mDNS responder.
- **TXT record.** Keys have at most 9 characters (RFC 6763 §6.4). The total stays under 200 bytes, which is the "typical" size in RFC 6763 §6.2. The values are coarse on purpose.

| Key | Example | Meaning |
|---|---|---|
| `txtvers` | `1` | Version of this TXT layout. |
| `proto` | `1.0` | P2P contract version, major.minor. |
| `appver` | `0.9.0+3f2a9c1` | App version and short commit (see 1.4). The full commit is in `Hello`. |
| `arch` | `x64` or `arm64` | Worker processor family. |
| `cores` | `16` | The solver distro's `nproc` (`ReadCoreCountAsync`, `ICfdRunSubstrate.cs:503-517`). |
| `ramgb` | `32` | Installed RAM, rounded down to 4 GB. |
| `solver` | `openfoam-esi/v2512/_bd2b6720-20260127` | Backend, version and banner build that the worker qualified. |
| `diskgb` | `120` | Free space on the runs root, rounded down to 10 GB. |
| `state` | `idle`, `busy` or `paused` | Whether it would accept a job now. |
| `fp` | `9c41e0d2a7b3f115` | First 16 hex of SHA-256 of the device key (SPKI). This is a pin hint so a paired peer is recognised after a DHCP change. It is not a secret. |
| `gpu` | `nvidia` or `none` | Optional. Present only if the petsc4Foam GPU arm qualified (ADR-0014 decision 4). |

**Never in discovery records:** user names, computer names, project, foil or case names, run keys, IP history, file paths, or anything from the ledger.

### 1.2 Manual fallback

- In the controller's Peers panel or CLI, the user can enter `host:port`. The host may be an IPv4 or IPv6 address or a `.local` name.
- The controller sends a unicast `Hello` over TLS. Discovery is a convenience only: security never depends on it.
- A paired worker is stored by **key fingerprint**, with its last address as a hint. When the address changes, mDNS or a new manual entry finds it again. The pin does not change.
- Default port: `50515/tcp`, changeable in settings. The SRV record makes the number free under discovery. `assume:` 50515 is not used by common software on these laptops. Confirm by checking the IANA registry and `netstat` in slice 1. If it clashes, the worker picks another port and advertises it.

### 1.3 When multicast is blocked

| Situation | What happens |
|---|---|
| The router or Wi-Fi drops multicast (common on mesh or "guest" networks). | No peers appear by discovery. The panel says *"No computers found automatically. Your network may block discovery. Add one by address."* and offers manual entry. Paired workers are re-probed at their last address. |
| Client isolation ("AP isolation") blocks laptop-to-laptop traffic. | Manual entry fails too. The panel says *"Your network does not let these computers talk to each other."* The app cannot fix this. Use a wired network or another Wi-Fi. |
| The worker's network is marked **Public**. | The worker does not advertise or listen, and its panel says why (see 2.6). |
| The worker is on another subnet (different VLAN). | mDNS is link-local and does not cross subnets. Manual entry works if routing allows it. The listener still refuses addresses outside the local subnets (2.6). Opening that up is an open question. |

The app never scans address ranges. A subnet scan is noisy and looks like an attack.

### 1.4 Compatibility rules

**"Same version of CFD-Workbench"** means: the worker's full app version string equals the controller's exactly. The full string is `major.minor.patch+<40-hex commit>`. The x64 and arm64 builds of the same commit are the same version. They are different binaries of one source tree.

The repo has no version today (Verified, above), so slice 0 defines it. An assembly informational version with the source commit is one way. Why exact: the worker runs product code that shapes results. That code builds the structured wing mesh (`ICfdRunSubstrate.cs:274-308`), measures mesh metrics (`:358-375`) and re-emits the case (3A-a). Any code difference could change a result that the run key would still call "the same case".

A worker is **compatible for a job** when all of these hold:

1. `proto` major is equal. The session uses the lower minor.
2. `appver` is exactly equal (the full string, checked again in `Hello`).
3. The worker's qualified solver (backend, version, banner build) equals the controller's `CfdCaseModels.OpenFoamPin` (`CfdCaseModels.cs:13`). The controller still checks the solve's banner (`CfdCasePipelineService.cs:402-411`).
4. The worker's own factory qualifies: `CfdSubstrateQualification.Qualify` returns no refusal (`CfdRunSubstrateFactory.cs:51-60`).
5. For a wing case, `cores ≥ StructuredCase.Ranks` (16).
6. Free disk is at least 10 GB, about two wing runs at 4.8 GB (provisional).
7. `arch` is `x64` or `arm64`. Architecture **never** blocks compatibility. It is recorded (section 4).

A peer that fails rule 1, 2 or 3 is listed but greyed, with the reason, for example *"Version 0.9.2 — this computer has 0.9.3. Update it to use it."* A peer that fails rule 4, 5 or 6 is listed and refuses jobs with a stable code (section 3).

## 2. Security protocol

The design rests on three properties: every connection is authenticated with pinned keys, the worker's only verbs are typed case operations, and it works on the local network only.

### 2.1 Device identity and key storage

- Each install creates one **device key pair** (ECDSA P-256) and a self-signed certificate the first time it is used for P2P. The certificate's subject has no personal data, for example `CN=cfdw-device`.
- The private key lives in the **Windows certificate store** (`CurrentUser\My`) as a **non-exportable CNG key**. Where a TPM is present, the Microsoft Platform Crypto Provider can hold it instead. `assume:` the target laptops have a TPM 2.0 (Windows 11 requires one). Confirm per laptop. If absent, the software key store still applies.
- The **pin list** (paired peers: full SPKI SHA-256, label, role, paired-at, last address) is a JSON file under `%LOCALAPPDATA%\CFD Workbench\p2p\`, protected with **DPAPI** (`ProtectedData`, `CurrentUser` scope). DPAPI here protects integrity and keeps other Windows users out. The pins are not secrets.
- Rotating the certificate keeps the same key, so pins (on the SPKI) survive. A new key means pairing again.

### 2.2 Pairing a new worker (once)

The recommended design uses a **pinned fingerprint plus a one-time secret** in one typed code, inside TLS 1.3. It needs only the platform's TLS and SHA-256.

1. On the worker, the user chooses **Pair a controller**. The worker opens a pairing window of 2 minutes and shows a code such as `K7QM-2XRA-PW4F · 381 902`:
   - `K7QM-2XRA-PW4F` is 12 base32 characters: the first **60 bits of SHA-256 of the worker's SPKI**.
   - `381 902` is a **fresh random 6-digit secret**, used once.
2. On the controller, the user types the code (or picks the worker from discovery and types it).
3. The controller opens TLS 1.3 to the worker and presents its own device certificate as the client certificate. It accepts the worker's certificate **only if** its SPKI hash starts with the 60 typed bits. To impersonate the worker, an attacker needs a second preimage on 60 bits of SHA-256 within 2 minutes. That is infeasible on consumer hardware (Inferred).
4. Inside that channel, which is now authenticated to the real worker, the controller sends `Pair{secret}`. The worker compares it in constant time. It allows 3 attempts, and the window closes after one success.
5. On success, the worker pins the controller's full SPKI hash, taken from the client certificate of **this** TLS session. The controller pins the worker's full SPKI hash. Both show *"Paired with <label>"*.

Why this is sound (Inferred; the Security & Identity Architect reviews it in `/specify`):
- The secret never leaves a channel that is authenticated to the worker, so a man-in-the-middle never sees it.
- Online guessing has 3 tries at 10⁻⁶ each.
- The 60-bit prefix stops a fake worker.

**Alternatives kept for `/specify`.**
- **PAKE.** SPAKE2 (RFC 9382) derives a shared key from a short code without exposing it to offline guessing. It is Informational, and it was not the one chosen in the CFRG PAKE selection (Verified: RFC 9382). `assume:` no vetted SPAKE2 or CPace implementation ships in .NET 10. Confirm by a package search and review. If one exists, a PAKE allows a shorter code. Writing our own is refused.
- **Numeric comparison.** Both screens show a 6-digit code derived from both keys, and the user confirms they match. This needs both laptops in view and commit-reveal care. It is weaker if done naively.

### 2.3 Every later connection: mutual TLS with pinned keys

- TLS 1.3 only, through `SslStream`. Windows 11 Schannel supports TLS 1.3 (Verified: Microsoft documentation). Both sides present their device certificate.
- The validation callback ignores the chain (the certificates are self-signed). It accepts **only** a peer whose full SPKI SHA-256 is in the pin list with the right role and not revoked. Anything else is `P2P-AUTH-UNKNOWN-PEER`, and the connection closes before any application message.
- `assume:` every target laptop runs Windows 11. Confirm with the product's OS floor. If Windows 10 must be supported, it lacks TLS 1.3 in Schannel, so TLS 1.2 with ECDHE and AES-GCM is the floor, or P2P is not offered there.

### 2.4 Revocation

- **Forget this computer** on either side deletes the pin. The next connection fails with `P2P-AUTH-UNKNOWN-PEER`. A job the forgotten controller had on the worker is cancelled, and its files go by retention.
- **Stop accepting runs** on the worker closes the listener and withdraws the mDNS record at once.
- **Lost or sold laptop:** forget it on every other laptop. No central revocation list exists, and none is needed for 2-4 devices.
- **Suspected key compromise:** forget it everywhere, delete the device key on that laptop (Settings → Reset network identity), then pair again.

### 2.5 Least privilege on the worker

- **Closed verb set.** The listener understands only the messages in section 3. There is no "run command", "read file" or "write file" verb.
- **Typed jobs only.** A job is a `TypedCaseModel` plus named geometry blobs. The worker:
  1. rebuilds the model;
  2. checks `ComputeCaseKey()` against the declared run key (`P2P-CASE-KEY-MISMATCH`);
  3. emits the case itself with `OpenFoamCaseEmitter.EmitCaseFiles`;
  4. runs `ValidateNoUnsafeTokens` (`OpenFoamCaseEmitter.cs:233-275`);
  5. stages through the existing `LocalCfdRunSubstrate`.

  The existing solver hardening then applies unchanged: argv-only `wsl.exe` launch, a clean environment, and the app-owned HOME `controlDict` with `allowSystemOperations 0` (ADR-0014 decision 2, `docs/adr/0014-openfoam-wsl2-windows-nvidia.md:44-46`).
- **Per-controller scope.** A controller can see, cancel, fetch or release **only its own** jobs (`P2P-JOB-UNKNOWN` otherwise, the same answer as for a job that does not exist).
- **No elevation.** The worker runs as the signed-in user. Only the installer creates the firewall rule.
- **One job at a time** per worker, the same rule as today's solver computer (`docs/coordination/cli-solver-e2e.md:167`).

### 2.6 Transferred files: paths, sizes and archive bombs

There is **no archive format** (no zip or tar). Each file travels as its own stream, listed in a manifest with `path`, `size` and `blake3`.

| Rule | Inbound job (controller → worker) | Results (worker → controller) |
|---|---|---|
| Path shape | Only the geometry names the emitter uses: `constant/triSurface/wing.stl`, `constant/triSurface/domain.stl`, the `.foil` path, `constant/section.dat`, the Gmsh surface path. Exact allow-list. | Under `postProcessing/`, `log.*`, `cfdw-manifest.json`. Relative, `[A-Za-z0-9._/-]` only, no `..`, no leading `/` or `\`, no `:` (NTFS streams), no Windows device names (`CON`, `NUL`, `COM1`…), depth ≤ 6, length ≤ 200. Then `SafeCasePath` (`ICfdRunSubstrate.cs:565-570`). |
| Count | ≤ 8 files | ≤ 2 000 files |
| Size per file | ≤ 64 MB | ≤ 256 MB |
| Total | ≤ 128 MB | ≤ 1 GB (provisional, set by the slice-0 measurement) |
| Compression | Optional per-file zstd or deflate. Decoding stops at the declared size, and a ratio above 200:1 is refused (`P2P-BUNDLE-SIZE`). | Same rule. |
| Integrity | BLAKE3 per file, checked before use (`P2P-BUNDLE-HASH`). Files are written with `CreateNew` into a fresh folder (`ICfdRunSubstrate.cs:612-619`). | Same. The controller writes into its mirror folder only. |
| Links | Never followed or created. | Same; the mirror folder refuses reparse points. |

### 2.7 LAN only

- **No internet exposure.** There is no UPnP or NAT-PMP port mapping, no relay, no rendezvous server, and no telemetry egress (ADR-0003, `docs/adr/0003-application-stack.md:87-88`).
- **Firewall rule.** The installer adds one inbound rule, Private profile only, limited to the local subnet and the app's executable. For example:
  `netsh advfirewall firewall add rule name="CFD Workbench worker" dir=in action=allow protocol=TCP localport=50515 profile=private remoteip=localsubnet program="<install>\cfd-workbench.exe"`
  There is no rule for the Public or Domain profile. Domain is an open question for office use.
- **Application check.** The worker refuses a connection whose remote address is outside the local subnets (`P2P-NOT-LAN`). It does not listen or advertise while the active network is Public. That category comes from the Windows network list.

### 2.8 Threat model (STRIDE)

| Threat | Example | Control |
|---|---|---|
| **S**poofing | A rogue laptop advertises `_cfdw-solver._tcp` as "Workshop laptop". | Discovery is not trusted. Only pinned keys are accepted. Pairing pins by a 60-bit typed fingerprint. |
| **S**poofing | A rogue controller submits jobs to a worker. | Mutual TLS. The worker accepts only pinned controllers, and pairing needs a code shown on the worker's own screen. |
| **T**ampering | Results altered in transit. | TLS 1.3, plus BLAKE3 per file against the result manifest. |
| **T**ampering | A malicious case dictionary (`#include`, `codeStream`, absolute paths). | The job is a typed model. The worker re-emits and lints it (`OpenFoamCaseEmitter.cs:233-275`), and `allowSystemOperations 0` applies. |
| **R**epudiation | "Which computer produced this number?" | Each run records its execution provenance (section 4), sealed in the run record's content hash. The worker keeps a job log keyed by job id and controller fingerprint. |
| **I**nformation disclosure | The TXT record leaks who owns the laptop or what they design. | The TXT has coarse capability values only. The instance name is not the computer name. No case data is advertised. |
| **I**nformation disclosure | A second paired controller reads another controller's results. | Jobs are scoped per controller (`P2P-JOB-UNKNOWN`). |
| **D**enial of service | A flood of connections or a huge upload. | Only pinned peers pass the TLS handshake. Size and count caps apply, one job at a time, and connection attempts per address are rate-limited. |
| **D**enial of service | An archive bomb or path traversal in results. | No archives. Per-file declared sizes, a ratio cap, the path allow-list and `CreateNew` (2.6). |
| **E**levation of privilege | A job escapes to run arbitrary code on the worker. | No command verb. The solver is launched argv-only in its own WSL distro with a clean environment (ADR-0014). The worker runs unelevated. |

## 3. P2P contracts

### 3.1 Framing

- One TLS connection per controller–worker pair. Each frame is a 4-byte big-endian length followed by UTF-8 JSON. The maximum control frame is 1 MB.
- File bytes travel in `Chunk` frames of up to 1 MB, each carrying `jobId`, `path`, `offset` and the bytes (base64 in JSON, or a binary frame type; an open question).
- Every message has an envelope:

```json
{ "proto": "1.0", "type": "SubmitJob", "msgId": "01JF8Q4Z6Y3N1W2C9V7B5K0M4R", "jobId": "6f1c…", "body": { } }
```

- `msgId` is a ULID made by the sender. Receivers drop a repeated `msgId` (at-most-once handling per connection). Idempotency across reconnects comes from `jobId` and `stepSeq` (3.4).
- Unknown fields are ignored. An unknown `type` gets `Refuse{code:"P2P-PROTO-UNKNOWN-TYPE"}`. A field change that breaks compatibility bumps `proto` major.

### 3.2 Messages

**`Hello`** (both ways, first message after TLS):

```json
{ "type": "Hello", "body": {
  "role": "controller",
  "appVersion": "0.9.0+3f2a9c1e0b7d4a2f9c1e0b7d4a2f9c1e0b7d4a2f",
  "protoVersions": ["1.0"],
  "arch": "arm64",
  "os": "windows-11",
  "label": "Design laptop" } }
```

**`Capabilities`** (worker → controller, reply to `Hello`):

```json
{ "type": "Capabilities", "body": {
  "arch": "x64", "cores": 16, "ramGb": 32, "freeDiskGb": 120,
  "solver": { "backend": "openfoam-esi", "version": "v2512", "buildId": "_bd2b6720-20260127", "substrate": "wsl2", "distro": "cfdw-openfoam2512-x64" },
  "qualified": true, "refusal": null,
  "state": "idle", "activeJob": null,
  "limits": { "maxJobBytes": 134217728, "maxResultBytes": 1073741824 } } }
```

**`Pair`** (controller → worker, only during a pairing window) and **`PairResult`**:

```json
{ "type": "Pair", "body": { "secret": "381902" } }
{ "type": "PairResult", "body": { "ok": true, "workerLabel": "Workshop laptop" } }
```

**`SubmitJob`** (controller → worker). The case is addressed by its run key, which is its content hash:

```json
{ "type": "SubmitJob", "jobId": "6f1c2d9e-…", "body": {
  "runId": "b3e0…",
  "runKey": "4c1f…(64 hex)",
  "caseModelHash": "…", "meshHash": "…",
  "appVersion": "0.9.0+3f2a9c1…",
  "backendPin": { "backend": "openfoam-esi", "version": "v2512", "substrate": "wsl2", "buildId": "_bd2b6720-20260127" },
  "caseModel": { "…": "TypedCaseModel JSON (3A-a)" },
  "geometry": [ { "path": "constant/triSurface/wing.stl", "size": 4812004, "blake3": "…" } ],
  "steps": ["stage", "mesh", "solve"],
  "startFromLatestTime": false,
  "solveTimeoutHours": 24,
  "study": { "studyId": "…", "finished": false },
  "detachedHoldHours": 24 } }
```

**`Accept`** or **`Refuse`** (worker → controller):

```json
{ "type": "Accept", "jobId": "6f1c…", "body": { "uploadNeeded": ["constant/triSurface/wing.stl"], "leaseSeconds": 120 } }
{ "type": "Refuse", "jobId": "6f1c…", "body": { "code": "P2P-CORES-SHORT", "reason": "The wing solve needs 16 processor cores and this computer's solver has 12.", "retryable": false } }
```

`uploadNeeded` lists only blobs the worker does not already hold by BLAKE3. A repeated submit of the same case uploads nothing.

**`RunStep`** and **`StepResult`** (one per substrate call):

```json
{ "type": "RunStep", "jobId": "6f1c…", "body": { "stepSeq": 2, "step": "Solve", "typedArgs": [], "startFromLatestTime": false } }
{ "type": "StepResult", "jobId": "6f1c…", "body": { "stepSeq": 2, "exitCode": 0, "cancelled": false, "timedOut": false,
  "durationMs": 6912000, "ranks": 16, "cpuSeconds": 108000.0, "peakRssBytes": 9126805504,
  "observedMeshMetrics": null, "checkMesh": null, "wingLayers": null, "failureReason": null,
  "stdout": { "path": "log.simpleFoam", "size": 41000000, "blake3": "…" } } }
```

The body mirrors `SubstrateProcessResult` field by field (`ICfdRunSubstrate.cs:38-52`). Large stdout and stderr are artifact references, fetched like any result file, never inline.

**`Progress`** (worker → controller, streamed, sequence-numbered). It mirrors `CfdRunProgress` (`CfdRunProgress.cs:12-21`) plus the in-situ monitor's residuals:

```json
{ "type": "Progress", "jobId": "6f1c…", "body": { "seq": 412, "atUtc": "2026-12-15T22:41:07Z",
  "state": "Solving", "stepSeq": 2, "iteration": 840, "maxIterations": 2000,
  "cl": 0.5121, "cd": 0.01843,
  "residualDropOrders": { "Ux": 3.1, "p": 2.4, "k": 3.0, "omega": 2.9 },
  "note": null } }
```

**`Subscribe`** (controller → worker, after any reconnect): `{ "afterSeq": 411 }`. The worker replays retained `Progress` from `afterSeq + 1`, keeping at least the last 10 000 events per job, then streams live.

**`Cancel`** and **`CancelResult`**. The result mirrors `SubstrateCancelResult` (`ICfdRunSubstrate.cs:60-64`):

```json
{ "type": "Cancel", "jobId": "6f1c…", "body": { "boundedWaitMs": 5000 } }
{ "type": "CancelResult", "jobId": "6f1c…", "body": { "substrateKillSent": true, "treeKillEscalated": false, "waitDurationMs": 1730,
  "orphanScan": { "survivingPids": [], "scanFailed": false } } }
```

**`ScanOrphans`** and **`OrphanScan`** mirror `ScanOrphansAsync` for relaunch recovery.

**`Heartbeat`** (both ways, every 30 s while a connection is open): `{ "jobs": [ { "jobId": "6f1c…", "state": "Solving", "lastSeq": 412 } ] }`. A heartbeat from the controller renews its job leases.

**`ResultManifest`** (worker → controller, after the last step):

```json
{ "type": "ResultManifest", "jobId": "6f1c…", "body": {
  "runKey": "4c1f…",
  "manifestHash": "…",
  "checkpoint": { "valid": true, "timeDirectory": "2000", "manifestHash": "…" },
  "execution": { "arch": "x64", "os": "windows-11-26100", "appVersion": "0.9.0+3f2a9c1…",
                 "solverBanner": "_bd2b6720-20260127", "distro": "cfdw-openfoam2512-x64", "ranks": 16, "cores": 16, "workerFp": "9c41e0d2" },
  "artifacts": [
    { "path": "postProcessing/forceCoeffs/0/coefficient.dat", "size": 812345, "blake3": "…", "class": "harvest" },
    { "path": "log.simpleFoam", "size": 41000000, "blake3": "…", "class": "log" },
    { "path": "2000/U", "size": 912000000, "blake3": null, "class": "heavy" } ] } }
```

Classes:
- `harvest` and `log` are always fetched.
- `heavy` (time directories, `polyMesh`, `processor*`) is fetched only on demand. Its hash is computed when it is fetched.

The checkpoint is validated **on the worker**, where the time directory is (`CfdOutputHarvester.cs:246-275`).

**`Fetch`** and **`Chunk`**: `Fetch{path, offset, length}` answers with `Chunk` frames. A fetch resumes from any offset. The controller checks BLAKE3 per file when it ends.

**`Release`** (controller → worker): `{ "keep": "none" | "harvest" | "all" }`. After this, the worker's retention may trim the run (3.6).

### 3.3 Stable error codes

| Code | Meaning | Retry elsewhere? |
|---|---|---|
| `P2P-PROTO-VERSION` | No common contract major. | No (update) |
| `P2P-APP-VERSION` | App versions differ (1.4 rule 2). | No (update) |
| `P2P-SOLVER-PIN` | The worker's solver build is not the pinned one. | No |
| `P2P-NOT-QUALIFIED` | The worker's factory refuses. `reason` carries the `CfdSubstrateRefusal` name (`CfdRunSubstrateFactory.cs:7-23`). | Yes |
| `P2P-CORES-SHORT` | Fewer cores than the case's ranks (maps to `CFD-CORES-SHORT`). | Yes |
| `P2P-DISK-SHORT` | Free disk below the floor. | Yes |
| `P2P-BUSY` | A job is already running. | Yes |
| `P2P-PAUSED` | The user paused the worker. | Yes |
| `P2P-AUTH-UNKNOWN-PEER` | Key not pinned, or revoked. | No (pair) |
| `P2P-PAIR-CODE` / `P2P-PAIR-CLOSED` | Wrong secret, or no open pairing window. | No |
| `P2P-NOT-LAN` | Remote address outside the local subnets. | No |
| `P2P-CASE-KEY-MISMATCH` | The re-built model's key is not the declared run key. | No (defect) |
| `P2P-LINT-REFUSED` | The re-emitted case fails the lint (wraps `CFD-LINT-REFUSED`). | No (defect) |
| `P2P-BUNDLE-PATH` / `P2P-BUNDLE-SIZE` / `P2P-BUNDLE-HASH` | Path, size or hash rule broken. | `HASH`: re-send once |
| `P2P-JOB-UNKNOWN` | No such job for this controller. | No |
| `P2P-JOB-EXPIRED` | The detached hold ran out and the worker cancelled it. | Yes (new run) |
| `P2P-STEP-CONFLICT` | A `RunStep` with a reused `stepSeq` but a different step. | No (defect) |
| `P2P-PROTO-UNKNOWN-TYPE` | Unknown message type. | No |

Pipeline codes keep their meaning (`CFD-MESH-FAILED`, `MESH-GATE-FAIL`, `CFD-SOLVE-FAILED`, `smoke.banner`…). The controller's pipeline records them exactly as it does for a local run.

### 3.4 Idempotency, retry and resume

- **`jobId`** is a UUID the controller makes before the first send, and it is the idempotency key. A repeated `SubmitJob` with the same `jobId` returns the original `Accept` or `Refuse`. A different `jobId` for the same `runKey` while one is active gets `P2P-BUSY`.
- **`stepSeq`** makes steps idempotent. A repeated `RunStep{stepSeq}` never starts a second process: it returns the finished `StepResult`, or attaches to the running step.
- **Disconnect, or the controller sleeps.** The step keeps running on the worker. The controller reconnects with back-off (1 s, 2 s, 4 s… up to 60 s), sends `Subscribe{afterSeq}`, and waits for the `StepResult` of the step it was awaiting. The pipeline's `await` simply takes longer.
- **Detached runs.** A job whose controller has not renewed the lease **keeps running**. The lease controls dispatch decisions, not cancellation. If no controller reconnects within `detachedHoldHours` (default 24 h, the solve limit), the worker cancels the job (`P2P-JOB-EXPIRED`) and keeps its harvest set for retention.
- **The worker sleeps or reboots.** The worker holds the stay-awake request during a job, so sleep should not happen. If the machine sleeps anyway, the solve pauses with it and continues on wake. A reboot kills the solve. On restart the worker marks the job `Interrupted`, scans for orphans, and reports whether a validated checkpoint exists. The controller offers **Resume on <worker>** (`startFromLatestTime`, same worker, because the checkpoint is there) or **Run again elsewhere**.
- **The controller quits or crashes.** The ledger gets a record only at a terminal state (`CfdCasePipelineService.cs:542-549`), so the controller needs a small **dispatch journal**. It is an append-only outbox of facts: `{jobId, peerFp, runId, runKey, model hash, submittedAt}` and later `{jobId, terminal}`. On relaunch, every open journal entry re-attaches. The pipeline resumes at "await step result" and finishes harvest and record as usual. The journal is never a second record of the run.
- **Transfers resume** by `Fetch{offset}`. A BLAKE3 mismatch re-fetches the file once, then fails with `P2P-BUNDLE-HASH`.

### 3.5 Who owns the run record

- The **controller's project ledger** is the only record of the run (`RecordCfdRun`, `CfdCasePipelineService.cs:547`). The `runId` is made on the controller. The mesh gate, the banner check, the harvest, the completion oracle and the Converged label all run on the controller, over results that the worker measured and the controller verified by hash.
- The **worker's job store** is operational state only: job id, controller fingerprint, steps, progress log, artifact list, and retention markers. It is never synced back as a record, and it is never authoritative.

### 3.6 Retention on the worker

- Remote jobs stage under the worker's normal runs root, so the existing 20 GB cap covers the worker's whole disk use, local and remote (`CfdRunRetention.cs:19-25`).
- Each remote run folder gets a marker `cfdw-remote-job.json` `{"jobId":"…","controller":"9c41e0d2","released":false}`. Retention treats `released:false` like an unfinished study: the run is kept whole. This extends the existing study-marker rule (`CfdRunRetention.cs:50-55`).
- `Release{keep:"harvest"}` sets `released:true`. The heavy directories then go by the normal rule. `keep:"none"` also lets the remaining folder go. `keep:"all"` keeps the run's fields for an on-demand 3D view or a Resume.
- A study marker sent in `SubmitJob` is written as today's `cfdw-study.json`, so a sweep's runs stay whole until the study ends.
- An unreleased job past `detachedHoldHours × 7` (one week by default) is released by the worker itself. The statement line (COPY-1141 shape) says so in the worker's log.

## 4. Cross-architecture (x64 and ARM64)

### 4.1 What is portable

| Portable (Verified or Inferred) | Not portable |
|---|---|
| The typed case model and the emitted text dictionaries. They are text, emitted by the same app version. | The app binaries: win-x64 and win-arm64 builds of the same commit. |
| Geometry blobs (STL, `.foil`, `.dat`): bytes, checked by BLAKE3. | The WSL distro and the OpenFOAM `.deb` (arm64 or amd64), installed per machine. |
| The run key: architecture-blind by construction (`CfdRunRecords.cs:253-295`). | The distro name, which today says `arm64` on every host (`RouteCatalogue.cs:16`). It needs an architecture-neutral name or a per-architecture default (open question). |
| `postProcessing` text outputs and logs. | Binary or compressed field files, if any are written (`assume:` v2512 writes ASCII fields with these dictionaries; confirm in the emitted `controlDict`). |
| A validated checkpoint. | The GPU arm (petsc4Foam built with `--with-cuda-arch=121`, ADR-0014 decision 4): per machine and per GPU. |

### 4.2 Results are not bitwise identical (Inferred)

The same case on x64 and ARM64 gives slightly different numbers.
- Different compilers and instruction sets apply fused multiply-add and vector paths differently.
- Math libraries differ in the last bit.
- In the structured mesh, built by product .NET code on the worker, library math calls may differ in the last bit between platforms (`assume:`; a mesh byte comparison in slice 0 measures it).

Over 2000 SIMPLE iterations, these differences grow into visible but small differences in Cl and Cd. No run in this repo has measured that size yet. Slice 0 measures it.

### 4.3 When two architectures' results are "the same run"

The policy keeps two ideas apart.

1. **Same case.** Two runs are of the same case when their **run keys are equal**. This is unchanged, and architecture is not part of it.
2. **Agreeing results.** Two completed runs of the same case, on different architectures, **agree** when all of these hold:
   - Both are `Completed` with the criterion met, and both pass the mesh gate.
   - Both meshes have the same cell, point and face counts. The checkMesh summary is carried in `StepResult`.
   - |ΔCl| (window means) ≤ the Cl half-band cap, 1e-3 by default.
   - |ΔCd| (window means) ≤ the Cd half-band cap, 2e-4 by default (`TypedCaseModel.cs:93-94`).
   - |Δ y+ p95| ≤ 5 % (provisional).

   **Reasoning (Inferred).** Each run already claims its Cl and Cd are settled within these bands. If two runs of one case differ by more, at least one claim is wrong, whatever the cause. The Cd band is about 1 % of a typical Cd. That is well under the grid uncertainty measured in FR-074 (Cd ±3.7 % at assumed order 2), so architecture noise inside the band does not move any decision the product makes.

How the policy is used:
- **Qualification.** The first time a new (architecture, solver build, app version) combination is paired, the controller asks for one **reference pair**: the same short case on the new worker and on an already qualified machine. The 2D section case is the candidate, because it is cheap (`assume:` minutes; confirm in slice 0). The worker's peer entry shows *"Qualified for x64 · 0.9.0"* or *"Results differ from this computer's; not used"*. Before that, its results carry the label *"Not yet compared across processors"*.
- **Daily use.** After qualification, one run on any qualified worker is a valid run of the case. The product never averages two architectures' results. If both exist and disagree, both are kept and shown, with a discrepancy note, never merged.
- The CFD Numerical Verification Expert holds a narrow veto on this rule in `/specify`.

### 4.4 Recording where a run ran

- A new optional field on `CfdRunRecord`, `Execution`, follows the `Section` pattern (written only when present, `CfdRunRecords.cs:142`), so old records keep their content hash:
  `{ arch, os, appVersion, solverBanner, distro, ranks, cores, host: "local" | "peer", workerFp8 }`.
- It is sealed in the content hash, so the run record states which architecture and build produced it.
- Local runs record `host:"local"` too, so every run says where it ran. That is useful even without P2P.
- `workerFp8` is the first 8 hex of the worker's key hash. It is pseudonymous: no names, no IPs.
- The run key is **not** changed. It names the case, not the execution (derive, don't store; `docs/` DM rules). Whether `Execution` is a record field or a separate append-only fact keyed by `runId` is an open question for the Data & Persistence Architect.

## 5. Integration with the existing code

### 5.1 Behind the seam, not beside it

The worker plugs in as an **`ICfdRunSubstrate` implementation**. The pipeline, `CfdCaseRun`, the Run area, the Assistant and Studio keep calling the same interfaces.

| Seam member | Local today | `RemoteCfdRunSubstrate` |
|---|---|---|
| `StageCaseAsync(model, files, binary)` | Writes under `runs/<runKey>/` (`ICfdRunSubstrate.cs:140-164`). | Sends `SubmitJob` with the typed model and geometry, uploads only the blobs the worker lacks, and creates a local **mirror folder**. Returns `CaseDirectory` = mirror folder and the worker's `ManifestHash`. |
| `ReadCoreCountAsync` | `nproc` in the distro. | `Capabilities.cores`. |
| `ExecuteStepAsync(Mesh/CheckMesh)` | Runs the mesher, checkMesh, `Measure`. | `RunStep`, then `StepResult` (mesh metrics measured on the worker, next to the mesh). |
| `ExecuteStepAsync(Solve)` | Parallel solve. The pipeline polls the force file. | `RunStep`. While it runs, the substrate **mirrors** `postProcessing/forceCoeffs` and the monitor's files into the mirror folder from `Progress` and small incremental fetches. So `FollowAsync` (`CfdCasePipelineService.cs:501-509`) and the in-situ monitor work unchanged. At the end it fetches the harvest set into the mirror. |
| `CancelRunAsync` | pkill by run key in the distro. | `Cancel`, then `CancelResult`. |
| `ScanOrphansAsync` | `ps` in the distro. | `ScanOrphans`. |

Two small seam additions, because the pipeline assumes a local case directory in two places:
- **Checkpoint validation** (`CfdCasePipelineService.cs:300`, `:462`) reads the heavy time directory. Add a default interface member `ValidateCheckpointAsync(caseDirectory, manifestHash, backend)`. The default calls today's validator. The remote substrate returns the worker's `ResultManifest.checkpoint`.
- **Stay awake** (`CfdCasePipelineService.cs:101`) keeps the *controller* awake. Move the hold into the substrate, or add `bool HoldsHostAwake`, so a remote run keeps the **worker** awake and lets the controller sleep.

The **factory** gains a target. `ICfdRunSubstrateFactory.Create()` stays for "this computer". A new `Create(RunTarget target)` returns a remote substrate for a paired, compatible peer, or a `CfdSubstrateChoice` with a refusal. The refusal reuses the choice record (`CfdRunSubstrateFactory.cs:29-32`), with new refusal values for peers. The Desktop's factory property (`WorkbenchController.cs:490-495`) is the single place that changes.

### 5.2 Surfaces the change must reach (E7)

| Layer | What changes |
|---|---|
| Store | Pin list (DPAPI); dispatch journal (append-only); `Execution` on the run record; worker job store; `cfdw-remote-job.json` marker. |
| Model | `TypedCaseModel` JSON round-trip; `ExecutionProvenance`; message records (section 3). |
| Service | `RemoteCfdRunSubstrate`; worker host (listener, job runner around `LocalCfdRunSubstrate`); `PeerDirectory` (mDNS browse, manual entries, compatibility); factory `Create(RunTarget)`. |
| Wire | The contracts in section 3. |
| Client | Desktop: Peers panel, "Run on" choice, run state "Running on <peer>". CLI: `peers`, `worker serve`, `--on`. |
| UI | Section 6. |
| Compute readers | Harvester, flow extractor and in-situ monitor read the **mirror folder**. No change, provided the mirror holds the `postProcessing` tree. |

### 5.3 Console CLI

- `cfd-workbench worker serve [--port 50515] [--label "Workshop laptop"]` runs a headless worker in the console. This is enough for a laptop that only solves. A Desktop toggle comes later.
- `cfd-workbench peers list | pair <code> [--host h:p] | forget <name>`.
- `cfd-workbench cfd-run run … --on <peer-label|host:port>`. Today `run` builds `LocalCfdRunSubstrate` directly (`CfdRunVerb.cs:347-348`). With `--on`, it asks the factory for the remote substrate instead. The JSON output gains `"execution"`.

### 5.4 Studio `/solve`

- The plan runner is not on this branch (Verified absent), so this mapping is **Inferred** from the e2e plan:
  - `/solve` plans points.
  - T1's plan runner runs them through `CfdCaseRun.ExecuteAsync` with a substrate from the factory (`StudioWorkspaceView.axaml.cs:3911`).
- With offload:
  - `/solve confirm` gains `--on <peer>` and an `any` choice.
  - A multi-point plan (up to 3 points, e2e item 6) or a sweep dispatches one point per idle compatible worker from the controller's queue (choice 2A).
  - Each point keeps its own `RunId` in the controller's ledger.

### 5.5 Live view

- `CfdRunProgress` reaches the Run area and Studio exactly as today: the pipeline reports from the mirror folder.
- The in-situ monitor (`StudioInSituStreamer`) polls the mirror folder at 1 Hz. The remote substrate keeps the mirror's `postProcessing` files at most one `Progress` interval behind, 2 s by default.
- A flow snapshot during the solve reads the mirrored `wingSurface` samples. Their size per snapshot is unmeasured, and slice 2 measures it.
- The full 3D fields for the end-of-run view stay on the worker, fetched only on demand (`heavy` class).

## 6. UX sketch

### 6.1 Peers panel (controller)

Settings → **Computers on this network**.

| Name | Processor | Cores | Solver | Version | State | Action |
|---|---|---|---|---|---|---|
| This computer | ARM64 | 16 | OpenFOAM v2512 | 0.9.0 | Idle | — |
| Workshop laptop | x64 | 16 | OpenFOAM v2512 | 0.9.0 | **Solving** "wing 18 kn" · 42 % · 1 h 05 left (Inferred estimate) | View · Cancel |
| Office laptop | x64 | 12 | OpenFOAM v2512 | 0.9.0 | Can't run wing cases: 12 cores, needs 16 | Forget |
| CFD worker 7B2E | ARM64 | 16 | OpenFOAM v2512 | 0.8.4 | Not compatible: version 0.8.4. Update it. | — |
| CFD worker 31AC | x64 | 20 | OpenFOAM v2512 | 0.9.0 | Not paired | **Pair…** |
| Garage PC | x64 | 16 | — | — | Not seen since 10:42 | Retry · Forget |

The panel's states:
- **Empty:** *"No other computers yet. On another computer with CFD Workbench 0.9.0, turn on 'Accept runs from my other computers', then pair it here."*
- **Loading:** *"Looking for computers…"* for up to 5 s, then the list.
- **Discovery blocked:** see 1.3.
- **Pair…** opens a field for the code shown on the worker, with the text *"Find this code on the other computer under Settings → Accept runs → Pair."*

On the worker: one switch, **Accept runs from my other computers**. Under it:
- the paired controllers, each with **Forget**;
- **Pair a controller**, which shows the code and a 2-minute countdown;
- **Pause** (finish the current run, take no new ones);
- the current job, if any.

### 6.2 A run on a peer

| Moment | What the run view says |
|---|---|
| Choosing | **Run on:** This computer · Workshop laptop (x64) · Any free computer |
| Sending | *Sending the case to Workshop laptop… 4.6 MB* |
| Running | *Running on Workshop laptop (x64) · Solving · iteration 840 / 2000 · Cl 0.512 · Cd 0.0184 · updated 2 s ago* |
| Connection lost | *Running on Workshop laptop. Connection lost 3 min ago; the run continues there. Reconnecting…* |
| Controller was asleep | *Reconnected. The run went on while this computer slept: iteration 1 610.* |
| Fetching results | *Bringing results back… 38 MB of 52 MB* |
| Done | *Solved on Workshop laptop (x64 · OpenFOAM v2512 _bd2b6720 · app 0.9.0) in 1 h 52 min.* The run details show the execution record. |
| Worker restarted | *Workshop laptop restarted during the solve. A checkpoint at iteration 1 200 is there.* **Resume on Workshop laptop** · **Run again here** |
| Not yet compared | A note on the result: *First run on an x64 computer — not yet compared with this computer's results.* |

No mockup is included. One can go under `docs/mockups/` at the `/ui-design` stage, which renders the hard states above.

## 7. Failure modes and instrumentation

### 7.1 Failure modes

| Failure | Detection | Behaviour |
|---|---|---|
| Worker unreachable at dispatch | TLS connect fails, or no `Hello` in 10 s. | The queue tries the next compatible worker. The panel shows "Not seen since". |
| Network drops mid-solve | Heartbeat missing for 90 s. | Reconnect with back-off. The run continues on the worker (3.4). |
| Controller sleeps or quits | — | The job runs detached. On wake or relaunch, the journal re-attaches. |
| Worker sleeps anyway | No heartbeats, then the same `seq` continues later. | Shown as "not responding". No action is needed. |
| Worker reboots mid-solve | Job store says `Interrupted` on restart. | Resume from the worker's checkpoint, or run again. |
| Worker updates app mid-job | The new version refuses unknown jobs from the old one. | `assume:` an update stops a running worker. The update flow should wait for the job (open question). |
| Disk fills during the solve | The solver fails. | `CFD-SOLVE-FAILED`, recorded on the controller as today. |
| Result hash mismatch | BLAKE3 check after fetch. | Re-fetch once, then `P2P-BUNDLE-HASH`, and the run fails closed (no harvest from bad bytes). |
| Two controllers want one worker | The second gets `P2P-BUSY`. | That controller's queue tries elsewhere or waits. |
| Clocks differ between laptops | — | Leases use durations measured on each side, never wall-clock comparisons. |

### 7.2 Measured by default

These are emitted on the normal path through `session.RecordCfdEvent` with `CfdTelemetry` (`CfdRunRecords.cs:213-235`, zero PII), with no flag. New fields: `PeerArch`, `PeerFp8`, `QueueWaitMs`, `UploadBytes`, `UploadMs`, `FetchBytes`, `FetchMs`, `Reconnects`, `MaxProgressGapMs`.

| Question an operator asks | Event | Emitting source |
|---|---|---|
| How long did the case take to reach the worker? | `p2p.submit` (upload bytes, ms, blobs skipped) | `RemoteCfdRunSubstrate.StageCaseAsync` |
| How long did it wait for a free worker? | `p2p.queue` (queue wait ms) | controller queue |
| How long did mesh and solve take, there? | existing `mesh.generate` and `solver.process`, plus `PeerArch` | pipeline, from `StepResult` (measured on the worker) |
| How stale was the live view? | `p2p.stream` (frames, reconnects, max gap ms) | remote substrate |
| How long did results take to come back? | `p2p.fetch` (bytes, ms, retries) | remote substrate |
| How often does it fail, and why? | `p2p.failure` (code from 3.3) | every refusal or transport failure |
| Which peers were seen and compatible? | `p2p.discover` (seen, compatible, blocked reason) | `PeerDirectory` |
| Did pairing work? | `p2p.pair` (outcome code; never the code itself) | pairing flow |

The worker logs the same timings locally for its own jobs. A measure that is missing is recorded as "not recorded", never as 0.

## 8. Phasing

**Slice 0: facts first, no network (prerequisite).**
- Define the product version (`major.minor.patch+commit`) and show it in the CLI `--version` and in About.
- Add `Execution` provenance to local runs.
- Settle the distro name for x64 hosts.
- On one x64 laptop, install the x64 OpenFOAM package (confirms the banner `assume:`). Run the 2D section case and one wing case there and here. Record ΔCl, ΔCd, Δy+ and the mesh counts. Measure the harvest-set size.
- **Exit:** the numbers exist in a `docs/proof/` note, and the equivalence rule of 4.3 is confirmed or changed by them.

**Slice 1: the smallest useful offload (CLI only).**
- `cfd-workbench worker serve`; manual `host:port`; pairing by code; mutual TLS with pins.
- One job at a time: stage, mesh and solve through `RemoteCfdRunSubstrate`.
- `Progress` (state, iteration, Cl, Cd); cancel; fetch the harvest set; the record in the controller's ledger with `Execution`.
- `cfd-run run --on host:port`.
- The firewall rule and the `P2P-NOT-LAN` check.
- **Exit:** a wing run from the ARM64 laptop solved on an x64 worker is recorded on the controller. It agrees with the local reference by the 4.3 rule. Cancel leaves no orphans on the worker, and the telemetry rows in 7.2 exist.

**Slice 2: the Desktop and resilience.**
- mDNS discovery and the Peers panel; "Run on" in the Run area and in `/solve confirm --on`.
- Mirror-based live view for the in-situ monitor.
- Reconnect and detached runs; the dispatch journal and relaunch re-attach.
- Worker retention markers and `Release`.

**Slice 3: several workers.**
- The controller queue dispatches sweep points across idle workers.
- Resume on the worker from its checkpoint.
- On-demand fetch of heavy fields for the 3D view.
- A Desktop "accept runs" switch on the worker.
- The reference-pair qualification flow.

**Later, only if a measurement asks for it:** split mesh and solve (3B); a PAKE for pairing; a cross-subnet mode; a result cache shared by run key across paired peers.

## 9. Risks

- **Pairing is security-critical code.** A mistake there exposes the worker. Mitigation: platform TLS and hashes only, a Security & Identity Architect review, and tests that try a wrong code, a wrong key and a replayed secret.
- **Exact version equality** makes upgrades all-or-nothing across laptops. That is accepted for correctness. The panel makes the mismatch obvious.
- **The equivalence band could be too tight.** If x64 and ARM64 differ by more than the band, slice 0 shows it before anything is built. The rule then changes, with evidence, or architectures stay separated.
- **Wi-Fi throughput** may make the harvest fetch slow if the harvest set is larger than assumed. Slice 0 measures it.
- **Scope pressure.** This touches the pipeline seam, persistence, the CLI, Desktop and security. The slices keep each step provable on its own.

## Open questions for /specify

1. **Product version.** What is the version string, and is exact equality (commit included) the rule, or is equal `major.minor.patch` enough when release builds are reproducible?
2. **Distro name on x64.** Should the default distro be architecture-neutral (`cfdw-openfoam2512`) or per architecture? What migrates the existing `cfdw-openfoam2512-arm64`?
3. **Banner build per architecture.** If the x64 and arm64 packages print different builds, does the backend pin become per-architecture, and does the run key then differ by architecture?
4. **Equivalence rule.** Is "difference within each run's own convergence band" the right definition of agreeing results? What y+ tolerance applies, and which case serves as the reference pair? (CFD Numerical Verification Expert.)
5. **Where does `Execution` live:** a sealed optional field on the run record, or a separate append-only fact keyed by `runId`? (Data & Persistence Architect.)
6. **Pairing method.** Fingerprint-plus-secret code (recommended), PAKE (SPAKE2 or CPace, if a vetted .NET implementation exists), or numeric comparison? (Security & Identity Architect, hard veto.)
7. **Windows 10.** Is Windows 10 a target? It has no TLS 1.3 in Schannel.
8. **Domain-joined office laptops.** Should the firewall rule also cover the Domain profile?
9. **Worker form.** Is a headless `worker serve` acceptable for slice 1, or must the worker be the Desktop app from the start?
10. **Dispatch policy.** Is "any free computer" allowed to choose a computer of another architecture before that architecture is qualified?
11. **Detached hold.** Is 24 h the right time before a worker cancels a job whose controller never came back? Is one week the right time before an unreleased job's files go?
12. **App updates.** Should an app update wait for a running job, or refuse to start until the job ends?
13. **Port and service name.** Should `_cfdw-solver` be registered with IANA, and is 50515 the default port?
14. **Cross-subnet.** Is a second subnet (for example a wired office VLAN) in scope, or is it strictly "same subnet"?

## Handoff

`/specify` after you choose to turn this into requirements. Convene the Security & Identity Architect (pairing, mTLS, STRIDE), the Distributed Systems Architect (leases, idempotency, detached runs), the Data & Persistence Architect (`Execution`, dispatch journal), the CFD Numerical Verification Expert (4.3), and UX & Accessibility for the Peers panel. Slice 0 can start before `/specify`, because it builds nothing on the network.

## Sources

- RFC 6762, Multicast DNS — https://www.rfc-editor.org/rfc/rfc6762
- RFC 6763, DNS-Based Service Discovery (§6.2 TXT size, §6.4 key length, §7 service names; read this session) — https://www.rfc-editor.org/rfc/rfc6763
- RFC 6335, Service Name and Port Number procedures — https://www.rfc-editor.org/rfc/rfc6335
- RFC 9382, SPAKE2 (Informational, September 2023; read this session) — https://www.rfc-editor.org/rfc/rfc9382
- RFC 8446, TLS 1.3 — https://www.rfc-editor.org/rfc/rfc8446
- Microsoft Learn, `DnsServiceRegister` (Windows 10+, `dnsapi.dll`; read this session) — https://learn.microsoft.com/en-us/windows/win32/api/windns/nf-windns-dnsserviceregister
- Microsoft Learn, TLS best practices with .NET (TLS 1.3 from Windows 11 and Server 2022 through Schannel) — https://learn.microsoft.com/en-us/dotnet/framework/network-programming/tls
- Microsoft Learn, Protocols in TLS/SSL (Schannel SSP) — https://learn.microsoft.com/en-us/windows/win32/secauthn/protocols-in-tls-ssl--schannel-ssp-
- Repository files as cited inline (branch `proposal/p2p-offload` at `44ad522d`; main `9d769dfb` for the absent plan runner).

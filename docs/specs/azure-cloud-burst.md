---
id: spec-azure-cloud-burst
title: "Spec: Azure ephemeral validation VMs, remote-desktop smoke-test workstations, and in-app OpenFOAM cloud burst"
type: spec
status: draft
owner: "@opus-coord-8w"
phase: "specification: last fix round (Ruling 386) done; delta read pending"
tags: [spec, azure, cloud-burst, openfoam, wsl2, rdp, bastion, batch, security, cost-control]
links:
  - { to: proposal-azure-ephemeral-validation-and-cloud-burst, rel: refines }
  - { to: spec-p2p-solver-offload, rel: relates-to }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
  - { to: coordination-second-machine-gpu, rel: relates-to }
  - { to: design-language, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-06-29"
summary: >-
  Three-layer specification of three Azure capabilities that use the person's own subscription and store no secret in
  the repository: (1) a command that runs the validation suites on a short-lived Azure VM, (2) a command that sets up a
  Windows 11 remote-desktop workstation, and (3) 3D OpenFOAM ESI v2512 solves and speed sweeps on Azure from inside the
  app. Every increment has consent before spend, a spend limit, a time limit, teardown that never reports a false
  success, and named roles. Cloud results stay marked as not yet compared until a named check passes.
---

# Spec: Azure ephemeral validation VMs, remote-desktop workstations, and in-app OpenFOAM cloud burst

## Open items - this document is a draft

**No design slice, no build and no change of status happens while this block stands.**

Rows are in the words of the lens that raised them (Ruling 387). Line numbers are those of the two documents of this pair as committed with this block; the reads were made at `a9f8b246`, where each number is lower by 22. `spec` is `docs/specs/azure-cloud-burst.md` and `architecture` is `docs/architecture/azure-cloud-burst.md`.

### Must be cleared before any UI build

| Lens | Lines | Item and fix |
|---|---|---|
| UX and Accessibility (Part C: states and tokens) | spec:711, 712, 719, 720, 721, 722 (with 447, 587-588, 652, 675, 708-711) | **Part C is cleared before any UI build.** (1) spec:711, 722 (447, 587-588): Spot paths drawn that AC-7.12 makes unreachable in v1 (mark "not in v1"). (2) spec:722: Run status has no phases and lacks one state per F4 exit (upload lost, sign-in expired mid-run, failed point, AZ-BUNDLE-HASH, AZ-IMAGE-DIGEST, deleted after 7 days, live view stopped, partly finished, nothing recorded; no Azure state for the finish-time line; no stale or typed-rate state for the cost line). (3) spec:720: Consent lacks price loading, recalculating after Change, typed-rate marker, the pre-flight check with its three refusals, the sum of live runs, the comparison-check variant. (4) spec:721: Azure row lacks signed out, run live, cannot reach Azure, the wider-rights sentence, removing, and the Sign out and Remove dialogs have no row. (5) spec:719: First-use steps lack waiting for sign-in, no subscription found, rollback after failed Create, Cost alert not set. (6) spec:712: the "dark- token of the same name" rule does not resolve in DESIGN.md (it has dark-soft and dark-line and no dark-focus-ring). **Follow-up:** spec:652, 675: "Highest cost" and "limit $10.00" beside a running cost read as a bound and a live stop (add "estimate"; drop "limit" from run status). **Follow-up:** spec:708-711: no spacing or ink token named. |

### Conditions on the design slice

| Lens | Lines | Item and fix |
|---|---|---|
| Security and Identity (Major) | architecture:216 | "Outbound to the run storage only" has no request-level criterion. Fix: one clause in AC-6.7 before the design slice. |
| Data and Persistence (Major, Inferred) | architecture:277 | No store is named for the (job id, point) mark; a stop between the run row and the journal end line records twice. Fix: the run row carries both. |
| Test Architect | both documents | Veto: not cleared for either pair (Azure has traced criteria but no red run and no Proof Pack, due at build; foil has F-R1). Reading, by Ruling 388: for Azure this row is a condition on the **exit** of the build and not on its start. It does not hold the block once the other rows are cleared, and the build is not done without the red runs and the Proof Pack. The veto is recorded, not cleared; if the Test Architect refuses this reading, its veto binds. |

---

- **Status:** Draft. The first non-author read (2026-12-29) blocked it. Two fix rounds followed: Ruling 382 D4, and Ruling 386, the last. It is not accepted while a criterion rests on a spike that has not run.
- **Tier (cost of error):** T1. It crosses a public cloud trust boundary, runs code remotely and spends the user's money.
- **Author / date:** first draft: track XS r2 (`xs-r2`), 2026-12-29. Both fix rounds: track `xs-r2-fix` (Claude Opus 5.6), 2026-12-29.
- **Related:** [Azure proposal](../proposals/azure-ephemeral-validation-and-cloud-burst.md) · [Offload to my other computers](p2p-solver-offload.md) (Ruling 339) · [ADR-0014](../adr/0014-openfoam-wsl2-windows-nvidia.md) · [Studio spec](cli-centric-cfd-studio.md) · [Second machine](../coordination/second-machine-gpu.md) · [Design language](../../DESIGN.md) · [Architecture](../architecture/azure-cloud-burst.md).

**Confidence labels.** `Verified`: the author opened the cited line at commit `74e20f75`, or the cited page on the date given. `Inferred`: reasoned from verified facts, not measured. `Flagged`: unknown, unmeasured or in conflict between sources; where the design rests on it, a spike is named. Every Verified claim is one row of the evidence register at the end of Part A, and the text refers to it by id (`AZ-E1`).

---

## Part A — Functional specification

*What the product must do and why. Owner: Product Strategist.*

### Problem

One person works from one ARM64 Windows laptop. Three things are out of reach there:

1. **Checks on other hardware.** Hosted runners skip the Desktop suite, because it needs a real display (AZ-E1). Nothing automated checks the guided solver setup on a clean x64 computer, or a discrete NVIDIA GPU.
2. **An interactive x64 computer while away.** The x64 GPU laptop is a second machine in another place (AZ-E2).
3. **Time for 3D solves.** One wing solve takes 1 h 36 min to 1 h 55 min on 16 cores (AZ-E3). A sweep of several speeds holds the laptop for a working day. The offload spec covers computers on the same local network only, so it does not help away from home.

**The need, free of any solution:** get x64, GPU and high-core capacity on demand in the person's own cloud account, with no stored secret, consent before spend, a limit on spend, a teardown that tells the truth, and no mixing of cloud and local numbers.

**Strength of the evidence:** `[Flagged]`. The only evidence is one request, recorded in the continuation plan (AZ-E4). Nobody measured how often a person travels, how many sweeps they run, or what they would pay.

### Target users

- **Primary: a solo designer who also maintains this product.** Pays for their own subscription. Is not an Azure network engineer.
- **Secondary: a contributor who runs the cross-platform checks** and brings the proof back into a public repository.

No persona and no quote in this spec is evidence. Examples of values (a price, a subscription name) are illustrations.

### Core scenario

1. **Validation VM (Increment 1).** The person asks which regions can run a hardware profile and what it costs. They confirm a spend limit. The tool uploads the committed source, runs the suites, cleans the logs of names and paths, saves the proof, and deletes what it made.
2. **Workstation (Increment 2).** The person sets up a Windows 11 computer in Azure, signs in to it by remote desktop with their Microsoft Entra account, works, and pauses it. After a pause nothing bills by the hour.
3. **Solve on Azure (Increment 3).** In Studio the person types `/solve`. One setup question asks where the run should go. They pick Azure, see what leaves the computer, the highest cost and the time limit, and confirm. They close the lid. Later the results are there, marked as not yet compared with this computer.

### Decided scope (Ruling 382 D4)

| Id | Decision |
|---|---|
| AZ-D1 | Planning order: Increments 1 and 2, then 3. The human may invert it when Azure is funded (Ruling 382 D4). |
| AZ-D2 | The default compute is **Dedicated**. Spot is an option. It becomes the default only by a ruling, after `SPIKE-AZ-BATCH-SPOT` has run and resume is live on the local product path (Ruling 382 D4). |
| AZ-D3 | Increment 3 v1 is Batch OpenFOAM and the speed sweep. Cloud streaming of the Live GPU tier is deferred (Ruling 382 D4). |

### In scope / Out of scope

**In scope**

- **Increment 1:** `tools/azure/cfdw-azure-test.py`, for three hardware profiles: `win-x64-wsl2`, `win-x64-gpu`, `linux-hpc-cfd`.
- **Increment 2:** `tools/azure/cfdw-azure-workstation.py`, a Windows 11 x64 workstation with an optional private Linux OpenFOAM computer beside it.
- **Increment 3:** single solves and speed sweeps with OpenFOAM ESI v2512 on Azure Batch, behind the existing run substrate (AZ-E5).
- A shared read-only query of capacity, quota and public prices.

**Out of scope**

- A hosted service, a shared subscription, or an Azure Functions layer. Functions cannot host the solver: the Consumption plan stops at 10 minutes (AZ-E6). A middle layer adds a thing to patch and no security gain for a person's own subscription.
- Local analysis (`/analyze`) in the cloud. It takes well under a second locally, less than a round trip plus start-up `[Inferred]`.
- Cloud streaming of the Live GPU tier (AZ-D3).
- Copying assistant provider keys to Azure. They stay in the Windows credential store (AZ-E7).
- Any solver but OpenFOAM ESI v2512. SU2 stays refused (AZ-E8).
- Creating Azure resources in CI or in a test. Every automated test runs on fakes.
- **A saved project file as a test input.** Increments 1 and 2 have no option to upload one. The upload is the committed source tree and nothing else.
- An accessibility work programme, by the human's direction (AZ-E9). No existing property is removed.

### A1. Who may do what: principals, roles and scopes

Azure has two moments: a **setup**, done once by a person with high rights, and **daily use** with narrow rights. The tools create no role assignment outside setup. Everything lives in three resource groups made at setup. Role names are from the built-in list, except two that their own pages name: the Compute Recommendations Role (AZ-E11) and the Azure Batch Service Orchestration Role (AZ-E14). That each row is *enough* is `[Inferred]` until `SPIKE-AZ-RBAC` runs one full cycle with only these roles and sees a 403 for a call outside the group.

| Increment | Principal | Role | Scope | Why |
|---|---|---|---|---|
| Setup, all | the person, once | Owner; or Contributor with Role Based Access Control Administrator | subscription | create the groups, the role assignments and the budget. Contributor alone cannot assign roles (AZ-E10) |
| 1, 2, 3 daily | the person | custom role *CFDW capacity reader*: read SKUs, usages, the subscription name and role assignments | subscription | ask for capacity and quota; see its own rights (AC-6.6). No write |
| 1, 2, 3 daily, Spot only | the person | Compute Recommendations Role | subscription | Spot placement score (AZ-E11) |
| 1 daily | the person | Contributor; Storage Blob Data Contributor; Storage Blob Delegator | group `rg-cfdw-validation` | create and delete the VM and its storage; sign a link for one blob |
| 1 | the VM | none | none | it holds no identity; it gets links to single blobs |
| 2 daily | the person | Contributor; Virtual Machine Administrator Login | group `rg-cfdw-workstation` | start, pause, delete; sign in with Microsoft Entra ID |
| 2 | the VM | system-assigned identity with no role assignment | none | needed by the sign-in extension only (AZ-E12) |
| 3 daily | the person | Azure Batch Job Submitter | the Batch account | submit and cancel jobs; read the pool and not change it (AZ-E13). The pool returns to zero by its formula |
| 3 daily | the person | Storage Blob Data Contributor | the run storage account | put a case, read a result, delete both |
| 3 | the Batch nodes, one user-assigned identity | Storage Blob Data Reader | containers `case` and `image` | read the case and the solver image |
| 3 | the same identity | Storage Blob Data Contributor | container `out` | write logs, checkpoints and results |
| 3, Spot only | Microsoft Azure Batch service principal; the person at setup | Azure Batch Service Orchestration Role; Key Vault Secrets Officer | subscription; one Key Vault | user-subscription allocation needs both (AZ-E14). Whether Spot needs that mode is `[Flagged]` (`SPIKE-AZ-BATCH-SPOT`): the Spot page does not say so, and the quota page gives Spot a core quota in the default mode (AZ-E38). Not created in v1, because the default is Dedicated |

**The limits of this table hold only for an account that has nothing more.** Azure adds up the rights of all assignments. The person who made the setup is often Owner of the subscription, and then the daily rows limit nothing. So setup recommends a second account for daily use that holds the daily rows only. At each start the app reads its own role assignments on the subscription. If it finds a wider one, it says: *This account has more rights than Azure runs need. The limits on a stolen sign-in do not apply.* The management token reaches every subscription that the account can reach.

**Client registration (AZ-Q1, Ruling 386).** The person registers the client in their own tenant. Rules: a single tenant, with a tenant-specific authority; the desktop platform with the redirect `http://localhost`; public client flows off; no secret; and never the client id of a Microsoft first-party application. Sign-in uses a public client with a client id, a loopback redirect address and no secret. A client id is not a secret. It is never committed; setup asks for it once and stores it beside the token cache. The tokens asked for are one for each service: `https://management.azure.com/.default`, `https://storage.azure.com/.default` and `https://batch.core.windows.net/.default`. The Batch resource name is documented (AZ-E15); the other two are `[Inferred]`, checked by `SPIKE-AZ-RBAC`.

### A2. What leaves the computer

| Increment | May leave | Must never leave |
|---|---|---|
| Setup, all | the e-mail address for the cost alert, to Azure; resource tags that hold the tool's name, the increment and the expiry time only | any other personal value in a tag or a resource name |
| 1 | the committed source tree (`git archive` of one commit, no history); the id of one suite from a fixed list; Azure sign-in tokens to Azure | `.git` history, any saved project, provider keys, home paths, account names, computer names |
| 2 | region, size, shutdown time; the committed source tree if asked for; the remote-desktop session | the same, and any password on a command line |
| 3 | the wing geometry with its name field replaced by the run key; the typed run settings; Azure tokens to Azure | the project file, edit history, **rider notes**, provider keys, local paths, computer names |

**Retention, place, transport and deletion**

- **Place.** Data stays in the one region that the person confirmed. Storage is locally redundant (LRS), so no copy goes to another region. A ranking of regions only suggests. A change of region needs a new confirmation.
- **Transport.** TLS 1.2 or later. Storage accounts are created with a minimum of TLS 1.2, which is what the vendor recommends, and 1.3 cannot be enforced there (AZ-E16).
- **Case, checkpoint and result blobs (Increment 3).** The app deletes all blobs of a run as soon as the result is verified and recorded here. If the app does not come back, a storage rule deletes them 7 days after the last write (provisional). A new rule can take up to a day to start (AZ-E17), so setup makes it before the first run. Blob soft delete and versioning are off, so a deleted blob is gone and not kept for a recovery period (AZ-E18).
- **Validation blobs (Increment 1).** They go with the storage account at teardown.
- **Access.** No anonymous access. No account keys.

### A3. Consent before spend

1. Before a billable resource is created, the tool or the app shows on **one** screen: the subscription, the region, the computer type, the price per hour, the number of computers, the time limit, the highest cost, what is left billing when idle, and what leaves the computer.
2. The price comes from the public price service, which needs no sign-in (AZ-E19).
3. No request that creates spend is sent without the person's own act: typing `yes`, `--approve-spend-usd N` with N at or above the highest cost, or **Confirm and run**.
4. **If the price service does not answer,** the person may type an hourly rate. The gate then uses rate × computers × time limit. With no typed rate, nothing is created.
5. The equivalence check of A6 is billable. It has its own consent screen.

### A4. Limits on spend, and what they do not stop

1. **Before the start:** a request whose highest cost passes the limit is refused. Limits: $5 for a validation run, $15 a day for a workstation, $10 for a solve or a sweep. The three numbers are provisional and the person may change them. There is no "unlimited". The highest cost already counts every computer for the whole time limit, so a run reaches its time limit before it reaches the spend limit. The cost shown during a run is an estimate from the price at consent, not an invoice.
2. **Time and count:** Increment 1 has a time limit of 120 minutes by default and 360 at most. Increment 3 has at most 4 computers by default and 12 at most, a limit of 4 hours for each point, and goes back to zero computers within 15 minutes after the last task.
3. **In Azure:** each VM of Increments 1 and 2 has a daily shutdown schedule of its own, which is meant to work when the laptop is off `[Inferred]`; AC-3.5 shows it live.
4. **On this computer:** a ledger of what was created, checked at each start.
5. **Two runs at once:** the highest costs of all live runs are added. A new run that takes the sum past the limit is refused.

**What the limits do not stop.** They bind this client only. A person who steals the refresh token can use the person's daily roles from another program, and can spend up to the quota of the subscription. Reducing the harm:

- for a daily account that holds nothing above the daily rows of A1, the roles stop at the three groups, so a stolen token cannot create groups or assign roles. For an Owner account this does not hold;
- setup recommends a subscription used for nothing else, with quota only for the sizes used. **Quota is the ceiling that Azure itself holds** `[Inferred]`: the subscription's quota for VMs, and the Batch account's own core quotas for nodes (AZ-E38);
- setup creates a **budget with an email alert** at 50, 80 and 100 % of a monthly amount. An alert does not stop spend, and cost data arrives late, by about a day (AZ-E20);
- **sign-out** removes the local token cache. It does not cancel a copy that somebody else holds. The sign-out screen says so and links to the page that revokes all sessions. An access token that is already out can stay usable until it expires, by default one hour after its issue (AZ-E21).

### A5. Interruption, lost network, failed teardown

- **One count of interruptions, for Spot only.** A point may be interrupted **twice** and goes on by itself each time from its last saved step. The **third** interruption stops it. So there are at most three attempts. The solve wrapper keeps the count in `out/attempts.json` and refuses a fourth attempt. It does not use the Batch retry number, because Batch requeues an interrupted task by itself (AZ-E22), and whether that counts as a retry is `[Flagged]` (`SPIKE-AZ-BATCH-SPOT`). After the third, the state is *Stopped after three interruptions*, the last checkpoint is kept, and moving to Dedicated needs new consent.
- **Resume** rests on the resume gate (AZ-E23). Resume does not run on the local product path today (Ruling 379, FR-197). Until it does, an interrupted point starts again, and the Spot option stays absent.
- **Validation VM interrupted:** the tool collects the logs that exist, deletes the VM and ends with `AZ-SPOT-EVICTED`. It never moves to a dearer computer by itself.
- **Laptop asleep, closed or offline:** the work in Azure goes on. The nodes use their own identity, so an expired sign-in on the laptop does not stop them. On return the app reads its journal, asks for a sign-in if needed, and collects each point once.
- **Teardown** tries three times in 60 seconds. If the result is not confirmed as gone, the tool says `AZ-TEARDOWN-INCOMPLETE`, never success. It keeps the entry in the ledger and shows it at each start until a read answers 404 for each resource, the sign that Azure itself uses (AZ-E24).

### A6. Cloud and local numbers (Ruling 339 OQ-5, Ruling 349)

- Each cloud run stores where it ran: provider, computer type, processor, image digest, solver build, digest and platform of the node program, rank count and app version. This is the **set**. The status *not yet compared*, *compared* or *differs* is not stored on the run; it is derived from the set and the comparison registry when it is shown.
- **The check:** the pinned 2D section case and one pinned 3D wing point run on this computer and on the Azure type. Both must be Completed with the criterion met, both must pass the mesh gate, and cell, point and face counts must be equal.
- **The bands are provisional and not ruled:** |ΔCl| ≤ 0.001, |ΔCd| ≤ 0.0002, |Δ y+ p95| ≤ 5 %. The first two are today's default half-band caps (AZ-E25). The offload spec calls this rule a starting candidate that may be too tight (AZ-E26). The CFD Numerical Verification lens rules the bands with the first cloud run.
- **Until a check passes** for the exact set (computer type, processor, image digest, node program digest, app version), every view shows *Not yet compared with results from Azure x64 computers*, the wording of the offload spec with Azure as the source.

### User stories and acceptance criteria

Every criterion runs on fakes of Azure (a local HTTP server) unless it says **live**. The shapes of its answers are written from the vendor's reference and are `[Inferred]`: without an account nothing could be recorded. A live criterion is handed back with the Azure account.

#### Increment 1, validation VM

**US-1. As a contributor, I want to see where a profile can run and what it costs before I create anything.**

- **AC-1.1** **Given** a valid sign-in and profile `linux-hpc-cfd` **When** `probe` runs **Then** it prints region, computer type, free quota and price per hour in a ranked table, the fake Azure has received only read requests and the placement query, and the exit code is 0.
- **AC-1.2** **Given** no free quota in any candidate region **When** `probe` runs **Then** it exits non-zero with `AZ-QUOTA-EXHAUSTED` and names the family and the region to ask quota for.
- **AC-1.3 (refusal)** **Given** profile `win-x64-wsl2` with `--sku Standard_NV12ads_A10_v5` or `--sku Standard_NC8as_T4_v3` **When** `probe` or `run` starts **Then** it exits with `AZ-SKU-NO-NESTED-VIRT` before the sign-in, and the fake Azure has received **no** request. The two families do not support nested virtualization (AZ-E27, AZ-E28).

- **AC-1.4 (refusal)** **Given** a subscription where `setup` has not run **When** `run` or `up` starts **Then** it exits with `AZ-SETUP-MISSING` and creates nothing. **Given** `setup` run by a person who may not assign roles **Then** it exits with `AZ-RBAC-INSUFFICIENT`, names the role of A1, and leaves nothing behind.

**US-2. As a contributor, I want a suite to run on a clean computer after my consent and to get a proof with no private names.**

- **AC-2.1 (refusal)** **Given** a highest cost of $4.00 **When** `run --approve-spend-usd 3.99` starts without a terminal **Then** it exits with `AZ-CONSENT-REQUIRED` and nothing is created. With `4.00` it goes on.
- **AC-2.2 (refusal, constant command)** **Given** suite id `core; shutdown /s` **When** `run` starts **Then** it exits with `AZ-REQUEST-INVALID` and nothing is created. **Given** a valid run **Then** the script text sent to the VM is byte-equal to the committed script, and its only parameter matches `^[A-Za-z0-9+/=]+$`.
- **AC-2.3** **Given** a run **When** the storage account is created **Then** the request has anonymous access off, shared key off, HTTPS only, minimum TLS 1.2, soft delete off, locally redundant storage, and the region that was confirmed; and no create request names another region.
- **AC-2.4** **Given** a time limit of 120 minutes **When** links to blobs are signed **Then** each link names one blob, with the rights and lifetime of the table in the architecture: 15 minutes for the upload, 60 minutes for the read of the source, 135 minutes (limit + 15) for the two log blobs.
- **AC-2.5** **Given** a VM request **When** it is sent **Then** it has no public address, no inbound rule from the internet, Secure Boot on, a shutdown schedule at the end of the time limit, and an administrator password that appears in no log, no file and no argument list of a started process.
- **AC-2.6 (refusal)** **Given** a harvested log that still holds a Windows user path or a default computer name **When** the name check runs **Then** nothing is copied to `docs/proof/`, the exit code is that of `AZ-HARVEST-PII-BLOCKED`, and the file stays in the git-ignored quarantine folder.

**US-3. As a person who pays, I want nothing left billing.**

- **AC-3.1** **Given** a suite that fails, or a VM that is interrupted **When** the runner ends **Then** the logs that exist are collected and the fake inventory of the group holds zero resources.
- **AC-3.2** **Given** a delete that fails three times **When** the runner ends **Then** it exits with `AZ-TEARDOWN-INCOMPLETE`, writes the ledger entry, and every later command prints the entry and the cleanup command until the inventory is empty.
- **AC-3.3** **Given** a ledger entry past its time limit **When** any command starts **Then** it deletes that resource first or repeats `AZ-TEARDOWN-INCOMPLETE`.
- **AC-3.4** **Given** the price service answers 503 **When** `run` starts **Then** nothing is created unless the person typed a rate and rate × computers × time limit is at or under the spend limit. With rate $2.50, one computer, 2 hours and a limit of $5.00 it goes on; with $2.51 it is refused with `AZ-SPEND-CAP-EXCEEDED`.
- **AC-3.5 (live)** **Given** a VM whose laptop is offline **When** the shutdown time passes **Then** Azure reports the VM as deallocated within 15 minutes.

#### Increment 2, workstation

**Open precondition:** Windows 11 on an Azure VM needs a qualifying licence for each person for production use, with another route for development and testing (AZ-E29). The person must confirm that they hold one. This is handed back with Azure. Increment 2 is not accepted before that.

**US-4. As a designer away from home, I want an x64 computer with a GPU, with no remote-desktop port open to the internet.**

- **AC-4.1** **Given** `up --sku auto-gpu` and consent that covers the VM and Bastion **When** it completes **Then** the VM has no public address, sign-in by Microsoft Entra ID is on, the shutdown schedule is set, and Secure Boot is on.
- **AC-4.2 (refusal)** **Given** `--access jit-ip` with any range wider than `/32` **When** `up` starts **Then** it exits with `AZ-NSG-OPEN-RDP-REFUSED` before any request.
- **AC-4.3** **Given** any access mode **When** `up`, `connect` and `hibernate` have run **Then** no started process had a password, a token or a signed link among its arguments, and a read of the Windows credential store for the workstation's target name finds nothing. The tool creates a random administrator password of 32 characters in memory, sends it once and drops it. Nobody signs in with it.
- **AC-4.4** **Given** `--with-openfoam-sidecar` **When** `up` completes **Then** the Linux computer has no public address, takes remote connections from the workstation's subnet only, and has its own shutdown schedule.
- **AC-4.5 (spike)** **Given** profile `win-x64-wsl2` with Secure Boot on **When** WSL2 is installed **Then** a Linux command runs in it. This rests on `SPIKE-AZ-NESTED-TL` and Increment 1 has the same dependency. **If the spike fails and no ruling follows,** `win-x64-wsl2` is refused with `AZ-SKU-NO-NESTED-VIRT` and is never created with the Standard security type; `linux-hpc-cfd` and the sidecar carry OpenFOAM (Ruling 386).

**US-5. As a person who pays, I want a pause to stop every hourly charge except storage.**

- **AC-5.1** **Given** a running workstation with Bastion Standard and a sidecar **When** `hibernate` ends with success **Then** the fake inventory shows **zero running VMs, zero Bastion hosts and zero public addresses**, and the output lists each disk that still bills. Bastion bills from its creation until it is deleted (AZ-E30), and a VM that is only stopped still bills (AZ-E31).
- **AC-5.2** **Given** a delete of the Bastion host that fails **When** `hibernate` ends **Then** it does not report success and writes a ledger entry.
- **AC-5.3** **Given** a paused workstation **When** `resume` runs **Then** it shows today's price and asks for consent again.
- **AC-5.4** **Given** `destroy` and a delete that fails **When** it ends **Then** it exits with `AZ-TEARDOWN-INCOMPLETE` and offers the same command again.

#### Increment 3, solves on Azure

**US-6. As a designer, I want to sign in without a stored secret, and to sign out for real.**

- **AC-6.1** **Given** a sign-in **When** it completes **Then** it used the authorization code flow with PKCE in the system browser; the token cache is one file encrypted for the Windows account in a private folder (AZ-E32); and a search of the project file, the settings and the logs finds no token.
- **AC-6.2** **Given** a signed-in app **When** the person signs out **Then** the cache file is gone, the next Azure action asks for a sign-in, and the screen says that other copies of the sign-in are not cancelled and links to the page that revokes sessions.
- **AC-6.3** **Given** setup **When** it completes **Then** the fake Azure holds one budget with alerts at 50, 80 and 100 %. If the budget is refused, setup says *Cost alert not set* and asks whether to go on.
- **AC-6.4 (refusal)** **Given** a refresh token that is no longer valid **When** a run starts **Then** it is refused with `AZ-AUTH-REQUIRED` before any upload.
- **AC-6.5 (refusal)** **Given** a missing role **When** a run starts **Then** it is refused with `AZ-RBAC-INSUFFICIENT` before any upload, and the text names the role and the scope from A1.
- **AC-6.6 (wider rights)** **Given** a fake Azure where the account is Owner of the subscription **When** the app starts **Then** the Azure row shows the sentence of A1 about wider rights. **Given** an account with the daily rows only **Then** the sentence is absent.
- **AC-6.7 (closed network)** **Given** setup of Increment 3 **When** its requests are sent **Then** the pool request has no public addresses, no inbound endpoint, the virtual network and the node identity; and the storage request has the values of AC-2.3.

**US-7. As a designer, I want to confirm a solve or a sweep on Azure and watch it.**

- **AC-7.1** **Given** a valid wing and three points **When** the consent screen opens **Then** it shows the items of A3 and **Confirm and run** stays disabled until the price is known or typed.
- **AC-7.2 (refusal)** **Given** a highest cost above the limit **When** the person confirms **Then** the run is refused with `AZ-SPEND-CAP-EXCEEDED` and no job exists.
- **AC-7.3** **Given** a fake Batch task that writes a residual sample to storage **When** the sample is written **Then** the run view shows it within 6 seconds.
- **AC-7.4 (live, rests on AZ-Q2)** **Given** a real run **When** it ends **Then** its receipt shows that the mesh was made on the node: no mesh file in the upload list, a mesh log from the node, the digest and the platform of the node program, and cell, point and face counts equal to those that this computer calculates from the same geometry. Equality is claimed in counts only (AZ-Q2).
- **AC-7.5 (refusal, constant command)** **Given** a case whose settings hold a value outside the typed schema, for example a point name `12kn;curl x` **When** the run starts **Then** it is refused with `AZ-REQUEST-INVALID` and no job exists. **Given** a valid run **Then** the task's command line equals the constant in the app.
- **AC-7.6 (the client decides)** **Given** a result bundle with a correct hash list, a node summary that says *converged* and a residual log that ends above the criterion **When** the client reads it **Then** the run is recorded as **not converged**, and the node's summary is not shown.
- **AC-7.7 (size limit)** **Given** a live log that grows past 8 MB **When** the client reads it **Then** it reads no more than 256 KB in one poll and 8 MB in one file, shows *Live view stopped at its size limit; the run goes on*, and the run continues. Both limits are provisional.
- **AC-7.8** **Given** setup of Increment 3 **When** the pool request is sent **Then** its scaling formula is equal to the constant in the app, with the cap as its maximum and a return to zero 15 minutes after the last task. **Live (`SPIKE-AZ-BATCH-NET`):** a real pool returns to zero as A4 says.
- **AC-7.9 (refusal)** **Given** a run set up for SU2 **When** it targets Azure **Then** it is refused with `CFD-BACKEND-UNSUPPORTED` before any request.
- **AC-7.10 (image)** **Given** a solver image whose digest is not the one built into the app or a node program whose digest is not, **When** a node starts **Then** no case is read, no task runs, and the run ends with `AZ-IMAGE-DIGEST`.
- **AC-7.11** **Given** the run target *Any free computer* **When** a run starts **Then** Azure is never chosen. Azure is chosen by name only.
- **AC-7.12 (default compute)** **Given** v1 **When** setup and a run send their requests **Then** they ask for Dedicated computers only and for zero Spot computers, and no screen offers *Can be interrupted, cheaper*.

**US-8. As a designer, I want failures to be safe and visible.**

- **AC-8.1** **Given** a Spot point interrupted for the **second** time **When** the node restarts **Then** the third attempt starts from the last checkpoint whose hash is right.
- **AC-8.2** **Given** a Spot point interrupted for the **third** time **When** Batch starts the task again **Then** the wrapper ends it at once, no solver step runs, and the state is *Stopped after three interruptions*. Both rest on `SPIKE-AZ-BATCH-SPOT`.
- **AC-8.3** **Given** the app was closed for two hours during a sweep **When** it opens **Then** each finished point is recorded exactly once.
- **AC-8.4 (refusal)** **Given** a file whose hash is wrong twice **When** the client checks it **Then** the point ends with `AZ-BUNDLE-HASH`, nothing is stored from it, and the person can collect it again or run the point again.
- **AC-8.5** **Given** one failed point of three **When** the sweep ends **Then** the two good points are recorded, the chart shows a gap at the failed speed and draws no line across it.
- **AC-8.6** **Given** a point that reaches its time limit **When** it stops **Then** the state is *Stopped at its time limit* and the finished points are kept.
- **AC-8.7** **Given** a run that is recorded here **When** the app has finished with it **Then** a list of the run's blobs in the fake storage is empty. **Given** setup of Increment 3 **When** the storage request is sent **Then** it carries one rule that deletes blobs in `case` and `out` 7 days after the last write. **Given** a run whose blobs are gone **Then** the app says *These results were deleted after 7 days*. **Live (`SPIKE-AZ-BATCH-NET`):** the rule deletes a blob.

**US-9. As a designer, I want cloud results kept apart until a check passes.**

- **AC-9.1** **Given** a converged Azure run with no passed check **When** any view shows it **Then** the not-yet-compared note is visible beside the numbers, and a chart does not join it to a local curve.
- **AC-9.2 (failing case)** **Given** two recorded runs of the reference case with a planted ΔCl of 0.0015 **When** the check runs **Then** the result is *differs* (`ComparedDiscrepancy`). With a planted ΔCl of 0.0009 and all else equal it is *compared* (`ComparedMatched`). It is also *differs* with, each alone, a planted ΔCd of 0.0003, a planted Δ y+ p95 of 6 %, or one cell more.
- **AC-9.3** **Given** a passed check for one image digest **When** a run uses another digest **Then** the note is back.

### Non-functional requirements

| Attribute | Requirement |
|---|---|
| Functional suitability | An Azure run uses the same mesh gate, completion check and flow-file size limit (AZ-E33) as a local run. The test is that the same recorded logs give the same verdict from both paths. |
| Performance | `probe` for 8 regions and 5 types ends in 15 s at p95 on the fake with 200 ms per answer (provisional). A live sample shows within 6 s (AC-7.3). With mesh on the node the upload is at most 1 MB `[Inferred]`. |
| Reliability | A closed app loses no finished point for 7 days (AC-8.3, AC-8.7). |
| Security | A1 roles only; no public address on a node or a VM unless `jit-ip` is chosen; AC-2.2, 2.4, 2.5, 4.3, 6.1, 6.6, 6.7, 7.5, 7.6, 7.10. |
| Usability | Consent fits on one screen. Every code in A7 has one action that goes on. |
| Compatibility | The tools and the app pass their fake-Azure suites on Windows x64 and on Windows ARM64 (AZ-E34), with the pinned Python and without Azure CLI, except native-client Bastion (see R3). |
| Maintainability | One new implementation of the run substrate. No second mesh gate, harvester or flow reader. |
| Portability | No Azure type in `CfdWorkbench.Core`. |
| Observability | Local events `az.probe`, `az.consent`, `az.provision`, `az.submit`, `az.interrupt`, `az.fetch`, `az.teardown`, `az.orphan` with duration, estimated cost and outcome. A missing value reads *Not recorded*. No token and no subscription id. |

### Dependencies and licences

| Item | Used by | Licence | Label |
|---|---|---|---|
| none beyond the Python standard library | Increments 1, 2 | | `[Inferred]`: PKCE with method S256, a check of the `state` value, a listener on the loopback address only, and the Windows data-protection call through `ctypes` |
| `Microsoft.Identity.Client` (MSAL) | Increment 3 sign-in | MIT | `[Inferred]` until the Spike Protocol runs (`SPIKE-AZ-SDK`) |
| `Azure.Storage.Blobs`, `Azure.Compute.Batch`, `Azure.ResourceManager` | Increment 3 | MIT | `[Inferred]`, same spike, on x64 and ARM64 |
| OpenFOAM ESI v2512 image | Increment 3 nodes | GPL | `[Inferred]`: the person's own setup downloads it from the publisher by digest; the project hosts no copy |
| Windows 11 client licence | Increment 2 | the person's own | open precondition (AZ-E29) |

### Boundary set

| Input or event | Outcome |
|---|---|
| Azure CLI absent | sign-in in the browser; every command but native-client Bastion works |
| two tenants, wrong subscription chosen | the consent screen names the subscription; nothing is created before consent |
| spend limit `0`, negative or not a number | refused, `AZ-REQUEST-INVALID` |
| highest cost equal to the limit | allowed |
| highest cost one cent above | refused, `AZ-SPEND-CAP-EXCEEDED` |
| time limit 360 minutes / 361 | allowed / refused |
| 12 computers / 13 | allowed / refused |
| price service 503, no typed rate | nothing is created |
| interruption before the first checkpoint | the next attempt starts from zero and counts as one of three |
| network lost during upload | upload starts again; no job exists yet |
| app killed after the submit and before the journal is complete | the journal entry is written before the submit; on return the app asks Batch for that job id: present means attach, absent means *not started* |
| two runs that together pass the limit | the second is refused |
| Azure lock on the group | `AZ-TEARDOWN-INCOMPLETE`; the text names the lock |
| result path with `..`, a drive letter, a link or a reparse point | the bundle is refused, `AZ-BUNDLE-PATH`; nothing is written outside the staging folder |
| flow file over the size limit | the flow file is refused; forces and residuals are kept |
| result older than 7 days | *These results were deleted after 7 days*; run again |

### A7. Codes, plain text and the way on

| Code | What the person reads | Way on |
|---|---|---|
| `AZ-AUTH-REQUIRED` | You are signed out of Azure. | Sign in again |
| `AZ-SETUP-MISSING` | Azure is not set up for this yet. | Run setup |
| `AZ-RBAC-INSUFFICIENT` | Your account may not do this. It needs {role} on {scope}. | Copy a request for the subscription's owner; Choose another place to run |
| `AZ-QUOTA-EXHAUSTED` | Azure has no room for this computer type in your subscription. | Choose another region; Ask Azure for more |
| `AZ-SKU-NO-NESTED-VIRT` | This computer type cannot run WSL. | Use a type that the table of profiles lists for WSL; or use the Linux profile |
| `AZ-CONSENT-REQUIRED` | Nothing was started: the cost was not approved. | Review the cost |
| `AZ-SPEND-CAP-EXCEEDED` | This could cost up to {x}. Your limit is {y}. | Fewer points; Shorter time limit; Change the limit |
| `AZ-REQUEST-INVALID` | A setting is not valid: {field}. | Go to the field |
| `AZ-NSG-OPEN-RDP-REFUSED` | Remote desktop may be opened to one address only. | Use Bastion |
| `AZ-HARVEST-PII-BLOCKED` | The logs still hold a private name, so they were not saved as proof. | Open the quarantine folder |
| `AZ-SPOT-EVICTED` | Azure took the computer back. | Run again; Use a computer that is not interrupted |
| `AZ-IMAGE-DIGEST` | The solver on Azure is not the one this app expects. | Set up Azure again |
| `AZ-BUNDLE-HASH`, `AZ-BUNDLE-PATH` | A result file is damaged or not safe, so nothing was stored from it. | Collect again; Run this point again |
| `AZ-TEARDOWN-INCOMPLETE` | Some Azure resources could not be removed and may still cost money. | Try again; Open in Azure |

### Evidence register

One claim for each row. Base commit for file lines: `74e20f75`.

| Id | Claim | Source | Label |
|---|---|---|---|
| AZ-E1 | Hosted runners run the suites without the Desktop harness, which needs a real display. | `AGENTS.md:18` (`--no-desktop`) | [Verified] |
| AZ-E2 | The second machine is a Windows x64 laptop with an NVIDIA GPU. | `docs/coordination/second-machine-gpu.md:20` (`on a second laptop: Windows x64`) | [Verified] |
| AZ-E3 | One wing solve takes 1 h 36 min to 1 h 55 min on 16 cores. | `docs/specs/p2p-solver-offload.md:531` (`One wing solve: 1 h 36 min to 1 h 55 min`) | [Verified] |
| AZ-E4 | The continuation plan asks for a validation VM tool, a workstation tool and in-app runs on Azure. | `docs/coordination/continuation-2026-12-29.md:89` (`validation VM provisioning`), `docs/coordination/continuation-2026-12-29.md:90` (`Azure VM launcher script`), `docs/coordination/continuation-2026-12-29.md:91` (`In-app Azure Cloud Burst execution`) | [Verified] |
| AZ-E5 | The run substrate is a public interface. | `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs:72` (`interface ICfdRunSubstrate`) | [Verified] |
| AZ-E6 | The Functions Consumption plan has a timeout of 10 minutes at most. | `https://learn.microsoft.com/en-us/azure/azure-functions/functions-scale`, read 2026-12-29 | [Verified] |
| AZ-E7 | The Windows credential store holds one entry for each assistant provider. | `src/CfdWorkbench.Persistence/Assistant/OsCredentialStore.cs:114` (`ProviderSlug(AssistantProviderKind`) | [Verified] |
| AZ-E8 | The run substrate refuses an unsupported backend. | `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs:171` (`CFD-BACKEND-UNSUPPORTED`) | [Verified] |
| AZ-E9 | The human directed that no track does accessibility work. | `docs/coordination/eight-waves-rev3.md:34` (`Narrator or accessibility work`) | [Verified] |
| AZ-E10 | The Contributor role does not allow the assignment of roles. | `https://learn.microsoft.com/en-us/azure/role-based-access-control/built-in-roles`, read 2026-12-29 | [Verified] |
| AZ-E11 | The Spot placement score needs the Compute Recommendations Role. | `https://learn.microsoft.com/en-us/azure/virtual-machine-scale-sets/spot-placement-score`, read 2026-12-29 | [Verified] |
| AZ-E12 | Microsoft Entra ID sign-in needs a system-assigned managed identity, enabled before the sign-in extension. | `https://learn.microsoft.com/en-us/entra/identity/devices/howto-vm-sign-in-azure-ad-windows`, read 2026-12-29 | [Verified] |
| AZ-E13 | The Azure Batch Job Submitter role manages jobs and has read rights only on pools. | `https://learn.microsoft.com/en-us/azure/batch/batch-role-based-access-control`, read 2026-12-29 | [Verified] |
| AZ-E14 | User-subscription allocation needs the orchestration role for the Batch service principal and a Key Vault. | `https://learn.microsoft.com/en-us/azure/batch/batch-account-create-portal`, read 2026-12-29 | [Verified] |
| AZ-E15 | The Batch resource for a token is `https://batch.core.windows.net/`. | `https://learn.microsoft.com/en-us/azure/batch/batch-aad-auth`, read 2026-12-29 | [Verified] |
| AZ-E16 | The vendor recommends TLS 1.2 as the storage minimum. | `https://learn.microsoft.com/en-us/azure/storage/common/transport-layer-security-configure-minimum-version`, read 2026-12-29 | [Verified] |
| AZ-E17 | A new or changed storage lifecycle rule can take up to 24 hours to go into effect. | `https://learn.microsoft.com/en-us/azure/storage/blobs/lifecycle-management-overview`, read 2026-12-29 | [Verified] |
| AZ-E18 | Blob soft delete keeps a deleted blob for a set period of 1 to 365 days. | `https://learn.microsoft.com/en-us/azure/storage/blobs/soft-delete-blob-overview`, read 2026-12-29 | [Verified] |
| AZ-E19 | The retail price service needs no authentication. | `https://learn.microsoft.com/en-us/rest/api/cost-management/retail-prices/azure-retail-prices`, read 2026-12-29 | [Verified] |
| AZ-E20 | A budget alert does not stop consumption. | `https://learn.microsoft.com/en-us/azure/cost-management-billing/costs/tutorial-acm-create-budgets`, read 2026-12-29 | [Verified] |
| AZ-E21 | An access token lasts one hour by default. | `https://learn.microsoft.com/en-us/entra/identity/users/users-revoke-access`, read 2026-12-29 | [Verified] |
| AZ-E22 | Batch requeues the task of an interrupted Spot node by itself. | `https://learn.microsoft.com/en-us/azure/batch/batch-spot-vms`, read 2026-12-29 | [Verified] |
| AZ-E23 | A resume gate exists in the code. | `src/CfdWorkbench.Analysis/CfdRun/CfdResumeGate.cs:12` (`CfdResumeGate`) | [Verified] |
| AZ-E24 | Azure Resource Manager counts a delete as successful when a read of the resource answers 404. | `https://learn.microsoft.com/en-us/azure/azure-resource-manager/management/delete-resource-group`, read 2026-12-29 | [Verified] |
| AZ-E25 | Today's default half-band caps are 0.001 in Cl and 0.0002 in Cd. | `src/CfdWorkbench.Core/CfdRun/TypedCaseModel.cs:93` (`ClHalfBandCap = 1e-3`) and `src/CfdWorkbench.Core/CfdRun/TypedCaseModel.cs:94` (`CdHalfBandCap = 2e-4`) | [Verified] |
| AZ-E26 | The offload spec calls the agreement rule a starting candidate only. | `docs/specs/p2p-solver-offload.md:306` (`is the starting candidate only`) | [Verified] |
| AZ-E27 | The NVadsA10 v5 sizes do not support nested virtualization. | `https://learn.microsoft.com/en-us/azure/virtual-machines/sizes/gpu-accelerated/nvadsa10v5-series`, read 2026-12-29 | [Verified] |
| AZ-E28 | The NCasT4 v3 sizes do not support nested virtualization. | `https://learn.microsoft.com/en-us/azure/virtual-machines/sizes/gpu-accelerated/ncast4v3-series`, read 2026-12-29 | [Verified] |
| AZ-E29 | Windows 11 images in Azure need a qualifying subscription licence for each user for any production workload; the page points to another route for development and testing. | `https://learn.microsoft.com/en-us/azure/virtual-machines/windows/windows-desktop-multitenant-hosting-deployment`, read 2026-12-29 | [Verified] |
| AZ-E30 | Bastion billing starts at deployment, with or without use. | `https://learn.microsoft.com/en-us/azure/bastion/bastion-overview`, read 2026-12-29 | [Verified] |
| AZ-E31 | A VM that is stopped and still allocated bills; a deallocated one does not. | `https://learn.microsoft.com/en-us/azure/virtual-machines/states-billing`, read 2026-12-29 | [Verified] |
| AZ-E32 | The app has a helper that makes a private folder for one Windows account. | `src/CfdWorkbench.Persistence/WindowsNative.cs:321` (`EnsurePrivateDirectory`) | [Verified] |
| AZ-E33 | A flow file has a size limit of 35 MB. | `src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs:90` (`MaxBundleBytes = 35L * 1024 * 1024`) | [Verified] |
| AZ-E34 | The product targets Windows x64 and Windows ARM64 only. | `AGENTS.md:4` (`Windows x64 and Windows ARM64 only`) | [Verified] |
| AZ-E35 | The Dv5 sizes support nested virtualization. | `https://learn.microsoft.com/en-us/azure/virtual-machines/sizes/general-purpose/dv5-series`, read 2026-12-29 | [Verified] |
| AZ-E36 | HB120rs_v3 has 120 cores, 448 GB of memory and 1,536 MB of L3 cache. | `https://learn.microsoft.com/en-us/azure/virtual-machines/sizes/high-performance-compute/hbv3-series`, read 2026-12-29 | [Verified] |
| AZ-E37 | Native-client Bastion is documented through Azure CLI, on Standard or higher. | `https://learn.microsoft.com/en-us/azure/bastion/native-client`, read 2026-12-29 | [Verified] |

| AZ-E38 | In Batch service mode, Batch enforces core quotas of the Batch account itself, for dedicated and for Spot nodes. | `https://learn.microsoft.com/en-us/azure/batch/batch-quota-limit`, read 2026-12-29 | [Verified] |
| AZ-E39 | Only standard Microsoft Entra user accounts of the VM's own tenant can sign in to the VM this way; guest accounts cannot. | `https://learn.microsoft.com/en-us/entra/identity/devices/howto-vm-sign-in-azure-ad-windows`, read 2026-12-29 | [Verified] |

That a cloud adapter can implement the interface of AZ-E5 is `[Inferred]`: its records carry local paths and one request for each step. Whether a personal Microsoft account can sign in to the workstation is `[Flagged]` (see R3).

Prices, a solve time of 4 to 6 minutes on HB120rs_v3 and a start-up time of 12 to 18 minutes come from the proposal. They are `[Flagged]`: nobody measured them, and no screen shows them.

### Applicable governance lenses

- [x] Threat model: the architecture holds the boundaries and controls. Hard veto: Security and Identity.
- [x] Privacy and data governance: A2.
- [x] Accessibility: no work programme, by direction (AZ-E9).
- [x] Performance budget: the NFR table.
- [x] Release, rollback, migration: the record of A6 is an added optional part of a run. Old runs stay readable. Removing Azure is flow F4.
- [x] Observability: the NFR table.

### AI-integrated allocation

N/A. No language model takes part. The assistant may stage a `/solve` for Azure as words. It cannot confirm a spend.

---

## Part B — UX specification

*How it works. Owner: UX Researcher / Information Architect.*

### Jobs

| Job | Person | Success they can see | Evidence |
|---|---|---|---|
| Run the checks on another kind of computer | contributor | proof saved, nothing left in Azure | the request (AZ-E4); need `[Flagged]` |
| Try the app on x64 with a GPU while away | designer | connected; after a pause only disks bill | same |
| Get a sweep done without holding the laptop | designer | cost known before, results there after the lid was closed | same |

### Information architecture

**Increments 1 and 2 are commands.** `cfdw-azure-test.py`: `setup`, `probe`, `run`, `status`, `clean`. `cfdw-azure-workstation.py`: `setup`, `up`, `connect`, `hibernate`, `resume`, `destroy`. `setup` is the one-time step of A1: it lists what it will make and asks before it makes it.

**Increment 3 adds no workspace, no pane and no status strip.** It uses the homes that the offload spec already has:

1. **Studio is the primary home.** `/solve` opens a guided setup (backlog row FR-207, not built yet). *Where should this run?* is one of its questions.
2. **Computers** gets one more kind of row: **Azure**, after this computer and the helpers. The row's detail holds the account, the subscription, the region, the spend limit, the comparison check, and *Remove Azure setup*. There is no separate Azure settings page.
3. **Run on** gets one more choice: **Azure**. The Run area and the console set the same property. *Any free computer* never means Azure.
4. **The one run-status component** (backlog row FR-215 holds its finish time; not built yet) shows an Azure run too. Azure adds two facts to it: cost so far (estimate) and computers in use. A leftover in Azure is a state of the Azure row and a notice in that same component.

**Words.** The first column is what the person reads. The Azure word is in a tooltip only.

| Shown | Azure word (tooltip) |
|---|---|
| Azure | Azure Batch, bring your own subscription |
| Computer type | VM size, SKU |
| Not interrupted (default) | Dedicated |
| Can be interrupted, cheaper | Spot |
| Time limit | TTL, maximum wall-clock time |
| Spend limit | pre-flight cost cap |
| Azure setup | resource group `rg-cfdw-burst` |
| Solver version | container image digest |
| Left over in Azure | orphaned resource |
| Sign in with Microsoft | Entra ID |

### Flows

**F1. Validation VM.** The type check comes first and needs no sign-in, as AC-1.3 says.

```mermaid
flowchart TD
  start([Run cfdw-azure-test.py]) -->|probe, run, status, clean| compat{Profile and type fit?}
  start -->|setup| sv[Lists what it will make and asks]
  sv -->|no| sv0([Nothing created])
  sv -->|yes| sv1([Setup done, or AZ-RBAC-INSUFFICIENT with nothing left behind])
  compat -->|no| e1([AZ-SKU-NO-NESTED-VIRT, no request sent; names the types listed for WSL])
  compat -->|yes| setup{Setup done?}
  setup -->|no| e0([AZ-SETUP-MISSING; run setup once])
  setup -->|yes| auth{Signed in?}
  auth -->|no| login[Sign in with Microsoft in the browser]
  login -->|cancelled| e2([AZ-AUTH-REQUIRED; nothing created; run again])
  login -->|ok| left
  auth -->|yes| left{Something left over from before?}
  left -->|yes, cannot delete| warn[Print AZ-TEARDOWN-INCOMPLETE and the cleanup command] --> verb
  left -->|no, or deleted now| verb{Command}
  verb -->|status or clean| cl([List or delete what is left])
  verb -->|probe or run| q[Read capacity, quota, prices]
  q -->|403| e3([AZ-RBAC-INSUFFICIENT; names role and scope])
  q -->|no quota| e4([AZ-QUOTA-EXHAUSTED; names family and region])
  q -->|prices down| rate[Ask for an hourly rate] -->|none typed| e5([Nothing created])
  rate -->|typed| table
  q -->|ok| table[Ranked table] --> isrun{run?}
  isrun -->|no| done1([Exit 0])
  isrun -->|yes| cap{Within the limit?}
  cap -->|no| e6([AZ-SPEND-CAP-EXCEEDED])
  cap -->|yes| yes{Consent?}
  yes -->|no| e7([AZ-CONSENT-REQUIRED])
  yes -->|yes| make[Create VM and storage, upload, run the constant script]
  make -->|creation fails half way| td
  make -->|interrupted| part[Collect the logs that exist] --> td
  make -->|time limit| part
  make -->|laptop offline| off[Shutdown schedule ends the VM; next command finds the ledger entry] --> td
  make -->|done or suite failed| scrub[Clean the logs, run the name check]
  scrub -->|name found| quar[Quarantine, AZ-HARVEST-PII-BLOCKED] --> td
  scrub -->|clean| proof[Save the proof] --> td
  td[Delete, up to three tries] -->|gone| fin([Exit with the suite's code, or with AZ-HARVEST-PII-BLOCKED if a name was found])
  td -->|not confirmed| e8([AZ-TEARDOWN-INCOMPLETE; ledger entry; run clean])
```

**F2. Workstation.**

```mermaid
flowchart TD
  s([Run cfdw-azure-workstation.py]) --> cmd{Command}
  cmd -->|setup| sv[Lists what it will make and asks]
  sv -->|no| sv0([Nothing created])
  sv -->|yes| sv1([Setup done, or AZ-RBAC-INSUFFICIENT with nothing left behind])
  cmd -->|up| su{Setup done?}
  su -->|no| su0([AZ-SETUP-MISSING; run setup once])
  su -->|yes| lic{Licence confirmed?}
  lic -->|no| l0([Stop: a Windows licence for this use is needed])
  lic -->|yes| net{Access}
  net -->|wider than one address| n1([AZ-NSG-OPEN-RDP-REFUSED])
  net -->|one address| warn[Warn: a hotel network can share this address] --> pr
  net -->|Bastion| pr[Prices and quota]
  pr -->|no room, no role or over the limit| p1([Refused with its code; nothing created])
  pr -->|ok| c{Consent to VM and Bastion?}
  c -->|no| c0([AZ-CONSENT-REQUIRED])
  c -->|yes| dep[Create] -->|fails half way| tdu[Delete what was made]
  tdu -->|gone| tdu1([Nothing left; reason shown])
  tdu -->|not confirmed| led
  dep -->|ok| ready([Ready; prints the connect command])
  cmd -->|connect| st{State}
  st -->|paused| st0([Paused: run resume])
  st -->|not found| st1([No workstation: run up])
  st -->|running| rdp[Open remote desktop; sign in with Microsoft]
  rdp -->|sign-in refused| rd1([Names the missing login role])
  rdp -->|computer taken back| ev[Offer hibernate or destroy]
  ev --> hib
  ev --> conf
  cmd -->|hibernate| hib[Deallocate, delete Bastion and its address]
  hib -->|all gone| h1([Lists the disks that still bill])
  hib -->|not confirmed| led([AZ-TEARDOWN-INCOMPLETE; ledger entry; same command again])
  cmd -->|resume| re{Today's price accepted?}
  re -->|no| re0([Stays paused])
  re -->|yes| up2[Start VM, make Bastion] --> ready
  up2 -->|no capacity| re1([Stays paused; try later or another region])
  cmd -->|destroy| conf{Type the name to delete disks too}
  conf -->|no| conf0([Nothing changed])
  conf -->|yes| del[Delete everything]
  del -->|gone| d1([Destroyed])
  del -->|not confirmed| led
```

**F3. First use of Azure, inside `/solve`.** The `/solve` draft is kept at every step and after a restart. One question at a time, each with a recommended answer and *Back*.

```mermaid
flowchart TD
  a(["/solve in Studio"]) --> w[Where should this run?<br/>each choice shows finish time and cost]
  w -->|This computer or a helper| loc([The rest of the setup])
  w -->|Azure, already set up| cons
  w -->|Azure, first time| s1[1 Sign in with Microsoft]
  s1 -->|cancelled or offline| w
  s1 --> s2[2 Which subscription?<br/>recommended: one used only for this]
  s2 -->|none found| s2x([Explains how to get one; draft kept]) --> w
  s2 --> s3[3 Which region?<br/>recommended: nearest with room]
  s3 -->|no room anywhere| s3x[AZ-QUOTA-EXHAUSTED; ask Azure for more, or run elsewhere] --> w
  s3 --> s4[4 Spend limit for one run?<br/>recommended: 10 dollars]
  s4 --> s5[5 Review: what is made, the roles, the cost when idle]
  s5 -->|not allowed| s5x[AZ-RBAC-INSUFFICIENT; copy a request for the owner] --> w
  s5 -->|Create| mk[Create the setup]
  mk -->|fails| mkx[Remove what was made; reason; try again] --> s5
  mk -->|not confirmed gone| lo[Azure row: left over in Azure; Try again, Open in Azure, or back to the question] --> w
  mk -->|ok, alert refused| al[Cost alert not set: go on?] --> cons
  mk -->|ok| cons([Consent screen, flow F4])
```

**F4. A run on Azure, from consent to result, and the way out.**

```mermaid
flowchart TD
  c[Consent: the eight lines of the wireframe] -->|Cancel| c0([Back to the setup, draft kept])
  c -->|Change type, number or time limit| cg[Choose; the cost is calculated again] --> c
  c -->|price unknown| cr[Type an hourly rate or cancel] --> c
  c -->|over the limit| cl[AZ-SPEND-CAP-EXCEEDED: fewer points, shorter limit, change limit] --> c
  c -->|Confirm and run| ck{Sign-in, role and settings good?}
  ck -->|no| ckx[AZ-AUTH-REQUIRED, AZ-RBAC-INSUFFICIENT or AZ-REQUEST-INVALID with its action; nothing uploaded] --> c
  ck -->|yes| up[Upload]
  up -->|network lost| upx[Try again or cancel; no job exists] -->|Try again| up
  upx -->|Cancel| c0
  up --> run[Solving; run status shows phase, points, cost so far]
  run -->|lid closed or app closed| back[On return: read the journal]
  back -->|sign-in expired| si[Sign in again; the run goes on meanwhile] --> run
  back -->|older than 7 days| old([Results were deleted; run again])
  back --> run
  run -->|a point fails| pf[Point shown as failed with its reason; others go on] --> run
  run -->|time limit| tl[Stopped at its time limit] --> part
  run -->|interrupted, first or second time| run
  run -->|interrupted, third time| ev[Stopped after three interruptions] --> evc[Run this point not interrupted: new consent, or keep the rest] --> part
  run -->|Stop| st[Stop the job, zero computers]
  st -->|confirmed| part
  st -->|not confirmed| lo[Left over in Azure: Try again, Open in Azure] --> part
  run -->|all points done| col[Collect and check each file]
  col -->|bad twice| bad[AZ-BUNDLE-HASH: Collect again, or run this point again] --> part
  col -->|good| ver[This computer decides the verdict from the raw logs] --> rec[Record; delete the blobs]
  part{Any good point?} -->|yes| pp([Partly finished sweep: good points kept, gaps shown, Run the missing points])
  part -->|no| pn([Nothing recorded as a result; reason; Run again])
  rec --> all{Every point good?}
  all -->|no| pp
  all -->|yes| cmp{Compared with this computer?}
  cmp -->|yes| ok([Result with its source])
  cmp -->|not yet| nc([Result with the note, and Run the comparison check])
  nc --> eq[Comparison check: own consent screen, own cost]
  eq -->|declined| nc
  eq -->|agrees| ok
  eq -->|differs| df([Marked: differs from this computer])
  eq -->|a check run fails| nc
```

**F5. Sign out and remove.**

```mermaid
flowchart TD
  o([Azure row: Sign out]) --> l{A run is live, or something is left over?}
  l -->|no| so[Delete the sign-in from this computer]
  l -->|live run| q[Stop the run and sign out, recommended<br/>Leave it running and sign out<br/>Cancel]
  q -->|Cancel| z([Nothing changed])
  q -->|Stop| stp[Stop] -->|confirmed| so
  stp -->|not confirmed| q2[Left over in Azure: Try again, or sign out anyway and keep the notice] --> so
  q -->|Leave| so
  l -->|left over| q2
  so --> msg([Signed out here. Other copies are not cancelled; link to revoke sessions. A running job is listed until you sign in again])
  r([Azure row: Remove Azure setup]) --> rl{A run is live?}
  rl -->|yes| r1([Not now: stop the run first]) 
  rl -->|no| r2{Uncollected results?}
  r2 -->|yes| r3[Collect first, or delete them with the setup] --> r4
  r2 -->|no| r4[Confirm, delete]
  r4 -->|gone| r5([Azure row shows Not set up])
  r4 -->|not confirmed| r6([Left over in Azure: Try again, Open in Azure])
```

### Wireframes

Numbers are illustrations.

**The setup question**

```
[Solve setup · 5 of 6]                                         Back
Where should this run?
 (•) This computer          about 6 h · done 18:40 · no cost      Recommended: nothing leaves
 ( ) Studio laptop (helper) about 5 h · done 17:50 · no cost
 ( ) Azure                  time not measured yet · up to $9.60   Set up once, about 5 steps
```

**Consent**

```
[Run on Azure: 12, 16, 20 kn]
 Subscription        Personal
 Computers           3 × 16-core Linux computer (chosen by the app)                    [Change…]
 Time limit          4 h for each point                                                [Change…]
 Highest cost        $9.60    3 computers × 4 h × $0.80 per hour. Your limit: $10.00
 When idle           about $0.60 a day until you remove the Azure setup
 Leaves this computer  The wing shape and the run settings. No project, no notes, no keys.
 Stays in            East US 2, deleted when collected, or after 7 days
 Results             Not yet compared with results from Azure x64 computers
 [Cancel]                                                    [Confirm and run]
```

The app picks the computer type and the number of computers. Both are shown here, with **Change**.

**Azure row in Computers**

```
 Azure          Ready · no computers running · about $0.60 a day when idle      [Run on Azure…]
   Account  signed in            [Sign out]
   Subscription  Personal        Region  East US 2       [Change…]
   Spend limit for one run  $10  Comparison  not yet done   [Run the comparison check…]
   [Remove Azure setup…]
```

**Run status, with an Azure run**

```
 Solving on Azure · 2 of 3 points · 48 min · about $1.90 so far, limit $10.00        [Stop]
 [!] Left over in Azure: some resources could not be removed and may cost money  [Try again] [Open in Azure]
```

### UX acceptance criteria

- **UX-1** In F1 to F5 every box that is not an end has an exit, and every refusal of A7 has a named way on. Check: walk each edge against the fake.
- **UX-2** First use of Azure never leaves the `/solve` setup. After each of the five steps, *Back* and an app restart return to the same draft.
- **UX-3** Every choice in *Where should this run?* shows a finish time or *time not measured yet*, and a cost.
- **UX-4** One list of computers, one run-on choice and one run-status component exist. A search of the user interface text finds no *Azure settings* page and no area number.
- **UX-5** No label of the right column of the word table appears outside a tooltip or a log.
- **UX-6** The not-yet-compared note is beside the numbers in every view that shows them.

---

## Part C — UI specification

*How it looks. Owner: UX and Accessibility. This part is read only after the UX Researcher has cleared Part B.*

- **Increments 1 and 2:** N/A, command line only.
- **Increment 3:** below. No accessibility work programme (AZ-E9); nothing existing is removed.

### Archetype signature

- **Setup and consent: a pinned guarded flow,** derived from the catalogue's `A3 · Branching Diagnostic Wizard`. The studio review found that solve setup is serial entry with a costly commit and that its state must stay visible.
  `GuardedSetup { Type:Configurator; Arch:Branching; Layout:FormWizard; Density:Compact; Nav:Stepper; Viewport:DesktopBound; Input:KeyboardFirst+PrecisionPointer; Color:DarkAdaptive; Type:Utilitarian; Depth:Flat; Sync:LocalFirst; Persistence:LocalDevice; Feedback:Confirmed+StrictValidation; Motion:Micro; Pacing:LockedUntilValid; Transition:HardCut; x-platform:"windows"; x-framework:"avalonia"; }`
- **The Azure row in Computers:** `F2 · Settings / Preferences Surface`, as the offload spec has it.
- **Deviation:** the flow is a panel pinned in the workbench, not a full-screen funnel. The transcript stays readable beside it.

### Tokens

All values are from `DESIGN.md`. No literal colour or size.

- Panels: `{colors.surface}`, `{colors.surface-soft}`, `{colors.hairline}`, `{rounded.sm}`, `{elevation.flat}`.
- Text: `{typography.heading}` for the question, `{typography.body}` for reasons, `{typography.label}` for actions, `{typography.numeric}` for cost, time and counts, `{typography.caption}` for the source line.
- Primary action: `{colors.primary}` with `{colors.on-primary}`. One in each step.
- Note *not yet compared* and *can be interrupted*: `{colors.warning}`. Refusal, *differs* and *left over in Azure*: `{colors.danger}`. *Compared*: `{colors.success}`. Colour always comes with the words.
- Dark theme: the `dark-` token of the same name.

### Components and states

| Component | Default, hover, focus, active | Loading, disabled | Empty, error, success | Overflow |
|---|---|---|---|---|
| Setup question *Where should this run?* | one choice list; focus ring `{colors.focus-ring}`; the recommended choice has its reason | cost reads *Getting the price…* in reserved space; a choice that cannot be used is disabled with its reason | no helper: only two choices; error: the A7 text and its action below the choice | long names wrap |
| First-use steps 1 to 5 | step title, one question, recommended answer, Back | *Create* shows progress for each item | cancelled sign-in returns to the question; a refusal shows its action; success goes to consent | the subscription list scrolls inside the panel |
| Consent | the eight lines of the wireframe; Change, Cancel and Confirm | Confirm is disabled until a price is known | price unknown: a field for the rate; over the limit: the three ways on | points list scrolls; actions stay visible |
| Azure row and detail | row as other computers; detail opens in place | *Checking…* | *Not set up* with **Set up Azure…**; *Left over in Azure* with two actions; *Ready* | the detail wraps to one column |
| Run status, Azure facts | cost so far and computers in use after the existing facts | *Stopping…* with Stop disabled | hidden when no run; stopped states of F4 by name; *All computers stopped* | cost and Stop stay; other facts move to the detail |
| Comparison note | caption beside the numbers | *Checking…* | *Not yet compared…*, *Compared*, *Differs* | wraps, never clipped |

### Motion, copy and performance

- Motion: `{motion.fast}` for hover and reveal; steps change without animation; the reduced-motion setting is honoured.
- Copy: the texts of A7 and of the wireframes. `COPY-` ids come at the design slice.
- The consent panel shows within 100 ms. The price request ends after 10 s in the *price unknown* state. No Azure call runs on the interface thread.

### UI acceptance criteria

- **UI-1** Every colour, font, size and radius of the six components is a `DESIGN.md` token.
- **UI-2** Each state in the table renders in light, dark and high contrast, from a fixture.
- **UI-3** Confirm cannot be used while the price is unknown or the cost is over the limit.
- **UI-4** *Left over in Azure* is shown after a restart until the fake answers 404.

---

## Open questions and residual risks

| Id | Item | Label | What settles it |
|---|---|---|---|
| R1 | Nested virtualization together with Trusted Launch and Secure Boot. A vendor page about repair VMs says that a Trusted Launch VM does not support nested virtualization and tells the reader to choose the Standard security type. The Trusted Launch page does not list nested virtualization among its unsupported features. The same step of the first page names a setting, `hypervisorlaunchtype`, and a `bcdedit` command that changes it. So a real conflict is likely, and it is not proven. **The design keeps Secure Boot on** and does not use `--security-type Standard` (`[Flagged]`, `SPIKE-AZ-NESTED-TL`). | `[Flagged]` | `SPIKE-AZ-NESTED-TL`: one Dv5 VM with Secure Boot on, install WSL2, run one Linux command. The spike tries the `bcdedit` step before it reports a failure. A failure is a request to the Owner; without a ruling the fallback of AC-4.5 holds. Until then profile `win-x64-wsl2` is not accepted |
| R2 | The date on which Batch low-priority VMs retired. The proposal and the first draft say 2025-09-30. No opened page states that date for Batch. | `[Flagged]` | `SPIKE-AZ-BATCH-SPOT`; the design does not depend on the date |
| R3 | Sign-in to the workstation. The documented way through Bastion uses Azure CLI and the native client, on Standard or higher (AZ-E37). Only an Entra account of the VM's own tenant works, and no guest (AZ-E39); whether a personal Microsoft account that owns the subscription counts is not known. A browser session has no sign-in path once the administrator password is dropped. | `[Flagged]` | `SPIKE-AZ-BASTION-NOCLI`: Bastion Standard, with and without Azure CLI, and with a personal account. Until then `connect` needs Azure CLI and an Entra account of the tenant |
| R4 | Spot pools: requeue against retry count, whether Spot needs the user-subscription mode, checkpoint resume. | `[Flagged]` | `SPIKE-AZ-BATCH-SPOT`; the Spot choice is absent until it passes |
| R5 | The roles of A1 are enough, and nothing wider is needed. | `[Inferred]` | `SPIKE-AZ-RBAC` |
| R6 | A Batch pool with no public address, private storage and no internet access starts and reads its image. Its private endpoints bill when idle, so idle cost is not zero. The formula returns the pool to zero and the 7-day rule deletes a blob. | `[Inferred]` | `SPIKE-AZ-BATCH-NET` |
| R7 | Prices, solve time, start-up time and capacity. | `[Flagged]` | queried live, or measured in the first runs |
| R8 | Cloud against local numbers. | `[Flagged]` | the check of A6 with the first cloud run |

**All spikes above need an Azure account or spend. None has run. This spec is not accepted while a criterion rests on one.**

**Decided (Ruling 386)**

- **AZ-Q1. Who owns the client registration for sign-in?** The person, in their own tenant, by the rules of A1. A registration owned by the project would be a shared target and would need a tenant that only the human can own. It is reopened if the human provides a project tenant.
- **AZ-Q2. May a Linux x64 build of the command-line program run on an Azure node?** Yes, as an internal part of Increment 3 and never as a product target. The product still targets Windows x64 and ARM64 only (AZ-E34). Conditions:
  - it ships inside the app release, with no new download channel;
  - the start task checks its digest before it runs;
  - it holds no sign-in code and no provider-key code;
  - its only network client is storage, by the node identity;
  - the mesh made on the node is the mesh that the mesh gate judges there;
  - the run record carries the digest and the platform of the node program;
  - equality with the mesh of this computer is claimed **in counts only**, until a named check has compared the points across the three platforms and has found them equal or has bounded the difference. That check is a backlog row and is not built in this plan.
  - If the answer were no, this computer would make the mesh and upload the whole case, several hundred megabytes `[Inferred]`, and AC-7.4 would change to a check of the mesh digest. The human sees this item with the Azure hand-back.

---

## Gate record

Every non-author veto is **pending**. The author clears none.

| Layer or scope | Reviewer | Veto | Status |
|---|---|---|---|
| Part A, functional | `test-architect` | a criterion that cannot fail | `pending` |
| Part B, UX | `ux-researcher-ia` | the UX specification veto | `pending` |
| Part C, UI | `ux-accessibility` | the UI veto | `pending` |
| Azure security and trust | `security-identity-architect` | identity, egress, trust boundary, remote access | `pending` |

First read 2026-12-29: blocked. The fix round is Ruling 382 D4. Second read 2026-12-29: open items, fixed in the last round by Ruling 386.

`GATE specify · 2026-12-29 · test-architect, ux-researcher-ia, ux-accessibility, security-identity-architect · criteria met: pending · verdict: pending · vetoes→resolution: delta read pending`

---
**Handoff:** → [Architecture](../architecture/azure-cloud-burst.md).

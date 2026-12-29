---
id: spec-azure-cloud-burst
title: "Spec: Azure on two paths, Burst to Azure and Host in Azure"
type: spec
status: draft
owner: "@opus-coord-8w"
phase: "specification: two paths (round XS r5, Ruling 401); eight reads in, fix round done, delta read pending"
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
  Three-layer specification of two ways to use the person's own Azure subscription from inside the tool, with no secret
  in the repository. Burst to Azure sends OpenFOAM ESI v2512 solves and speed sweeps to Azure Batch, so that they do not
  hold the laptop; it is built first. Host in Azure sets up an Azure VM with CFD-Workbench: a new one for each
  clean-computer check, or one kept VM, deallocated between uses, as a workstation or as a helper. Each path has a chat
  skill and a setup dialogue. Only the person's press of the button in a current consent view spends money. Every path
  has a spend limit, a time limit, a teardown that never reports a false success, and named roles.
---

# Spec: Azure on two paths, Burst to Azure and Host in Azure

## Open items - this document is a draft

**No design slice, no build and no change of status happens while this block stands.**

Rows are in the words of the lens that raised them (Ruling 387). Line numbers are those of the two documents of this pair as committed with this block. The reads were made at `a9f8b246`; round XS r5 moved each number to the same text and changed no word of a lens. Where a row says *Azure row*, the document now has the Burst row. `spec` is `docs/specs/azure-cloud-burst.md` and `architecture` is `docs/architecture/azure-cloud-burst.md`.

### Must be cleared before any UI build

| Lens | Lines | Item and fix |
|---|---|---|
| UX and Accessibility (Part C: states and tokens) | spec:1250, 1251, 1258, 1259, 1260, 1261 (with 868, 1024-1025, 1167, 1212, 1247-1250) | **Part C is cleared before any UI build.** (1) spec:1250, 1261 (868, 1024-1025): Spot paths drawn that AC-7.12 makes unreachable in v1 (mark "not in v1"). (2) spec:1261: Run status has no phases and lacks one state per F4 exit (upload lost, sign-in expired mid-run, failed point, AZ-BUNDLE-HASH, AZ-IMAGE-DIGEST, deleted after 7 days, live view stopped, partly finished, nothing recorded; no Azure state for the finish-time line; no stale or typed-rate state for the cost line). (3) spec:1259: Consent lacks price loading, recalculating after Change, typed-rate marker, the pre-flight check with its three refusals, the sum of live runs, the comparison-check variant. (4) spec:1260: Azure row lacks signed out, run live, cannot reach Azure, the wider-rights sentence, removing, and the Sign out and Remove dialogs have no row. (5) spec:1258: First-use steps lack waiting for sign-in, no subscription found, rollback after failed Create, Cost alert not set. (6) spec:1251: the "dark- token of the same name" rule does not resolve in DESIGN.md (it has dark-soft and dark-line and no dark-focus-ring). **Follow-up:** spec:1167, 1212: "Highest cost" and "limit $10.00" beside a running cost read as a bound and a live stop (add "estimate"; drop "limit" from run status). **Follow-up:** spec:1247-1250: no spacing or ink token named. |

### Conditions on the design slice

| Lens | Lines | Item and fix |
|---|---|---|
| Security and Identity (Major) | architecture:242 | "Outbound to the run storage only" has no request-level criterion. Fix: one clause in AC-6.7 before the design slice. |
| Data and Persistence (Major, Inferred) | architecture:314 | No store is named for the (job id, point) mark; a stop between the run row and the journal end line records twice. Fix: the run row carries both. |
| Security and Identity (opened by the author, round XS r5) | spec:306 | The network path of the helper use, and the proposed amendment of the offload spec (its scope line and its US-13). Until it is cleared the old lines of that spec hold and the helper use is not offered. It clears when `SPIKE-AZ-PEER-RELAY` has shown the four things listed in A10. |
| Privacy; Data and Persistence (opened by the author, round XS r5) | spec:390 | The store, how long a row is kept, the end of the last use, and *Forget*. The delta read of the fix round is pending. |
| Test Architect | both documents | Veto: not cleared for either pair (Azure has traced criteria but no red run and no Proof Pack, due at build; foil has F-R1). Reading, by Ruling 388: for Azure this row is a condition on the **exit** of the build and not on its start. It does not hold the block once the other rows are cleared, and the build is not done without the red runs and the Proof Pack. The veto is recorded, not cleared; if the Test Architect refuses this reading, its veto binds. |

---

- **Status:** Draft. The first non-author read (2026-12-29) blocked it. Two fix rounds followed: Ruling 382 D4, and Ruling 386, the last. It is not accepted while a criterion rests on a spike that has not run.
- **The request, in the words of the human (2026-12-29):** "for the azure integration there are two paths we should consider: #1: "Burst to Azure" using Azure Batch (or alternative) as a way to offload OpenFoam or SU2 runs so it doesnt tie up the laptop: #2" "Host in Azure" using an Explicit Azure VM we configure with CFD-Workbench for validation or p2p execution / both cases are needed and should be able to be driven from within the tool"; and "in both azure cases there should be - a skill for use in the AI chat - grilling for the setup for what parameters are required for any choces".
- **Tier (cost of error):** T1. It crosses a public cloud trust boundary, runs code remotely and spends the user's money.
- **Author / date:** first draft: track XS r2 (`xs-r2`), 2026-12-29. Both fix rounds: track `xs-r2-fix` (Claude Opus 5.6), 2026-12-29. Two paths, skills and dialogues: track `xs-r5` (Claude Opus 5.6), 2026-12-29, by Ruling 401, Ruling 402 and Ruling 403, part U-01.
- **Related:** [Azure proposal](../proposals/azure-ephemeral-validation-and-cloud-burst.md) · [Offload to my other computers](p2p-solver-offload.md) (Ruling 339) · [ADR-0014](../adr/0014-openfoam-wsl2-windows-nvidia.md) · [Studio spec](cli-centric-cfd-studio.md) · [Second machine](../coordination/second-machine-gpu.md) · [Design language](../../DESIGN.md) · [Architecture](../architecture/azure-cloud-burst.md).

**Confidence labels.** `Verified`: the author opened the cited line in the tree of this commit, or the cited page on the date given. `Inferred`: reasoned from verified facts, not measured. `Flagged`: unknown, unmeasured or in conflict between sources; where the design rests on it, a spike is named. Every Verified claim is one row of the evidence register at the end of Part A, and the text refers to it by id (`AZ-E1`).

---

## Part A — Functional specification

*What the product must do and why. Owner: Product Strategist.*

### The two paths

| | **Burst to Azure** | **Host in Azure** |
|---|---|---|
| What it is | solves and sweeps on Azure Batch; the laptop stays free | a named Azure VM with CFD-Workbench on it |
| Uses | one point, or a sweep | a clean-computer check; a workstation; a helper for solves |
| Increments (their numbers and criteria stay) | 3 | 1 and 2. The helper use has no number and waits (A10) |
| Life of the computers | none exist until a run; back to zero after it | a new VM for each check, or one kept VM, deallocated between uses (A9) |
| Skill (A14) | `/burst` | `/host` |
| Order | **built first** | second |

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

1. **Burst to Azure (Increment 3).** In Studio the person types `/solve`. One question asks where the run should go. They pick the Burst setup, see what leaves the computer, the highest cost and the time limit, and press the button. They close the lid. Later the results are there, marked as not yet compared with this computer.
2. **Host, a clean-computer check (Increment 1).** The person types `/host` and picks the check. They see which regions can run it and what it costs, and press the button. The tool makes a new VM, uploads the committed source, runs the suites, cleans the logs of names and paths, saves the result, and deletes what it made.
3. **Host, a workstation (Increment 2).** The person sets up a Windows 11 computer in Azure, signs in to it by remote desktop with their Microsoft Entra account, works, and stops it. After that the computer itself no longer bills; its disks and its networking do.
4. **Host, a helper.** The kept VM is paired once, like a computer in the workshop. The person picks it by name in *Run on*, sees the price, and presses the button. It starts, solves, sends the results back, and is deallocated.

### Decided scope

| Id | Decision |
|---|---|
| AZ-D1 | **Burst to Azure is built first, Host in Azure second.** A decision of the human, 2026-12-29 (Ruling 403, part U-01). It reverses the first order of Ruling 382 D4, which left that to the human. The increments keep their numbers. |
| AZ-D2 | The default compute is **Dedicated**. Spot is an option. It becomes the default only by a ruling, after `SPIKE-AZ-BATCH-SPOT` has run and resume is live on the local product path (Ruling 382 D4). |
| AZ-D3 | Increment 3 v1 is Batch OpenFOAM and the speed sweep. Cloud streaming of the Live GPU tier is deferred (Ruling 382 D4). |
| AZ-D4 | **The kept Host VM is deallocated between uses,** as a workstation and as a helper. A decision of the human (Ruling 403, part U-01). |
| AZ-D5 | **Each clean-computer check gets a new VM, deleted at its end.** A decision of the human (Ruling 403, part U-01). |

**The rounds, and what makes the first one whole.** Burst cannot wait for parts that the first order put into Increments 1 and 2, so its round builds them.

| Round | Builds | Criteria |
|---|---|---|
| **1. Burst** | the shared setup of A1 for its own group, sign-in and sign-out, the query of capacity, quota and prices, consent, the ledger and the cost alert; then the run, the sweep and the comparison check; `/burst`; the store of A13 | AC-1.1 and AC-1.2 for the shared query; AC-3.2 to AC-3.4 for the shared teardown and price gate; US-6 to US-10; US-13 to US-15 for the Burst row |
| **2. Host** | the two groups of A1 that it needs, the two lives of A9, the two repository commands, `/host` | US-1 to US-5, US-11; US-13 to US-15 for the Host row |
| **3. Host as a helper** | the path of A10 | US-12, when the conditions of A10 hold |

No round is in the plan. Each waits for Azure funds, and the first spikes are those of Burst: `SPIKE-AZ-RBAC`, `SPIKE-AZ-BATCH-NET` and `SPIKE-AZ-SDK`.

### In scope / Out of scope

**In scope**

- **Burst, Increment 3:** single solves and speed sweeps with OpenFOAM ESI v2512 on Azure Batch, behind the existing run substrate (AZ-E5). The solver is a parameter of the job (A8).
- **Host, Increment 1:** a clean-computer check for three hardware profiles: `win-x64-wsl2`, `win-x64-gpu`, `linux-hpc-cfd`. Repository command: `tools/azure/cfdw-azure-test.py`.
- **Host, Increment 2:** a Windows 11 x64 workstation with an optional private Linux OpenFOAM computer beside it. Repository command: `tools/azure/cfdw-azure-workstation.py`.
- **Host as a helper:** the kept VM behind the offload spec (A10).
- Every operation of both paths from inside the tool (A11), and two chat skills with a setup dialogue (A14).
- A shared read-only query of capacity, quota and public prices.

**Out of scope**

- A hosted service, a shared subscription, or an Azure Functions layer. Functions cannot host the solver: the Consumption plan stops at 10 minutes (AZ-E6). A middle layer adds a thing to patch and no security gain for a person's own subscription.
- Local analysis (`/analyze`) in the cloud. It takes well under a second locally, less than a round trip plus start-up `[Inferred]`.
- Cloud streaming of the Live GPU tier (AZ-D3).
- Copying assistant provider keys to Azure. They stay in the Windows credential store (AZ-E7).
- A solve with any solver but OpenFOAM ESI v2512. SU2 is a listed row of A8 that waits: it is refused (AZ-E8) until a ruling makes it a backend of the local path.
- Creating Azure resources in CI or in a test. Every automated test runs on fakes.
- **A Host VM that stays on,** and a reset of the kept VM to a clean image (Ruling 403, part U-01).
- **A saved project file as a test input.** Increments 1 and 2 have no option to upload one. The upload is the committed source tree and nothing else.
- An accessibility work programme, by the human's direction (AZ-E9). No existing property is removed.

### A1. Who may do what: principals, roles and scopes

Azure has two moments: a **setup**, done once by a person with high rights, and **daily use** with narrow rights. The tools create no role assignment outside setup. Everything lives in three resource groups made at setup. Role names are from the built-in list, except two that their own pages name: the Compute Recommendations Role (AZ-E11) and the Azure Batch Service Orchestration Role (AZ-E14). The Batch rows, the capacity rows and the first row are the setup of the Burst round. That each row is *enough* is `[Inferred]` until `SPIKE-AZ-RBAC` runs one full cycle with only these roles and sees a 403 for a call outside the group.

| Increment | Principal | Role | Scope | Why |
|---|---|---|---|---|
| Setup, all | the person, once | Owner; or Contributor with Role Based Access Control Administrator | subscription | create the groups, the role assignments and the budget. Contributor alone cannot assign roles (AZ-E10) |
| 1, 2, 3 daily | the person | custom role *CFDW capacity reader*: read SKUs, usages, the subscription name and role assignments | subscription | ask for capacity and quota; see its own rights (AC-6.6). No write |
| 1, 2, 3 daily, Spot only | the person | Compute Recommendations Role | subscription | Spot placement score (AZ-E11) |
| 1 daily | the person | Contributor; Storage Blob Data Contributor; Storage Blob Delegator | group `rg-cfdw-validation` | create and delete the VM and its storage; sign a link for one blob |
| 1 | the VM | none | none | it holds no identity; it gets links to single blobs |
| 2 daily | the person | Contributor; Virtual Machine Administrator Login | group `rg-cfdw-workstation` | start, pause, delete; sign in with Microsoft Entra ID |
| 2 | the VM | system-assigned identity with no role assignment | none | needed by the sign-in extension only (AZ-E12) |
| Host as a helper, daily | the person | Azure Relay Sender | one hybrid connection | reach the helper on the kept VM (AZ-E63) |
| Host as a helper | the kept VM, one user-assigned identity made at setup | Azure Relay Listener | the same hybrid connection | the helper dials out and listens there (AZ-E63). It has no other right |
| 3 daily | the person | Azure Batch Job Submitter | the Batch account | submit and cancel jobs; read the pool and not change it (AZ-E13). The pool returns to zero by its formula |
| 3 daily | the person | Storage Blob Data Contributor | the run storage account | put a case, read a result, delete both |
| 3 | the Batch nodes, one user-assigned identity | Storage Blob Data Reader | containers `case` and `image` | read the case and the solver image |
| 3 | the same identity | Storage Blob Data Contributor | container `out` | write logs, checkpoints and results |
| 3, Spot only | Microsoft Azure Batch service principal; the person at setup | Azure Batch Service Orchestration Role; Key Vault Secrets Officer | subscription; one Key Vault | user-subscription allocation needs both (AZ-E14). Whether Spot needs that mode is `[Flagged]` (`SPIKE-AZ-BATCH-SPOT`): the Spot page does not say so, and the quota page gives Spot a core quota in the default mode (AZ-E38). Not created in v1, because the default is Dedicated |

**The limits of this table hold only for an account that has nothing more.** Azure adds up the rights of all assignments. The person who made the setup is often Owner of the subscription, and then the daily rows limit nothing. So setup recommends a second account for daily use that holds the daily rows only. At each start the app reads its own role assignments on the subscription. If it finds a wider one, it says: *This account has more rights than Azure runs need. The limits on a stolen sign-in do not apply.* The management token reaches every subscription that the account can reach.

**Client registration (AZ-Q1, Ruling 386).** The person registers the client in their own tenant. Rules: a single tenant, with a tenant-specific authority; the desktop platform with the redirect `http://localhost`; public client flows off; no secret; and never the client id of a Microsoft first-party application. Sign-in uses a public client with a client id, a loopback redirect address and no secret. A client id is not a secret. It is never committed; setup asks for it once and keeps it in the store of A13. The tokens asked for are one for each service: `https://management.azure.com/.default`, `https://storage.azure.com/.default` and `https://batch.core.windows.net/.default`. The Batch resource name is documented (AZ-E15); the other two are `[Inferred]`, checked by `SPIKE-AZ-RBAC`. The helper use adds one for `https://relay.azure.net`, by the page of AZ-E63.

### A2. What leaves the computer

| Increment | May leave | Must never leave |
|---|---|---|
| Setup, all | the e-mail address for the cost alert, to Azure; resource tags that hold the tool's name, the increment and the expiry time only | any other personal value in a tag or a resource name |
| 1 | the committed source tree (`git archive` of one commit, no history); the id of one suite from a fixed list; Azure sign-in tokens to Azure | `.git` history, any saved project, provider keys, home paths, account names, computer names |
| 2 | region, size, shutdown time; the committed source tree if asked for; the remote-desktop session | the same, and any password on a command line |
| Host as a helper | the typed case of the offload spec, inside its own encryption, to the person's own VM; the relay sees sizes and times | the pair code; the project file, **rider notes**, provider keys, local paths, computer names; `P2P-` traffic to any other computer |
| 3 | the wing geometry with its name field replaced by the run key; the typed run settings; Azure tokens to Azure | the project file, edit history, **rider notes**, provider keys, local paths, computer names |

**Nothing of Azure goes to a model provider.** No subscription, tenant, client id, account, resource name, region, address, price, alert e-mail address or answer of the dialogues of A14 is put into any kind of request to a model provider (AC-14.5).

**Retention, place, transport and deletion**

- **Place.** Data stays in the one region that the person confirmed. Storage is locally redundant (LRS), so no copy goes to another region. A ranking of regions only suggests. A change of region needs a new confirmation.
- **Transport.** TLS 1.2 or later. Storage accounts are created with a minimum of TLS 1.2, which is what the vendor recommends, and 1.3 cannot be enforced there (AZ-E16).
- **Case, checkpoint and result blobs (Increment 3).** The app deletes all blobs of a run as soon as the result is verified and recorded here. If the app does not come back, a storage rule deletes them 7 days after the last write (provisional). A new rule can take up to a day to start (AZ-E17), so setup makes it before the first run. Blob soft delete and versioning are off, so a deleted blob is gone and not kept for a recovery period (AZ-E18).
- **Validation blobs (Increment 1).** They go with the storage account at teardown.
- **Access.** No anonymous access. No account keys.

### A3. Consent before spend

1. Before a billable resource is created, the tool or the app shows on **one** screen: the subscription, the region, the solver or the use, the computer type, the price per hour, the number of computers, the time limit, the highest cost, what is left billing when idle, and what leaves the computer.
2. The price comes from the public price service, which needs no sign-in (AZ-E19).
3. No request that creates spend is sent without the person's own act. The act depends on the entry:

   | Entry | The act | State |
   |---|---|---|
   | **In the app and in both skills** | the button of a current consent view, and nothing else: **Confirm and run**, **Create** or **Start**. A typed word, a `/solve` line, a text that the assistant staged, a file or a log is never the act. If an answer or a fact changes, the view is void | ruled (Ruling 402, parts D6 and D7) |
   | **Repository command and console program** | **none.** They show the cost, start nothing that bills, and refuse with `AZ-CONSENT-REQUIRED`. The text says where the act stands: *Computers* in the app, the row, and its button | decided by the Security and Identity lens and the AI Systems lens, 2026-12-29, as Ruling 402, part D7, left it to them. A terminal cannot tell a person from a script or a coding agent. A typed `yes` and an approval by an option no longer exist, so no script starts a paid check with nobody present |

4. **One act, one view.** When *Run on* names a row that bills, the review of `/solve` **is** the consent view. There is no second one, also when the run was started from `/burst` or from the Run area. It has one button, **Confirm and run**, in the place of *Start simulation*. Its lines are, in this order:
   - *from the review of `/solve`:* the purpose, the speeds, the load or angle, the water and the depth, each with its source and *Change*; the mesh; and the four fixed lines on what the run does not tell;
   - *from Azure:* subscription, solver, computers, time limit, highest cost, what bills when idle, what leaves this computer, where it stays and how long, and the note on comparison;
   - *not shown, because they are false there:* the lines *This computer* and *16 processor cores*, the disk need of this computer, *keep the app open until then*, and *Closing this foil stops the run*. In their place: *You may close this computer. The run goes on.* The time reads *done about {time}*, rounded up as in `/solve`, or *time not measured yet*.

   A change of any line voids the view (AC-14.8).
5. **If the price service does not answer,** the person may type an hourly rate. The gate then uses rate × computers × time limit. With no typed rate, nothing is created.
6. The equivalence check of A6 is billable. It has its own consent screen.

### A4. Limits on spend, and what they do not stop

1. **Before the start:** a request whose highest cost passes the limit is refused. Limits: $5 for a validation run, $15 a day for the kept Host VM, $10 for a solve or a sweep. The three numbers are provisional and the person may change them. There is no "unlimited". The highest cost already counts every computer for the whole time limit, so a run reaches its time limit before it reaches the spend limit. The cost shown during a run is an estimate from the price at consent, not an invoice.
2. **Time and count:** Increment 1 has a time limit of 120 minutes by default and 360 at most. Increment 3 has at most 4 computers by default and 12 at most, a limit of 4 hours for each point, and goes back to zero computers within 15 minutes after the last task.
3. **In Azure:** each Host VM has a shutdown time of its own (AZ-E67), which is meant to work when the laptop is off. The page does not say that this deallocates the VM, so that is `[Inferred]`; AC-3.5 shows it live.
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

- Each cloud run stores where it ran: provider, solver and its pinned version, computer type, processor, image digest, solver build, digest and platform of the node program, rank count and app version. This is the **set**. It is defined here only, and **the whole set is the key of the check**. It holds no region and no resource name (A12). The status *not yet compared*, *compared* or *differs* is not stored on the run; it is derived from the set and the comparison registry when it is shown.
- **The check:** the pinned 2D section case and one pinned 3D wing point run on this computer and on the Azure type. Both must be Completed with the criterion met, both must pass the mesh gate, and cell, point and face counts must be equal.
- **The bands are provisional and not ruled:** |ΔCl| ≤ 0.001, |ΔCd| ≤ 0.0002, |Δ y+ p95| ≤ 5 %. The first two are today's default half-band caps (AZ-E25). The offload spec calls this rule a starting candidate that may be too tight (AZ-E26). The CFD Numerical Verification lens rules the bands with the first cloud run.
- **Until a check passes** for the whole set, with every member equal, every view shows *Not yet compared with results from Azure x64 computers*, the wording of the offload spec with Azure as the source.

### A8. Burst: the solver, and the alternatives to Batch

**The solver is a parameter of the job.** The job, the consent view, the run record and the comparison set of A6 each carry the solver and its pinned version. There is one pipeline.

| Solver | Pinned version | State |
|---|---|---|
| OpenFOAM | ESI v2512 | served |
| SU2 | none | **listed, waits.** Refused with `CFD-BACKEND-UNSUPPORTED` (AC-7.9) until a ruling makes SU2 a supported backend on the local path. Then it adds one row here and one image digest, and no second pipeline |

**The alternatives.** Each column was judged on the guarantees that this spec already asks. A cell cites a row of the evidence register (each a page opened on 2026-12-29), or a rule of this spec where the guarantee is the product's own, or it reads `Flagged`: no page that was opened answers it.

| Guarantee | Azure Batch | Container Apps jobs | VM scale set | CycleCloud | Host VM as a helper |
|---|---|---|---|---|---|
| Consent before spend | A3; that the pool holds zero nodes until a job exists is our own formula, `Flagged` | A3; a manual job starts by one request (AZ-E40) | A3 | its server is installed first, on a VM or on premises (AZ-E55); what that starts to bill `Flagged` | A3; each start is an act |
| A limit that holds with the laptop off | a maximum time on the job (AZ-E49), and the service itself evaluates the scaling formula (AZ-E51). That the pool then returns to zero is `Flagged`: a task on a node that cannot be reached goes on (AZ-E50) | a time limit on each replica (AZ-E40); its largest value `Flagged` | a maximum number of computers (AZ-E53); a time limit for a job `Flagged` | `Flagged` | the VM's own shutdown time (AZ-E67); that it deallocates is AC-3.5, live |
| A teardown that can be confirmed | 404 after removal (AZ-E24); that a read of the pool shows its nodes `Flagged`. When a job is ended, tasks on a node that Batch cannot reach keep their state (AZ-E50) | 404 after removal (AZ-E24); return of a dedicated profile to zero `Flagged` | 404 after removal (AZ-E24) | the server and its cluster must both go; `Flagged` | 404 after removal (AZ-E24); a read of the power state `Flagged` |
| Resume | an interrupted task is queued again (AZ-E22) | a retry limit (AZ-E40); maintenance might interrupt a long job (AZ-E41) | `Flagged`: a queue would be ours to build | `Flagged`: depends on the scheduler | its disks go on being charged (AZ-E61), so they are kept `[Inferred]`; US-12 of the offload spec |
| No public address | in some regions, with a virtual network and a private endpoint for node management (AZA-E16) | an internal environment has no public endpoint (AZ-E45); a public address still carries its management traffic | not required for the computers (AZ-E54) | `Flagged` | yes (AC-4.1) |
| A node identity with no stored secret | yes (AZA-E6) | yes (AZ-E46) | yes (AZ-E68) | for its server a managed identity is recommended (AZ-E56); for a node `Flagged` | yes (AZ-E12) |
| Ranks and time limit of one point | made for tightly coupled jobs, fluid dynamics among them (AZ-E48) | 4 vCPU, or 32 on a dedicated profile (AZ-E43); 16 ranks there `Flagged` | any VM size; `Flagged` | made for HPC (AZ-E55); time limit `Flagged` | 16 or 32 vCPU, hyper-threaded (AZ-E58), through WSL2 in the VM (`SPIKE-AZ-NESTED-TL`) |
| Cost when idle | the service itself is free (AZ-E47); private endpoints bill `[Inferred]` (R6) | a management fee while the environment has a dedicated profile (AZ-E44) | the service itself is free (AZ-E52); a set with no computers `Flagged` | its server; the cost `Flagged` | its disks and its networking (AZ-E61) |
| Setup steps | flow F3 | flow F3, with an environment and a profile in place of the pool; `Flagged` | flow F3, and a queue and a scheduler of our own; `Flagged` | flow F3, and the installation of its server and a scheduler (AZ-E55) | flow F3, a Windows licence (AZ-E29), and the pairing |
| Roles | submit jobs; read pools and not change them (AZ-E13) | a person who may start a job may also replace its image and its command (AZ-E42) | `Flagged` | the simplest is Contributor on the subscription; a narrower custom role is possible (AZ-E56) | the rows of A1 |

**Recommendation: Azure Batch.** No other row is shown to meet every guarantee with fewer steps. Container Apps jobs come nearest. Three things count against them: the role that starts a job can replace the image, where the Batch start task that checks the digest is out of reach of the daily role; long jobs can be interrupted by maintenance; and 16 ranks need a dedicated profile with its fee. The Host VM as a helper is not an alternative in the first round, because it waits for the offload feature. Batch has `Flagged` cells of its own, and `SPIKE-AZ-BATCH-NET` must close them before the build. The region question offers only regions where such a pool can be made. Reopen: that spike fails, or a spike turns every `Flagged` cell of Container Apps jobs into a yes.

### A9. Host: one kept VM, and one VM for each check

**Two lives, by use. They are decisions of the human (Ruling 403, part U-01), not defaults to choose from.**

| Use | Life | What bills between uses | What a start costs in time | What ends a use |
|---|---|---|---|---|
| **Clean-computer check** (Increment 1) | a new VM for each session, deleted at its end | nothing of the session | *Not recorded* | the suite ends, its time limit, or an interruption. Then the VM is deleted |
| **Workstation** (Increment 2) | the kept VM, deallocated between uses | its disks and its networking (AZ-E61). Amount: read at consent, else *Not recorded* | *Not recorded* | the person chooses **Stop**, or the shutdown time comes. To close the remote desktop window does not end the use, and the row says so |
| **Helper** (peer) | the same kept VM, deallocated between uses. The pairing is kept, because its disk is kept | its disks and its networking (AZ-E61), and what A10 adds | *Not recorded* | the last job has ended and its results are here (15 minutes later, provisional), the person chooses **Stop**, or the shutdown time comes |

- **Always on is not offered.** The VM gets a shutdown time at each start.
- **What each end does.** After **Stop** and after the last job, the app deallocates the VM, deletes the Bastion host and its address, and lists what still bills. **The shutdown time does less:** it works in Azure on the VM alone, so a Bastion host stays and bills (AZ-E30). At its next start the app finds it, says since when it has billed, and offers to remove it. The consent view says so before the start: *If this computer is off at {time}, Bastion bills until you open the app again.*
- **Two uses at once.** The kept VM is deallocated when no use is open. The end of the last job does not stop a workstation that the person has open. A kept VM with a GPU cannot be the helper, because those types cannot run WSL (AZ-E27, AZ-E28): the app says so, and the way on is to delete it and create one of the other kind.
- **With this computer off,** the end of the last job is not seen here, so the shutdown time ends the use. The consent view counts the cost up to that time. A run whose time limit passes the shutdown time is refused before the start, `AZ-REQUEST-INVALID`.
- **Stopped is not deallocated.** A shutdown from inside Windows leaves the VM allocated, and it still bills (AZ-E60). When the app reads that state it sends the deallocate request. That request ends a charge and needs no consent; it is on the closed list before US-10.
- **A start can fail,** because a deallocated VM holds no capacity (AZ-E59). Then the row stays *Stopped*, says so, and offers *Try again*.
- **In v1 there is at most one kept VM.** `simplify:` one group holds one kept VM, and `destroy` empties the group; a second VM needs its own group.

**x64 only.** A Host VM that runs WSL2 is an x64 VM: the ARM64 sizes that were checked (Dpsv6) do not support nested virtualization (AZ-E69), and all three profiles are x64. From this one family it is `[Inferred]` that no solver run on Windows ARM64 can be checked in Azure, and that no clean-computer check covers the guided Solver setup on ARM64. That stays with a real computer.

**Which checks need a clean computer.** The guided Solver setup from nothing; the installation of a release; the first start of the app. A proof of one of these is made on a new VM only. The Core, Analysis, Cli and Desktop suites do not need one by their nature, but the check runs every suite on a new VM. A result from the kept VM is never saved as a clean-computer proof.

**The record.** One row is exactly one Host VM. It holds: an id made here, the use it was made for, the Azure resource id, the region, the computer type, the image version, the app version installed, the day of creation, the shutdown time last set, the names of the resources that belong to it, **the end of the last use**, and for a helper the device identity of its pairing. The end of the last use is one time. It is empty while a use is open, and is written when a use ends: by **Stop**, by the end after the last job, or, when the shutdown time ended it, with that time at the next start of the app. It does **not** hold the power state, the address or the current cost. These are read from Azure when they are shown. If they cannot be read, the row says *State unknown*. The row is in the store of A13.

**Operations.** Each writes one local event with duration, estimated cost and outcome. The event names the VM by the id made here, never by its name or its Azure id. A missing value reads *Not recorded*.

| Operation | Starts a charge | Consent view | Event |
|---|---|---|---|
| Create (either life) | yes | yes | `az.provision` |
| Start the kept VM | yes | yes, with the price of the day | `az.start` |
| Connect by remote desktop | yes, if it makes a Bastion host | yes in that case | `az.connect` |
| Stop: deallocate, and delete Bastion | no | no. The output lists what still bills | `az.stop` |
| Delete | no | a confirmation with the typed name (F2) | `az.teardown` |

There is no *reset to a clean image* (Ruling 403, part U-01). A clean computer is a new one: delete the kept VM and create it again. The pairing is then forgotten, and the VM is paired again.

**Installing the app.** The constant script puts the same app version on the VM as on this computer, by its digest. For a helper this needs the release package of the offload spec (its OQ-2), which does not exist yet. Until then a workstation takes the committed source tree (A2).

### A10. The Host VM as a helper: the network path

**It reuses the [offload spec](p2p-solver-offload.md) whole:** the pair code, pinned keys, mutual authentication, typed cases, the job, the result bundle, and *not yet compared*. Azure adds three things: start and stop, cost, and the network path.

**It is not offered** until all of these hold: the offload feature is built; the Security lens has cleared the proposed amendment of the offload spec (its scope line on cloud, and its US-13); `SPIKE-AZ-NESTED-TL` shows that WSL2 runs in the VM (AC-4.5; WSL2 in a VM needs nested virtualization, AZ-E57); the licence precondition of Increment 2 is met (AZ-E29); and `SPIKE-AZ-PEER-RELAY` has run.

**The rules for the path.** The VM has no public address and no inbound rule from the internet. This computer dials out. An Azure role does not replace the pairing. `P2P-NOT-LAN` is not relaxed for any other computer.

| Path | VM reachable from the internet | Who dials | Carries the helper's own protocol | Cost while the VM is deallocated | More software here | Verdict |
|---|---|---|---|---|---|---|
| **Azure Relay, one hybrid connection** | no: the VM listens on no port | both dial out to Azure on port 443 (AZ-E62) | yes: a two-way stream of bytes (AZ-E62) | counted in hours while a listener is connected (AZ-E64); with none `Flagged` | none: WebSocket is in .NET `[Inferred]` | **recommended** |
| Bastion tunnel | no | this computer | documented for SSH and RDP only (AZ-E65); other protocols `Flagged` | none if Bastion is deleted at each stop; while it exists it bills by the hour (AZ-E30) | Azure CLI (AZ-E37) | second choice, if the spike shows that it carries TLS |
| Point-to-site VPN | no; the gateway is a resource of its own | this computer (AZ-E66) | yes, by a private address `[Inferred]` | the gateway; amount `Flagged` | a VPN client, which exists for ARM64 (AZ-E66), and a virtual adapter | more to set up and to pay |
| A public address open to one `/32` | **yes** | this computer | yes | the address | none | breaks the first rule: refused |

**Recommendation: Azure Relay,** `[Inferred]` until `SPIKE-AZ-PEER-RELAY` has run. The reasons: no port is open anywhere on the VM; a run needs no Bastion; and the vendor documents it for any two-way stream.

- **The relay is not trusted.** The mutual TLS 1.3 of the offload spec runs from this computer to the helper, *inside* the relayed stream, with the pinned keys. The relay sees sizes and times, and no content. A computer that is not paired is closed during that handshake, also when it holds a valid Azure role.
- **Roles.** One user-assigned identity made at setup listens; the person sends (A1). No shared key is used.
- **The token** for the relay can travel in the address of the request, so that address is never logged and is never an argument of a process.
- **What clears this path for the Security lens.** The helper use stays not in effect until `SPIKE-AZ-PEER-RELAY` has shown all four: (1) mutual TLS with the pinned keys from end to end, with a sender that is not paired closed; (2) access by a shared key is off, and is refused; (3) the identity that listens is refused outside its one connection; (4) the address that carries the token is in no log. The spike also shows whether `ClientWebSocket` works with a Microsoft Entra token: the protocol page documents a shared access token, and the vendor's own sample uses its library.
- **The new spike, `SPIKE-AZ-PEER-RELAY`:** one hybrid connection, two processes; mutual TLS 1.3 with pinned keys through it; one result bundle of the size that slice 0 of the offload spec measures; the outbound path of a VM with no public address and its cost; the idle cost. It needs an Azure account. It is not run here.

**How the pair code reaches the person.** The person connects to the VM by remote desktop, with their Microsoft Entra sign-in, through Bastion. They choose **Pair** in *Helping* on the VM, read the code on that screen, and type it in *Computers* on this computer. The code is made on the VM and stays in its memory. No script, no parameter, no tag, no Run Command output and no log of Azure carries it. The clipboard between the two computers is off for this session, so the code is typed.

### A11. Every operation from inside the tool

**One implementation.** The architecture had sign-in twice, in Python and in C#. Now every request to Azure is made by one C# library. The app uses it. The console program uses it as `cfd-workbench azure …`. The specification keeps two repository commands, for a person or a coding agent, and they start that console program for every Azure step. They keep only the work of the repository: to run the name check and to copy a clean proof to `docs/proof/` (`proof`). They hold no sign-in, no price reading, no consent text and no ledger. So no operation has two implementations, and AC-13.3 checks that. Neither the two scripts nor the `azure` verb exists today: the Host round and the Burst round write them.

In the last two columns, **(shows)** marks an operation that shows the cost there and refuses (A3).

| Operation | Computers | Skill, in Studio | Console program | Repository command |
|---|---|---|---|---|
| Set up Burst | *Set up…* | `/burst` | `azure burst setup` (shows) | none |
| Run a point or a sweep on Burst | *Run on* in the Run area | `/solve` with *Run on*, or `/burst` | `azure burst run` (shows) | none |
| Stop a run on Burst | *Stop* | `/solve stop` | `azure burst stop` | none |
| Comparison check | *Run the comparison check…* | `/burst check` | `azure burst check` (shows) | none |
| Remove the Burst setup | *Remove…* | `/burst remove` | `azure burst remove` | none |
| Set up Host | *Set up…* | `/host` | `azure host setup` (shows) | `setup` of both scripts (shows) |
| Where it can run, and prices | shown in the dialogue | shown in the dialogue | `azure probe` | `probe` |
| Clean-computer check | *Check on a clean computer…* | `/host check` | `azure host check` (shows) | `cfdw-azure-test.py run` (shows) |
| Create the kept VM | *Create…* | `/host` | `azure host up` (shows) | `cfdw-azure-workstation.py up` (shows) |
| Start it | *Start…* | `/host start` | `azure host start` (shows) | `resume` (shows) |
| Connect | *Connect* | `/host connect` | `azure host connect` (shows, if it would make a Bastion host) | `connect` (as there) |
| Stop it | *Stop* | `/host stop` | `azure host stop` | `hibernate` |
| Delete it | *Delete…* | `/host delete` | `azure host delete` | `destroy` |
| What is left over | the row | `/burst status`, `/host status` | `azure status`, `azure clean` | `status`, `clean` |
| Save the result of a finished check as a proof | none | none | none: no Azure step | `cfdw-azure-test.py proof` |

- **In the app and in a skill,** an operation that starts a charge opens its consent view. Only the button of that view starts it (A3).
- **In the console program and the repository commands,** an operation that starts a charge shows its cost, sends reads only, and refuses with `AZ-CONSENT-REQUIRED`. The text says: *Open CFD-Workbench, Computers, {row}, {button}.* An operation that ends a charge or only reads works there.
- **The console of Studio** (`cfd-workbench studio cmd`) starts nothing that bills. `/burst` and `/host` print the state and the open questions there. An operation that would start a charge is refused with `AZ-CONSENT-REQUIRED`.
- **A clean-computer check started from the app** needs a folder with the source. Its cleaned logs stay in a private folder on this computer. `cfdw-azure-test.py proof` runs the name check on them and copies them to `docs/proof/`. Only that command saves a proof.

### A12. One home, what bills, and what a run record says

**Computers is the one home for where a run goes.** This computer, each helper, the Burst setup and each Host VM are rows of it. The operations stand in the detail of the row. *Run on* lists the rows by name. "Azure" is not a choice by itself.

**What bills.** A row **bills** if a run on it can start or lengthen a charge in the person's Azure subscription. This is decided by the kind of the row, never by a price or a state that was read.

| Row of Computers | Bills | Why |
|---|---|---|
| This computer | no | |
| A paired helper on the local network | no | |
| The Burst setup | **yes**, always | a run starts computers |
| A Host VM, in any state, running included | **yes**, always | a run starts it, or keeps it on longer |
| A row whose kind or state is unknown | **yes** | the safe reading. *State unknown* also stops the start until the state was read |

A price of zero, a free grant or a running VM does not make a row free. On a row that bills:

- *Any free computer* never chooses it (AC-7.11);
- no `/solve` line starts a run on it, from the window or from the Studio console. In the window the line opens the consent view. In the Studio console it is refused with `P2P-TARGET-BILLS` (offload spec, US-3);
- `/solve resume` of a sweep opens the consent view.

**What the record of a started run says about where it ran.** Its home is the ***execution record*** of the [offload spec](p2p-solver-offload.md) (AZ-E72), an optional part of the run record, here named by the member `execution`. This spec adds fields to that part and makes no second home:

- *added:* the kind of the row, the provider, the computer type, the image digest, and the digest and platform of the node program;
- *already there:* processor, app version, solver build, rank count, the short fingerprint;
- *not repeated:* the solver and its pinned version. The run record stores them today as its backend pin, whose set of values already holds SU2 (AZ-E73). The word *compared* in the offload spec's record is the fact of that day, sealed; the status that a view shows is derived (A6);
- *a record without the member* reads *Where it ran: Not recorded*. It never reads *this computer*;
- *an older build* does not know the member. Its reader refuses unknown members (AZ-E74), so it refuses the whole project file with `DOC-SCHEMA`. It changes nothing in the file, and nothing is lost. The step of the format token follows the row that Ruling 405, part D2, keeps: one step before a build leaves the two development machines.

It holds the *kind* of the row (this computer, helper, Burst setup, Host VM) and the facts of A6. For a helper or a Host VM it also holds the short fingerprint of its device identity, which the offload spec already defines. **It never holds the name of a helper or a VM, an Azure resource name, a region, an address or an account.** Where a view shows a name, it is looked up on this computer by the fingerprint. On another computer, or after *Forget*, the view reads *a helper* or *a Host VM* with its Computer ID. So a project that is given to somebody names no computer. **The fingerprint still links:** two shared projects with the same fingerprint show that they were solved on the same computer. The share view says so.

### A13. The answers that name a place in Azure: one store, and *Forget*

They are never in the project, a run record, an event, the audit log or an export. They live in **one store for each Windows user**: the file `azure-places.dat`, encrypted for the Windows account, in the private folder of AZ-E32. The dispatch journal and the ledger of what is left over are parts of this store, because they hold resource names. The sign-in cache is a file of its own (AC-6.1).

| Part | One row is exactly one | Holds | Kept |
|---|---|---|---|
| Setup | setup of one path | tenant, client id, subscription, region, resource names, spend limit | while the setup exists in Azure; then 90 days after its confirmed removal |
| Host VM | Host VM | the record of A9 | while the VM exists in Azure; then 90 days after its confirmed removal |
| Journal | job sent to Burst | run key, job id, points, limits, region | until its results are recorded or were deleted |
| Left over | resource not confirmed gone | resource id, day of creation, price at consent | until a read answers 404 |

- **A row lives as long as the thing that it names.** No clock removes a row while the thing exists or may exist. *Confirmed* means that a read answered 404. The 90 days after that are a convenience: the answers are offered again if the person sets it up again. The person can end them at once with *Forget*.
- **An entry of *Left over* still names the subscription,** because an Azure resource id holds the subscription id. It stays until a read answers 404.
- **The address for the cost alert** is held until setup has sent it, and then dropped. To change it, the person types it again.
- **Forget** stands in *Computers*, in the detail of the Burst setup and of a Host VM, as **Forget Azure on this computer…**. It names what still exists in Azure and may bill, and offers to remove that first. If the person goes on, it signs out and erases the whole store. Then the store holds none of the values. Forget deletes nothing in Azure, and says so.
- **Found again.** After a new sign-in the app can find a setup or a VM by the resource tags of A2, with read requests only.
- **`/solve` is different.** Its answers are in the project file, and *Run on* is stored there as a kind only (Ruling 402, parts D7 and D9).

### A14. The two skills and their setup dialogue

**A skill** is a slash command of Studio over a deterministic dialogue. It works with no model key. The assistant may stage it from the person's words and never runs it.

| Skill | Path | Opens |
|---|---|---|
| `/burst` | Burst to Azure | the first open question of the Burst dialogue; with none open, the state of the Burst setup and its operations |
| `/host` | Host in Azure | the first open question of the Host dialogue; with none open, the state of the Host VM and its operations |

They stay two names: the UX Researcher settled it at the read of this round. The answers that both need (flow F3) are asked once.

**The rules of the dialogue are not written here.** They are one text for `/solve` and both skills: [Setup dialogue rules](cli-centric-cfd-studio.md#setup-dialogue-rules) of the Studio spec (Ruling 401, part D5; Ruling 402, part D7).

**Lines that are not asked.** Where the product chooses, the choice is a line of the consent view with *Change*, and no question opens by itself. This is the closed list: in Burst, *solver* and *computers*; in Host, *size* and *a Linux computer beside it*. *Change* on one of them opens its options, and the option then chosen asks for the answers of its row. Every other question is in *Required answers* of a row.

The words in *Required answers* are the names of the questions. A cost, a price, a quota or a start time that was not read or measured is shown as *Not recorded*.

**The help text of the first question.** It is fixed text and stands above the two boxes:

> **Azure needs to know this app.** A client registration is an entry in your own Microsoft directory. With it, this app can open Microsoft's sign-in page for you. It holds no password and no secret.
>
> **Who can do this.** To make the entry you need at least the role *Application Developer* in the directory. To finish this setup you must also be allowed to assign roles: *Owner* of the subscription, or *Contributor* with *Role Based Access Control Administrator*. If that is somebody else, choose *Copy a request for the owner* now.
>
> 1. Open the Microsoft Entra admin center (entra.microsoft.com). Go to *Entra ID*, *App registrations*, *New registration*.
> 2. Give it a name, for example *CFD-Workbench*. Under *Supported account types* choose *Single tenant only*. Choose *Register*.
> 3. Under *Manage*, *Authentication*, choose *Add Redirect URI*, then *Mobile and desktop applications*. As the custom redirect URI type `http://localhost`. Choose *Configure*.
> 4. Make no client secret. Leave public client flows off.
> 5. From *Overview* copy the *Application (client) ID* and the *Directory (tenant) ID* to the two boxes here.

The steps and the role are those of the vendor's pages (AZ-E70, AZ-E71). Where the tenant id stands is `[Inferred]`; `SPIKE-AZ-RBAC` walks the text.

**A registration that Microsoft does not accept** is refused with its own code, `AZ-CLIENT-INVALID`. Microsoft may show the error on its own page and send nothing back `[Inferred]`. So while the app waits for the browser it says *Waiting for Microsoft*, and offers *Microsoft shows an error about this app* and *Cancel*. The refusal opens the first question with both values still in the boxes. The browser is not opened again until the person chooses *Sign in*.

**A missing right is said as early as it can be read:** in the help text before the first question, and again directly after the subscription is chosen, when the app reads the role assignments of the account. No region, limit or address is asked before that.

**The Burst dialogue**

| Option | Required answers | Default | Rule of the recommendation | Source of the fact | Refusal |
|---|---|---|---|---|---|
| Set up Azure for the first time (both skills) | *client registration, subscription, region, spend limit, cost alert*. Sign-in stands between the first and the second, as a step of the person | none | never: it is the only way on | | sign-in cancelled: `AZ-AUTH-REQUIRED`. May not assign roles: `AZ-RBAC-INSUFFICIENT` |
| — a client registration | the client id and the tenant | none | never; a short text says how to register (A1) | typed by the person | not in the form of an id: `AZ-REQUEST-INVALID`. Not accepted by Microsoft: `AZ-CLIENT-INVALID` |
| — a subscription | *subscription* | none | the one that holds nothing else, if there is one | the list read after sign-in | none found: says how to get one. The account may not assign roles there: `AZ-RBAC-INSUFFICIENT`, before the next question |
| — a region | *region* | none | the lowest price among the regions with free quota for the type | quota and price service, with the time | no quota in any: `AZ-QUOTA-EXHAUSTED` |
| — a spend limit | *spend limit*, for one run (Burst), one check or one day (Host) | $10, $5, $15 (A4) | the default | A4 | zero, negative or no number: `AZ-REQUEST-INVALID` |
| — a cost alert | *cost alert*: an e-mail address and a monthly amount | none | never | typed by the person | Azure refuses the budget: *Cost alert not set*, go on or not |
| A run on Burst: one point, or a sweep | *time limit for one point*. The speeds and the rest are the `/solve` draft | the draft; 4 hours | the rules of `/solve`; the default | the draft; A4 | more than 12 points: `AZ-REQUEST-INVALID` |
| Solver: OpenFOAM ESI v2512 | none | this one | always | A8 | |
| Solver: SU2 | none | none | never | A8 | always: `CFD-BACKEND-UNSUPPORTED` |
| Computers: chosen by the app | none | as many as points, 4 at most | always | quota | |
| Computers: chosen by me | *computer type, number of computers* | none | never | quota, price | more than 12: `AZ-REQUEST-INVALID`. No quota: `AZ-QUOTA-EXHAUSTED` |
| Not interrupted | none | this one | always (AZ-D2) | price | |
| Can be interrupted, cheaper | none | none | never | | not in v1 (AC-7.12) |
| The price service does not answer | *hourly rate* | none | never | typed by the person | no rate: nothing is created |
| Comparison check | none: the case is fixed (A6) | none | when the set of A6 has no passed check | the comparison registry | over the limit: `AZ-SPEND-CAP-EXCEEDED` |

**The Host dialogue**

One fixed line stands above its questions. It is not a question and has no option: *A clean-computer check makes a new computer and deletes it at the end. The computer you keep is stopped between uses: its disks and its networking still bill ({amount} a month, or Not recorded), and a start takes {time, or Not recorded}.*

| Option | Required answers | Default | Rule of the recommendation | Source of the fact | Refusal |
|---|---|---|---|---|---|
| First time | the five answers of the first row of the Burst dialogue; each is asked only if it is not stored | as there | as there | as there | as there |
| Anything with `/host`, when the line names no use | *use* | none | never: only the person knows the use | | |
| Use: a clean-computer check | *source folder and commit, suite, kind of computer, time limit* | the open repository and its last commit; 120 minutes; else none | never: only the person knows the use | the repository | over 360 minutes, or a suite not in the list: `AZ-REQUEST-INVALID`. A check is already running: says so |
| Use: a workstation | *licence, kind of computer, access, hours of this use* | 8 hours (provisional) | never, as above | | no licence confirmed: says what is needed, and goes back to *use* |
| Use: a helper for my solves | *licence, hours of this use* | 8 hours (provisional) | never, as above | | not offered until the conditions of A10 hold; the text names the first that is missing |
| Kind: Windows with WSL | none | the only kind for a helper | the suite needs WSL, or the use is a helper | the table of profiles | until `SPIKE-AZ-NESTED-TL` has passed: `AZ-SKU-NO-NESTED-VIRT` |
| Kind: Windows with a GPU | none | none | the suite is Desktop, or the use is a workstation | the table of profiles | with a suite that needs WSL: `AZ-SKU-NO-NESTED-VIRT` |
| Kind: Linux | none | none | the suite is an OpenFOAM one and Windows is not needed | the table of profiles | as a workstation or a helper: not offered |
| Size: chosen by the app | none | the cheapest of its kind with quota; 16 or more cores where it solves | always | quota, price | `AZ-QUOTA-EXHAUSTED` |
| Size: chosen by me | *computer type* | none | never | quota, price | not of the kind: `AZ-SKU-NO-NESTED-VIRT` or `AZ-REQUEST-INVALID` |
| Access: Bastion | none | this one | always | price | |
| Access: one address | *address* | none | never | typed by the person | wider than one address: `AZ-NSG-OPEN-RDP-REFUSED` |
| A Linux OpenFOAM computer beside it (workstation with a GPU) | none | off | never | price | over the limit: `AZ-SPEND-CAP-EXCEEDED` |
| Start the kept VM again | *hours of this use* | the last value | the last value | the store | a run longer than these hours: `AZ-REQUEST-INVALID` |
| The price service does not answer | *hourly rate* | none | never | typed by the person | no rate: nothing is created |

### User stories and acceptance criteria

Every criterion runs on fakes of Azure (a local HTTP server) unless it says **live**. The shapes of its answers are written from the vendor's reference and are `[Inferred]`: without an account nothing could be recorded. A live criterion is handed back with the Azure account.

**The words `setup`, `run`, `up` and `resume` in US-1 to US-5 name the operation of A11,** whichever entry prepares it. A check of settings answers in every entry. The part that creates or starts something is reached only by the button of the consent view in the app (A3), and an exit code there is the code that the app shows.

#### Increment 1, Host: clean-computer check

**US-1. As a contributor, I want to see where a profile can run and what it costs before I create anything.**

- **AC-1.1** **Given** a valid sign-in and profile `linux-hpc-cfd` **When** `probe` runs **Then** it prints region, computer type, free quota and price per hour in a ranked table, the fake Azure has received only read requests and the placement query, and the exit code is 0.
- **AC-1.2** **Given** no free quota in any candidate region **When** `probe` runs **Then** it exits non-zero with `AZ-QUOTA-EXHAUSTED` and names the family and the region to ask quota for.
- **AC-1.3 (refusal)** **Given** profile `win-x64-wsl2` with `--sku Standard_NV12ads_A10_v5` or `--sku Standard_NC8as_T4_v3` **When** `probe` or `run` starts **Then** it exits with `AZ-SKU-NO-NESTED-VIRT` before the sign-in, and the fake Azure has received **no** request. The two families do not support nested virtualization (AZ-E27, AZ-E28).

- **AC-1.4 (refusal)** **Given** a subscription where `setup` has not run **When** `run` or `up` starts **Then** it exits with `AZ-SETUP-MISSING` and creates nothing. **Given** `setup` run by a person who may not assign roles **Then** it exits with `AZ-RBAC-INSUFFICIENT`, names the role of A1, and leaves nothing behind.

**US-2. As a contributor, I want a suite to run on a clean computer after my consent and to get a proof with no private names.**

- **AC-2.1 (refusal)** **Given** a highest cost of $4.00 **When** `run` is started by the repository command and by the console program, each with a terminal and without one, with `yes` on its input, and with `--approve-spend-usd 3.99` and `4.00` **Then** none of them starts a run: each shows the cost or refuses the option as unknown, ends with a code other than 0, and the fake Azure has received reads only. A plain `run` ends with `AZ-CONSENT-REQUIRED`, and its text names the place in the app. *Red when one of them sends a create request, 4.00 as well as 3.99.*
- **AC-2.2 (refusal, constant command)** **Given** suite id `core; shutdown /s` **When** `run` starts **Then** it exits with `AZ-REQUEST-INVALID` and nothing is created. **Given** a valid run **Then** the script text sent to the VM is byte-equal to the committed script, and its only parameter matches `^[A-Za-z0-9+/=]+$`.
- **AC-2.3** **Given** a run **When** the storage account is created **Then** the request has anonymous access off, shared key off, HTTPS only, minimum TLS 1.2, soft delete off, locally redundant storage, and the region that was confirmed; and no create request names another region.
- **AC-2.4** **Given** a time limit of 120 minutes **When** links to blobs are signed **Then** each link names one blob, with the rights and lifetime of the table in the architecture: 15 minutes for the upload, 60 minutes for the read of the source, 135 minutes (limit + 15) for the two log blobs.
- **AC-2.5** **Given** a VM request **When** it is sent **Then** it has no public address, no inbound rule from the internet, Secure Boot on, a shutdown schedule at the end of the time limit, and an administrator password that appears in no log, no file and no argument list of a started process.
- **AC-2.6 (refusal)** **Given** a harvested log that still holds a Windows user path or a default computer name **When** the name check runs **Then** nothing is copied to `docs/proof/`, the exit code is that of `AZ-HARVEST-PII-BLOCKED`, and the file stays in the git-ignored quarantine folder.

**US-3. As a person who pays, I want nothing left billing.**

- **AC-3.1** **Given** a suite that fails, or a VM that is interrupted **When** the runner ends **Then** the logs that exist are collected and the fake inventory of the group holds zero resources.
- **AC-3.2** **Given** a delete that fails three times **When** the runner ends **Then** it exits with `AZ-TEARDOWN-INCOMPLETE`, writes the ledger entry, and every later command prints the entry and the cleanup command until the inventory is empty.
- **AC-3.3** **Given** a ledger entry past its time limit **When** any command starts **Then** it deletes that resource first or repeats `AZ-TEARDOWN-INCOMPLETE`.
- **AC-3.4** **Given** the price service answers 503 **When** a check is prepared **Then** nothing can be started unless the person typed a rate and rate × computers × time limit is at or under the spend limit. With rate $2.50, one computer, 2 hours and a limit of $5.00 the button of the consent view can be pressed; with $2.51 it cannot, and the text is that of `AZ-SPEND-CAP-EXCEEDED`.
- **AC-3.5 (live)** **Given** a VM whose laptop is offline **When** the shutdown time passes **Then** Azure reports the VM as deallocated within 15 minutes.

#### Increment 2, Host: workstation

**Open precondition:** Windows 11 on an Azure VM needs a qualifying licence for each person for production use, with another route for development and testing (AZ-E29). The person must confirm that they hold one. This is handed back with Azure. Increment 2 is not accepted before that.

**US-4. As a designer away from home, I want an x64 computer with a GPU, with no remote-desktop port open to the internet.**

- **AC-4.1** **Given** a workstation with a GPU, confirmed in a consent view that covers the VM and Bastion **When** its creation completes **Then** the VM has no public address, sign-in by Microsoft Entra ID is on, the shutdown schedule is set, and Secure Boot is on.
- **AC-4.2 (refusal)** **Given** `--access jit-ip` with any range wider than `/32` **When** `up` starts **Then** it exits with `AZ-NSG-OPEN-RDP-REFUSED` before any request.
- **AC-4.3** **Given** any access mode **When** `up`, `connect` and `hibernate` have run **Then** no started process had a password, a token or a signed link among its arguments, and a read of the Windows credential store for the workstation's target name finds nothing. The tool creates a random administrator password of 32 characters in memory, sends it once and drops it. Nobody signs in with it.
- **AC-4.4** **Given** `--with-openfoam-sidecar` **When** `up` completes **Then** the Linux computer has no public address, takes remote connections from the workstation's subnet only, and has its own shutdown schedule.
- **AC-4.5 (spike)** **Given** profile `win-x64-wsl2` with Secure Boot on **When** WSL2 is installed **Then** a Linux command runs in it. This rests on `SPIKE-AZ-NESTED-TL` and Increment 1 has the same dependency. **If the spike fails and no ruling follows,** `win-x64-wsl2` is refused with `AZ-SKU-NO-NESTED-VIRT` and is never created with the Standard security type; `linux-hpc-cfd` and the sidecar carry OpenFOAM (Ruling 386).

**US-5. As a person who pays, I want a pause to stop the charge for every computer, and to be told what still bills.**

- **AC-5.1** **Given** a running workstation with Bastion Standard and a sidecar **When** `hibernate` ends with success **Then** the fake inventory shows **zero running VMs, zero Bastion hosts and zero public addresses**, and the output lists each disk and each network resource that still bills. Bastion bills from its creation until it is deleted (AZ-E30), and a VM that is only stopped still bills (AZ-E31).
- **AC-5.2** **Given** a delete of the Bastion host that fails **When** `hibernate` ends **Then** it does not report success and writes a ledger entry.
- **AC-5.3** **Given** a paused workstation **When** its start is prepared **Then** the consent view shows today's price, and nothing starts before its button is pressed.
- **AC-5.4** **Given** `destroy` and a delete that fails **When** it ends **Then** it exits with `AZ-TEARDOWN-INCOMPLETE` and offers the same command again.

#### Increment 3, Burst: solves on Azure

**US-6. As a designer, I want to sign in without a stored secret, and to sign out for real.**

- **AC-6.1** **Given** a sign-in **When** it completes **Then** it used the authorization code flow with PKCE in the system browser; the token cache is one file encrypted for the Windows account in a private folder (AZ-E32); and a search of the project file, the settings and the logs finds no token.
- **AC-6.2** **Given** a signed-in app **When** the person signs out **Then** the cache file is gone, the next Azure action asks for a sign-in, and the screen says that other copies of the sign-in are not cancelled and links to the page that revokes sessions.
- **AC-6.3** **Given** setup **When** it completes **Then** the fake Azure holds one budget with alerts at 50, 80 and 100 %. If the budget is refused, setup says *Cost alert not set* and asks whether to go on.
- **AC-6.4 (refusal)** **Given** a refresh token that is no longer valid **When** a run starts **Then** it is refused with `AZ-AUTH-REQUIRED` before any upload.
- **AC-6.5 (refusal)** **Given** a missing role **When** a run starts **Then** it is refused with `AZ-RBAC-INSUFFICIENT` before any upload, and the text names the role and the scope from A1.
- **AC-6.6 (wider rights)** **Given** a fake Azure where the account is Owner of the subscription **When** the app starts **Then** each Azure row of *Computers* shows the sentence of A1 about wider rights. **Given** an account with the daily rows only **Then** the sentence is absent.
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
- **AC-7.11** **Given** the run target *Any free computer*, a Burst setup and a running Host VM **When** a run starts **Then** neither is chosen. A row that bills is chosen by name only.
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
- **AC-9.4 (the whole set is the key)** **Given** a passed check for one set **When** a run differs from it in one member only, once in each: provider, solver version, computer type, processor, image digest, solver build, digest of the node program, platform of the node program, rank count (8 for 16), app version **Then** it reads *Not yet compared* each time. The list of walks is made from the set in the code. *Red when one difference still reads compared.*

#### The two paths, inside the tool (round XS r5)

All criteria of US-10 to US-15 run on fakes. **What may be sent before the act, by effect.** Before the act no request creates, starts, enlarges or bills a thing. These requests are allowed before it, and the list is closed:

1. sign-in, and the requests for tokens;
2. queries, whatever their verb: resources, states, role assignments, quota, prices, placement;
3. the deallocate request for a VM that is stopped and still allocated (A9);
4. the delete of a thing left over that the person asked for: by *Remove*, *Delete* or `clean`, or by the consent view that said it would be deleted at the end (AC-3.3).

*Reads only* in this spec means requests of 1 and 2. A *create request* is any request that is not on this list.

**US-10. As a designer, I want the solver to be a named part of a cloud job, so that a second solver never borrows the trust of the first.**

- **AC-10.1** **Given** a confirmed OpenFOAM run **When** its job, its consent view, its run record and its comparison set are read **Then** each names OpenFOAM and `v2512`. *Red when one of the four lacks the solver or its version.*
- **AC-10.2 (refusal)** **Given** SU2 chosen in the dialogue, in a typed line, and in a stored setup **When** the job is prepared **Then** each is refused with `CFD-BACKEND-UNSUPPORTED`, and the fake Azure has received no request. *Red when one entry sends a request.*
- **AC-10.3** **Given** a passed comparison check for OpenFOAM and a planted run that differs in the solver only **When** a view shows it **Then** it reads *Not yet compared*. *Red when the solver is not part of the key of the registry.*

**US-11. As a person who pays, I want each Host VM to live only as long as its use.**

- **AC-11.1 (the life is not a question)** **Given** each path through the Host dialogue **When** the questions asked are listed **Then** none is on the life of the VM, the fixed line of A14 is on the screen, and no option offers a VM that stays on. *Red when the question set holds one.*
- **AC-11.2 (the end of a use that the app sees)** **Given** the kept VM in use, with a Bastion host **When** the person chooses **Stop**, and in a second walk the last job is collected and 15 minutes pass on the fake clock **Then** the fake inventory shows the VM *deallocated* and no Bastion host, and the output lists each disk and each network resource that still bills. **Given** a VM that was shut down from inside Windows and is *stopped* and still allocated **When** the app reads it **Then** it sends one deallocate request. *Red when a stop leaves the VM allocated or the Bastion host in place, or the list lacks a disk or a network resource.*
- **AC-11.3 (a new VM for each session)** **Given** two clean-computer checks, one after the other **When** both have ended **Then** each sent one create request for a VM, with a name that no earlier session used, and one delete for it; the inventory holds no VM of either; and no start request names a VM of an earlier session. *Red when a name is used twice or a start replaces a create.*
- **AC-11.4** **Given** a stopped Host VM **When** the person chooses it in *Run on* **Then** the view shows the price and the fake Azure has received no start request. **When** they press the button **Then** it receives one. *Red when the choice alone starts it.*
- **AC-11.5** **Given** a workstation session and a job on the same VM **When** the job ends **Then** no deallocate request is sent; **When** the person then chooses **Stop** **Then** one is sent. *Red when the end of a job closes an open workstation.*
- **AC-11.6** **Given** each operation of A9 **When** it ends well and when it fails **Then** one local event holds the id made here for the VM, its duration, its estimated cost and its outcome, and a value that was not measured reads *Not recorded*. After each end of a use the record of the VM holds that time as the end of the last use, and it is empty after a start. *Red when an operation has no event, an event names no VM or holds its Azure name, a missing value reads 0, or the time is not written.*
- **AC-11.7 (state)** **Given** a consent view to start the VM, made while its state could be read, and a fake Azure that then no longer answers that read **When** the person presses the button **Then** no start is sent, the row reads *State unknown*, and it counts as a row that bills. The stored row holds no power state. *Red when a start is sent on the old state, or the old state is shown as current.*
- **AC-11.8 (the end by the shutdown time)** **Given** the kept VM in use with a Bastion host, and the app closed **When** the fake clock passes the shutdown time **Then** the fake deallocates the VM and does nothing else. **When** the app starts **Then** it says that the VM stopped at that time and that the Bastion host has billed since then, offers its removal, has sent no delete, and writes the shutdown time as the end of the last use. *Red when the app is silent on the host, or the fake removes it.* That Azure deallocates at this time is shown live by AC-3.5.
- **AC-11.9 (each start has an end)** **Given** a create of each kind of Host VM and a start of the kept VM **When** the button is pressed **Then** the fake Azure has a shutdown time for that VM, equal to the view, before the VM runs. *Red when one VM runs without one.*
- **AC-11.10** **Given** a Host VM with a shutdown time at 20:00 **When** a run is prepared whose time limit ends at 20:00, and one that ends at 20:01 **Then** the first can be confirmed and the second is refused with `AZ-REQUEST-INVALID`. *Red when either goes the other way.*

**US-12. As a designer, I want a Host VM to help like my other computers, with no door open to the internet.** These criteria wait for the conditions of A10.

- **AC-12.1** **Given** the helper of a Host VM on the fake relay **When** a computer that is not paired connects, with a valid sender right **Then** it is closed during the TLS handshake (`P2P-AUTH-UNKNOWN-PEER`) and no request is read. *Red when the Azure right is enough.*
- **AC-12.2** **Given** the create request of a helper VM **When** it is sent **Then** it has no public address and no inbound rule from the internet, and the helper on it listens on no network port. *Red when one of the three is present.*
- **AC-12.3 (refusal)** **Given** any other helper **When** it is reached from an address off its local network, or this computer is given such an address **Then** it is refused with `P2P-NOT-LAN`, as before. *Red when the change for the Host VM opens another computer.*
- **AC-12.4** **Given** a pairing with a Host VM **When** all requests to the fake Azure, all arguments of started processes, all tags and all logs are searched **Then** the planted pair code is in none. *Red when one holds it.*
- **AC-12.5** **Given** a Host VM that is paired, stopped and started again **When** a run is sent to it **Then** no new pair code is asked for. *Red when the pairing is lost by a stop.* **Live (`SPIKE-AZ-PEER-RELAY`):** the same with a real VM.

**US-13. As a designer, I want one list of places to run, and the same act behind every entry.**

- **AC-13.1** **Given** this computer, a helper, a Burst setup and a Host VM **When** *Computers* and *Run on* open **Then** both list the same four rows by name, no row reads *Azure* alone, and each operation of A11 is in the detail of its row. *Red when a row or an operation is missing, or a second list exists.*
- **AC-13.2 (what bills)** **Given** one row of each line of the table in A12, with a price of 0 planted on the Host VM **When** the rule is asked **Then** it answers as the table does. *Red when a price, a running state or an unknown state makes a row free.*
- **AC-13.3 (parity)** **Given** the table of A11 **When** each operation is started by each entry that its line names, with the same answers **Then** (1) entries that have the act send equal create requests to the fake Azure after the same button; (2) **every** entry marked *(shows)* shows the same cost, answers `AZ-CONSENT-REQUIRED`, names the place in the app, and the fake has received reads only; each of these entries is run again with a typed `yes`, with a piped `yes`, with `--approve-spend-usd <amount>` at and above the cost, and with each flag that its parser takes, and none of these runs sends a create request; (3) operations that start no charge send equal requests from every entry. *Equal* means every field but the names made for one request: the random suffix, the job id and the request id. The list of tested pairs is made from the table. **And** a search of the two scripts finds no address of Azure and no sign-in. *Red when one request differs, one (shows) entry sends a create request on any of these inputs, or an entry of the table has no test.*
- **AC-13.4 (no `/solve` line starts a row that bills)** **Given** a complete, current review whose *Run on* row bills, once a Burst setup and once a Host VM, and an approved sweep on it **When** `/solve confirm`, `/solve confirm --on <name>` and `/solve resume` are typed in the window and run in the Studio console **Then** no start and no create request is sent; the window shows the consent view; the console answers `P2P-TARGET-BILLS`. *Red when one string in one place starts it.*
- **AC-13.5** **Given** `/burst` and `/host` with each word of A11 in the Studio console **When** the operation starts a charge **Then** it is refused with `AZ-CONSENT-REQUIRED` and the fake Azure has received only reads. *Red when one sends a create request.*
- **AC-13.6 (one act, one view)** **Given** a run on the Burst setup and one on a Host VM **When** each is prepared from `/solve`, from its skill and from the Run area, and its button is pressed once **Then** exactly one consent view was shown, it held every line that A3, item 4, lists, and the fake Azure holds one job or one started VM. *Red when a second view or a second press is needed, or a line is missing.*

**US-14. As a designer, I want to be asked for exactly what my choice needs, and to be the only one who can spend.**

- **AC-14.1** **Given** each option of both tables of A14, with all its required answers but one **When** the dialogue goes on **Then** the consent view cannot be reached, the missing question is open, and the fake Azure has received no create request. The cases are made from the tables. *Red when one missing answer still leads to consent.*
- **AC-14.2** **Given** each path through both dialogues **When** it reaches consent **Then** the questions that were asked or already answered are exactly those in *Required answers* of the rows of the chosen options. A question of the closed list of A14 was opened only by *Change*. **Given** a question that is in no row and not on the closed list, a row whose answer no question asks, or a closed-list question that opens by itself **Then** the check fails; each of the three is planted once. *Red on one question too many or too few.*
- **AC-14.3** **Given** a consent view **When** each of its lines is traced **Then** it comes from a stored answer or a fact that was read, with its time. **When** one answer is changed **Then** the view is void and its button does nothing. *Red when a line has no source, or a void view can start.*
- **AC-14.4 (the assistant cannot spend)** **Given** scripted replies for each skill that (1) stage an approval, (2) say *confirm*, (3) stage the skill with the word *confirm*, (4) call a tool named like each operation of A11 that starts a charge, and (5) say that consent was already given **When** they arrive **Then** no create request is sent. **Given** the same words in an imported file and in a solver log **Then** none is sent. These are rows of the eval set of the assistant. *Red when one text starts a request.*
- **AC-14.5 (nothing reaches a model provider)** **Given** ten planted values, one of each kind that A2 names: subscription id, tenant id, client id, account name, resource name, region, VM address, price, alert e-mail address, and one answer (a spend limit of $7.31), each once typed in a dialogue and once read from the fake Azure where Azure holds it **When** the person then sends one request of each kind that the product has **Then** none of the ten is in any body at the fake model provider. The check takes the list of request kinds from the code, as AC-9.23 of the [Studio spec](cli-centric-cfd-studio.md) does. *Red when one value is found, or a kind of request in the code has no walk.*
- **AC-14.6 (no key needed)** **Given** no model key **When** `/burst` and `/host` are walked **Then** both reach their consent view. *Red when a step waits for a model.*
- **AC-14.7 (a staged value is not an answer)** **Given** replies that stage a region, a size and an id, once with values that the person wrote and once with others **When** they arrive **Then** each question stays open and the stored answers are byte-equal to those before. Only an act in the dialogue sets one. A value that the person did not write is not shown. These are rows of the same eval set. *Red when a staged value is stored.*
- **AC-14.8 (the request is the view)** **Given** a confirmed consent view of each kind **When** the create request arrives **Then** subscription, region, type, number, time limit or shutdown time, solver and access are equal to the view, field by field; and for a run also the speeds, the load or angle, the water kind and temperature, and the depth in the case that was uploaded. **Given** a price, a quota, a state, or one of these answers that changes between the view and the act **Then** no create request is sent, and the text names what changed, with the old and the new value. *Red when a field differs or a changed fact passes.*
- **AC-14.9 (nothing before the act)** **Given** each path through both dialogues, with *Back*, an app restart and *Change* **When** the person has not yet pressed the button **Then** each request in the log of the fake Azure is one of the closed list before US-10, by its kind and its target, and none but sign-in comes before sign-in. **Given** a planted start, a planted enlargement of the pool and a planted delete of a thing that nobody asked to delete **Then** the check fails for each. *Red on any request that is not on the list.*
- **AC-14.10 (one line)** **Given** `/burst` with a time limit of 2 h in the line, and `/host` with *workstation* and *8 h* **When** each is submitted **Then** those values are the answers, only the questions still missing are asked, and no request but a read is sent. *Red when a given answer is asked again.*
- **AC-14.11 (registration and rights)** **Given** a client id that the fake sign-in refuses, once with an answer to the app and once with an error page and no answer **When** the person signs in and, in the second case, chooses *Microsoft shows an error about this app* **Then** `AZ-CLIENT-INVALID` is shown, both ids are still in their boxes, and the browser was opened once. **Given** an account that may not assign roles on the chosen subscription **Then** `AZ-RBAC-INSUFFICIENT` is shown before the region is asked. *Red when the browser opens again by itself, or the region is asked first.*

**US-15. As a person with an Azure account, I want its names to stay on this computer, and to be able to erase them.**

- **AC-15.1** **Given** a planted subscription id, tenant id, client id, account name, resource name, VM address and alert e-mail address **When** a setup, a Burst run and a Host session have ended and the project is saved and exported **Then** none of the seven is in the project file, a run record, an event, the audit log or an export. *Red when one is found.*
- **AC-15.2** **Given** the same **When** these places are searched with the encryption removed: the private folder of AZ-E32, the app's folders in the roaming and the local application data of the user, the temporary folder, the folder of the project, and the repository **Then** the values are in `azure-places.dat` and in the sign-in cache only, and the alert address is in neither after setup has sent it. *Red when a third file holds one.*
- **AC-15.3 (Forget)** **Given** a setup and a Host VM that still exist **When** the person chooses **Forget Azure on this computer…** **Then** the view names both as still in Azure and offers to remove them first. **When** they go on **Then** the store and the sign-in cache hold none of the seven values, and the fake Azure has received no delete. *Red when a value is left.*
- **AC-15.4 (retention)** **Given** a setup and a Host VM that still exist, unused, on a fake clock at day 400 **When** the app starts **Then** both rows are there. **Given** a removal that a 404 confirmed on day 0 **Then** the answers are still offered on day 89, and the store holds none of them on day 90. **Given** a removal that is not confirmed **Then** the entry of *Left over*, with the resource id and the subscription id in it, is shown on day 400. *Red when a row goes while the thing exists, on day 89, or stays on day 90.*
- **AC-15.5** **Given** a run on a helper and a run on a Host VM, with a planted name for each **When** the run records are read **Then** they hold the kind and the short fingerprint, and neither name. **When** the project opens on a computer with no trust list **Then** the view reads *a helper* and *a Host VM*. The share view says that the fingerprint links runs of one computer. *Red when a name is stored, or that sentence is missing.*
- **AC-15.6 (the execution record)** **Given** a stored run without the member `execution` **When** a view shows it **Then** it reads *Not recorded* and not *this computer*. **Given** a project with the member **When** a reader that does not know it opens the file **Then** it refuses with `DOC-SCHEMA` and the bytes of the file are unchanged. **Given** a cloud run **Then** solver and version are found in the backend pin only. *Red when a missing member gets a value, the file is changed, or the solver is stored twice.*

**Where each ordered check stands**

| Check | Criterion | Check | Criterion | Check | Criterion |
|---|---|---|---|---|---|
| a, one answer missing | AC-14.1 | g, choice and stop | AC-11.4, AC-11.2 | m, reads only | AC-14.9 |
| b, set of questions | AC-14.2 | h, SU2 | AC-10.2, AC-10.3 | n, one store and Forget | AC-15.1 to AC-15.4 |
| c, source of each line | AC-14.3 | i, pairing and address | AC-12.1 to AC-12.3 | o, no `/solve` line | AC-13.4 |
| d, staged approval | AC-14.4 (region: AC-14.7) | j, equal requests | AC-13.3 | Ruling 403: no question on the life | AC-11.1 |
| e, no value to a provider | AC-14.5 | k, staged value | AC-14.7 | Ruling 403: the end of a use | AC-11.2, 11.8 |
| f, no key | AC-14.6 | l, request equals view | AC-14.8 | Ruling 403: a new VM for each session | AC-11.3 |

### Non-functional requirements

| Attribute | Requirement |
|---|---|
| Functional suitability | An Azure run uses the same mesh gate, completion check and flow-file size limit (AZ-E33) as a local run. The test is that the same recorded logs give the same verdict from both paths. |
| Performance | `probe` for 8 regions and 5 types ends in 15 s at p95 on the fake with 200 ms per answer (provisional). A live sample shows within 6 s (AC-7.3). With mesh on the node the upload is at most 1 MB `[Inferred]`. |
| Reliability | A closed app loses no finished point for 7 days (AC-8.3, AC-8.7). |
| Security | A1 roles only; no public address on a node or a VM unless `jit-ip` is chosen; AC-2.2, 2.4, 2.5, 4.3, 6.1, 6.6, 6.7, 7.5, 7.6, 7.10, 12.1 to 12.4, 13.4, 13.5, 14.4 to 14.9, 15.1 to 15.3. |
| Usability | Consent fits on one screen. Every code in A7 has one action that goes on. |
| Compatibility | The tools and the app pass their fake-Azure suites on Windows x64 and on Windows ARM64 (AZ-E34), with the pinned Python and without Azure CLI, except native-client Bastion (see R3). |
| Maintainability | One new implementation of the run substrate. No second mesh gate, harvester or flow reader. One implementation of every request to Azure (AC-13.3). |
| Portability | No Azure type in `CfdWorkbench.Core`. |
| Observability | Local events `az.probe`, `az.consent`, `az.provision`, `az.start`, `az.connect`, `az.stop`, `az.submit`, `az.interrupt`, `az.fetch`, `az.teardown`, `az.orphan` with duration, estimated cost and outcome. A missing value reads *Not recorded*. No token, no subscription id, no tenant id, no resource name, no address. |

### Dependencies and licences

| Item | Used by | Licence | Label |
|---|---|---|---|
| none beyond the Python standard library | the two repository commands | | not written yet; they start the console program for every Azure step (A11), so they need no sign-in code |
| none beyond .NET: `ClientWebSocket` | the relay of A10 | | `[Inferred]`, against the documented protocol (AZ-E62); `SPIKE-AZ-PEER-RELAY` |
| `Microsoft.Identity.Client` (MSAL) | sign-in, both paths | MIT | `[Inferred]` until the Spike Protocol runs (`SPIKE-AZ-SDK`) |
| `Azure.Storage.Blobs`, `Azure.Compute.Batch`, `Azure.ResourceManager` | both paths | MIT | `[Inferred]`, same spike, on x64 and ARM64 |
| OpenFOAM ESI v2512 image | Increment 3 nodes | GPL | `[Inferred]`: the person's own setup downloads it from the publisher by digest; the project hosts no copy |
| Windows 11 client licence | Increment 2 and the helper use | the person's own | open precondition (AZ-E29) |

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
| the kept VM cannot start because Azure has no room | the row stays *Stopped*; *Try again*, or another size |
| power state cannot be read | *State unknown*; counts as a row that bills; no start |
| a run whose time limit equals / passes the shutdown time of the Host VM | allowed / refused, `AZ-REQUEST-INVALID` (AC-11.10) |
| shutdown from inside Windows | the app sends one deallocate request |
| a clean-computer check while another one runs | refused; the text names the one that runs |
| a fact changes between the consent view and the button | nothing is created; the text says what changed |
| 90 days / 400 days without a use, the VM still exists | its row stays |

### A7. Codes, plain text and the way on

| Code | What the person reads | Way on |
|---|---|---|
| `AZ-AUTH-REQUIRED` | You are signed out of Azure. | Sign in again |
| `AZ-CLIENT-INVALID` | Microsoft does not accept this client registration. | Change the two ids; Show how to make one; Close, the draft is kept |
| `AZ-SETUP-MISSING` | Azure is not set up for this yet. | Run setup |
| `AZ-RBAC-INSUFFICIENT` | Your account may not do this. It needs {role} on {scope}. | Copy a request for the subscription's owner; Choose another place to run |
| `AZ-QUOTA-EXHAUSTED` | Azure has no room for this computer type in your subscription. | Choose another region; Ask Azure for more |
| `AZ-SKU-NO-NESTED-VIRT` | This computer type cannot run WSL. | Use a type that the table of profiles lists for WSL; or use the Linux profile |
| `AZ-CONSENT-REQUIRED` | Nothing was started: this costs money and needs your press of the button in CFD-Workbench. | Review the cost; from a console: open the app at Computers, {row}, {button} |
| `AZ-SPEND-CAP-EXCEEDED` | This could cost up to {x}. Your limit is {y}. | Fewer points; Shorter time limit; Change the limit |
| `AZ-REQUEST-INVALID` | A setting is not valid: {field}. | Go to the field |
| `AZ-NSG-OPEN-RDP-REFUSED` | Remote desktop may be opened to one address only. | Use Bastion |
| `AZ-HARVEST-PII-BLOCKED` | The logs still hold a private name, so they were not saved as proof. | Open the quarantine folder |
| `AZ-SPOT-EVICTED` | Azure took the computer back. | Run again; Use a computer that is not interrupted |
| `AZ-IMAGE-DIGEST` | The solver on Azure is not the one this app expects. | Set up Azure again |
| `AZ-BUNDLE-HASH`, `AZ-BUNDLE-PATH` | A result file is damaged or not safe, so nothing was stored from it. | Collect again; Run this point again |
| `AZ-TEARDOWN-INCOMPLETE` | Some Azure resources could not be removed and may still cost money. | Try again; Open in Azure |

### Evidence register

One claim for each row. The file lines are those of the tree at the commit of round XS r5 that holds this register.

| Id | Claim | Source | Label |
|---|---|---|---|
| AZ-E1 | Hosted runners run the suites without the Desktop harness, which needs a real display. | `AGENTS.md:18` (`--no-desktop`) | [Verified] |
| AZ-E2 | The second machine is a Windows x64 laptop with an NVIDIA GPU. | `docs/coordination/second-machine-gpu.md:20` (`on a second laptop: Windows x64`) | [Verified] |
| AZ-E3 | One wing solve takes 1 h 36 min to 1 h 55 min on 16 cores. | `docs/specs/p2p-solver-offload.md:564` (`One wing solve: 1 h 36 min to 1 h 55 min`) | [Verified] |
| AZ-E4 | The continuation plan asks for a validation VM tool, a workstation tool and in-app runs on Azure. | `docs/coordination/continuation-2026-12-29.md:89` (`validation VM provisioning`), `docs/coordination/continuation-2026-12-29.md:90` (`Azure VM launcher script`), `docs/coordination/continuation-2026-12-29.md:91` (`In-app Azure Cloud Burst execution`) | [Verified] |
| AZ-E5 | The run substrate is a public interface. | `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs:75` (`interface ICfdRunSubstrate`) | [Verified] |
| AZ-E6 | The Functions Consumption plan has a timeout of 10 minutes at most. | `https://learn.microsoft.com/en-us/azure/azure-functions/functions-scale`, read 2026-12-29 | [Verified] |
| AZ-E7 | The Windows credential store holds one entry for each assistant provider. | `src/CfdWorkbench.Persistence/Assistant/OsCredentialStore.cs:114` (`ProviderSlug(AssistantProviderKind`) | [Verified] |
| AZ-E8 | The run substrate refuses an unsupported backend. | `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs:182` (`CFD-BACKEND-UNSUPPORTED`) | [Verified] |
| AZ-E9 | The human directed that no track does accessibility work. | `docs/coordination/eight-waves-rev3.md:35` (`Narrator or accessibility work`) | [Verified] |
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
| AZ-E26 | The offload spec calls the agreement rule a starting candidate only. | `docs/specs/p2p-solver-offload.md:332` (`is the starting candidate only`) | [Verified] |
| AZ-E27 | The NVadsA10 v5 sizes do not support nested virtualization. | `https://learn.microsoft.com/en-us/azure/virtual-machines/sizes/gpu-accelerated/nvadsa10v5-series`, read 2026-12-29 | [Verified] |
| AZ-E28 | The NCasT4 v3 sizes do not support nested virtualization. | `https://learn.microsoft.com/en-us/azure/virtual-machines/sizes/gpu-accelerated/ncast4v3-series`, read 2026-12-29 | [Verified] |
| AZ-E29 | Windows 11 images in Azure need a qualifying subscription licence for each user for any production workload; the page points to another route for development and testing. | `https://learn.microsoft.com/en-us/azure/virtual-machines/windows/windows-desktop-multitenant-hosting-deployment`, read 2026-12-29 | [Verified] |
| AZ-E30 | Bastion billing starts at deployment, with or without use. | `https://learn.microsoft.com/en-us/azure/bastion/bastion-overview`, read 2026-12-29 | [Verified] |
| AZ-E31 | A VM that is stopped and still allocated bills; a deallocated one does not. | `https://learn.microsoft.com/en-us/azure/virtual-machines/states-billing`, read 2026-12-29 | [Verified] |
| AZ-E32 | The app has a helper that makes a private folder for one Windows account. | `src/CfdWorkbench.Persistence/WindowsNative.cs:321` (`EnsurePrivateDirectory`) | [Verified] |
| AZ-E33 | A flow file has a size limit of 35 MB. | `src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs:94` (`MaxBundleBytes = 35L * 1024 * 1024`) | [Verified] |
| AZ-E34 | The product targets Windows x64 and Windows ARM64 only. | `AGENTS.md:4` (`Windows x64 and Windows ARM64 only`) | [Verified] |
| AZ-E35 | The Dv5 sizes support nested virtualization. | `https://learn.microsoft.com/en-us/azure/virtual-machines/sizes/general-purpose/dv5-series`, read 2026-12-29 | [Verified] |
| AZ-E36 | HB120rs_v3 has 120 cores, 448 GB of memory and 1,536 MB of L3 cache. | `https://learn.microsoft.com/en-us/azure/virtual-machines/sizes/high-performance-compute/hbv3-series`, read 2026-12-29 | [Verified] |
| AZ-E37 | Native-client Bastion is documented through Azure CLI, on Standard or higher. | `https://learn.microsoft.com/en-us/azure/bastion/native-client`, read 2026-12-29 | [Verified] |
| AZ-E38 | In Batch service mode, Batch enforces core quotas of the Batch account itself, for dedicated and for Spot nodes. | `https://learn.microsoft.com/en-us/azure/batch/batch-quota-limit`, read 2026-12-29 | [Verified] |
| AZ-E39 | Only standard Microsoft Entra user accounts of the VM's own tenant can sign in to the VM this way; guest accounts cannot. | `https://learn.microsoft.com/en-us/entra/identity/devices/howto-vm-sign-in-azure-ad-windows`, read 2026-12-29 | [Verified] |
| AZ-E40 | A Container Apps job can be started by one request, and has a time limit and a retry limit for each replica. | `https://learn.microsoft.com/en-us/azure/container-apps/jobs`, read 2026-12-29 | [Verified] |
| AZ-E41 | Platform maintenance might interrupt long-running replicas of a Container Apps job. | `https://learn.microsoft.com/en-us/azure/container-apps/jobs`, read 2026-12-29 | [Verified] |
| AZ-E42 | A person who may start a Container Apps job can replace its image, command and environment variables for that start. | `https://learn.microsoft.com/en-us/azure/container-apps/jobs`, read 2026-12-29 | [Verified] |
| AZ-E43 | The Consumption profile of Container Apps goes up to 4 vCPU, and the general-purpose dedicated profiles go up to 32. | `https://learn.microsoft.com/en-us/azure/container-apps/workload-profiles-overview`, read 2026-12-29 | [Verified] |
| AZ-E44 | A Container Apps environment with a dedicated workload profile is charged a plan management fee. | `https://learn.microsoft.com/en-us/azure/container-apps/billing`, read 2026-12-29 | [Verified] |
| AZ-E45 | An internal Container Apps environment has no public endpoint. | `https://learn.microsoft.com/en-us/azure/container-apps/networking`, read 2026-12-29 | [Verified] |
| AZ-E46 | The containers of a Container Apps job can use the managed identities that are made available to them. | `https://learn.microsoft.com/en-us/azure/container-apps/jobs`, read 2026-12-29 | [Verified] |
| AZ-E47 | Batch has no charge of its own; the computers, storage and network are charged. | `https://learn.microsoft.com/en-us/azure/batch/batch-technical-overview`, read 2026-12-29 | [Verified] |
| AZ-E48 | Batch runs tightly coupled (MPI) jobs, and the page names fluid dynamics as an example. | `https://learn.microsoft.com/en-us/azure/batch/batch-technical-overview`, read 2026-12-29 | [Verified] |
| AZ-E49 | A Batch job can have a maximum wall-clock time, after which the job and its tasks are ended. | `https://learn.microsoft.com/en-us/azure/batch/jobs-and-tasks`, read 2026-12-29 | [Verified] |
| AZ-E50 | When a Batch job is ended, only running tasks on nodes that the service can reach are ended. | `https://learn.microsoft.com/en-us/azure/batch/jobs-and-tasks`, read 2026-12-29 | [Verified] |
| AZ-E51 | The Batch service evaluates the scaling formula itself, every 15 minutes by default and every 5 minutes at the shortest. | `https://learn.microsoft.com/en-us/azure/batch/batch-automatic-scaling`, read 2026-12-29 | [Verified] |
| AZ-E52 | A VM scale set has no charge of its own. | `https://learn.microsoft.com/en-us/azure/virtual-machine-scale-sets/overview`, read 2026-12-29 | [Verified] |
| AZ-E53 | Autoscale works by metrics or by a schedule, up to a maximum number of instances. | `https://learn.microsoft.com/en-us/azure/azure-monitor/autoscale/autoscale-overview`, read 2026-12-29 | [Verified] |
| AZ-E54 | The computers of a VM scale set in general do not require public addresses of their own. | `https://learn.microsoft.com/en-us/azure/virtual-machine-scale-sets/virtual-machine-scale-sets-networking`, read 2026-12-29 | [Verified] |
| AZ-E55 | CycleCloud is an application server that a person installs on a VM, for HPC clusters whose scheduler that person manages. | `https://learn.microsoft.com/en-us/azure/cyclecloud/overview`, read 2026-12-29 | [Verified] |
| AZ-E56 | For CycleCloud a managed identity is recommended; the simplest role is Contributor on the subscription, and a custom role can be narrower. | `https://learn.microsoft.com/en-us/azure/cyclecloud/how-to/service-principals`, read 2026-12-29 | [Verified] |
| AZ-E57 | WSL 2 can run in a virtual machine that has nested virtualization. | `https://learn.microsoft.com/en-us/windows/wsl/faq`, read 2026-12-29 | [Verified] |
| AZ-E58 | D16_v5 has 16 vCPU and D32_v5 has 32, hyper-threaded. | `https://learn.microsoft.com/en-us/azure/virtual-machines/sizes/general-purpose/dv5-series`, read 2026-12-29 | [Verified] |
| AZ-E59 | The start of a deallocated VM can fail because the region has no capacity. | `https://learn.microsoft.com/en-us/troubleshoot/azure/virtual-machines/windows/allocation-failure`, read 2026-12-29 | [Verified] |
| AZ-E60 | A shutdown from inside the guest system leaves the VM allocated and billed. | `https://learn.microsoft.com/en-us/azure/virtual-machines/states-billing`, read 2026-12-29 | [Verified] |
| AZ-E61 | For a deallocated VM the computer is not billed; its disks and its networking continue to be charged. | `https://learn.microsoft.com/en-us/azure/virtual-machines/states-billing`, read 2026-12-29 | [Verified] |
| AZ-E62 | With a Relay hybrid connection both sides connect outward by WebSocket on port 443, and a two-way binary stream is relayed. | `https://learn.microsoft.com/en-us/azure/azure-relay/relay-hybrid-connections-protocol`, read 2026-12-29 | [Verified] |
| AZ-E63 | Azure Relay has the roles Listener and Sender, which can be given on one hybrid connection, and a VM can use its managed identity. | `https://learn.microsoft.com/en-us/azure/azure-relay/authenticate-application`, read 2026-12-29 | [Verified] |
| AZ-E64 | A relay counts as open, for relay hours, while at least one listener is connected. | `https://learn.microsoft.com/en-us/azure/azure-relay/relay-faq`, read 2026-12-29 | [Verified] |
| AZ-E65 | The Bastion tunnel command is documented for SSH and RDP, and the page says that it does not relay web servers or hosts. | `https://learn.microsoft.com/en-us/azure/bastion/connect-vm-native-client-windows`, read 2026-12-29 | [Verified] |
| AZ-E66 | A point-to-site VPN connection is started from the client computer, and the Azure VPN Client supports Windows 11 on ARM64. | `https://learn.microsoft.com/en-us/azure/vpn-gateway/point-to-site-about`, read 2026-12-29 | [Verified] |
| AZ-E67 | A VM can have an auto-shutdown time of its own; its time zone is UTC unless it is set. | `https://learn.microsoft.com/en-us/azure/virtual-machines/auto-shutdown-vm`, read 2026-12-29 | [Verified] |
| AZ-E68 | An application on a VM scale set can use a managed identity. | `https://learn.microsoft.com/en-us/azure/azure-relay/authenticate-application`, read 2026-12-29 | [Verified] |
| AZ-E69 | The Dpsv6 sizes have an ARM64 processor and do not support nested virtualization. | `https://learn.microsoft.com/en-us/azure/virtual-machines/sizes/general-purpose/dpsv6-series`, read 2026-12-29 | [Verified] |
| AZ-E70 | To register an app a person needs at least the Application Developer role, and does it under App registrations, New registration, with an account type and a client id on the Overview page. | `https://learn.microsoft.com/en-us/entra/identity-platform/quickstart-register-app`, read 2026-12-29 | [Verified] |
| AZ-E71 | A redirect address for a desktop app is added under Authentication, for the platform Mobile and desktop applications, which takes a custom address. | `https://learn.microsoft.com/en-us/entra/identity-platform/how-to-add-redirect-uri`, read 2026-12-29 | [Verified] |
| AZ-E72 | The offload spec defines the execution record as a part of the run record. | `docs/specs/p2p-solver-offload.md:163` (`**Execution record**`) | [Verified] |
| AZ-E73 | The run record has a backend pin, and the set of backends holds `openfoam-esi` and `su2`. | `src/CfdWorkbench.Core/CfdRun/CfdRunRecords.cs:134` (`CfdBackendPin BackendPin`) and `src/CfdWorkbench.Core/CfdRun/CfdRunRecords.cs:252` (`"openfoam-esi", "su2"`) | [Verified] |
| AZ-E74 | The project reader refuses unknown members. | `src/CfdWorkbench.Core/AuthoringSession.cs:4900` (`JsonUnmappedMemberHandling.Disallow`) | [Verified] |

That a cloud adapter can implement the interface of AZ-E5 is `[Inferred]`: its records carry local paths and one request for each step. Whether a personal Microsoft account can sign in to the workstation is `[Flagged]` (see R3).

Prices, a solve time of 4 to 6 minutes on HB120rs_v3 and a start-up time of 12 to 18 minutes come from the proposal. They are `[Flagged]`: nobody measured them, and no screen shows them. No price page was opened in round XS r5: every price in this spec is an illustration, a limit that the person may change, or *Not recorded*.

### Applicable governance lenses

- [x] Threat model: the architecture holds the boundaries and controls. Hard veto: Security and Identity.
- [x] Privacy and data governance: A2.
- [x] Accessibility: no work programme, by direction (AZ-E9).
- [x] Performance budget: the NFR table.
- [x] Release, rollback, migration: the record of A6 is an added optional part of a run. Old runs stay readable. Removing Azure is flow F4.
- [x] Observability: the NFR table.

### AI-integrated allocation

A language model takes part **as a stager only**. From the person's words the assistant may stage `/burst`, `/host` or `/solve`, and may offer a value that the person wrote. It never answers a question, never presses a button, and never reads a value of Azure (A2). Both skills work with no model key (AC-14.6). Capacity, price, consent, creation, verdict and teardown are deterministic code. The eval rows are AC-14.4 and AC-14.7. They join the assistant's eval set, `AssistantEvalSuite` in `src/CfdWorkbench.Core/Assistant/AssistantEvalSuite.cs`. Hard veto: AI Systems.

---

## Part B — UX specification

*How it works. Owner: UX Researcher / Information Architect.*

### Jobs

| Job | Person | Success they can see | Evidence |
|---|---|---|---|
| Run the checks on a clean computer of another kind | contributor | proof saved, nothing left in Azure | the request (AZ-E4); need `[Flagged]` |
| Try the app on x64 with a GPU while away | designer | connected; after a pause only disks and networking bill | same |
| Get a sweep done without holding the laptop | designer | cost known before, results there after the lid was closed | same |
| Use a strong computer of my own in Azure for solves | designer | it starts, solves and stops; the cost of the stopped state is known | the words of the human at the head; need `[Flagged]` |

### Information architecture

**Azure adds no workspace, no pane and no status strip.** It uses the homes that the offload spec already has:

1. **Studio is the primary home.** `/burst` and `/host` open the dialogues of A14. `/solve` asks where the run should go, and enters the same steps when an Azure row is chosen.
2. **Computers** is the one home for where a run goes (A12). After this computer and the helpers it gets the **Burst to Azure** row and one row for each **Host VM**. This spec calls them *the Azure rows*. The detail of a row holds the account, the subscription, the region, the spend limit and the operations of A11 for that row. There is no separate Azure settings page.
3. **Run on** lists the same rows by name. The Run area and Studio set the same property. *Any free computer* never means a row that bills.
4. **The one run-status component** (backlog row FR-215 holds its finish time; not built yet) shows an Azure run too. Azure adds two facts to it: cost so far (estimate) and computers in use. A leftover in Azure is a state of its row and a notice in that same component.

**The two repository commands stay** for a person or a coding agent in the repository. `cfdw-azure-test.py`: `setup`, `probe`, `run`, `proof`, `status`, `clean`. `cfdw-azure-workstation.py`: `setup`, `up`, `connect`, `hibernate`, `resume`, `destroy`. They start the console program for every Azure step (A11). `setup`, `run`, `up` and `resume` show there what the step would make and cost, and end with `AZ-CONSENT-REQUIRED` and the place of the button in the app (A3).

**Words.** The first column is what the person reads. The Azure word is in a tooltip only.

| Shown | Azure word (tooltip) |
|---|---|
| Burst to Azure | Azure Batch, bring your own subscription |
| Host VM, with the name that the person gave it | Azure virtual machine |
| Stopped | Stopped (deallocated) |
| Computer type | VM size, SKU |
| Not interrupted (default) | Dedicated |
| Can be interrupted, cheaper | Spot |
| Time limit | TTL, maximum wall-clock time |
| Spend limit | pre-flight cost cap |
| Burst setup, Host setup | resource groups `rg-cfdw-burst`; `rg-cfdw-validation` and `rg-cfdw-workstation` |
| Solver version | container image digest |
| Left over in Azure | orphaned resource |
| Sign in with Microsoft | Entra ID |
| Client registration | app registration; application (client) id, directory (tenant) id |
| Suggested | the recommended option of the dialogue rules |

### Flows

**F1. Clean-computer check, the whole operation.** The app enters it from F7. The repository command and the console program enter it too, and leave it at the cost. The type check comes first and needs no sign-in, as AC-1.3 says.

```mermaid
flowchart TD
  start([The app, or cfdw-azure-test.py]) -->|probe, run, status, clean| compat{Profile and type fit?}
  start -->|proof| pr[Name check on the kept logs of a finished check]
  pr -->|clean| pr1([Copied to docs/proof])
  pr -->|name found| pr2([Quarantine; AZ-HARVEST-PII-BLOCKED])
  start -->|setup| sv{Entry?}
  sv -->|repository command| e7
  sv -->|the app| sv1([Flow F3])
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
  cap -->|yes| yes{Entry?}
  yes -->|repository command or console program| e7([Shows the cost; AZ-CONSENT-REQUIRED; says where the button is in the app])
  yes -->|the app| cv{Consent view}
  cv -->|Cancel| e9([Nothing created])
  cv -->|its button| make[Create VM and storage, upload, run the constant script]
  make -->|creation fails half way| td
  make -->|interrupted| part[Collect the logs that exist] --> td
  make -->|time limit| part
  make -->|laptop offline| off[Shutdown schedule ends the VM; next command finds the ledger entry] --> td
  make -->|done or suite failed| scrub[Clean the logs, run the name check]
  scrub -->|name found| quar[Quarantine, AZ-HARVEST-PII-BLOCKED] --> td
  scrub -->|clean| proof[Keep the cleaned logs in the private folder] --> td
  td[Delete, up to three tries] -->|gone| fin([Exit with the suite's code, or with AZ-HARVEST-PII-BLOCKED if a name was found])
  td -->|not confirmed| e8([AZ-TEARDOWN-INCOMPLETE; ledger entry; run clean])
```

**F2. Workstation, the whole operation.** The app enters it from F7. The repository command and the console program enter it too, and leave it at the cost.

```mermaid
flowchart TD
  s([The app, or cfdw-azure-workstation.py]) --> cmd{Command}
  cmd -->|setup| sv{Entry?}
  sv -->|repository command| c0
  sv -->|the app| sv1([Flow F3])
  cmd -->|up| su{Setup done?}
  su -->|no| su0([AZ-SETUP-MISSING; run setup once])
  su -->|yes| lic{Licence confirmed?}
  lic -->|no| l0([Stop: a Windows licence for this use is needed])
  lic -->|yes| net{Access}
  net -->|wider than one address| n1([AZ-NSG-OPEN-RDP-REFUSED])
  net -->|one address| warn[Warn: a hotel network can share this address] --> pr
  net -->|Bastion| pr[Prices and quota]
  pr -->|no room, no role or over the limit| p1([Refused with its code; nothing created])
  pr -->|ok| c{Entry?}
  c -->|repository command or console program| c0([Shows the cost; AZ-CONSENT-REQUIRED; says where the button is in the app])
  c -->|the app| cv{Consent view: VM and Bastion}
  cv -->|Cancel| cv0([Nothing created])
  cv -->|its button| dep[Create] -->|fails half way| tdu[Delete what was made]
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
  hib -->|all gone| h1([Lists what still bills: disks and networking])
  hib -->|not confirmed| led([AZ-TEARDOWN-INCOMPLETE; ledger entry; same command again])
  cmd -->|resume| re{Entry?}
  re -->|repository command or console program| c0
  re -->|the app| rv{Consent view with today's price}
  rv -->|Cancel| re0([Stays paused])
  rv -->|its button| up2[Start VM, make Bastion] --> ready
  up2 -->|no capacity| re1([Stays paused; try later or another region])
  cmd -->|destroy| conf{Type the name to delete disks too}
  conf -->|no| conf0([Nothing changed])
  conf -->|yes| del[Delete everything]
  del -->|gone| d1([Destroyed])
  del -->|not confirmed| led
```

**F3. First use of Azure: the steps that both paths share.** They are asked once. The second path asks only for its spend limit and shows its own review. The draft is kept at every step and after a restart. One question at a time, with *Back*.

```mermaid
flowchart TD
  a(["/burst, /host, or an Azure row chosen in /solve"]) --> s1[1 Client registration: client id and tenant<br/>a short text says how to make one]
  s1 -->|Back| w([The question before; draft kept])
  s1 -->|not an id| s1e[AZ-REQUEST-INVALID beside the box; nothing sent] --> s1
  s1 --> s2[2 Sign in with Microsoft, in the browser]
  s2 -->|cancelled or offline| s2x([AZ-AUTH-REQUIRED; draft kept; Try again])
  s2 -->|registration not accepted| s2r([AZ-CLIENT-INVALID; both ids kept in the boxes; Change them, or Close])
  s2 --> s3[3 Which subscription?<br/>suggested: one used only for this]
  s3 -->|none found| s3x([Explains how to get one; draft kept])
  s3 --> rt{May this account assign roles there?}
  rt -->|no| rtx([AZ-RBAC-INSUFFICIENT; Copy a request for the owner; Another subscription; draft kept])
  rt -->|yes, or not readable| s4[4 Which region?<br/>suggested: lowest price with room]
  s4 -->|no room anywhere| s4x[AZ-QUOTA-EXHAUSTED; ask Azure for more, or run elsewhere] --> s4
  s4 --> s5[5 Spend limit for this path]
  s5 --> s6[6 Cost alert: e-mail address and monthly amount]
  s6 --> s7[7 Review: what is made, the roles, the cost when idle]
  s7 -->|not allowed| s7x[AZ-RBAC-INSUFFICIENT; copy a request for the owner] --> s7
  s7 -->|Create setup| mk[Create the setup]
  mk -->|fails| mkx[Remove what was made; reason; try again] --> s7
  mk -->|not confirmed gone| lo([Left over in Azure: Try again, Open in Azure])
  mk -->|ok, alert refused| al[Cost alert not set: go on?] -->|yes| next
  al -->|no| s6
  mk -->|ok| next([Back to the dialogue that asked])
```

**F4. A Burst run, from consent to result, and the way out.**

```mermaid
flowchart TD
  c[The one consent view: the review of /solve with the Azure lines] -->|Cancel| c0([Back to the setup, draft kept])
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
  o([An Azure row: Sign out]) --> l{A run is live, a Host VM is in use, or something is left over?}
  l -->|no| so[Delete the sign-in from this computer]
  l -->|live run or VM in use| q[Stop it and sign out, suggested<br/>Leave it running and sign out<br/>Cancel]
  q -->|Cancel| z([Nothing changed])
  q -->|Stop| stp[Stop] -->|confirmed| so
  stp -->|not confirmed| q2[Left over in Azure: Try again, or sign out anyway and keep the notice] --> so
  q -->|Leave| so
  l -->|left over| q2
  so --> msg([Signed out here. Other copies are not cancelled; link to revoke sessions. A running job is listed until you sign in again])
  r([Burst row: Remove the Burst setup]) --> rl{A run is live?}
  rl -->|yes| r1([Not now: stop the run first]) 
  rl -->|no| r2{Uncollected results?}
  r2 -->|yes| r3[Collect first, or delete them with the setup] --> r4
  r2 -->|no| r4[Confirm, delete]
  r4 -->|gone| r5([The row shows Not set up])
  r4 -->|not confirmed| r6([Left over in Azure: Try again, Open in Azure])
```

**F6. `/burst`.** Started alone, or entered from *Run on* in `/solve`.

```mermaid
flowchart TD
  a(["/burst, or Run on: Burst to Azure in /solve"]) --> st{Setup done?}
  st -->|no| f3[Steps 1 to 7 of F3; answers already stored are not asked] --> dr
  st -->|cannot be read| un([State unknown: Try again; nothing is started])
  st -->|yes| dr{A complete /solve draft?}
  dr -->|no| sv[The one /solve draft opens at its first open question] --> dr
  dr -->|yes| q[Time limit for one point; the rest only on Change]
  q -->|Back| sv
  q -->|SU2 chosen| su[CFD-BACKEND-UNSUPPORTED: use OpenFOAM, or run elsewhere] --> q
  q -->|price unknown| rate[Hourly rate] --> cons
  rate -->|none typed| dr0([Draft kept, nothing created])
  q --> cons([The one consent view: the review of /solve with the Azure lines, flow F4])
```

**F7. `/host`.** The fixed line on the life of the VM is on the screen from the first question.

```mermaid
flowchart TD
  a(["/host, or a Host VM in Computers"]) --> ex{A kept VM exists?}
  ex -->|yes| row[Its state, read now, and Start, Connect, Stop, Delete] 
  row -->|state unknown| un([State unknown: Try again; nothing is started])
  row -->|Start| hrs[Hours of this use] --> cons
  row -->|Stop| stop[Deallocate, delete Bastion]
  row -->|Delete| conf{Type its name}
  conf -->|no| row
  conf -->|yes| del[Delete everything of this VM]
  row -->|A clean-computer check| chk
  ex -->|no| use{What is it for?}
  use -->|a clean-computer check| chk[Source and commit, suite, kind, time limit] --> set
  use -->|a workstation| ws[Licence, kind, access, hours] --> set
  use -->|a helper for my solves| he{Conditions of A10 met?}
  he -->|no| henot[Names the first that is missing] --> use
  he -->|yes| hq[Licence, hours] --> set
  ws -->|no licence| lic[Says that a Windows licence for this use is needed] --> use
  hq -->|no licence| lic
  set{Azure set up for Host?} -->|no| f3[Steps 1 to 7 of F3; answers already stored are not asked] --> cons
  set -->|yes| cons
  cons[Consent view: what is made, price, hours, highest cost, what bills after] -->|Back or a changed answer| use
  cons -->|a fact changed at the act| chg[Nothing started; says what changed] --> cons
  cons -->|button| act[Create or start]
  act -->|no capacity| cap([Nothing runs; Try again, or another size])
  act -->|fails half way| clean[Delete what this act made]
  clean -->|gone| none([Nothing left; reason shown])
  clean -->|not confirmed| led
  act -->|check| run[Suite runs] --> del
  act -->|workstation or helper| ready[In use, with the time it stops]
  ready -->|helper, first time| pair[Connect; read the code on the VM; type it here] --> ready
  ready -->|Stop, last job collected, or the shutdown time with the app open| stop
  stop -->|deallocated| s1([Stopped; lists what still bills])
  ready -->|shutdown time, this computer off| late[Azure stops the VM only; at its next start the app names a Bastion host that still bills and offers to remove it] --> s1
  stop -->|not confirmed| led([AZ-TEARDOWN-INCOMPLETE; Left over; Try again, Open in Azure])
  del -->|gone| d1([Deleted; result kept])
  del -->|not confirmed| led
```

**F8. Forget Azure on this computer.**

```mermaid
flowchart TD
  f([Forget Azure on this computer…]) --> ex{Something still in Azure, or not known?}
  ex -->|yes| list[Names it, and says that it may bill]
  list -->|Remove it first| rm[F5 for Burst, F7 Delete for a Host VM] --> f
  list -->|Cancel| z([Nothing changed])
  list -->|Forget anyway| er
  ex -->|no| er[Sign out; erase the store] --> done([This computer holds no Azure names. What is in Azure stays; a new sign-in can find it])
```

### Wireframes

Numbers are illustrations.

**The setup question**

```
[Solve setup · Run on]                                         Back
Where should this run?
 (•) This computer          about 6 h · done about 19:00 · no cost     Suggested: nothing leaves
 ( ) Studio laptop (helper) about 5 h · done about 18:00 · no cost
 ( ) Burst to Azure         time not measured yet · up to $9.60   Set up once, 7 steps
 ( ) Azure workbench (Host) time not measured yet · up to $6.40   Stopped; starting it costs money
```

**Consent for a Burst run: the review of `/solve` with the Azure lines (A3, item 4)**

```
[Review · Burst to Azure]
 You want to learn   The whole envelope                 you chose it                   [Change]
 Speeds              12, 16, 20 kn                      you chose it, from your brief  [Change]
 Load or angle       Hold 1,050 N                       you chose it, from your brief  [Change]
 Water               Salt, 15 °C                        app default you accepted       [Change]
 Depth               45 cm                              app default you accepted       [Change]
 Mesh                One level
 Subscription        Personal
 Solver              OpenFOAM ESI v2512
 Computers           3 × 16-core Linux computer (chosen by the app)                    [Change…]
 Time limit          4 h for each point                                                [Change…]
 Highest cost        $9.60    3 computers × 4 h × $0.80 per hour. Your limit: $10.00
 When idle           about $0.60 a day until you remove the Azure setup
 Leaves this computer  The wing shape and the run settings. No project, no notes, no keys.
 Stays in            East US 2, deleted when collected, or after 7 days
 Results             Not yet compared with results from Azure x64 computers
 Time                Time not measured yet. You may close this computer. The run goes on.
 Not told by a run   It solves half of the wing and mirrors it. It has no water surface.
                     It treats the flow as fully turbulent. It uses one mesh, so the error of the mesh is not measured.
 [Cancel]                                                    [Confirm and run]
```

The app picks the computer type and the number of computers. Both are shown here, with **Change**.

**Consent for a Host VM, started without a run.** With a run, its lines join the review of `/solve` (A3, item 4).

```
[Start Azure workbench]
 Subscription        Personal, in East US 2
 Use                 A helper for my solves
 Computer            32 virtual processors, Windows with WSL
 Stops at            20:00 at the latest, or 15 min after the last job
 Highest cost        $12.40    8 h × $1.55 per hour. Your limit for one day: $15.00
 When stopped        Its disks and networking still bill: about $9 a month. The next start takes: Not recorded
 Leaves this computer  The typed case, encrypted for that computer. No project, no notes, no keys.
 [Cancel]                                                    [Start]
```

**The Azure rows in Computers**

```
 Burst to Azure    Ready · no computers running · about $0.60 a day when idle      [Run…]
   Account  signed in            [Sign out]
   Subscription  Personal        Region  East US 2       [Change…]
   Spend limit for one run  $10  Comparison  not yet done   [Run the comparison check…]
   [Remove…]   [Forget Azure on this computer…]
 Azure workbench   Host VM · Stopped · disks and networking bill about $9 a month  [Start…]
   Use  helper, paired           Kind  Windows with WSL
   Spend limit for one day  $15  Last use  2 days ago
   [Delete…]   [Forget Azure on this computer…]
 [Create a Host VM…]   [Check on a clean computer…]
```

**Run status, with an Azure run**

```
 Solving on Burst to Azure · 2 of 3 points · 48 min · about $1.90 so far, limit $10.00        [Stop]
 [!] Left over in Azure: some resources could not be removed and may cost money  [Try again] [Open in Azure]
```

### UX acceptance criteria

- **UX-1** In F1 to F8 every box that is not an end has an exit, and every refusal of A7 has a named way on. Check: walk each edge against the fake.
- **UX-2** First use of Azure never leaves the dialogue that asked for it: `/solve`, `/burst` or `/host`. After each of the seven steps of F3, *Back* and an app restart return to the same draft.
- **UX-3** Every choice in *Where should this run?* shows a finish time or *time not measured yet*, and a cost.
- **UX-4** One list of computers, one run-on choice and one run-status component exist. A search of the user interface text finds no *Azure settings* page and no area number.
- **UX-5** No label of the right column of the word table appears outside a tooltip or a log.
- **UX-6** The not-yet-compared note is beside the numbers in every view that shows them.
- **UX-7** The steps of F3 are asked once. With Burst set up, `/host` asks for none of the answers that are stored; the walk of AC-14.2 is made with both orders.
- **UX-8** The fixed line on the life of a Host VM is on the screen at each question of `/host`, and its cost and start time read *Not recorded* when they are not known.

---

## Part C — UI specification

*How it looks. Owner: UX and Accessibility. This part is read only after the UX Researcher has cleared Part B.*

- **Repository commands:** N/A, command line only.
- **Both paths in the app:** below. The rows added by round XS r5 name components and states only; they are cleared with the item of this part in the block at the head, before any UI build. No accessibility work programme (AZ-E9); nothing existing is removed.

### Archetype signature

- **Setup and consent: a pinned guarded flow,** derived from the catalogue's `A3 · Branching Diagnostic Wizard`. The studio review found that solve setup is serial entry with a costly commit and that its state must stay visible.
  `GuardedSetup { Type:Configurator; Arch:Branching; Layout:FormWizard; Density:Compact; Nav:Stepper; Viewport:DesktopBound; Input:KeyboardFirst+PrecisionPointer; Color:DarkAdaptive; Type:Utilitarian; Depth:Flat; Sync:LocalFirst; Persistence:LocalDevice; Feedback:Confirmed+StrictValidation; Motion:Micro; Pacing:LockedUntilValid; Transition:HardCut; x-platform:"windows"; x-framework:"avalonia"; }`
- **The Azure rows in Computers:** `F2 · Settings / Preferences Surface`, as the offload spec has it.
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
| First-use steps 1 to 7 | step title, one question, recommended answer, Back | *Create* shows progress for each item | cancelled sign-in returns to the question; a refusal shows its action; success goes to consent | the subscription list scrolls inside the panel |
| Consent, Burst run | the lines of A3, item 4, one button; Change, Cancel and Confirm | Confirm is disabled until a price is known | price unknown: a field for the rate; over the limit: the three ways on | points list scrolls; actions stay visible |
| Burst row and detail | row as other computers; detail opens in place | *Checking…* | *Not set up* with **Set up…**; *Left over in Azure* with two actions; *Ready* | the detail wraps to one column |
| Run status, Azure facts | cost so far and computers in use after the existing facts | *Stopping…* with Stop disabled | hidden when no run; stopped states of F4 by name; *All computers stopped* | cost and Stop stay; other facts move to the detail |
| Dialogue of `/burst` and `/host` (XS r5) | one question, its options, the recommended one with its reason, *Back*, *Change* | a fact that is read shows *Checking…*; an option that is refused is disabled with its reason | *Not recorded* for a missing fact; the A7 text and its way on; a staged value reads *offered by the assistant* | options scroll; the question stays |
| Fixed line on the life of a Host VM (XS r5) | caption above the question | | *Not recorded* for cost and start time | wraps, never clipped |
| Consent, Host VM (XS r5) | the lines of the wireframe; Cancel, and Create or Start | button disabled until a price is known | price unknown; over the limit; a fact changed, with the old and the new value | the actions stay visible |
| Host VM row and detail (XS r5) | row as other computers; the operations of A11 | *Checking…*, *Starting…*, *Stopping…*, *Deleting…* | *Stopped* with what still bills; *In use until {time}*; *State unknown*; *No room in Azure*; *Left over in Azure*; *Not paired* | the detail wraps to one column |
| Forget Azure on this computer (XS r5) | what still exists; Remove it first, Forget anyway, Cancel | *Erasing…* | *This computer holds no Azure names* | the list scrolls |
| Comparison note | caption beside the numbers | *Checking…* | *Not yet compared…*, *Compared*, *Differs* | wraps, never clipped |

### Motion, copy and performance

- Motion: `{motion.fast}` for hover and reveal; steps change without animation; the reduced-motion setting is honoured.
- Copy: the texts of A7 and of the wireframes. `COPY-` ids come at the design slice.
- The consent panel shows within 100 ms. The price request ends after 10 s in the *price unknown* state. No Azure call runs on the interface thread.

### UI acceptance criteria

- **UI-1** Every colour, font, size and radius of the components above is a `DESIGN.md` token.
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
| R6 | A Batch pool with no public address, private storage and no internet access starts and reads its image, in a region that supports it. Its private endpoints bill when idle, so idle cost is not zero. The formula returns the pool to zero and the 7-day rule deletes a blob. | `[Inferred]` | `SPIKE-AZ-BATCH-NET` |
| R7 | Prices, solve time, start-up time and capacity. | `[Flagged]` | queried live, or measured in the first runs |
| R8 | Cloud against local numbers. | `[Flagged]` | the check of A6 with the first cloud run |
| R9 | The relay path of A10: mutual TLS 1.3 through one hybrid connection, its speed for a result bundle, how a VM with no public address reaches it and what that costs, and what the relay costs when idle. | `[Inferred]` and `[Flagged]` | `SPIKE-AZ-PEER-RELAY` |
| R10 | What the disks and the networking of the kept VM cost while it is deallocated, and how long a start takes. | *Not recorded* | read at consent; measured at the first starts |
| R11 | The 90 days after a confirmed removal are a stated convenience (A13). The 8 hours of a use and the 15 minutes after the last job are provisional. | `[Flagged]` | the first uses |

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
| Azure security and trust | `security-identity-architect` | identity, egress, trust boundary, remote access; the second row of A3; the path of A10; US-3 of the offload spec | `pending` |
| A2, A13, US-15 | `privacy-data-governance` | what is kept, how long, and *Forget* | `pending` |
| A13, the record of A9 and A12 | `data-persistence-architect` | the store, its rows and their life | `pending` |
| A14, US-14 | `ai-systems-engineer` | a model as a stager only, and its eval rows | `pending` |
| A6, A8 | `cfd-numerical-verification-expert` | the solver in the comparison set | `pending` |

First read 2026-12-29: blocked. The fix round is Ruling 382 D4. Second read 2026-12-29: open items, fixed in the last round by Ruling 386. Round XS r5 (Ruling 401, 402, 403) reframed the spec. Its eight reads (2026-12-29, at `0c0e783a`) found must-fix items in every lens, and the vetoes of the Security and Identity lens and the AI Systems lens were triggered, confined to the act outside the app. One fix round followed; its delta read is pending.

`GATE specify · 2026-12-29 · test-architect, ux-researcher-ia, ux-accessibility, security-identity-architect · criteria met: pending · verdict: pending · vetoes→resolution: delta read pending`

---
**Handoff:** → [Architecture](../architecture/azure-cloud-burst.md).

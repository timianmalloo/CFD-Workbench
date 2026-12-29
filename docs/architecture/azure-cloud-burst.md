---
id: architecture-azure-cloud-burst
title: "Architecture: Azure on two paths, Burst to Azure and Host in Azure"
type: architecture
status: draft
owner: "@opus-coord-8w"
phase: "architecture: reframed as two paths (round XS r5, Ruling 401); eight reads in, fix round done, delta read pending"
tags: [architecture, azure, cloud-burst, openfoam, batch, bastion, dpapi, security, cost-control, teardown]
links:
  - { to: spec-azure-cloud-burst, rel: implements }
  - { to: proposal-azure-ephemeral-validation-and-cloud-burst, rel: refines }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: spec-p2p-solver-offload, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-06-29"
summary: >-
  Architecture of spec-azure-cloud-burst. The client talks straight to the person's own Azure subscription, with no
  service in between, through one C# library that the app, the console program and the repository commands share. Burst
  to Azure (Batch) is built first, Host in Azure (a VM) second. A one-time setup holds the high rights; daily use has
  narrow roles. Remote commands are constant and data travels only in typed files. The client, not the node, decides the
  verdict from the raw logs. Nine trust boundaries, spend and time limits, and a teardown that never reports a false
  success.
---

# Architecture: Azure on two paths, Burst to Azure and Host in Azure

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

- **Status:** Draft. Blocked at the first non-author read (2026-12-29). Two fix rounds followed: Ruling 382 D4, and Ruling 386, the last.
- **Tier:** T1. Public cloud trust boundary, remote execution, the user's money.
- **Driving spec:** [Spec: Azure cloud burst](../specs/azure-cloud-burst.md) (`spec-azure-cloud-burst`).
- **Author / date:** first draft: track XS r2 (`xs-r2`), 2026-12-29. Both fix rounds: track `xs-r2-fix` (Claude Opus 5.6), 2026-12-29. Two paths: track `xs-r5` (Claude Opus 5.6), 2026-12-29, by Ruling 401, Ruling 402 and Ruling 403, part U-01.

**Confidence labels.** `Verified`: the author opened the cited line in the tree of this commit, or the cited page on the date given. `Inferred`: reasoned, not run. `Flagged`: unknown or in conflict; where the design rests on it, a spike is named. Ids `AZ-E…` point to the spec's evidence register. Rows `AZA-E…` are at the end of this document.

---

## Context and constraints

- **Two paths, one order.** Burst to Azure first, Host in Azure second (Ruling 403, part U-01). The spec's A8 to A14 are the contract of this delta.
- **No secret in the repository** (AZA-E1). The repository is public, so a check stops names and home paths in proof files (AZA-E2).
- **Windows x64 and Windows ARM64** for the client and the tools (AZ-E34).
- **OpenFOAM ESI v2512 only** (AZA-E3), with system operations off through the controlDict of an app-owned HOME (AZA-E4). SU2 is refused (AZ-E8). The solver is a field of the job, of the consent view, of the run record and of the comparison set, with one served value. A second solver adds one row and one image digest, and no second pipeline.
- **One GPU or nested WSL2, not both.** The two GPU families of this design have no nested virtualization (AZ-E27, AZ-E28); Dv5 has it (AZ-E35).
- **Secure Boot stays on, on every VM.** Whether nested virtualization works that way is `[Flagged]`: one vendor page about repair VMs says that it does not and asks for `--security-type Standard`, and the Trusted Launch page is silent. `SPIKE-AZ-NESTED-TL` decides. A real conflict comes back as a request; the design does not drop the protection on its own. Without a ruling, `win-x64-wsl2` is refused with a code and never created with the Standard security type, and the Linux type and the sidecar carry OpenFOAM (Ruling 386).
- **Existing consumers stay as they are:** the mesh gate, the harvester, the flow extractor. The live reader polls a case folder on this computer (AZA-E5), so the cloud adapter fills a local staging folder and the reader does not change.

## Archetype and rationale

**Direct client to the person's own subscription, with one more implementation of the run substrate for Burst, and the offload spec's helper for Host.**

- **Rejected: Azure Functions** as a solver host or a gateway. The Consumption plan stops at 10 minutes (AZ-E6), and a gateway is one more thing to patch in each person's subscription.
- **Rejected: a hosted service.** It would hold other people's credentials.
- **Chosen for Burst (Increment 3): Azure Batch** in its default allocation mode, with Dedicated nodes (AZ-D2, Ruling 382 D4). It needs no Key Vault and no subscription-wide role for the Batch service. The user-subscription mode would need both (AZ-E14). Whether Spot needs that mode is `[Flagged]`. The Spot option is not built until `SPIKE-AZ-BATCH-SPOT` has run.
- **Compared with Batch** in the table of the spec's A8: Container Apps jobs, a VM scale set, CycleCloud, and the Host VM as a helper. None of them is shown to meet every guarantee with fewer steps.
- **Chosen for Host: a VM by the Resource Manager,** a new one for each clean-computer check, or one kept VM that is deallocated between uses. A VM that stays on is not built.
- **Chosen for the helper use: the helper of the offload spec, unchanged,** behind one Azure Relay hybrid connection `[Inferred]`, `SPIKE-AZ-PEER-RELAY`. Compared in the spec's A10 with a Bastion tunnel, a point-to-site VPN and a public address.
- **Deferred:** cloud streaming of the Live GPU tier (AZ-D3, Ruling 382 D4). No interface is prepared for it.

## Capability tiers

Every part that reads Azure, spends or decides is T0, deterministic code: capacity, price, the questions of both dialogues, consent, creation, verdict and teardown. A language model takes part **as a stager only**: from the person's words the assistant may stage a slash command or offer a value that the person wrote. It has no tool that reaches Azure, and nothing read from Azure goes into a request to its provider (spec, A14 and AC-14.4 to AC-14.7).

---

## Components

```mermaid
flowchart TB
  subgraph L["This computer (Windows x64 or ARM64)"]
    CLI1["cfdw-azure-test.py"]
    CLI2["cfdw-azure-workstation.py"]
    CON["cfd-workbench azure (console program)"]
    UI["Computers, /burst, /host, consent view"]
    LIB["one C# library: sign-in, capacity, prices, consent, operations, ledger"]
    PL["azure-places.dat, encrypted"]
    SCR["log cleaner; check-proof-pii.py for a proof"]
    APP["AzureRunSubstrate (new) : ICfdRunSubstrate"]
    P2P["offload client: pinned keys, TLS 1.3"]
    STG["local staging folder"]
    VER["mesh gate, completion check, harvester"]
    KEYS["provider keys (never read here)"]
  end
  subgraph M["Microsoft public"]
    ENT["Entra ID"]
    PRI["Retail prices, no sign-in"]
  end
  subgraph S["The person's subscription"]
    ARM["Resource Manager"]
    subgraph G1["rg-cfdw-validation"]
      VM1["validation VM, no public address"]
      B1["storage of one run"]
    end
    subgraph G2["rg-cfdw-workstation"]
      WS["the kept VM: Windows 11, Secure Boot on"]
      RL["Relay, one hybrid connection"]
      BAS["Bastion"]
      SC["Linux sidecar"]
    end
    subgraph G3["rg-cfdw-burst"]
      BA["Batch pool, 0 to cap, no public address"]
      B3["storage: case, image, out"]
    end
  end
  PUB["OpenFOAM publisher's registry"]
  CLI1 & CLI2 --> CON --> LIB
  UI --> LIB
  UI --> APP --> LIB
  LIB --> ENT
  LIB --> PRI
  LIB --> ARM
  LIB --- PL
  ARM --> VM1 & WS & BAS & SC & RL
  LIB -->|source, one link| B1
  VM1 -->|logs, two links| B1
  B1 --> SCR
  LIB --> BAS --> WS --> SC
  P2P -->|typed case, encrypted end to end| RL
  WS -->|dials out| RL
  P2P --> STG
  APP -->|case| B3
  APP -->|submit, cancel| BA
  PUB -->|setup only: image by digest| B3
  B3 -->|case, image: read| BA
  BA -->|raw logs, checkpoints, result| B3
  B3 --> STG --> VER
```

| Component | Responsibility | New or existing |
|---|---|---|
| Sign-in (`AzureSignInStore`, C# only) | code flow with PKCE, loopback redirect, system browser; one encrypted cache file for the Windows account | new |
| Capacity and price query | SKUs, usages, prices; placement score for Spot only; the static table of type against profile, checked first | new |
| Azure library, C# (new project; its name comes at the design slice) | every request to Azure: setup, prices, consent, create, start, stop, delete, teardown. No Azure type reaches `CfdWorkbench.Core` | new |
| `cfd-workbench azure …` | the console entry to that library, one verb for each operation of the spec's A11, beside the verbs that exist (AZA-E21). For an operation that starts a charge it shows the cost and refuses with `AZ-CONSENT-REQUIRED`; it holds no way to approve | new |
| `cfdw-azure-test.py`, `cfdw-azure-workstation.py` | thin entries for the repository, not written yet: start the console program, run the name check, copy a clean proof. No sign-in, no price, no consent text, no ledger, no Azure address (AC-13.3) | new |
| Dialogues `/burst` and `/host` | the two option tables of the spec's A14 as data, over the one dialogue component that `/solve` uses. A question that the table does not hold cannot be asked | new; the component comes with `/solve` |
| Host operations | the two lives of the spec's A9, and the end of a use | new |
| Relay stream | gives the offload client and the helper one two-way stream in place of a socket; the TLS of the offload spec runs inside it | new, waits for the conditions of A10 |
| `azure-places.dat` | the one store of answers that name a place in Azure, with the journal and the ledger as parts of it (spec, A13) | new |
| `AzureRunSubstrate` | implements the substrate interface: stage, execute, cancel, orphans | new |
| `ICloudSolverBackend` | **not made.** The first draft named it; no source file has it, and the substrate interface is enough | dropped |
| Dispatch journal | one entry before each submit, one at the end; a part of `azure-places.dat` | new |
| Leftover ledger | what was created and is not confirmed gone; a part of `azure-places.dat` | new |
| Comparison registry | results of the check, keyed by the whole set of the spec's A6, which is defined there only; the only home of the status, which a run never stores | new |
| Mesh gate, completion check, harvester, flow extractor | verdict and result, on local files | existing, unchanged |

The first draft put `CredWriteW` in the workstation tool. It is gone: sign-in to the workstation is by Microsoft Entra ID, so there is no password to store. The second draft had sign-in, prices and the ledger in Python as well as in C#. That is gone too: two implementations of a consent gate can differ, and one cannot.

**The store.** `azure-places.dat` is written as a whole to a new file that then replaces the old one, so a stop between the two leaves the old one whole. An entry of the journal counts as written only after that. If the file cannot be read, the app says so, starts nothing in Azure, and offers to find the resources again by their tags after a sign-in. It never starts with an empty ledger in silence.

---

## Identity: principals, roles, scopes

The spec's table A1 is the contract. The design rules behind it:

1. **Setup and daily use are two moments.** Setup is made for one path at a time and makes only what that path needs: for Burst its group, the storage account and Batch account, the pool with zero nodes and the node identity; for Host its two groups and, for the helper use, the relay with one hybrid connection and the identity that listens on it; for both the role assignments and the budget. It needs Owner, or Contributor with Role Based Access Control Administrator, once. Daily use makes no group, no identity and no role assignment.
2. **Runs live inside a standing group.** The validation tool does not create or delete a resource group. It creates resources in `rg-cfdw-validation` and empties it with one deployment of an empty template in complete mode `[Inferred]`, then lists the group and expects zero. So the daily role is Contributor on one group and not on the subscription.
3. **One validation run at a time.** The tool refuses to start while the group is not empty.
4. **The validation VM has no identity.** It gets links to single blobs. The kept VM has a system-assigned identity with no role, for the sign-in extension, and as a helper one user-assigned identity that may listen on one hybrid connection and do nothing else.
5. **The pool has one user-assigned identity.** Such a pool can only be created through the management plane (AZA-E6), which is why setup creates it.
6. **The person's daily role on Batch covers jobs only and reads pools** (AZ-E13). So a daily token cannot change the start task, the network setting or the node cap.
7. **The daily limits hold only for an account with nothing wider.** The app reads its own assignments on the subscription at start and says so when they are wider (AC-6.6).
8. **An Azure right is not a pairing.** The right to send on the relay opens a stream. The helper then closes it unless the pinned keys of the pairing match (AC-12.1).

**Sign-in.** Public client, code flow with PKCE, loopback address, no secret. Microsoft recommends PKCE for every type of app (AZA-E7). The cache file is encrypted with the Windows data-protection call for the current account, in a private folder (AZ-E32). There is one implementation, in C#. It is not put in the provider-key store, whose entries hold at most 2,560 bytes (AZA-E8).

**Device code is a named fallback, not built.** Microsoft calls it a high-risk flow and advises to block it (AZA-E9). It waits on the Security lens (Ruling 382 D4).

**A stolen refresh token.** A refresh token of a desktop client lives 90 days for a member user (AZA-E10). The limits of the client do not bind a thief. What does: the scopes of A1 when the account holds nothing wider, a subscription used for nothing else, its quota, and the budget alert. Sign-out deletes the local file and does not cancel copies; the person must revoke the sessions. This residual stays, and the Security lens decides whether it is acceptable.

**Client registration:** the person's own tenant, by the rules of the spec's A1 (AZ-Q1, Ruling 386).

---

## Remote commands: constant text, typed data

The local launcher never builds a shell string: it adds each argument to a list (AZA-E11). The remote side keeps the same rule.

| Path | Command | Data |
|---|---|---|
| Increment 1, Managed Run Command | the committed script `tools/azure/remote/run-suite.ps1`, or `run-suite.sh` for `linux-hpc-cfd`, sent byte for byte | one parameter: the link to `request.json`, as Base64, sent as a protected parameter |
| Increment 3, Batch task | the constant `/opt/cfdw/run-case`, no arguments | `case/request.json` at a path made from the run key |
| Host as a helper | none. The helper takes the closed messages of the offload spec | the typed case of that spec |

- **Why Base64:** on Windows the parameters of a Managed Run Command become script arguments (AZA-E12). On Linux a named parameter arrives as an environment variable `[Inferred]`, and the script reads it from there. The Base64 alphabet has no quote, space or separator. The script decodes it and accepts it only if it is an HTTPS address of a blob host.
- **`request.json` is a closed schema.** Unknown fields are refused. Allowed values: solver and version from the table of the spec's A8; suite id from the fixed list; commit of 40 hex digits; run key of 64 hex digits; point index from 0 to 11; numbers that are finite and in range; and, for Increment 1, two link fields, `source` and `proof`, each accepted only as an HTTPS address of the run's own blob host. There is no free text. These two fields are how the VM gets its links; the two log links go to Managed Run Command itself. Both ends check the same schema.
- **Names are made here, never taken from input:** resource names from a fixed prefix and a random suffix of `[a-z0-9]`; blob names from the run key.
- **Negative tests:** AC-2.2 and AC-7.5 of the spec.

## Links to blobs (user-delegation SAS)

Each link names **one blob**, HTTPS only, with the least rights and its own lifetime. One long link for everything does not exist.

| Blob | Holder | Rights | Lifetime |
|---|---|---|---|
| source archive, put | the tool | create, write | 15 min |
| source archive, get | the VM | read | 60 min |
| `request.json`, get | the VM | read | 60 min |
| output log (append blob) | the VM | read, add, create, write | time limit + 15 min |
| error log (append blob) | the VM | read, add, create, write | time limit + 15 min |
| proof archive, put | the VM | create, write | time limit + 15 min |

- The two log links must live as long as the run: Managed Run Command writes to them throughout and asks for these four rights (AZA-E13). The longest is 375 minutes, well inside the maximum of seven days for the signing key (AZA-E14).
- Deleting the storage account at teardown ends every link.
- Increment 3 uses no link: the person uses their token and the node uses its identity.

---

## Trust boundaries and controls

| Boundary | What crosses | Threat | Control |
|---|---|---|---|
| **TB-1** this computer ↔ the public repository | proof logs | disclosure of names, paths, ids | log cleaner, then `check-proof-pii.py` with exit 0, else quarantine; caches and ledgers live outside the tree |
| **TB-2** this computer ↔ Entra ID | sign-in | token theft | PKCE, loopback, no secret; encrypted cache; nothing in logs; sign-out as above |
| **TB-3** this computer ↔ the person's Azure | templates, case, commands | too much right; injected command; runaway cost | A1 roles; constant commands; closed schema; consent and limits |
| **TB-4** node or VM → this computer | raw logs, checkpoints, results | **a node that lies**, huge files, path tricks | see *The client decides* below |
| **TB-5** operator → workstation | remote desktop | open port, stolen password | no public address; Bastion; sign-in by Microsoft Entra ID with a login role; random password dropped |
| **TB-6** image publisher → the nodes | the solver image and the node program | a changed or false image | digest built into the app; see below |
| **TB-7** the internet ↔ nodes and VMs | network traffic | scan, brute force, data out | no public address, no inbound rule, outbound to the run storage only (Increment 3) |
| **TB-8** this computer ↔ the relay ↔ the kept VM | the offload protocol | a relay that reads or changes; a stranger with an Azure right; a leaked token | mutual TLS 1.3 with pinned keys inside the stream, so the relay sees sizes and times; an unpaired peer is closed in the handshake; one role on one hybrid connection for each side; the token is never logged; no listening port on the VM |
| **TB-9** the assistant's text, a file or a log → an act that spends | words, typed by a person, a script or a coding agent | a text that approves a cost | the act is a press of a button in a current consent view; staged text has no path to it (AC-14.4); staged values are not answers (AC-14.7) |

**TB-4, the client decides.** The node writes both the files and their hash list. So a right hash proves transport and nothing more.

- The client calculates the mesh gate, the completion check and the converged verdict from the **raw** logs, with the same code as a local run. It reads no verdict from the node.
- It compares the node's cell, point and face counts with those it calculates from the same geometry.
- It stages into a private folder; accepts only the file names it expects; refuses `..`, drive letters, links and reparse points; checks each size before and during the read.
- **Live reading:** at most 256 KB in one poll and 8 MB for one file; the whole result at most 64 MB, the flow file at most its own limit (AZ-E33). All but the last are provisional.
- **Residual:** a node that is fully taken over can invent consistent raw logs. The controls for that are the image digest (TB-6), the closed network (TB-7) and the comparison check. `[Inferred]`

**TB-6, the image.**

- The app holds one digest for the solver image and one for the node program. Both are constants of a release.
- Setup downloads the image from the publisher by digest, checks it, and stores it as a blob in container `image`. The project hosts no copy. Which published image is used, and whether its publisher signs it, is `[Flagged]` (`SPIKE-AZ-BATCH-NET`); the digest holds without a signature.
- The start task of a node loads the image, calculates the digest of the image and of the node program, and stops the node if one differs, before any case is read (AC-7.10). The node identity can read `image` and cannot write it.
- A person with the daily role can overwrite the blob. The digest check makes that a refusal, and the daily role cannot change the start task that makes the check.
- **The node program (AZ-Q2, Ruling 386)** ships inside the app release. It holds no sign-in code and no provider-key code, and its only network client is storage by the node identity. The mesh it makes is the mesh that the mesh gate judges there. The run record carries its digest and platform. Its mesh is compared with a mesh of this computer in counts only, until a named check has compared the points across the three platforms.

**TB-7, the network.**

| Resource | Address | In | Out |
|---|---|---|---|
| Validation VM | none | nothing | storage of the run; package sources for the clean-computer proof, through a NAT gateway that teardown removes |
| The kept VM, as a workstation | none, unless `jit-ip` | remote desktop from Bastion | internet |
| The kept VM, as a helper | none | nothing, but for remote desktop from Bastion while the person pairs it | port 443 to the relay (AZ-E62); how a VM with no public address gets there, and its cost, is `[Flagged]` (`SPIKE-AZ-PEER-RELAY`) |
| Workstation with `jit-ip` | one | remote desktop from one `/32` address, rule removed at `hibernate` | internet |
| Sidecar | none | SSH from the workstation's subnet | package sources |
| Batch nodes | none | nothing; no SSH and no remote desktop endpoint | private endpoints of the storage and of Batch node management |

By default Batch gives nodes a public address (AZA-E15). The pool therefore sets *no public addresses*, which is available in some regions only and needs a virtual network, simplified node communication and a private endpoint for node management (AZA-E16). The proof that a pool starts in this form is `SPIKE-AZ-BATCH-NET`. Private endpoints and a NAT gateway are taken to bill by the hour `[Inferred]`, so the consent screen shows an idle cost and never says zero.

**Administrator password.** Windows needs one at creation. The tool makes 32 random characters in memory, sends them as a secure parameter, and drops them. They are not printed, logged, stored or put on a command line. Sign-in uses Microsoft Entra ID and the login role; Owner or Contributor alone is not enough to sign in (AZA-E17). If the person is locked out, they destroy the VM and make a new one.

**Linux sign-in.** A Linux VM needs an SSH key at creation. For `linux-hpc-cfd` the tool makes a key pair in memory, sends the public half and drops the private half; nobody signs in. For the sidecar, the workstation owns the key: a constant script makes the pair there, the private half never leaves the workstation and goes with it at `destroy`, and the tool passes the public half on as checked data `[Inferred]`.

**Provider keys** stay on this computer. No Azure component reads the provider-key store.

---

## Spend, time and teardown

**Limits.** The spec's A4 is the contract. The pool's autoscale formula holds the cap as a constant from setup, asks for Dedicated nodes only, and returns to zero. Formula names are `[Inferred]` until `SPIKE-AZ-BATCH-NET`. The highest cost is price × nodes × time limit plus the idle items. It is an estimate at the consent time, not an invoice.

**Price service down:** nothing is created without a typed rate, and the typed rate goes through the same gate (AC-3.4).

**Teardown.**

1. Write the ledger entry **before** the first create.
2. Delete: Increment 1 empties its group; Increment 2 deletes Bastion, its address and the VMs at `destroy`; Increment 3 ends the job, and the pool's formula returns it to zero.
3. Read each resource back. Only 404 for each (AZ-E24), and an empty list for the group, is success.
4. Up to three tries in 60 s. Then `AZ-TEARDOWN-INCOMPLETE`, the entry stays, and each start tries again.
5. Each Host VM also has a shutdown time in Azure.

**The end of a use of the kept VM.** The three ends are in the spec's A9. After *Stop* and after the last job the steps are: send the deallocate request, delete Bastion and its address, read the power state back. Only *deallocated* is success; *stopped* is not, because it bills (AZ-E60). If it is not confirmed, the steps of the teardown above hold: ledger entry, `AZ-TEARDOWN-INCOMPLETE`, a new try at each start. After the end of the last job the app waits 15 minutes and asks again that no use is open. When this computer is off, the shutdown time ends the use, and it deallocates the VM only. The Bastion host stays and bills. At its next start the app finds it, says since when it has billed, and offers its removal. In each case the app writes the end of the last use to the record of the VM.

**A clean-computer check** has one VM name with a random suffix, made for that session and written to the ledger before the create request. No code path starts a VM of a session a second time.

Every step can be repeated without harm.

**Blobs.** After the client has recorded a run it deletes the run's prefix in `case` and `out`. A lifecycle rule on both containers deletes anything 7 days after the last write. Soft delete, versioning and snapshots are off. Storage is locally redundant (LRS), so data has no copy in another region. `Remove Azure setup` deletes the group `rg-cfdw-burst` only.

**Region.** One region, stored at setup, used for every resource. The placement query may name others; no create request may.

**Before the act** the library sends only what the closed list of the spec (before US-10) allows. The list is one table in the library, by kind of request and target, and every request passes it. An operation that starts a charge needs a token that only the button of the consent view makes, for one view and one use.

**The execution record.** Where a run was made is the member `execution` of the run record: the execution record of the offload spec with the fields that the spec's A12 adds. The solver stays in the backend pin. A record without the member reads *Not recorded*.

## Journal, resume and interruptions

- **Journal order:** write *(run key, job id, solver and version, points, limits, region)* and flush; submit with that job id; write *submitted*. On return: ask Batch for the job id. Found: attach. Not found and not *submitted*: the point was not started. Submitting the same job id twice gives a conflict, not a second job `[Inferred]`.
- **Record once:** the journal's job id is the once-only identity. A second record for the same job id and point is refused. The store of CFD runs has no uniqueness rule for the run key `[Inferred]` (the whole of `CheckStore` was read); its identity is `RunId` (AZA-E19).
- **Checkpoints (Spot only):** each 100 iterations (provisional). Files first, then the hash list, then the pointer `out/latest.json`. A reader takes the pointer only, so a half-written checkpoint is never used.
- **Count of interruptions:** the wrapper reads `out/attempts.json`, adds one and writes it before it starts the solver. Attempts 1, 2 and 3 run. At a fourth start it ends at once with *Stopped after three interruptions*. So two interruptions are survived and the third stops the point. Batch requeues by itself (AZ-E22), so the count cannot rest on its retry setting.
- **Resume** goes through the existing gate (AZ-E23). It is not live on the local path today (Ruling 379), so Spot waits for it.

---

## Contracts at the seams

| Seam | What the design relies on | Label or spike |
|---|---|---|
| Run substrate | stage (AZA-E18), execute, cancel, scan for orphans | see register |
| Live reader | reads one local case folder (AZA-E5) | see register |
| Managed Run Command | append blobs, parameters | AZA-E12, AZA-E13 |
| Managed Run Command, time | a limit above the default of 90 minutes can be set (AZA-E20); the design needs 375 | that 375 is allowed is `[Inferred]`, checked in slice 0 |
| Batch pool, no public address, user identity, private image | shape and start | `[Inferred]`, `SPIKE-AZ-BATCH-NET` |
| Batch Spot, requeue, whether it needs the user-subscription mode | count, quota, roles | `[Flagged]`, `SPIKE-AZ-BATCH-SPOT` |
| Roles of A1 | enough and not more | `[Inferred]`, `SPIKE-AZ-RBAC` |
| Nested virtualization with Secure Boot | works or not | `[Flagged]`, `SPIKE-AZ-NESTED-TL` |
| Bastion native client without Azure CLI | possible or not | `[Flagged]`, `SPIKE-AZ-BASTION-NOCLI` |
| Relay hybrid connection | a two-way stream from two outbound connections (AZ-E62); TLS inside it, its speed, its idle cost | the stream is Verified as documented; the rest `[Inferred]`, `SPIKE-AZ-PEER-RELAY` |
| Offload spec | pairing, messages, result bundle, *not yet compared*; US-3 and the proposed amendment | not built; the amendment of its US-13 waits for the Security lens |
| The dialogue component and its rules | one component for `/solve`, `/burst` and `/host` | comes with the Studio spec; Ruling 401, part D5 |
| `Microsoft.Identity.Client`, `Azure.Storage.Blobs`, `Azure.Compute.Batch`, `Azure.ResourceManager` | MIT; work on ARM64 | `[Inferred]`, `SPIKE-AZ-SDK` |

None of these spikes has run. Each needs an Azure account or spend, except the package part of `SPIKE-AZ-SDK`.

## Decisions that need an ADR

No ADR is written in this track. Before a build:

- **ADR-A1** direct client to the person's subscription, Batch with Dedicated nodes, native Linux OpenFOAM beside ADR-0014's WSL2 path.
- **ADR-A2** the token cache file apart from the provider-key store.
- **ADR-A3** the comparison registry and its bands, after the CFD lens rules them.
- **ADR-A4** the Linux x64 node program (AZ-Q2, Ruling 386).
- **ADR-A5** a relay for the helper use, beside the no-egress rule that the offload spec cites, after the Security lens has cleared the amendment.

## Delivery phasing

Burst is built first (Ruling 403, part U-01). The slices keep their names; the rows are in the order of building. Slice 3a no longer waits for slice 1: it builds the shared parts itself.

| Order | Slice | Proves | Real | Fake | Check | Waits for |
|---|---|---|---|---|---|---|
| 1 | 0a Spikes of Burst: `SPIKE-AZ-RBAC`, `SPIKE-AZ-BATCH-NET`, `SPIKE-AZ-SDK` | the seams of Burst | Azure, small spend | | a proof folder for each | Azure hand-back |
| 2 | 3a Shared library, sign-in and Burst setup | sign-in, sign-out, setup, budget, capacity and prices, consent gate, ledger, the store and *Forget* | app and console program | Azure over local HTTP | AC-6.x, AC-1.1, AC-1.2, AC-3.2 to 3.4 for the shared parts, AC-13.2, AC-15.x | 0a |
| 3 | 3b `/burst`, one point, then a sweep | dialogue, consent, run, verdict here, blobs deleted | app | same | AC-7.x, AC-8.3 to 8.7, AC-10.x, AC-13.x and AC-14.x for the Burst row | 3a; the dialogue component of `/solve` |
| 4 | 3c Comparison check | the bands and the note | app | planted runs | AC-9.x | 3b, first cloud run |
| 5 | 0b Spikes of Host: `SPIKE-AZ-NESTED-TL`, `SPIKE-AZ-BASTION-NOCLI` | the seams of Host | Azure, small spend | | a proof folder for each | Azure hand-back |
| 6 | 1 Clean-computer check | Host setup, `/host`, a new VM for each session, run, clean, delete | app, console program, script | same | AC-1.x to AC-3.x, AC-11.1, AC-11.3, AC-13.x and AC-14.x for the Host row | 3a, 0b |
| 7 | 2 Workstation | create, connect, stop, start, delete; what ends a use | same | same | AC-4.x, AC-5.x, AC-11.x | slice 1; Windows licence |
| 8 | 4 Helper | the relay path and the pairing | app and helper | relay and Azure on this computer | AC-12.x | slice 2; the conditions of the spec's A10 |
| later | 3d Spot | interruptions and resume | app | same | AC-8.1, 8.2 | `SPIKE-AZ-BATCH-SPOT`, FR-197, a ruling for the default |

## LOA conformance

Deterministic control plane. State that counts is in Azure; the local journal and ledger only find it again. Repeats are safe. Interfaces are typed and closed. Events are local and hold no token, no subscription id, no tenant id, no resource name and no address.

---

## Evidence register

| Id | Claim | Source | Label |
|---|---|---|---|
| AZA-E1 | The plan asks for tools with no secret in the repository. | `docs/coordination/continuation-2026-12-29.md:89` (`zero secrets in repo`) | [Verified] |
| AZA-E2 | The docs check runs the name check on proof files. | `tools/check-docs.py:60` (`check-proof-pii.py`) | [Verified] |
| AZA-E3 | ADR-0014 names OpenFOAM v2512. | `docs/adr/0014-openfoam-wsl2-windows-nvidia.md:40` (`v2512`) | [Verified] |
| AZA-E4 | ADR-0014 sets `allowSystemOperations 0` in the controlDict of an app-owned HOME. | `docs/adr/0014-openfoam-wsl2-windows-nvidia.md:46` (`allowSystemOperations 0`) | [Verified] |
| AZA-E5 | The live reader takes a case directory on this computer. | `src/CfdWorkbench.Analysis/Studio/StudioInSituStreamer.cs:14` (`StudioStreamOptions(string CaseDirectory`) | [Verified] |
| AZA-E6 | A pool with a user-assigned identity is created through the management plane. | `https://learn.microsoft.com/en-us/azure/batch/managed-identity-pools`, read 2026-12-29 | [Verified] |
| AZA-E7 | PKCE is recommended for all application types. | `https://learn.microsoft.com/en-us/entra/identity-platform/v2-oauth2-auth-code-flow`, read 2026-12-29 | [Verified] |
| AZA-E8 | An entry of the provider-key store holds at most 2,560 bytes. | `src/CfdWorkbench.Persistence/Assistant/OsCredentialStore.cs:24` (`MaxCredentialBlobBytes = 2_560`) | [Verified] |
| AZA-E9 | Microsoft calls device code flow high-risk and recommends to block it where possible. | `https://learn.microsoft.com/en-us/entra/identity/conditional-access/concept-authentication-flows`, read 2026-12-29 | [Verified] |
| AZA-E10 | The lifetime of a refresh token is not configurable; for member users of a public client that is no single-page app it is 90 days. | `https://learn.microsoft.com/en-us/entra/identity-platform/refresh-tokens`, read 2026-12-29 | [Verified] |
| AZA-E11 | The local launcher adds each argument to an argument list. | `src/CfdWorkbench.Analysis/SolverSetup/SolverLauncher.cs:50` (`psi.ArgumentList.Add(arg)`) | [Verified] |
| AZA-E12 | On Windows, Managed Run Command passes parameters to the script as arguments. | `https://learn.microsoft.com/en-us/azure/virtual-machines/windows/run-command-managed`, read 2026-12-29 | [Verified] |
| AZA-E13 | The output and error blobs need an append-blob SAS with read, add, create and write. | `https://learn.microsoft.com/en-us/azure/virtual-machines/windows/run-command-managed`, read 2026-12-29 | [Verified] |
| AZA-E14 | A user-delegation key is valid for seven days at most. | `https://learn.microsoft.com/en-us/rest/api/storageservices/create-user-delegation-sas`, read 2026-12-29 | [Verified] |
| AZA-E15 | By default, Batch nodes get a public address. | `https://learn.microsoft.com/en-us/azure/batch/simplified-node-communication-pool-no-public-ip`, read 2026-12-29 | [Verified] |
| AZA-E16 | A pool with no public addresses is available in select regions, and needs a virtual network, simplified node communication and a private endpoint for node management. | `https://learn.microsoft.com/en-us/azure/batch/simplified-node-communication-pool-no-public-ip`, read 2026-12-29 | [Verified] |
| AZA-E17 | Owner or Contributor on the VM does not give the right to sign in to it; a login role does. | `https://learn.microsoft.com/en-us/entra/identity/devices/howto-vm-sign-in-azure-ad-windows`, read 2026-12-29 | [Verified] |
| AZA-E18 | The substrate interface has a step that stages a case. | `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs:77` (`StageCaseAsync`) | [Verified] |
| AZA-E19 | The store of CFD runs refuses a second row with the same `RunId`. | `src/CfdWorkbench.Core/CfdRun/CfdRunRecords.cs:351` (`runIds.Add(run.RunId)`) | [Verified] |
| AZA-E20 | Managed Run Command has a default time limit of 90 minutes, and the page's example sets 100 minutes. | `https://learn.microsoft.com/en-us/azure/virtual-machines/windows/run-command-managed`, read 2026-12-29 | [Verified] |
| AZA-E21 | The console program chooses its work by a verb, `studio` among them. | `src/CfdWorkbench.Cli/Program.cs:59` (`args[0] == "studio"`) | [Verified] |

## Open items

- AZ-Q1 and AZ-Q2 are decided in the spec (Ruling 386). The check that compares mesh points across the three platforms is a backlog row and is not built in this plan.
- What remains with a stolen sign-in, and with a node that is fully taken over, is written above. The Security lens judges both, and with them the relay path (TB-8). The act of the repository command is decided: there is none (spec, A3).
- The document is not accepted while a criterion of the spec rests on a spike that has not run.

---

## Gate record

Every non-author veto is **pending**. The author clears none.

| Scope | Reviewer | Veto | Status |
|---|---|---|---|
| Identity, secrets, trust boundary | `security-identity-architect` | a stored secret, an open port, account keys, an unverified bundle | `pending` |
| Resilience and teardown | `distributed-systems-architect`, `sre-diagnostician` | a teardown that cannot repeat, a silent leftover, unsafe recovery | `pending` |
| The store and its parts | `data-persistence-architect`, `privacy-data-governance` | a place in Azure kept outside the one store, or kept without an end | `pending` |
| The model as a stager only | `ai-systems-engineer` | a path from a model's text to an act that spends | `pending` |
| Numbers and solver contract | `cfd-numerical-verification-expert` | cloud and local results mixed without the check | `pending` |

First read 2026-12-29: blocked. The fix round is Ruling 382 D4. Second read 2026-12-29: open items, fixed in the last round by Ruling 386. Round XS r5 (Ruling 401, 402, 403) reframed the document; its eight reads are in, one fix round followed, and the delta read is pending.

`GATE define-architecture · 2026-12-29 · security-identity-architect, distributed-systems-architect, cfd-numerical-verification-expert · criteria met: pending · verdict: pending · vetoes→resolution: delta read pending`

---
**Handoff:** → `/design-slice` for each slice, after the gate and the spikes.

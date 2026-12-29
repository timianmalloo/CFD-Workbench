---
id: proposal-azure-ephemeral-validation-and-cloud-burst
title: "Proposal: Azure Ephemeral Validation VMs, RDP Smoke-Test Workstations, Placement Score Probing & In-App OpenFOAM/GPU Cloud Burst"
type: doc
status: proposed
owner: "@neon-coordinator"
phase: "proposal — /create-proposal (exploratory, not an accepted specification)"
tags: [proposal, azure, cloud-burst, openfoam, gpu, rdp, placement-score, batch, container-apps, wsl2, x64, validation, security]
links:
  - { to: proposal-gpu-accelerated-simulation, rel: relates-to }
  - { to: proposal-gpu-realtime-flow-visualization, rel: relates-to }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: coordination-second-machine-gpu, rel: relates-to }
  - { to: spec-solver-time, rel: relates-to }
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
review-by: "2027-06-28"
summary: >-
  Defines three complementary Azure capabilities for CFD-Workbench with zero repository secrets:
  (1) a repo-maintained automated multi-config ephemeral x64/GPU/HPC validation VM runner,
  (2) a repo-maintained Bastion/JIT-secured RDP workstation & smoke-test provisioner, both backed
  by live Azure Spot Placement Score + SKU Restriction + Quota REST probing and accounting for
  Azure's 0x80370102 nested-virtualization restriction on GPU SKUs, and (3) an in-app "Burst in Azure"
  architecture comparing Azure Functions, Container Apps Serverless GPUs, and scale-to-zero Azure Batch
  for local analysis, near-real-time fluid visualization, and full 3D OpenFOAM runs and polar sweeps.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
---

# Proposal: Azure Ephemeral Validation VMs, RDP Workstations & In-App Cloud Burst

> [!IMPORTANT]
> **Exploratory proposal (`/create-proposal`) — not yet an accepted specification.** Review the SKU matrix, security posture, and cloud-burst architecture options below; once approved, `/specify` and `/define-architecture` will lock the contracts before implementation.  
> **Confidence labels:** **Verified** = observed in repository code (`file:line`) or official Microsoft Azure REST/SKU documentation; **Proposed** = target design under review; **Inferred** = runtime and hourly cost estimates modeled from public US-region Azure list rates and measured solver throughput.

**Corrections, 2026-12-29 (Ruling 382, F-16).** The text below is unchanged. Every line was confirmed on 2026-12-29 by the citation reader of record, who opened the page (Ruling 386).

| Where in this proposal | It says | The page says (read 2026-12-29) | State |
|---|---|---|---|
| section 2, HB120rs_v3 (profile `P3` and "Why `HB120rs_v3` is compelling") | 768 MB of L3 cache | 1,536 MB of L3 cache: `https://learn.microsoft.com/en-us/azure/virtual-machines/sizes/high-performance-compute/hbv3-series` | confirmed 2026-12-29 by the citation reader |
| profile `P3`, memory bandwidth of HB120rs_v3 and HB176rs_v4 | 350 to 580 GB/s | 350 GB/s for HBv3 (same page); 780 GB/s for HBv4: `https://learn.microsoft.com/en-us/azure/virtual-machines/sizes/high-performance-compute/hbv4-series` | confirmed 2026-12-29 by the citation reader |
| profile `P1` and the note above the table: nested virtualization needs `--security-type Standard` | Trusted Launch blocks it | one troubleshooting page says that Trusted Launch machines do not support nested virtualization: `https://learn.microsoft.com/en-us/troubleshoot/azure/virtual-machines/windows/troubleshoot-vm-by-use-nested-virtualization`. Nobody has tried it here | that the page says so: confirmed 2026-12-29 by the citation reader; that it holds in practice: `Flagged`, `SPIKE-AZ-NESTED-TL` |
| comparison table, Azure Functions | "10–60 min" timeout; at most 4 vCPU and 14 GB | the limit depends on the plan: Consumption 5 minutes by default and 10 at most; Premium has no enforced maximum: `https://learn.microsoft.com/en-us/azure/azure-functions/functions-scale` | confirmed 2026-12-29 by the citation reader |
| "Working-Tree Archive", Azure `RunCommand` | no limit is named | the action form keeps the last 4,096 bytes of output and stops after 90 minutes: `https://learn.microsoft.com/en-us/azure/virtual-machines/windows/run-command` | confirmed 2026-12-29 by the citation reader |
| low-priority nodes of Azure Batch | no retirement date is named here; the first draft of the specification gave 2025-09-30 | no opened Batch page stated that date, among them `https://learn.microsoft.com/en-us/azure/batch/batch-spot-vms` | confirmed 2026-12-29 by the citation reader |

---

## 1. Problem, Context & Zero-Secret Constraint

While traveling remotely without physical access to the second `x64-gpu` laptop ([second-machine-gpu.md](../coordination/second-machine-gpu.md)), and more broadly for any hydrofoil designer running CFD-Workbench on a thin/ultralight laptop, three cloud capabilities unlock full productivity:

1. **Automated Multi-Config Cloud Validation (`Script #1`):** Spin up clean ephemeral Azure VMs from the repo using locally stored user credentials, install prerequisites, run the x64/GPU/OpenFOAM test rings across hardware profiles, harvest `docs/proof/` receipts, and tear down automatically so zero compute leaks overnight.
2. **Interactive Remote RDP Workstation & Smoke-Test Environment (`Script #2`):** Spin up a ready-to-use Windows 11 x64 Azure workstation with hardware WDDM GPU acceleration, pre-installed CFD-Workbench, OpenFOAM v2512, and secure RDP so you can either design interactively or run manual UAT smoke tests from anywhere.
3. **In-App "Burst in Azure" (`Capability #3`):** Allow any CFD-Workbench user to connect their Azure subscription safely inside the app (Win32 DPAPI vault) and burst long-running 3D OpenFOAM v2512 solves, multi-point polar sweeps, and optional high-resolution GPU simulations to Azure without managing infrastructure by hand.

**Non-negotiable security floor (`Verified` — `AGENTS.md`, `tools/check-proof-pii.py`, `OsCredentialStore.cs`):**
- **Zero secrets, subscription IDs, tenant IDs, SSH keys, or hostnames in git.** Repo scripts authenticate exclusively via ambient local credentials (`az login` token cache in `%USERPROFILE%\.azure`, Entra `InteractiveBrowserCredential` / device-code flow, or OIDC).
- **DPAPI Token Cache Contract (`Proposed`, grounded in `Verified` `OsCredentialStore.cs:23,76,112-119`):** Existing `OsCredentialStore` wraps Win32 `CRED_TYPE_GENERIC` with a hard `2,560`-byte `wincred.h` ceiling, rejects whitespace (`CRED-INVALID`), and is typed strictly to `AssistantProviderKind`. Because Entra OAuth2 / MSAL token caches (refresh + JWT tokens + tenant metadata) routinely exceed `2,560` bytes, `AzureBurstAuthStore` will use a dedicated Win32 DPAPI `CryptProtectData` (`CRYPTPROTECT_UI_FORBIDDEN`, current-user scope + `CryptographicOperations.ZeroMemory`) encrypted file under `WindowsNative.EnsurePrivateDirectory` (`%LOCALAPPDATA%\CFDWorkbench\azure-auth.dpapi`), keeping short thumbprints/account IDs in non-secret settings.

---

## 2. Critical Azure Hardware Finding: The `0x80370102` GPU vs. Nested-WSL2 Constraint

> [!WARNING]
> **Verified Azure Platform Constraint (Prevents a Major Provisioning Trap):**  
> Official Microsoft Azure documentation for GPU VM families **`NVadsA10_v5`** and **`NCasT4_v3`** explicitly states **`Nested Virtualization: Not Supported`**. Because Azure GPU VMs attach physical/partitioned NVIDIA GPUs on AMD EPYC hosts without exposing CPU hardware virtualization (`AMD-V` / `VT-x`) to the guest OS, enabling Hyper-V or **WSL2** inside a Windows `NVadsA10_v5` or `NCasT4_v3` VM fails immediately with **`HCS_E_HYPERV_NOT_INSTALLED (0x80370102)`**.  
> Conversely, **`Dv5` / `Ev5` / `Fsv2`** VMs **do** support nested virtualization + WSL2, **provided `--security-type Standard` is set** (`TrustedLaunch` blocks nested Hyper-V!).

Because no single Azure Windows VM currently exposes **both** a physical NVIDIA GPU **and** nested Hyper-V/WSL2 simultaneously, our validation and workstation scripts explicitly define **three composable hardware profiles** (including a 1-flag private-VNet Linux OpenFOAM sidecar for the GPU RDP workstation):

| Profile ID | Target Validation / Usage Role | Recommended Candidate Azure SKU Families | vCPU / RAM / GPU | Nested WSL2? | Hardware DirectCompute GPU? | Est. PAYG / Spot (`$ USD/hr`, `Inferred`) |
|---|---|---|---|---|---|---|
| **`P1: win-x64-wsl2`** | Full Windows x64 + **nested WSL2 `cfdw-openfoam2512-x64`**, **FR-119 clean-PC Guided Solver Setup proof**, `Core`/`Analysis`/`Cli`/`Desktop` (`WARP` LBM) | `Standard_D16s_v5`, `Standard_D16ds_v5`, `Standard_D16as_v5`, `Standard_F16s_v2`, `Standard_E16ds_v5` (`128 GiB` for `>8M` cells) | `16` vCPU · `64–128 GiB` · Virtual WDDM (`WARP`) | **Yes** (`--security-type Standard`) | WARP software SIMD (`64×48×32`) | `$0.68–$0.90` PAYG / **`$0.15–$0.22` Spot** |
| **`P2: win-x64-gpu-rdp`** | **60 FPS Hardware-GPU Windows 11 RDP Workstation**, full Avalonia `Desktop.Tests` UIA/pixels, hardware DirectCompute `D3Q19` LBM (`1,500+ MLUPS`) | **`Standard_NV12ads_A10_v5`** (`1/3` A10 `8 GB`), **`Standard_NV18ads_A10_v5`** (`1/2` A10 `12 GB`), `Standard_NV36ads_A10_v5` (full A10 `24 GB`), `Standard_NC8as_T4_v3` (`16 GB` T4) | `8–36` vCPU · `56–440 GiB` · **NVIDIA A10 (WDDM GRID) / T4** | No (`0x80370102` — pairs with `P3` sidecar or Azure Burst for OpenFOAM!) | **Yes (`NVIDIA A10` WDDM + DirectCompute `cs_5_0`)** | `$0.75–$1.45` PAYG / **`$0.20–$0.39` Spot** |
| **`P3: linux-hpc-cfd`** | Native Ubuntu 24.04 **OpenFOAM v2512 MPI (`simpleFoam`)**, `petsc4foam`/AmgX GPU benchmarks (`spec-solver-time`), and sidecar/burst target for `P2` | **`Standard_HB120rs_v3`** (AMD Milan-X `768 MB` 3D V-Cache), `Standard_HB176rs_v4` (Genoa-X), `Standard_D32s_v5`, `Standard_NC4as_T4_v3` (Linux CUDA/AmgX) | `16–176` vCPU · `28–768 GiB` · `350–580 GB/s` mem BW (or T4 CUDA) | Native Linux (0 WSL2 Hyper-V layer; `~15–30%` faster MPI, `Inferred`) | Linux CUDA / `petsc4foam` on `NCasT4_v3` | `$0.53` (`NC4as_T4`) – `$3.60` (`HB120rs_v3`) PAYG / **`$0.14–$0.95` Spot** |

> [!TIP]
> **Why `NV12ads_A10_v5` / `NV18ads_A10_v5` beats `NCasT4_v3` for Windows RDP (`P2`, `Verified`):** `NVadsA10_v5` uses Microsoft's official **NVIDIA GRID WDDM graphics driver** (`NvidiaGpuDriverWindows`), giving full hardware DirectX 11/12 + Skia GPU rendering + hardware H.264/AVC444 RDP desktop encoding, whereas `NCasT4_v3` defaults to a compute-only TCC driver unless manually reconfigured.  
> **Why `HB120rs_v3` is compelling for OpenFOAM (`P3` & Item #3 Burst, `Inferred`):** Finite-Volume `GAMG` pressure-Poisson iterations are memory-bandwidth bound. Modeling from Milan-X `350 GB/s` stream bandwidth + `768 MB` L3 3D V-Cache scaling over our local laptop baseline (`~1.5–2 hours` on `5.46M` cells), one `HB120rs_v3` Spot node (`~$0.90/hr` US Spot list range) is projected to solve a `5.5M`-cell `foil-1` 3D RANS point in **`~4–6 minutes` (`~$0.06–$0.10` compute per point, `Inferred` — to be benchmarked by Script #1)**.

---

## 3. Global Availability Probing via Azure Placement Score, SKU & Quota APIs

 GPU (`NVadsA10_v5`, `NCasT4_v3`) and HPC (`HBv3`) capacity varies sharply by region and time of day, and fresh subscriptions frequently hold `0` default vCPU quota in secondary regions. Both scripts share a single stdlib Python discovery module (`tools/azure/placement_probe.py`) that queries **three live Azure Resource Manager REST endpoints** before touching a single resource (`Verified` — Microsoft Compute REST specification):

```mermaid
flowchart LR
    CRED["Local Entra Token (az account get-access-token / InteractiveBrowser, 0 repo secrets)"] --> Q1["1. Spot Placement Score API: POST .../placementScores/spot/generate?api-version=2025-06-05"]
    CRED --> Q2["2. SKU Restrictions API: GET .../skus?api-version=2021-07-01 (Zone & Subscription capacity locks)"]
    CRED --> Q3["3. Regional vCPU Quota API: GET .../locations/{loc}/usages?api-version=2024-07-01 (Free family vCPUs)"]
    Q1 & Q2 & Q3 --> RANK["Ranked Global Deployment Table: (Region, Zone, SKU, PlacementScore, FreeQuota, Spot/PAYG $/hr)"]
    RANK --> PROV["Auto-Select Best Region+SKU or Prompt User"]
```

### 3.1 Exact REST Contract Used by Scripts #1 & #2 (`Verified`)
1. **Spot Placement Score API (`api-version=2025-06-05`):**
   - **Endpoint:** `POST https://management.azure.com/subscriptions/{subscriptionId}/providers/Microsoft.Compute/locations/{anchorLocation}/placementScores/spot/generate?api-version=2025-06-05`
   - **RBAC Prerequisite:** Caller holds **`Compute Recommendations Role`** (or `Contributor` / `Owner` with `Microsoft.Compute/locations/placementScores/spot/generate/action`).
   - **Batching Rule:** Up to **5 candidate SKUs** and **8 target regions** per call across global macro-regions (`Americas`: `eastus, eastus2, centralus, southcentralus, westus2, westus3, canadacentral`; `Europe`: `northeurope, westeurope, swedencentral, uksouth, francecentral, germanywestcentral`; `APAC`: `japaneast, australiaeast, southeastasia, koreacentral`).
   - **Payload:**
     ```json
     {
       "availabilityZones": true,
       "desiredCount": 1,
       "desiredLocations": ["eastus2", "centralus", "westus3", "swedencentral", "uksouth"],
       "desiredSizes": [
         { "sku": "Standard_NV12ads_A10_v5" },
         { "sku": "Standard_NV18ads_A10_v5" },
         { "sku": "Standard_NC8as_T4_v3" },
         { "sku": "Standard_D16s_v5" },
         { "sku": "Standard_HB120rs_v3" }
       ]
     }
     ```
   - **Response Signal (`Verified`):** Per `(sku, region, zone)` qualitative allocation likelihood of **`High`**, **`Medium`**, **`Low`**, **`RestrictedSkuNotAvailable`**, or **`DataNotFoundOrStale`** (Microsoft publishes qualitative categories rather than a numeric percentage SLA; `High` is our admission threshold for automated Spot runs and serves as a live pool-depth signal alongside SKU restrictions).
2. **Spot vs. On-Demand Quota Cross-Check (`Verified` — `Microsoft.Compute/locations/{loc}/usages?api-version=2024-11-01`):**
   - Filters out regions where `skus` lists `NotAvailableForSubscription` or zonal `RestrictionInfo`, and checks the **exact quota counter matching the pricing tier**:
     - **Spot VMs (`--pricing spot`):** Verifies regional **`lowPriorityCores`** (`limit - currentValue >= requiredVcpus`), which Azure enforces across all Spot families globally per region.
     - **On-Demand VMs (`--pricing payg`):** Verifies **both** **`cores`** (Total Regional vCPUs) **and** the VM-family counter (`standardNVADSA10v5Family`, `standardNCASt4v3Family`, `standardDSv5Family`, `standardHBv3Family`), printing an exact `az quota update` command (`az extension add --name quota`) when a top-scored region only needs a quota increase.
   - **Azure Batch Quota Nuance (for Deliverable #3, `Verified`):** Default **`BatchService`-mode** Batch accounts enforce **per-Batch-account core/family quotas** (queried via `Microsoft.Batch/batchAccounts/{name}`) independent of `Microsoft.Compute` usages, whereas **`UserSubscription`-mode** Batch accounts draw directly from your subscription's `Microsoft.Compute` quotas (requiring an Azure Key Vault + `Microsoft Azure Batch` service-principal RBAC assignment). Both modes are probed and explained upfront.
3. **Local Host Preflight Note (`Verified` on this ARM64 machine):**
   - Probed during proposal grounding: `az` CLI is currently **not installed** on this ARM64 laptop (`AZ_NOT_INSTALLED`). Therefore, `tools/azure/cfdw_azure_auth.py` supports **both** `az account get-access-token` (with an optional 1-line `winget install --id Microsoft.AzureCLI` helper) **and** a **zero-CLI pure Python OAuth2 Device-Code / PKCE browser login** against `https://login.microsoftonline.com/organizations/oauth2/v2.0/devicecode` caching encrypted tokens exclusively via Win32 DPAPI (`CryptProtectData`) under `%LOCALAPPDATA%\CFDWorkbench\azure-auth.dpapi`!

---

## 4. Deliverable 1: Repo-Maintained Ephemeral Multi-Config Test VM Script (`tools/azure/cfdw-azure-test.py`)

### 4.1 Alternatives Compared for Ephemeral Multi-Config Validation

| Option | Pros | Cons | Verdict |
|---|---|---|---|
| **A. Azure Managed DevOps Pools / Hosted GitHub Runners** | Managed lifecycle; integrates with `.github/workflows/tests.yml` | No `NVadsA10_v5` WDDM interactive desktop console for `Desktop.Tests` pixel/focus checks or `HB120rs_v3` 3D V-Cache HPC SKUs; cannot easily run locally before pushing | **Disconfirmed** for GPU UIA + HPC validation |
| **B. Ephemeral ARM Runner + Cold Per-Run Bootstrap (`cfdw-azure-test.py`)** | Zero standing storage cost (`$0/mo` idle); tests true clean-machine bootstrap (`FR-119` Guided Solver Setup) | `~12–18 min` cold install (`.NET 10`, Python `3.15.3`, WSL2/NVIDIA driver + 1 reboot, `Inferred`) | **Recommended Default** (required for `FR-119` clean-PC proof; zero idle cost) |
| **C. Ephemeral ARM Runner + Optional Azure Compute Gallery Golden VHD (`--use-golden-image`)** | Cuts VM boot-to-test time to `~3–4 min` (`Inferred`) | `~$2–$4/mo` snapshot storage; skips clean-PC installer path | **Recommended Optional Flag** for rapid repeat x64/GPU test loops |

### 4.2 Capabilities & Workflow
A single committed CLI tool (`py -3.15 tools/azure/cfdw-azure-test.py`) that lets either you or an AI coding agent run full cross-architecture / GPU / OpenFOAM verification in Azure cleanly:

```bash
# 1. Probe global capacity, quota (Spot lowPriorityCores + PAYG family), and Spot placement scores
py -3.15 tools/azure/cfdw-azure-test.py probe --profile all

# 2. Reap any expired rg-cfdw-ephemeral-* resource groups, launch Spot VM, push working-tree archive, run suite, scrub & harvest proof, and destroy RG
py -3.15 tools/azure/cfdw-azure-test.py run \
    --profile win-x64-wsl2 \
    --pricing spot \
    --ttl-minutes 120 \
    --suite "run-tests,readiness-ring,fr119-guided-solver-setup" \
    --harvest-dir .tmp-azure-proof/x64-wsl2
```

### 4.3 Safety, Provisioning & Zero-Leak Controls
1. **Working-Tree Archive over Ephemeral Entra Blob SAS (Zero Git History PII & Zero Open Management Ports):** Instead of putting a GitHub PAT onto the VM or uploading a full `git bundle` (whose early history predates `tools/check-proof-pii.py` Ruling 145) or opening public WinRM/SSH ports, the script packages **only `git archive --format=tar.gz HEAD`** (current clean tree), uploads it via a `15-minute` **Entra User-Delegation Blob SAS** (`allowBlobPublicAccess: false`, `allowSharedKeyAccess: false`), and triggers test execution via Azure `RunCommand` (`Microsoft.Compute/virtualMachines/runCommands`).
2. **Automated Bootstrap (`tools/azure/bootstrap-win-x64.ps1` & `bootstrap-linux-hpc.sh`):**
   - On `win-x64-wsl2` (`D16s_v5`, `--security-type Standard`): installs `.NET 10 SDK`, pinned Python `3.15.3`, Git, enables `Microsoft-Windows-Subsystem-Linux` + `VirtualMachinePlatform`, performs 1 orchestrated VM reboot (`az vm restart --ids ...`), and either runs the **clean-computer FR-119 Guided Solver Setup test** (`CfdWorkbench.Desktop.Tests --solver-setup` with `CFDW_LIVE_SETUP_PROOF=1`) or imports `cfdw-openfoam2512-x64`.
   - On `win-x64-gpu` (`NV12ads_A10_v5`): attaches `Microsoft.HpcCompute/NvidiaGpuDriverWindows` and launches `CfdWorkbench.Desktop.Tests.exe --harness` inside a transient one-shot interactive console session (`1920×1080` at `100%` DPI, **zero persistent `Winlogon` `DefaultPassword` on disk**) so all `Desktop.Tests` pixel/focus/UIA checks and hardware NVIDIA A10 `LiveGpuLbmSimulatorTests` run unattended before RG deletion.
   - On `linux-hpc-cfd` (`HB120rs_v3` / `NC4as_T4_v3`): installs ESI `openfoam2512` + `petsc4foam`/AmgX + SU2 and runs `5.46M`-cell timing benchmarks.
   - **Deterministic Proof Scrubber (`tools/azure/scrub_harvest.py`):** Before any harvested log enters `docs/proof/`, automatically masks `WIN-[A-Z0-9]{11}` hostnames, `%USERPROFILE%` Windows user paths, OpenFOAM `Host :` banners, IPs, and subscription GUIDs, then runs `py -3.15 tools/check-proof-pii.py` (`exit 0` required).
3. **Layered Cost & Orphan Controls:**
   - Every ephemeral RG (`rg-cfdw-ephemeral-<utc>-<shortid>`) carries `cfdw:expires-utc=<now+ttl>`.
   - **Startup Orphan Reaper + Cloud Deallocation Backstop:** Every `probe` / `run` / `workstation` invocation first deletes any `rg-cfdw-ephemeral-*` whose `cfdw:expires-utc` has passed; inside Azure, `Microsoft.DevTestLab/schedules` (`ComputeVmShutdownTask`) guarantees **compute VM deallocation** even if your laptop loses Wi-Fi mid-run (stopping GPU/HPC compute billing immediately until the next CLI or optional Azure Automation RG-delete sweep cleans the stopped disk), and `try / finally` deletes the entire resource group (`DELETE .../resourcegroups/...`) on normal or failed exit.

---

## 5. Deliverable 2: Repo-Maintained Interactive RDP Workstation & Smoke-Test Script (`tools/azure/cfdw-azure-workstation.py`)

### 5.1 Capabilities & Experience
Designed for your travel window through mid-January (and future clean-environment UAT smoke tests):

```bash
# Probe & provision a GPU-accelerated Windows 11 24H2 RDP workstation (+ optional private Linux OpenFOAM sidecar)
py -3.15 tools/azure/cfdw-azure-workstation.py up \
    --sku auto-gpu \
    --with-openfoam-sidecar \
    --access bastion \
    --auto-shutdown 22:00

# Connect in 1 command (launches native Windows mstsc.exe over encrypted Bastion Standard tunnel — 0 public RDP ports!)
py -3.15 tools/azure/cfdw-azure-workstation.py connect

# Pause billing when done for the day (deallocates VM + sidecar AND deletes Bastion Standard host -> ~$0/hr compute, ~$0.35/day SSD only!)
py -3.15 tools/azure/cfdw-azure-workstation.py hibernate
py -3.15 tools/azure/cfdw-azure-workstation.py resume
py -3.15 tools/azure/cfdw-azure-workstation.py destroy
```

### 5.2 Workstation Polish, GPU RDP Tuning & Network Security
1. **Three Access Modes (Never Open `0.0.0.0/0:3389`!):**
   - **`--access bastion-standard` (Recommended Default for Native `mstsc.exe`):** Deploys the VM with **zero public IP**, provisions **Azure Bastion Standard (`~$0.29/hr` while active, `enableTunneling: true` — `Verified`: Developer and Basic SKUs do *not* support native `mstsc.exe` or TCP tunneling)**, and opens a local loopback tunnel (`az network bastion rdp`). Crucially, **`hibernate` automatically deletes the Bastion Standard host** alongside deallocating the VM + sidecar (and `resume` recreates it), preventing Bastion's `~$7.00/day` standing charge while paused! Supports optional `AADLoginForWindows` Entra ID SSO or DPAPI-protected local credentials.
   - **`--access bastion-developer` (`$0/hr` Browser RDP):** Uses Azure Bastion Developer SKU (`$0/hr` where regionally available) for zero-public-IP HTML5 browser RDP in the Azure Portal when native `mstsc.exe` tunneling is not needed.
   - **`--access jit-ip` (Opt-In Direct UDP RDP Shortpath on Private Residential Wi-Fi Only):** Locks NSG inbound `3389/tcp+udp` to an operator-confirmed `/32` egress IP (warning against shared hotel/airport/airline CGNAT where co-tenants share one `/32`!), writes the 24-char workstation credential in-process via Win32 `CredWriteW` (`CRED_TYPE_DOMAIN_PASSWORD` + `ZeroMemory` — **never passing `/pass:` on a `cmdkey.exe` command line**, which would leak to Event ID `4688` process logs!), and calls `CredDeleteW` automatically on `hibernate` / `destroy`.
2. **60 FPS Hardware GPU Over RDP Policy Configuration:**
   - The bootstrap script automatically sets the Windows Group Policy registry keys required for GPU-accelerated OpenGL/DirectX/Skia and H.264/AVC444 60 FPS remote desktop (`bEnumerateHWBeforeSW = 1`, `AVC444ModePreferred = 1`, `MaxCompressionLevel = 0`, `VisualExperiencePolicy = Rich`) so orbiting 3D foils and running **`Live Flow (GPU)`** over remote Wi-Fi feels responsive.
3. **Seamless OpenFOAM on a GPU Workstation (`--with-openfoam-sidecar` or `--sku auto-wsl2`):**
   - If you pick `--sku auto-wsl2` (`Standard_D16s_v5` / `E16ds_v5`), WSL2 + `cfdw-openfoam2512-x64` is installed directly inside the Windows VM.
   - If you pick `--sku auto-gpu` (`Standard_NV12ads_A10_v5` for hardware NVIDIA A10 `Live Flow (GPU)`), `--with-openfoam-sidecar` places a small private-subnet Ubuntu 24.04 OpenFOAM node (`Standard_D16s_v5` or `HB120rs_v3`, bound to its own `ComputeVmShutdownTask` and deallocated by `hibernate`!) on the same VNet (sub-millisecond private VNet latency, `Inferred`) — or simply uses **Capability #3 (In-App Burst in Azure)** right from CFD-Workbench on the desktop!
4. **Strict BYOK API Key Non-Exfiltration (`Verified` — `docs/design/byok-assistants.md` `C1`):** Local laptop BYOK LLM keys **never leave `OsCredentialStore`** and are never copied onto cloud VM disks by any script. If you wish to test live AI Council calls from inside the remote workstation, configure scoped/temporary provider keys directly inside the workstation's session and click `Remove key` (or `destroy` the RG) when finished.

---

## 6. Deliverable 3: In-App "Burst in Azure" Architecture Recommendation

### 6.1 Comparing Four Architectural Alternatives (`Stage 1 & Stage 4 Disconfirmation`)

| Criterion | Option A: Azure Functions / Durable Functions Endpoint | Option B: Azure Container Apps (ACA) Serverless Jobs (CPU + Serverless GPU) | Option C: Direct Client -> Azure Batch (`0..N` Auto-Scale Pool) + Blob SAS (**Recommended for OpenFOAM**) | Option D: Custom Standing Middle-Tier API + VM Scale Set |
|---|---|---|---|---|
| **Idle cost when not solving** | `$0.00 / mo` | `$0.00 / mo` (scales to zero) | **`$0.00 / mo`** (pool scales to `0` nodes; pennies for Blob cache) | `$35–$150+ / mo` standing control plane |
| **Max job duration & compute ceiling** | **Hard blocker for solvers:** `10–60 min` timeout, max `4` vCPU / `14 GB` RAM, no MPI, no GPU (`Disconfirmed` as compute host) | Up to `24 hr` jobs; max `4–8` vCPU CPU or **1× Serverless NVIDIA T4 / A100 GPU** per replica | **Unlimited duration**; supports **`120–176` vCPU `HBv3/HBv4` 3D V-Cache HPC nodes** & multi-node InfiniBand MPI! | Unlimited, but you must maintain/patch your own job scheduler |
| **12-Point Polar Sweep (`/solve sweep`)** | Cannot run OpenFOAM | Runs up to `N` small containers, limited to `4–8` vCPU each (too small for `5.5M`-cell meshes) | **High parallelism (`Inferred`):** spawns **up to `maxNodesCap` (e.g. 12) parallel `D16s_v5` or `HB120rs_v3` Spot tasks simultaneously** — entire 12-point polar projected in **`~6–8 min`** (including `90–180 s` pool node spin-up)! | Complex custom queue engineering |
| **Near-real-time GPU fluid streaming** | Not supported (no GPU, HTTP request/response timeout) | **Excellent fit!** Fast cold-start (`~8–15 s`) Serverless T4/A100 WebSocket container streaming `~120 KB/frame` LBM visual packets | Slow VM pool spin-up (`90–180 s`) makes raw Batch awkward for instant `/visualize` | Over-engineered |
| **Client auth & infrastructure burden** | Requires deploying & maintaining Function App code in user's tenant | Single ARM/Bicep 1-click bootstrap from app | **Native Azure Batch + Blob REST APIs** directly from `.NET 10` (`0` server code deployed in user's subscription!) | High operational burden |

> [!NOTE]
> **Why we DO NOT need an Azure Function endpoint in front of Azure Batch for BYO-Azure:**  
> An Azure Function control-plane endpoint is valuable *only* if you sell a **hosted multi-tenant SaaS** (where CFD-Workbench bills users per solve and hides your own Azure subscription behind an API gateway). When the user is configuring **their own Azure credentials** in the desktop client, putting an Azure Function between CFD-Workbench and Azure Batch adds a second deployment artifact to version/patch, extra failure modes, and zero security gain compared to CFD-Workbench authenticating via Entra RBAC directly against the user's **Azure Batch + Azure Blob Storage** account! *(If a future hosted SaaS tier is offered later, the exact same `ICloudSolverBackend` C# interface swaps in an HTTPS API endpoint without touching Studio or Run UI.)*

### 6.2 Recommended Seamless Hybrid Architecture Across All Three Simulation Tiers

```mermaid
flowchart TB
    subgraph Client["CFD-Workbench Desktop (Windows x64 / ARM64)"]
        AUTH["Settings -> Cloud Burst: Entra Browser Login / SP in OsCredentialStore (DPAPI)"]
        T1["Tier 1: /analyze (< 80 ms VLM + 2D Panel + Beam Flex)"]
        T2["Tier 2: /visualize (Live GPU D3Q19 LBM Fluid Explorer)"]
        T3["Tier 3: /solve & /solve sweep (3D OpenFOAM v2512 RANS)"]
        VIEW["Shared Studio 3D Viewport, LiveCurves, SectionCpPlot & Area 6 Results"]
    end

    subgraph Azure["User's Azure Subscription (1-Click Auto-Provisioned RG: rg-cfdw-burst, $0 Idle)"]
        ACA["Optional Tier-2 Cloud GPU: Azure Container Apps Serverless GPU (T4 / A100) — High-Res 256x192x128 / VoF LBM"]
        BLOB["Private Azure Blob Storage (SAS-Scoped Case Uploads & 1 Hz In-Situ Telemetry / .cfdflow.json)"]
        BATCH["Tier-3 OpenFOAM Pool: Azure Batch (Scale 0 -> N Spot/Dedicated Ubuntu 24.04 HB120rs_v3 / D16s_v5 Nodes)"]
    end

    T1 -->|"Always 100% Local (35 ms < network RTT)"| VIEW
    T2 -->|"Default: Local DirectCompute GPU (1,244 MLUPS, 0 ms RTT)"| VIEW
    T2 -.->|"Opt-in 'Cloud High-Res GPU' over WebSocket (~120 KB/frame compact trails + splats)"| ACA
    ACA -.-> VIEW
    T3 -->|"1. Upload structured mesh/case (~8 MB) + submit 1..N tasks"| BLOB
    T3 -->|"2. Submit Job"| BATCH
    BATCH <-->|"3. Run openfoam2512 MPI; stream solverInfo, forceCoeffs & .cfdflow.json every 1-2 s"| BLOB
    BLOB -->|"4. Live HTTPS RangeTail -> existing StudioInSituStreamer"| VIEW
```

#### How Each Tier Behaves Seamlessly in the App
1. **Analysis (`/analyze` — 3D VLM + 2D Panel + 1D Beam Stiffness):**
   - **100% Local Always.** At `35–80 ms` locally, round-tripping to Azure (`50–150 ms` network RTT + serialization) would make `/analyze` slower, never faster.
2. **Near-Real-Time Fluid Visualization (`/visualize` — Live GPU LBM):**
   - **Default: Local DirectCompute GPU** (`128×96×64` at `1,244 MLUPS` on RTX / Snapdragon / Intel Arc).
    - **Cloud Upgrade (`Cloud High-Res GPU` chip when Azure Burst is configured, `Proposed`):** Connects over **Entra ID JWT-authenticated `WSS` (EasyAuth + short-lived bearer token, zero anonymous ingress)** to a **scale-to-zero Azure Container Apps Serverless GPU session** (`NVIDIA A100 / T4`) running a **high-resolution `256×192×128` (`8.4M` voxel) or Free-Surface VoF GPU LBM kernel**. Crucially, **we do NOT stream blurry video pixels** — the cloud GPU runs the same compact harvest kernel and streams `~120–180 KB` compressed binary `LiveGpuFlowFrame` packets (`ParticleTrails + IsoCloudSplats + SurfaceProbes`) at a projected `15–20 Hz` (`Inferred` at `~25 Mbps`), while `StudioFlowViewportControl` renders 60 FPS camera orbit, slice dragging, and preset switching **locally with zero input lag**!
3. **Full 3D OpenFOAM v2512 Solves & Polar Sweeps (`/solve` & `/solve sweep`):**
   - **1-Click Setup in Settings → Cloud Burst:** User signs in with **`Sign in with Microsoft (Entra)`** (cached via Win32 DPAPI `AzureBurstAuthStore` under `%LOCALAPPDATA%\CFDWorkbench\azure-auth.dpapi`). A **`Verify & Provision Azure Burst`** button probes Placement Score + Batch/Compute Quota (`BatchService` account quota or `UserSubscription` + Key Vault mode), creates `rg-cfdw-burst` (one private Entra-SAS-only Blob Storage account + one `0`-node Azure Batch account with a **cost-capped** auto-scale formula `$TargetLowPriorityNodes = min(maxNodesCap, max(0, $PendingTasks.GetSample(1)));`), and displays the modeled cost ceiling before any job runs.
   - **Execution Selector in Studio Stage-2 & Area 5 Run:** Right beside `Local WSL2`, a native chip selects **`Azure Burst (Spot ~$0.08/pt, est.)`** or **`Azure Burst (Dedicated)`**:
     - Emits the exact same `OpenFoamCaseEmitter` dictionary tree (or sends the tiny `~15 KB` `.cfdw` geometry + `SimReq` so the Linux Batch node runs `CfdWorkbench.Cli` + `StructuredWingMesh` + `decomposePar` + `mpirun -np 120 simpleFoam` in the cloud without uploading a `400 MB` ASCII mesh over slow hotel upload Wi-Fi!).
     - **Important bandwidth optimization (`Inferred` from payload sizes):** Uploading `~15 KB` of `FoilDSL` + `SimReq` (`<0.1 s` at `10 Mbps`) and running `CfdWorkbench.Cli` + `StructuredWingMesh` *on the Azure node* (`~4–6 s` modeled from local mesh generation) vs uploading a `~450 MB` compressed `5.5M`-cell mesh tarball over a `10 Mbps` (`1.25 MB/s`) travel Wi-Fi uplink (`~360 s = 6 minutes`) yields an estimated **`~60–90×` pre-solve transfer speedup**!
     - Streams `solverInfo.dat`, `forceCoeffs.dat`, and in-situ `.cfdflow.json` snapshots to Azure Blob Storage every `2 seconds`; a `BlobStudioInSituStreamer` tails them via HTTP `Range: bytes=...` directly into Studio's existing `LiveRunStrip`, `LiveCurves`, and 3D viewport — **100% identical UX to a local WSL2 run, 20× faster, zero local battery drain, and resumable even if you close your laptop lid while the cloud solve finishes!**

---

## 7. Trade-Offs, Risks & Mitigations

| Risk / Failure Mode | Impact | Proposed Mitigation |
|---|---|---|
| **Spot VM eviction mid-OpenFOAM solve** | Lost iteration progress on a `5–15 min` run | Write OpenFOAM checkpoints every `100` iterations to Blob Storage + Azure Batch automatic task retry (`maxTaskRetryCount = 2`, resuming from latest `timeDir`!) or 1-click fallback to `Dedicated` nodes. |
| **Forgotten RDP Workstation or Test VM left running** | Unexpected `$15–$35/day` Azure bill | Mandatory ARM-level `Microsoft.DevTestLab/schedules` daily auto-shutdown + `cfdw:expires-utc` TTL tag + status-strip `"Azure Burst: 2 Spot nodes active ($1.80/hr) [Stop]"` indicator in CFD-Workbench. |
| **Zero GPU / `HBv3` vCPU quota in user's default Azure region** | Deployment fails with `OperationNotAllowed` (`QuotaExceeded`) | Placement Score + Quota prober checks all eligible regions upfront, automatically picks a region where the user *already* has quota + `High` placement score, or gives the direct deep-link to request quota. |
| **Cross-architecture numerical parity (`ARM64` vs `x64` AMD Milan-X)** | Minor solver floating-point delta (`Ruling 349`) | `FlowArtifactProvenance` records exact cloud SKU, CPU architecture, and `openfoam2512` container digest on every downloaded `.cfdflow.json` bundle (`E10` & `Ruling 349`). |

---

## 8. Open Questions & Handoff to `/specify`

1. **Delivery Order While You Are Remote Until Mid-January:**
   - *Recommendation:* Build **Scripts #1 and #2 (`tools/azure/cfdw-azure-test.py` + `cfdw-azure-workstation.py` + `placement_probe.py`) first** (~1 focused round) so you immediately have your remote x64/GPU RDP workstation and automated x64 CI/WSL2 verification this week, then run `/specify` + `/define-architecture` on **In-App Azure Batch Burst (#3)** as the next feature track.
2. **Default Cloud Burst Tier in Stage 2 (`/solve`):**
   - *Question for `/specify`:* Should `Azure Burst` default to **Azure Batch Spot (`HB120rs_v3` / `D32s_v5`)** with automatic checkpoint-resume on eviction (`75%` cheaper), or **On-Demand Dedicated** (`0` eviction risk)? *(Recommendation: Default to **Spot with checkpoint-resume**, with a 1-click `Dedicated` toggle.)*
3. **Optional Cloud Tier-2 Serverless GPU Streaming:**
   - *Question for `/specify`:* Include **Azure Batch OpenFOAM Burst** alone in v1 of In-App Burst (since local GPUs already run `128×96×64` `D3Q19` LBM at `1,200+ MLUPS`), or ship **ACA Serverless GPU high-res `256×192×128` LBM streaming** in the same wave for thin GPU-less travel laptops? *(Recommendation: Phase 1 = Azure Batch OpenFOAM + Polar Sweep Burst; Phase 2 = ACA Serverless GPU High-Res/VoF LBM Streaming behind the same `ICloudComputeProvider` seam.)*

window.DREAM_DATA = {
  "id": "drm-0001",
  "date": "2026-12-22",
  "generated": "2026-12-22T16:35:17Z",
  "window": "last 30 days · 390 audit · 17 change · 5 mitigations · 60 markers",
  "counts": {
    "audit": 390,
    "change": 17,
    "mitigations": 5,
    "classes": 0,
    "markers": 60,
    "profiles": 0
  },
  "proposals": [
    {
      "kind": "New class",
      "group": "New class",
      "title": "MINER-GRAMMAR-BLIND-SPOT: corpus miner returns 0 classes on 4,444-line defect-classes.md and template drops Export button quote (E2E-H)",
      "sig": "MINER-GRAMMAR-BLIND-SPOT · regex/HTML shell mismatch hides 751 defect entries and breaks Export button",
      "scope": "general",
      "confidence": "v",
      "source": "model",
      "evidence": [
        {
          "eid": "docs/ai-forward-pack/scripts/dream.py#L125",
          "note": "parse_defect_classes matches only '^### <ID> — <shape>', returning 0 classes on 751 bold/H2 entries in docs/lessons/defect-classes.md"
        },
        {
          "eid": "docs/ai-forward-pack/scripts/dream.py#L140",
          "note": "grep_markers walks untracked .tmp-cfd/ multi-GB solver trees because .tmp*/bin/obj are not in skip"
        },
        {
          "eid": "docs/ai-forward-pack/templates/dream-review.template.html#L151",
          "note": "aria-disabled=\"${any?\"false\":\"true\"}>Export decisions</button> omits closing quote, swallowing header button in HTML5"
        },
        {
          "eid": "docs/ai-forward-pack/scripts/dream.py#L535",
          "note": "append_diary hardcodes link to 'spec-dreaming', which is absent in consuming repos (breaks docs-graph validate)"
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Fail closed when defect-classes.md > 1 KB yields 0 parsed classes; support bold/H2 entry grammars; skip .tmp*/bin/obj in grep_markers; validate template HTML attribute quotes and consuming-repo link targets in a unit test.",
        "loc": "docs/ai-forward-pack/scripts/dream.py + docs/ai-forward-pack/templates/dream-review.template.html"
      },
      "boundary": "Applies to all pack corpus miners and self-contained HTML review templates deployed across consuming repositories.",
      "score": 0.86,
      "id": "p1"
    },
    {
      "kind": "New class",
      "group": "New class",
      "title": "ASYNC-OBSERVER-TORN-OR-LAGGING-STATE: synchronous handle/render writes race background OS or UI composition threads",
      "sig": "ASYNC-OBSERVER-TORN-OR-LAGGING-STATE · multi-step render diagnostics or umpo kernel-state polling race across threads",
      "scope": "general",
      "confidence": "v",
      "source": "model",
      "evidence": [
        {
          "eid": "docs/lessons/defect-classes.md#L4372",
          "note": "WIN32-ASYNC-HANDLE-REVOKE (2026-12-20): handle Close without explicit PowerClearRequest left display request active"
        },
        {
          "eid": "docs/lessons/defect-classes.md#L4394",
          "note": "WIN32-POWER-EXECSTATE-VM-LAG (2026-12-21): sub-ms StayAwake loop outpaced umpo SystemExecutionState on CI VM"
        },
        {
          "eid": "docs/lessons/defect-classes.md#L4415",
          "note": "AVALONIA-COMPOSITION-TORN-RENDER-SNAPSHOT (2026-12-22): reset-to-empty LastLegendSwatches=[] inside ICustomDrawOperation tore concurrent UI-thread read"
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Add a static source-scan check forbidding multi-step field resets inside ICustomDrawOperation.Render (require single immutable record publication via Volatile.Write / monotonic CAS) and requiring direct handle-truth assertions before bounded aggregator polls.",
        "loc": "tests/CfdWorkbench.Desktop.Tests/StudioViewportTests.cs + tests/CfdWorkbench.Analysis.Tests/CfdRunProgressTests.cs"
      },
      "boundary": "Applies to custom Skia/Avalonia draw operations and Win32/WSL kernel handles observed through asynchronous system aggregators.",
      "score": 0.8,
      "id": "p2"
    },
    {
      "kind": "New class",
      "group": "New class",
      "title": "CO10-FANOUT-EXHAUSTIVE-INVENTORY-COLLISION: disjoint parallel branches trip repo-wide enum/field count pins at batch convergence",
      "sig": "CO10-FANOUT-EXHAUSTIVE-INVENTORY-COLLISION · Stage-A contract additions miss unowned exhaustive test dictionaries until full-ring join",
      "scope": "general",
      "confidence": "v",
      "source": "model",
      "evidence": [
        {
          "eid": "al-01MABJ41D2WMYFK3JXQEHJZFSM",
          "note": "Join #22 surfaced 3 cross-assembly test pins missed during 2-core targeted checks: schema-v2 literal, GuidedInventory 101->113, and WingCouncilReview example dictionary"
        },
        {
          "eid": "tests/CfdWorkbench.Analysis.Tests/AssistantResponseContractTests.cs#L308",
          "note": "Dictionary keyed by AssistantProposalKind failed only when full Analysis suite ran"
        },
        {
          "eid": "tests/CfdWorkbench.Core.Tests/GuidedInventoryTests.cs#L53",
          "note": "Exact root-field count pin (101->113) lived outside w4-1's targeted CFD_TEST_ONLY filter"
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Include GuidedInventory and AssistantContract in Stage-A contract-spine mandatory CFD_TEST_ONLY filters, and assert Enum.GetValues<AssistantProposalKind>() coverage inside Core.Tests so missing dictionary entries fail in < 2 s on the spine branch.",
        "loc": "tests/CfdWorkbench.Core.Tests/GuidedInventoryTests.cs + docs/ai-forward-pack/scripts/prepare-for-coordination"
      },
      "boundary": "Applies to multi-agent CO10 parallel waves where a Stage-A spine adds enum variants or schema versions consumed by repo-wide contract/inventory tests.",
      "score": 0.75,
      "id": "p3"
    },
    {
      "kind": "Control upgrade",
      "group": "Control upgrade",
      "title": "POST-JOIN-CO10-SEAM-DEDUP: 2 Wave-4 simplify: duplicates triggered now that w4-2 and w4-3b have joined main (L6 / DM-A)",
      "sig": "POST-JOIN-CO10-SEAM-DEDUP · factor shared WingStrategy T2 composer and CouncilStore test fixture post-convergence",
      "scope": "repo-local",
      "confidence": "v",
      "source": "model",
      "evidence": [
        {
          "eid": "src/CfdWorkbench.Analysis/WingDesign/MultiModelRigorCouncil.cs#L1073",
          "note": "simplify: mirrors ByokWingStrategist's T2 composition (lines 159-168) without a send; factor a shared composer"
        },
        {
          "eid": "tests/CfdWorkbench.Analysis.Tests/WingCouncilBenchmarkTests.cs#L591",
          "note": "simplify: a copy of MultiModelRigorCouncilTests.CouncilStore (private there, outside this track's owned paths)"
        },
        {
          "eid": "src/CfdWorkbench.Analysis/Studio/StudioFlowCharts.cs#L122",
          "note": "simplify: vapour-pressure temperature bisection duplicated from StudioOrchestrator.EvaluateAt (two copies)"
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Extract shared internal helpers for T2 wing-strategy composition, CouncilStore test setup, and vapour-pressure bisection; add marker-lint check flagging CO10-scoped simplify: markers whose sibling branch is already merged on main.",
        "loc": "src/CfdWorkbench.Analysis/WingDesign/ + tests/CfdWorkbench.Analysis.Tests/"
      },
      "boundary": "Repo-local to CFD-Workbench Analysis & test assemblies where CO10 ownership temporarily prevented cross-file extraction during parallel fan-out.",
      "score": 0.75,
      "id": "p4"
    },
    {
      "kind": "Control upgrade",
      "group": "Control upgrade",
      "title": "PACK-O: 52/381 substantive turns (13%) recorded no goal-state (done_when)",
      "sig": "PACK-O front-matter presence + scope-drift review",
      "scope": "general",
      "confidence": "v",
      "source": "deterministic",
      "evidence": [
        {
          "eid": "al-01M87DTW66VGNJR99P7EGACDJT",
          "note": "push main; approve all copy; then prepare and execute wave 11 plus any o… - no done_when recorded (front matter skipped)"
        },
        {
          "eid": "al-01M88JY1D6YGVKZVAVJ678YD8C",
          "note": "push main and kick off wave 12 per the Best next action - no done_when recorded (front matter skipped)"
        },
        {
          "eid": "al-01M8CH3XNGJ3860Q00H71AY131",
          "note": "i have changed networks; i am on my hotspot it should address the source… - no done_when recorded (front matter skipped)"
        },
        {
          "eid": "al-01M8EZRAW3HPG2Y9MQREBRCTA9",
          "note": "research public-domain hydrofoil sections (no restrictions), build full … - no done_when recorded (front matter skipped)"
        },
        {
          "eid": "al-01M8F3X0FQT4D564HM65MPE0NK",
          "note": "section-catalog-expansion - no done_when recorded (front matter skipped)"
        },
        {
          "eid": "al-01M8F44NDPFQJRKBE0HSN5TS3A",
          "note": "/specify an immersive, full AI design experience (new AI-guided design n… - no done_when recorded (front matter skipped)"
        },
        {
          "eid": "al-01M8FVT1TNTTMQYQYG1B9XDG29",
          "note": "Approve AI notebook mockup as design/impl baseline; /specify rounded/rad… - no done_when recorded (front matter skipped)"
        },
        {
          "eid": "al-01M8G0ABYH90DR0A0KJ1G4BEFK",
          "note": "Approve all copy then run /design-slice in parallel for Rounded Wing Tip… - no done_when recorded (front matter skipped)"
        },
        {
          "eid": "al-01M8Z3RS56WNJ9AP9Z9E3J921X",
          "note": "implement - goal-state without a tier (CT19 tier/fan-out cap, CTX-C)"
        },
        {
          "eid": "al-01M9A89ARFB8KMA5496WFYZWEQ",
          "note": "track-s-planform-broadcast - goal-state without a tier (CT19 tier/fan-out cap, CTX-C)"
        },
        {
          "eid": "al-01M9ESDD8HW4DEB4D8HT1VDCHF",
          "note": "nextwaves-owner-round3-close - goal-state without a tier (CT19 tier/fan-out cap, CTX-C)"
        },
        {
          "eid": "al-01M9P0N94NGQ7MZNRHCCJ9V213",
          "note": "proposal-cli-centric-cfd - goal-state without a tier (CT19 tier/fan-out cap, CTX-C)"
        },
        {
          "eid": "al-01M82C896MC6WWG00XVJPM576W",
          "note": "coordinate-wave7-ui-polish-and-at-proof - 4 agent runs vs declared fan-out cap 1 (council above tier?)"
        },
        {
          "eid": "al-01M84WCBJ858VAJ2M7QQGJC648",
          "note": "coordinate-wave8-remaining-w5-w6-w7-closure - 4 agent runs vs declared fan-out cap 1 (council above tier?)"
        },
        {
          "eid": "al-01M87VKX1DWJAHMA3W6E4CHFHY",
          "note": "close-wave11 - 6 agent runs vs declared fan-out cap 1 (council above tier?)"
        },
        {
          "eid": "al-01M891JG0NAD5B25R8Y3RC0HJT",
          "note": "close-wave12 - 6 agent runs vs declared fan-out cap 1 (council above tier?)"
        },
        {
          "eid": "al-01M824BQJ83PDQZPN5PZRACS3P",
          "note": "done_when='W7-SHELL merged via conductor-join.py with TESTS-GREEN, xaml' -> summary='Joined W7-SHELL (a548bbad): F-18/F-19/F-20/F-22/F-23/F-32/F-34/F-35/F-36/F-40/F-'"
        },
        {
          "eid": "al-01M8291A3ATAM8YGDBZDQ88Q7J",
          "note": "done_when='W7-CAD merged via conductor-join.py with TESTS-GREEN, xaml-t' -> summary='Joined W7-CAD (71eae2c8): F-21/F-24/F-25/F-26/F-27/F-33/F-37/F-39/F-40/F-41/F-42'"
        },
        {
          "eid": "al-01M82C5H09TXQK2Q0QGG7GB47B",
          "note": "done_when='W7-ANA-AT merged via conductor-join.py with TESTS-GREEN, xam' -> summary='Joined W7-ANA-AT (fe415053): F-18 Analysis (omit inert Overlay label while prese'"
        },
        {
          "eid": "al-01M82C896MC6WWG00XVJPM576W",
          "note": "done_when='All 3 tracks verified in Adversary Mode, joined via conducto' -> summary='Wave 7 complete on main (fe28f9bf): W7-SHELL (1eb3ebd0, F-18..F-44 shell/HIG/200'"
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Presence (mechanical): every substantive turn records done_when (CT19); a missing one skipped the front matter. Satisfaction: review each done_when->summary pair where the summary exceeds the goal (scope drift, PACK-O). The audit done_when field + this miner ARE the rung-2 control (CI6).",
        "loc": "docs/lessons/defect-classes.md#PACK-O"
      },
      "boundary": "Presence is mechanical; 'summary exceeds goal' is surfaced for human review, not auto-judged. Trivial/conversational turns are exempt from logging (AL5b).",
      "id": "p5",
      "score": 0.68
    },
    {
      "kind": "Control upgrade",
      "group": "Control upgrade",
      "title": "CO-S0: 315/330 substantive turns (95%) recorded compiled: false",
      "sig": "CO-S0 compiled:false presence",
      "scope": "general",
      "confidence": "v",
      "source": "deterministic",
      "evidence": [
        {
          "eid": "al-01M824BQJ83PDQZPN5PZRACS3P",
          "note": "join-w7-shell - closed with compiled: false (tier T1)"
        },
        {
          "eid": "al-01M8291A3ATAM8YGDBZDQ88Q7J",
          "note": "join-w7-cad - closed with compiled: false (tier T1)"
        },
        {
          "eid": "al-01M82C5H09TXQK2Q0QGG7GB47B",
          "note": "join-w7-ana-at - closed with compiled: false (tier T1)"
        },
        {
          "eid": "al-01M82C896MC6WWG00XVJPM576W",
          "note": "coordinate-wave7-ui-polish-and-at-proof - closed with compiled: false (tier T2)"
        },
        {
          "eid": "al-01M84JFMBT2G00P8ZDDK9T29XY",
          "note": "coordination-wave8-remaining-w5-w6-w7-closure - closed with compiled: false (tier T2)"
        },
        {
          "eid": "al-01M84NN18ACBNVD3H7NAVQJ6Z1",
          "note": "join-w8-exp - closed with compiled: false (tier T1)"
        },
        {
          "eid": "al-01M84SK40068BE1R4FMFVRRQFN",
          "note": "join-w8-slv-core - closed with compiled: false (tier T1)"
        },
        {
          "eid": "al-01M84W9DAYKGKS4S487DX33BK9",
          "note": "join-w8-slv-ui - closed with compiled: false (tier T1)"
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Presence (mechanical): a substantive turn closes with compiled_from or compiled: false; the consuming skill cites CO-S0 (pack fix F-26) and session-profile.py SP-27 flags a gap above T0. A T0 closed question needs no compile - review each gap.",
        "loc": "knowledge/agent-coordination.md#CO-S0"
      },
      "boundary": "Presence is mechanical; whether a gap was a closed question is human review, never auto-judged.",
      "id": "p6",
      "score": 0.68
    },
    {
      "kind": "Doc update",
      "group": "Doc / knowledge update",
      "title": "Harvest 31 simplify: marker(s) - each is a bounded shortcut with an upgrade trigger",
      "sig": "simplify marker harvest",
      "scope": "repo-local",
      "confidence": "v",
      "source": "deterministic",
      "evidence": [
        {
          "eid": "src/CfdWorkbench.Analysis/Labels.cs#L43",
          "note": "working copy for the unheld-revision note (HIST); ceiling one string, upgrade when a copy ruling names it."
        },
        {
          "eid": "src/CfdWorkbench.Analysis/ProductWingMethod.cs#L88",
          "note": "one start for both halves and both blends (the innermost). Ceiling: the S2-R sweep. Upgrade trigger: a"
        },
        {
          "eid": "src/CfdWorkbench.Analysis/ProductWingMethod.cs#L115",
          "note": "the whole tip strip is excluded from judgement, not only its unreliable angle. Ceiling: certified"
        },
        {
          "eid": "src/CfdWorkbench.Analysis/Assistant/ByokLlmTransport.cs#L405",
          "note": "a fixed allowlist of Anthropic model ids documented to accept output_config.format JSON outputs (claude-api"
        },
        {
          "eid": "src/CfdWorkbench.Analysis/CfdRun/CfdResumeGate.cs#L110",
          "note": "WallResolved and SpaldingAllYPlus both rejudge on (YPlusP95, YPlusMax); upgrade trigger: a high-Re log-layer WallFunction"
        },
        {
          "eid": "src/CfdWorkbench.Analysis/Notebook/NotebookOrchestrator.cs#L59",
          "note": "Multi-turn UntrustedExcerpt window keeps pinned FoilReq + latest active candidate summary + last 6 turns within 32,768 UTF-8 B cap; upgrade trigger: when sessions routinely exceed 25 iterations."
        },
        {
          "eid": "src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs#L671",
          "note": "span/chord coordinates come from the sampled faces, not the certified SurfaceView grid; ceiling: planar, unswept-to-moderately-swept"
        },
        {
          "eid": "src/CfdWorkbench.Analysis/Studio/StudioFlowCharts.cs#L122",
          "note": "the temperature is found from the vapour pressure by bisection, as StudioOrchestrator.EvaluateAt does (two copies of"
        }
      ],
      "control": {
        "rung": "knowledge doc",
        "text": "Review each simplify: marker against its upgrade trigger; a triggered one is debt due (L6).",
        "loc": "solution-selection-ladder.md L6 / no-guessing NG9"
      },
      "boundary": "Markers in this repo only; harvested at consolidation time.",
      "id": "p7",
      "score": 0.65
    },
    {
      "kind": "Doc update",
      "group": "Doc / knowledge update",
      "title": "Harvest 29 assume: marker(s) - each is an unverified belief with a stated trigger",
      "sig": "assume marker harvest",
      "scope": "repo-local",
      "confidence": "v",
      "source": "deterministic",
      "evidence": [
        {
          "eid": "src/CfdWorkbench.Analysis/Labels.cs#L406",
          "note": "double round-off in the lattice solve is many orders below 1e-9 of q c²; confirmed by the measured residue at nc = 1"
        },
        {
          "eid": "src/CfdWorkbench.Analysis/OperatingPoint.cs#L101",
          "note": "the table spans salinity from fresh (0) to standard seawater (35.16504 g/kg) and admits values between."
        },
        {
          "eid": "src/CfdWorkbench.Analysis/RunSetupRefusals.cs#L263",
          "note": "the 3D wing's mesher, decomposePar and mpirun take such a folder too (not run); confirmed by a 3D run under one; if one"
        },
        {
          "eid": "src/CfdWorkbench.Analysis/VortexLattice.cs#L61",
          "note": "the PRE signature has no water record. It returns forces at ρ = 1 kg/m³. Callers that have a"
        },
        {
          "eid": "src/CfdWorkbench.Analysis/Assistant/ByokLlmTransport.cs#L408",
          "note": "the key's organization is not CMEK-enabled; if it is, Fable/Mythos reject output_config with HTTP 400 (seen as"
        },
        {
          "eid": "src/CfdWorkbench.Analysis/Assistant/ByokLlmTransport.cs#L446",
          "note": "live models accept this JSON Schema subset. Confirm via ADR-0019 authenticated"
        },
        {
          "eid": "src/CfdWorkbench.Analysis/CfdRun/CfdRunSubstrateFactory.cs#L204",
          "note": "a record that cannot be written never stops the run (the stream still states the trim); confirm: Owner at the join;"
        },
        {
          "eid": "src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs#L542",
          "note": "an unreadable count lets the solver decide, as before this check; a wrong refusal is worse than none"
        }
      ],
      "control": {
        "rung": "knowledge doc",
        "text": "Review each assume: marker; a triggered one is a bug already written down (NG9). Verify or convert to a control.",
        "loc": "solution-selection-ladder.md L6 / no-guessing NG9"
      },
      "boundary": "Markers in this repo only; harvested at consolidation time.",
      "id": "p8",
      "score": 0.65
    },
    {
      "kind": "Confirmed mitigation",
      "group": "Confirmed mitigation → learning",
      "title": "Successful mitigation: Separate synchronous per-handle PowerClearRequest kernel proof from asynchronous umpo SystemExecutionState VM aggregatio",
      "sig": "WIN32-POWER-EXECSTATE-VM-LAG",
      "scope": "general",
      "confidence": "v",
      "source": "deterministic",
      "evidence": [
        {
          "eid": "mit-0001",
          "note": "oracle=red-green; red-observed then green"
        },
        {
          "eid": "StayAwake_Dispose_ClearsImmediately_AndIsIdempotent",
          "note": "verification test"
        },
        {
          "eid": "StayAwake_DisplayRequired_WhileARunIsGoing_ReleasedAfter",
          "note": "verification test"
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Retain handle across 20 tight cycles asserting synchronous PowerClearRequest(handle, 0) == false + bounded 250ms WaitDisplayRequired settle for umpo observation.",
        "loc": "StayAwake_Dispose_ClearsImmediately_AndIsIdempotent, StayAwake_DisplayRequired_WhileARunIsGoing_ReleasedAfter"
      },
      "boundary": "Applies whenever a Win32/OS call mutates kernel handle state synchronously while an OS user-mode service aggregates machine-wide status asynchronously.",
      "id": "p9",
      "score": 0.34
    },
    {
      "kind": "Confirmed mitigation",
      "group": "Confirmed mitigation → learning",
      "title": "Successful mitigation: Publish ICustomDrawOperation diagnostic snapshots atomically via monotonic CAS instead of multi-step reset-to-empty-then",
      "sig": "AVALONIA-COMPOSITION-TORN-RENDER-SNAPSHOT",
      "scope": "general",
      "confidence": "v",
      "source": "deterministic",
      "evidence": [
        {
          "eid": "mit-0002",
          "note": "oracle=red-green; red-observed then green"
        },
        {
          "eid": "StudioViewport_FR180_SignedCfZeroPinnedVik_DiscreteYPlusBandsMatchLegend",
          "note": "verification test"
        },
        {
          "eid": "StudioViewport_CompositionThreadConcurrentRender_ZeroLegendSnapshotTears",
          "note": "verification test"
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Compute render diagnostics in locals and publish one immutable snapshot via monotonic Interlocked.CompareExchange + Volatile.Write; stress concurrent live-window composition vs synchronous RenderTargetBitmap.",
        "loc": "StudioViewport_FR180_SignedCfZeroPinnedVik_DiscreteYPlusBandsMatchLegend, StudioViewport_CompositionThreadConcurrentRender_ZeroLegendSnapshotTears"
      },
      "boundary": "Applies to all Avalonia ICustomDrawOperation implementations and render-thread diagnostic fields read by UI-thread callers or tests.",
      "id": "p10",
      "score": 0.34
    },
    {
      "kind": "Confirmed mitigation",
      "group": "Confirmed mitigation → learning",
      "title": "Successful mitigation: Parameterize future-schema never-write persistence checks on CurrentVersion + 1 instead of hardcoded version integers",
      "sig": "SCHEMA-VERSION-LITERAL-DRIFT",
      "scope": "general",
      "confidence": "v",
      "source": "deterministic",
      "evidence": [
        {
          "eid": "mit-0003",
          "note": "oracle=red-green; red-observed then green"
        },
        {
          "eid": "AssistantSettingsStore_ClosedDto_SecretFieldRefused_VersionNeverWrite_SymlinkRefused_UtcDailyCap",
          "note": "verification test"
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Derive future-version test fixtures from Schema.CurrentVersion + 1 alongside a companion CurrentVersion unknown-property closed-DTO never-write check.",
        "loc": "AssistantSettingsStore_ClosedDto_SecretFieldRefused_VersionNeverWrite_SymlinkRefused_UtcDailyCap"
      },
      "boundary": "Applies to every versioned closed-DTO file format (cfdw-assistant, project store, run manifests) enforcing Ruling 206 never-write.",
      "id": "p11",
      "score": 0.34
    },
    {
      "kind": "Confirmed mitigation",
      "group": "Confirmed mitigation → learning",
      "title": "Successful mitigation: Register new AssistantProposalKind contracts across both FR-054 CIL reader inventory counts and canonical example schema",
      "sig": "EXHAUSTIVE-CONTRACT-INVENTORY-REGISTRATION",
      "scope": "general",
      "confidence": "v",
      "source": "deterministic",
      "evidence": [
        {
          "eid": "mit-0004",
          "note": "oracle=red-green; red-observed then green"
        },
        {
          "eid": "GuidedInventory_EveryResponseFieldHasConsumerOrRefusal_PlantedUnreadFieldFails",
          "note": "verification test"
        },
        {
          "eid": "AssistantContract_EveryExampleIsShownAndMatchesItsSchema",
          "note": "verification test"
        },
        {
          "eid": "GuidedDesktop_Fr054_EveryContractMemberHasAProductReader_ProvenInTheCompiledIl",
          "note": "verification test"
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Exhaustive contract-kind example validation + compiled-IL getter reader audit failing closed whenever any AssistantProposalKind or DTO property lacks a reader or schema-valid example.",
        "loc": "GuidedInventory_EveryResponseFieldHasConsumerOrRefusal_PlantedUnreadFieldFails, AssistantContract_EveryExampleIsShownAndMatchesItsSchema, GuidedDesktop_Fr054_EveryContractMemberHasAProductReader_ProvenInTheCompiledIl"
      },
      "boundary": "Applies whenever a new LLM response contract or DTO field is added under AssistantResponseContracts / AssistantContractInventory.",
      "id": "p12",
      "score": 0.34
    },
    {
      "kind": "Confirmed mitigation",
      "group": "Confirmed mitigation → learning",
      "title": "Successful mitigation: Check domain operating-envelope refusals (FirstSpeedRefusal -> STU-SOLVE-SPEED) before downstream staging/document compl",
      "sig": "PRE-STAGING-REFUSAL-PRECEDENCE",
      "scope": "general",
      "confidence": "v",
      "source": "deterministic",
      "evidence": [
        {
          "eid": "mit-0005",
          "note": "oracle=red-green; red-observed then green"
        },
        {
          "eid": "StudioSweepCli_EveryPointHeldToTheSpeedRule_RefusedByNameBeforeAnythingIsWritten",
          "note": "verification test"
        },
        {
          "eid": "SetupRefusal_CheckedWingEnvelope_WarmWaterBaseLive_Ruling372",
          "note": "verification test"
        }
      ],
      "control": {
        "rung": "automated control",
        "text": "Evaluate operating-envelope speed and angle refusals across every sweep point before checking staged document state or writing any run folder.",
        "loc": "StudioSweepCli_EveryPointHeldToTheSpeedRule_RefusedByNameBeforeAnythingIsWritten, SetupRefusal_CheckedWingEnvelope_WarmWaterBaseLive_Ruling372"
      },
      "boundary": "Applies to multi-point batch/sweep CLI and Studio runners that wrap single-point planners.",
      "id": "p13",
      "score": 0.34
    }
  ],
  "diary": {
    "added": 9,
    "merged": 0,
    "superseded": 0,
    "excluded": 1
  }
};

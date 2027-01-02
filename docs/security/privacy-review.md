---
id: privacy-review
title: Offline application privacy review
type: privacy-review
status: proposed
owner: "@cfd-owner-20260923"
phase: architecture
tags: [privacy, application, local-files]
links:
  - {to: design-solver-time, rel: documents}
  - {to: architecture-application, rel: documents}
  - {to: design-application-foundation, rel: documents}
  - {to: design-application-contracts, rel: documents}
  - {to: design-app-shell, rel: documents}
  - {to: design-m12b-points, rel: documents}
  - {to: design-m12b2-3d-elevations, rel: documents}
  - {to: design-m12c-section-editor, rel: documents}
  - {to: design-planform-point-verbs, rel: documents}
  - {to: design-rounded-wing-tips, rel: documents}
  - {to: design-ai-guided-design-notebook, rel: documents}
  - {to: design-local-optimization, rel: documents}
  - {to: design-council-native-design, rel: documents}
  - {to: design-local-app-record, rel: documents}
review-by: 2027-03-23
summary: >-
  Captures identifying source comments, names, local paths and retained recovery/history for the offline slice.
  No personal-data transfer is introduced; metadata minimization and explicit local retention remain testable
  implementation obligations rather than assumed properties of the toolkit.
review-suggested:
  - { by: design-application-contracts, on: 2026-09-23, reason: "Serial contract completion adds durable edit receipts, bounded writer-reader admission and explicit typed session/store seams." }
  - { by: architecture-application, on: 2026-09-23, reason: "Owner Ruling 13 accepts conditional native M1 architecture and serial core implementation; product proof gates remain open." }
  - { by: design-application-foundation, on: 2026-09-23, reason: "R17-19 reviewed evaluator v2 and native-store companion changed this dependency; review current contract claims" }
---

# Offline application privacy review

## Personal-data inventory

| Category | Store and purpose | Retention / reader |
|---|---|---|
| Names/comments in authored source | Exact local project bytes, user design intent | Immutable history until user deletes project; parser/native literal display |
| Local file paths | File adapter/session preference, user-selected storage | Session/recent-file policy must be explicit; excluded from telemetry |
| Recovery draft | Local draft over accepted base, crash recovery | Until explicit resume/discard; never silently promoted |
| Recent-file paths (1.6, [app shell](../design/app-shell.md) §4.5) | `recent/recent.json` (0600, directory 0700), Start's Recent group and File ▸ Open Recent (CAD-14) | At most 10, oldest dropped; File ▸ Open Recent ▸ Clear Menu empties it (a failed Clear is reported); never in the layout file, telemetry or stderr; residual: no age limit, uninstall leaves the file, Windows rights path owed before Windows ships |
| Layout preferences (1.6, app shell §3.4) | `layout/layout.json`: pane ids, sizes, float positions and screen bounds; no display names | Type-1, replaced by Reset layout or deletion; not personal beyond a weak device fingerprint |

M1 adds no rider data, account, payment, third-party service or telemetry exporter. User source may still
identify a person; “offline” does not mean no personal data.

B0 fixes the retention contract: full accepted history persists until user deletion, never silently pruned;
recovery persists until explicit disposition or complete admitted replacement. *(Superseded 2026-09-27 by the
[app shell](../design/app-shell.md) §4.5: M1.2a keeps a durable recent-file list of at most 10 paths with a Clear
path; the earlier sentence said M1 had none.)* Shell and session events are a local 256-event ring discarded at close, with no source/path/vertex/name
or content-hash identifiers and no exporter. Since FR-006 one part of them outlives the run: the [local app record](../design/local-app-record.md)
keeps times of starts, ends and crashes, error types and codes and the name of the last shell event in a capped file on this computer. These are product obligations; executable session tests prove
recovery isolation/ownership, not runtime sink minimization. The [contract proof](../proof/application-contracts.md)
retains that distinction.

## Findings register (generated)

| source | Data flow / category | LINDDUN finding | Disposition | Control / rationale | Retention & rights path |
|---|---|---|---|---|---|
| [design-ai-guided-design-notebook](../design/ai-guided-design-notebook.md) | Rider mass, skill level, and riding brief text sent to user-configured BYOK LLM | **D / I / U:** User's personal riding profile & prose cross device boundary to user-chosen LLM provider | **mitigate** | Explicit **byte-exact redacted payload preview** (`AssistantConsentPreviewDialog`, `COPY-896..900`, showing `EffectiveModelId`) before every send; zero silent sends; `PromptRedactor` strips OS paths, usernames, hostnames, and secrets; zero CFD-Workbench server or telemetry | User-chosen BYOK provider retention applies once user clicks **Send to model**; local copy lives only in user's `.cfdw.json` (user can delete file at any time) |
| [design-ai-guided-design-notebook](../design/ai-guided-design-notebook.md) | Local `.cfdw.json` `Envelope.notebook` transcript | **L / U:** Retained prompts and grill answers remain in saved project file | **mitigate** | Explicit disclosure in `COPY-932` (*"Your notebook transcript and FoilReq stay saved in project history"*) + inspectable in UI | Local file under OS-user ACL; deleted when user deletes `.cfdw.json` |
| [design-ai-guided-design-notebook](../design/ai-guided-design-notebook.md) | Local telemetry ring & `assistant-audit.jsonl` | **D:** Prompts or rider mass leaking into telemetry/audit logs | **mitigate** | Telemetry & audit entries store only `payloadSha256`, byte count, token counts, duration, `EffectiveModelId`, disposition, and error code — **zero prompt text, zero rider mass, zero paths/names** | Audit JSONL under user's private `0700`/DACL app data dir; telemetry ring in-memory only (cleared on exit) |
| [design-app-shell](../design/app-shell.md) | Recent files: absolute paths (can carry the account name, client or project names) | I / L | mitigate | only in `recent/recent.json` (0600, directory 0700); never in the layout file, telemetry or stderr | ≤ 10 entries, oldest dropped; **File ▸ Open Recent ▸ Clear Menu** empties it (failure reported); deleting the file removes it |
| [design-app-shell](../design/app-shell.md) | Recent files | U: unaware that recents are kept | mitigate | the standard Open Recent menu shows exactly what is kept, with Clear Menu | as above; **residual:** no age limit (count only); uninstall leaves the file; a Windows rights path is a condition before Windows ships |
| [design-app-shell](../design/app-shell.md) | Telemetry, stderr | D: disclosure through events or crash output | mitigate | closed ids and counts only; crash handlers write type + code; marker-injection test across all rings and stderr | rings in memory, cleared on quit |
| [design-app-shell](../design/app-shell.md) | Layout file: screen bounds | L: weak device fingerprint | accept | bounds only (display names dropped — minimization); local, never transmitted | until Reset layout rewrites it or the file is deleted |
| [design-app-shell](../design/app-shell.md) | Open-failure alerts | D: path on screen | accept | local display within purpose; the alert shows the file name, the full path only in the accessible description | not stored |
| [design-app-shell](../design/app-shell.md) | All preference files | N: non-compliance | accept | no transfer, no third party, local single user; no regulation expected unless export or sync is added | — |
| [design-app-shell](../design/app-shell.md) | Selection, estimates, pane content | — | — | not persisted, not logged | — |
| [design-application-contracts](../design/application-contracts.md) | Source, IDs, path · linkability/identifiability/disclosure | Retained personal text can leak through events | Mitigate no raw text/hash/path telemetry, local-only 256-event ring; no MRU persistence | Product sink-marker test remains required |
| [design-application-contracts](../design/application-contracts.md) | History/operation receipts · non-repudiation/detectability | Local record may be mistaken for authenticated actor proof | Mitigate explicit operation-only identity; no author identity | Typed schema has no actor field |
| [design-application-contracts](../design/application-contracts.md) | Full snapshots/recovery · unawareness | Old comments and failed edits remain | Mitigate explicit retained-history/recovery disclosure and discard; no silent pruning | Recovery offer/cancel fixtures; native UI proof outstanding |
| [design-application-contracts](../design/application-contracts.md) | Local file retention · non-compliance | No server rights/deletion guarantee | Transfer OS-user ACL and user-controlled deletion; shared-device residual | No external data/account flows; native ACL proof remains |
| [design-application-foundation](../design/application-foundation.md) | Source names/comments and file paths · L/I/D/D | Identifying content could enter logs or leave device | Mitigate: metadata-only local logs; no network exporter | Marker in path/source absent from logs; offline walk |
| [design-application-foundation](../design/application-foundation.md) | Accepted history · N | Local facts might imply authenticated personal attribution | Mitigate: no authenticated-author claim; operation identity only | CLI/UI copy and schema omit fabricated actor |
| [design-application-foundation](../design/application-foundation.md) | Recovery/history · U | User unaware incomplete source is retained | Mitigate: explicit recovery offer, retained-history disclosure | Reopen invalid draft labels accepted versus recovery |
| [design-application-foundation](../design/application-foundation.md) | Local documents · N-compliance | Retention/access depends on local device policy | Transfer: OS-user filesystem ACL; explicit residual shared-device access | No egress or credential use; no application-encryption claim |
| [design-council-native-design](../design/council-native-design.md) | The designer's written request, redacted, to two to four model providers (Anthropic, OpenAI-compatible, Google Gemini, xAI) | D / I / L: free text can hold a name, an e-mail address, a phone number or a client's project | mitigate | Basis: the person's own act for this one run, after a card or CLI preview that shows the exact outgoing words, each provider and its address. Purpose: the design review only. Secrets, saved keys, the account name, the machine name and local paths are removed. **Limit:** a path whose spaced name has no following separator or known file type can keep its tail (for example `C:\Work\Client Acme` or `/Users/jane doe/notes`); check the preview. Names of people, e-mail addresses and phone numbers are not removed, and the consent says so | The app keeps the words in the session of the project until the person deletes the project. What a provider keeps: **not known**, see the open decision |
| [design-council-native-design](../design/council-native-design.md) | Structured numbers only: brief numbers, catalogue rows and baseline results | L: a load gives the mass of the rider and the kit | accept | Chosen by the person. The written request is held back. No name goes with the numbers | As above |
| [design-council-native-design](../design/council-native-design.md) | Session context: turn, blocking-issue and repair counts, and one closed outcome word | D / U: earlier messages could leave without being seen | mitigate | Counts only, in both modes. No earlier message, repair text or blocking-issue text is sent. The consent says that the counts are sent | Not stored apart from the session |
| [design-council-native-design](../design/council-native-design.md) | Answers and drafts of each model, passed to the other providers in later rounds | D / U: an answer can repeat the person's words to a provider | mitigate | The other providers have the same words by the same consent. Provider names, secrets and paths are scrubbed. A draft that scrubbing would change is held back and the review reads partial. The consent says that answers and drafts are passed on | As the first row, at each provider |
| [design-council-native-design](../design/council-native-design.md) | Report file of the CLI (`--out`, `--json`) and the copy in the memory of Studio | D / L: answers and drafts in a file; answers can quote the request | mitigate | Written only where the person names a path. It holds the packet's hash and not the packet. Studio writes no report file today | The person deletes the file. The copy in Studio ends with the session |
| [design-council-native-design](../design/council-native-design.md) | Assistant audit file and telemetry of a council run | D: words in logs | mitigate | Hash, sizes, token counts, model id, duration and codes. No prompt, answer or draft text | The private application folder of the user; telemetry ends with the process |
| [design-council-native-design](../design/council-native-design.md) | Pending preview: words and packet in memory, two digests in `council-preview.sha256` | D: a declined request stays in memory | accept | Nothing is sent. The file holds digests only | Memory ends with the process; the next preview replaces the file |
| [design-local-app-record](../design/local-app-record.md) | Local app record: times of each start, end and crash | L / I: they show when and how long a person works | mitigate | on this computer only; private folder; off switch by a file named `off`; no name of a person, computer or file | 2 MiB over two files, oldest dropped; **residual:** no age limit |
| [design-local-app-record](../design/local-app-record.md) | Local app record: session id, process id, app, Windows and runtime versions | L: lines of one run can be joined; versions are a weak device trait | accept | the id is random at each start and names nobody | as above |
| [design-local-app-record](../design/local-app-record.md) | Local app record: exception type, error code, frames, last event | D: a file, foil or person's name could ride in a text value | mitigate | only names of loaded types of the product, .NET and the UI toolkit, codes from the product's list and events from a list; anything else is `unlisted`; no message, path or file name has a field | as above |
| [design-local-app-record](../design/local-app-record.md) | Markers `open-<session id>` | L: one empty file for each session that has not ended | accept | empty; named by the random id; removed at the end of the session or when the next start judges it | removed with the folder |
| [design-local-app-record](../design/local-app-record.md) | The record as a whole | U: the person does not know that it is kept | mitigate, **open** | the About page is slice 4: it says what is kept, switches it off, opens the folder and deletes the record. It blocks a release | delete the folder by hand until then |
| [design-local-app-record](../design/local-app-record.md) | The record as a whole | N: retention without a limit of age, and a file that stays after uninstall | **open** | rows: a 30 day age limit; uninstall removes the folder or says that it stays | as above |
| [design-local-app-record](../design/local-app-record.md) | A request to send the file | D / N: a new flow with a new purpose | not built | no code sends it. Before anybody is asked to send it: a stated purpose and receiver, a preview of the exact lines, the person's own act each time, and a retention period at the receiver | none |
| [design-local-optimization](../design/local-optimization.md) | `OptimizationExperiment` & `OptimizationTelemetry` | PII / hostname / local path leakage into project file or CLI output | Mitigate: purely numeric/geometric identifiers (`UUID`, `SurfaceHash`, `FoilDSL`), zero user/host/path fields, verified by `PROOF-PII`. |
| [design-m12b-points](../design/m12b-points.md) | gesture and apply events (local ring) | D: disclosure through logs | mitigate | no ids, names or positions | in-memory ring of 256; gone at exit |
| [design-m12b2-3d-elevations](../design/m12b2-3d-elevations.md) | view and gesture events (local ring) | D: disclosure through logs | mitigate | no ids, names or positions | in-memory ring of 256; gone at exit |
| [design-m12c-section-editor](../design/m12c-section-editor.md) | section events (local ring) | D: disclosure through logs | mitigate | no profile names, ids or positions | in-memory ring of 256; gone at exit |
| [design-planform-point-verbs](../design/planform-point-verbs.md) | point-verb events (local ring) | D: disclosure through logs | mitigate | no ids, names or positions | in-memory ring of 256; gone at exit |
| [design-rounded-wing-tips](../design/rounded-wing-tips.md) | Local tip-edit telemetry events (`tip.edit`, `export.tipcap`) | **D:** Disclosure of foil/user names or paths through logs | **mitigate** | Local 256-event in-memory ring carries only event name, `kind`/`tipKind`, `code`, `splits`, `durationMs` — zero foil names, paths, or vertex IDs | In-memory ring cleared on exit; zero network transmission |
| [design-rounded-wing-tips](../design/rounded-wing-tips.md) | `.foil` / `.cfdw.json` geometry source | **L / I / U / N:** No new personal data introduced beyond existing local geometry files | **transfer** | Governed identically by `docs/security/privacy-review.md` (local OS-user ACL, user-controlled file deletion, zero egress) | Local file under user control |
| [design-solver-time](../design/solver-time.md) | Device profile and timings | Linkability by hardware combination, disclosure of identity in logs | minimize | Model and version only, no hostname, serial, account, paths or design bytes. No upload by the CLI. | Local files under operator control. Only the redacted proof is published. |

<!-- rolled up from 13 artifact(s) by docs-graph.py rollup on 2027-01-01 -->


## Open decision before the first live council run

**Owner of the decision: the human.** The council sends a person's words to two to four providers. This repository does not
record, for any of the four, how long a request is kept, whether it is used for training, or in which region it is stored
and processed. The request asks one provider format (OpenAI Responses) not to store it (`store: false`); the other formats
carry no such field, and what each provider then does is **not known**. No live council run was made in this work.

Before the first live run the human records, for each provider account that will hold a seat: retention, training use,
region, and the terms that say so with their date. A provider without that record holds no seat in a run with real words.
The app does not enforce this.
This section states data flows. It is not legal advice, and no privacy risk is accepted here.

## Rights, telemetry and transfers

The application writes user-controlled local files; users can inspect/export/delete them using normal
filesystem controls. History is not silently erased as a side effect of editing or Discard. Recovery UI
explains what is retained and offers explicit disposition. No server-side rights workflow or external
processor exists in M1. This is a product data-flow statement, not a legal compliance certification.

Normal-path telemetry contains operation IDs, bytes, statuses and timings, excluding source/path/name text.
Implementation must inject unique personal markers in those values and prove their absence from logs.
That production test is not yet run; a design table is not evidence of runtime minimization.

## Residual risks and review

No privacy-risk acceptance is self-certified. Shared-device access remains governed by the Owner-accepted
OS-user ACL posture, not application encryption. Product telemetry marker-scan and recovery UI disclosure
remain release gates. No network or credential permission is requested by this architecture. Independent
root/Owner review remains required.

`python3 docs/ai-forward-pack/scripts/docs-graph.py rollup --heading "Privacy analysis (LINDDUN-lite)" --type design --relative-to docs/security`
